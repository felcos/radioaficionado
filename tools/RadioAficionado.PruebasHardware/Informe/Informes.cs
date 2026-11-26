using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.PruebasHardware.Informe;

/// <summary>Informe de resultados exportable: version, sistema, ajustes, medidas y errores, sin secretos y con sello.</summary>
/// <param name="Escenario">Escenario o escenarios ejecutados.</param>
/// <param name="Fecha">Fecha ISO "O".</param>
/// <param name="VersionApp">Version de la herramienta.</param>
/// <param name="Sistema">Sistema operativo.</param>
/// <param name="Simulado">True si todo fue simulado.</param>
/// <param name="SoloLectura">True si se omitieron las pruebas que transmiten.</param>
/// <param name="Sustituciones">Datos que parecian secretos y se sustituyeron por una marca.</param>
/// <param name="Resultados">Resultados de las pruebas (ya filtrados).</param>
/// <param name="Huella">Huella SHA-256 del contenido (detecta ediciones a mano).</param>
public sealed record InformeResultados(
    string Escenario,
    string Fecha,
    string VersionApp,
    string Sistema,
    bool Simulado,
    bool SoloLectura,
    int Sustituciones,
    IReadOnlyList<ResultadoPrueba> Resultados,
    string Huella);

/// <summary>Genera el informe y el bloque Markdown, calcula y verifica el sello.</summary>
public static class GeneradorInforme
{
    /// <summary>Genera el informe filtrando antes cualquier dato secreto.</summary>
    /// <param name="escenario">Escenario.</param>
    /// <param name="resultados">Resultados.</param>
    /// <param name="filtro">Filtro de secretos.</param>
    /// <param name="fecha">Fecha del informe.</param>
    /// <param name="versionApp">Version.</param>
    /// <param name="sistema">Sistema.</param>
    /// <param name="soloLectura">True si fue de solo lectura.</param>
    /// <returns>Informe con huella y recuento de sustituciones.</returns>
    public static InformeResultados Generar(
        string escenario,
        IReadOnlyList<ResultadoPrueba> resultados,
        FiltroSecretos filtro,
        DateTimeOffset fecha,
        string versionApp,
        string sistema,
        bool soloLectura)
    {
        int sustituciones = 0;
        string F(string? texto)
        {
            ResultadoFiltro r = filtro.Filtrar(texto);
            sustituciones += r.Sustituciones;
            return r.Texto;
        }

        List<ResultadoPrueba> limpios = resultados.Select(r => r with
        {
            VersionApp = F(r.VersionApp),
            Sistema = F(r.Sistema),
            Nota = r.Nota is null ? null : F(r.Nota),
            Ajustes = r.Ajustes.ToDictionary(a => a.Key, a => F(a.Value)),
            Medidas = r.Medidas.Select(m => m with { Nombre = F(m.Nombre) }).ToList()
        }).ToList();

        InformeResultados sinHuella = new(
            F(escenario),
            fecha.ToString("O"),
            F(versionApp),
            F(sistema),
            limpios.Count > 0 && limpios.All(r => r.Simulado),
            soloLectura,
            sustituciones,
            limpios,
            string.Empty);
        return sinHuella with { Huella = CalcularHuella(sinHuella) };
    }

