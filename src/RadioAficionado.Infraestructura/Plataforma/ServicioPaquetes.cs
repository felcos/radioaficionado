using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>
/// Paquetes de configuracion portables (zip con <c>manifiesto.json</c>): exportar, previsualizar e importar con copia previa y reversion.
/// </summary>
/// <remarks>
/// <para><b>Que incluye por defecto:</b> configuracion, perfiles, atajos (en accesibilidad), herramientas, alertas, servicios, plataforma y extensiones.
/// NO incluye secretos ni el libro de contactos (se exporta como ADIF).</para>
/// <para><b>Secretos:</b> sin peticion expresa se quitan de los JSON los campos con nombre secreto; con frase de paso viajan cifrados en
/// <c>secretos.cifrado</c> (PBKDF2 + AES-GCM). Al importar un paquete sin secretos se conservan los valores secretos locales.</para>
/// <para><b>Seguridad al importar:</b> tope de tamano, rutas relativas sin salir de la carpeta, sumas SHA-256 de cada fichero y lista cerrada de ficheros
/// reconocidos (lo demas se ignora con aviso). Si algo falla a medias se restaura el estado previo.</para>
/// </remarks>
public sealed class ServicioPaquetes : IServicioPaquetes
{
    private const long TopeDescomprimido = 400L * 1024 * 1024;

    private static readonly IReadOnlyList<DefinicionArea> _areas =
    [
        new("configuracion", ["configuracion.json", "configuracion-rig.json"], null, true),
        new("accesibilidad", ["accesibilidad.json"], null, true),
        new("perfiles", ["perfiles-radio.json", "ajustes-control-rig.json", "sdr-perfiles.json", "memorias-sdr.json", "packet.json", "ajustes-seguimiento-satelites.json", "seguimiento-satelites.json"], null, true),
        new("herramientas", ["herramientas-extra.json", "calculos-guardados.json", "cables-usuario.json", "filtros-guardados.json", "favoritos-concursos.json"], null, true),
        new("alertas", ["reglas-alertas.json"], null, true),
        new("servicios", ["servicios-en-linea.json"], null, true),
        new("plataforma", [ServicioAjustesPlataforma.NombreFichero], null, true),
        new("extensiones", [], "extensiones", true)
    ];

    /// <summary>Extensiones de ficheros ejecutables o de codigo nativo que nunca se importan en el area <c>extensiones</c> (H3, auditoria 2026-11-26).</summary>
    private static readonly string[] _extensionesBloqueadas = [".exe", ".dll", ".bat", ".cmd", ".ps1", ".sh", ".so", ".msi", ".com", ".scr", ".vbs", ".lnk", ".dylib"];

    private readonly string _carpetaDatos;
    private readonly IReadOnlyList<IFuenteSecretosPaquete> _fuentes;
    private readonly IRegistroAuditoriaConfig? _auditoria;
    private readonly Func<string> _versionApp;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly SemaphoreSlim _enCurso = new(1, 1);

