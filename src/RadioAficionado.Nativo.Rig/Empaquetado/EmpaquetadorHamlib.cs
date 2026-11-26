using System.Text;

namespace RadioAficionado.Nativo.Rig.Empaquetado;

/// <summary>
/// Opciones del empaquetado (lo que recibe la herramienta de linea de comandos).
/// </summary>
/// <param name="DirectorioBinarios">Directorio con los binarios oficiales de Hamlib descomprimidos.</param>
/// <param name="RutaManifiesto">Manifiesto con version y huellas.</param>
/// <param name="DestinoBinarios">Carpeta de destino de los binarios (por ejemplo, <c>publish\hamlib\bin</c>). Null para solo verificar.</param>
/// <param name="DestinoLicencias">Carpeta de destino de los textos de licencia (por ejemplo, <c>publish\hamlib\licencias</c>).</param>
/// <param name="ExigirRotctld">True para exigir <c>rotctld</c>.</param>
/// <param name="MostrarHashes">True para solo listar las huellas del directorio (ayuda para rellenar el manifiesto).</param>
public sealed record OpcionesEmpaquetadoHamlib(
    string DirectorioBinarios,
    string RutaManifiesto,
    string? DestinoBinarios = null,
    string? DestinoLicencias = null,
    bool ExigirRotctld = false,
    bool MostrarHashes = false);

/// <summary>
/// Verifica los binarios oficiales de Hamlib y, solo si TODO coincide con el manifiesto, los copia a la carpeta de publicacion.
/// No descarga nada ni guarda binarios en el repositorio.
/// </summary>
public sealed class EmpaquetadorHamlib
{
    private readonly IProbadorVersionHamlib _probador;

    /// <summary>Crea el empaquetador.</summary>
    /// <param name="probador">Lector de la version de <c>rigctld</c>.</param>
    public EmpaquetadorHamlib(IProbadorVersionHamlib probador)
    {
        _probador = probador ?? throw new ArgumentNullException(nameof(probador));
    }

    /// <summary>Ejecuta la verificacion (y la copia si se pidio).</summary>
    /// <param name="opciones">Opciones.</param>
    /// <param name="salida">Donde escribir el informe legible.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Codigo de salida del proceso (0 correcto; 1 contenido; 2 manifiesto; 3 faltan archivos).</returns>
    public async Task<int> EjecutarAsync(OpcionesEmpaquetadoHamlib opciones, TextWriter salida, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(salida);

        if (opciones.MostrarHashes)
        {
            return await MostrarHashesAsync(opciones.DirectorioBinarios, salida, ct).ConfigureAwait(false);
        }

        ManifiestoHamlib manifiesto;
        try
        {
            manifiesto = ManifiestoHamlib.Leer(await File.ReadAllTextAsync(opciones.RutaManifiesto, ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            await salida.WriteLineAsync($"[ERROR] manifiesto: {ex.Message}").ConfigureAwait(false);
            return 2;
        }

        VerificadorPaqueteHamlib verificador = new(_probador);
        InformePaqueteHamlib informe = await verificador.VerificarAsync(
            opciones.DirectorioBinarios, manifiesto, new OpcionesVerificacionHamlib(opciones.ExigirRotctld, Estricto: true), ct).ConfigureAwait(false);

        foreach (HallazgoPaqueteHamlib h in informe.Hallazgos)
        {
            string etiqueta = h.Nivel switch { NivelHallazgoPaquete.Error => "ERROR", NivelHallazgoPaquete.Aviso => "AVISO", _ => "INFO" };
            await salida.WriteLineAsync($"[{etiqueta}] {h.Codigo}: {h.Mensaje}").ConfigureAwait(false);
        }

        if (!informe.Correcto)
        {
            await salida.WriteLineAsync("Verificacion de Hamlib FALLIDA: no se copia nada.").ConfigureAwait(false);
            return informe.CodigoSalida;
        }

        await salida.WriteLineAsync(
            $"Verificacion de Hamlib correcta: version {informe.VersionDetectada ?? "?"}, {informe.ArchivosVerificados.Count} archivos con huella verificada.").ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(opciones.DestinoBinarios))
        {
            return await CopiarAsync(opciones, manifiesto, informe, salida, ct).ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task<int> CopiarAsync(
        OpcionesEmpaquetadoHamlib opciones, ManifiestoHamlib manifiesto, InformePaqueteHamlib informe, TextWriter salida, CancellationToken ct)
    {
        string destinoBin = opciones.DestinoBinarios!;
        string destinoLic = string.IsNullOrWhiteSpace(opciones.DestinoLicencias)
            ? Path.Combine(
                Path.GetDirectoryName(Path.GetFullPath(destinoBin.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))) ?? destinoBin,
                "licencias")
            : opciones.DestinoLicencias;

        Directory.CreateDirectory(destinoBin);
        Directory.CreateDirectory(destinoLic);

        foreach (ArchivoManifiestoHamlib archivo in manifiesto.Archivos.Concat(manifiesto.Licencias))
        {
            if (!informe.ArchivosVerificados.Contains(archivo.Nombre))
            {
                continue;
            }

            bool esLicencia = manifiesto.Licencias.Contains(archivo);
            string origen = Path.Combine(opciones.DirectorioBinarios, archivo.Nombre);
            string destino = Path.Combine(esLicencia ? destinoLic : destinoBin, archivo.Nombre);
            File.Copy(origen, destino, overwrite: true);

            // La copia tambien se comprueba: lo que viaja en el publish es exactamente lo verificado.
            string copiado = await VerificadorPaqueteHamlib.CalcularSha256Async(destino, ct).ConfigureAwait(false);
            if (!string.Equals(copiado, archivo.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                await salida.WriteLineAsync($"[ERROR] {CodigosPaqueteHamlib.CopiaCorrupta}: la copia de '{archivo.Nombre}' no coincide con la huella.").ConfigureAwait(false);
                return 1;
            }
        }

        await salida.WriteLineAsync($"Copiado a {destinoBin} (binarios) y {destinoLic} (licencias).").ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> MostrarHashesAsync(string directorio, TextWriter salida, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(directorio) || !Directory.Exists(directorio))
        {
            await salida.WriteLineAsync("[ERROR] directorio_no_existe: el directorio no existe.").ConfigureAwait(false);
            return 3;
        }

        StringBuilder texto = new();
        texto.AppendLine("ATENCION: estas huellas son las de lo que hay en el directorio. Comparalas con las de la release OFICIAL de Hamlib antes de ponerlas en el manifiesto.");
        foreach (string ruta in Directory.EnumerateFiles(directorio).OrderBy(r => r, StringComparer.OrdinalIgnoreCase))
        {
            string huella = await VerificadorPaqueteHamlib.CalcularSha256Async(ruta, ct).ConfigureAwait(false);
            texto.AppendLine($"{huella}  {Path.GetFileName(ruta)}");
        }

        await salida.WriteAsync(texto.ToString()).ConfigureAwait(false);
        return 0;
    }
}