    /// <summary>Calcula la huella SHA-256 del informe (sin contar el propio campo de huella).</summary>
    /// <param name="informe">Informe.</param>
    /// <returns>Huella en hexadecimal minuscula.</returns>
    public static string CalcularHuella(InformeResultados informe)
    {
        string json = JsonSerializer.Serialize(informe with { Huella = string.Empty }, OpcionesJson.Compactas);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    /// <summary>Comprueba que el informe no se edito a mano: la huella guardada coincide con la recalculada.</summary>
    /// <param name="informe">Informe leido.</param>
    /// <returns>True si el sello es valido.</returns>
    public static bool Verificar(InformeResultados informe)
        => string.Equals(informe.Huella, CalcularHuella(informe), StringComparison.Ordinal);

    /// <summary>Serializa el informe a JSON legible.</summary>
    /// <param name="informe">Informe.</param>
    /// <returns>JSON.</returns>
    public static string AJson(InformeResultados informe) => JsonSerializer.Serialize(informe, OpcionesJson.Legibles);

    /// <summary>Lee un informe de JSON.</summary>
    /// <param name="json">JSON.</param>
    /// <returns>Informe o null si no es valido.</returns>
    public static InformeResultados? DesdeJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<InformeResultados>(json, OpcionesJson.Legibles);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Genera el informe completo en Markdown (con lo necesario para reabrir cada fallo como tarea).</summary>
    /// <param name="informe">Informe.</param>
    /// <param name="t">Traductor.</param>
    /// <param name="filtro">Filtro de secretos (se aplica de nuevo como ultima barrera).</param>
    /// <returns>Markdown.</returns>
    public static string AMarkdown(InformeResultados informe, Traductor t, FiltroSecretos filtro)
    {
        ResumenFinal resumen = ResumenFinal.Calcular(informe.Resultados);
        StringBuilder sb = new();
        sb.AppendLine("# " + t.T("inf.titulo"));
        sb.AppendLine();
        sb.AppendLine($"- {t.T("inf.escenario")}: {informe.Escenario}");
        sb.AppendLine($"- {t.T("inf.fecha")}: {informe.Fecha}");
        sb.AppendLine($"- {t.T("inf.version")}: {informe.VersionApp}");
        sb.AppendLine($"- {t.T("inf.sistema")}: {informe.Sistema}");
        if (informe.Simulado)
        {
            sb.AppendLine($"- {t.T("inf.simulado")}");
        }

        if (informe.SoloLectura)
        {
            sb.AppendLine($"- {t.T("inf.solo_lectura")}");
        }

        sb.AppendLine($"- {t.T("inf.sello")}: {informe.Huella}");
        if (informe.Sustituciones > 0)
        {
            sb.AppendLine($"- {t.T("inf.sustituciones", informe.Sustituciones)}");
        }

        sb.AppendLine();
        sb.AppendLine("## " + t.T("inf.resumen"));
        sb.AppendLine();
        foreach (string linea in resumen.Renderizar(t))
        {
            sb.AppendLine("- " + linea);
        }

        sb.AppendLine();
        sb.AppendLine("## " + t.T("inf.resultados"));
        sb.AppendLine();
        sb.AppendLine($"| ID | {t.T("inf.estado")} | {t.T("inf.medidas")} | {t.T("inf.nota")} |");
        sb.AppendLine("|----|--------|---------|------|");
        foreach (ResultadoPrueba r in informe.Resultados)
        {
            sb.AppendLine($"| {r.Id} | {EtiquetaEstado(r, t)} | {FormatearMedidas(r)} | {Celda(r.Nota)} |");
        }

        List<ResultadoPrueba> fallos = informe.Resultados.Where(r => r.Estado == EstadoPrueba.Fallada).ToList();
        if (fallos.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## " + t.T("inf.para_reabrir"));
            foreach (ResultadoPrueba r in fallos)
            {
                sb.AppendLine();
                sb.AppendLine($"### {r.Id}");
                sb.AppendLine($"- {t.T("inf.version")}: {r.VersionApp}");
                sb.AppendLine($"- {t.T("inf.sistema")}: {r.Sistema}");
                sb.AppendLine($"- {t.T("inf.ajustes")}: {(r.Ajustes.Count == 0 ? "-" : string.Join(", ", r.Ajustes.Select(a => $"{a.Key}={a.Value}")))}");
                sb.AppendLine($"- {t.T("inf.medidas")}: {FormatearMedidas(r)}");
                sb.AppendLine($"- {t.T("inf.error")}: {Celda(r.Nota)}");
            }
        }

        return filtro.Filtrar(sb.ToString()).Texto;
    }

    /// <summary>Etiqueta de estado con texto y simbolo (nunca solo color).</summary>
    /// <param name="r">Resultado.</param>
    /// <param name="t">Traductor.</param>
    /// <returns>Etiqueta.</returns>
    public static string EtiquetaEstado(ResultadoPrueba r, Traductor t)
    {
        string baseTexto = r.Estado switch
        {
            EstadoPrueba.Superada => "[OK] " + t.T("est.superada"),
            EstadoPrueba.Fallada => "[X] " + t.T("est.fallada"),
            EstadoPrueba.NoProbada => "[?] " + t.T("est.no_probada"),
            _ => "[!] " + t.T("est.cancelada")
        };
        return r.Simulado ? baseTexto + " (" + t.T("est.simulada") + ")" : baseTexto;
    }

    /// <summary>Medidas en una sola linea.</summary>
    /// <param name="r">Resultado.</param>
    /// <returns>Texto como nombre=valor unidad separado por comas.</returns>
    public static string FormatearMedidas(ResultadoPrueba r)
        => r.Medidas.Count == 0
            ? "-"
            : string.Join(", ", r.Medidas.Select(m => $"{m.Nombre}={m.Valor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} {m.Unidad}"));

    private static string Celda(string? texto)
        => string.IsNullOrWhiteSpace(texto) ? "-" : texto.Replace("|", "/", StringComparison.Ordinal).Replace("\r", " ").Replace("\n", " ");
}

/// <summary>Genera el bloque de resultados en formato de lista de comprobacion, listo para pegar en <c>PENDIENTES.md</c>.</summary>
public static class BloquePendientes
{
    /// <summary>Titulo de las secciones de resultados que se anaden al final de <c>PENDIENTES.md</c>.</summary>
    public const string TituloSeccion = "Resultados de pruebas reales";

