using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadioAficionado.Compartido.Plataforma;

namespace RadioAficionado.Cli;

/// <summary>Codigos de salida de la herramienta (distintos para que los scripts puedan reaccionar).</summary>
public static class CodigosSalida
{
    /// <summary>Todo correcto.</summary>
    public const int Correcto = 0;

    /// <summary>Error no clasificado.</summary>
    public const int Error = 1;

    /// <summary>Uso incorrecto (comando, subcomando o argumentos).</summary>
    public const int UsoIncorrecto = 2;

    /// <summary>No se pudo conectar con el Servicio.</summary>
    public const int ServicioNoDisponible = 3;

    /// <summary>Credencial ausente o no valida (401).</summary>
    public const int NoAutorizado = 4;

    /// <summary>La credencial no tiene el permiso necesario (403).</summary>
    public const int PermisoInsuficiente = 5;

    /// <summary>No encontrado (404).</summary>
    public const int NoEncontrado = 6;

    /// <summary>Operacion en curso (409).</summary>
    public const int EnCurso = 7;

    /// <summary>Datos no validos (400, 413 o 422).</summary>
    public const int DatosNoValidos = 8;

    /// <summary>Error del Servicio (5xx).</summary>
    public const int ErrorDelServicio = 9;
}

/// <summary>Argumentos de la linea de comandos ya separados en posicionales, opciones con valor e indicadores.</summary>
public sealed class ArgumentosCli
{
    private static readonly HashSet<string> _indicadores = new(StringComparer.OrdinalIgnoreCase) { "json", "secretos", "con-bd", "previsualizar", "ayuda", "help" };

    private readonly Dictionary<string, List<string>> _opciones = new(StringComparer.OrdinalIgnoreCase);

    private ArgumentosCli(List<string> posicionales)
    {
        Posicionales = posicionales;
    }

    /// <summary>Argumentos sin nombre, en orden (comando, subcomando, fichero...).</summary>
    public IReadOnlyList<string> Posicionales { get; }

    /// <summary>Descompone los argumentos.</summary>
    /// <param name="args">Argumentos tal como llegan al programa.</param>
    /// <returns>Argumentos separados.</returns>
    public static ArgumentosCli Analizar(IReadOnlyList<string> args)
    {
        ArgumentosCli resultado = new([]);
        List<string> posicionales = (List<string>)resultado.Posicionales;
        for (int i = 0; i < args.Count; i++)
        {
            string a = args[i];
            if (a.StartsWith("--", StringComparison.Ordinal) && a.Length > 2)
            {
                string nombre = a[2..];
                int igual = nombre.IndexOf('=', StringComparison.Ordinal);
                if (igual > 0)
                {
                    resultado.Anadir(nombre[..igual], nombre[(igual + 1)..]);
                }
                else if (_indicadores.Contains(nombre) || i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    resultado.Anadir(nombre, "true");
                }
                else
                {
                    resultado.Anadir(nombre, args[++i]);
                }
            }
            else
            {
                posicionales.Add(a);
            }
        }

        return resultado;
    }

    /// <summary>Indica si se paso un indicador u opcion.</summary>
    /// <param name="nombre">Nombre sin guiones.</param>
    /// <returns>True si esta.</returns>
    public bool Tiene(string nombre) => _opciones.ContainsKey(nombre);

    /// <summary>Valor de una opcion (el ultimo si se repite).</summary>
    /// <param name="nombre">Nombre sin guiones.</param>
    /// <returns>Valor o nulo.</returns>
    public string? Valor(string nombre) => _opciones.TryGetValue(nombre, out List<string>? v) ? v[^1] : null;

    /// <summary>Todos los valores de una opcion repetible.</summary>
    /// <param name="nombre">Nombre sin guiones.</param>
    /// <returns>Valores.</returns>
    public IReadOnlyList<string> Valores(string nombre) => _opciones.TryGetValue(nombre, out List<string>? v) ? v : [];

    private void Anadir(string nombre, string valor)
    {
        if (!_opciones.TryGetValue(nombre, out List<string>? lista))
        {
            lista = [];
            _opciones[nombre] = lista;
        }

        lista.Add(valor);
    }
}

