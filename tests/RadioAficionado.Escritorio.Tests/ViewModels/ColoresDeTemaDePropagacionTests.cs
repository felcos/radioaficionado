using System.Reflection;
using FluentAssertions;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Propagacion;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Los colores que calculan los ViewModels de propagacion son nombres de tema (no hexadecimales):
/// cada uno debe resolverse a un recurso real del catalogo.
/// </summary>
public class ColoresDeTemaDePropagacionTests
{
    private static string Invocar(string metodo, object argumento)
    {
        MethodInfo? informacion = typeof(PanelPropagacionViewModel).GetMethod(metodo, BindingFlags.NonPublic | BindingFlags.Static);
        informacion.Should().NotBeNull($"debe existir el metodo {metodo}");
        return (string)informacion!.Invoke(null, new[] { argumento })!;
    }

    [Theory]
    [InlineData(NivelPropagacion.Nulo)]
    [InlineData(NivelPropagacion.Pobre)]
    [InlineData(NivelPropagacion.Regular)]
    [InlineData(NivelPropagacion.Bueno)]
    [InlineData(NivelPropagacion.Excelente)]
    public void ObtenerColorNivel_CadaNivel_ResuelveARecursoDeTema(NivelPropagacion nivel)
    {
        // Act
        string color = Invocar("ObtenerColorNivel", nivel);

        // Assert
        ExportadorTemaAvalonia.ClaveRecurso(color).Should().NotBeNull($"'{color}' debe ser un nombre de color de tema");
    }

    [Theory]
    [InlineData(40)]
    [InlineData(70)]
    [InlineData(90)]
    [InlineData(120)]
    [InlineData(150)]
    [InlineData(250)]
    public void CalcularColorSfi_CualquierValor_ResuelveARecursoDeTema(int sfi)
    {
        // Act
        string color = Invocar("CalcularColorSfi", sfi);

        // Assert
        ExportadorTemaAvalonia.ClaveRecurso(color).Should().NotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(9)]
    public void CalcularColorKp_CualquierValor_ResuelveARecursoDeTema(int kp)
    {
        // Act
        string color = Invocar("CalcularColorKp", kp);

        // Assert
        ExportadorTemaAvalonia.ClaveRecurso(color).Should().NotBeNull();
    }

    [Fact]
    public void ObtenerColorNivel_NivelesDistintos_NoComparteColorEntreExtremos()
    {
        // Act
        string nulo = Invocar("ObtenerColorNivel", NivelPropagacion.Nulo);
        string excelente = Invocar("ObtenerColorNivel", NivelPropagacion.Excelente);

        // Assert
        nulo.Should().NotBe(excelente);
    }
}