    /// <summary>Genera el bloque.</summary>
    /// <param name="informe">Informe (ya filtrado).</param>
    /// <param name="t">Traductor.</param>
    /// <returns>Bloque Markdown con una linea por prueba: estado, medida y fecha.</returns>
    public static string Generar(InformeResultados informe, Traductor t)
    {
        StringBuilder sb = new();
        DateTimeOffset fecha = DateTimeOffset.TryParse(informe.Fecha, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset f) ? f : DateTimeOffset.UtcNow;
        sb.AppendLine($"## {TituloSeccion}: {informe.Escenario} ({fecha:yyyy-MM-dd HH:mm:ss})");
        sb.AppendLine();
        sb.AppendLine($"> {informe.VersionApp}. {t.T("inf.sello")}: {informe.Huella}.{(informe.Simulado ? " " + t.T("inf.simulado") : string.Empty)}");
        sb.AppendLine();

        foreach (ResultadoPrueba r in informe.Resultados)
        {
            string marca = r.Estado == EstadoPrueba.Superada && !r.Simulado ? "[x]" : "[ ]";
            string nota = string.IsNullOrWhiteSpace(r.Nota) ? string.Empty : " | " + r.Nota.Replace("\r", " ").Replace("\n", " ");
            string simulada = r.Simulado ? " (" + t.T("est.simulada") + ")" : string.Empty;
            sb.AppendLine($"- {marca} **{r.Id}** - {EstadoTexto(r.Estado, t)}{simulada} - {GeneradorInforme.FormatearMedidas(r)} - {fecha:yyyy-MM-dd}{nota}");
        }

        return sb.ToString();
    }

