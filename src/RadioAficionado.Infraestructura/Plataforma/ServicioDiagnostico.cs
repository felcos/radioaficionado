using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>
/// Paquete de diagnostico sin datos sensibles: registros recientes, versiones, estado y configuracion saneada, con vista previa de contenido y de lo
/// ocultado. Todo texto pasa por <see cref="SaneadorDiagnostico"/> (campos secretos por nombre, patrones, secretos conocidos y rutas con el usuario).
/// NUNCA incluye bases de datos, el libro de contactos, ficheros de clave ni los valores de credenciales.
/// </summary>
public sealed class ServicioDiagnostico : IServicioDiagnostico
{
    private static readonly string[] _ficherosJson =
    [
        "configuracion.json", "configuracion-rig.json", ServicioAjustesPlataforma.NombreFichero, "accesibilidad.json", "servicios-en-linea.json",
        "perfiles-radio.json", "ajustes-control-rig.json", "packet.json", "herramientas-extra.json"
    ];

    private static readonly string[] _herramientas = ["rigctld", "rotctld", "direwolf", "pat", "satdump", "jt9", "wsprd", "nec2c"];

    private readonly string _carpetaDatos;
    private readonly string? _carpetaRegistros;
    private readonly IAlmacenCredencialesLocales? _credenciales;
    private readonly IRegistroAuditoriaConfig? _auditoria;
    private readonly Func<IEnumerable<string>> _secretosConocidos;
    private readonly Func<string, bool> _existeHerramienta;
    private readonly Func<DateTimeOffset> _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="carpetaDatos">Carpeta de datos.</param>
    /// <param name="carpetaRegistros">Carpeta de registros (<c>logs</c>), o nula si no hay.</param>
    /// <param name="secretosConocidos">Proveedor de valores secretos concretos que no deben aparecer (nulo: ninguno).</param>
    /// <param name="credenciales">Almacen de credenciales (solo se resume cuantas hay; nunca valores ni sumas).</param>
    /// <param name="auditoria">Registro de cambios de configuracion (se incluye saneado).</param>
    /// <param name="existeHerramienta">Detector de herramientas externas por nombre (nulo: busca en el PATH).</param>
    /// <param name="reloj">Reloj (nulo: hora UTC).</param>
    public ServicioDiagnostico(
        string carpetaDatos,
        string? carpetaRegistros = null,
        Func<IEnumerable<string>>? secretosConocidos = null,
        IAlmacenCredencialesLocales? credenciales = null,
        IRegistroAuditoriaConfig? auditoria = null,
        Func<string, bool>? existeHerramienta = null,
        Func<DateTimeOffset>? reloj = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _carpetaDatos = carpetaDatos;
        _carpetaRegistros = carpetaRegistros;
        _secretosConocidos = secretosConocidos ?? (() => []);
        _credenciales = credenciales;
        _auditoria = auditoria;
        _existeHerramienta = existeHerramienta ?? EstaEnElPath;
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public async Task<VistaPreviaDiagnostico> PrevisualizarAsync(CancellationToken ct = default)
    {
        (List<(string Nombre, string Contenido, ElementoDiagnostico Elemento)> contenidos, List<string> avisos) = await GenerarAsync(ct).ConfigureAwait(false);
        return new VistaPreviaDiagnostico(contenidos.Select(c => c.Elemento).ToList(), avisos);
    }

    /// <inheritdoc />
    public async Task<byte[]> CrearAsync(CancellationToken ct = default)
    {
        (List<(string Nombre, string Contenido, ElementoDiagnostico Elemento)> contenidos, _) = await GenerarAsync(ct).ConfigureAwait(false);
        using MemoryStream salida = new();
        using (ZipArchive zip = new(salida, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string nombre, string contenido, _) in contenidos)
            {
                ZipArchiveEntry entrada = zip.CreateEntry(nombre, CompressionLevel.Optimal);
                await using Stream flujo = entrada.Open();
                byte[] bytes = Encoding.UTF8.GetBytes(contenido);
                await flujo.WriteAsync(bytes, ct).ConfigureAwait(false);
            }
        }

        return salida.ToArray();
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ComprobacionSalud>> ComprobarSaludAsync(CancellationToken ct = default)
    {
        List<ComprobacionSalud> lista =
        [
            new("version", "ok", typeof(ServicioDiagnostico).Assembly.GetName().Version + " / .NET " + Environment.Version + " / " + RuntimeInformation.OSDescription),
            ComprobarEscritura(),
            ComprobarDisco()
        ];

        foreach (string herramienta in _herramientas)
        {
            bool esta = _existeHerramienta(herramienta);
            lista.Add(new ComprobacionSalud("herramienta:" + herramienta, esta ? "ok" : "aviso", esta ? "detectada" : "no_detectada"));
        }

        return Task.FromResult<IReadOnlyList<ComprobacionSalud>>(lista);
    }

    private ComprobacionSalud ComprobarEscritura()
    {
        try
        {
            Directory.CreateDirectory(_carpetaDatos);
            string prueba = Path.Combine(_carpetaDatos, ".escritura-" + Guid.NewGuid().ToString("N")[..6] + ".tmp");
            File.WriteAllText(prueba, "x");
            File.Delete(prueba);
            return new ComprobacionSalud("carpeta_datos", "ok", "escritura_permitida");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ComprobacionSalud("carpeta_datos", "error", "sin_permiso_de_escritura");
        }
    }

    private ComprobacionSalud ComprobarDisco()
    {
        try
        {
            string raiz = Path.GetPathRoot(Path.GetFullPath(_carpetaDatos)) ?? _carpetaDatos;
            long libre = new DriveInfo(raiz).AvailableFreeSpace;
            long mb = libre / (1024 * 1024);
            string estado = mb < 50 ? "error" : mb < 500 ? "aviso" : "ok";
            return new ComprobacionSalud("disco", estado, mb + " MB libres");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return new ComprobacionSalud("disco", "aviso", "no_disponible");
        }
    }

    private async Task<(List<(string Nombre, string Contenido, ElementoDiagnostico Elemento)> Contenidos, List<string> Avisos)> GenerarAsync(CancellationToken ct)
    {
        SaneadorDiagnostico saneador = new(_secretosConocidos());
        List<(string, string, ElementoDiagnostico)> lista = [];
        List<string> avisos = [];

        void Anadir(string nombre, string origen, string original, string saneado)
        {
            lista.Add((nombre, saneado, new ElementoDiagnostico(nombre, origen, Encoding.UTF8.GetByteCount(saneado), Ocultados(original, saneado))));
        }

        string versiones = "app=" + typeof(ServicioDiagnostico).Assembly.GetName().Version + Environment.NewLine
            + "dotnet=" + Environment.Version + Environment.NewLine
            + "so=" + RuntimeInformation.OSDescription + Environment.NewLine
            + "arquitectura=" + RuntimeInformation.OSArchitecture + Environment.NewLine
            + "fecha=" + _reloj().ToString("O") + Environment.NewLine;
        Anadir("versiones.txt", "sistema", versiones, SaneadorDiagnostico.SanearRutas(versiones));

        IReadOnlyList<ComprobacionSalud> salud = await ComprobarSaludAsync(ct).ConfigureAwait(false);
        string textoSalud = string.Join(Environment.NewLine, salud.Select(s => s.Id + "\t" + s.Estado + "\t" + s.Detalle)) + Environment.NewLine;
        Anadir("salud.txt", "sistema", textoSalud, saneador.SanearTexto(textoSalud));

        foreach (string fichero in _ficherosJson)
        {
            string ruta = Path.Combine(_carpetaDatos, fichero);
            if (!File.Exists(ruta))
            {
                continue;
            }

            string original = await LeerAsync(ruta, 512 * 1024, ct).ConfigureAwait(false);
            Anadir("configuracion/" + fichero, "carpeta de datos", original, saneador.SanearJson(original));
        }

        if (_credenciales is not null)
        {
            IReadOnlyList<CredencialLocal> creds = await _credenciales.ListarAsync(ct).ConfigureAwait(false);
            string resumen = "credenciales_locales_activas=" + creds.Count(c => !c.Revocada) + Environment.NewLine + "credenciales_locales_revocadas=" + creds.Count(c => c.Revocada) + Environment.NewLine;
            Anadir("credenciales-resumen.txt", "credenciales locales (solo recuento)", resumen, resumen);
        }

        if (_auditoria is not null)
        {
            IReadOnlyList<EntradaAuditoriaConfig> cambios = await _auditoria.UltimasAsync(200, ct).ConfigureAwait(false);
            string original = string.Join(Environment.NewLine, cambios.Select(c => c.Fecha.ToString("O") + "\t" + c.Tipo + "\t" + c.Origen + "\t" + c.Detalle));
            Anadir("cambios-configuracion.txt", "registro de cambios", original, saneador.SanearTexto(original));
        }

        if (_carpetaRegistros is not null && Directory.Exists(_carpetaRegistros))
        {
            foreach (FileInfo registro in new DirectoryInfo(_carpetaRegistros).GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc).Take(3))
            {
                string original = await LeerFinalAsync(registro.FullName, 256 * 1024, ct).ConfigureAwait(false);
                Anadir("registros/" + registro.Name, "registro (ultimos 256 KB)", original, saneador.SanearTexto(original));
            }
        }
        else
        {
            avisos.Add("sin_registros");
        }

        avisos.Add("excluido:bases_de_datos");
        avisos.Add("excluido:claves_y_credenciales");
        return (lista, avisos);
    }

