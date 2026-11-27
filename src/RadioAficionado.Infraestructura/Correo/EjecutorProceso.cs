using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Procesos;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>Peticion para lanzar un programa externo. Los argumentos van como lista (nunca por una linea de comandos interpretada por un shell).</summary>
/// <param name="Ejecutable">Ruta del ejecutable.</param>
/// <param name="Argumentos">Argumentos, uno por elemento.</param>
/// <param name="DirectorioTrabajo">Directorio de trabajo.</param>
/// <param name="TiempoMaximo">Tiempo maximo; al cumplirse se termina el proceso y su arbol.</param>
public sealed record SolicitudProceso(string Ejecutable, IReadOnlyList<string> Argumentos, string DirectorioTrabajo, TimeSpan TiempoMaximo);

/// <summary>Resultado de ejecutar un programa externo.</summary>
/// <param name="CodigoSalida">Codigo de salida (-1 si se tuvo que terminar).</param>
/// <param name="TiempoAgotado">True si se supero el tiempo maximo.</param>
/// <param name="Cancelado">True si se cancelo desde fuera (cierre de la app).</param>
/// <param name="Salida">Lineas de salida estandar y de error, en orden de llegada.</param>
public sealed record ResultadoProceso(int CodigoSalida, bool TiempoAgotado, bool Cancelado, IReadOnlyList<string> Salida);

/// <summary>Lanza programas externos con tiempo maximo y terminacion garantizada (generalizacion del gestor de procesos para herramientas externas).</summary>
public interface IEjecutorProceso
{
    /// <summary>Ejecuta el programa y espera a que termine, se agote el tiempo o se cancele.</summary>
    /// <param name="solicitud">Peticion.</param>
    /// <param name="alLinea">Se llama con cada linea de salida (opcional).</param>
    /// <param name="alIniciar">Se llama con el identificador del proceso al arrancar (para guardar el PID y limpiar huerfanos).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoProceso> EjecutarAsync(SolicitudProceso solicitud, Action<string>? alLinea, Action<int>? alIniciar, CancellationToken ct);
}

/// <summary>
/// Ejecutor real: <see cref="Process"/> con <c>ArgumentList</c>, sin shell, salida capturada y arbol de procesos terminado al agotarse el tiempo,
/// al cancelar o al desechar el ejecutor (cierre de la aplicacion).
/// </summary>
public sealed class EjecutorProcesoExterno : IEjecutorProceso, IDisposable
{
    private readonly ConcurrentDictionary<int, Process> _vivos = new();
    private readonly ILogger<EjecutorProcesoExterno>? _logger;
    private readonly IObjetoTrabajoProcesos _trabajo;

    /// <summary>Crea el ejecutor.</summary>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="trabajo">Objeto de trabajo que ata los procesos hijo al proceso padre (opcional; por defecto el compartido del programa).</param>
    public EjecutorProcesoExterno(ILogger<EjecutorProcesoExterno>? logger = null, IObjetoTrabajoProcesos? trabajo = null)
    {
        _logger = logger;
        _trabajo = trabajo ?? ObjetoTrabajoProcesos.Compartido;
    }

    /// <summary>Numero de procesos externos vivos lanzados por este ejecutor.</summary>
    public int ProcesosVivos => _vivos.Count;

    /// <inheritdoc />
    public async Task<ResultadoProceso> EjecutarAsync(SolicitudProceso solicitud, Action<string>? alLinea, Action<int>? alIniciar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ProcessStartInfo info = new(solicitud.Ejecutable)
        {
            WorkingDirectory = solicitud.DirectorioTrabajo,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        foreach (string argumento in solicitud.Argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        List<string> salida = [];
        object cerrojo = new();
        void Recoger(string? linea)
        {
            if (linea is null)
            {
                return;
            }

            lock (cerrojo)
            {
                salida.Add(linea);
            }

            alLinea?.Invoke(linea);
        }

        using Process proceso = new() { StartInfo = info, EnableRaisingEvents = true };
        proceso.OutputDataReceived += (_, e) => Recoger(e.Data);
        proceso.ErrorDataReceived += (_, e) => Recoger(e.Data);
        proceso.Start();
        _trabajo.Asignar(proceso);
        _vivos[proceso.Id] = proceso;
        alIniciar?.Invoke(proceso.Id);
        proceso.StandardInput.Close();
        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();

        using CancellationTokenSource limite = new(solicitud.TiempoMaximo);
        using CancellationTokenSource enlazada = CancellationTokenSource.CreateLinkedTokenSource(ct, limite.Token);
        bool tiempoAgotado = false;
        bool cancelado = false;
        try
        {
            await proceso.WaitForExitAsync(enlazada.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            tiempoAgotado = limite.IsCancellationRequested && !ct.IsCancellationRequested;
            cancelado = ct.IsCancellationRequested;
            Terminar(proceso);
        }
        finally
        {
            _vivos.TryRemove(proceso.Id, out _);
        }

        if (!proceso.HasExited)
        {
            Terminar(proceso);
        }

        int codigo = proceso.HasExited && !tiempoAgotado && !cancelado ? proceso.ExitCode : -1;
        lock (cerrojo)
        {
            return new ResultadoProceso(codigo, tiempoAgotado, cancelado, salida.ToList());
        }
    }

    /// <summary>Termina todos los procesos vivos (cierre de la aplicacion).</summary>
    public void Dispose()
    {
        foreach (Process proceso in _vivos.Values)
        {
            Terminar(proceso);
        }

        _vivos.Clear();
    }

    private void Terminar(Process proceso)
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
            _logger?.LogWarning("No se pudo terminar el proceso externo: {Motivo}", ex.Message);
        }
    }
}