/// <summary>
/// Herramienta de linea de comandos: ejecuta las operaciones principales usando SOLO la interfaz local documentada del Servicio (HTTP). Salida legible
/// por personas por defecto y estructurada (JSON) con <c>--json</c>; codigos de salida distintos por tipo de fallo (<see cref="CodigosSalida"/>).
/// </summary>
public sealed class AplicacionCli
{
    private readonly HttpClient _http;
    private readonly TextWriter _salida;
    private readonly TextWriter _errores;
    private readonly Func<string, string?> _entorno;
    private readonly string _idiomaSistema;

    /// <summary>Crea la aplicacion.</summary>
    /// <param name="http">Cliente HTTP (las pruebas pasan uno con un manejador falso).</param>
    /// <param name="salida">Salida estandar.</param>
    /// <param name="errores">Salida de errores.</param>
    /// <param name="entorno">Lectura de variables de entorno (nulo: las del proceso).</param>
    /// <param name="idiomaSistema">Idioma del sistema (nulo: el de la cultura actual).</param>
    public AplicacionCli(HttpClient http, TextWriter salida, TextWriter errores, Func<string, string?>? entorno = null, string? idiomaSistema = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _salida = salida ?? throw new ArgumentNullException(nameof(salida));
        _errores = errores ?? throw new ArgumentNullException(nameof(errores));
        _entorno = entorno ?? Environment.GetEnvironmentVariable;
        _idiomaSistema = idiomaSistema ?? System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    }

    /// <summary>Ejecuta un comando.</summary>
    /// <param name="args">Argumentos de la linea de comandos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Codigo de salida.</returns>
    public async Task<int> EjecutarAsync(IReadOnlyList<string> args, CancellationToken ct = default)
    {
        ArgumentosCli a = ArgumentosCli.Analizar(args);
        string idioma = TextosCli.ElegirIdioma(a.Valor("idioma"), _entorno("RADIOAFICIONADO_IDIOMA"), _idiomaSistema);
        bool json = a.Tiene("json");
        string baseUrl = (a.Valor("url") ?? _entorno("RADIOAFICIONADO_URL") ?? "http://localhost:5200").TrimEnd('/');
        Contexto c = new(a, idioma, json, baseUrl, ResolverCredencial(a, baseUrl));

        if (a.Posicionales.Count == 0 || a.Tiene("ayuda") || a.Tiene("help") || a.Posicionales[0].Equals("ayuda", StringComparison.OrdinalIgnoreCase) || a.Posicionales[0] == "help")
        {
            if (a.Posicionales.Count == 0 && !a.Tiene("ayuda") && !a.Tiene("help"))
            {
                Error(c, TextosCli.Texto(idioma, "error.sin_comando"), CodigosSalida.UsoIncorrecto);
                Ayuda(c);
                return CodigosSalida.UsoIncorrecto;
            }

            Ayuda(c);
            return CodigosSalida.Correcto;
        }

        string comando = a.Posicionales[0].ToLowerInvariant();
        string sub = a.Posicionales.Count > 1 ? a.Posicionales[1].ToLowerInvariant() : string.Empty;
        try
        {
            return comando switch
            {
                "estado" => await EstadoAsync(c, ct).ConfigureAwait(false),
                "contactos" when sub == "listar" => await ContactosAsync(c, ct).ConfigureAwait(false),
                "adif" when sub == "exportar" => await DescargarAsync(c, HttpMethod.Get, "/api/logbook/exportar-adif", null, c.Args.Valor("salida") ?? "radioaficionado.adi", ct).ConfigureAwait(false),
                "adif" when sub == "importar" => await ImportarAdifAsync(c, ct).ConfigureAwait(false),
                "copia" => await CopiaAsync(c, sub, ct).ConfigureAwait(false),
                "configuracion" => await ConfiguracionAsync(c, sub, ct).ConfigureAwait(false),
                "diagnostico" => await DescargarAsync(c, HttpMethod.Post, "/api/plataforma/diagnostico", null, c.Args.Valor("salida") ?? "diagnostico.zip", ct).ConfigureAwait(false),
                "credencial" => await CredencialAsync(c, sub, ct).ConfigureAwait(false),
                "mantenedor" => Mantenedor(c, sub),
                "contactos" or "adif" => Uso(c, comando),
                _ => Desconocido(c, comando)
            };
        }
        catch (HttpRequestException)
        {
            return Error(c, TextosCli.Texto(idioma, "error.servicio_no_disponible", baseUrl), CodigosSalida.ServicioNoDisponible);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return Error(c, TextosCli.Texto(idioma, "error.servicio_no_disponible", baseUrl), CodigosSalida.ServicioNoDisponible);
        }
    }

