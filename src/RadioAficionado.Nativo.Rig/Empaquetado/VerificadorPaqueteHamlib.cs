using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace RadioAficionado.Nativo.Rig.Empaquetado;

/// <summary>Gravedad de un hallazgo de la verificacion del paquete.</summary>
public enum NivelHallazgoPaquete
{
    /// <summary>Informacion.</summary>
    Info = 0,

    /// <summary>Aviso: no impide distribuir, pero hay que mirarlo.</summary>
    Aviso = 1,

    /// <summary>Error: el paquete no se debe distribuir.</summary>
    Error = 2
}

/// <summary>Codigos estables de los hallazgos (los usan las pruebas y el script de publicacion).</summary>
public static class CodigosPaqueteHamlib
{
    /// <summary>El manifiesto no se pudo leer.</summary>
    public const string ManifiestoInvalido = "manifiesto_invalido";

    /// <summary>Faltan valores (version o huellas) por rellenar en el manifiesto.</summary>
    public const string ManifiestoSinRellenar = "manifiesto_sin_rellenar";

    /// <summary>Un nombre del manifiesto contiene carpetas u otros caracteres no seguros.</summary>
    public const string NombreNoSeguro = "nombre_no_seguro";

    /// <summary>El directorio de binarios no existe.</summary>
    public const string DirectorioNoExiste = "directorio_no_existe";

    /// <summary>Falta un archivo del manifiesto.</summary>
    public const string ArchivoFaltante = "archivo_faltante";

    /// <summary>La huella SHA-256 no coincide.</summary>
    public const string HashDistinto = "hash_distinto";

    /// <summary>La version de Hamlib no coincide con la del manifiesto.</summary>
    public const string VersionDistinta = "version_distinta";

    /// <summary>No se pudo averiguar la version de Hamlib.</summary>
    public const string VersionNoDetectada = "version_no_detectada";

    /// <summary>Hay un binario en el directorio que el manifiesto no declara.</summary>
    public const string ArchivoNoDeclarado = "archivo_no_declarado";

    /// <summary>El archivo es un enlace simbolico o punto de reanalisis.</summary>
    public const string EnlaceSimbolico = "enlace_simbolico";

    /// <summary><c>rotctld</c> no esta en el paquete (lo necesita el PRP de satelites y rotor).</summary>
    public const string RotctldAusente = "rotctld_ausente";

    /// <summary>La copia al destino no coincide con la huella.</summary>
    public const string CopiaCorrupta = "copia_corrupta";
}

/// <summary>Un hallazgo de la verificacion.</summary>
/// <param name="Nivel">Gravedad.</param>
/// <param name="Codigo">Codigo estable (<see cref="CodigosPaqueteHamlib"/>).</param>
/// <param name="Mensaje">Texto para el usuario.</param>
public sealed record HallazgoPaqueteHamlib(NivelHallazgoPaquete Nivel, string Codigo, string Mensaje);

/// <summary>Opciones de la verificacion.</summary>
/// <param name="ExigirRotctld">True para tratar la ausencia de <c>rotctld</c> como error.</param>
/// <param name="Estricto">True para tratar un binario no declarado en el manifiesto como error (por defecto en el publish).</param>
public sealed record OpcionesVerificacionHamlib(bool ExigirRotctld = false, bool Estricto = true);

/// <summary>Resultado de verificar un directorio de binarios contra el manifiesto.</summary>
/// <param name="Hallazgos">Todos los hallazgos.</param>
/// <param name="VersionDetectada">Version que declara <c>rigctld</c> (null si no se pudo leer).</param>
/// <param name="ArchivosVerificados">Nombres de los archivos cuya huella coincide (los unicos que se pueden copiar).</param>
public sealed record InformePaqueteHamlib(
    IReadOnlyList<HallazgoPaqueteHamlib> Hallazgos,
    string? VersionDetectada,
    IReadOnlyList<string> ArchivosVerificados)
{
    /// <summary>True si no hay ningun error.</summary>
    public bool Correcto => Hallazgos.All(h => h.Nivel != NivelHallazgoPaquete.Error);

    /// <summary>
    /// Codigo de salida del proceso: 0 correcto, 2 manifiesto sin rellenar o invalido, 3 directorio o archivos que faltan,
    /// 1 huella, version u otro error de contenido.
    /// </summary>
    public int CodigoSalida
    {
        get
        {
            List<string> errores = Hallazgos.Where(h => h.Nivel == NivelHallazgoPaquete.Error).Select(h => h.Codigo).ToList();
            if (errores.Count == 0)
            {
                return 0;
            }

            if (errores.Any(c => c is CodigosPaqueteHamlib.ManifiestoInvalido or CodigosPaqueteHamlib.ManifiestoSinRellenar or CodigosPaqueteHamlib.NombreNoSeguro))
            {
                return 2;
            }

            if (errores.Any(c => c is CodigosPaqueteHamlib.DirectorioNoExiste or CodigosPaqueteHamlib.ArchivoFaltante))
            {
                return 3;
            }

            return 1;
        }
    }
}

