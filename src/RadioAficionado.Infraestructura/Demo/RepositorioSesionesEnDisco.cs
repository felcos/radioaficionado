using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>
/// Biblioteca de sesiones en una carpeta del usuario: lista (cerradas y sin cerrar), busca, importa con validacion estricta,
/// recupera grabaciones interrumpidas, controla la cuota de espacio y borra solo cuando el llamador ya confirmo.
/// </summary>
public sealed class RepositorioSesionesEnDisco : IRepositorioSesiones
{
    private readonly string _carpeta;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="carpeta">Carpeta de sesiones (se crea si no existe).</param>
    /// <param name="cuotaBytes">Cuota de espacio (0 = sin limite).</param>
    public RepositorioSesionesEnDisco(string carpeta, long cuotaBytes = 0)
    {
        if (string.IsNullOrWhiteSpace(carpeta))
        {
            throw new ArgumentException("La carpeta de sesiones es obligatoria.", nameof(carpeta));
        }

        _carpeta = Path.GetFullPath(carpeta);
        CuotaBytes = Math.Max(0, cuotaBytes);
        Directory.CreateDirectory(_carpeta);
    }

    /// <inheritdoc />
    public string Carpeta => _carpeta;

    /// <summary>Cuota de espacio configurada (0 = sin limite).</summary>
    public long CuotaBytes { get; set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<ResumenSesion>> ListarAsync(string? busqueda, CancellationToken ct = default)
    {
        List<ResumenSesion> lista = new();
        foreach (string ruta in Directory.EnumerateFiles(_carpeta, "*" + EmpaquetadorRasesion.Extension, SearchOption.TopDirectoryOnly))
        {
            ct.ThrowIfCancellationRequested();
            ManifiestoSesion? manifiesto = LeerManifiestoZip(ruta);
            if (manifiesto is not null)
            {
                lista.Add(Resumir(manifiesto, new FileInfo(ruta).Length, "cerrada"));
            }
        }

        foreach (string carpeta in Directory.EnumerateDirectories(_carpeta, "*" + GrabadorSesionEnDisco.SufijoTrabajo, SearchOption.TopDirectoryOnly))
        {
            ManifiestoSesion? manifiesto = LeerManifiestoCarpeta(carpeta);
            if (manifiesto is not null)
            {
                lista.Add(Resumir(manifiesto, TamanoCarpeta(carpeta), "sin_cerrar"));
            }
        }

        IEnumerable<ResumenSesion> resultado = lista.OrderByDescending(s => s.InicioUtc);
        if (!string.IsNullOrWhiteSpace(busqueda))
        {
            string b = busqueda.Trim();
            resultado = resultado.Where(s => Coincide(s, b));
        }

        return Task.FromResult<IReadOnlyList<ResumenSesion>>(resultado.ToList());
    }

    /// <inheritdoc />
    public Task<bool> BorrarAsync(Guid id, CancellationToken ct = default)
    {
        foreach (string ruta in Directory.EnumerateFiles(_carpeta, "*" + EmpaquetadorRasesion.Extension, SearchOption.TopDirectoryOnly))
        {
            ManifiestoSesion? manifiesto = LeerManifiestoZip(ruta);
            if (manifiesto?.Id == id)
            {
                File.Delete(ruta);
                return Task.FromResult(true);
            }
        }

        string trabajo = Path.Combine(_carpeta, id.ToString("N") + GrabadorSesionEnDisco.SufijoTrabajo);
        if (Directory.Exists(trabajo))
        {
            Directory.Delete(trabajo, recursive: true);
            return Task.FromResult(true);
        }

        return Task.FromResult(false);
    }

    /// <summary>Busca la ruta del archivo <c>.rasesion</c> de una sesion cerrada.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>Ruta o nulo.</returns>
    public string? BuscarRuta(Guid id)
    {
        foreach (string ruta in Directory.EnumerateFiles(_carpeta, "*" + EmpaquetadorRasesion.Extension, SearchOption.TopDirectoryOnly))
        {
            if (LeerManifiestoZip(ruta)?.Id == id)
            {
                return ruta;
            }
        }

        return null;
    }

    /// <summary>Abre y valida una sesion cerrada de la biblioteca.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="tolerante">True para abrir solo lo valido.</param>
    /// <returns>Sesion leida (nula si no existe o se rechaza) y el resultado de validacion.</returns>
    public (SesionLeida? Sesion, ResultadoValidacionSesion? Resultado) Abrir(Guid id, bool tolerante = false)
    {
        string? ruta = BuscarRuta(id);
        if (ruta is null)
        {
            return (null, null);
        }

        using ContenidoZipSesion contenido = new(ruta);
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido, null, tolerante);
        return (sesion, resultado);
    }

