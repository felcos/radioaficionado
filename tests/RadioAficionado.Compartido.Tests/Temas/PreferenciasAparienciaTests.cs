using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests de validacion y fusion de las preferencias de apariencia.
/// </summary>
public class PreferenciasAparienciaTests
{
    [Theory]
    [InlineData("tema", "azul-claro")]
    [InlineData("tema", "automatico")]
    [InlineData("tema", "")]
    [InlineData("tamanoTexto", "100")]
    [InlineData("tamanoTexto", "200")]
    [InlineData("densidad", "comoda")]
    [InlineData("densidad", "compacta")]
    [InlineData("movimiento", "sistema")]
    [InlineData("movimiento", "reducir")]
    [InlineData("movimiento", "normal")]
    public void ValidarCampo_ValorValido_DevuelveNull(string campo, string valor)
    {
        // Act
        string? error = PreferenciasApariencia.ValidarCampo(campo, valor);

        // Assert
        error.Should().BeNull();
    }

    [Theory]
    [InlineData("tema", "rosa-fucsia")]
    [InlineData("tamanoTexto", "99")]
    [InlineData("tamanoTexto", "201")]
    [InlineData("tamanoTexto", "grande")]
    [InlineData("densidad", "enorme")]
    [InlineData("movimiento", "siempre")]
    [InlineData("desconocido", "x")]
    public void ValidarCampo_ValorInvalido_DevuelveCampoYMotivo(string campo, string valor)
    {
        // Act
        string? error = PreferenciasApariencia.ValidarCampo(campo, valor);

        // Assert
        error.Should().NotBeNull();
        error.Should().StartWith(campo + ":");
    }

    [Fact]
    public void ValidarJson_ObjetoValido_DevuelveValoresSinErrores()
    {
        // Act
        IReadOnlyList<string> errores = PreferenciasApariencia.ValidarJson(
            "{\"tema\":\"oscuro\",\"tamanoTexto\":150,\"densidad\":\"compacta\"}", out IReadOnlyDictionary<string, string> valores);

        // Assert
        errores.Should().BeEmpty();
        valores["tema"].Should().Be("oscuro");
        valores["tamanoTexto"].Should().Be("150");
    }

    [Fact]
    public void ValidarJson_ClaveAjenaALaApariencia_SeRechaza()
    {
        // Act
        IReadOnlyList<string> errores = PreferenciasApariencia.ValidarJson("{\"idioma\":\"en\"}", out _);

        // Assert
        errores.Should().ContainSingle().Which.Should().Contain("idioma");
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("[1,2,3]")]
    [InlineData("\"texto\"")]
    public void ValidarJson_CuerpoNoObjeto_DevuelveError(string json)
    {
        // Act
        IReadOnlyList<string> errores = PreferenciasApariencia.ValidarJson(json, out _);

        // Assert
        errores.Should().NotBeEmpty();
    }

    [Fact]
    public void Fusionar_ConClavesAjenas_LasConserva()
    {
        // Arrange
        Dictionary<string, string> nuevos = new() { ["tema"] = "oscuro", ["tamanoTexto"] = "120" };

        // Act
        string json = PreferenciasApariencia.Fusionar("{\"idioma\":\"en\",\"tema\":\"azul-claro\"}", nuevos);

        // Assert
        json.Should().Contain("\"idioma\":\"en\"");
        json.Should().Contain("\"tema\":\"oscuro\"");
        json.Should().Contain("\"tamanoTexto\":120");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{roto")]
    public void Fusionar_JsonExistenteAusenteOCorrupto_ParteDeObjetoVacio(string? existente)
    {
        // Act
        string json = PreferenciasApariencia.Fusionar(existente, new Dictionary<string, string> { ["tema"] = "oscuro" });

        // Assert
        json.Should().Be("{\"tema\":\"oscuro\"}");
    }

    [Fact]
    public void ExtraerTema_JsonConTemaValido_LoDevuelve()
    {
        // Act
        string? tema = PreferenciasApariencia.ExtraerTema("{\"tema\":\"Suave-Oscuro\",\"idioma\":\"es\"}");

        // Assert
        tema.Should().Be("suave-oscuro");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"tema\":\"inexistente\"}")]
    [InlineData("{\"tema\":5}")]
    [InlineData("{roto")]
    public void ExtraerTema_JsonSinTemaValido_DevuelveNull(string? json)
    {
        // Act
        string? tema = PreferenciasApariencia.ExtraerTema(json);

        // Assert
        tema.Should().BeNull();
    }
}