/// <summary>Averigua la version de Hamlib de un ejecutable.</summary>
public interface IProbadorVersionHamlib
{
    /// <summary>Ejecuta el programa con <c>--version</c> y devuelve la version (por ejemplo, 4.6.1).</summary>
    /// <param name="rutaEjecutable">Ruta de <c>rigctld</c>.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La version o null si no se pudo leer.</returns>
    Task<string?> ObtenerVersionAsync(string rutaEjecutable, CancellationToken ct = default);
}

/// <summary>
/// Lee la version ejecutando <c>rigctld --version</c> (sin shell, argumentos separados, con tiempo maximo). Solo se llama DESPUES de
/// comprobar la huella del ejecutable.
/// </summary>
public sealed partial class ProbadorVersionRigctld : IProbadorVersionHamlib
{
    private static readonly TimeSpan _tiempoMaximo = TimeSpan.FromSeconds(5);

    [GeneratedRegex(@"Hamlib\s+(\d+(?:\.\d+)+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexVersion();

    /// <summary>Extrae la version de la salida de <c>--version</c>.</summary>
    /// <param name="salida">Texto de salida.</param>
    /// <returns>La version o null.</returns>
    public static string? ExtraerVersion(string? salida)
    {
        if (string.IsNullOrWhiteSpace(salida))
        {
            return null;
        }

        Match coincidencia = RegexVersion().Match(salida);
        return coincidencia.Success ? coincidencia.Groups[1].Value : null;
    }

    /// <inheritdoc />
    public async Task<string?> ObtenerVersionAsync(string rutaEjecutable, CancellationToken ct = default)
    {
        ProcessStartInfo inicio = new(rutaEjecutable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        inicio.ArgumentList.Add("--version");

        try
        {
            using Process? proceso = Process.Start(inicio);
            if (proceso is null)
            {
                return null;
            }

            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_tiempoMaximo);

            Task<string> salida = proceso.StandardOutput.ReadToEndAsync(limite.Token);
            Task<string> error = proceso.StandardError.ReadToEndAsync(limite.Token);
            try
            {
                await proceso.WaitForExitAsync(limite.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                proceso.Kill(entireProcessTree: true);
                return null;
            }

            return ExtraerVersion(await salida.ConfigureAwait(false)) ?? ExtraerVersion(await error.ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}

/// <summary>
/// Verifica un directorio de binarios oficiales de Hamlib contra el manifiesto: presencia, SHA-256 de cada archivo y version de
/// <c>rigctld</c> (Art. 22). No descarga nada.
/// </summary>
/// <remarks>
/// <para>Seguro por defecto: un manifiesto con valores sin rellenar, un nombre con carpetas o un enlace simbolico son errores. La version
/// solo se pide al ejecutable cuando su huella ya coincide (nunca se ejecuta un binario no verificado).</para>
/// </remarks>
public sealed class VerificadorPaqueteHamlib
{
    private static readonly string[] _extensionesBinarias = [".exe", ".dll", ".so", ".dylib"];

    private readonly IProbadorVersionHamlib _probador;

    /// <summary>Crea el verificador.</summary>
    /// <param name="probador">Lector de la version de <c>rigctld</c>.</param>
    public VerificadorPaqueteHamlib(IProbadorVersionHamlib probador)
    {
        _probador = probador ?? throw new ArgumentNullException(nameof(probador));
    }

    /// <summary>Indica si un nombre de archivo es seguro (sin carpetas, sin `..`, sin caracteres de control).</summary>
    /// <param name="nombre">Nombre del manifiesto.</param>
    /// <returns>True si es un nombre simple.</returns>
    public static bool EsNombreSeguro(string? nombre)
    {
        return !string.IsNullOrWhiteSpace(nombre)
            && nombre.Length <= 100
            && nombre == Path.GetFileName(nombre)
            && nombre != "."
            && nombre != ".."
            && !nombre.Any(c => char.IsControl(c) || c is '/' or '\\' or ':');
    }

    /// <summary>Indica si un texto es una huella SHA-256 valida (64 caracteres hexadecimales).</summary>
    /// <param name="texto">Texto.</param>
    /// <returns>True si es valida.</returns>
    public static bool EsSha256Valido(string? texto)
    {
        return texto is not null && texto.Length == 64 && texto.All(Uri.IsHexDigit);
    }

    /// <summary>Calcula la huella SHA-256 de un archivo en minusculas.</summary>
    /// <param name="ruta">Archivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Huella en hexadecimal.</returns>
    public static async Task<string> CalcularSha256Async(string ruta, CancellationToken ct = default)
    {
        await using FileStream flujo = new(ruta, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        byte[] huella = await SHA256.HashDataAsync(flujo, ct).ConfigureAwait(false);
        return Convert.ToHexString(huella).ToLowerInvariant();
    }

    /// <summary>Verifica el directorio contra el manifiesto.</summary>
    /// <param name="directorio">Directorio con los binarios oficiales descomprimidos.</param>
    /// <param name="manifiesto">Manifiesto.</param>
    /// <param name="opciones">Opciones (por defecto, estricto).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Informe con todos los hallazgos.</returns>
    public async Task<InformePaqueteHamlib> VerificarAsync(
        string directorio,
        ManifiestoHamlib manifiesto,
        OpcionesVerificacionHamlib? opciones = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(manifiesto);
        OpcionesVerificacionHamlib ajustes = opciones ?? new OpcionesVerificacionHamlib();
        List<HallazgoPaqueteHamlib> hallazgos = new();
        List<string> verificados = new();

        ValidarManifiesto(manifiesto, hallazgos);
        if (hallazgos.Any(h => h.Nivel == NivelHallazgoPaquete.Error))
        {
            return new InformePaqueteHamlib(hallazgos, null, verificados);
        }

        if (string.IsNullOrWhiteSpace(directorio) || !Directory.Exists(directorio))
        {
            hallazgos.Add(Error(CodigosPaqueteHamlib.DirectorioNoExiste, "El directorio de binarios de Hamlib no existe."));
            return new InformePaqueteHamlib(hallazgos, null, verificados);
        }

        foreach (ArchivoManifiestoHamlib archivo in manifiesto.Archivos.Concat(manifiesto.Licencias))
        {
            await VerificarArchivoAsync(directorio, archivo, hallazgos, verificados, ct).ConfigureAwait(false);
        }

        string? version = await VerificarVersionAsync(directorio, manifiesto, verificados, hallazgos, ct).ConfigureAwait(false);
        AvisarDeRotctld(manifiesto, verificados, ajustes, hallazgos);

        if (ajustes.Estricto)
        {
            DetectarBinariosNoDeclarados(directorio, manifiesto, hallazgos);
        }

        return new InformePaqueteHamlib(hallazgos, version, verificados);
    }

    private static void ValidarManifiesto(ManifiestoHamlib manifiesto, List<HallazgoPaqueteHamlib> hallazgos)
    {
        foreach (ArchivoManifiestoHamlib archivo in manifiesto.Archivos.Concat(manifiesto.Licencias))
        {
            if (!EsNombreSeguro(archivo.Nombre))
            {
                hallazgos.Add(Error(CodigosPaqueteHamlib.NombreNoSeguro, "El manifiesto contiene un nombre de archivo no valido (solo se admiten nombres simples)."));
            }
            else if (!string.IsNullOrEmpty(archivo.Sha256) && !EsSha256Valido(archivo.Sha256))
            {
                hallazgos.Add(Error(CodigosPaqueteHamlib.ManifiestoInvalido, $"La huella de '{archivo.Nombre}' no es un SHA-256 valido (64 caracteres hexadecimales)."));
            }
        }

        if (manifiesto.Archivos.Count == 0)
        {
            hallazgos.Add(Error(CodigosPaqueteHamlib.ManifiestoInvalido, "El manifiesto no declara ningun archivo."));
        }

        List<string> sinRellenar = new();
        if (string.IsNullOrWhiteSpace(manifiesto.VersionHamlib))
        {
            sinRellenar.Add("versionHamlib");
        }

        sinRellenar.AddRange(manifiesto.Archivos.Concat(manifiesto.Licencias)
            .Where(a => a.Obligatorio && string.IsNullOrEmpty(a.Sha256)).Select(a => a.Nombre));
        if (sinRellenar.Count > 0)
        {
            hallazgos.Add(Error(CodigosPaqueteHamlib.ManifiestoSinRellenar,
                "El manifiesto tiene valores por rellenar con los datos de la release oficial: " + string.Join(", ", sinRellenar) + "."));
        }
    }

    private static async Task VerificarArchivoAsync(
        string directorio, ArchivoManifiestoHamlib archivo, List<HallazgoPaqueteHamlib> hallazgos, List<string> verificados, CancellationToken ct)
    {
        string ruta = Path.Combine(directorio, archivo.Nombre);
        FileInfo info = new(ruta);

        if (!info.Exists)
        {
            hallazgos.Add(archivo.Obligatorio
                ? Error(CodigosPaqueteHamlib.ArchivoFaltante, $"Falta el archivo obligatorio '{archivo.Nombre}'.")
                : new HallazgoPaqueteHamlib(NivelHallazgoPaquete.Aviso, CodigosPaqueteHamlib.ArchivoFaltante, $"No esta el archivo opcional '{archivo.Nombre}'."));
            return;
        }

        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            hallazgos.Add(Error(CodigosPaqueteHamlib.EnlaceSimbolico, $"'{archivo.Nombre}' es un enlace simbolico: no se acepta."));
            return;
        }

        if (string.IsNullOrEmpty(archivo.Sha256))
        {
            hallazgos.Add(Error(CodigosPaqueteHamlib.ManifiestoSinRellenar, $"'{archivo.Nombre}' esta presente pero su huella no esta rellenada en el manifiesto: no se puede verificar."));
            return;
        }

        string real = await CalcularSha256Async(ruta, ct).ConfigureAwait(false);
        if (string.Equals(real, archivo.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            verificados.Add(archivo.Nombre);
            return;
        }

        hallazgos.Add(Error(CodigosPaqueteHamlib.HashDistinto,
            $"La huella SHA-256 de '{archivo.Nombre}' no coincide con la del manifiesto (esperada {archivo.Sha256.ToLowerInvariant()}, real {real})."));
    }

    private async Task<string?> VerificarVersionAsync(
        string directorio, ManifiestoHamlib manifiesto, List<string> verificados, List<HallazgoPaqueteHamlib> hallazgos, CancellationToken ct)
    {
        ArchivoManifiestoHamlib? rigctld = manifiesto.Archivos.FirstOrDefault(a =>
            a.Nombre.StartsWith("rigctld", StringComparison.OrdinalIgnoreCase) && !a.Nombre.StartsWith("rigctld-", StringComparison.OrdinalIgnoreCase));
        if (rigctld is null || !verificados.Contains(rigctld.Nombre))
        {
            // Sin huella verificada no se ejecuta nada.
            return null;
        }

        string? version = await _probador.ObtenerVersionAsync(Path.Combine(directorio, rigctld.Nombre), ct).ConfigureAwait(false);
        if (version is null)
        {
            hallazgos.Add(Error(CodigosPaqueteHamlib.VersionNoDetectada, "No se pudo leer la version de rigctld (rigctld --version)."));
            return null;
        }

        if (!string.Equals(version, manifiesto.VersionHamlib.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            hallazgos.Add(Error(CodigosPaqueteHamlib.VersionDistinta,
                string.Create(CultureInfo.InvariantCulture, $"La version de rigctld es {version} y el manifiesto exige {manifiesto.VersionHamlib.Trim()}.")));
        }

        return version;
    }

    private static void AvisarDeRotctld(ManifiestoHamlib manifiesto, List<string> verificados, OpcionesVerificacionHamlib ajustes, List<HallazgoPaqueteHamlib> hallazgos)
    {
        ArchivoManifiestoHamlib? rotctld = manifiesto.Archivos.FirstOrDefault(a => a.Nombre.StartsWith("rotctld", StringComparison.OrdinalIgnoreCase));
        if (rotctld is not null && verificados.Contains(rotctld.Nombre))
        {
            return;
        }

        const string texto = "rotctld no esta en el paquete verificado: el PRP de satelites y rotor lo necesita; hay que comprobar que la distribucion oficial lo incluye.";
        hallazgos.Add(ajustes.ExigirRotctld
            ? Error(CodigosPaqueteHamlib.RotctldAusente, texto)
            : new HallazgoPaqueteHamlib(NivelHallazgoPaquete.Aviso, CodigosPaqueteHamlib.RotctldAusente, texto));
    }

    private static void DetectarBinariosNoDeclarados(string directorio, ManifiestoHamlib manifiesto, List<HallazgoPaqueteHamlib> hallazgos)
    {
        HashSet<string> declarados = new(manifiesto.Archivos.Select(a => a.Nombre), StringComparer.OrdinalIgnoreCase);
        foreach (string ruta in Directory.EnumerateFiles(directorio))
        {
            string nombre = Path.GetFileName(ruta);
            bool esBinario = _extensionesBinarias.Contains(Path.GetExtension(nombre), StringComparer.OrdinalIgnoreCase);
            if (esBinario && !declarados.Contains(nombre))
            {
                hallazgos.Add(Error(CodigosPaqueteHamlib.ArchivoNoDeclarado,
                    $"'{nombre}' esta en el directorio pero no en el manifiesto: se debe declarar con su huella o quitar (si falta una dependencia, rigctld no arrancaria)."));
            }
        }
    }

    private static HallazgoPaqueteHamlib Error(string codigo, string mensaje) => new(NivelHallazgoPaquete.Error, codigo, mensaje);
}
