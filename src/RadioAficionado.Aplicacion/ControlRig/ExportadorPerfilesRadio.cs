using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.ControlRig;

/// <summary>
/// Resultado de leer un archivo de perfiles.
/// </summary>
/// <param name="Perfiles">Perfiles listos para guardar (todos pendientes de aprobacion, sin puertos).</param>
/// <param name="Avisos">Avisos para el usuario (perfiles descartados, version distinta...).</param>
public sealed record ResultadoImportacionPerfiles(IReadOnlyList<PerfilRadio> Perfiles, IReadOnlyList<string> Avisos);

/// <summary>
/// Exporta e importa perfiles como archivo JSON, sin credenciales ni rutas locales.
/// </summary>
/// <remarks>
/// <para>Al exportar se quitan los puertos (son del equipo), el host de rigctld externo y los identificadores.</para>
/// <para>Al importar: tamano maximo, version conocida, como mucho 50 perfiles, nuevos identificadores, estado Pendiente (hay que aprobarlos en el PC de casa),
/// origen Importado y sin puertos. Un perfil con valores desconocidos se descarta con un aviso, no rompe la importacion.</para>
/// </remarks>
public static class ExportadorPerfilesRadio
{
    /// <summary>Identificador del formato del archivo.</summary>
    public const string Formato = "radioaficionado-perfiles-radio";

    /// <summary>Version del formato.</summary>
    public const int Version = 1;

    /// <summary>Tamano maximo aceptado al importar, en bytes.</summary>
    public const int TamanoMaximoBytes = 256 * 1024;

    /// <summary>Numero maximo de perfiles por archivo.</summary>
    public const int MaximoPerfiles = 50;

    private static readonly JsonSerializerOptions _opciones = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Exporta perfiles a JSON.
    /// </summary>
    /// <param name="perfiles">Perfiles a exportar.</param>
    /// <returns>Texto JSON.</returns>
    public static string Exportar(IEnumerable<PerfilRadio> perfiles)
    {
        ArgumentNullException.ThrowIfNull(perfiles);

        List<PerfilRadio> limpios = perfiles.Select(Sanear).ToList();
        ArchivoPerfiles archivo = new(Formato, Version, DateTimeOffset.UtcNow, limpios);
        return JsonSerializer.Serialize(archivo, _opciones);
    }

    /// <summary>
    /// Importa perfiles desde JSON.
    /// </summary>
    /// <param name="json">Contenido del archivo.</param>
    /// <returns>Perfiles y avisos.</returns>
    /// <exception cref="FormatException">Si el archivo no es valido (vacio, demasiado grande, formato o version desconocidos, JSON roto).</exception>
    public static ResultadoImportacionPerfiles Importar(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("El archivo esta vacio.");
        }

        if (System.Text.Encoding.UTF8.GetByteCount(json) > TamanoMaximoBytes)
        {
            throw new FormatException("El archivo es demasiado grande.");
        }

        JsonElement raiz;
        try
        {
            raiz = JsonDocument.Parse(json).RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new FormatException("El archivo no es un JSON valido.", ex);
        }

        if (raiz.ValueKind != JsonValueKind.Object
            || Buscar(raiz, "formato") is not { ValueKind: JsonValueKind.String } formato
            || formato.GetString() != Formato)
        {
            throw new FormatException("El archivo no es un archivo de perfiles de radio de RadioAficionado.");
        }

        List<string> avisos = new();
        JsonElement version = Buscar(raiz, "version");
        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int numeroVersion) || numeroVersion != Version)
        {
            throw new FormatException("La version del archivo no es compatible.");
        }

        JsonElement lista = Buscar(raiz, "perfiles");
        if (lista.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("El archivo no contiene la lista de perfiles.");
        }

        List<PerfilRadio> resultado = new();
        int indice = 0;
        foreach (JsonElement elemento in lista.EnumerateArray())
        {
            indice++;
            if (resultado.Count >= MaximoPerfiles)
            {
                avisos.Add($"Solo se importan los primeros {MaximoPerfiles} perfiles; el resto se ignora.");
                break;
            }

            try
            {
                PerfilRadio? perfil = elemento.Deserialize<PerfilRadio>(_opciones);
                if (perfil is null)
                {
                    avisos.Add($"El perfil {indice} esta vacio y se descarta.");
                    continue;
                }

                PerfilRadio preparado = PrepararImportado(perfil);
                if (preparado.MetodoPtt == MetodoPttPerfil.PinGpio && !OperatingSystem.IsLinux())
                {
                    avisos.Add($"El perfil {indice} usa el PTT por pin de la placa, que no esta disponible en este sistema: se importa inactivo hasta elegir otro metodo.");
                }

                resultado.Add(preparado);
            }
            catch (JsonException)
            {
                avisos.Add($"El perfil {indice} tiene valores no reconocidos y se descarta.");
            }
        }

        if (resultado.Count > 0)
        {
            avisos.Add("Los perfiles importados quedan pendientes de aprobacion en el PC de casa y sin puerto: elija el puerto de este equipo.");
        }

        return new ResultadoImportacionPerfiles(resultado, avisos);
    }

    private static JsonElement Buscar(JsonElement raiz, string nombre)
    {
        foreach (JsonProperty propiedad in raiz.EnumerateObject())
        {
            if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
            {
                return propiedad.Value;
            }
        }

        return default;
    }

    private static PerfilRadio Sanear(PerfilRadio perfil)
    {
        return perfil with
        {
            Id = Guid.Empty,
            Puerto = string.Empty,
            PuertoPtt = null,
            Ptt = (perfil.Ptt ?? ConfiguracionPtt.PorDefecto) with { Dispositivo = null },
            HostRigctld = "localhost",
            Estado = EstadoAprobacionPerfil.Pendiente
        };
    }

    private static PerfilRadio PrepararImportado(PerfilRadio perfil)
    {
        DateTimeOffset ahora = DateTimeOffset.UtcNow;
        string nombre = (perfil.Nombre ?? string.Empty).Trim();
        return perfil with
        {
            Id = Guid.NewGuid(),
            Nombre = nombre.Length == 0 ? "Perfil importado" : nombre,
            Puerto = string.Empty,
            PuertoPtt = null,
            Ptt = (perfil.Ptt ?? ConfiguracionPtt.PorDefecto) with { Dispositivo = null },
            HostRigctld = "localhost",
            Estado = EstadoAprobacionPerfil.Pendiente,
            Origen = OrigenPerfil.Importado,
            FechaCreacion = ahora,
            FechaModificacion = ahora
        };
    }

    private sealed record ArchivoPerfiles(
        [property: JsonPropertyName("formato")] string Formato,
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("exportado")] DateTimeOffset Exportado,
        [property: JsonPropertyName("perfiles")] List<PerfilRadio> Perfiles);
}
