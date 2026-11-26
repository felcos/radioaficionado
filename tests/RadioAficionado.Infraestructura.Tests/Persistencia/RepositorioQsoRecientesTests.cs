using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Tests.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Persistencia;

/// <summary>
/// Consulta acotada de contactos recientes (PRP saneamiento-tecnico, Fase 6): pide solo N y no la lista completa.
/// </summary>
public sealed class RepositorioQsoRecientesTests : IDisposable
{
    private readonly ContextoSqliteEnMemoria _bd = new();

    public void Dispose()
    {
        _bd.Dispose();
    }

    [Fact]
    public async Task ObtenerRecientes_ConMasContactosQueElLimite_DevuelveSoloLosNMasRecientes()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "F5ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        RepositorioQso repositorio = new(_bd.NuevoContexto());

        // Act
        IReadOnlyList<Qso> recientes = await repositorio.ObtenerRecientesAsync(2, CancellationToken.None);

        // Assert
        recientes.Select(q => q.IndicativoContacto.Valor).Should().Equal("F5ABC", "DL1ABC");
    }

    [Fact]
    public async Task ObtenerRecientes_ConMenosContactosQueElLimite_DevuelveTodos()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RepositorioQso repositorio = new(_bd.NuevoContexto());

        // Act
        IReadOnlyList<Qso> recientes = await repositorio.ObtenerRecientesAsync(50, CancellationToken.None);

        // Assert
        recientes.Should().HaveCount(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task ObtenerRecientes_ConLimiteNoPositivo_LanzaExcepcion(int cantidad)
    {
        // Arrange
        RepositorioQso repositorio = new(_bd.NuevoContexto());

        // Act
        Func<Task> accion = () => repositorio.ObtenerRecientesAsync(cantidad, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task ObtenerRecientes_ConUnaImplementacionSinSobrescribir_UsaLaPaginacion()
    {
        // Arrange: el metodo por defecto de la interfaz se apoya en ObtenerPaginadoAsync (los dobles no se rompen)
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Mock<IRepositorioQso> mock = new() { CallBase = true };
        mock.Setup(r => r.ObtenerPaginadoAsync(1, 5, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoPaginado<Qso>(new List<Qso> { qso }, 1));
        IRepositorioQso repositorio = mock.Object;

        // Act
        IReadOnlyList<Qso> recientes = await repositorio.ObtenerRecientesAsync(5, CancellationToken.None);

        // Assert
        recientes.Should().ContainSingle();
    }
}
