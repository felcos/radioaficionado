using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Packet;

/// <summary>
/// Configuracion de Packet y APRS por radio en <c>packet.json</c> (local, sin secretos, escritura atomica). Si el fichero esta danado se conserva
/// una copia y se vuelve a los valores por defecto (todo desactivado).
/// </summary>
public sealed class RepositorioConfiguracionPacket
{
    private static readonly JsonSerializerOptions _opciones = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly string _ruta;
    private readonly object _cerrojo = new();
    private ConfiguracionPacket _actual;

    /// <summary>Crea el repositorio y carga el fichero.</summary>
    /// <param name="ruta">Ruta de <c>packet.json</c>.</param>
    public RepositorioConfiguracionPacket(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("Falta la ruta.", nameof(ruta)) : ruta;
        _actual = Cargar();
    }

    /// <summary>Se dispara tras guardar una configuracion nueva.</summary>
    public event Action? Cambiada;

    /// <summary>Configuracion vigente (instancia compartida: no modificar sin <see cref="Guardar"/>).</summary>
    public ConfiguracionPacket Actual
    {
        get
        {
            lock (_cerrojo)
            {
                return _actual;
            }
        }
    }

    /// <summary>Guarda una configuracion ya validada y la hace vigente.</summary>
    /// <param name="configuracion">Configuracion nueva.</param>
    public void Guardar(ConfiguracionPacket configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        lock (_cerrojo)
        {
            string? carpeta = Path.GetDirectoryName(_ruta);
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            string temporal = _ruta + ".tmp";
            File.WriteAllText(temporal, JsonSerializer.Serialize(configuracion, _opciones), new UTF8Encoding(false));
            File.Move(temporal, _ruta, overwrite: true);
            _actual = configuracion;
        }

        Cambiada?.Invoke();
    }

    /// <summary>Copia profunda de la configuracion vigente (para editarla y validarla antes de guardar).</summary>
    /// <returns>Copia.</returns>
    public ConfiguracionPacket Copiar()
    {
        return JsonSerializer.Deserialize<ConfiguracionPacket>(JsonSerializer.Serialize(Actual, _opciones), _opciones) ?? new ConfiguracionPacket();
    }

    private ConfiguracionPacket Cargar()
    {
        try
        {
            if (!File.Exists(_ruta))
            {
                return new ConfiguracionPacket();
            }

            ConfiguracionPacket? leida = JsonSerializer.Deserialize<ConfiguracionPacket>(File.ReadAllText(_ruta, Encoding.UTF8), _opciones);
            if (leida is null || ValidadorConfiguracionPacket.Validar(leida).Count > 0)
            {
                throw new JsonException("Configuracion de Packet no valida.");
            }

            return leida;
        }
        catch (Exception excepcion) when (excepcion is IOException or JsonException or UnauthorizedAccessException)
        {
            try
            {
                if (File.Exists(_ruta))
                {
                    File.Move(_ruta, _ruta + ".danado-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture), overwrite: true);
                }
            }
            catch (IOException)
            {
                // Sin importancia.
            }

            return new ConfiguracionPacket();
        }
    }
}

/// <summary>
/// Datos de la estacion y del radio para el controlador de transmision. Las propiedades leen una instantanea que refresca
/// <see cref="ActualizarAsync"/> (la llama la tarea de fondo): asi no se bloquea ninguna transmision esperando a un fichero.
/// </summary>
public sealed class ProveedorEstacionPacket : IProveedorEstacionPacket
{
    private readonly IServicioConfiguracion _configuracion;
    private readonly ServicioEstadoOperacion? _operacion;
    private volatile Instantanea _datos = new(string.Empty, RegionItu.Region1, NivelLicencia.Basico, 100, null, null);
    private long _frecuenciaHz;
    private volatile bool _hayRadio;

    private sealed record Instantanea(string Indicativo, RegionItu Region, NivelLicencia Nivel, double Potencia, double? Latitud, double? Longitud);

    /// <summary>Crea el proveedor.</summary>
    /// <param name="configuracion">Configuracion de la aplicacion.</param>
    /// <param name="operacion">Estado de operacion del radio (null en pruebas).</param>
    public ProveedorEstacionPacket(IServicioConfiguracion configuracion, ServicioEstadoOperacion? operacion)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _operacion = operacion;
    }

    /// <inheritdoc />
    public string Indicativo => _datos.Indicativo;

    /// <inheritdoc />
    public RegionItu Region => _datos.Region;

    /// <inheritdoc />
    public NivelLicencia Nivel => _datos.Nivel;

    /// <inheritdoc />
    public double PotenciaMaximaVatios => _datos.Potencia;

    /// <inheritdoc />
    public double? Latitud => _datos.Latitud;

    /// <inheritdoc />
    public double? Longitud => _datos.Longitud;

    /// <inheritdoc />
    public long? FrecuenciaRadioHz => _hayRadio ? Interlocked.Read(ref _frecuenciaHz) : null;

    /// <summary>Refresca la instantanea de la estacion y del radio.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task ActualizarAsync(CancellationToken ct = default)
    {
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        ConfiguracionEstacion estacion = completa.Estacion;
        Coordenadas? ubicacion = UbicacionEstacion.Resolver(estacion);
        _datos = new Instantanea(
            (estacion.IndicativoPropio ?? string.Empty).Trim().ToUpperInvariant(),
            estacion.RegionItu,
            estacion.NivelLicencia,
            estacion.PotenciaMaximaVatios <= 0 ? 100 : estacion.PotenciaMaximaVatios,
            ubicacion?.Latitud,
            ubicacion?.Longitud);

        if (_operacion is not null)
        {
            _hayRadio = _operacion.Conectado;
            Interlocked.Exchange(ref _frecuenciaHz, _operacion.FrecuenciaHz);
        }
    }
}
