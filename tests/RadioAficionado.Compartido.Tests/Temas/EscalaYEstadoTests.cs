using FluentAssertions;
using RadioAficionado.Compartido.Temas;
using Xunit;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests de la escala de la interfaz (tamano de texto y tema proyector) y de la tabla de estados de pantalla.
/// </summary>
public sealed class EscalaYEstadoTests
{
    [Theory]
    [InlineData(100, 1.0, 1.0)]
    [InlineData(150, 1.0, 1.5)]
    [InlineData(200, 1.0, 2.0)]
    [InlineData(100, 1.25, 1.25)]
    [InlineData(150, 1.25, 1.5)]
    [InlineData(110, 1.25, 1.25)]
    [InlineData(500, 1.0, 2.0)]
    [InlineData(10, 1.0, 1.0)]
    [InlineData(100, double.NaN, 1.0)]
    [InlineData(100, 0.5, 1.0)]
    public void Factor_Combinaciones_NuncaMultiplicaNiSuperaElMaximo(int texto, double escalaTema, double esperado)
    {
        // Act
        double factor = EscalaInterfaz.Factor(texto, escalaTema);

        // Assert
        factor.Should().BeApproximately(esperado, 0.0001);
    }

    [Fact]
    public void Factor_ConElTemaProyectorYTextoNormal_UsaLaEscalaDelTema()
    {
        // Arrange
        DefinicionTema proyector = CatalogoTemas.ObtenerPorId(CatalogoTemas.IdProyector)!;

        // Act
        double factor = EscalaInterfaz.Factor(100, proyector.EscalaTexto);

        // Assert
        factor.Should().BeApproximately(1.25, 0.0001);
    }

    [Fact]
    public void Descriptores_DeEstado_CadaEstadoTieneClaseUnicaYSoloElErrorEsUrgente()
    {
        // Assert
        DescriptorEstadoPantalla.Todos.Select(d => d.ClaseEstilo).Should().OnlyHaveUniqueItems();
        DescriptorEstadoPantalla.Todos.Where(d => d.Urgente).Select(d => d.Estado).Should().Equal(EstadoPantalla.Error);
    }

    [Fact]
    public void Descriptores_DeEstadosVisibles_LlevanIconoAdemasDelColor()
    {
        // Assert
        DescriptorEstadoPantalla.Todos
            .Where(d => d.Estado != EstadoPantalla.Normal)
            .Should().OnlyContain(d => d.Icono.Length > 0);
    }

    [Theory]
    [InlineData(EstadoPantalla.Vacio, "vacio")]
    [InlineData(EstadoPantalla.Carga, "carga")]
    [InlineData(EstadoPantalla.Error, "error")]
    public void De_Estado_DevuelveSuDescriptor(EstadoPantalla estado, string clase)
    {
        // Act
        DescriptorEstadoPantalla descriptor = DescriptorEstadoPantalla.De(estado);

        // Assert
        descriptor.ClaseEstilo.Should().Be(clase);
    }
}
