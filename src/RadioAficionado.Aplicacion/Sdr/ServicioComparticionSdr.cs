using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Aplicacion.Sdr;

/// <summary>Una sesion de invitado cerrada (para avisar al invitado y liberar su receptor).</summary>
/// <param name="IdSesion">Sesion.</param>
/// <param name="IdConexion">Conexion de transporte.</param>
/// <param name="Motivo">Motivo mostrable (revocada, caducada, expulsada, cuota, estacion no disponible).</param>
public sealed record SesionCerradaSdr(string IdSesion, string IdConexion, string Motivo);

/// <summary>Valor de un comando de invitado.</summary>
/// <param name="Numero">Valor numerico (frecuencia, ancho, volumen, umbral).</param>
/// <param name="Texto">Valor de texto (modo).</param>
/// <param name="Activo">Valor booleano (silenciador, AGC, NR, NB).</param>
public sealed record ValorComandoSdr(double? Numero = null, string? Texto = null, bool? Activo = null);

/// <summary>
/// Gestiona los invitados del receptor compartido: union con invitacion valida, tope de oyentes, receptor virtual propio por invitado
/// (siempre dentro de las bandas permitidas), limite de comandos, cuotas de tiempo y de datos, expulsion y revocacion inmediata, y un
/// registro de auditoria sin tokens ni direcciones de red.
/// </summary>
/// <remarks>
/// Cómo se usa: <see cref="Unirse"/> con el token del invitado; <see cref="EjecutarComando"/> por cada comando; <see cref="Tick"/> cada
/// segundo (caducidad y cuotas); <see cref="Revocar"/> y <see cref="Expulsar"/> cortan al invitado al instante (menos de 5 s en todo caso,
/// por el <see cref="Tick"/>). Un invitado nunca puede cambiar la frecuencia central, la ganancia, grabar ni cerrar el receptor.
/// </remarks>
public sealed class ServicioComparticionSdr
{
    private sealed class Sesion
    {
        /// <summary>Identificador de la sesion compartida.</summary>
        public required string Id { get; init; }

        /// <summary>Identificador de la invitacion usada.</summary>
        public required string IdInvitacion { get; init; }

        /// <summary>Identificador de la conexion del invitado.</summary>
        public required string IdConexion { get; init; }

        /// <summary>Instante de inicio de la sesion.</summary>
        public required DateTimeOffset Inicio { get; init; }

        /// <summary>Limites aplicados a la sesion.</summary>
        public required LimitesComparticionSdr Limites { get; init; }

        /// <summary>Instante en que caduca la invitacion.</summary>
        public required DateTimeOffset CaducaInvitacion { get; init; }

        /// <summary>Indica si la sesion esta en modo de baja tasa.</summary>
        public bool BajaTasa { get; set; }

        /// <summary>Identificador del canal del receptor asignado.</summary>
        public int CanalId { get; set; }

        /// <summary>Bytes enviados al invitado (campo para incremento atomico).</summary>
        public long Bytes;

        /// <summary>Instantes de los ultimos comandos, para limitar su frecuencia.</summary>
        public Queue<DateTimeOffset> Comandos { get; } = new();

        /// <summary>Configuracion actual del canal, o nulo si aun no hay.</summary>
        public ConfiguracionCanalReceptor? Configuracion { get; set; }
    }

    private const int MaximoAuditoria = 500;

    private readonly IProveedorInvitacionesSdr _proveedor;
    private readonly IMotorReceptores _motor;
    private readonly PoliticaComparticionSdr _politica;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioComparticionSdr>? _logger;
    private readonly ConcurrentDictionary<string, Sesion> _sesiones = new();
    private readonly Queue<EntradaAuditoriaSdr> _auditoria = new();
    private readonly object _bloqueo = new();
    private readonly int _maximoOyentesGlobal;
    private bool _disponible = true;
    private string _motivoNoDisponible = "Estacion no disponible.";

    /// <summary>Una sesion se cerro (por revocacion, expulsion, caducidad o cuota).</summary>
    public event Action<SesionCerradaSdr>? SesionCerrada;

    /// <summary>Invitados conectados ahora.</summary>
    public IReadOnlyList<SesionInvitadoSdr> Sesiones => _sesiones.Values
        .Select(s => new SesionInvitadoSdr(s.Id, s.IdInvitacion, s.IdConexion, s.Inicio, s.Limites, s.BajaTasa, s.CanalId, Interlocked.Read(ref s.Bytes)))
        .OrderBy(s => s.Inicio)
        .ToList();

