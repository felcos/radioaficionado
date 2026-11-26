using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Calidad;
using RadioAficionado.Nativo.ModosDigitales.Sintetico;

namespace RadioAficionado.Servicio.Calidad;

/// <summary>Perfil de rendimiento de la decodificacion.</summary>
public enum PerfilRendimiento
{
    /// <summary>Menos pasadas, menos CPU (profundidad 1).</summary>
    Ahorro = 0,

    /// <summary>Equilibrado (profundidad 2).</summary>
    Normal = 1,

    /// <summary>Maxima sensibilidad (profundidad 3).</summary>
    Maxima = 2
}

/// <summary>Ajustes persistentes de la decodificacion: motor por modo, perfil y umbral de sugerencia.</summary>
/// <param name="MotorPorModo">Motor elegido por modo (nombre del modo a motor).</param>
/// <param name="Perfil">Perfil de rendimiento.</param>
/// <param name="UmbralSugerenciaPuntos">Puntos porcentuales a partir de los que se sugiere cambiar de motor.</param>
/// <param name="CarpetaWsjtx">Carpeta de WSJT-X configurada por el usuario (opcional, validada).</param>
/// <param name="CarpetaWav">Carpeta de grabaciones por defecto (opcional, validada).</param>
public sealed record AjustesCalidad(
    IReadOnlyDictionary<string, MotorDecodificacion> MotorPorModo,
    PerfilRendimiento Perfil,
    double UmbralSugerenciaPuntos,
    string? CarpetaWsjtx,
    string? CarpetaWav)
{
    /// <summary>Ajustes por defecto: decodificador propio en todos los modos, perfil normal, umbral de 5 puntos.</summary>
    public static AjustesCalidad PorDefecto { get; } = new(new Dictionary<string, MotorDecodificacion>(), PerfilRendimiento.Normal, SugeridorMotor.UmbralPorDefecto, null, null);

    /// <summary>Profundidad del motor externo segun el perfil.</summary>
    public int Profundidad => Perfil switch { PerfilRendimiento.Ahorro => 1, PerfilRendimiento.Normal => 2, _ => 3 };
}

/// <summary>Solicitud de medicion desde la API.</summary>
/// <param name="Titulo">Titulo del informe.</param>
/// <param name="Material"><c>real</c>, <c>sintetico</c> o <c>ambos</c>.</param>
/// <param name="Modos">Modos a medir (por defecto FT8).</param>
/// <param name="MaximoPeriodos">Maximo de periodos reales.</param>
/// <param name="CasosPorNivel">Casos sinteticos por nivel de SNR.</param>
/// <param name="SnrMinimo">SNR minimo del sintetico.</param>
/// <param name="SnrMaximo">SNR maximo del sintetico.</param>
/// <param name="Paso">Paso en dB.</param>
/// <param name="Densidades">Senales superpuestas por periodo sintetico.</param>
/// <param name="Profundidad">Profundidad del motor externo (1 a 3); nulo para la del perfil.</param>
/// <param name="ReferenciaViva">Medir tambien contra la referencia viva.</param>
/// <param name="CarpetaWav">Carpeta de grabaciones (nulo para la configurada o la de WSJT-X).</param>
public sealed record SolicitudMedicion(
    string? Titulo,
    string? Material,
    IReadOnlyList<string>? Modos,
    int? MaximoPeriodos,
    int? CasosPorNivel,
    int? SnrMinimo,
    int? SnrMaximo,
    int? Paso,
    IReadOnlyList<int>? Densidades,
    int? Profundidad,
    bool? ReferenciaViva,
    string? CarpetaWav);

/// <summary>Estado de la medicion en curso o de la ultima.</summary>
/// <param name="Estado"><c>inactiva</c>, <c>en_curso</c>, <c>terminada</c>, <c>cancelada</c> o <c>error</c>.</param>
/// <param name="Fase">Fase actual.</param>
/// <param name="Hecho">Unidades hechas.</param>
/// <param name="Total">Unidades totales.</param>
/// <param name="Detalle">Detalle.</param>
/// <param name="IdInforme">Identificador del informe terminado.</param>
/// <param name="Error">Codigo de error si fallo.</param>
public sealed record EstadoMedicion(string Estado, string? Fase, int Hecho, int Total, string? Detalle, string? IdInforme, string? Error);

