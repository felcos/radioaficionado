using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.EstacionCompartida;

/// <summary>
/// Proveedor de invitaciones del SDR sobre la TABLA UNICA de invitaciones de la estacion compartida (<c>invitaciones_estacion</c>): sustituye
/// a <c>ProveedorInvitacionesSdrMinimo</c> sin tocar la politica de limites del SDR. El codigo se guarda solo como hash con sal y prefijo, y el
/// permiso <see cref="PermisoEstacion.EscucharSdr"/> del rol decide si la invitacion sirve para escuchar el receptor.
/// </summary>
/// <remarks>
/// Cada validacion correcta consume un uso (una union de un invitado). Las invitaciones que crea el propio SDR llevan solo escucha y hasta
/// <see cref="UsosPorDefecto"/> usos.
/// </remarks>
public sealed class ProveedorInvitacionesSdrEstacion : IProveedorInvitacionesSdr
{
    /// <summary>Usos de una invitacion creada desde el SDR.</summary>
    public const int UsosPorDefecto = 100;

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private readonly IAlmacenInvitacionesEstacion _almacen;
    private readonly Func<LimitesComparticionSdr> _limitesPorDefecto;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();

    /// <inheritdoc />
    public event Action<string>? InvitacionRevocada;

    /// <summary>Crea el proveedor.</summary>
    /// <param name="almacen">Almacen de la tabla unica.</param>
    /// <param name="limitesPorDefecto">Limites del SDR para invitaciones que no los traen (por ejemplo las creadas desde la web).</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    public ProveedorInvitacionesSdrEstacion(IAlmacenInvitacionesEstacion almacen, Func<LimitesComparticionSdr> limitesPorDefecto, TimeProvider? reloj = null)
    {
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _limitesPorDefecto = limitesPorDefecto ?? throw new ArgumentNullException(nameof(limitesPorDefecto));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public InvitacionCreadaSdr Crear(string etiqueta, TimeSpan duracion, LimitesComparticionSdr limites)
    {
        ArgumentNullException.ThrowIfNull(limites);
        if (duracion <= TimeSpan.Zero || duracion > TimeSpan.FromDays(30))
        {
            throw new ArgumentOutOfRangeException(nameof(duracion), "La duracion debe estar entre 1 segundo y 30 dias.");
        }

        (string codigo, string prefijo, string salt, string hash) = GeneradorCodigoInvitacion.Generar();
        DateTimeOffset ahora = _reloj.GetUtcNow();
        InvitacionEstacion invitacion = new()
        {
            EstacionId = _almacen.EstacionId,
            Prefijo = prefijo,
            Salt = salt,
            HashCodigo = hash,
            Rol = RolEstacion.SoloEscucha,
            UsosMaximos = UsosPorDefecto,
            CreadaEn = ahora,
            CaducaEn = ahora + duracion,
            Etiqueta = string.IsNullOrWhiteSpace(etiqueta) ? "Invitado" : etiqueta.Trim(),
            LimitesSdrJson = JsonSerializer.Serialize(limites, _json)
        };

        _almacen.Agregar(new InvitacionConPermisos(invitacion, MatrizPermisos.PermisosBase(RolEstacion.SoloEscucha)));
        return new InvitacionCreadaSdr(Convertir(invitacion, limites), codigo);
    }

    /// <inheritdoc />
    public ResultadoValidacionInvitacion Validar(string token)
    {
        string prefijo = GeneradorCodigoInvitacion.Prefijo(token);
        if (prefijo.Length == 0 || token.Length > 128)
        {
            return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
        }

        lock (_bloqueo)
        {
            foreach (InvitacionConPermisos c in _almacen.BuscarPorPrefijo(prefijo))
            {
                if (!GeneradorCodigoInvitacion.Verificar(token, c.Invitacion.Salt, c.Invitacion.HashCodigo))
                {
                    continue;
                }

                if (!c.Permisos.Contains(PermisoEstacion.EscucharSdr))
                {
                    return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
                }

                EstadoInvitacion estado = c.Invitacion.Usar(token, _reloj.GetUtcNow());
                switch (estado)
                {
                    case EstadoInvitacion.Vigente:
                        _almacen.Actualizar(c.Invitacion);
                        return new ResultadoValidacionInvitacion(true, Convertir(c.Invitacion, LeerLimites(c.Invitacion)), null);
                    case EstadoInvitacion.Caducada:
                        return new ResultadoValidacionInvitacion(false, null, "Invitacion caducada.");
                    case EstadoInvitacion.Revocada:
                        return new ResultadoValidacionInvitacion(false, null, "Invitacion revocada.");
                    case EstadoInvitacion.Agotada:
                        return new ResultadoValidacionInvitacion(false, null, "Invitacion agotada.");
                    default:
                        return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
                }
            }
        }

        return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
    }

    /// <inheritdoc />
    public bool Revocar(string id)
    {
        if (!Guid.TryParse(id, out Guid guid))
        {
            return false;
        }

        bool nueva = false;
        lock (_bloqueo)
        {
            InvitacionConPermisos? c = _almacen.Listar().FirstOrDefault(x => x.Invitacion.Id == guid);
            if (c is null)
            {
                return false;
            }

            if (!c.Invitacion.Revocada)
            {
                c.Invitacion.Revocada = true;
                _almacen.Actualizar(c.Invitacion);
                nueva = true;
            }
        }

        if (nueva)
        {
            InvitacionRevocada?.Invoke(guid.ToString("N"));
        }

        return true;
    }

    /// <inheritdoc />
    public bool EstaRevocada(string id)
        => Guid.TryParse(id, out Guid guid) && _almacen.Listar().Any(x => x.Invitacion.Id == guid && x.Invitacion.Revocada);

    /// <inheritdoc />
    public IReadOnlyList<InvitacionSdr> Listar()
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        return _almacen.Listar()
            .Where(c => c.Permisos.Contains(PermisoEstacion.EscucharSdr) && c.Invitacion.Estado(ahora) == EstadoInvitacion.Vigente)
            .Select(c => Convertir(c.Invitacion, LeerLimites(c.Invitacion)))
            .ToList();
    }

