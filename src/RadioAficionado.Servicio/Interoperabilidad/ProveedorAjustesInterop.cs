using System.Net;
using System.Text.Json;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>
/// Copia en memoria de los ajustes de interoperabilidad y de los datos de la estacion propia. Evita leer el fichero JSON en cada
/// mensaje y avisa de los cambios para que los servicios de red se reconfiguren.
/// </summary>
public sealed class ProveedorAjustesInterop
{
    private static readonly JsonSerializerOptions _opcionesJson = new() { WriteIndented = false };
    private readonly IServicioConfiguracion _configuracion;
    private readonly ILogger<ProveedorAjustesInterop> _logger;
    private readonly SemaphoreSlim _guardado = new(1, 1);
    private volatile ConfiguracionInteroperabilidad _interop = new();
    private volatile string _indicativo = string.Empty;
    private volatile string _localizador = string.Empty;

    /// <summary>Se produce cuando cambian los ajustes (tras guardar o recargar).</summary>
    public event EventHandler? Cambiado;

    /// <summary>Crea el proveedor.</summary>
    /// <param name="configuracion">Servicio de configuracion JSON.</param>
    /// <param name="logger">Registro.</param>
    public ProveedorAjustesInterop(IServicioConfiguracion configuracion, ILogger<ProveedorAjustesInterop> logger)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Ajustes actuales (copia de trabajo; no se debe mutar).</summary>
    public ConfiguracionInteroperabilidad Interop => _interop;

    /// <summary>Indicativo propio de la configuracion de estacion.</summary>
    public string IndicativoPropio => _indicativo;

    /// <summary>Localizador propio de la configuracion de estacion.</summary>
    public string LocalizadorPropio => _localizador;

    /// <summary>Recarga los ajustes desde el fichero.</summary>
    /// <param name="ct">Cancelacion.</param>
    public async Task RecargarAsync(CancellationToken ct = default)
    {
        try
        {
            ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
            Aplicar(completa);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudieron cargar los ajustes de interoperabilidad; se mantienen los actuales.");
        }
    }