/// <summary>Mensaje devuelto al decodificar un WAV suelto.</summary>
/// <param name="Texto">Texto.</param>
/// <param name="FrecuenciaHz">Frecuencia de audio.</param>
/// <param name="Snr">SNR.</param>
/// <param name="DeltaTiempo">DT.</param>
/// <param name="Fuentes">Fuentes que lo decodificaron.</param>
public sealed record MensajeWavDto(string Texto, int FrecuenciaHz, int Snr, double DeltaTiempo, IReadOnlyList<string> Fuentes);

/// <summary>Resultado de decodificar un WAV suelto.</summary>
/// <param name="Mensajes">Mensajes sin duplicados.</param>
/// <param name="Avisos">Avisos (codigos): motor no disponible, fallo...</param>
public sealed record ResultadoWavSuelto(IReadOnlyList<MensajeWavDto> Mensajes, IReadOnlyList<string> Avisos);

/// <summary>
/// Servicio de calidad de decodificadores del Servicio local: detecta el motor externo, ejecuta mediciones en segundo plano (una a la
/// vez), guarda informes y gestiona los ajustes.
/// </summary>
public sealed class ServicioCalidad : IDisposable
{
    /// <summary>Texto de licencia mostrado al activar el motor externo.</summary>
    public const string AvisoLicencia = "WSJT-X se distribuye con licencia GNU GPL 3.0. Esta aplicacion lo usa solo como programa aparte ya instalado por usted (jt9, wsprd, ft8code): no lo incluye, no lo enlaza y no lo redistribuye.";

    private static readonly Regex _idPeriodo = new(@"^\d{6}_\d{6}$", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly IRegistroDecodificadores _registro;
    private readonly string _carpeta;
    private readonly ILogger<ServicioCalidad> _logger;
    private readonly IComprobadorRelojSistema? _reloj;
    private readonly EjecutorProcesos _ejecutor = new();
    private readonly object _bloqueo = new();
    private readonly SemaphoreSlim _cargaMotor = new(1, 1);
    private readonly Func<string?> _carpetaWsjtxConfigurada;
    private InstalacionWsjtx? _instalacion;
    private bool _detectado;
    private MotorExternoWsjtx? _motor;
    private CancellationTokenSource? _cancelacion;
    private Task? _tareaMedicion;
    private EstadoMedicion _medicion = new("inactiva", null, 0, 0, null, null, null);
    private readonly bool _detectarEnRutasHabituales;
    private readonly Func<ConfiguracionMedicion, IProgress<ProgresoMedicion>, CancellationToken, Task<ResultadoBanco>>? _ejecutorMedicion;
    private AjustesCalidad _ajustes;

    /// <summary>Crea el servicio.</summary>
    /// <param name="registro">Registro de decodificadores propios.</param>
    /// <param name="carpetaDatos">Carpeta de datos de la aplicacion.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="reloj">Comprobador del reloj del sistema (opcional).</param>
    /// <param name="detectarEnRutasHabituales">False para buscar WSJT-X solo en la carpeta configurada (pruebas).</param>
    /// <param name="ejecutorMedicion">Sustituto del banco de pruebas real (pruebas).</param>
    public ServicioCalidad(
        IRegistroDecodificadores registro,
        string carpetaDatos,
        ILogger<ServicioCalidad> logger,
        IComprobadorRelojSistema? reloj = null,
        bool detectarEnRutasHabituales = true,
        Func<ConfiguracionMedicion, IProgress<ProgresoMedicion>, CancellationToken, Task<ResultadoBanco>>? ejecutorMedicion = null)
    {
        _detectarEnRutasHabituales = detectarEnRutasHabituales;
        _ejecutorMedicion = ejecutorMedicion;
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _carpeta = Path.Combine(carpetaDatos ?? throw new ArgumentNullException(nameof(carpetaDatos)), "calidad");
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj;
        Directory.CreateDirectory(_carpeta);
        Informes = new AlmacenInformes(Path.Combine(_carpeta, "informes"));
        Historial = new AlmacenHistorialWsjtxJson(Path.Combine(_carpeta, "historial"));
        _ajustes = CargarAjustes();
        _carpetaWsjtxConfigurada = () => _ajustes.CarpetaWsjtx;
    }

    /// <summary>Almacen de informes.</summary>
    public AlmacenInformes Informes { get; }

    /// <summary>Almacen del historial importado.</summary>
    public IAlmacenHistorialWsjtx Historial { get; }

    /// <summary>Ajustes actuales.</summary>
    public AjustesCalidad Ajustes => _ajustes;

    /// <summary>Estado de la medicion.</summary>
    public EstadoMedicion Medicion
    {
        get
        {
            lock (_bloqueo)
            {
                return _medicion;
            }
        }
    }

    private string RutaAjustes => Path.Combine(_carpeta, "ajustes.json");

    private AjustesCalidad CargarAjustes()
    {
        try
        {
            return File.Exists(RutaAjustes) ? JsonSerializer.Deserialize<AjustesCalidad>(File.ReadAllText(RutaAjustes), _json) ?? AjustesCalidad.PorDefecto : AjustesCalidad.PorDefecto;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "No se pudieron leer los ajustes de calidad; se usan los de fabrica.");
            return AjustesCalidad.PorDefecto;
        }
    }