    /// <summary>Recupera una grabacion interrumpida hasta el ultimo evento valido y la empaqueta.</summary>
    /// <param name="id">Identificador de la sesion sin cerrar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ruta del <c>.rasesion</c> recuperado o nulo si no habia nada que recuperar.</returns>
    public async Task<string?> RecuperarAsync(Guid id, CancellationToken ct = default)
    {
        string trabajo = Path.Combine(_carpeta, id.ToString("N") + GrabadorSesionEnDisco.SufijoTrabajo);
        if (!Directory.Exists(trabajo))
        {
            return null;
        }

        (SesionLeida? sesion, _) = ValidadorSesion.Leer(new ContenidoCarpetaSesion(trabajo), null, tolerante: true);
        if (sesion is null)
        {
            return null;
        }

        ManifiestoSesion manifiesto = sesion.Manifiesto;
        manifiesto.DuracionSegundos = sesion.Eventos.Count > 0 ? sesion.Eventos.Max(e => e.TiempoRelativoSegundos) : 0;
        manifiesto.Contadores = sesion.Eventos.GroupBy(e => e.Tipo).ToDictionary(g => g.Key, g => (long)g.Count());
        manifiesto.Pistas = new List<string> { "eventos" };
        if (Directory.Exists(Path.Combine(trabajo, "audio")) && Directory.EnumerateFiles(Path.Combine(trabajo, "audio")).Any())
        {
            manifiesto.Pistas.Add("audio");
        }

        manifiesto.Notas = string.IsNullOrWhiteSpace(manifiesto.Notas) ? "Recuperada" : manifiesto.Notas + " (recuperada)";

        // Se reescribe el fichero de eventos con solo las lineas validas para que el paquete final sea integro.
        string rutaEventos = Path.Combine(trabajo, PartesSesion.Eventos);
        if (File.Exists(rutaEventos))
        {
            List<string> lineas = sesion.Eventos.Select(e => JsonSerializer.Serialize(e, OpcionesJsonSesion.Opciones)).ToList();
            await File.WriteAllLinesAsync(rutaEventos, lineas, new System.Text.UTF8Encoding(false), ct).ConfigureAwait(false);
        }

        return await GrabadorSesionEnDisco.CerrarAsync(trabajo, manifiesto, ct).ConfigureAwait(false);
    }

    /// <summary>Importa un archivo de sesion recibido: lo valida (rutas, tamanos, version, huellas) y solo si es valido lo copia a la biblioteca.</summary>
    /// <param name="rutaArchivo">Archivo <c>.rasesion</c> recibido.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la validacion; si es valido, la sesion queda en la biblioteca.</returns>
    public Task<ResultadoValidacionSesion> ImportarAsync(string rutaArchivo, CancellationToken ct = default)
    {
        ResultadoValidacionSesion resultado;
        try
        {
            using ContenidoZipSesion contenido = new(rutaArchivo);
            (SesionLeida? sesion, resultado) = ValidadorSesion.Leer(contenido);
            if (sesion is null)
            {
                return Task.FromResult(resultado);
            }

            string nombre = "importada_" + sesion.Manifiesto.Id.ToString("N")[..12] + EmpaquetadorRasesion.Extension;
            File.Copy(rutaArchivo, Path.Combine(_carpeta, nombre), overwrite: false);
        }
        catch (InvalidDataException)
        {
            resultado = new ResultadoValidacionSesion(false, null, new[] { "Demo_Err_ArchivoCorrupto" }, Array.Empty<string>(), null);
        }
        catch (IOException)
        {
            resultado = new ResultadoValidacionSesion(false, null, new[] { "Demo_Err_ArchivoCorrupto" }, Array.Empty<string>(), null);
        }

        return Task.FromResult(resultado);
    }

