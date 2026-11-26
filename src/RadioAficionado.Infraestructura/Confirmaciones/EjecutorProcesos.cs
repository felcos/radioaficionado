using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Resultado de ejecutar un proceso externo.
/// </summary>
/// <param name="CodigoSalida">Código de salida del proceso (-1 si no llegó a ejecutarse o se canceló por tiempo).</param>
/// <param name="SalidaEstandar">Salida estándar capturada (truncada).</param>
/// <param name="SalidaError">Salida de error capturada (truncada).</param>
/// <param name="TiempoAgotado">True si se superó el tiempo máximo y se terminó el proceso.</param>
/// <param name="NoSePudoIniciar">True si el ejecutable no existe o no se pudo lanzar.</param>
public sealed record ResultadoProceso(
    int CodigoSalida,
    string SalidaEstandar,
    string SalidaError,
    bool TiempoAgotado,
    bool NoSePudoIniciar);

/// <summary>
/// Abstracción para lanzar procesos externos (permite sustituirla por un ejecutable falso en los tests).
/// </summary>
public interface IEjecutorProcesos
{
    /// <summary>
    /// Ejecuta un proceso sin shell, sin entrada interactiva y con tiempo máximo. Al expirar mata el proceso y sus hijos.
    /// </summary>
    /// <param name="ejecutable">Ruta del ejecutable.</param>
    /// <param name="argumentos">Argumentos, uno por elemento (nunca se concatenan en una línea de comandos).</param>
    /// <param name="carpetaTrabajo">Directorio de trabajo, o null.</param>
    /// <param name="tiempoMaximo">Tiempo máximo de ejecución.</param>
    /// <param name="ct">Token de cancelación (al cancelar se mata el proceso y se propaga la cancelación).</param>
    /// <returns>Resultado de la ejecución.</returns>
    Task<ResultadoProceso> EjecutarAsync(
        string ejecutable,
        IReadOnlyList<string> argumentos,
        string? carpetaTrabajo,
        TimeSpan tiempoMaximo,
        CancellationToken ct = default);
}

/// <summary>
/// Implementación real de <see cref="IEjecutorProcesos"/> sobre <see cref="Process"/>:
/// <c>UseShellExecute=false</c>, <c>ArgumentList</c>, entrada estándar cerrada y tiempo máximo.
/// </summary>
public sealed class EjecutorProcesos : IEjecutorProcesos
{
    private const int LongitudMaximaSalida = 64 * 1024;

    /// <inheritdoc />
    public async Task<ResultadoProceso> EjecutarAsync(
        string ejecutable,
        IReadOnlyList<string> argumentos,
        string? carpetaTrabajo,
        TimeSpan tiempoMaximo,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ejecutable);
        ArgumentNullException.ThrowIfNull(argumentos);

        ProcessStartInfo info = new(ejecutable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (string argumento in argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        if (!string.IsNullOrWhiteSpace(carpetaTrabajo))
        {
            info.WorkingDirectory = carpetaTrabajo;
        }

        using Process proceso = new() { StartInfo = info };
        StringBuilder salida = new();
        StringBuilder error = new();

        try
        {
            proceso.OutputDataReceived += (_, e) => AgregarLinea(salida, e.Data);
            proceso.ErrorDataReceived += (_, e) => AgregarLinea(error, e.Data);

            if (!proceso.Start())
            {
                return new ResultadoProceso(-1, string.Empty, string.Empty, false, true);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            return new ResultadoProceso(-1, string.Empty, ex.Message, false, true);
        }

        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();
        try
        {
            proceso.StandardInput.Close();
        }
        catch (IOException)
        {
            // El proceso ya terminó: no hay entrada que cerrar.
        }

        using CancellationTokenSource temporizador = CancellationTokenSource.CreateLinkedTokenSource(ct);
        temporizador.CancelAfter(tiempoMaximo);

        try
        {
            await proceso.WaitForExitAsync(temporizador.Token).ConfigureAwait(false);
            // Espera a que se vacíen los flujos asíncronos de salida.
            proceso.WaitForExit();
            return new ResultadoProceso(proceso.ExitCode, salida.ToString(), error.ToString(), false, false);
        }
        catch (OperationCanceledException)
        {
            MatarProceso(proceso);
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            return new ResultadoProceso(-1, salida.ToString(), error.ToString(), true, false);
        }
    }

    private static void AgregarLinea(StringBuilder destino, string? linea)
    {
        if (linea is null)
        {
            return;
        }

        lock (destino)
        {
            if (destino.Length < LongitudMaximaSalida)
            {
                destino.AppendLine(linea);
            }
        }
    }

    private static void MatarProceso(Process proceso)
    {
        try
        {
            if (!proceso.HasExited)
            {
                proceso.Kill(entireProcessTree: true);
                proceso.WaitForExit(5000);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // El proceso ya había terminado o no se puede terminar: nada más que hacer.
        }
    }
}
