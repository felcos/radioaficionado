using System.Security.Cryptography;
using System.Text;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>
/// Credenciales locales con permisos (<c>credenciales-locales.json</c>): prefijo, suma SHA-256 con sal, permisos, fechas y propietario; el valor
/// completo se muestra una sola vez al crearla y no se guarda. Mismo patron que las claves de API de la web publica.
/// </summary>
/// <remarks>
/// <para>Valor: <c>ra_</c> + prefijo de 8 caracteres + <c>_</c> + secreto aleatorio de 256 bits (base64url). Al ser un secreto de alta entropia basta una
/// suma con sal (no hace falta un derivador lento) y la comparacion se hace en tiempo constante.</para>
/// <para>Revocacion: surte efecto al instante en este proceso; otros procesos (Escritorio, CLI en el mismo equipo) la ven en menos de 2 s porque
/// se vigila la fecha del fichero.</para>
/// </remarks>
public sealed class AlmacenCredencialesLocales : IAlmacenCredencialesLocales
{
    /// <summary>Nombre del fichero.</summary>
    public const string NombreFichero = "credenciales-locales.json";

    /// <summary>Prefijo de todo valor de credencial.</summary>
    public const string PrefijoValor = "ra_";

    private static readonly TimeSpan _vigilancia = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _anotarUso = TimeSpan.FromMinutes(1);

    private readonly string _ruta;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly IRegistroAuditoriaConfig? _auditoria;
    private readonly object _cerrojo = new();
    private List<Registro> _lista = [];
    private DateTime _fechaFichero = DateTime.MinValue;
    private DateTimeOffset _ultimaComprobacion = DateTimeOffset.MinValue;
    private bool _cargado;

    /// <summary>Crea el almacen.</summary>
    /// <param name="carpetaDatos">Carpeta de datos.</param>
    /// <param name="reloj">Reloj (nulo: hora UTC real).</param>
    /// <param name="auditoria">Registro de cambios (opcional).</param>
    public AlmacenCredencialesLocales(string carpetaDatos, Func<DateTimeOffset>? reloj = null, IRegistroAuditoriaConfig? auditoria = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _ruta = Path.Combine(carpetaDatos, NombreFichero);
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
        _auditoria = auditoria;
    }

    /// <inheritdoc />
    public async Task<CredencialCreada> CrearAsync(string nombre, IReadOnlyCollection<string> permisos, string? propietario = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);
        ArgumentNullException.ThrowIfNull(permisos);
        string? desconocido = permisos.FirstOrDefault(p => !PermisosLocales.Existe(p));
        if (desconocido is not null)
        {
            throw new ArgumentException("Permiso desconocido: " + desconocido, nameof(permisos));
        }

        List<string> concedidos = permisos.Distinct(StringComparer.Ordinal).ToList();
        if (concedidos.Count == 0)
        {
            concedidos.Add(PermisosLocales.Lectura);
        }