    private LimitesComparticionSdr LeerLimites(InvitacionEstacion invitacion)
    {
        if (!string.IsNullOrWhiteSpace(invitacion.LimitesSdrJson))
        {
            try
            {
                LimitesComparticionSdr? l = JsonSerializer.Deserialize<LimitesComparticionSdr>(invitacion.LimitesSdrJson, _json);
                if (l is not null)
                {
                    return l;
                }
            }
            catch (JsonException)
            {
                // Datos danados: se usan los limites por defecto (los mas conservadores).
            }
        }

        return _limitesPorDefecto();
    }

    private static InvitacionSdr Convertir(InvitacionEstacion i, LimitesComparticionSdr limites)
        => new(i.Id.ToString("N"), i.Etiqueta, i.CreadaEn, i.CaducaEn, limites);
}

/// <summary>Almacen de invitaciones en memoria (pruebas y entornos sin archivo).</summary>
public sealed class AlmacenInvitacionesMemoria : IAlmacenInvitacionesEstacion
{
    private readonly object _bloqueo = new();
    private readonly List<InvitacionConPermisos> _lista = new();

    /// <summary>Crea el almacen.</summary>
    /// <param name="estacionId">Estacion.</param>
    public AlmacenInvitacionesMemoria(Guid? estacionId = null)
    {
        EstacionId = estacionId ?? Guid.NewGuid();
    }

    /// <inheritdoc />
    public Guid EstacionId { get; }

    /// <inheritdoc />
    public IReadOnlyList<InvitacionConPermisos> BuscarPorPrefijo(string prefijo)
    {
        lock (_bloqueo)
        {
            return _lista.Where(i => i.Invitacion.Prefijo == prefijo).ToList();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<InvitacionConPermisos> Listar()
    {
        lock (_bloqueo)
        {
            return _lista.ToList();
        }
    }

    /// <inheritdoc />
    public void Agregar(InvitacionConPermisos invitacion)
    {
        lock (_bloqueo)
        {
            _lista.Add(invitacion);
        }
    }

    /// <inheritdoc />
    public void Actualizar(InvitacionEstacion invitacion)
    {
        // En memoria la entidad ya es la guardada.
    }
}

/// <summary>
/// Almacen de invitaciones locales en <c>invitaciones-estacion-local.json</c>: SOLO hash, sal, prefijo, caducidad y contadores (nunca el
/// codigo). La revocacion y los usos sobreviven a un reinicio.
/// </summary>
public sealed class AlmacenInvitacionesJson : IAlmacenInvitacionesEstacion
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private sealed record Fila(InvitacionEstacion Invitacion, List<string> Permisos);

    private readonly string _ruta;
    private readonly object _bloqueo = new();
    private readonly List<InvitacionConPermisos> _lista = new();
    private readonly TimeProvider _reloj;

    /// <summary>Crea el almacen.</summary>
    /// <param name="ruta">Ruta del archivo.</param>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="reloj">Reloj para descartar las caducadas (null = sistema).</param>
    public AlmacenInvitacionesJson(string ruta, Guid estacionId, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _ruta = ruta ?? throw new ArgumentNullException(nameof(ruta));
        EstacionId = estacionId;
        if (File.Exists(ruta))
        {
            try
            {
                List<Fila>? filas = JsonSerializer.Deserialize<List<Fila>>(File.ReadAllText(ruta), _json);
                foreach (Fila f in filas ?? [])
                {
                    HashSet<PermisoEstacion> permisos = new();
                    foreach (string p in f.Permisos)
                    {
                        if (Enum.TryParse(p, out PermisoEstacion pe) && Enum.IsDefined(pe))
                        {
                            permisos.Add(pe);
                        }
                    }

                    _lista.Add(new InvitacionConPermisos(f.Invitacion, permisos));
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Archivo danado: se empieza vacio (las invitaciones ya entregadas dejan de valer, que es lo seguro).
                _lista.Clear();
            }
        }
    }

    /// <inheritdoc />
    public Guid EstacionId { get; }

    /// <inheritdoc />
    public IReadOnlyList<InvitacionConPermisos> BuscarPorPrefijo(string prefijo)
    {
        lock (_bloqueo)
        {
            return _lista.Where(i => i.Invitacion.Prefijo == prefijo).ToList();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<InvitacionConPermisos> Listar()
    {
        lock (_bloqueo)
        {
            return _lista.ToList();
        }
    }

    /// <inheritdoc />
    public void Agregar(InvitacionConPermisos invitacion)
    {
        lock (_bloqueo)
        {
            _lista.Add(invitacion);
            Guardar();
        }
    }

    /// <inheritdoc />
    public void Actualizar(InvitacionEstacion invitacion)
    {
        lock (_bloqueo)
        {
            Guardar();
        }
    }

    private void Guardar()
    {
        // Se descartan las que caducaron hace mas de un dia (ya no pueden valer aunque no estuvieran revocadas).
        DateTimeOffset limite = _reloj.GetUtcNow().AddDays(-1);
        _lista.RemoveAll(i => i.Invitacion.CaducaEn < limite);
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        List<Fila> filas = _lista.Select(i => new Fila(i.Invitacion, i.Permisos.Select(p => p.ToString()).ToList())).ToList();
        string temporal = _ruta + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(filas, _json), new UTF8Encoding(false));
        File.Move(temporal, _ruta, true);
    }
}