    /// <summary>True si el reparto a invitados esta activo (false durante el modo demo o sin SDR).</summary>
    public bool EstacionDisponible => _disponible;

    /// <summary>Crea el servicio.</summary>
    /// <param name="proveedor">Proveedor de invitaciones.</param>
    /// <param name="motor">Motor de receptores (el receptor de cada invitado es un canal del mismo).</param>
    /// <param name="politica">Politica de limites.</param>
    /// <param name="maximoOyentes">Tope global de invitados simultaneos (3 por defecto).</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    /// <param name="logger">Logger (sin tokens ni direcciones).</param>
    public ServicioComparticionSdr(IProveedorInvitacionesSdr proveedor, IMotorReceptores motor, PoliticaComparticionSdr politica, int maximoOyentes = 3, TimeProvider? reloj = null, ILogger<ServicioComparticionSdr>? logger = null)
    {
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        _motor = motor ?? throw new ArgumentNullException(nameof(motor));
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _maximoOyentesGlobal = maximoOyentes;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _proveedor.InvitacionRevocada += id => CerrarPorInvitacion(id, "Invitacion revocada por el propietario.");
    }

    /// <summary>Entradas recientes de la auditoria (sin tokens ni direcciones).</summary>
    /// <returns>Entradas de la mas antigua a la mas reciente.</returns>
    public IReadOnlyList<EntradaAuditoriaSdr> Auditoria()
    {
        lock (_bloqueo)
        {
            return _auditoria.ToList();
        }
    }

    /// <summary>Activa o desactiva el reparto (modo demo, sin SDR). Al desactivarlo se corta a todos con el aviso "estacion no disponible".</summary>
    /// <param name="disponible">True para permitir invitados.</param>
    /// <param name="motivo">Motivo mostrable.</param>
    public void EstablecerDisponibilidad(bool disponible, string motivo = "Estacion no disponible.")
    {
        _disponible = disponible;
        _motivoNoDisponible = motivo;
        Auditar("disponibilidad", null, disponible ? "Reparto activado." : "Reparto pausado.");
        if (!disponible)
        {
            foreach (Sesion s in _sesiones.Values.ToList())
            {
                Cerrar(s, motivo);
            }
        }
    }