        string prefijo = Base64Url(RandomNumberGenerator.GetBytes(6))[..8];
        string secreto = Base64Url(RandomNumberGenerator.GetBytes(32));
        string valor = PrefijoValor + prefijo + "_" + secreto;
        byte[] sal = RandomNumberGenerator.GetBytes(16);
        Registro registro = new()
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Nombre = nombre.Trim().Length > 80 ? nombre.Trim()[..80] : nombre.Trim(),
            Prefijo = prefijo,
            Sal = Convert.ToBase64String(sal),
            Suma = Suma(sal, valor),
            Permisos = concedidos,
            Creada = _reloj(),
            Propietario = propietario
        };

        lock (_cerrojo)
        {
            Cargar(forzar: true);
            // Las revocadas de hace mas de 30 dias ya no sirven de nada (la sesion local crea una nueva en cada arranque).
            _lista.RemoveAll(x => x.Revocada && _reloj() - x.Creada > TimeSpan.FromDays(30));
            _lista.Add(registro);
            Guardar();
        }

        await Anotar("credencial", "Creada " + registro.Prefijo + " (" + string.Join(",", concedidos) + ")", ct).ConfigureAwait(false);
        return new CredencialCreada(Publico(registro), valor);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<CredencialLocal>> ListarAsync(CancellationToken ct = default)
    {
        lock (_cerrojo)
        {
            Cargar(forzar: true);
            return Task.FromResult<IReadOnlyList<CredencialLocal>>(_lista.Select(Publico).ToList());
        }
    }

    /// <inheritdoc />
    public async Task<bool> RevocarAsync(string id, CancellationToken ct = default)
    {
        string? prefijo = null;
        lock (_cerrojo)
        {
            Cargar(forzar: true);
            Registro? r = _lista.FirstOrDefault(x => x.Id == id && !x.Revocada);
            if (r is null)
            {
                return false;
            }

            r.Revocada = true;
            prefijo = r.Prefijo;
            Guardar();
        }

        await Anotar("credencial", "Revocada " + prefijo, ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<int> RevocarDePropietarioAsync(string propietario, CancellationToken ct = default)
    {
        int revocadas;
        lock (_cerrojo)
        {
            Cargar(forzar: true);
            List<Registro> afectadas = _lista.Where(x => x.Propietario == propietario && !x.Revocada).ToList();
            afectadas.ForEach(x => x.Revocada = true);
            revocadas = afectadas.Count;
            if (revocadas > 0)
            {
                Guardar();
            }
        }

        if (revocadas > 0)
        {
            await Anotar("credencial", "Revocadas " + revocadas + " de " + propietario, ct).ConfigureAwait(false);
        }

        return revocadas;
    }

    /// <inheritdoc />
    public EstadoCredencial Validar(string? valor, string permiso)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return EstadoCredencial.NoPresentada;
        }

        string v = valor.Trim();
        if (v.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            v = v[7..].Trim();
        }

        if (!v.StartsWith(PrefijoValor, StringComparison.Ordinal) || v.Length < PrefijoValor.Length + 8 + 1 + 20)
        {
            return EstadoCredencial.Invalida;
        }

        string prefijo = v.Substring(PrefijoValor.Length, 8);
        lock (_cerrojo)
        {
            Cargar(forzar: false);
            foreach (Registro r in _lista.Where(x => x.Prefijo == prefijo))
            {
                byte[] sal = Convert.FromBase64String(r.Sal);
                if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Suma(sal, v)), Encoding.ASCII.GetBytes(r.Suma)))
                {
                    continue;
                }

                if (r.Revocada)
                {
                    return EstadoCredencial.Invalida;
                }

                DateTimeOffset ahora = _reloj();
                if (r.UltimoUso is null || ahora - r.UltimoUso > _anotarUso)
                {
                    r.UltimoUso = ahora;
                    try
                    {
                        Guardar();
                    }
                    catch (IOException)
                    {
                        // Anotar el ultimo uso es informativo: si el fichero esta ocupado no se rechaza la peticion.
                    }
                }

                return r.Permisos.Contains(permiso, StringComparer.Ordinal) ? EstadoCredencial.Valida : EstadoCredencial.SinPermiso;
            }
        }

        return EstadoCredencial.Invalida;
    }

    private void Cargar(bool forzar)
    {
        DateTimeOffset ahora = _reloj();
        if (_cargado && !forzar && ahora - _ultimaComprobacion < _vigilancia)
        {
            return;
        }

        _ultimaComprobacion = ahora;
        DateTime fecha = File.Exists(_ruta) ? File.GetLastWriteTimeUtc(_ruta) : DateTime.MinValue;
        if (_cargado && fecha == _fechaFichero)
        {
            return;
        }

        _lista = FicheroJson.Leer<List<Registro>>(_ruta, () => []);
        _fechaFichero = fecha;
        _cargado = true;
    }

    private void Guardar()
    {
        FicheroJson.Escribir(_ruta, _lista);
        _fechaFichero = File.GetLastWriteTimeUtc(_ruta);
    }

    private Task Anotar(string tipo, string detalle, CancellationToken ct) => _auditoria is null ? Task.CompletedTask : _auditoria.RegistrarAsync(tipo, detalle, "sistema", ct);

    private static CredencialLocal Publico(Registro r) => new(r.Id, r.Nombre, r.Prefijo, r.Permisos.AsReadOnly(), r.Creada, r.UltimoUso, r.Revocada, r.Propietario);

    private static string Suma(byte[] sal, string valor)
    {
        byte[] entrada = new byte[sal.Length + Encoding.UTF8.GetByteCount(valor)];
        Buffer.BlockCopy(sal, 0, entrada, 0, sal.Length);
        Encoding.UTF8.GetBytes(valor, 0, valor.Length, entrada, sal.Length);
        return Convert.ToHexString(SHA256.HashData(entrada)).ToLowerInvariant();
    }

    private static string Base64Url(byte[] datos) => Convert.ToBase64String(datos).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class Registro
    {
        /// <summary>Identificador unico de la credencial.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Nombre descriptivo de la credencial.</summary>
        public string Nombre { get; set; } = string.Empty;

        /// <summary>Prefijo visible de la credencial para identificarla sin revelar el secreto.</summary>
        public string Prefijo { get; set; } = string.Empty;

        /// <summary>Sal aleatoria usada al calcular la suma de verificacion del secreto.</summary>
        public string Sal { get; set; } = string.Empty;

        /// <summary>Suma de verificacion (hash) del secreto; nunca se guarda el secreto en claro.</summary>
        public string Suma { get; set; } = string.Empty;

        /// <summary>Permisos concedidos a la credencial.</summary>
        public List<string> Permisos { get; set; } = [];

        /// <summary>Fecha de creacion de la credencial.</summary>
        public DateTimeOffset Creada { get; set; }

        /// <summary>Fecha del ultimo uso, o nulo si nunca se ha usado.</summary>
        public DateTimeOffset? UltimoUso { get; set; }

        /// <summary>Indica si la credencial esta revocada y ya no es valida.</summary>
        public bool Revocada { get; set; }

        /// <summary>Propietario de la credencial, o nulo si no tiene.</summary>
        public string? Propietario { get; set; }
    }
}
