using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del ejecutor real de procesos (sin shell, con tiempo máximo).
/// </summary>
public class EjecutorProcesosTests
{
    [Fact]
    public async Task EjecutarAsync_ConProcesoInexistente_DevuelveNoSePudoIniciar()
    {
        // Arrange
        EjecutorProcesos ejecutor = new();

        // Act
        ResultadoProceso resultado = await ejecutor.EjecutarAsync(
            Path.Combine(Path.GetTempPath(), "no-existe-" + Guid.NewGuid().ToString("N") + ".exe"),
            Array.Empty<string>(),
            null,
            TimeSpan.FromSeconds(5));

        // Assert
        resultado.NoSePudoIniciar.Should().BeTrue();
    }

    [Fact]
    public async Task EjecutarAsync_ConDotnetVersion_DevuelveCodigoCeroYSalida()
    {
        // Arrange
        EjecutorProcesos ejecutor = new();

        // Act
        ResultadoProceso resultado = await ejecutor.EjecutarAsync("dotnet", new[] { "--version" }, null, TimeSpan.FromSeconds(60));

        // Assert
        (resultado.CodigoSalida, string.IsNullOrWhiteSpace(resultado.SalidaEstandar)).Should().Be((0, false));
    }

    [Fact]
    public async Task EjecutarAsync_ConProcesoQueSuperaElTiempo_LoTerminaYMarcaTiempoAgotado()
    {
        // Arrange
        EjecutorProcesos ejecutor = new();
        (string ejecutable, string[] argumentos) = ComandoDeEspera();
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResultadoProceso resultado = await ejecutor.EjecutarAsync(ejecutable, argumentos, null, TimeSpan.FromMilliseconds(700));
        reloj.Stop();

        // Assert
        (resultado.TiempoAgotado, reloj.Elapsed < TimeSpan.FromSeconds(15)).Should().Be((true, true));
    }

    [Fact]
    public async Task EjecutarAsync_ConCancelacionDelLlamador_PropagaLaCancelacion()
    {
        // Arrange
        EjecutorProcesos ejecutor = new();
        (string ejecutable, string[] argumentos) = ComandoDeEspera();
        using CancellationTokenSource cancelacion = new(TimeSpan.FromMilliseconds(500));

        // Act
        Func<Task> accion = () => ejecutor.EjecutarAsync(ejecutable, argumentos, null, TimeSpan.FromSeconds(60), cancelacion.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
    }

    private static (string Ejecutable, string[] Argumentos) ComandoDeEspera()
    {
        return OperatingSystem.IsWindows()
            ? ("ping", new[] { "-n", "30", "127.0.0.1" })
            : ("sleep", new[] { "30" });
    }
}