    private static string EstadoTexto(EstadoPrueba e, Traductor t) => e switch
    {
        EstadoPrueba.Superada => t.T("est.superada"),
        EstadoPrueba.Fallada => t.T("est.fallada"),
        EstadoPrueba.NoProbada => t.T("est.no_probada"),
        _ => t.T("est.cancelada")
    };
}

/// <summary>
/// Anade un bloque al final de <c>PENDIENTES.md</c> sin tocar el contenido existente (Art. 5): abre el archivo solo en modo
/// anadir y comprueba despues que los bytes previos siguen iguales.
/// </summary>
public static class AnadidorPendientes
{
    /// <summary>Anade el bloque como seccion nueva al final.</summary>
    /// <param name="ruta">Ruta de PENDIENTES.md.</param>
    /// <param name="bloque">Bloque Markdown.</param>
    /// <returns>Numero de bytes anadidos.</returns>
    public static int Anadir(string ruta, string bloque)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        ArgumentException.ThrowIfNullOrWhiteSpace(bloque);

        byte[] previo = File.Exists(ruta) ? File.ReadAllBytes(ruta) : Array.Empty<byte>();
        string separador = previo.Length == 0 ? string.Empty : TerminaEnSaltoDoble(previo) ? string.Empty : TerminaEnSalto(previo) ? "\n" : "\n\n";
        byte[] nuevo = new UTF8Encoding(false).GetBytes(separador + bloque.TrimEnd() + "\n");

        using (FileStream f = new(ruta, FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            f.Write(nuevo, 0, nuevo.Length);
        }

        byte[] despues = File.ReadAllBytes(ruta);
        if (despues.Length != previo.Length + nuevo.Length || !despues.AsSpan(0, previo.Length).SequenceEqual(previo))
        {
            throw new InvalidOperationException("El contenido previo de PENDIENTES.md ha cambiado: se aborta (Art. 5).");
        }

        return nuevo.Length;
    }

    private static bool TerminaEnSalto(byte[] b) => b.Length > 0 && b[^1] == (byte)'\n';

    private static bool TerminaEnSaltoDoble(byte[] b)
    {
        if (b.Length < 2)
        {
            return false;
        }

        int i = b.Length - 1;
        if (b[i] != (byte)'\n')
        {
            return false;
        }

        i--;
        if (i >= 0 && b[i] == (byte)'\r')
        {
            i--;
        }

        return i >= 0 && b[i] == (byte)'\n';
    }
}

/// <summary>Guarda cada resultado como un JSON propio en la carpeta de la sesion (nunca sobrescribe).</summary>
public sealed class RegistroResultados
{
    private readonly string _raiz;

    /// <summary>Crea el registro.</summary>
    /// <param name="raiz">Carpeta raiz de resultados (por ejemplo pruebas-hardware/resultados).</param>
    public RegistroResultados(string raiz)
    {
        _raiz = raiz;
    }

    /// <summary>Carpeta de resultados.</summary>
    public string Raiz => _raiz;

    /// <summary>Crea la carpeta de una sesion nueva.</summary>
    /// <param name="ahora">Instante de la sesion.</param>
    /// <param name="escenario">Nombre del escenario.</param>
    /// <returns>Ruta de la carpeta de la sesion.</returns>
    public string NuevaSesion(DateTimeOffset ahora, string escenario)
    {
        string nombre = $"{ahora:yyyyMMdd-HHmmss}-{escenario}";
        string ruta = Path.Combine(_raiz, nombre);
        int n = 1;
        while (Directory.Exists(ruta))
        {
            ruta = Path.Combine(_raiz, nombre + "-" + n++);
        }

        Directory.CreateDirectory(ruta);
        return ruta;
    }

    /// <summary>Guarda un resultado en la carpeta de la sesion.</summary>
    /// <param name="sesion">Carpeta de la sesion.</param>
    /// <param name="resultado">Resultado.</param>
    /// <param name="filtro">Filtro de secretos.</param>
    /// <returns>Ruta del fichero.</returns>
    public string Guardar(string sesion, ResultadoPrueba resultado, FiltroSecretos filtro)
    {
        ResultadoFiltro json = filtro.Filtrar(JsonSerializer.Serialize(resultado, OpcionesJson.Legibles));
        string ruta = Path.Combine(sesion, resultado.Id + ".json");
        File.WriteAllText(ruta, json.Texto, new UTF8Encoding(false));
        return ruta;
    }

