using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using RadioAficionado.Compartido.Plataforma;

namespace RadioAficionado.Servicio.Plataforma;

/// <summary>Un punto de acceso de la interfaz local y su descripcion.</summary>
/// <param name="Metodo">Metodo HTTP.</param>
/// <param name="Ruta">Ruta (con parametros entre llaves).</param>
/// <param name="Resumen">Resumen sacado del comentario XML de la accion (vacio si no esta documentada).</param>
/// <param name="Tipo">Controlador que la implementa.</param>
/// <param name="Accion">Nombre de la accion.</param>
public sealed record PuntoDeAcceso(string Metodo, string Ruta, string Resumen, string Tipo, string Accion);

/// <summary>
/// Genera la descripcion formal (OpenAPI 3.0) de la interfaz local <c>/api/*</c> SIN paquetes externos, a partir del explorador de API de MVC y de los
/// comentarios XML del propio ensamblado (<c>RadioAficionado.Servicio.xml</c>, junto al ejecutable). Un test falla si aparece un punto de acceso sin
/// documentar fuera de la linea base (que solo puede bajar).
/// </summary>
public sealed class GeneradorOpenApi
{
    private readonly IApiDescriptionGroupCollectionProvider _proveedor;
    private readonly Lazy<IReadOnlyDictionary<string, string>> _resumenes;

    /// <summary>Crea el generador.</summary>
    /// <param name="proveedor">Explorador de API de MVC.</param>
    /// <param name="rutaXml">Ruta del XML de comentarios (nulo: junto al ensamblado del Servicio).</param>
    public GeneradorOpenApi(IApiDescriptionGroupCollectionProvider proveedor, string? rutaXml = null)
    {
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        string ruta = rutaXml ?? Path.Combine(AppContext.BaseDirectory, typeof(GeneradorOpenApi).Assembly.GetName().Name + ".xml");
        _resumenes = new Lazy<IReadOnlyDictionary<string, string>>(() => CargarResumenes(ruta));
    }

    /// <summary>Todos los puntos de acceso <c>/api/*</c>, ordenados por ruta y metodo.</summary>
    /// <returns>Puntos de acceso.</returns>
    public IReadOnlyList<PuntoDeAcceso> ObtenerPuntos()
    {
        List<PuntoDeAcceso> lista = [];
        foreach (ApiDescription d in _proveedor.ApiDescriptionGroups.Items.SelectMany(g => g.Items))
        {
            string ruta = "/" + (d.RelativePath ?? string.Empty).Split('?')[0].TrimStart('/');
            if (!ruta.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) || d.HttpMethod is null || d.ActionDescriptor is not ControllerActionDescriptor accion)
            {
                continue;
            }

            lista.Add(new PuntoDeAcceso(d.HttpMethod.ToUpperInvariant(), NormalizarRuta(ruta), ResumenDe(accion.MethodInfo), accion.ControllerTypeInfo.FullName ?? accion.ControllerName, accion.ActionName));
        }

