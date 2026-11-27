using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.EstacionCompartida;

/// <summary>Miembro tal como lo ve la estacion de casa despues de aplicar la lista local de bloqueo y la aprobacion local.</summary>
/// <param name="UsuarioId">Persona.</param>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Rol">Rol.</param>
/// <param name="Permisos">Permisos EFECTIVOS (en modo estricto, solo los aprobados en local).</param>
/// <param name="Limites">Limites del miembro.</param>
/// <param name="Nivel">Nivel de licencia efectivo (el menor entre el declarado y el aprobado).</param>
/// <param name="Pais">Pais declarado.</param>
/// <param name="LicenciaCaducaEn">Caducidad declarada.</param>
/// <param name="LicenciaComprobada">El propietario la comprobo.</param>
/// <param name="PendienteAprobacionLocal">True si en modo estricto aun no se aprobo en el PC de casa (solo puede escuchar).</param>
/// <param name="AvisoLegalVigente">Acepto la version vigente del aviso legal.</param>
public sealed record MiembroEfectivo(
    string UsuarioId,
    string Indicativo,
    RolEstacion Rol,
    IReadOnlySet<PermisoEstacion> Permisos,
    LimitesOperador Limites,
    NivelLicencia? Nivel,
    string Pais,
    DateOnly? LicenciaCaducaEn,
    bool LicenciaComprobada,
    bool PendienteAprobacionLocal,
    bool AvisoLegalVigente);

/// <summary>Miembro que espera la aprobacion en el PC de casa.</summary>
/// <param name="UsuarioId">Persona.</param>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Rol">Rol.</param>
/// <param name="Permisos">Permisos que se aprobarian.</param>
/// <param name="Nivel">Nivel declarado.</param>
public sealed record PendienteLocal(string UsuarioId, string Indicativo, string Rol, IReadOnlyList<string> Permisos, string? Nivel);

/// <summary>Aprobacion hecha en el PC de casa: congela los permisos y el nivel aprobados.</summary>
/// <param name="UsuarioId">Persona.</param>
/// <param name="Permisos">Permisos aprobados.</param>
/// <param name="Nivel">Nivel aprobado.</param>
/// <param name="En">Momento.</param>
public sealed record AprobacionLocal(string UsuarioId, IReadOnlyList<string> Permisos, string? Nivel, DateTimeOffset En);

/// <summary>
/// Copia local, FIRMADA y persistida de la politica de la estacion compartida, con la lista local de bloqueo y las aprobaciones locales, que
/// SIEMPRE prevalecen sobre lo que diga la web. Un actor que no este en la politica se rechaza, aunque la web lo envie.
/// </summary>
/// <remarks>
/// <para>Firma: HMAC-SHA256 del contenido con una clave que solo vive en el equipo (<c>estacion-compartida.clave</c>). Si el archivo se
/// altera fuera del programa, la firma no coincide, la politica se descarta y la estacion queda sin terceros (solo el propietario).</para>
/// <para>Una politica con version menor que la guardada se descarta (impide reponer una politica antigua) y su propietario debe ser el de la estacion.</para>
/// </remarks>
public sealed class PoliticaEstacionLocal
{
    /// <summary>Permisos que gobiernan la radio y que en modo estricto exigen aprobacion local.</summary>
    private static readonly PermisoEstacion[] _operativos = [PermisoEstacion.CambiarFrecuencia, PermisoEstacion.CambiarModo, PermisoEstacion.Transmitir, PermisoEstacion.EnviarAudio];

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private sealed record Contenido(PoliticaEstacionDto? Politica, List<string> Bloqueados, List<AprobacionLocal> Aprobaciones, bool CorteLocal, List<string> AprobacionesSinConfirmar, bool CorteSinConfirmar, List<UsoLocalInvitacion>? UsosInvitaciones = null);

    /// <summary>Usos y revocaciones de invitaciones hechos en casa (SDR): sobreviven a una politica nueva de la web, que no los conoce.</summary>
    /// <param name="Id">Invitacion.</param>
    /// <param name="Usos">Usos consumidos en casa.</param>
    /// <param name="Revocada">Revocada en casa.</param>
    public sealed record UsoLocalInvitacion(Guid Id, int Usos, bool Revocada);

