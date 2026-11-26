using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Compartido.Comandos;

namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Eventos que pueden anunciarse por voz (sintesis del navegador, sin servicios en linea).
/// </summary>
/// <param name="Llamada">Llamada recibida (alguien llama a la estacion).</param>
/// <param name="Mensaje">Mensaje recibido (Winlink, packet, chat).</param>
/// <param name="AlertaDx">Alerta del DX Cluster o de una entidad necesitada.</param>
/// <param name="Transmision">Cambio a transmision y vuelta a recepcion.</param>
public sealed record EventosVoz(bool Llamada = true, bool Mensaje = true, bool AlertaDx = true, bool Transmision = true);

/// <summary>
/// Preferencias de accesibilidad de la app de casa que no son de apariencia (tema, tamano de texto, densidad y movimiento ya viven en
/// <c>ConfiguracionGeneral</c>): anuncios para lector de pantalla, avisos por voz, perfil de bajo consumo y atajos de teclado. Se guardan
/// como <c>accesibilidad.json</c> en la carpeta de datos de la aplicacion.
/// </summary>
/// <param name="Version">Version del formato.</param>
/// <param name="Anuncios">Si se anuncian por lector de pantalla los cambios de estado (por defecto si).</param>
/// <param name="AvisosVoz">Si se hablan los eventos clave con la voz del sistema (por defecto no).</param>
/// <param name="Voz">Que eventos se hablan.</param>
/// <param name="BajoConsumo">Si esta activo el perfil de bajo consumo.</param>
/// <param name="Atajos">Esquemas de atajos de teclado.</param>
public sealed record PreferenciasAccesibilidad(
    int Version = PreferenciasAccesibilidad.VersionFormato,
    bool Anuncios = true,
    bool AvisosVoz = false,
    EventosVoz? Voz = null,
    bool BajoConsumo = false,
    ConfiguracionAtajos? Atajos = null)
{
    /// <summary>Version actual del formato.</summary>
    public const int VersionFormato = 1;

    /// <summary>Tamano maximo del fichero de preferencias (128 KB).</summary>
    public const int TamanoMaximoBytes = 131072;

    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    /// <summary>Preferencias por defecto.</summary>
    public static PreferenciasAccesibilidad PorDefecto => new(VersionFormato, true, false, new EventosVoz(), false, null);

    /// <summary>Eventos de voz (nunca nulo).</summary>
    [JsonIgnore]
    public EventosVoz EventosDeVoz => Voz ?? new EventosVoz();

    /// <summary>Perfil de consumo efectivo.</summary>
    [JsonIgnore]
    public PerfilConsumo Perfil => PerfilConsumo.Para(BajoConsumo);

    /// <summary>
    /// Lee unas preferencias desde JSON de forma tolerante: un fichero ilegible, vacio o demasiado grande devuelve los valores por defecto, y los
    /// atajos pasan por la misma validacion que la importacion (los invalidos se descartan).
    /// </summary>
    /// <param name="json">Contenido del fichero.</param>
    /// <returns>Preferencias validas, nunca nulo.</returns>
    public static PreferenciasAccesibilidad Leer(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > TamanoMaximoBytes)
        {
            return PorDefecto;
        }

        try
        {
            PreferenciasAccesibilidad? leidas = JsonSerializer.Deserialize<PreferenciasAccesibilidad>(json, _json);
            if (leidas is null || leidas.Version > VersionFormato)
            {
                return PorDefecto;
            }

            ConfiguracionAtajos? atajos = leidas.Atajos is null ? null : GestorAtajos.Desde(leidas.Atajos).Instantanea();
            return leidas with { Version = VersionFormato, Voz = leidas.EventosDeVoz, Atajos = atajos };
        }
        catch (JsonException)
        {
            return PorDefecto;
        }
    }

    /// <summary>
    /// Serializa las preferencias.
    /// </summary>
    /// <returns>Texto JSON.</returns>
    public string Escribir()
    {
        return JsonSerializer.Serialize(this with { Version = VersionFormato, Voz = EventosDeVoz }, _json);
    }

    /// <summary>
    /// Catalogo de comandos como JSON para el navegador (identificador, nombre, ambito, ruta y atajo normalizado por defecto). La serializacion
    /// escapa los caracteres peligrosos, por lo que puede incrustarse en una etiqueta <c>script</c> de tipo <c>application/json</c>.
    /// </summary>
    /// <param name="nombre">Resuelve el nombre localizado de cada comando.</param>
    /// <returns>Texto JSON.</returns>
    public static string CatalogoComoJson(Func<ComandoInterfaz, string> nombre)
    {
        ArgumentNullException.ThrowIfNull(nombre);
        IEnumerable<FilaCatalogo> filas = CatalogoComandos.Todos.Select(c => new FilaCatalogo(
            c.Id,
            nombre(c),
            c.Ambito == AmbitoComando.Global ? "global" : "operacion",
            c.Ruta,
            NormalizadorAtajo.Normalizar(c.Atajo)));
        return JsonSerializer.Serialize(filas, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }

    private sealed record FilaCatalogo(string Id, string Nombre, string Ambito, string? Ruta, string? Atajo);
}