    /// <summary>Guarda los ajustes tras validarlos (rutas locales absolutas, perfil y umbral dentro de rango).</summary>
    /// <param name="ajustes">Ajustes nuevos.</param>
    /// <param name="error">Codigo del error de validacion.</param>
    /// <returns>True si se guardaron.</returns>
    public bool GuardarAjustes(AjustesCalidad ajustes, out string? error)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        error = null;
        if (!Enum.IsDefined(ajustes.Perfil) || ajustes.UmbralSugerenciaPuntos is < 0 or > 100)
        {
            error = "ajustes_fuera_de_rango";
            return false;
        }

        if (ajustes.MotorPorModo.Any(p => !Enum.TryParse(p.Key, true, out ModoOperacion _) || !Enum.IsDefined(p.Value)))
        {
            error = "modo_o_motor_no_valido";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(ajustes.CarpetaWsjtx) && !RutaCarpetaLocalValida(ajustes.CarpetaWsjtx))
        {
            error = "carpeta_wsjtx_no_valida";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(ajustes.CarpetaWav) && !RutaCarpetaLocalValida(ajustes.CarpetaWav))
        {
            error = "carpeta_wav_no_valida";
            return false;
        }

        bool cambiaMotor = !string.Equals(ajustes.CarpetaWsjtx, _ajustes.CarpetaWsjtx, StringComparison.Ordinal);
        _ajustes = ajustes with { CarpetaWsjtx = string.IsNullOrWhiteSpace(ajustes.CarpetaWsjtx) ? null : ajustes.CarpetaWsjtx, CarpetaWav = string.IsNullOrWhiteSpace(ajustes.CarpetaWav) ? null : ajustes.CarpetaWav };
        File.WriteAllText(RutaAjustes, JsonSerializer.Serialize(_ajustes, _json));
        if (cambiaMotor)
        {
            lock (_bloqueo)
            {
                _detectado = false;
            }
        }