    private sealed record Archivo(string ContenidoJson, string Firma);

    private readonly string _ruta;
    private readonly byte[] _clave;
    private readonly PropietarioEstacion? _propietario;
    private readonly TimeProvider _reloj;
    private readonly ILogger? _logger;
    private readonly object _bloqueo = new();
    private PoliticaEstacionDto? _politica;
    private readonly HashSet<string> _bloqueados = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AprobacionLocal> _aprobaciones = new(StringComparer.Ordinal);
    private readonly HashSet<string> _sinConfirmar = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, UsoLocalInvitacion> _usosInvitaciones = new();
    private bool _corteLocal;
    private bool _corteSinConfirmar;
    private DateTimeOffset _ultimaPresencia = DateTimeOffset.MinValue;

    /// <summary>Tiempo sin presencia del propietario a partir del cual en modo estricto se suspenden los terceros (60 s).</summary>
    public static readonly TimeSpan PresenciaMaxima = TimeSpan.FromSeconds(60);

    /// <summary>La politica se descarto por firma invalida al arrancar (para avisar al propietario).</summary>
    public bool FirmaInvalidaAlArrancar { get; private set; }

    /// <summary>Se dispara cuando cambia algo (politica, bloqueos, aprobaciones, corte).</summary>
    public event EventHandler? Cambiada;

    /// <summary>Se dispara cuando el propietario aprueba a alguien en el PC de casa (para avisar a la web).</summary>
    public event EventHandler<string>? AprobadoLocalmente;

    /// <summary>Se dispara cuando el propietario corta o levanta el corte en el PC de casa (para avisar a la web).</summary>
    public event EventHandler<bool>? CorteLocalCambiado;

    /// <summary>Crea la politica local.</summary>
    /// <param name="ruta">Ruta de <c>estacion-compartida.json</c>.</param>
    /// <param name="rutaClave">Ruta de la clave de firma (se crea si no existe).</param>
    /// <param name="propietario">Propietario de la estacion (null en pruebas: no se comprueba).</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    /// <param name="logger">Registro tecnico.</param>
    public PoliticaEstacionLocal(string ruta, string rutaClave, PropietarioEstacion? propietario = null, TimeProvider? reloj = null, ILogger? logger = null)
    {
        _ruta = ruta ?? throw new ArgumentNullException(nameof(ruta));
        _propietario = propietario;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _clave = CargarOCrearClave(rutaClave);
        Cargar();
    }

    /// <summary>Politica vigente (null si no hay).</summary>
    public PoliticaEstacionDto? Politica
    {
        get
        {
            lock (_bloqueo)
            {
                return _politica;
            }
        }
    }

    /// <summary>True si hay politica, el uso compartido esta activo y no hay corte (de la web ni local).</summary>
    public bool Disponible
    {
        get
        {
            lock (_bloqueo)
            {
                return _politica is { Habilitada: true } && !_politica.CorteActivo && !_corteLocal;
            }
        }
    }

    /// <summary>True si el uso compartido esta activo.</summary>
    public bool Habilitada
    {
        get
        {
            lock (_bloqueo)
            {
                return _politica is { Habilitada: true };
            }
        }
    }

    /// <summary>True si hay corte, de la web o local (el local nunca lo levanta la web).</summary>
    public bool CorteActivo
    {
        get
        {
            lock (_bloqueo)
            {
                return (_politica?.CorteActivo ?? false) || _corteLocal;
            }
        }
    }

    /// <summary>True si el corte vigente es el local.</summary>
    public bool CorteLocalActivo
    {
        get
        {
            lock (_bloqueo)
            {
                return _corteLocal;
            }
        }
    }

    /// <summary>True si el modo estricto esta activo (por defecto, si no hay politica).</summary>
    public bool ModoEstricto
    {
        get
        {
            lock (_bloqueo)
            {
                return _politica?.ModoEstricto ?? true;
            }
        }
    }