    /// <summary>Modifica los ajustes, los valida, los guarda y avisa del cambio.</summary>
    /// <param name="mutar">Cambio a aplicar sobre una copia.</param>
    /// <param name="ct">Cancelacion.</param>
    public async Task GuardarAsync(Action<ConfiguracionInteroperabilidad> mutar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutar);
        await _guardado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
            mutar(completa.Interoperabilidad);
            Normalizar(completa.Interoperabilidad);
            await _configuracion.GuardarAsync(completa, ct).ConfigureAwait(false);
            Aplicar(completa);
        }
        finally
        {
            _guardado.Release();
        }
    }

    /// <summary>Serializa una seccion para detectar si cambio (por ejemplo para reiniciar solo el UDP).</summary>
    /// <param name="seccion">Seccion a serializar.</param>
    public static string Huella(object seccion)
    {
        return JsonSerializer.Serialize(seccion, _opcionesJson);
    }

    /// <summary>
    /// Valida los ajustes. Devuelve el campo y el motivo del primer problema, o null si son validos.
    /// </summary>
    /// <param name="ajustes">Ajustes a validar.</param>
    public static string? Validar(ConfiguracionInteroperabilidad ajustes)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        ConfiguracionUdpWsjtx udp = ajustes.Udp;

        if (udp.Destinos.Count > 8)
        {
            return "udp.destinos: maximo 8 destinos";
        }

        foreach (string destino in udp.Destinos)
        {
            if (!DestinoUdp.IntentarAnalizar(destino, out _))
            {
                return $"udp.destinos: '{destino}' no es una direccion IP y un puerto validos (ejemplo 127.0.0.1:2237)";
            }
        }

        if (udp.PuertoReceptor is < ConfiguracionUdpWsjtx.PuertoMinimo or > ConfiguracionUdpWsjtx.PuertoMaximo)
        {
            return "udp.puertoReceptor: debe estar entre 1024 y 65535";
        }

        if (udp.EsquemaMaximo is not (2 or 3))
        {
            return "udp.esquemaMaximo: debe ser 2 o 3";
        }

        if (udp.MaxDatagramasPorSegundo is < 1 or > 10_000)
        {
            return "udp.maxDatagramasPorSegundo: debe estar entre 1 y 10000";
        }

        if (udp.MaxBytesDatagrama is < 64 or > 65_507)
        {
            return "udp.maxBytesDatagrama: debe estar entre 64 y 65507";
        }

        if (udp.ToleranciaDuplicadoMin is < 0 or > 120)
        {
            return "udp.toleranciaDuplicadoMin: debe estar entre 0 y 120";
        }

        if (udp.MulticastActivo && !(IPAddress.TryParse(udp.GrupoMulticast, out IPAddress? grupo) && IsMulticast(grupo)))
        {
            return "udp.grupoMulticast: debe ser una direccion multicast (224.0.0.0 a 239.255.255.255)";
        }

        if (ajustes.Roster.CaducidadMin is < 1 or > 120)
        {
            return "roster.caducidadMin: debe estar entre 1 y 120";
        }

        if (ajustes.Roster.Alertas.MaximoPorMinuto is < 1 or > 60)
        {
            return "roster.alertas.maximoPorMinuto: debe estar entre 1 y 60";
        }

        if (ajustes.Mapa.EdadMaxMin is < 1 or > 240)
        {
            return "mapa.edadMaxMin: debe estar entre 1 y 240";
        }

        if (ajustes.Mapa.ColorPor is not ("necesidad" or "banda"))
        {
            return "mapa.colorPor: debe ser 'necesidad' o 'banda'";
        }

        if (!DestinoUdp.IntentarAnalizar(ajustes.N1mm.DestinoEmision, out _))
        {
            return "n1mm.destinoEmision: no es una direccion IP y un puerto validos";
        }

        if (ajustes.N1mm.PuertoRecepcion is < ConfiguracionUdpWsjtx.PuertoMinimo or > ConfiguracionUdpWsjtx.PuertoMaximo)
        {
            return "n1mm.puertoRecepcion: debe estar entre 1024 y 65535";
        }

        if (ajustes.Wavelog.TamanoLote is < 1 or > 500)
        {
            return "wavelog.tamanoLote: debe estar entre 1 y 500";
        }

        if (ajustes.Wavelog.MaximoIntentos is < 1 or > 20 || ajustes.Wavelog.EsperaInicialSeg is < 1 or > 3600 || ajustes.Wavelog.EsperaMaximaSeg is < 1 or > 86_400)
        {
            return "wavelog: intentos de 1 a 20 y esperas de 1 s a 24 h";
        }

        if (ajustes.Adif.Perfil is not ("generico" or "log4om" or "wsjtx" or "n1mm"))
        {
            return "adif.perfil: debe ser generico, log4om, wsjtx o n1mm";
        }

        return null;
    }

    private static bool IsMulticast(IPAddress direccion)
    {
        byte[] bytes = direccion.GetAddressBytes();
        return bytes.Length == 4 && bytes[0] is >= 224 and <= 239;
    }

    private static void Normalizar(ConfiguracionInteroperabilidad ajustes)
    {
        ajustes.Udp.Destinos = ajustes.Udp.Destinos.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct(StringComparer.Ordinal).ToList();
        ajustes.Roster.Presets = ajustes.Roster.Presets
            .Where(p => !string.IsNullOrWhiteSpace(p.Nombre))
            .GroupBy(p => p.Nombre.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .Take(50)
            .ToList();
        foreach (PresetRoster preset in ajustes.Roster.Presets)
        {
            preset.Nombre = preset.Nombre.Trim();
            if (preset.Nombre.Length > 60)
            {
                preset.Nombre = preset.Nombre[..60];
            }
        }
    }

    private void Aplicar(ConfiguracionCompleta completa)
    {
        _interop = completa.Interoperabilidad ?? new ConfiguracionInteroperabilidad();
        _indicativo = completa.Estacion.IndicativoPropio ?? string.Empty;
        _localizador = completa.Estacion.Localizador ?? string.Empty;
        Cambiado?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Un destino UDP "direccion:puerto" ya analizado.</summary>
public static class DestinoUdp
{
    /// <summary>Analiza un destino con direccion IPv4 (o "localhost") y puerto de 1 a 65535.</summary>
    /// <param name="texto">Texto "direccion:puerto".</param>
    /// <param name="destino">Destino analizado.</param>
    public static bool IntentarAnalizar(string? texto, out IPEndPoint destino)
    {
        destino = new IPEndPoint(IPAddress.Loopback, 0);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        string limpio = texto.Trim();
        int separador = limpio.LastIndexOf(':');
        if (separador <= 0 || separador == limpio.Length - 1)
        {
            return false;
        }

        string direccion = limpio[..separador];
        if (!int.TryParse(limpio[(separador + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int puerto) || puerto is < 1 or > 65535)
        {
            return false;
        }

        IPAddress? ip;
        if (string.Equals(direccion, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            ip = IPAddress.Loopback;
        }
        else if (!IPAddress.TryParse(direccion, out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return false;
        }

        destino = new IPEndPoint(ip, puerto);
        return true;
    }
}