        return lista.OrderBy(p => p.Ruta, StringComparer.Ordinal).ThenBy(p => p.Metodo, StringComparer.Ordinal).ToList();
    }

    /// <summary>Puntos de acceso sin descripcion.</summary>
    /// <returns>Los que no tienen resumen en los comentarios XML.</returns>
    public IReadOnlyList<PuntoDeAcceso> ObtenerSinDocumentar() => ObtenerPuntos().Where(p => string.IsNullOrWhiteSpace(p.Resumen)).ToList();

    /// <summary>Documento OpenAPI 3.0.3 como JSON.</summary>
    /// <param name="version">Version de la aplicacion para el campo <c>info.version</c>.</param>
    /// <returns>Documento.</returns>
    public JsonObject Generar(string version)
    {
        JsonObject caminos = [];
        foreach (ApiDescription d in _proveedor.ApiDescriptionGroups.Items.SelectMany(g => g.Items))
        {
            string ruta = "/" + (d.RelativePath ?? string.Empty).Split('?')[0].TrimStart('/');
            if (!ruta.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) || d.HttpMethod is null || d.ActionDescriptor is not ControllerActionDescriptor accion)
            {
                continue;
            }

            string rutaNormal = NormalizarRuta(ruta);
            string metodo = d.HttpMethod.ToLowerInvariant();
            JsonObject camino = caminos[rutaNormal] as JsonObject ?? [];
            caminos[rutaNormal] = camino;
            string resumen = ResumenDe(accion.MethodInfo);
            string permiso = PoliticaPermisosApi.Requerido(d.HttpMethod, rutaNormal);

            JsonArray parametros = [];
            JsonObject? cuerpo = null;
            foreach (ApiParameterDescription p in d.ParameterDescriptions)
            {
                string? donde = p.Source.Id switch { "Query" => "query", "Path" => "path", "Header" => "header", _ => null };
                if (p.Source.Id == "Body")
                {
                    cuerpo = new JsonObject { ["required"] = true, ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = new JsonObject { ["type"] = "object" } } } };
                }
                else if (donde is not null)
                {
                    parametros.Add(new JsonObject
                    {
                        ["name"] = p.Name,
                        ["in"] = donde,
                        ["required"] = donde == "path" || p.IsRequired,
                        ["schema"] = new JsonObject { ["type"] = TipoJson(p.Type) }
                    });
                }
            }

            JsonObject operacion = new()
            {
                ["operationId"] = accion.ControllerName + "_" + accion.ActionName + "_" + metodo,
                ["summary"] = string.IsNullOrWhiteSpace(resumen) ? "Sin descripcion" : resumen,
                ["tags"] = new JsonArray(accion.ControllerName),
                ["parameters"] = parametros,
                ["security"] = new JsonArray(new JsonObject { ["credencialLocal"] = new JsonArray(permiso) }),
                ["x-permiso"] = permiso,
                ["x-ejemplo"] = "curl -H \"Authorization: Bearer $RADIOAFICIONADO_CREDENCIAL\" -X " + d.HttpMethod.ToUpperInvariant() + " http://localhost:5200" + rutaNormal,
                ["responses"] = new JsonObject
                {
                    ["200"] = new JsonObject { ["description"] = "Correcto" },
                    ["400"] = new JsonObject { ["description"] = "Parametros invalidos" },
                    ["401"] = new JsonObject { ["description"] = "No autorizado" },
                    ["403"] = new JsonObject { ["description"] = "Permiso insuficiente u origen no permitido" }
                }
            };
            if (cuerpo is not null)
            {
                operacion["requestBody"] = cuerpo;
            }

            camino[metodo] = operacion;
        }

        return new JsonObject
        {
            ["openapi"] = "3.0.3",
            ["info"] = new JsonObject
            {
                ["title"] = "RadioAficionado - interfaz local",
                ["version"] = version,
                ["description"] = "Interfaz local del Servicio (puerto 5200). Los programas externos deben enviar una credencial local con permisos: Authorization: Bearer ra_... (se crean en la pantalla Plataforma)."
            },
            ["servers"] = new JsonArray(new JsonObject { ["url"] = "http://localhost:5200" }),
            ["paths"] = caminos,
            ["components"] = new JsonObject
            {
                ["securitySchemes"] = new JsonObject
                {
                    ["credencialLocal"] = new JsonObject { ["type"] = "http", ["scheme"] = "bearer", ["description"] = "Credencial local con permisos: lectura, escritura-log, control o config." }
                }
            }
        };
    }

    /// <summary>Serializa el documento.</summary>
    /// <param name="version">Version de la aplicacion.</param>
    /// <returns>JSON con sangria.</returns>
    public string GenerarTexto(string version) => Generar(version).ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static string NormalizarRuta(string ruta) => ruta.Replace(":int", string.Empty, StringComparison.Ordinal).Replace("?}", "}", StringComparison.Ordinal);

    private static string TipoJson(Type? tipo)
    {
        Type t = Nullable.GetUnderlyingType(tipo ?? typeof(string)) ?? tipo ?? typeof(string);
        return t == typeof(int) || t == typeof(long) ? "integer" : t == typeof(bool) ? "boolean" : t == typeof(double) || t == typeof(float) || t == typeof(decimal) ? "number" : "string";
    }

    private string ResumenDe(MethodInfo metodo)
    {
        string tipo = metodo.DeclaringType?.FullName?.Replace('+', '.') ?? string.Empty;
        string prefijo = "M:" + tipo + "." + metodo.Name;
        foreach (KeyValuePair<string, string> par in _resumenes.Value)
        {
            if (par.Key == prefijo || par.Key.StartsWith(prefijo + "(", StringComparison.Ordinal))
            {
                return par.Value;
            }
        }

        return string.Empty;
    }

    private static IReadOnlyDictionary<string, string> CargarResumenes(string ruta)
    {
        Dictionary<string, string> resumenes = [];
        if (!File.Exists(ruta))
        {
            return resumenes;
        }

        try
        {
            foreach (XElement miembro in XDocument.Load(ruta).Descendants("member"))
            {
                string? nombre = miembro.Attribute("name")?.Value;
                string texto = string.Join(' ', (miembro.Element("summary")?.Value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                if (nombre is not null && nombre.StartsWith("M:", StringComparison.Ordinal) && texto.Length > 0)
                {
                    resumenes[nombre] = texto;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException)
        {
            // Sin comentarios legibles el documento sale igual, con "Sin descripcion".
        }

        return resumenes;
    }
}