    /// <summary>Une a un invitado con su token.</summary>
    /// <param name="token">Token de la invitacion.</param>
    /// <param name="idConexion">Conexion de transporte.</param>
    /// <param name="bajaTasa">True para el modo de baja tasa de datos.</param>
    /// <returns>Resultado y, si es correcto, la sesion.</returns>
    public (ResultadoComparticionSdr Resultado, SesionInvitadoSdr? Sesion) Unirse(string? token, string idConexion, bool bajaTasa = false)
    {
        if (!_disponible)
        {
            Auditar("rechazo", null, "Estacion no disponible.");
            return (new ResultadoComparticionSdr(503, _motivoNoDisponible), null);
        }

        ResultadoValidacionInvitacion validacion = _proveedor.Validar(token ?? string.Empty);
        if (!validacion.Valida || validacion.Invitacion is null)
        {
            Auditar("rechazo", null, "Invitacion no valida, caducada o revocada.");
            return (new ResultadoComparticionSdr(401, "No autorizado."), null);
        }

        InvitacionSdr invitacion = validacion.Invitacion;
        lock (_bloqueo)
        {
            // Una sesion por conexion (M5): volver a unirse con la misma conexion sustituye a la anterior, no suma plazas.
            DateTimeOffset ahoraUnion = _reloj.GetUtcNow();
            if (!ComprobarRitmoDeUniones(idConexion, ahoraUnion))
            {
                Auditar("rechazo", invitacion.Id, "Demasiadas uniones desde la misma conexion.");
                return (new ResultadoComparticionSdr(429, "Demasiados intentos de unirse."), null);
            }

            foreach (Sesion previa in _sesiones.Values.Where(x => string.Equals(x.IdConexion, idConexion, StringComparison.Ordinal)).ToList())
            {
                Cerrar(previa, "Sustituida por una nueva union de la misma conexion.");
            }

            // El tope de la invitacion se compara con SUS sesiones; el global, con el total.
            int propias = _sesiones.Values.Count(x => x.IdInvitacion == invitacion.Id);
            if (_sesiones.Count >= _maximoOyentesGlobal || propias >= invitacion.Limites.MaximoOyentes)
            {
                int tope = Math.Min(_maximoOyentesGlobal, invitacion.Limites.MaximoOyentes);
                Auditar("rechazo", invitacion.Id, "Limite de oyentes alcanzado.");
                return (new ResultadoComparticionSdr(409, $"Limite de oyentes alcanzado ({tope})."), null);
            }

            Sesion sesion = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                IdInvitacion = invitacion.Id,
                IdConexion = idConexion,
                Inicio = _reloj.GetUtcNow(),
                Limites = invitacion.Limites with { BajaTasaDatos = bajaTasa || invitacion.Limites.BajaTasaDatos },
                CaducaInvitacion = invitacion.Caduca,
                BajaTasa = bajaTasa || invitacion.Limites.BajaTasaDatos
            };
            _sesiones[sesion.Id] = sesion;
            Auditar("union", invitacion.Id, $"Sesion {Corto(sesion.Id)} conectada.");
            return (new ResultadoComparticionSdr(200, "Conectado."), Convertir(sesion));
        }
    }

    private const int MaximoUnionesPorConexionYMinuto = 10;
    private readonly Dictionary<string, Queue<DateTimeOffset>> _unionesPorConexion = new(StringComparer.Ordinal);

    /// <summary>Limita las uniones por conexion y minuto. Se llama bajo <c>_bloqueo</c>.</summary>
    private bool ComprobarRitmoDeUniones(string idConexion, DateTimeOffset ahora)
    {
        if (_unionesPorConexion.Count > 1000)
        {
            foreach (string clave in _unionesPorConexion.Where(kv => kv.Value.Count == 0 || ahora - kv.Value.Peek() >= TimeSpan.FromMinutes(1)).Select(kv => kv.Key).ToList())
            {
                _unionesPorConexion.Remove(clave);
            }
        }

        if (!_unionesPorConexion.TryGetValue(idConexion, out Queue<DateTimeOffset>? cola))
        {
            cola = new Queue<DateTimeOffset>();
            _unionesPorConexion[idConexion] = cola;
        }

        while (cola.Count > 0 && ahora - cola.Peek() >= TimeSpan.FromMinutes(1))
        {
            cola.Dequeue();
        }

        if (cola.Count >= MaximoUnionesPorConexionYMinuto)
        {
            return false;
        }

        cola.Enqueue(ahora);
        return true;
    }

    /// <summary>Ejecuta un comando de un invitado sobre su propio receptor virtual.</summary>
    /// <param name="idSesion">Sesion.</param>
    /// <param name="comando">Comando (ver <see cref="PoliticaComparticionSdr.ComandosPermitidos"/>).</param>
    /// <param name="valor">Valor del comando.</param>
    /// <returns>Resultado con codigo 200, 400, 401, 403 o 429.</returns>
    public ResultadoComparticionSdr EjecutarComando(string idSesion, string comando, ValorComandoSdr valor)
    {
        if (!_sesiones.TryGetValue(idSesion, out Sesion? s))
        {
            return new ResultadoComparticionSdr(401, "No autorizado.");
        }

        if (!ComprobarVigencia(s))
        {
            return new ResultadoComparticionSdr(401, "No autorizado.");
        }

        lock (s.Comandos)
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            while (s.Comandos.Count > 0 && (ahora - s.Comandos.Peek()) >= TimeSpan.FromSeconds(1))
            {
                s.Comandos.Dequeue();
            }

            if (s.Comandos.Count >= s.Limites.ComandosPorSegundo)
            {
                Auditar("limite_comandos", s.IdInvitacion, $"Sesion {Corto(s.Id)} supero {s.Limites.ComandosPorSegundo} comandos por segundo.");
                return new ResultadoComparticionSdr(429, "Demasiados comandos.");
            }

            s.Comandos.Enqueue(ahora);
        }

        ResultadoComparticionSdr permiso = _politica.EvaluarComando(comando);
        if (!permiso.Correcto)
        {
            Auditar("comando_rechazado", s.IdInvitacion, $"Sesion {Corto(s.Id)}: comando '{Limpiar(comando)}' no permitido.");
            return permiso;
        }

        return Aplicar(s, comando.Trim().ToLowerInvariant(), valor ?? new ValorComandoSdr());
    }

    /// <summary>Cuenta datos enviados a un invitado y lo corta si supera su cuota.</summary>
    /// <param name="idSesion">Sesion.</param>
    /// <param name="bytes">Bytes enviados.</param>
    /// <returns>False si la sesion ya no existe o se cerro por cuota.</returns>
    public bool RegistrarBytes(string idSesion, long bytes)
    {
        if (!_sesiones.TryGetValue(idSesion, out Sesion? s))
        {
            return false;
        }

        long total = Interlocked.Add(ref s.Bytes, bytes);
        if (total > s.Limites.BytesMaximosPorSesion)
        {
            Auditar("cuota_datos", s.IdInvitacion, $"Sesion {Corto(s.Id)} supero su cuota de datos.");
            Cerrar(s, "Cuota de datos agotada.");
            return false;
        }

        return ComprobarVigencia(s);
    }

    /// <summary>Expulsa a un invitado.</summary>
    /// <param name="idSesion">Sesion.</param>
    /// <returns>True si existia.</returns>
    public bool Expulsar(string idSesion)
    {
        if (!_sesiones.TryGetValue(idSesion, out Sesion? s))
        {
            return false;
        }

        Auditar("expulsion", s.IdInvitacion, $"Sesion {Corto(s.Id)} expulsada por el propietario.");
        Cerrar(s, "Expulsado por el propietario.");
        return true;
    }

    /// <summary>Revoca una invitacion: se anota de forma persistente y se corta a quien la use.</summary>
    /// <param name="idInvitacion">Invitacion.</param>
    /// <returns>Sesiones cerradas.</returns>
    public int Revocar(string idInvitacion)
    {
        int antes = _sesiones.Count;
        _proveedor.Revocar(idInvitacion);
        CerrarPorInvitacion(idInvitacion, "Invitacion revocada por el propietario.");
        Auditar("revocacion", idInvitacion, "Invitacion revocada.");
        return antes - _sesiones.Count;
    }

    /// <summary>Comprobacion periodica (cada segundo): caducidad de invitacion, cuota de tiempo y revocaciones externas.</summary>
    public void Tick()
    {
        foreach (Sesion s in _sesiones.Values.ToList())
        {
            ComprobarVigencia(s);
        }
    }

    /// <summary>Cierra todas las sesiones (cierre del Servicio).</summary>
    /// <param name="motivo">Motivo mostrable.</param>
    public void CerrarTodas(string motivo)
    {
        foreach (Sesion s in _sesiones.Values.ToList())
        {
            Cerrar(s, motivo);
        }
    }

    private bool ComprobarVigencia(Sesion s)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        if (_proveedor.EstaRevocada(s.IdInvitacion))
        {
            Cerrar(s, "Invitacion revocada por el propietario.");
            return false;
        }

        if (ahora >= s.CaducaInvitacion)
        {
            Auditar("caducidad", s.IdInvitacion, $"Sesion {Corto(s.Id)} cerrada: invitacion caducada.");
            Cerrar(s, "La invitacion ha caducado.");
            return false;
        }

        if (ahora - s.Inicio >= TimeSpan.FromMinutes(s.Limites.DuracionMaximaSesionMinutos))
        {
            Auditar("cuota_tiempo", s.IdInvitacion, $"Sesion {Corto(s.Id)} supero su cuota de tiempo.");
            Cerrar(s, "Cuota de tiempo agotada.");
            return false;
        }

        return true;
    }

    private ResultadoComparticionSdr Aplicar(Sesion s, string comando, ValorComandoSdr valor)
    {
        if (comando == "baja_tasa")
        {
            s.BajaTasa = valor.Activo ?? !s.BajaTasa;
            return new ResultadoComparticionSdr(200, s.BajaTasa ? "Modo de baja tasa activado." : "Modo de baja tasa desactivado.");
        }

        lock (_bloqueo)
        {
            ConfiguracionCanalReceptor actual = s.Configuracion ?? new ConfiguracionCanalReceptor(0, "invitado", 0, ModoDemodulacion.Usb, Destinos: DestinoAudioSdr.Invitado, AgcActivo: true);
            string? aviso = null;
            ConfiguracionCanalReceptor nueva = actual;
            switch (comando)
            {
                case "sintonizar":
                {
                    if (valor.Numero is null || valor.Numero <= 0)
                    {
                        return new ResultadoComparticionSdr(400, "FrecuenciaHz: debe indicar una frecuencia.");
                    }

                    (double FrecuenciaHz, bool Recortada)? ajustada = _politica.AjustarFrecuencia(valor.Numero.Value, s.Limites);
                    if (ajustada is null)
                    {
                        return new ResultadoComparticionSdr(403, "No hay ninguna banda permitida para este invitado.");
                    }

                    if (ajustada.Value.Recortada)
                    {
                        aviso = "La frecuencia pedida esta fuera de las bandas permitidas: se ha limitado al borde de banda.";
                        Auditar("frecuencia_recortada", s.IdInvitacion, $"Sesion {Corto(s.Id)}: frecuencia limitada al borde de banda.");
                    }

                    nueva = actual with { FrecuenciaHz = ajustada.Value.FrecuenciaHz };
                    break;
                }

                case "modo":
                    if (!Enum.TryParse(valor.Texto, true, out ModoDemodulacion modo) || !Enum.IsDefined(modo))
                    {
                        return new ResultadoComparticionSdr(400, "Modo: valor no valido.");
                    }

                    nueva = actual with { Modo = modo, AnchoFiltroHz = 0 };
                    break;
                case "ancho":
                    nueva = actual with { AnchoFiltroHz = valor.Numero ?? 0 };
                    break;
                case "volumen":
                    nueva = actual with { VolumenDb = Math.Clamp(valor.Numero ?? 0, -40, 20) };
                    break;
                case "silenciador":
                    nueva = actual with { SilenciadorActivo = valor.Activo ?? true, UmbralSilenciadorDbfs = valor.Numero ?? actual.UmbralSilenciadorDbfs };
                    break;
                case "agc":
                    nueva = actual with { AgcActivo = valor.Activo ?? true };
                    break;
                case "reductor_ruido":
                    nueva = actual with { ReductorRuido = valor.Activo ?? true };
                    break;
                case "supresor_impulsos":
                    nueva = actual with { SupresorImpulsos = valor.Activo ?? true };
                    break;
                case "notch":
                    nueva = actual with { NotchHz = valor.Numero ?? 0 };
                    break;
            }

            if (nueva.FrecuenciaHz <= 0)
            {
                // Aun no ha sintonizado: se guarda la configuracion y se crea el receptor con la primera sintonia.
                s.Configuracion = nueva;
                return new ResultadoComparticionSdr(200, "Configuracion guardada; sintonice una frecuencia para escuchar.");
            }

            try
            {
                if (s.CanalId == 0)
                {
                    ICanalReceptor canal = _motor.CrearCanal(nueva with { Destinos = DestinoAudioSdr.Invitado, Nombre = $"invitado-{Corto(s.Id)}" });
                    s.CanalId = canal.Id;
                    s.Configuracion = canal.Configuracion;
                }
                else
                {
                    _motor.ActualizarCanal(s.CanalId, nueva with { Destinos = DestinoAudioSdr.Invitado });
                    s.Configuracion = nueva;
                }
            }
            catch (MotorSdrException ex)
            {
                return new ResultadoComparticionSdr(ex.EsConflicto ? 409 : 400, ex.Message);
            }

            return new ResultadoComparticionSdr(200, "Aplicado.", aviso);
        }
    }

    private void CerrarPorInvitacion(string idInvitacion, string motivo)
    {
        foreach (Sesion s in _sesiones.Values.Where(x => x.IdInvitacion == idInvitacion).ToList())
        {
            Cerrar(s, motivo);
        }
    }

    private void Cerrar(Sesion s, string motivo)
    {
        if (!_sesiones.TryRemove(s.Id, out _))
        {
            return;
        }

        if (s.CanalId != 0)
        {
            _motor.EliminarCanal(s.CanalId);
        }

        SesionCerrada?.Invoke(new SesionCerradaSdr(s.Id, s.IdConexion, motivo));
    }

    private SesionInvitadoSdr Convertir(Sesion s)
        => new(s.Id, s.IdInvitacion, s.IdConexion, s.Inicio, s.Limites, s.BajaTasa, s.CanalId, Interlocked.Read(ref s.Bytes));

    private void Auditar(string evento, string? idInvitacion, string detalle)
    {
        EntradaAuditoriaSdr entrada = new(_reloj.GetUtcNow(), evento, idInvitacion, detalle);
        lock (_bloqueo)
        {
            _auditoria.Enqueue(entrada);
            while (_auditoria.Count > MaximoAuditoria)
            {
                _auditoria.Dequeue();
            }
        }

        _logger?.LogInformation("SDR compartido: {Evento} {IdInvitacion} {Detalle}", evento, idInvitacion, detalle);
    }

    private static string Corto(string id) => id.Length <= 8 ? id : id[..8];

    private static string Limpiar(string? texto)
    {
        string t = texto ?? string.Empty;
        return t.Length > 32 ? t[..32] : new string(t.Where(c => !char.IsControl(c)).ToArray());
    }
}