    /// <summary>Crea el servicio.</summary>
    /// <param name="carpetaDatos">Carpeta de datos del usuario.</param>
    /// <param name="fuentes">Fuentes de secretos (opcional).</param>
    /// <param name="auditoria">Registro de cambios (opcional).</param>
    /// <param name="versionApp">Version de la aplicacion (nulo: la del ensamblado).</param>
    /// <param name="reloj">Reloj (nulo: hora UTC).</param>
    public ServicioPaquetes(
        string carpetaDatos,
        IEnumerable<IFuenteSecretosPaquete>? fuentes = null,
        IRegistroAuditoriaConfig? auditoria = null,
        Func<string>? versionApp = null,
        Func<DateTimeOffset>? reloj = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _carpetaDatos = carpetaDatos;
        _fuentes = (fuentes ?? []).ToList();
        _auditoria = auditoria;
        _versionApp = versionApp ?? (() => typeof(ServicioPaquetes).Assembly.GetName().Version?.ToString() ?? "0.0.0");
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public IReadOnlyList<AreaDisponible> ObtenerAreas() =>
        _areas.Select(a =>
        {
            int n = FicherosDelArea(a).Count;
            return new AreaDisponible(a.Id, n > 0, n, a.PorDefecto);
        }).ToList();

    /// <inheritdoc />
    public async Task<byte[]> ExportarAsync(OpcionesExportacion opciones, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        if (opciones.IncluirSecretos && (string.IsNullOrWhiteSpace(opciones.FrasePaso) || opciones.FrasePaso.Length < 8))
        {
            throw new ArgumentException("Para incluir secretos hace falta una frase de paso de al menos 8 caracteres.", nameof(opciones));
        }

        IEnumerable<DefinicionArea> elegidas = opciones.Areas is null
            ? _areas.Where(a => a.PorDefecto)
            : _areas.Where(a => opciones.Areas.Contains(a.Id, StringComparer.OrdinalIgnoreCase));

        List<AreaPaquete> manifiestoAreas = [];
        using MemoryStream salida = new();
        using (ZipArchive zip = new(salida, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (DefinicionArea area in elegidas)
            {
                ct.ThrowIfCancellationRequested();
                List<FicheroPaquete> ficheros = [];
                foreach (string ruta in FicherosDelArea(area))
                {
                    byte[] contenido = await File.ReadAllBytesAsync(Path.Combine(_carpetaDatos, ruta.Replace('/', Path.DirectorySeparatorChar)), ct).ConfigureAwait(false);
                    if (!opciones.IncluirSecretos && EsJson(ruta))
                    {
                        contenido = QuitarSecretos(contenido);
                    }

                    // Los campos estrictamente locales (ancla del actualizador, rutas de ejecutables, licencias) nunca viajan.
                    contenido = QuitarCamposLocales(ruta, contenido);
                    EscribirEntrada(zip, "areas/" + area.Id + "/" + ruta, contenido);
                    ficheros.Add(new FicheroPaquete(ruta, ManifiestoActualizacionJson.Sha256Hex(contenido), contenido.Length));
                }

                manifiestoAreas.Add(new AreaPaquete(area.Id, ficheros));
            }

            if (opciones.IncluirSecretos)
            {
                Dictionary<string, string> secretos = [];
                foreach (IFuenteSecretosPaquete fuente in _fuentes)
                {
                    foreach (KeyValuePair<string, string> par in await fuente.ExportarAsync(opciones.FrasePaso!, ct).ConfigureAwait(false))
                    {
                        secretos[fuente.Nombre + "/" + par.Key] = par.Value;
                    }
                }

                byte[] claro = JsonSerializer.SerializeToUtf8Bytes(secretos);
                EscribirEntrada(zip, ManifiestoPaquete.NombreSecretos, CifradorFrasePaso.Cifrar(claro, opciones.FrasePaso!));
            }

            ManifiestoPaquete manifiesto = new(ManifiestoPaquete.EsquemaActual, _versionApp(), _reloj(), manifiestoAreas, opciones.IncluirSecretos);
            EscribirEntrada(zip, ManifiestoPaquete.NombreManifiesto, Encoding.UTF8.GetBytes(manifiesto.ALJson()));
        }

        await Anotar("exportacion", "Paquete creado" + (opciones.IncluirSecretos ? " con secretos" : " sin secretos"), ct).ConfigureAwait(false);
        return salida.ToArray();
    }

    /// <inheritdoc />
    public Task<VistaPreviaImportacion> PrevisualizarAsync(byte[] paquete, CancellationToken ct = default)
    {
        Leido leido = Leer(paquete);
        return Task.FromResult(leido.Vista);
    }

    /// <inheritdoc />
    public async Task<ResultadoImportacion> ImportarAsync(byte[] paquete, OpcionesImportacion opciones, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        if (!await _enCurso.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return new ResultadoImportacion(false, "en_curso", [], [], false, null);
        }

        try
        {
            Leido leido = Leer(paquete);
            if (!leido.Vista.Valido || leido.Contenidos is null || leido.Manifiesto is null)
            {
                return new ResultadoImportacion(false, leido.Vista.Motivo, [], leido.Vista.Avisos, false, null);
            }

            List<string> avisos = [.. leido.Vista.Avisos];
            Dictionary<string, string>? secretos = null;
            bool quiereSecretos = leido.Vista.TieneSecretos && !string.IsNullOrWhiteSpace(opciones.FrasePaso);
            if (quiereSecretos)
            {
                byte[]? claro = CifradorFrasePaso.Descifrar(leido.Secretos ?? [], opciones.FrasePaso!);
                if (claro is null)
                {
                    return new ResultadoImportacion(false, "frase_incorrecta", [], avisos, false, null);
                }

                secretos = JsonSerializer.Deserialize<Dictionary<string, string>>(claro) ?? [];
            }
            else if (leido.Vista.TieneSecretos)
            {
                avisos.Add("secretos_omitidos");
            }

            IEnumerable<CambioImportacion> candidatos = leido.Vista.Cambios.Where(c => opciones.Areas is null || opciones.Areas.Contains(c.Area, StringComparer.OrdinalIgnoreCase));
            List<CambioImportacion> aplicar = candidatos.Where(c => c.Estado != EstadoCambioImportacion.SinCambios).ToList();
            if (aplicar.Count == 0 && secretos is null)
            {
                return new ResultadoImportacion(true, "sin_cambios", [], avisos, false, null);
            }

            string carpetaPrevia = Path.Combine(_carpetaDatos, "importaciones-previas", _reloj().UtcDateTime.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(carpetaPrevia);
            List<string> nuevos = [];
            try
            {
                foreach (CambioImportacion c in aplicar)
                {
                    string destino = Destino(c.Ruta);
                    if (File.Exists(destino))
                    {
                        string copia = Path.Combine(carpetaPrevia, c.Ruta.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(copia)!);
                        File.Copy(destino, copia, overwrite: true);
                    }
                    else
                    {
                        nuevos.Add(destino);
                    }
                }

                foreach (CambioImportacion c in aplicar)
                {
                    ct.ThrowIfCancellationRequested();
                    string destino = Destino(c.Ruta);
                    byte[] contenido = leido.Contenidos[c.Area + "/" + c.Ruta];
                    if (!leido.Manifiesto.IncluyeSecretos && EsJson(c.Ruta) && File.Exists(destino))
                    {
                        contenido = MezclarSecretosLocales(contenido, await File.ReadAllBytesAsync(destino, ct).ConfigureAwait(false));
                    }

                    if (EsFicheroConCamposLocales(c.Ruta) && File.Exists(destino))
                    {
                        contenido = ConservarCamposLocales(c.Ruta, contenido, await File.ReadAllBytesAsync(destino, ct).ConfigureAwait(false));
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
                    string temporal = destino + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
                    await File.WriteAllBytesAsync(temporal, contenido, ct).ConfigureAwait(false);
                    File.Move(temporal, destino, overwrite: true);
                }

                bool secretosAplicados = false;
                if (secretos is not null)
                {
                    foreach (IFuenteSecretosPaquete fuente in _fuentes)
                    {
                        Dictionary<string, string> propios = secretos
                            .Where(p => p.Key.StartsWith(fuente.Nombre + "/", StringComparison.Ordinal))
                            .ToDictionary(p => p.Key[(fuente.Nombre.Length + 1)..], p => p.Value);
                        if (propios.Count > 0 && !await fuente.ImportarAsync(propios, opciones.FrasePaso!, ct).ConfigureAwait(false))
                        {
                            throw new InvalidOperationException("La fuente de secretos " + fuente.Nombre + " no pudo aplicar los secretos.");
                        }

                        secretosAplicados |= propios.Count > 0;
                    }
                }

                await Anotar("importacion", aplicar.Count + " fichero(s) importados", ct).ConfigureAwait(false);
                return new ResultadoImportacion(true, "ok", aplicar, avisos, secretosAplicados, carpetaPrevia);
            }
            catch (Exception ex)
            {
                Revertir(aplicar, carpetaPrevia, nuevos);
                await Anotar("importacion", "Importacion fallida y revertida: " + ex.GetType().Name, CancellationToken.None).ConfigureAwait(false);
                return new ResultadoImportacion(false, "revertido", [], avisos, false, carpetaPrevia);
            }
        }
        finally
        {
            _enCurso.Release();
        }
    }

    private void Revertir(List<CambioImportacion> aplicados, string carpetaPrevia, List<string> nuevos)
    {
        foreach (CambioImportacion c in aplicados)
        {
            string destino = Destino(c.Ruta);
            string copia = Path.Combine(carpetaPrevia, c.Ruta.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                if (File.Exists(copia))
                {
                    File.Copy(copia, destino, overwrite: true);
                }
                else if (nuevos.Contains(destino) && File.Exists(destino))
                {
                    File.Delete(destino);
                }
            }
            catch (IOException)
            {
                // Se sigue revirtiendo el resto; la copia previa queda en disco para recuperacion manual.
            }
        }
    }

    private string Destino(string rutaRelativa) => Path.GetFullPath(Path.Combine(_carpetaDatos, rutaRelativa.Replace('/', Path.DirectorySeparatorChar)));

    private IReadOnlyList<string> FicherosDelArea(DefinicionArea area)
    {
        List<string> lista = [];
        foreach (string f in area.Ficheros)
        {
            if (File.Exists(Path.Combine(_carpetaDatos, f)))
            {
                lista.Add(f);
            }
        }

        if (area.Carpeta is not null)
        {
            string carpeta = Path.Combine(_carpetaDatos, area.Carpeta);
            if (Directory.Exists(carpeta))
            {
                int baseLen = _carpetaDatos.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length + 1;
                foreach (string f in Directory.EnumerateFiles(carpeta, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).Take(500))
                {
                    if (new FileInfo(f).Length <= 50L * 1024 * 1024)
                    {
                        lista.Add(f[baseLen..].Replace(Path.DirectorySeparatorChar, '/'));
                    }
                }
            }
        }

        return lista;
    }

    private Leido Leer(byte[] paquete)
    {
        if (paquete is null || paquete.Length == 0)
        {
            return Invalido("formato");
        }

        if (paquete.Length > ManifiestoPaquete.TamanoMaximo)
        {
            return Invalido("demasiado_grande");
        }

        try
        {
            using MemoryStream entrada = new(paquete, writable: false);
            using ZipArchive zip = new(entrada, ZipArchiveMode.Read);
            if (zip.Entries.Sum(e => e.Length) > TopeDescomprimido)
            {
                return Invalido("demasiado_grande");
            }

            ZipArchiveEntry? entradaManifiesto = zip.GetEntry(ManifiestoPaquete.NombreManifiesto);
            if (entradaManifiesto is null)
            {
                return Invalido("formato");
            }

            ManifiestoPaquete? manifiesto = ManifiestoPaquete.DesdeJson(Encoding.UTF8.GetString(LeerEntrada(entradaManifiesto)));
            if (manifiesto is null)
            {
                return Invalido("formato");
            }

            List<string> avisos = [];
            bool posterior = manifiesto.Esquema > ManifiestoPaquete.EsquemaActual;
            if (posterior)
            {
                avisos.Add("esquema_posterior");
            }

            Dictionary<string, byte[]> contenidos = [];
            List<CambioImportacion> cambios = [];
            foreach (AreaPaquete area in manifiesto.Areas)
            {
                DefinicionArea? definicion = _areas.FirstOrDefault(a => string.Equals(a.Id, area.Id, StringComparison.OrdinalIgnoreCase));
                if (definicion is null)
                {
                    avisos.Add("area_desconocida:" + area.Id);
                    continue;
                }

                foreach (FicheroPaquete f in area.Ficheros)
                {
                    if (!ManifiestoExtension.EsRutaRelativaSegura(f.Ruta) || !EsRutaDeArea(definicion, f.Ruta))
                    {
                        avisos.Add("fichero_ignorado:" + f.Ruta);
                        continue;
                    }

                    if (definicion.Carpeta is not null && EsFicheroPeligroso(f.Ruta))
                    {
                        avisos.Add("extension_bloqueada:" + f.Ruta);
                        continue;
                    }

                    ZipArchiveEntry? e = zip.GetEntry("areas/" + definicion.Id + "/" + f.Ruta);
                    if (e is null)
                    {
                        return Invalido("integridad", avisos);
                    }

                    byte[] contenido = LeerEntrada(e);
                    if (!string.Equals(ManifiestoActualizacionJson.Sha256Hex(contenido), f.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        return Invalido("integridad", avisos);
                    }

                    // Campos locales (H2/H3): se descartan del paquete y se avisa en la vista previa de lo que habria cambiado.
                    foreach (string campo in CamposLocalesPresentes(f.Ruta, contenido, Destino(f.Ruta)))
                    {
                        avisos.Add("campo_local_ignorado:" + f.Ruta + ":" + campo);
                    }

                    contenido = QuitarCamposLocales(f.Ruta, contenido);

                    contenidos[definicion.Id + "/" + f.Ruta] = contenido;
                    string destino = Destino(f.Ruta);
                    byte[]? local = File.Exists(destino) ? File.ReadAllBytes(destino) : null;
                    if (local is not null && !manifiesto.IncluyeSecretos && EsJson(f.Ruta))
                    {
                        // El paquete sin secretos se creo quitandolos: se compara con el fichero local tratado igual.
                        local = QuitarSecretos(local);
                    }

                    if (local is not null)
                    {
                        local = QuitarCamposLocales(f.Ruta, local);
                    }

                    EstadoCambioImportacion estado = local is null
                        ? EstadoCambioImportacion.Nuevo
                        : (local.AsSpan().SequenceEqual(contenido) ? EstadoCambioImportacion.SinCambios : EstadoCambioImportacion.Modificado);
                    cambios.Add(new CambioImportacion(definicion.Id, f.Ruta, estado));
                }
            }

            byte[]? secretos = null;
            if (manifiesto.IncluyeSecretos)
            {
                ZipArchiveEntry? es = zip.GetEntry(ManifiestoPaquete.NombreSecretos);
                secretos = es is null ? null : LeerEntrada(es);
            }

            VistaPreviaImportacion vista = new(true, string.Empty, manifiesto.Esquema, manifiesto.VersionApp, posterior, manifiesto.IncluyeSecretos && secretos is not null, cambios, avisos);
            return new Leido(vista, manifiesto, contenidos, secretos);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or ArgumentException or NotSupportedException)
        {
            return Invalido("formato");
        }
    }

    private static Leido Invalido(string motivo, IReadOnlyList<string>? avisos = null) =>
        new(new VistaPreviaImportacion(false, motivo, 0, string.Empty, false, false, [], avisos ?? []), null, null, null);

    private static bool EsRutaDeArea(DefinicionArea area, string ruta) =>
        area.Ficheros.Contains(ruta, StringComparer.Ordinal)
        || (area.Carpeta is not null && ruta.StartsWith(area.Carpeta + "/", StringComparison.Ordinal));

    private static byte[] LeerEntrada(ZipArchiveEntry entrada)
    {
        if (entrada.Length > ManifiestoPaquete.TamanoMaximo)
        {
            throw new InvalidDataException("Entrada demasiado grande.");
        }

        using Stream flujo = entrada.Open();
        using MemoryStream copia = new();
        byte[] buffer = new byte[81920];
        long total = 0;
        int leidos;
        while ((leidos = flujo.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += leidos;
            if (total > ManifiestoPaquete.TamanoMaximo)
            {
                throw new InvalidDataException("Entrada demasiado grande.");
            }

            copia.Write(buffer, 0, leidos);
        }

        return copia.ToArray();
    }

    private static void EscribirEntrada(ZipArchive zip, string nombre, byte[] contenido)
    {
        ZipArchiveEntry entrada = zip.CreateEntry(nombre, CompressionLevel.Optimal);
        using Stream flujo = entrada.Open();
        flujo.Write(contenido, 0, contenido.Length);
    }

    private static bool EsJson(string ruta) => ruta.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>True si la ruta es de un tipo ejecutable/nativo bloqueado, o usa flujos alternativos NTFS (<c>:</c>).</summary>
    internal static bool EsFicheroPeligroso(string ruta)
    {
        if (ruta.Contains(':', StringComparison.Ordinal))
        {
            return true;
        }

        // Windows ignora puntos y espacios finales: "x.exe." y "x.exe " siguen siendo ejecutables.
        string nombre = Path.GetFileName(ruta).TrimEnd('.', ' ');
        string extension = Path.GetExtension(nombre);
        return _extensionesBloqueadas.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    private static bool EsFicheroConCamposLocales(string ruta) =>
        string.Equals(ruta, ServicioAjustesPlataforma.NombreFichero, StringComparison.Ordinal)
        || string.Equals(ruta, "herramientas-extra.json", StringComparison.Ordinal);

    /// <summary>
    /// Campo estrictamente local de la raiz del JSON: en <c>plataforma.json</c>, <c>Actualizaciones</c> (URL, clave, canal, modo);
    /// en <c>herramientas-extra.json</c>, toda <c>Ruta*</c> (ejecutables) y <c>Licencia*</c> (aceptaciones).
    /// </summary>
    private static bool EsCampoLocal(string ruta, string campo)
    {
        if (string.Equals(ruta, ServicioAjustesPlataforma.NombreFichero, StringComparison.Ordinal))
        {
            return string.Equals(campo, "Actualizaciones", StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(ruta, "herramientas-extra.json", StringComparison.Ordinal)
            && (campo.StartsWith("Ruta", StringComparison.OrdinalIgnoreCase) || campo.StartsWith("Licencia", StringComparison.OrdinalIgnoreCase));
    }

    private static byte[] QuitarCamposLocales(string ruta, byte[] json)
    {
        if (!EsFicheroConCamposLocales(ruta))
        {
            return json;
        }

        try
        {
            if (JsonNode.Parse(json) is not JsonObject raiz)
            {
                return json;
            }

            foreach (string clave in raiz.Select(p => p.Key).Where(k => EsCampoLocal(ruta, k)).ToList())
            {
                raiz.Remove(clave);
            }

            return Encoding.UTF8.GetBytes(raiz.ToJsonString(FicheroJson.Opciones));
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static byte[] ConservarCamposLocales(string ruta, byte[] importado, byte[] local)
    {
        try
        {
            if (JsonNode.Parse(importado) is not JsonObject destino)
            {
                return importado;
            }

            if (JsonNode.Parse(local) is JsonObject origen)
            {
                foreach (KeyValuePair<string, JsonNode?> par in origen.Where(p => EsCampoLocal(ruta, p.Key)))
                {
                    destino[par.Key] = par.Value?.DeepClone();
                }
            }

            return Encoding.UTF8.GetBytes(destino.ToJsonString(FicheroJson.Opciones));
        }
        catch (JsonException)
        {
            return importado;
        }
    }

    private static IReadOnlyList<string> CamposLocalesPresentes(string ruta, byte[] importado, string destinoLocal)
    {
        if (!EsFicheroConCamposLocales(ruta))
        {
            return [];
        }

        try
        {
            if (JsonNode.Parse(importado) is not JsonObject raiz)
            {
                return [];
            }

            JsonObject? local = File.Exists(destinoLocal) ? JsonNode.Parse(File.ReadAllBytes(destinoLocal)) as JsonObject : null;
            List<string> distintos = [];
            foreach (KeyValuePair<string, JsonNode?> par in raiz.Where(p => EsCampoLocal(ruta, p.Key)))
            {
                string nuevo = par.Value?.ToJsonString() ?? "null";
                KeyValuePair<string, JsonNode?> propio = local?.FirstOrDefault(p => string.Equals(p.Key, par.Key, StringComparison.OrdinalIgnoreCase)) ?? default;
                string actual = propio.Key is null ? "null" : propio.Value?.ToJsonString() ?? "null";
                if (!string.Equals(nuevo, actual, StringComparison.Ordinal))
                {
                    distintos.Add(par.Key);
                }
            }

            return distintos;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static byte[] QuitarSecretos(byte[] json)
    {
        try
        {
            JsonNode? raiz = JsonNode.Parse(json);
            QuitarSecretos(raiz);
            return Encoding.UTF8.GetBytes(raiz?.ToJsonString(FicheroJson.Opciones) ?? "null");
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static void QuitarSecretos(JsonNode? nodo)
    {
        switch (nodo)
        {
            case JsonObject objeto:
                foreach (string clave in objeto.Select(p => p.Key).ToList())
                {
                    if (SaneadorDiagnostico.EsCampoSecreto(clave) && objeto[clave] is JsonValue)
                    {
                        objeto.Remove(clave);
                    }
                    else
                    {
                        QuitarSecretos(objeto[clave]);
                    }
                }

                break;
            case JsonArray lista:
                foreach (JsonNode? e in lista)
                {
                    QuitarSecretos(e);
                }

                break;
        }
    }

    private static byte[] MezclarSecretosLocales(byte[] importado, byte[] local)
    {
        try
        {
            JsonNode? i = JsonNode.Parse(importado);
            JsonNode? l = JsonNode.Parse(local);
            Mezclar(i, l);
            return Encoding.UTF8.GetBytes(i?.ToJsonString(FicheroJson.Opciones) ?? "null");
        }
        catch (JsonException)
        {
            return importado;
        }
    }

    private static void Mezclar(JsonNode? importado, JsonNode? local)
    {
        if (importado is JsonObject oi && local is JsonObject ol)
        {
            foreach (KeyValuePair<string, JsonNode?> par in ol)
            {
                if (SaneadorDiagnostico.EsCampoSecreto(par.Key) && par.Value is JsonValue && !oi.ContainsKey(par.Key))
                {
                    oi[par.Key] = par.Value.DeepClone();
                }
                else if (oi.ContainsKey(par.Key))
                {
                    Mezclar(oi[par.Key], par.Value);
                }
            }
        }
    }

    private Task Anotar(string tipo, string detalle, CancellationToken ct) => _auditoria is null ? Task.CompletedTask : _auditoria.RegistrarAsync(tipo, detalle, "interfaz", ct);

    private sealed record DefinicionArea(string Id, string[] Ficheros, string? Carpeta, bool PorDefecto);

    private sealed record Leido(VistaPreviaImportacion Vista, ManifiestoPaquete? Manifiesto, Dictionary<string, byte[]>? Contenidos, byte[]? Secretos);
}

/// <summary>Fuente de secretos de paquete basada en la clave maestra local (<c>IProtectorDatosLocales</c>): la clave viaja cifrada con la frase de paso.</summary>
public sealed class FuenteSecretosClaveLocal : IFuenteSecretosPaquete
{
    private readonly RadioAficionado.Dominio.Correo.IProtectorDatosLocales _protector;

    /// <summary>Crea la fuente.</summary>
    /// <param name="protector">Protector de datos locales.</param>
    public FuenteSecretosClaveLocal(RadioAficionado.Dominio.Correo.IProtectorDatosLocales protector)
    {
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    /// <inheritdoc />
    public string Nombre => "clave-local";

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, string>> ExportarAsync(string frase, CancellationToken ct = default)
    {
        IReadOnlyDictionary<string, string> secretos = new Dictionary<string, string> { ["copia"] = Convert.ToBase64String(_protector.ExportarClave(frase)) };
        return Task.FromResult(secretos);
    }

    /// <inheritdoc />
    public Task<bool> ImportarAsync(IReadOnlyDictionary<string, string> secretos, string frase, CancellationToken ct = default) =>
        Task.FromResult(secretos.TryGetValue("copia", out string? copia) && _protector.ImportarClave(Convert.FromBase64String(copia), frase));
}

/// <summary>Fuente de secretos de paquete que mueve ficheros ya cifrados con la clave local (por ejemplo los secretos de webhooks).</summary>
public sealed class FuenteSecretosFicheros : IFuenteSecretosPaquete
{
    private readonly string _carpeta;
    private readonly IReadOnlyList<string> _ficheros;

    /// <summary>Crea la fuente.</summary>
    /// <param name="nombre">Nombre de la fuente.</param>
    /// <param name="carpeta">Carpeta que contiene los ficheros.</param>
    /// <param name="ficheros">Nombres de fichero (sin rutas).</param>
    public FuenteSecretosFicheros(string nombre, string carpeta, IEnumerable<string> ficheros)
    {
        Nombre = nombre;
        _carpeta = carpeta;
        _ficheros = ficheros.Where(f => f == Path.GetFileName(f)).ToList();
    }

    /// <inheritdoc />
    public string Nombre { get; }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string>> ExportarAsync(string frase, CancellationToken ct = default)
    {
        Dictionary<string, string> datos = [];
        foreach (string f in _ficheros)
        {
            string ruta = Path.Combine(_carpeta, f);
            if (File.Exists(ruta))
            {
                datos[f] = Convert.ToBase64String(await File.ReadAllBytesAsync(ruta, ct).ConfigureAwait(false));
            }
        }

        return datos;
    }

    /// <inheritdoc />
    public async Task<bool> ImportarAsync(IReadOnlyDictionary<string, string> secretos, string frase, CancellationToken ct = default)
    {
        foreach (KeyValuePair<string, string> par in secretos.Where(p => _ficheros.Contains(p.Key)))
        {
            Directory.CreateDirectory(_carpeta);
            await File.WriteAllBytesAsync(Path.Combine(_carpeta, par.Key), Convert.FromBase64String(par.Value), ct).ConfigureAwait(false);
        }

        return true;
    }
}
