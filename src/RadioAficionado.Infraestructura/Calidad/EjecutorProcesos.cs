using System.Diagnostics;
using System.Text;

namespace RadioAficionado.Infraestructura.Calidad;

/// <summary>Resultado de ejecutar un programa externo.</summary>
/// <param name="CodigoSalida">Codigo de salida (-1 si se termino por tiempo o cancelacion).</param>
/// <param name="Salida">Salida estandar (limitada).</param>
/// <param name="SalidaError">Salida de error (limitada).</param>
/// <param name="TiempoAgotado">True si se agoto el tiempo maximo y se termino el proceso.</param>
/// <param name="NoSePudoLanzar">True si el proceso no pudo arrancar.</param>
/// <param name="Segundos">Duracion real.</param>
public sealed record ResultadoProceso(int CodigoSalida, string Salida, string SalidaError, bool TiempoAgotado, bool NoSePudoLanzar, double Segundos);

/// <summary>Lanza programas externos sin shell, con tiempo maximo y terminacion del arbol de procesos.</summary>
public interface IEjecutorProcesos
{
    /// <summary>Ejecuta un programa.</summary>
    /// <param name="ruta">Ruta absoluta del ejecutable.</param>
    /// <param name="argumentos">Argumentos (cada uno es un elemento: nunca se concatenan en una linea).</param>
    /// <param name="carpetaTrabajo">Directorio de trabajo.</param>
    /// <param name="tiempoMaximo">Tiempo maximo antes de terminar el proceso.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado; nunca lanza por un fallo del proceso.</returns>
    Task<ResultadoProceso> EjecutarAsync(string ruta, IReadOnlyList<string> argumentos, string carpetaTrabajo, TimeSpan tiempoMaximo, CancellationToken ct);
}

/// <summary>
/// Ejecutor real. Lleva la cuenta de los procesos vivos para terminarlos todos al liberarlo: no deja procesos huerfanos.
/// </summary>
public sealed class EjecutorProcesos : IEjecutorProcesos, IDisposable
{
    private const int MaximoCaracteres = 2_000_000;

    private readonly object _bloqueo = new();
    private readonly HashSet<Process> _vivos = new();
    private bool _liberado;

    /// <summary>Numero de procesos vivos lanzados por este ejecutor.</summary>
    public int ProcesosVivos
    {
        get
        {
            lock (_bloqueo)
            {
                return _vivos.Count;
            }
        }
    }

    /// <inheritdoc />
    public async Task<ResultadoProceso> EjecutarAsync(string ruta, IReadOnlyList<string> argumentos, string carpetaTrabajo, TimeSpan tiempoMaximo, CancellationToken ct)
    {
        ProcessStartInfo inicio = new(ruta)
        {
            WorkingDirectory = carpetaTrabajo,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string argumento in argumentos)
        {
            inicio.ArgumentList.Add(argumento);
        }

        Stopwatch reloj = Stopwatch.StartNew();
        Process proceso = new() { StartInfo = inicio };
        StringBuilder salida = new();
        StringBuilder error = new();
        try
        {
            lock (_bloqueo)
            {
                if (_liberado)
                {
                    return new ResultadoProceso(-1, string.Empty, string.Empty, false, true, 0);
                }

                if (!proceso.Start())
                {
                    return new ResultadoProceso(-1, string.Empty, string.Empty, false, true, 0);
                }

                _vivos.Add(proceso);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            proceso.Dispose();
            return new ResultadoProceso(-1, string.Empty, ex.Message, false, true, reloj.Elapsed.TotalSeconds);
        }

        try
        {
            proceso.StandardInput.Close();
            Task tareaSalida = Leer(proceso.StandardOutput, salida);
            Task tareaError = Leer(proceso.StandardError, error);
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(tiempoMaximo);
            bool agotado = false;
            try
            {
                await proceso.WaitForExitAsync(limite.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                agotado = !ct.IsCancellationRequested;
                Terminar(proceso);
                if (ct.IsCancellationRequested)
                {
                    ct.ThrowIfCancellationRequested();
                }
            }

            await Task.WhenAll(tareaSalida, tareaError).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            int codigo = agotado ? -1 : proceso.ExitCode;
            return new ResultadoProceso(codigo, salida.ToString(), error.ToString(), agotado, false, reloj.Elapsed.TotalSeconds);
        }
        catch (TimeoutException)
        {
            return new ResultadoProceso(proceso.HasExited ? proceso.ExitCode : -1, salida.ToString(), error.ToString(), false, false, reloj.Elapsed.TotalSeconds);
        }
        finally
        {
            Terminar(proceso);
            lock (_bloqueo)
            {
                _vivos.Remove(proceso);
            }

            proceso.Dispose();
        }
    }

    private static async Task Leer(StreamReader lector, StringBuilder destino)
    {
        char[] buffer = new char[4096];
        int leidos;
        while ((leidos = await lector.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            if (destino.Length < MaximoCaracteres)
            {
                destino.Append(buffer, 0, leidos);
            }
        }
    }

    private static void Terminar(Process proceso)
    {
        try
        {
            if (!proceso.HasExited)
            {
                proceso.Kill(entireProcessTree: true);
                proceso.WaitForExit(3000);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // El proceso ya termino o no se puede terminar: no hay nada mas que hacer.
        }
    }

    /// <summary>Termina todos los procesos vivos y deja de aceptar nuevos.</summary>
    public void Dispose()
    {
        List<Process> pendientes;
        lock (_bloqueo)
        {
            _liberado = true;
            pendientes = _vivos.ToList();
        }

        foreach (Process proceso in pendientes)
        {
            Terminar(proceso);
        }
    }
}
