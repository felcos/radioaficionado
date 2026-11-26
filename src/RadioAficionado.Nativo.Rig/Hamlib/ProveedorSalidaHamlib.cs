using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Fuente de la salida de texto de las utilidades de Hamlib (listado de modelos, capacidades y version).
/// Permite sustituir el proceso real por un doble en las pruebas.
/// </summary>
public interface IProveedorSalidaHamlib
{
    /// <summary>True si hay un Hamlib instalado desde el que obtener datos.</summary>
    bool Disponible { get; }

    /// <summary>Devuelve la salida de <c>rigctl -l</c>.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Texto completo.</returns>
    Task<string> ListarModelosAsync(CancellationToken ct = default);

    /// <summary>Devuelve la salida de <c>rigctl -m N -u</c>.</summary>
    /// <param name="idHamlib">Identificador del modelo (entero, nunca texto libre).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Texto del volcado.</returns>
    Task<string> VolcarCapacidadesAsync(int idHamlib, CancellationToken ct = default);

    /// <summary>Devuelve la version del motor (por ejemplo "Hamlib 4.6.1"), o null si no se pudo leer.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Version o null.</returns>
    Task<string?> ObtenerVersionAsync(CancellationToken ct = default);
}

/// <summary>
/// Ejecuta <c>rigctl</c> como proceso con argumentos fijos (sin shell) y devuelve su salida.
/// </summary>
public sealed class ProveedorSalidaHamlibProceso : IProveedorSalidaHamlib
{
    private static readonly TimeSpan _tiempoMaximo = TimeSpan.FromSeconds(20);
    private readonly ILocalizadorHamlib _localizador;

    /// <summary>
    /// Crea el proveedor.
    /// </summary>
    /// <param name="localizador">Localizador de la instalacion de Hamlib.</param>
    public ProveedorSalidaHamlibProceso(ILocalizadorHamlib localizador)
    {
        _localizador = localizador ?? throw new ArgumentNullException(nameof(localizador));
    }

    /// <inheritdoc />
    public bool Disponible => _localizador.Localizar()?.RutaRigctl is not null;

    /// <inheritdoc />
    public Task<string> ListarModelosAsync(CancellationToken ct = default)
    {
        return EjecutarAsync(new[] { "-l" }, ct);
    }

    /// <inheritdoc />
    public Task<string> VolcarCapacidadesAsync(int idHamlib, CancellationToken ct = default)
    {
        if (idHamlib <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idHamlib), idHamlib, "El modelo debe ser un entero positivo.");
        }

        return EjecutarAsync(new[] { "-m", idHamlib.ToString(CultureInfo.InvariantCulture), "-u" }, ct);
    }

    /// <inheritdoc />
    public async Task<string?> ObtenerVersionAsync(CancellationToken ct = default)
    {
        try
        {
            string salida = await EjecutarAsync(new[] { "--version" }, ct).ConfigureAwait(false);
            string linea = salida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
            return string.IsNullOrWhiteSpace(linea) ? null : linea;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<string> EjecutarAsync(IReadOnlyList<string> argumentos, CancellationToken ct)
    {
        InstalacionHamlib? instalacion = _localizador.Localizar();
        if (instalacion?.RutaRigctl is null)
        {
            throw new InvalidOperationException("Hamlib no esta instalado (no se encontro rigctl).");
        }

        ProcessStartInfo info = new()
        {
            FileName = instalacion.RutaRigctl,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };

        foreach (string argumento in argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        using Process proceso = new() { StartInfo = info };
        proceso.Start();

        Task<string> lecturaSalida = proceso.StandardOutput.ReadToEndAsync(ct);
        Task<string> lecturaError = proceso.StandardError.ReadToEndAsync(ct);

        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(_tiempoMaximo);

        try
        {
            await proceso.WaitForExitAsync(limite.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TerminarProceso(proceso);
            throw new TimeoutException($"rigctl no respondio en {_tiempoMaximo.TotalSeconds:F0} s.");
        }

        string salida = await lecturaSalida.ConfigureAwait(false);
        string error = await lecturaError.ConfigureAwait(false);

        // Algunas versiones escriben la version o la ayuda por la salida de error.
        return string.IsNullOrWhiteSpace(salida) ? error : salida;
    }

    private static void TerminarProceso(Process proceso)
    {
        try
        {
            if (!proceso.HasExited)
            {
                proceso.Kill(entireProcessTree: true);
            }
        }
        catch (Exception)
        {
            // El proceso ya termino o no se puede matar: nada mas que hacer.
        }
    }
}