    // ------------------------------------------------------------------ comandos

    private async Task<int> EstadoAsync(Contexto c, CancellationToken ct)
    {
        using HttpResponseMessage salud = await EnviarAsync(c, HttpMethod.Get, "/health/ready", null, ct).ConfigureAwait(false);
        string estado = (await salud.Content.ReadAsStringAsync(ct).ConfigureAwait(false)).Trim();
        using HttpResponseMessage detalle = await EnviarAsync(c, HttpMethod.Get, "/api/plataforma/salud", null, ct).ConfigureAwait(false);
        if (detalle.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return await FalloAsync(c, detalle, ct).ConfigureAwait(false);
        }

        JsonNode? comprobaciones = detalle.IsSuccessStatusCode ? JsonNode.Parse(await detalle.Content.ReadAsStringAsync(ct).ConfigureAwait(false)) : null;
        if (c.Json)
        {
            _salida.WriteLine(new JsonObject { ["servicio"] = estado, ["http"] = (int)salud.StatusCode, ["salud"] = comprobaciones }.ToJsonString());
        }
        else
        {
            _salida.WriteLine(TextosCli.Texto(c.Idioma, "ok.estado", estado));
            foreach (JsonNode? s in comprobaciones?.AsArray() ?? [])
            {
                _salida.WriteLine("  " + s?["estado"] + "  " + s?["id"] + ": " + s?["detalle"]);
            }
        }

        return salud.IsSuccessStatusCode ? CodigosSalida.Correcto : CodigosSalida.ErrorDelServicio;
    }

    private async Task<int> ContactosAsync(Contexto c, CancellationToken ct)
    {
        string consulta = "?pagina=" + Uri.EscapeDataString(c.Args.Valor("pagina") ?? "1") + "&porPagina=" + Uri.EscapeDataString(c.Args.Valor("por-pagina") ?? "50");
        if (c.Args.Valor("buscar") is { Length: > 0 } buscar)
        {
            consulta += "&busqueda=" + Uri.EscapeDataString(buscar);
        }

        using HttpResponseMessage r = await EnviarAsync(c, HttpMethod.Get, "/api/logbook" + consulta, null, ct).ConfigureAwait(false);
        if (!r.IsSuccessStatusCode)
        {
            return await FalloAsync(c, r, ct).ConfigureAwait(false);
        }

        string cuerpo = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (c.Json)
        {
            _salida.WriteLine(cuerpo);
            return CodigosSalida.Correcto;
        }

        JsonNode? raiz = JsonNode.Parse(cuerpo);
        JsonArray? items = (raiz?["items"] ?? raiz?["qsos"] ?? raiz?["datos"]) as JsonArray ?? raiz as JsonArray;
        foreach (JsonNode? q in items ?? [])
        {
            _salida.WriteLine(string.Join("  ", new[] { q?["fechaHoraInicio"] ?? q?["fecha"], q?["indicativoContacto"] ?? q?["indicativo"], q?["banda"], q?["modo"] }.Where(x => x is not null)));
        }

        return CodigosSalida.Correcto;
    }