        return true;
    }

    /// <summary>Indica si una ruta es de una carpeta local absoluta existente (nunca de red ni relativa).</summary>
    /// <param name="ruta">Ruta.</param>
    /// <returns>True si es valida.</returns>
    public static bool RutaCarpetaLocalValida(string? ruta) =>
        !string.IsNullOrWhiteSpace(ruta)
        && !ruta.StartsWith(@"\\", StringComparison.Ordinal)
        && !ruta.StartsWith("//", StringComparison.Ordinal)
        && !ruta.Contains('\0', StringComparison.Ordinal)
        && Path.IsPathFullyQualified(ruta)
        && Directory.Exists(ruta);

    /// <summary>Carpeta de grabaciones efectiva: la configurada o la de WSJT-X del usuario.</summary>
    /// <returns>Ruta o nulo si no existe ninguna.</returns>
    public string? CarpetaWavPorDefecto()
    {
        if (RutaCarpetaLocalValida(_ajustes.CarpetaWav))
        {
            return _ajustes.CarpetaWav;
        }

        string guardadas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WSJT-X", "save");
        return Directory.Exists(guardadas) ? guardadas : null;
    }

    /// <summary>Detecta (y cachea) la instalacion de WSJT-X.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Instalacion o nulo.</returns>
    public async Task<InstalacionWsjtx?> DetectarInstalacionAsync(CancellationToken ct = default)
    {
        await _cargaMotor.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_detectado)
            {
                DetectorInstalacionWsjtx detector = new(_ejecutor, _carpetaWsjtxConfigurada, _detectarEnRutasHabituales);
                _instalacion = await detector.DetectarAsync(ct).ConfigureAwait(false);
                _motor = new MotorExternoWsjtx(_ejecutor, _instalacion, null, 2);
                _detectado = true;
            }

            return _instalacion;
        }
        finally
        {
            _cargaMotor.Release();
        }
    }

    /// <summary>Motor externo actual (detecta si hace falta).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Motor.</returns>
    public async Task<MotorExternoWsjtx> ObtenerMotorAsync(CancellationToken ct = default)
    {
        await DetectarInstalacionAsync(ct).ConfigureAwait(false);
        return _motor!;
    }

    private string RutaVersionVista => Path.Combine(_carpeta, "version-motor-vista.txt");

    /// <summary>Estado del motor externo, con aviso de licencia y de cambio de version.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Objeto anonimo serializable.</returns>
    public async Task<object> EstadoMotorAsync(CancellationToken ct = default)
    {
        MotorExternoWsjtx motor = await ObtenerMotorAsync(ct).ConfigureAwait(false);
        string? vista = File.Exists(RutaVersionVista) ? (await File.ReadAllTextAsync(RutaVersionVista, ct).ConfigureAwait(false)).Trim() : null;
        string? actual = motor.VersionDetectada;
        bool cambio = motor.Disponibilidad.Disponible && !string.IsNullOrWhiteSpace(vista) && !string.Equals(vista, actual, StringComparison.Ordinal);
        return new
        {
            disponible = motor.Disponibilidad.Disponible,
            motivo = motor.Disponibilidad.Motivo,
            version = actual,
            carpeta = _instalacion?.Carpeta,
            modos = motor.ModosSoportados.Select(m => m.ToString()).ToList(),
            licencia = AvisoLicencia,
            versionCambiada = cambio,
            versionAnterior = cambio ? vista : null,
            versionProbada = "2.7.0"
        };
    }

    /// <summary>Marca la version actual del motor como vista (descarta el aviso de cambio).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task MarcarVersionVistaAsync(CancellationToken ct = default)
    {
        MotorExternoWsjtx motor = await ObtenerMotorAsync(ct).ConfigureAwait(false);
        if (motor.VersionDetectada is not null)
        {
            await File.WriteAllTextAsync(RutaVersionVista, motor.VersionDetectada, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Capacidad de cada decodificador propio (nada se cuenta como cero: aparece con su estado).</summary>
    /// <returns>Lista de modos con su capacidad y motivo.</returns>
    public IReadOnlyList<object> CapacidadesPropias() =>
        _registro.ObtenerTodos()
            .OrderBy(d => d.Modo.ToString(), StringComparer.Ordinal)
            .Select(d => d is IDecodificadorAutodescrito a
                ? (object)new { modo = d.Modo.ToString(), capacidad = a.Capacidad.ToString(), motivo = a.MotivoCapacidad }
                : new { modo = d.Modo.ToString(), capacidad = CapacidadDecodificacion.MensajesCompletos.ToString(), motivo = (string?)null })
            .ToList();

    /// <summary>Comprueba el reloj del equipo (umbral de 1 s para decodificar).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado del reloj.</returns>
    public async Task<object> EstadoRelojAsync(CancellationToken ct = default)
    {
        if (_reloj is null)
        {
            return new { comprobado = false, motivo = "sin_comprobador" };
        }

        ResultadoReloj r = await _reloj.ComprobarAsync(ct).ConfigureAwait(false);
        if (!r.Disponible || r.Desfase is null)
        {
            return new { comprobado = false, motivo = r.Error ?? "sin_servidor_de_hora" };
        }

        double segundos = Math.Round(r.Desfase.Value.TotalSeconds, 3);
        return new { comprobado = true, desfaseSegundos = segundos, excedeUmbral = Math.Abs(segundos) > 1.0, umbralSegundos = 1.0, servidor = r.Servidor };
    }

    /// <summary>Inicia una medicion en segundo plano.</summary>
    /// <param name="solicitud">Parametros.</param>
    /// <param name="error">Codigo del error de validacion.</param>
    /// <returns>True si arranco; false si hay otra en curso (<c>medicion_en_curso</c>) o los parametros no son validos.</returns>
    public bool IniciarMedicion(SolicitudMedicion solicitud, out string? error)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        error = null;
        string material = (solicitud.Material ?? "sintetico").ToLowerInvariant();
        if (material is not ("real" or "sintetico" or "ambos"))
        {
            error = "material_no_valido";
            return false;
        }

        List<ModoOperacion> modos = new();
        foreach (string nombre in solicitud.Modos is { Count: > 0 } ? solicitud.Modos : new[] { "FT8" })
        {
            if (!Enum.TryParse(nombre, true, out ModoOperacion modo) || !Enum.IsDefined(modo))
            {
                error = "modo_no_valido";
                return false;
            }

            modos.Add(modo);
        }

        int casos = solicitud.CasosPorNivel ?? 4;
        int snrMin = solicitud.SnrMinimo ?? -26;
        int snrMax = solicitud.SnrMaximo ?? -10;
        int paso = solicitud.Paso ?? 2;
        int maximo = solicitud.MaximoPeriodos ?? 40;
        IReadOnlyList<int> densidades = solicitud.Densidades is { Count: > 0 } ? solicitud.Densidades : new[] { 1 };
        if (casos is < 1 or > 100 || snrMin < -40 || snrMax > 10 || snrMin > snrMax || paso is < 1 or > 10 || maximo is < 1 or > 600 || densidades.Any(d => d is < 1 or > 30) || solicitud.Profundidad is < 1 or > 3)
        {
            error = "parametros_fuera_de_rango";
            return false;
        }

        string? carpetaWav = null;
        if (material is "real" or "ambos")
        {
            carpetaWav = string.IsNullOrWhiteSpace(solicitud.CarpetaWav) ? CarpetaWavPorDefecto() : solicitud.CarpetaWav;
            if (!RutaCarpetaLocalValida(carpetaWav))
            {
                error = "carpeta_wav_no_valida";
                return false;
            }
        }

        lock (_bloqueo)
        {
            if (_medicion.Estado == "en_curso")
            {
                error = "medicion_en_curso";
                return false;
            }

            _cancelacion = new CancellationTokenSource();
            _medicion = new EstadoMedicion("en_curso", "preparacion", 0, 0, null, null, null);
            CancellationToken ct = _cancelacion.Token;
            ConfiguracionMedicion configuracion = new(
                string.IsNullOrWhiteSpace(solicitud.Titulo) ? "Medicion " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : solicitud.Titulo.Trim()[..Math.Min(80, solicitud.Titulo.Trim().Length)],
                carpetaWav,
                material is "sintetico" or "ambos",
                new ConfiguracionSintetico(ModoOperacion.FT8, snrMin, snrMax, paso, casos, 1, 12345),
                densidades,
                modos,
                solicitud.ReferenciaViva ?? true,
                maximo,
                solicitud.Profundidad ?? 3,
                2);
            _tareaMedicion = Task.Run(() => EjecutarMedicionAsync(configuracion, ct));
        }

        return true;
    }

    private async Task EjecutarMedicionAsync(ConfiguracionMedicion configuracion, CancellationToken ct)
    {
        try
        {
            Progress<ProgresoMedicion> progreso = new(p =>
            {
                lock (_bloqueo)
                {
                    if (_medicion.Estado == "en_curso")
                    {
                        _medicion = new EstadoMedicion("en_curso", p.Fase, p.Hecho, p.Total, p.Detalle, null, null);
                    }
                }
            });

            ResultadoBanco resultado;
            if (_ejecutorMedicion is not null)
            {
                resultado = await _ejecutorMedicion(configuracion, progreso, ct).ConfigureAwait(false);
            }
            else
            {
                MotorExternoWsjtx motor = await ObtenerMotorAsync(ct).ConfigureAwait(false);
                CodificadorTonosFt8Externo codificador = new(_ejecutor, _instalacion);
                BancoDePruebas banco = new(_registro, motor, new GeneradorMaterialSintetico(codificador), Historial);
                resultado = await banco.MedirAsync(configuracion, progreso, ct).ConfigureAwait(false);
            }

            await Informes.GuardarAsync(resultado.Informe.Id, resultado.Informe.ToJson(), CancellationToken.None).ConfigureAwait(false);
            lock (_bloqueo)
            {
                _medicion = new EstadoMedicion("terminada", "informe", 1, 1, null, resultado.Informe.Id, null);
            }
        }
        catch (OperationCanceledException)
        {
            lock (_bloqueo)
            {
                _medicion = new EstadoMedicion("cancelada", null, 0, 0, null, null, null);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallo la medicion de calidad.");
            lock (_bloqueo)
            {
                _medicion = new EstadoMedicion("error", null, 0, 0, null, null, "error_interno");
            }
        }
    }

    /// <summary>Cancela la medicion en curso (termina tambien sus procesos externos).</summary>
    /// <returns>True si habia una medicion en curso.</returns>
    public bool CancelarMedicion()
    {
        lock (_bloqueo)
        {
            if (_medicion.Estado != "en_curso")
            {
                return false;
            }

            _cancelacion?.Cancel();
            return true;
        }
    }

    /// <summary>Espera a que termine la medicion en curso (para pruebas y cierre ordenado).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task EsperarMedicionAsync(CancellationToken ct = default)
    {
        Task? tarea;
        lock (_bloqueo)
        {
            tarea = _tareaMedicion;
        }

        if (tarea is not null)
        {
            await tarea.WaitAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Compara un dia concreto del historial importado con lo que decodifica la aplicacion sobre la grabacion de ese periodo.</summary>
    /// <param name="dia">Dia (UTC).</param>
    /// <param name="carpetaWav">Carpeta de grabaciones (nulo para la de por defecto).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Informe guardado, o nulo si no hay carpeta valida.</returns>
    public async Task<InformeCalidad?> CompararDiaAsync(DateOnly dia, string? carpetaWav, CancellationToken ct = default)
    {
        string? carpeta = string.IsNullOrWhiteSpace(carpetaWav) ? CarpetaWavPorDefecto() : carpetaWav;
        if (!RutaCarpetaLocalValida(carpeta))
        {
            return null;
        }

        MotorExternoWsjtx motor = await ObtenerMotorAsync(ct).ConfigureAwait(false);
        BancoDePruebas banco = new(_registro, motor, null, Historial);
        ConfiguracionMedicion cfg = new(
            "Dia " + dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            carpeta,
            false,
            new ConfiguracionSintetico(),
            new[] { 1 },
            new[] { ModoOperacion.FT8 },
            true,
            600,
            _ajustes.Profundidad,
            2,
            null,
            ComparadorDecodificaciones.ToleranciaHzPorDefecto,
            dia);
        ResultadoBanco resultado = await banco.MedirAsync(cfg, null, ct).ConfigureAwait(false);
        await Informes.GuardarAsync(resultado.Informe.Id, resultado.Informe.ToJson(), ct).ConfigureAwait(false);
        return resultado.Informe;
    }

    /// <summary>Decodifica un WAV suelto (arrastrado a la pantalla) con el motor elegido, sin necesidad de radio.</summary>
    /// <param name="contenido">Bytes del WAV.</param>
    /// <param name="modo">Modo digital.</param>
    /// <param name="motorElegido">Motor elegido.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Mensajes sin duplicados y avisos.</returns>
    /// <exception cref="InvalidDataException">Si el WAV no es PCM de 16 bits mono.</exception>
    public async Task<ResultadoWavSuelto> DecodificarWavSueltoAsync(byte[] contenido, ModoOperacion modo, MotorDecodificacion motorElegido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        AudioWav audio = FormatoWav.Interpretar(contenido);
        string id = DateTime.UtcNow.ToString("yyMMdd_HHmmss", CultureInfo.InvariantCulture);
        Dictionary<string, IReadOnlyList<MensajeReferencia>> porFuente = new();
        List<string> avisos = new();

        if (motorElegido is MotorDecodificacion.Propio or MotorDecodificacion.Ambos)
        {
            IDecodificadorDigital? decodificador = _registro.ObtenerPorModo(modo);
            if (decodificador is null)
            {
                avisos.Add("sin_decodificador_propio");
            }
            else if (decodificador is IDecodificadorAutodescrito a && a.Capacidad != CapacidadDecodificacion.MensajesCompletos)
            {
                avisos.Add("propio_" + (a.Capacidad == CapacidadDecodificacion.SoloSimbolos ? "solo_simbolos" : "no_disponible") + ":" + a.MotivoCapacidad);
            }
            else if (audio.TasaHz != decodificador.TasaDeMuestreoRequeridaHz)
            {
                avisos.Add("tasa_no_esperada");
            }
            else
            {
                porFuente[FuentesMedicion.Propio] = await BancoDePruebas.DecodificarAudioPropioAsync(decodificador, modo, audio, id, ct).ConfigureAwait(false);
            }
        }

        if (motorElegido is MotorDecodificacion.ExternoWsjtx or MotorDecodificacion.Ambos)
        {
            MotorExternoWsjtx motor = await ObtenerMotorAsync(ct).ConfigureAwait(false);
            if (!motor.Disponibilidad.Disponible)
            {
                avisos.Add("motor_externo_no_disponible:" + motor.Disponibilidad.Motivo);
            }
            else if (!motor.ModosSoportados.Contains(modo))
            {
                avisos.Add("modo_no_soportado_por_el_motor_externo");
            }
            else
            {
                string carpeta = Path.Combine(Path.GetTempPath(), "ra-wav-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(carpeta);
                    string ruta = Path.Combine(carpeta, id + ".wav");
                    await File.WriteAllBytesAsync(ruta, contenido, ct).ConfigureAwait(false);
                    ResultadoMotorExterno r = await motor.DecodificarAsync(ruta, modo, _ajustes.Profundidad, ct).ConfigureAwait(false);
                    if (r.Fallo)
                    {
                        avisos.Add("motor_externo_fallo:" + r.Motivo);
                    }
                    else
                    {
                        porFuente[FuentesMedicion.Externo] = r.Mensajes;
                    }
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(carpeta))
                        {
                            Directory.Delete(carpeta, true);
                        }
                    }
                    catch (IOException)
                    {
                        // Carpeta temporal propia: no cambia el resultado.
                    }
                }
            }
        }

        IReadOnlyList<MensajeFusionado> fusionados = FusionadorDecodificaciones.Fusionar(porFuente);
        List<MensajeWavDto> mensajes = fusionados
            .OrderBy(f => f.Mensaje.FrecuenciaHz)
            .Select(f => new MensajeWavDto(f.Mensaje.Texto, f.Mensaje.FrecuenciaHz, f.Mensaje.Snr, f.Mensaje.DeltaTiempo, f.Fuentes))
            .ToList();
        return new ResultadoWavSuelto(mensajes, avisos);
    }

    /// <summary>Lee el audio de un periodo de la carpeta de grabaciones configurada (el identificador se valida: sin rutas arbitrarias).</summary>
    /// <param name="idPeriodo">Periodo <c>YYMMDD_HHMMSS</c>.</param>
    /// <returns>Ruta del WAV o nulo.</returns>
    public string? RutaAudioDePeriodo(string idPeriodo)
    {
        string? carpeta = CarpetaWavPorDefecto();
        if (carpeta is null || !_idPeriodo.IsMatch(idPeriodo))
        {
            return null;
        }

        string ruta = Path.Combine(carpeta, idPeriodo + ".wav");
        return File.Exists(ruta) ? ruta : null;
    }

    /// <summary>Calcula un espectro medio de un periodo (potencia relativa en dB, 0 a 3000 Hz) para mostrar junto al informe.</summary>
    /// <param name="ruta">Ruta del WAV.</param>
    /// <param name="bins">Numero de divisiones.</param>
    /// <returns>Magnitudes normalizadas de 0 a 1.</returns>
    public static IReadOnlyList<double> Espectro(string ruta, int bins = 300)
    {
        AudioWav audio = FormatoWav.Leer(ruta);
        int n = Math.Min(audio.Muestras.Length, audio.TasaHz * 15);
        double[] potencia = new double[bins];
        int bloque = 4096;
        int pasos = Math.Max(1, n / bloque);
        for (int b = 0; b < bins; b++)
        {
            double f = (b + 0.5) * 3000.0 / bins;
            double k = 2.0 * Math.Cos(2.0 * Math.PI * f / audio.TasaHz);
            double acumulada = 0;
            for (int p = 0; p < pasos; p += 3)
            {
                double s1 = 0;
                double s2 = 0;
                int inicio = p * bloque;
                int fin = Math.Min(inicio + bloque, n);
                for (int i = inicio; i < fin; i++)
                {
                    double s0 = audio.Muestras[i] + (k * s1) - s2;
                    s2 = s1;
                    s1 = s0;
                }

                acumulada += (s1 * s1) + (s2 * s2) - (k * s1 * s2);
            }

            potencia[b] = acumulada;
        }

        double maximo = potencia.Max();
        double minimo = potencia.Where(x => x > 0).DefaultIfEmpty(1).Min();
        if (maximo <= 0)
        {
            return potencia.Select(_ => 0.0).ToList();
        }

        double rango = Math.Max(1e-9, Math.Log10(maximo / minimo));
        return potencia.Select(x => x <= 0 ? 0.0 : Math.Round(Math.Log10(x / minimo) / rango, 3)).ToList();
    }

    private string RutaCasosDorados => Path.Combine(_carpeta, "casos-dorados.json");

    /// <summary>Lee los casos dorados guardados.</summary>
    /// <returns>Casos dorados.</returns>
    public IReadOnlyList<CasoDorado> CasosDorados()
    {
        try
        {
            return File.Exists(RutaCasosDorados) ? JsonSerializer.Deserialize<List<CasoDorado>>(File.ReadAllText(RutaCasosDorados), _json) ?? new List<CasoDorado>() : new List<CasoDorado>();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new List<CasoDorado>();
        }
    }

    /// <summary>Marca un periodo como caso dorado: debe decodificarse siempre.</summary>
    /// <param name="caso">Caso.</param>
    /// <param name="error">Codigo de error.</param>
    /// <returns>True si se guardo.</returns>
    public bool AnadirCasoDorado(CasoDorado caso, out string? error)
    {
        ArgumentNullException.ThrowIfNull(caso);
        error = null;
        if (!_idPeriodo.IsMatch(caso.IdPeriodo ?? string.Empty) || string.IsNullOrWhiteSpace(caso.Texto) || caso.Texto.Length > 60
            || !Enum.TryParse(caso.Modo, true, out ModoOperacion _) || caso.Fuente is not (FuentesMedicion.Propio or FuentesMedicion.Externo))
        {
            error = "caso_dorado_no_valido";
            return false;
        }

        List<CasoDorado> casos = CasosDorados().ToList();
        CasoDorado normal = caso with { Modo = caso.Modo.ToUpperInvariant(), Texto = NormalizadorMensajes.Normalizar(caso.Texto) };
        if (!casos.Contains(normal))
        {
            casos.Add(normal);
            File.WriteAllText(RutaCasosDorados, JsonSerializer.Serialize(casos, _json));
        }

        return true;
    }

    /// <summary>Verifica un informe contra los casos dorados guardados y los umbrales del repositorio (si existen).</summary>
    /// <param name="informe">Informe.</param>
    /// <param name="rutaUmbrales">Ruta de <c>umbrales-calidad.json</c> (opcional).</param>
    /// <returns>Incumplimientos.</returns>
    public IReadOnlyList<IncumplimientoUmbral> Verificar(InformeCalidad informe, string? rutaUmbrales = null)
    {
        UmbralesCalidad umbrales = !string.IsNullOrWhiteSpace(rutaUmbrales) && File.Exists(rutaUmbrales) ? UmbralesCalidad.DeJson(File.ReadAllText(rutaUmbrales)) : UmbralesCalidad.Vacio;
        UmbralesCalidad combinados = umbrales with { CasosDorados = umbrales.CasosDorados.Concat(CasosDorados()).Distinct().ToList() };
        return VerificadorUmbrales.Verificar(informe, combinados);
    }

    /// <summary>Termina las tareas y los procesos externos.</summary>
    public void Dispose()
    {
        lock (_bloqueo)
        {
            _cancelacion?.Cancel();
        }

        try
        {
            _tareaMedicion?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // La tarea ya estaba cancelada o fallo: el cierre continua.
        }

        _motor?.Dispose();
        _ejecutor.Dispose();
        _cargaMotor.Dispose();
    }
}
