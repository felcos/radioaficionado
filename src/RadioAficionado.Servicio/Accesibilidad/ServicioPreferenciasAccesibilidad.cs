using System.Text.Json;
using RadioAficionado.Compartido.Accesibilidad;
using RadioAficionado.Compartido.Comandos;

namespace RadioAficionado.Servicio.Accesibilidad;

/// <summary>
/// Estado de accesibilidad que recibe el navegador: preferencias de anuncios, voz y consumo, mas el esquema de atajos activo ya resuelto
/// (atajo efectivo de cada comando) y el catalogo de comandos. Las reglas de atajos viven en <see cref="GestorAtajos"/> (una sola copia); el
/// script solo las consulta.
/// </summary>
/// <param name="Anuncios">Anuncios para lector de pantalla activos.</param>
/// <param name="AvisosVoz">Avisos por voz activos.</param>
/// <param name="Voz">Eventos que se hablan.</param>
/// <param name="BajoConsumo">Perfil de bajo consumo activo.</param>
/// <param name="Perfil">Parametros del perfil efectivo.</param>
/// <param name="Atajos">Atajos.</param>
public sealed record EstadoAccesibilidadDto(bool Anuncios, bool AvisosVoz, EventosVoz Voz, bool BajoConsumo, PerfilConsumo Perfil, EstadoAtajosDto Atajos);

/// <summary>
/// Estado de los atajos para el navegador.
/// </summary>
/// <param name="Activo">Esquema activo.</param>
/// <param name="Esquemas">Nombres de los esquemas (el primero es el de fabrica, de solo lectura).</param>
/// <param name="Efectivos">Atajo normalizado de cada comando (null si no tiene).</param>
/// <param name="Conflictos">Conflictos del esquema activo.</param>
public sealed record EstadoAtajosDto(string Activo, IReadOnlyList<string> Esquemas, IReadOnlyDictionary<string, string?> Efectivos, IReadOnlyList<ConflictoAtajo> Conflictos);

/// <summary>
/// Guarda y sirve las preferencias de accesibilidad (<c>accesibilidad.json</c> en la carpeta de datos). Lectura en memoria con cache; las
/// escrituras se serializan con un cerrojo y se hacen de forma atomica (fichero temporal y movimiento) para no dejar un JSON a medias si el
/// proceso se corta. Un fichero ilegible se trata como si no existiera (valores por defecto), nunca rompe el arranque.
/// </summary>
public sealed class ServicioPreferenciasAccesibilidad
{
    /// <summary>Nombre del fichero dentro de la carpeta de datos.</summary>
    public const string NombreFichero = "accesibilidad.json";