    /// <summary>Zona horaria de la estacion.</summary>
    public TimeZoneInfo Zona
    {
        get
        {
            lock (_bloqueo)
            {
                return ResolverZona(_politica?.ZonaHoraria);
            }
        }
    }

    /// <summary>Ids bloqueados en local.</summary>
    public IReadOnlyCollection<string> Bloqueados
    {
        get
        {
            lock (_bloqueo)
            {
                return _bloqueados.ToList();
            }
        }
    }

    /// <summary>
    /// Aplica una politica entregada por la web. Se rechaza si no es del propietario de esta estacion o si es mas antigua que la guardada.
    /// </summary>
    /// <param name="politica">Politica.</param>
    /// <returns>True si se aplico.</returns>
    public bool AplicarPolitica(PoliticaEstacionDto politica)
    {
        ArgumentNullException.ThrowIfNull(politica);
        lock (_bloqueo)
        {
            string? propietario = _propietario?.UsuarioId;
            if (_propietario is not null && (propietario is null || !string.Equals(propietario, politica.PropietarioId, StringComparison.Ordinal)))
            {
                _logger?.LogWarning("Politica de estacion rechazada: no es del propietario de esta estacion");
                return false;
            }

            if (_politica is not null && politica.Version < _politica.Version)
            {
                _logger?.LogWarning("Politica de estacion rechazada: es mas antigua que la guardada");
                return false;
            }

            if (_politica is not null && _politica.EstacionId != politica.EstacionId)
            {
                _logger?.LogWarning("Politica de estacion rechazada: identificador de estacion distinto");
                return false;
            }

            _politica = ConUsosLocales(politica);
            Guardar();
        }

        Cambiada?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Busca a una persona en la politica y calcula lo que PUEDE hacer ahora: aplica la lista local de bloqueo, el estado, la caducidad y, en
    /// modo estricto, la aprobacion local (sin ella solo puede escuchar). Devuelve null si no es miembro activo.
    /// </summary>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>Miembro efectivo o null.</returns>
    public MiembroEfectivo? ObtenerMiembro(string usuarioId)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return null;
        }

