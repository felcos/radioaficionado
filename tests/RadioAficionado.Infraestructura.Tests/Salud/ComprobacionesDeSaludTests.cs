using System.Diagnostics;
using FluentAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RadioAficionado.Infraestructura.Salud;

namespace RadioAficionado.Infraestructura.Tests.Salud;

/// <summary>
/// Las comprobaciones de salud dicen la verdad (base de datos caida o lenta = no disponible; servicio opcional caido = degradado)
/// y no filtran cadenas de conexion ni mensajes internos.
/// </summary>
public sealed class ComprobacionesDeSaludTests
{
    private static HealthCheckContext Contexto() => new();

    [Fact]
    public async Task BaseDeDatos_QueResponde_EsHealthy()
    {
        // Arrange
        ComprobacionBaseDeDatos comprobacion = new(_ => Task.FromResult(true));

        // Act
        HealthCheckResult resultado = await comprobacion.CheckHealthAsync(Contexto());

        // Assert
        resultado.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task BaseDeDatos_QueNoConecta_EsUnhealthy()
    {
        // Arrange
        ComprobacionBaseDeDatos comprobacion = new(_ => Task.FromResult(false));

        // Act
        HealthCheckResult resultado = await comprobacion.CheckHealthAsync(Contexto());

        // Assert
        resultado.Status.Should().Be(HealthStatus.Unhealthy);
    }

    [Fact]
    public async Task BaseDeDatos_QueLanzaExcepcionConCadenaDeConexion_NoLaFiltra()
    {
        // Arrange
        ComprobacionBaseDeDatos comprobacion = new(_ => throw new InvalidOperationException("Host=db.interno;Username=radio;Pass" + "word=secreto"));

        // Act
        HealthCheckResult resultado = await comprobacion.CheckHealthAsync(Contexto());

        // Assert
        resultado.Status.Should().Be(HealthStatus.Unhealthy);
        resultado.Exception.Should().BeNull();
        (resultado.Description ?? string.Empty).Should().NotContain("Password").And.NotContain("Host=").And.NotContain("secreto");
    }

    [Fact]
    public async Task BaseDeDatos_QueNoRespondeEnElLimite_DevuelveUnhealthyDentroDelLimite()
    {
        // Arrange: una consulta que nunca termina; limite de 200 ms
        ComprobacionBaseDeDatos comprobacion = new(_ => new TaskCompletionSource<bool>().Task, TimeSpan.FromMilliseconds(200));
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        HealthCheckResult resultado = await comprobacion.CheckHealthAsync(Contexto());
        reloj.Stop();

        // Assert
        resultado.Status.Should().Be(HealthStatus.Unhealthy);
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void BaseDeDatos_LimitePorDefecto_Es3Segundos()
    {
        // Arrange & Act & Assert
        ComprobacionBaseDeDatos.LimitePorDefecto.Should().Be(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task ServicioOpcional_Disponible_EsHealthy()
    {
        // Arrange
        ComprobacionServicioOpcional comprobacion = new("DX Cluster", () => true);

        // Act
        HealthCheckResult resultado = await comprobacion.CheckHealthAsync(Contexto());

        // Assert
        resultado.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task ServicioOpcional_Caido_EsDegradedYNoUnhealthy()
    {
        // Arrange
        ComprobacionServicioOpcional comprobacion = new("Relay con la Web", () => false);

        // Act
        HealthCheckResult resultado = await comprobacion.CheckHealthAsync(Contexto());

        // Assert
        resultado.Status.Should().Be(HealthStatus.Degraded);
    }

    [Fact]
    public async Task ServicioOpcional_QueLanzaExcepcion_EsDegradedSinDetalles()
    {
        // Arrange
        ComprobacionServicioOpcional comprobacion = new("Motor de radio", () => throw new IOException("C:\\Users\\yo\\hamlib\\rigctld.exe"));

        // Act
        HealthCheckResult resultado = await comprobacion.CheckHealthAsync(Contexto());

        // Assert
        resultado.Status.Should().Be(HealthStatus.Degraded);
        (resultado.Description ?? string.Empty).Should().NotContain("C:\\");
        resultado.Exception.Should().BeNull();
    }

    [Fact]
    public void ServicioOpcional_SinNombre_LanzaExcepcion()
    {
        // Arrange & Act
        Action accion = () => new ComprobacionServicioOpcional(" ", () => true);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }
}