    /// <summary>Espacio total que ocupan las sesiones.</summary>
    /// <returns>Bytes.</returns>
    public long EspacioUsado()
    {
        long total = 0;
        foreach (string f in Directory.EnumerateFiles(_carpeta, "*", SearchOption.AllDirectories))
        {
            total += new FileInfo(f).Length;
        }

        return total;
    }

    /// <summary>True si el espacio usado supera la cuota configurada.</summary>
    public bool CuotaSuperada => CuotaBytes > 0 && EspacioUsado() > CuotaBytes;

    /// <summary>Propone que sesiones borrar (las mas antiguas) para volver a la cuota. No borra nada.</summary>
    /// <returns>Identificadores propuestos, de mas antigua a mas reciente.</returns>
    public async Task<IReadOnlyList<Guid>> ProponerBorradoAsync()
    {
        if (CuotaBytes <= 0)
        {
            return Array.Empty<Guid>();
        }

        long usado = EspacioUsado();
        List<Guid> propuesta = new();
        IReadOnlyList<ResumenSesion> sesiones = await ListarAsync(null).ConfigureAwait(false);
        foreach (ResumenSesion s in sesiones.Where(s => s.Estado == "cerrada").OrderBy(s => s.InicioUtc))
        {
            if (usado <= CuotaBytes)
            {
                break;
            }

            propuesta.Add(s.Id);
            usado -= s.TamanoBytes;
        }

        return propuesta;
    }

    private static bool Coincide(ResumenSesion s, string b) =>
        s.Nombre.Contains(b, StringComparison.OrdinalIgnoreCase)
        || s.Etiquetas.Any(e => e.Contains(b, StringComparison.OrdinalIgnoreCase))
        || s.InicioUtc.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture).Contains(b, StringComparison.Ordinal)
        || s.Origen.Contains(b, StringComparison.OrdinalIgnoreCase);

    private static ResumenSesion Resumir(ManifiestoSesion m, long tamano, string estado) =>
        new(m.Id, string.IsNullOrWhiteSpace(m.Nombre) ? m.Id.ToString("N")[..8] : m.Nombre, m.InicioUtc, m.DuracionSegundos, m.Origen, m.Etiquetas, tamano, estado);

    private static ManifiestoSesion? LeerManifiestoZip(string ruta)
    {
        try
        {
            using ContenidoZipSesion contenido = new(ruta);
            using Stream flujo = contenido.Abrir(PartesSesion.Manifiesto);
            return Migrar(flujo);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static ManifiestoSesion? LeerManifiestoCarpeta(string carpeta)
    {
        try
        {
            string ruta = Path.Combine(carpeta, PartesSesion.Manifiesto);
            if (!File.Exists(ruta))
            {
                return null;
            }

            using FileStream flujo = new(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return Migrar(flujo);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private static ManifiestoSesion? Migrar(Stream flujo)
    {
        if (JsonNode.Parse(flujo, null, new JsonDocumentOptions { MaxDepth = 16 }) is not JsonObject raiz)
        {
            return null;
        }

        return MigradorSesion.Migrar(raiz).Manifiesto;
    }

    private static long TamanoCarpeta(string carpeta) =>
        Directory.EnumerateFiles(carpeta, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
}
