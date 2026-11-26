using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Tests.Confirmaciones;

/// <summary>
/// Tests de la normalización de indicativos y de los grupos de modo.
/// </summary>
public class NormalizadorIndicativoTests
{
    [Theory]
    [InlineData("EA4ABC", "EA4ABC")]
    [InlineData("ea4abc", "EA4ABC")]
    [InlineData("  EA4ABC  ", "EA4ABC")]
    [InlineData("EA4ABC/P", "EA4ABC")]
    [InlineData("EA4ABC/M", "EA4ABC")]
    [InlineData("EA4ABC/MM", "EA4ABC")]
    [InlineData("EA4ABC/AM", "EA4ABC")]
    [InlineData("EA4ABC/QRP", "EA4ABC")]
    [InlineData("EA4ABC/7", "EA4ABC")]
    [InlineData("EA8/EA4ABC", "EA4ABC")]
    [InlineData("EA4ABC/EA8", "EA4ABC")]
    [InlineData("DL/EA4ABC/P", "EA4ABC")]
    [InlineData("3DA0XYZ", "3DA0XYZ")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void Normalizar_ConIndicativo_DevuelveElIndicativoBase(string entrada, string esperado)
    {
        // Act
        string resultado = NormalizadorIndicativo.Normalizar(entrada);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public void Normalizar_ConNulo_DevuelveCadenaVacia()
    {
        // Act
        string resultado = NormalizadorIndicativo.Normalizar(null);

        // Assert
        resultado.Should().BeEmpty();
    }

    [Fact]
    public void Coinciden_ConAmbosVacios_DevuelveFalso()
    {
        // Act
        bool resultado = NormalizadorIndicativo.Coinciden("", "");

        // Assert
        resultado.Should().BeFalse();
    }

    [Fact]
    public void Coinciden_ConSufijoDistinto_DevuelveVerdadero()
    {
        // Act
        bool resultado = NormalizadorIndicativo.Coinciden("EA4ABC/P", "ea4abc");

        // Assert
        resultado.Should().BeTrue();
    }

    [Theory]
    [InlineData(ModoOperacion.CW, GrupoModo.Cw)]
    [InlineData(ModoOperacion.SSB, GrupoModo.Phone)]
    [InlineData(ModoOperacion.AM, GrupoModo.Phone)]
    [InlineData(ModoOperacion.FM, GrupoModo.Phone)]
    [InlineData(ModoOperacion.FT8, GrupoModo.Data)]
    [InlineData(ModoOperacion.FT4, GrupoModo.Data)]
    [InlineData(ModoOperacion.RTTY, GrupoModo.Data)]
    [InlineData(ModoOperacion.PSK, GrupoModo.Data)]
    [InlineData(ModoOperacion.SSTV, GrupoModo.Otro)]
    public void ObtenerGrupo_ConModo_DevuelveElGrupoDeLoTW(ModoOperacion modo, GrupoModo esperado)
    {
        // Act
        GrupoModo resultado = modo.ObtenerGrupo();

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData("USB", null, null, GrupoModo.Phone)]
    [InlineData("SSB", "LSB", null, GrupoModo.Phone)]
    [InlineData("MFSK", "FT4", null, GrupoModo.Data)]
    [InlineData("PSK31", null, null, GrupoModo.Data)]
    [InlineData("CW", null, null, GrupoModo.Cw)]
    [InlineData("FT8", null, "PHONE", GrupoModo.Phone)]
    [InlineData(null, null, "DATA", GrupoModo.Data)]
    [InlineData("MODO-RARO", null, null, GrupoModo.Otro)]
    [InlineData(null, null, null, GrupoModo.Otro)]
    public void ObtenerGrupoDesdeAdif_ConCadenas_DevuelveElGrupo(string? modo, string? subModo, string? grupo, GrupoModo esperado)
    {
        // Act
        GrupoModo resultado = GrupoModoExtensiones.ObtenerGrupoDesdeAdif(modo, subModo, grupo);

        // Assert
        resultado.Should().Be(esperado);
    }
}
