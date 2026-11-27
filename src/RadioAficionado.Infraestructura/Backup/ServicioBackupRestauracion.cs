using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Backup;

/// <summary>
/// Verificar, restaurar y retener copias (PRP plataforma-accesibilidad, Fase 1). Cada copia nueva lleva <c>manifiesto-copia.json</c> con la suma
/// SHA-256 de cada fichero; las copias antiguas (sin manifiesto) se pueden listar y restaurar pero solo se comprueba que existen.
/// </summary>
public sealed partial class ServicioBackup
{
    /// <summary>Nombre del manifiesto dentro de cada copia.</summary>
    public const string NombreManifiestoCopia = "manifiesto-copia.json";

    private static readonly JsonSerializerOptions _jsonCopia = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    /// <inheritdoc />
    public Task<ResultadoBackup> CrearCopiaAsync(CancellationToken ct = default) => CrearBackupAsync(ct);

    /// <inheritdoc />
    public IReadOnlyList<InfoCopia> ListarCopias()
    {
        if (!Directory.Exists(_carpetaBackups))
        {
            return [];
        }

        List<InfoCopia> lista = [];
        foreach (DirectoryInfo d in new DirectoryInfo(_carpetaBackups).GetDirectories("backup_*").OrderByDescending(x => x.Name))
        {
            DateTimeOffset fecha = DateTimeOffset.TryParseExact(d.Name["backup_".Length..], "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset f)
                ? f
                : new DateTimeOffset(d.CreationTimeUtc, TimeSpan.Zero);
            int ficheros = d.EnumerateFiles("*", SearchOption.AllDirectories).Count(x => x.Name != NombreManifiestoCopia);
            lista.Add(new InfoCopia(d.FullName, d.Name, fecha, ficheros, File.Exists(Path.Combine(d.FullName, NombreManifiestoCopia))));
        }

        return lista;
    }

    /// <inheritdoc />
    public async Task<ResultadoVerificacionCopia> VerificarAsync(string rutaCopia, CancellationToken ct = default)
    {
        if (!EsCopiaPropia(rutaCopia))
        {
            return new ResultadoVerificacionCopia(false, 0, ["copia_no_encontrada"], false);
        }

        string rutaManifiesto = Path.Combine(rutaCopia, NombreManifiestoCopia);
        if (!File.Exists(rutaManifiesto))
        {
            int existentes = Directory.EnumerateFiles(rutaCopia, "*", SearchOption.AllDirectories).Count();
            return new ResultadoVerificacionCopia(existentes > 0, existentes, existentes > 0 ? [] : ["copia_vacia"], false);
        }

        List<string> problemas = [];
        int comprobados = 0;
        try
        {
            ManifiestoCopia? manifiesto = JsonSerializer.Deserialize<ManifiestoCopia>(await File.ReadAllTextAsync(rutaManifiesto, ct).ConfigureAwait(false), _jsonCopia);
            if (manifiesto is null)
            {
                return new ResultadoVerificacionCopia(false, 0, ["manifiesto_ilegible"], true);
            }

            foreach (FicheroPaquete f in manifiesto.Ficheros)
            {
                ct.ThrowIfCancellationRequested();
                comprobados++;
                string ruta = Path.Combine(rutaCopia, f.Ruta.Replace('/', Path.DirectorySeparatorChar));
                if (!ManifiestoExtension.EsRutaRelativaSegura(f.Ruta) || !File.Exists(ruta))
                {
                    problemas.Add("falta:" + f.Ruta);
                    continue;
                }

                await using FileStream flujo = new(ruta, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!string.Equals(ManifiestoActualizacionJson.Sha256Hex(flujo), f.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    problemas.Add("distinto:" + f.Ruta);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            problemas.Add("error_lectura");
        }

        return new ResultadoVerificacionCopia(problemas.Count == 0, comprobados, problemas, true);
    }

    /// <inheritdoc />
    public async Task<ResultadoRestauracion> RestaurarAsync(string rutaCopia, IReadOnlyCollection<string>? ficheros, bool incluirBaseDatos, CancellationToken ct = default)
    {
        if (!EsCopiaPropia(rutaCopia))
        {
            return new ResultadoRestauracion(false, "copia_no_encontrada", [], null);
        }

        ResultadoVerificacionCopia verificacion = await VerificarAsync(rutaCopia, ct).ConfigureAwait(false);
        if (!verificacion.Integra)
        {
            return new ResultadoRestauracion(false, "copia_danada", [], null);
        }

        List<string> elegidos = [];
        foreach (string nombre in ficheros ?? [])
        {
            if (nombre != Path.GetFileName(nombre) || nombre == NombreManifiestoCopia || !File.Exists(Path.Combine(rutaCopia, nombre)))
            {
                return new ResultadoRestauracion(false, "fichero_no_valido:" + nombre, [], null);
            }

            if (nombre.EndsWith(".db", StringComparison.OrdinalIgnoreCase) && !incluirBaseDatos)
            {
                return new ResultadoRestauracion(false, "base_datos_requiere_confirmacion", [], null);
            }

            elegidos.Add(nombre);
        }

        if (ficheros is null)
        {
            elegidos.AddRange(new DirectoryInfo(rutaCopia).GetFiles()
                .Where(f => f.Name != NombreManifiestoCopia && (incluirBaseDatos || !f.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase)))
                .Select(f => f.Name));
        }

        if (elegidos.Count == 0)
        {
            return new ResultadoRestauracion(false, "nada_que_restaurar", [], null);
        }

        // Copia previa del estado actual: si algo falla, se vuelve a ella. El nombre de la copia lleva la hora en segundos: se espera a que no exista ya
        // una carpeta con el nombre que tendria la nueva (por ejemplo la propia copia que se restaura, creada en el mismo segundo), porque la copia
        // previa SOBRESCRIBIRIA sus ficheros con el estado actual y se perderia lo que se queria restaurar.
        for (int i = 0; i < 25 && Directory.Exists(Path.Combine(_carpetaBackups, "backup_" + _reloj.GetUtcNow().UtcDateTime.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture))); i++)
        {
            await Task.Delay(250, ct).ConfigureAwait(false);
        }

        ResultadoBackup previa = await CrearBackupAsync(ct).ConfigureAwait(false);
        if (previa.Exitoso && string.Equals(Path.GetFullPath(previa.RutaArchivo), Path.GetFullPath(rutaCopia), StringComparison.OrdinalIgnoreCase))
        {
            return new ResultadoRestauracion(false, "copia_previa_en_conflicto", [], null);
        }

        string? rutaPrevia = previa.Exitoso ? previa.RutaArchivo : null;
        List<string> restaurados = [];
        try
        {
            Directory.CreateDirectory(_carpetaDatos);
            foreach (string nombre in elegidos)
            {
                ct.ThrowIfCancellationRequested();
                string destino = Path.Combine(_carpetaDatos, nombre);
                string temporal = destino + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
                File.Copy(Path.Combine(rutaCopia, nombre), temporal, overwrite: true);
                File.Move(temporal, destino, overwrite: true);
                restaurados.Add(nombre);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "La restauracion fallo; se vuelve al estado previo.");
            if (rutaPrevia is not null)
            {
                foreach (string nombre in restaurados)
                {
                    string origen = Path.Combine(rutaPrevia, nombre);
                    if (File.Exists(origen))
                    {
                        File.Copy(origen, Path.Combine(_carpetaDatos, nombre), overwrite: true);
                    }
                }
            }

            return new ResultadoRestauracion(false, "revertido", [], rutaPrevia);
        }

        if (_auditoria is not null)
        {
            await _auditoria.RegistrarAsync("restauracion", Path.GetFileName(rutaCopia) + ": " + string.Join(", ", restaurados), "interfaz", ct).ConfigureAwait(false);
        }

        return new ResultadoRestauracion(true, "ok", restaurados, rutaPrevia);
    }

    /// <inheritdoc />
    public Task<int> AplicarRetencionAsync(int diarias, int semanales, int mensuales, CancellationToken ct = default)
    {
        IReadOnlyList<InfoCopia> copias = ListarCopias();
        IReadOnlySet<DateTimeOffset> conservar = PoliticaRetencionCopias.Conservar(copias.Select(c => c.FechaUtc), diarias, semanales, mensuales);
        int borradas = 0;
        foreach (InfoCopia c in copias.Where(c => !conservar.Contains(c.FechaUtc)))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                Directory.Delete(c.Ruta, recursive: true);
                borradas++;
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "No se pudo borrar la copia {Copia}.", c.Nombre);
            }
        }