    private async Task<int> ImportarAdifAsync(Contexto c, CancellationToken ct)
    {
        string? ruta = c.Args.Posicionales.Count > 2 ? c.Args.Posicionales[2] : null;
        if (ruta is null)
        {
            return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "fichero"), CodigosSalida.UsoIncorrecto);
        }

        if (!File.Exists(ruta))
        {
            return Error(c, TextosCli.Texto(c.Idioma, "error.fichero_no_existe", ruta), CodigosSalida.DatosNoValidos);
        }

        using MultipartFormDataContent formulario = new();
        ByteArrayContent fichero = new(await File.ReadAllBytesAsync(ruta, ct).ConfigureAwait(false));
        fichero.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        formulario.Add(fichero, "archivo", Path.GetFileName(ruta));
        using HttpResponseMessage r = await EnviarAsync(c, HttpMethod.Post, "/api/logbook/importar-adif", formulario, ct).ConfigureAwait(false);
        return await SalidaJsonOTextoAsync(c, r, _ => TextosCli.Texto(c.Idioma, "ok.importado", "ADIF"), ct).ConfigureAwait(false);
    }

    private async Task<int> CopiaAsync(Contexto c, string sub, CancellationToken ct)
    {
        string? ruta = c.Args.Posicionales.Count > 2 ? c.Args.Posicionales[2] : null;
        switch (sub)
        {
            case "crear":
                using (HttpResponseMessage r = await EnviarAsync(c, HttpMethod.Post, "/api/plataforma/copias", null, ct).ConfigureAwait(false))
                {
                    return await SalidaJsonOTextoAsync(c, r, n => TextosCli.Texto(c.Idioma, "ok.copia_creada", n?["ruta"]?.ToString() ?? string.Empty), ct).ConfigureAwait(false);
                }

            case "listar":
                using (HttpResponseMessage r = await EnviarAsync(c, HttpMethod.Get, "/api/plataforma/copias", null, ct).ConfigureAwait(false))
                {
                    return await SalidaJsonOTextoAsync(c, r, n => n is JsonArray { Count: 0 }
                        ? TextosCli.Texto(c.Idioma, "ok.sin_copias")
                        : string.Join(Environment.NewLine, (n?.AsArray() ?? []).Select(x => x?["nombre"] + "  " + x?["fechaUtc"] + "  " + x?["ficheros"])), ct).ConfigureAwait(false);
                }

            case "verificar":
                if (ruta is null)
                {
                    return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "ruta"), CodigosSalida.UsoIncorrecto);
                }

                using (HttpResponseMessage r = await EnviarJsonAsync(c, HttpMethod.Post, "/api/plataforma/copias/verificar", new JsonObject { ["ruta"] = ruta }, ct).ConfigureAwait(false))
                {
                    int codigo = await SalidaJsonOTextoAsync(c, r, n => n?["integra"]?.GetValue<bool>() == true
                        ? TextosCli.Texto(c.Idioma, "ok.copia_integra", n["ficheros"]?.ToString() ?? "0")
                        : TextosCli.Texto(c.Idioma, "ok.copia_danada", string.Join(", ", (n?["problemas"]?.AsArray() ?? []).Select(x => x?.ToString()))), ct).ConfigureAwait(false);
                    return codigo;
                }

            case "restaurar":
                if (ruta is null)
                {
                    return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "ruta"), CodigosSalida.UsoIncorrecto);
                }

                JsonObject cuerpo = new() { ["ruta"] = ruta, ["incluirBaseDatos"] = c.Args.Tiene("con-bd") };
                if (c.Args.Valores("fichero").Count > 0)
                {
                    cuerpo["ficheros"] = new JsonArray(c.Args.Valores("fichero").Select(f => (JsonNode)JsonValue.Create(f)!).ToArray());
                }

                using (HttpResponseMessage r = await EnviarJsonAsync(c, HttpMethod.Post, "/api/plataforma/copias/restaurar", cuerpo, ct).ConfigureAwait(false))
                {
                    return await SalidaJsonOTextoAsync(c, r, n => TextosCli.Texto(c.Idioma, "ok.restaurada", (n?["restaurados"]?.AsArray().Count ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture), n?["copiaPrevia"]?.ToString() ?? "-"), ct).ConfigureAwait(false);
                }

            default:
                return Uso(c, "copia");
        }
    }

    private async Task<int> ConfiguracionAsync(Contexto c, string sub, CancellationToken ct)
    {
        if (sub == "exportar")
        {
            JsonObject cuerpo = new() { ["incluirSecretos"] = c.Args.Tiene("secretos") };
            if (c.Args.Valor("frase") is { Length: > 0 } frase)
            {
                cuerpo["frasePaso"] = frase;
            }

            if (c.Args.Valor("areas") is { Length: > 0 } areas)
            {
                cuerpo["areas"] = new JsonArray(areas.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
            }

            return await DescargarAsync(c, HttpMethod.Post, "/api/plataforma/exportar", cuerpo, c.Args.Valor("salida") ?? ("radioaficionado" + ManifiestoPaquete.Extension), ct).ConfigureAwait(false);
        }

        if (sub == "importar")
        {
            string? ruta = c.Args.Posicionales.Count > 2 ? c.Args.Posicionales[2] : null;
            if (ruta is null)
            {
                return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "fichero"), CodigosSalida.UsoIncorrecto);
            }

            if (!File.Exists(ruta))
            {
                return Error(c, TextosCli.Texto(c.Idioma, "error.fichero_no_existe", ruta), CodigosSalida.DatosNoValidos);
            }

            bool previa = c.Args.Tiene("previsualizar");
            ByteArrayContent contenido = new(await File.ReadAllBytesAsync(ruta, ct).ConfigureAwait(false));
            contenido.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            string destino = previa ? "/api/plataforma/importar/previsualizar" : "/api/plataforma/importar" + (c.Args.Valor("areas") is { Length: > 0 } a ? "?areas=" + Uri.EscapeDataString(a) : string.Empty);
            using HttpResponseMessage r = await EnviarAsync(c, HttpMethod.Post, destino, contenido, ct, c.Args.Valor("frase")).ConfigureAwait(false);
            return await SalidaJsonOTextoAsync(
                c,
                r,
                n => previa
                    ? TextosCli.Texto(c.Idioma, "ok.vista_previa", (n?["cambios"]?.AsArray().Count ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    : TextosCli.Texto(c.Idioma, "ok.importado", (n?["aplicados"]?.AsArray().Count ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ct).ConfigureAwait(false);
        }

        return Uso(c, "configuracion");
    }

    private async Task<int> CredencialAsync(Contexto c, string sub, CancellationToken ct)
    {
        switch (sub)
        {
            case "crear":
                string? nombre = c.Args.Posicionales.Count > 2 ? c.Args.Posicionales[2] : null;
                if (nombre is null)
                {
                    return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "nombre"), CodigosSalida.UsoIncorrecto);
                }

                string[] permisos = (c.Args.Valor("permisos") ?? PermisosLocales.Lectura).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                JsonObject cuerpo = new() { ["nombre"] = nombre, ["permisos"] = new JsonArray(permisos.Select(p => (JsonNode)JsonValue.Create(p)!).ToArray()) };
                using (HttpResponseMessage r = await EnviarJsonAsync(c, HttpMethod.Post, "/api/plataforma/credenciales", cuerpo, ct).ConfigureAwait(false))
                {
                    return await SalidaJsonOTextoAsync(c, r, n => TextosCli.Texto(c.Idioma, "ok.credencial_creada", n?["valor"]?.ToString() ?? string.Empty), ct).ConfigureAwait(false);
                }

            case "listar":
                using (HttpResponseMessage r = await EnviarAsync(c, HttpMethod.Get, "/api/plataforma/credenciales", null, ct).ConfigureAwait(false))
                {
                    return await SalidaJsonOTextoAsync(c, r, n => string.Join(Environment.NewLine, (n?.AsArray() ?? []).Select(x => x?["id"] + "  " + x?["nombre"] + "  " + x?["prefijo"] + "  " + string.Join(",", (x?["permisos"]?.AsArray() ?? []).Select(p => p?.ToString())) + (x?["revocada"]?.GetValue<bool>() == true ? "  (revocada)" : string.Empty))), ct).ConfigureAwait(false);
                }

            case "revocar":
                string? id = c.Args.Posicionales.Count > 2 ? c.Args.Posicionales[2] : null;
                if (id is null)
                {
                    return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "id"), CodigosSalida.UsoIncorrecto);
                }

                using (HttpResponseMessage r = await EnviarAsync(c, HttpMethod.Delete, "/api/plataforma/credenciales/" + Uri.EscapeDataString(id), null, ct).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode)
                    {
                        return await FalloAsync(c, r, ct).ConfigureAwait(false);
                    }

                    _salida.WriteLine(c.Json ? "{\"revocada\":true}" : TextosCli.Texto(c.Idioma, "ok.credencial_revocada"));
                    return CodigosSalida.Correcto;
                }

            default:
                return Uso(c, "credencial");
        }
    }

    private int Mantenedor(Contexto c, string sub)
    {
        try
        {
            switch (sub)
            {
                case "generar-claves":
                    {
                        string privada = c.Args.Valor("privada") ?? "clave-privada.txt";
                        string publica = c.Args.Valor("publica") ?? "clave-publica.txt";
                        (string clavePrivada, string clavePublica) = FirmadorManifiesto.GenerarPar();
                        File.WriteAllText(privada, clavePrivada);
                        File.WriteAllText(publica, clavePublica);
                        if (!OperatingSystem.IsWindows())
                        {
                            File.SetUnixFileMode(privada, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                        }

                        Escribir(c, new JsonObject { ["privada"] = privada, ["publica"] = publica, ["clavePublica"] = clavePublica }, TextosCli.Texto(c.Idioma, "ok.claves_generadas", privada));
                        return CodigosSalida.Correcto;
                    }

                case "sumas":
                    {
                        string? carpeta = c.Args.Posicionales.Count > 2 ? c.Args.Posicionales[2] : null;
                        if (carpeta is null || !Directory.Exists(carpeta))
                        {
                            return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "carpeta"), CodigosSalida.UsoIncorrecto);
                        }

                        string version = c.Args.Valor("version") ?? string.Empty;
                        if (!Version.TryParse(version, out _))
                        {
                            return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "--version"), CodigosSalida.UsoIncorrecto);
                        }

                        string plataforma = c.Args.Valor("plataforma") ?? "win-x64";
                        List<ComponenteActualizacion> componentes = [];
                        StringBuilder sumas = new();
                        foreach (string f in Directory.GetFiles(carpeta).OrderBy(x => x, StringComparer.Ordinal))
                        {
                            string nombre = Path.GetFileName(f);
                            if (nombre is "SHA256SUMS.txt" || nombre.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            using FileStream flujo = File.OpenRead(f);
                            string suma = ManifiestoActualizacionJson.Sha256Hex(flujo);
                            componentes.Add(new ComponenteActualizacion(nombre, plataforma, nombre, suma, new FileInfo(f).Length));
                            sumas.Append(suma).Append("  ").AppendLine(nombre);
                        }

                        ManifiestoActualizacion manifiesto = new(
                            version,
                            c.Args.Valor("canal") ?? "estable",
                            DateTimeOffset.UtcNow,
                            new Dictionary<string, string> { ["es"] = c.Args.Valor("novedades-es") ?? string.Empty, ["en"] = c.Args.Valor("novedades-en") ?? string.Empty },
                            componentes);
                        string salida = c.Args.Valor("salida") ?? "manifiesto.json";
                        File.WriteAllText(salida, ManifiestoActualizacionJson.Serializar(manifiesto));
                        File.WriteAllText(Path.Combine(carpeta, "SHA256SUMS.txt"), sumas.ToString());
                        Escribir(c, new JsonObject { ["manifiesto"] = salida, ["componentes"] = componentes.Count }, TextosCli.Texto(c.Idioma, "ok.manifiesto_creado", componentes.Count, salida));
                        return CodigosSalida.Correcto;
                    }

                case "firmar":
                    {
                        string? manifiesto = c.Args.Valor("manifiesto");
                        string? clave = c.Args.Valor("clave-privada");
                        if (manifiesto is null || clave is null)
                        {
                            return Error(c, TextosCli.Texto(c.Idioma, "error.falta_argumento", "--manifiesto --clave-privada"), CodigosSalida.UsoIncorrecto);
                        }

                        ManifiestoActualizacion? m = ManifiestoActualizacionJson.Leer(File.ReadAllText(manifiesto));
                        if (m is null)
                        {
                            return Error(c, TextosCli.Texto(c.Idioma, "error.datos_no_validos", manifiesto), CodigosSalida.DatosNoValidos);
                        }

                        SobreManifiestoFirmado sobre = FirmadorManifiesto.Firmar(m, File.ReadAllText(clave).Trim());
                        string salida = c.Args.Valor("salida") ?? (m.Canal + ".json");
                        File.WriteAllText(salida, ManifiestoActualizacionJson.SerializarSobre(sobre));
                        Escribir(c, new JsonObject { ["sobre"] = salida }, TextosCli.Texto(c.Idioma, "ok.manifiesto_firmado", salida));
                        return CodigosSalida.Correcto;
                    }

                default:
                    return Uso(c, "mantenedor");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or System.Security.Cryptography.CryptographicException)
        {
            return Error(c, TextosCli.Texto(c.Idioma, "error.escritura", ex.Message), CodigosSalida.Error);
        }
    }

    // ------------------------------------------------------------------ utilidades

    private string? ResolverCredencial(ArgumentosCli a, string baseUrl)
    {
        string? explicita = a.Valor("credencial") ?? _entorno("RADIOAFICIONADO_CREDENCIAL");
        if (!string.IsNullOrWhiteSpace(explicita))
        {
            return explicita.Trim();
        }

        // M9: el token de sesion local (permisos totales) solo se adjunta a un Servicio en este equipo (loopback), salvo confirmacion expresa.
        bool esLoopback = Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? uri) && uri.IsLoopback;
        if (!esLoopback && !a.Tiene("enviar-sesion-local"))
        {
            return null;
        }

        string datos = a.Valor("datos") ?? _entorno("RADIOAFICIONADO_DATOS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        string ruta = Path.Combine(datos, "sesion-local.token");
        try
        {
            return File.Exists(ruta) ? File.ReadAllText(ruta).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private Task<HttpResponseMessage> EnviarJsonAsync(Contexto c, HttpMethod metodo, string ruta, JsonNode cuerpo, CancellationToken ct) =>
        EnviarAsync(c, metodo, ruta, new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json"), ct);

    private async Task<HttpResponseMessage> EnviarAsync(Contexto c, HttpMethod metodo, string ruta, HttpContent? contenido, CancellationToken ct, string? frasePaso = null)
    {
        using HttpRequestMessage peticion = new(metodo, c.BaseUrl + ruta) { Content = contenido };
        if (!string.IsNullOrWhiteSpace(c.Credencial))
        {
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", c.Credencial);
        }

        if (!string.IsNullOrWhiteSpace(frasePaso))
        {
            peticion.Headers.TryAddWithoutValidation("X-Frase-Paso", frasePaso);
        }

        return await _http.SendAsync(peticion, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
    }

    private async Task<int> DescargarAsync(Contexto c, HttpMethod metodo, string ruta, JsonNode? cuerpo, string salida, CancellationToken ct)
    {
        HttpContent? contenido = cuerpo is null ? null : new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");
        using HttpResponseMessage r = await EnviarAsync(c, metodo, ruta, contenido, ct).ConfigureAwait(false);
        if (!r.IsSuccessStatusCode)
        {
            return await FalloAsync(c, r, ct).ConfigureAwait(false);
        }

        byte[] bytes = await r.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        try
        {
            await File.WriteAllBytesAsync(salida, bytes, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error(c, TextosCli.Texto(c.Idioma, "error.escritura", salida), CodigosSalida.Error);
        }

        Escribir(c, new JsonObject { ["fichero"] = salida, ["bytes"] = bytes.Length }, TextosCli.Texto(c.Idioma, "ok.guardado", salida, bytes.Length));
        return CodigosSalida.Correcto;
    }

    private async Task<int> SalidaJsonOTextoAsync(Contexto c, HttpResponseMessage r, Func<JsonNode?, string> texto, CancellationToken ct)
    {
        if (!r.IsSuccessStatusCode)
        {
            return await FalloAsync(c, r, ct).ConfigureAwait(false);
        }

        string cuerpo = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (c.Json)
        {
            _salida.WriteLine(string.IsNullOrWhiteSpace(cuerpo) ? "{}" : cuerpo);
            return CodigosSalida.Correcto;
        }

        JsonNode? nodo = null;
        try
        {
            nodo = string.IsNullOrWhiteSpace(cuerpo) ? null : JsonNode.Parse(cuerpo);
        }
        catch (JsonException)
        {
            // Un cuerpo que no es JSON se muestra tal cual.
        }

        _salida.WriteLine(nodo is null ? cuerpo : texto(nodo));
        return CodigosSalida.Correcto;
    }

    private async Task<int> FalloAsync(Contexto c, HttpResponseMessage r, CancellationToken ct)
    {
        string detalle = string.Empty;
        try
        {
            detalle = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            // Sin cuerpo legible: solo el codigo.
        }

        (int salida, string clave) = r.StatusCode switch
        {
            HttpStatusCode.Unauthorized => (CodigosSalida.NoAutorizado, "error.no_autorizado"),
            HttpStatusCode.Forbidden => (CodigosSalida.PermisoInsuficiente, "error.permiso_insuficiente"),
            HttpStatusCode.NotFound => (CodigosSalida.NoEncontrado, "error.no_encontrado"),
            HttpStatusCode.Conflict => (CodigosSalida.EnCurso, "error.en_curso"),
            HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.UnprocessableEntity => (CodigosSalida.DatosNoValidos, "error.datos_no_validos"),
            _ => (CodigosSalida.ErrorDelServicio, "error.servicio")
        };
        string texto = clave == "error.datos_no_validos" ? TextosCli.Texto(c.Idioma, clave, Resumir(detalle)) : (clave == "error.servicio" ? TextosCli.Texto(c.Idioma, clave, (int)r.StatusCode) : TextosCli.Texto(c.Idioma, clave));
        return Error(c, texto, salida, (int)r.StatusCode);
    }

    private static string Resumir(string cuerpo)
    {
        string t = cuerpo.ReplaceLineEndings(" ").Trim();
        return t.Length <= 300 ? t : t[..300];
    }

    private int Error(Contexto c, string texto, int codigo, int? http = null)
    {
        if (c.Json)
        {
            _salida.WriteLine(new JsonObject { ["error"] = texto, ["codigoSalida"] = codigo, ["http"] = http }.ToJsonString());
        }
        else
        {
            _errores.WriteLine(texto);
        }

        return codigo;
    }

    private void Escribir(Contexto c, JsonObject json, string texto) => _salida.WriteLine(c.Json ? json.ToJsonString() : texto);

    private int Uso(Contexto c, string comando) => Error(c, TextosCli.Texto(c.Idioma, "error.subcomando", comando), CodigosSalida.UsoIncorrecto);

    private int Desconocido(Contexto c, string comando) => Error(c, TextosCli.Texto(c.Idioma, "error.comando_desconocido", comando), CodigosSalida.UsoIncorrecto);

    private void Ayuda(Contexto c)
    {
        string i = c.Idioma;
        _salida.WriteLine(TextosCli.Texto(i, "ayuda.titulo"));
        _salida.WriteLine(TextosCli.Texto(i, "ayuda.uso"));
        _salida.WriteLine();
        _salida.WriteLine(TextosCli.Texto(i, "ayuda.comandos"));
        foreach (string clave in new[] { "estado", "contactos", "adif", "copia", "configuracion", "diagnostico", "credencial", "mantenedor" })
        {
            _salida.WriteLine("  " + TextosCli.Texto(i, "ayuda.cmd." + clave));
        }

        _salida.WriteLine();
        _salida.WriteLine(TextosCli.Texto(i, "ayuda.opciones"));
        foreach (string clave in new[] { "json", "url", "credencial", "datos", "idioma" })
        {
            _salida.WriteLine("  " + TextosCli.Texto(i, "ayuda.op." + clave));
        }

        _salida.WriteLine();
        _salida.WriteLine(TextosCli.Texto(i, "ayuda.salidas"));
    }

    private sealed record Contexto(ArgumentosCli Args, string Idioma, bool Json, string BaseUrl, string? Credencial);
}
