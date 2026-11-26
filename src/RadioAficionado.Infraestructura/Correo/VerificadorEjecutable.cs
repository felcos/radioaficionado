using System.Security.Cryptography;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>Estado de la verificacion del ejecutable de la pasarela.</summary>
public enum EstadoEjecutable
{
    /// <summary>La ruta no existe.</summary>
    NoExiste,

    /// <summary>El fichero no tiene el nombre esperado.</summary>
    NoEsperado,

    /// <summary>Primer uso: hay que mostrar version y huella y pedir confirmacion.</summary>
    PrimerUso,

    /// <summary>La huella cambio respecto a la confirmada: avisar y pedir confirmacion.</summary>
    Cambiado,

    /// <summary>Coincide con la huella confirmada.</summary>
    Confirmado
}

/// <summary>Resultado de verificar el ejecutable.</summary>
/// <param name="Estado">Estado.</param>
/// <param name="Huella">SHA-256 en hexadecimal (vacia si no existe).</param>
/// <param name="Version">Primera linea de la version del programa, si se pudo obtener.</param>
public sealed record ResultadoVerificacionEjecutable(EstadoEjecutable Estado, string Huella, string? Version);

/// <summary>
/// Comprueba que la ruta de la pasarela es el ejecutable esperado y registra su huella SHA-256 la primera vez que se usa; si cambia (nueva version
/// o sustitucion), avisa antes de usarlo.
/// </summary>
public sealed class VerificadorEjecutable
{
    private static readonly string[] _nombresPorDefecto = ["pat", "pat.exe"];

    private readonly IEjecutorProceso _ejecutor;
    private readonly IReadOnlyCollection<string> _nombresEsperados;

    /// <summary>Crea el verificador.</summary>
    /// <param name="ejecutor">Ejecutor (para pedir la version).</param>
    /// <param name="nombresEsperados">Nombres de fichero aceptados (por defecto <c>pat</c> y <c>pat.exe</c>).</param>
    public VerificadorEjecutable(IEjecutorProceso ejecutor, IReadOnlyCollection<string>? nombresEsperados = null)
    {
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _nombresEsperados = nombresEsperados is { Count: > 0 } ? nombresEsperados : _nombresPorDefecto;
    }

    /// <summary>Verifica el ejecutable.</summary>
    /// <param name="ruta">Ruta indicada por el usuario.</param>
    /// <param name="huellaConfirmada">Huella que el usuario confirmo, o nulo si es la primera vez.</param>
    /// <param name="obtenerVersion">Si se lanza el programa con <c>version</c> para mostrarla (solo cuando hay que pedir confirmacion).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoVerificacionEjecutable> VerificarAsync(string? ruta, string? huellaConfirmada, bool obtenerVersion, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
        {
            return new ResultadoVerificacionEjecutable(EstadoEjecutable.NoExiste, string.Empty, null);
        }

        string nombre = Path.GetFileName(ruta);
        if (!_nombresEsperados.Contains(nombre, StringComparer.OrdinalIgnoreCase))
        {
            return new ResultadoVerificacionEjecutable(EstadoEjecutable.NoEsperado, string.Empty, null);
        }

        string huella = await CalcularHuellaAsync(ruta, ct).ConfigureAwait(false);
        EstadoEjecutable estado = string.IsNullOrWhiteSpace(huellaConfirmada)
            ? EstadoEjecutable.PrimerUso
            : string.Equals(huella, huellaConfirmada, StringComparison.OrdinalIgnoreCase) ? EstadoEjecutable.Confirmado : EstadoEjecutable.Cambiado;

        string? version = null;
        if (obtenerVersion && estado != EstadoEjecutable.Confirmado)
        {
            version = await ObtenerVersionAsync(ruta, ct).ConfigureAwait(false);
        }

        return new ResultadoVerificacionEjecutable(estado, huella, version);
    }

    /// <summary>Calcula la huella SHA-256 de un fichero.</summary>
    /// <param name="ruta">Ruta.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Huella en hexadecimal mayusculas.</returns>
    public static async Task<string> CalcularHuellaAsync(string ruta, CancellationToken ct)
    {
        await using FileStream flujo = new(ruta, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] hash = await SHA256.HashDataAsync(flujo, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    private async Task<string?> ObtenerVersionAsync(string ruta, CancellationToken ct)
    {
        try
        {
            ResultadoProceso resultado = await _ejecutor.EjecutarAsync(
                new SolicitudProceso(ruta, ["version"], Path.GetDirectoryName(ruta) ?? ".", TimeSpan.FromSeconds(5)), null, null, ct).ConfigureAwait(false);
            return resultado.Salida.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
    }
}