        lock (_bloqueo)
        {
            if (_politica is null || !_politica.Habilitada || _bloqueados.Contains(usuarioId))
            {
                return null;
            }

            MiembroPoliticaDto? m = _politica.Miembros.FirstOrDefault(x => string.Equals(x.UsuarioId, usuarioId, StringComparison.Ordinal));
            if (m is null || !Enum.TryParse(m.Estado, out EstadoMiembro estado) || !Enum.TryParse(m.Rol, out RolEstacion rol))
            {
                return null;
            }

            DateTimeOffset ahora = _reloj.GetUtcNow();
            if (m.CaducaEn is { } caduca && caduca <= ahora)
            {
                return null;
            }

            _aprobaciones.TryGetValue(usuarioId, out AprobacionLocal? aprobacion);
            bool activo = estado == EstadoMiembro.Activo || (estado == EstadoMiembro.Pendiente && aprobacion is not null);
            if (!activo)
            {
                return null;
            }

            HashSet<PermisoEstacion> permisos = new();
            foreach (string nombre in m.Permisos)
            {
                if (Enum.TryParse(nombre, out PermisoEstacion p) && Enum.IsDefined(p))
                {
                    permisos.Add(p);
                }
            }

            NivelLicencia? nivel = Enum.TryParse(m.Nivel, out NivelLicencia n) ? n : null;
            bool pendiente = false;
            if (_politica.ModoEstricto && MatrizPermisos.PuedeOperarLaRadio(permisos))
            {
                if (aprobacion is null)
                {
                    pendiente = true;
                    permisos.RemoveWhere(p => _operativos.Contains(p));
                }
                else
                {
                    HashSet<string> aprobados = new(aprobacion.Permisos, StringComparer.Ordinal);
                    permisos.RemoveWhere(p => _operativos.Contains(p) && !aprobados.Contains(p.ToString()));
                    NivelLicencia? nivelAprobado = Enum.TryParse(aprobacion.Nivel, out NivelLicencia na) ? na : null;
                    nivel = nivel is null || nivelAprobado is null ? null : (NivelLicencia)Math.Min((int)nivel.Value, (int)nivelAprobado.Value);
                }
            }

            DateOnly? caducaLicencia = DateOnly.TryParse(m.LicenciaCaducaEn, out DateOnly d) ? d : null;
            return new MiembroEfectivo(m.UsuarioId, m.Indicativo, rol, permisos, SerializadorLimites.Deserializar(m.LimitesJson), nivel, m.Pais ?? "ES", caducaLicencia, m.LicenciaComprobada, pendiente, m.AvisoLegalVigente);
        }
    }

    /// <summary>Miembros que esperan la aprobacion local.</summary>
    /// <returns>Lista de pendientes.</returns>
    public IReadOnlyList<PendienteLocal> Pendientes()
    {
        lock (_bloqueo)
        {
            if (_politica is null || !_politica.ModoEstricto)
            {
                return [];
            }

            List<PendienteLocal> lista = new();
            foreach (MiembroPoliticaDto m in _politica.Miembros)
            {
                if (_bloqueados.Contains(m.UsuarioId) || m.Estado is nameof(EstadoMiembro.Revocado) or nameof(EstadoMiembro.Caducado) or nameof(EstadoMiembro.Suspendido))
                {
                    continue;
                }

                bool opera = m.Permisos.Any(p => Enum.TryParse(p, out PermisoEstacion pe) && _operativos.Contains(pe));
                if (!opera)
                {
                    continue;
                }

                if (!_aprobaciones.TryGetValue(m.UsuarioId, out AprobacionLocal? ap) || !AprobacionCubre(ap, m))
                {
                    lista.Add(new PendienteLocal(m.UsuarioId, m.Indicativo, m.Rol, m.Permisos, m.Nivel));
                }
            }

            return lista;
        }
    }

    /// <summary>
    /// Aprueba a un miembro en el PC de casa. Esta es la UNICA via de aprobacion: congela los permisos operativos y el nivel de licencia que
    /// la web declara en este momento. Cualquier ampliacion posterior exigira aprobar de nuevo.
    /// </summary>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>True si estaba en la politica y se aprobo.</returns>
    public bool AprobarLocal(string usuarioId)
    {
        lock (_bloqueo)
        {
            MiembroPoliticaDto? m = _politica?.Miembros.FirstOrDefault(x => string.Equals(x.UsuarioId, usuarioId, StringComparison.Ordinal));
            if (m is null || _bloqueados.Contains(usuarioId))
            {
                return false;
            }

            _aprobaciones[usuarioId] = new AprobacionLocal(usuarioId, m.Permisos.ToList(), m.Nivel, _reloj.GetUtcNow());
            _sinConfirmar.Add(usuarioId);
            Guardar();
        }

        AprobadoLocalmente?.Invoke(this, usuarioId);
        Cambiada?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Retira la aprobacion local de un miembro (vuelve a solo escuchar en modo estricto).</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>True si tenia aprobacion.</returns>
    public bool RetirarAprobacion(string usuarioId)
    {
        bool hecho;
        lock (_bloqueo)
        {
            hecho = _aprobaciones.Remove(usuarioId);
            _sinConfirmar.Remove(usuarioId);
            if (hecho)
            {
                Guardar();
            }
        }

        if (hecho)
        {
            Cambiada?.Invoke(this, EventArgs.Empty);
        }

        return hecho;
    }

    /// <summary>Bloquea a una persona en local: la lista local SIEMPRE gana a la web.</summary>
    /// <param name="usuarioId">Persona.</param>
    public void Bloquear(string usuarioId)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return;
        }

        lock (_bloqueo)
        {
            if (!_bloqueados.Add(usuarioId))
            {
                return;
            }

            Guardar();
        }

        Cambiada?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Quita el bloqueo local de una persona.</summary>
    /// <param name="usuarioId">Persona.</param>
    public void Desbloquear(string usuarioId)
    {
        lock (_bloqueo)
        {
            if (!_bloqueados.Remove(usuarioId))
            {
                return;
            }

            Guardar();
        }

        Cambiada?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Corte local (PC de casa, sin internet): se aplica al instante y se sincroniza con la web al recuperar la conexion.</summary>
    /// <param name="activo">True para cortar.</param>
    public void EstablecerCorteLocal(bool activo)
    {
        lock (_bloqueo)
        {
            if (_corteLocal == activo)
            {
                return;
            }

            _corteLocal = activo;
            _corteSinConfirmar = true;
            Guardar();
        }

        CorteLocalCambiado?.Invoke(this, activo);
        Cambiada?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lo pendiente de comunicar a la web al recuperar la conexion.</summary>
    /// <returns>Aprobaciones sin confirmar y estado del corte local si no se comunico.</returns>
    public (IReadOnlyList<string> Aprobaciones, bool? CorteLocal) PendienteDeSincronizar()
    {
        lock (_bloqueo)
        {
            return (_sinConfirmar.ToList(), _corteSinConfirmar ? _corteLocal : null);
        }
    }

    /// <summary>Marca como comunicado a la web lo pendiente.</summary>
    /// <param name="aprobaciones">Aprobaciones comunicadas.</param>
    /// <param name="corte">True si se comunico el corte local.</param>
    public void ConfirmarSincronizacion(IEnumerable<string> aprobaciones, bool corte)
    {
        lock (_bloqueo)
        {
            foreach (string a in aprobaciones)
            {
                _sinConfirmar.Remove(a);
            }

            if (corte)
            {
                _corteSinConfirmar = false;
            }

            Guardar();
        }
    }

    /// <summary>Anota una senal de presencia del propietario (navegador, movil o panel local).</summary>
    public void RegistrarPresencia()
    {
        lock (_bloqueo)
        {
            _ultimaPresencia = _reloj.GetUtcNow();
        }
    }

    /// <summary>True si el propietario esta presente (o si no hace falta, fuera del modo estricto).</summary>
    /// <param name="ahora">Instante.</param>
    /// <returns>True si esta presente o no se exige.</returns>
    public bool PropietarioPresente(DateTimeOffset ahora)
    {
        lock (_bloqueo)
        {
            return !(_politica?.ModoEstricto ?? true) || ahora - _ultimaPresencia <= PresenciaMaxima;
        }
    }

    /// <summary>Persona que tiene una reserva vigente en este instante.</summary>
    /// <param name="ahora">Instante.</param>
    /// <returns>Persona o null.</returns>
    public string? TitularDeReservaVigente(DateTimeOffset ahora)
    {
        lock (_bloqueo)
        {
            return _politica?.Reservas.FirstOrDefault(r => r.Inicio <= ahora && ahora < r.Fin)?.UsuarioId;
        }
    }

    /// <summary>Invitaciones de la copia local (solo hash, sal y prefijo).</summary>
    /// <returns>Lista.</returns>
    public IReadOnlyList<InvitacionPoliticaDto> Invitaciones()
    {
        lock (_bloqueo)
        {
            return _politica?.Invitaciones.ToList() ?? [];
        }
    }

    /// <summary>Anota el uso de una invitacion hecho en local (SDR) para que no se pueda reutilizar tras un reinicio.</summary>
    /// <param name="id">Invitacion.</param>
    /// <param name="usosRealizados">Usos tras el consumo.</param>
    /// <param name="revocada">True si se revoco en local.</param>
    public void ActualizarInvitacion(Guid id, int usosRealizados, bool revocada)
    {
        lock (_bloqueo)
        {
            if (_politica is null)
            {
                return;
            }

            _usosInvitaciones.TryGetValue(id, out UsoLocalInvitacion? previo);
            _usosInvitaciones[id] = new UsoLocalInvitacion(id, Math.Max(previo?.Usos ?? 0, usosRealizados), (previo?.Revocada ?? false) || revocada);
            _politica = ConUsosLocales(_politica);
            Guardar();
        }
    }

    // ---------------- persistencia firmada ----------------

    private PoliticaEstacionDto ConUsosLocales(PoliticaEstacionDto politica)
    {
        if (_usosInvitaciones.Count == 0)
        {
            return politica;
        }

        List<InvitacionPoliticaDto> invitaciones = politica.Invitaciones
            .Select(i => _usosInvitaciones.TryGetValue(i.Id, out UsoLocalInvitacion? u) ? i with { UsosRealizados = Math.Max(i.UsosRealizados, u.Usos), Revocada = i.Revocada || u.Revocada } : i)
            .ToList();
        return politica with { Invitaciones = invitaciones };
    }

    private static bool AprobacionCubre(AprobacionLocal ap, MiembroPoliticaDto m)
    {
        HashSet<string> aprobados = new(ap.Permisos, StringComparer.Ordinal);
        bool permisosCubiertos = m.Permisos.All(p => !(Enum.TryParse(p, out PermisoEstacion pe) && _operativos.Contains(pe)) || aprobados.Contains(p));
        bool nivelCubierto = m.Nivel is null || string.Equals(m.Nivel, ap.Nivel, StringComparison.Ordinal);
        return permisosCubiertos && nivelCubierto;
    }

    private static TimeZoneInfo ResolverZona(string? id)
    {
        try
        {
            return string.IsNullOrWhiteSpace(id) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private void Cargar()
    {
        if (!File.Exists(_ruta))
        {
            return;
        }

        try
        {
            Archivo? archivo = JsonSerializer.Deserialize<Archivo>(File.ReadAllText(_ruta), _json);
            if (archivo is null || !CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(archivo.Firma), Firmar(archivo.ContenidoJson)))
            {
                FirmaInvalidaAlArrancar = true;
                _logger?.LogWarning("La politica de la estacion compartida no tiene una firma valida: se descarta");
                return;
            }

            Contenido? c = JsonSerializer.Deserialize<Contenido>(archivo.ContenidoJson, _json);
            if (c is null)
            {
                return;
            }

            _politica = c.Politica;
            foreach (string b in c.Bloqueados)
            {
                _bloqueados.Add(b);
            }

            foreach (AprobacionLocal a in c.Aprobaciones)
            {
                _aprobaciones[a.UsuarioId] = a;
            }

            foreach (string s in c.AprobacionesSinConfirmar)
            {
                _sinConfirmar.Add(s);
            }

            _corteLocal = c.CorteLocal;
            _corteSinConfirmar = c.CorteSinConfirmar;
            foreach (UsoLocalInvitacion u in c.UsosInvitaciones ?? [])
            {
                _usosInvitaciones[u.Id] = u;
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException or IOException or ArgumentException)
        {
            FirmaInvalidaAlArrancar = true;
            _logger?.LogWarning("No se pudo leer la politica de la estacion compartida: se descarta");
        }
    }

    private void Guardar()
    {
        Contenido c = new(_politica, _bloqueados.OrderBy(x => x, StringComparer.Ordinal).ToList(), _aprobaciones.Values.ToList(), _corteLocal, _sinConfirmar.ToList(), _corteSinConfirmar, _usosInvitaciones.Values.ToList());
        string contenido = JsonSerializer.Serialize(c, _json);
        Archivo archivo = new(contenido, Convert.ToBase64String(Firmar(contenido)));
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
        if (!string.IsNullOrEmpty(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        string temporal = _ruta + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(archivo, _json), new UTF8Encoding(false));
        File.Move(temporal, _ruta, true);
    }

    private byte[] Firmar(string contenido) => HMACSHA256.HashData(_clave, Encoding.UTF8.GetBytes(contenido));

    private static byte[] CargarOCrearClave(string ruta)
    {
        if (File.Exists(ruta))
        {
            byte[] existente = File.ReadAllBytes(ruta);
            if (existente.Length >= 32)
            {
                // M8: una clave creada por una version anterior se endurece al cargarla.
                RadioAficionado.Compartido.Seguridad.ArchivoSecreto.Restringir(ruta);
                return existente;
            }
        }

        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(ruta));
        if (!string.IsNullOrEmpty(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        byte[] clave = RandomNumberGenerator.GetBytes(32);
        RadioAficionado.Compartido.Seguridad.ArchivoSecreto.Escribir(ruta, clave);
        return clave;
    }
}