    private static int Ocultados(string original, string saneado)
    {
        int Contar(string texto, string marca) => (texto.Length - texto.Replace(marca, string.Empty, StringComparison.Ordinal).Length) / marca.Length;
        return Math.Max(0, (Contar(saneado, SaneadorDiagnostico.MarcadorOculto) - Contar(original, SaneadorDiagnostico.MarcadorOculto))
            + (Contar(saneado, SaneadorDiagnostico.MarcadorUsuario) - Contar(original, SaneadorDiagnostico.MarcadorUsuario)));
    }

    private static async Task<string> LeerAsync(string ruta, int maximo, CancellationToken ct)
    {
        await using FileStream f = new(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        byte[] buffer = new byte[Math.Min(maximo, f.Length)];
        int leidos = await f.ReadAsync(buffer, ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(buffer, 0, leidos);
    }

    private static async Task<string> LeerFinalAsync(string ruta, int maximo, CancellationToken ct)
    {
        await using FileStream f = new(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        long inicio = Math.Max(0, f.Length - maximo);
        f.Seek(inicio, SeekOrigin.Begin);
        byte[] buffer = new byte[f.Length - inicio];
        int leidos = await f.ReadAsync(buffer, ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(buffer, 0, leidos);
    }

    private static bool EstaEnElPath(string nombre)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string[] extensiones = OperatingSystem.IsWindows() ? [".exe", ".cmd", ".bat", string.Empty] : [string.Empty];
        foreach (string carpeta in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (string ext in extensiones)
            {
                try
                {
                    if (File.Exists(Path.Combine(carpeta.Trim('"'), nombre + ext)))
                    {
                        return true;
                    }
                }
                catch (ArgumentException)
                {
                    // Entrada del PATH con caracteres no validos: se ignora.
                }
            }
        }

        return false;
    }
}