    private static readonly JsonSerializerOptions _jsonNavegador = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string _ruta;
    private readonly ILogger<ServicioPreferenciasAccesibilidad> _logger;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);
    private PreferenciasAccesibilidad? _cache;

    /// <summary>
    /// Crea el servicio.
    /// </summary>
    /// <param name="carpetaDatos">Carpeta donde se guarda <c>accesibilidad.json</c>.</param>
    /// <param name="logger">Registro.</param>
    public ServicioPreferenciasAccesibilidad(string carpetaDatos, ILogger<ServicioPreferenciasAccesibilidad> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _ruta = Path.Combine(carpetaDatos, NombreFichero);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Preferencias actuales (de la cache o leidas del disco).
    /// </summary>
    /// <returns>Las preferencias, nunca nulo.</returns>
    public PreferenciasAccesibilidad Obtener()
    {
        PreferenciasAccesibilidad? enCache = _cache;
        if (enCache is not null)
        {
            return enCache;
        }

        _cerrojo.Wait();
        try
        {
            _cache ??= LeerDeDisco();
            return _cache;
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <summary>
    /// Aplica un cambio sobre las preferencias y lo guarda de forma atomica.
    /// </summary>
    /// <param name="cambio">Funcion que recibe las preferencias actuales y devuelve las nuevas.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Las preferencias guardadas.</returns>
    public async Task<PreferenciasAccesibilidad> ActualizarAsync(Func<PreferenciasAccesibilidad, PreferenciasAccesibilidad> cambio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cambio);

        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _cache ??= LeerDeDisco();
            PreferenciasAccesibilidad nuevas = PreferenciasAccesibilidad.Leer(cambio(_cache).Escribir());
            string? carpeta = Path.GetDirectoryName(_ruta);
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            string temporal = _ruta + ".tmp";
            await File.WriteAllTextAsync(temporal, nuevas.Escribir(), ct).ConfigureAwait(false);
            File.Move(temporal, _ruta, overwrite: true);
            _cache = nuevas;
            return nuevas;
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <summary>
    /// Crea un gestor de atajos con el estado guardado.
    /// </summary>
    /// <returns>Gestor (copia: los cambios no se guardan hasta <see cref="GuardarAtajosAsync"/>).</returns>
    public GestorAtajos CrearGestor()
    {
        return GestorAtajos.Desde(Obtener().Atajos);
    }

    /// <summary>
    /// Guarda el estado de un gestor de atajos.
    /// </summary>
    /// <param name="gestor">Gestor modificado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Preferencias guardadas.</returns>
    public Task<PreferenciasAccesibilidad> GuardarAtajosAsync(GestorAtajos gestor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gestor);
        ConfiguracionAtajos instantanea = gestor.Instantanea();
        return ActualizarAsync(p => p with { Atajos = instantanea }, ct);
    }

    /// <summary>
    /// Estado completo para el navegador.
    /// </summary>
    /// <returns>El estado.</returns>
    public EstadoAccesibilidadDto ObtenerEstado()
    {
        PreferenciasAccesibilidad prefs = Obtener();
        return ComoEstado(prefs, GestorAtajos.Desde(prefs.Atajos));
    }

    /// <summary>
    /// Compone el estado para el navegador a partir de unas preferencias y un gestor.
    /// </summary>
    /// <param name="prefs">Preferencias.</param>
    /// <param name="gestor">Gestor de atajos.</param>
    /// <returns>El estado.</returns>
    public static EstadoAccesibilidadDto ComoEstado(PreferenciasAccesibilidad prefs, GestorAtajos gestor)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        ArgumentNullException.ThrowIfNull(gestor);
        EstadoAtajosDto atajos = new(gestor.Activo, gestor.Esquemas, gestor.Efectivos(), gestor.Conflictos());
        return new EstadoAccesibilidadDto(prefs.Anuncios, prefs.AvisosVoz, prefs.EventosDeVoz, prefs.BajoConsumo, prefs.Perfil, atajos);
    }

    /// <summary>
    /// Estado, catalogo de comandos y textos como JSON seguro para incrustar en una etiqueta <c>script</c> de tipo <c>application/json</c> (los
    /// caracteres peligrosos salen escapados por <see cref="JsonSerializer"/>).
    /// </summary>
    /// <param name="nombreComando">Resuelve el nombre localizado de cada comando.</param>
    /// <param name="textos">Textos localizados que usa el script (clave y valor).</param>
    /// <param name="indicativo">Indicativo propio de la estacion (para detectar llamadas dirigidas a ella).</param>
    /// <param name="cultura">Cultura activa.</param>
    /// <returns>Texto JSON.</returns>
    public string ComoJsonParaPagina(Func<ComandoInterfaz, string> nombreComando, IReadOnlyDictionary<string, string> textos, string indicativo, string cultura)
    {
        ArgumentNullException.ThrowIfNull(nombreComando);
        ArgumentNullException.ThrowIfNull(textos);

        string estado = JsonSerializer.Serialize(ObtenerEstado(), _jsonNavegador);
        string catalogo = PreferenciasAccesibilidad.CatalogoComoJson(nombreComando);
        string textosJson = JsonSerializer.Serialize(textos, _jsonNavegador);
        string indicativoJson = JsonSerializer.Serialize(indicativo ?? string.Empty, _jsonNavegador);
        string culturaJson = JsonSerializer.Serialize(cultura ?? "es", _jsonNavegador);
        return "{\"estado\":" + estado + ",\"catalogo\":" + catalogo + ",\"textos\":" + textosJson
            + ",\"indicativo\":" + indicativoJson + ",\"cultura\":" + culturaJson + "}";
    }

    private PreferenciasAccesibilidad LeerDeDisco()
    {
        try
        {
            if (!File.Exists(_ruta))
            {
                return PreferenciasAccesibilidad.PorDefecto;
            }

            FileInfo info = new(_ruta);
            if (info.Length > PreferenciasAccesibilidad.TamanoMaximoBytes)
            {
                _logger.LogWarning("accesibilidad.json supera el tamano maximo; se usan los valores por defecto.");
                return PreferenciasAccesibilidad.PorDefecto;
            }

            return PreferenciasAccesibilidad.Leer(File.ReadAllText(_ruta));
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo leer accesibilidad.json; se usan los valores por defecto.");
            return PreferenciasAccesibilidad.PorDefecto;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Sin permiso para leer accesibilidad.json; se usan los valores por defecto.");
            return PreferenciasAccesibilidad.PorDefecto;
        }
    }
}

/// <summary>Registro en DI de las preferencias de accesibilidad.</summary>
public static class ConfiguracionAccesibilidadServicio
{
    /// <summary>
    /// Registra <see cref="ServicioPreferenciasAccesibilidad"/> como singleton.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> fija la carpeta de datos, como el resto de servicios).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarAccesibilidad(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

        servicios.AddSingleton(sp => new ServicioPreferenciasAccesibilidad(carpeta, sp.GetRequiredService<ILogger<ServicioPreferenciasAccesibilidad>>()));
        return servicios;
    }
}