    /// <summary>Lee todos los resultados de una sesion.</summary>
    /// <param name="sesion">Carpeta de la sesion.</param>
    /// <returns>Resultados leidos (ordenados por identificador).</returns>
    public static IReadOnlyList<ResultadoPrueba> Cargar(string sesion)
    {
        List<ResultadoPrueba> lista = new();
        if (!Directory.Exists(sesion))
        {
            return lista;
        }

        foreach (string f in Directory.GetFiles(sesion, "HW-*.json").OrderBy(x => x, StringComparer.Ordinal))
        {
            try
            {
                ResultadoPrueba? r = JsonSerializer.Deserialize<ResultadoPrueba>(File.ReadAllText(f), OpcionesJson.Legibles);
                if (r is not null)
                {
                    lista.Add(r);
                }
            }
            catch (JsonException)
            {
                // Fichero ilegible: se ignora.
            }
        }

        return lista;
    }

    /// <summary>Ultima sesion guardada, o null.</summary>
    /// <returns>Ruta de la sesion mas reciente.</returns>
    public string? UltimaSesion()
        => Directory.Exists(_raiz)
            ? Directory.GetDirectories(_raiz).OrderBy(x => Path.GetFileName(x), StringComparer.Ordinal).LastOrDefault()
            : null;
}

/// <summary>Opciones del paquete exportado.</summary>
/// <param name="IncluirRegistros">Incluir los registros (.log) de la aplicacion: solo si el usuario lo pide expresamente.</param>
/// <param name="IncluirCapturas">Incluir las capturas IQ grabadas.</param>
public sealed record OpcionesExportacion(bool IncluirRegistros = false, bool IncluirCapturas = false);

/// <summary>Exporta una sesion como un paquete .zip con los informes y sin registros de la aplicacion salvo peticion expresa.</summary>
public static class ExportadorPaquete
{
    /// <summary>Crea el paquete.</summary>
    /// <param name="sesion">Carpeta de la sesion.</param>
    /// <param name="destino">Ruta del .zip (no debe existir).</param>
    /// <param name="opciones">Opciones.</param>
    /// <param name="filtro">Filtro de secretos (se aplica a los registros si se incluyen).</param>
    /// <returns>Nombres de los ficheros incluidos.</returns>
    public static IReadOnlyList<string> Exportar(string sesion, string destino, OpcionesExportacion opciones, FiltroSecretos filtro)
    {
        if (!Directory.Exists(sesion))
        {
            throw new DirectoryNotFoundException(sesion);
        }

        List<string> incluidos = new();
        using FileStream f = new(destino, FileMode.CreateNew, FileAccess.Write);
        using ZipArchive zip = new(f, ZipArchiveMode.Create);
        foreach (string ruta in Directory.GetFiles(sesion).OrderBy(x => x, StringComparer.Ordinal))
        {
            string extension = Path.GetExtension(ruta).ToLowerInvariant();
            bool esRegistro = extension is ".log" or ".txt";
            bool esCaptura = extension is ".iq";
            if ((esRegistro && !opciones.IncluirRegistros) || (esCaptura && !opciones.IncluirCapturas))
            {
                continue;
            }

            string nombre = Path.GetFileName(ruta);
            ZipArchiveEntry entrada = zip.CreateEntry(nombre, CompressionLevel.Optimal);
            using Stream salida = entrada.Open();
            if (esRegistro)
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(filtro.Filtrar(File.ReadAllText(ruta)).Texto);
                salida.Write(bytes, 0, bytes.Length);
            }
            else
            {
                using FileStream origen = File.OpenRead(ruta);
                origen.CopyTo(salida);
            }

            incluidos.Add(nombre);
        }

        return incluidos;
    }
}