        return Task.FromResult(borradas);
    }

    private bool EsCopiaPropia(string rutaCopia)
    {
        if (string.IsNullOrWhiteSpace(rutaCopia) || !Directory.Exists(rutaCopia))
        {
            return false;
        }

        string raiz = Path.GetFullPath(_carpetaBackups).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string completa = Path.GetFullPath(rutaCopia).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return completa.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(Path.GetFullPath(rutaCopia).TrimEnd(Path.DirectorySeparatorChar)).StartsWith("backup_", StringComparison.Ordinal);
    }

    private void EscribirManifiestoCopia(string carpetaCopia)
    {
        try
        {
            int baseLen = Path.GetFullPath(carpetaCopia).TrimEnd(Path.DirectorySeparatorChar).Length + 1;
            List<FicheroPaquete> ficheros = [];
            foreach (string f in Directory.EnumerateFiles(carpetaCopia, "*", SearchOption.AllDirectories).Where(x => Path.GetFileName(x) != NombreManifiestoCopia).OrderBy(x => x, StringComparer.Ordinal))
            {
                using FileStream flujo = new(f, FileMode.Open, FileAccess.Read, FileShare.Read);
                ficheros.Add(new FicheroPaquete(Path.GetFullPath(f)[baseLen..].Replace(Path.DirectorySeparatorChar, '/'), ManifiestoActualizacionJson.Sha256Hex(flujo), flujo.Length));
            }

            File.WriteAllText(Path.Combine(carpetaCopia, NombreManifiestoCopia), JsonSerializer.Serialize(new ManifiestoCopia(_reloj.GetUtcNow(), ficheros), _jsonCopia));
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo escribir el manifiesto de la copia {Carpeta}.", carpetaCopia);
        }
    }

    private sealed record ManifiestoCopia(DateTimeOffset CreadoEn, List<FicheroPaquete> Ficheros);
}
