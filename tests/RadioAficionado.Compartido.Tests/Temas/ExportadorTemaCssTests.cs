using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests del exportador de la hoja de estilo de temas y de los recursos embebidos.
/// </summary>
public class ExportadorTemaCssTests
{
    [Fact]
    public void HojaDelCatalogo_Catalogo_ContieneUnBloquePorTema()
    {
        // Act
        string css = ExportadorTemaCss.HojaDelCatalogo;

        // Assert
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            css.Should().Contain($":root[data-tema=\"{tema.Id}\"]");
        }
    }

    [Fact]
    public void HojaDelCatalogo_Catalogo_AzulClaroEsElTemaSinAtributo()
    {
        // Act
        string css = ExportadorTemaCss.HojaDelCatalogo;

        // Assert
        css.Should().Contain(":root:not([data-tema])");
    }

    [Fact]
    public void HojaDelCatalogo_Catalogo_EmiteTodasLasVariablesDeCadaToken()
    {
        // Act
        string css = ExportadorTemaCss.HojaDelCatalogo;

        // Assert
        foreach (string token in NombresToken.Todos)
        {
            css.Should().Contain($"--tema-{token}:");
            css.Should().Contain($"--tema-{token}-rgb:");
        }
    }

    [Fact]
    public void HojaDelCatalogo_Catalogo_EmiteSeriesYParadasDelWaterfall()
    {
        // Act
        string css = ExportadorTemaCss.HojaDelCatalogo;

        // Assert
        css.Should().Contain("--tema-dato-1:");
        css.Should().Contain("--tema-dato-8:");
        css.Should().Contain("--tema-wf-0:");
        css.Should().Contain("--tema-wf-paradas:");
        css.Should().Contain("--tema-mapa-filtro:");
    }

    [Fact]
    public void HojaDelCatalogo_Catalogo_IncluyeElPuenteDeBootstrap()
    {
        // Act
        string css = ExportadorTemaCss.HojaDelCatalogo;

        // Assert
        css.Should().Contain(":root[data-bs-theme]");
        css.Should().Contain("--bs-body-bg: var(--tema-fondo)");
    }

    [Fact]
    public void ComoRgb_ColorHexadecimal_DevuelveTernaDecimal()
    {
        // Act
        string terna = ExportadorTemaCss.ComoRgb("#0a58ca");

        // Assert
        terna.Should().Be("10, 88, 202");
    }

    [Fact]
    public void Exportar_ColorInvalidoEnUnToken_LanzaArgumentException()
    {
        // Arrange (intento de inyeccion de CSS a traves de un valor de tema)
        Dictionary<string, string> tokens = new(CatalogoTemas.TemaPorDefecto.Tokens)
        {
            [NombresToken.Fondo] = "#fff;} body{display:none"
        };
        DefinicionTema malicioso = CatalogoTemas.TemaPorDefecto with { Tokens = tokens };

        // Act
        Action accion = () => ExportadorTemaCss.Exportar(new[] { malicioso });

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Exportar_IdentificadorConCaracteresPeligrosos_LanzaArgumentException()
    {
        // Arrange
        DefinicionTema malicioso = CatalogoTemas.TemaPorDefecto with { Id = "x\"]{}body{color:red" };

        // Act
        Action accion = () => ExportadorTemaCss.Exportar(new[] { malicioso });

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Exportar_FiltroDeTeselasNoPermitido_LanzaArgumentException()
    {
        // Arrange
        PaletaDatos paleta = CatalogoTemas.TemaPorDefecto.Datos with { FiltroTeselas = "none;} body{display:none" };
        DefinicionTema malicioso = CatalogoTemas.TemaPorDefecto with { Datos = paleta };

        // Act
        Action accion = () => ExportadorTemaCss.Exportar(new[] { malicioso });

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Exportar_ColorInvalidoEnLaPaletaDeDatos_LanzaArgumentException()
    {
        // Arrange
        PaletaDatos paleta = CatalogoTemas.TemaPorDefecto.Datos with
        {
            Series = new[] { "red", "#000001", "#000002", "#000003", "#000004", "#000005", "#000006", "#000007" }
        };
        DefinicionTema malicioso = CatalogoTemas.TemaPorDefecto with { Datos = paleta };

        // Act
        Action accion = () => ExportadorTemaCss.Exportar(new[] { malicioso });

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void VersionDelCatalogo_DosLlamadas_EsEstable()
    {
        // Act
        string primera = ExportadorTemaCss.VersionDelCatalogo;
        string segunda = ExportadorTemaCss.VersionDelCatalogo;

        // Assert
        primera.Should().Be(segunda);
        primera.Should().MatchRegex("^[0-9a-f]{8}$");
    }

    [Fact]
    public void ScriptArranque_Plantilla_NoDejaMarcadoresSinRellenar()
    {
        // Act
        string script = RecursosTemas.ScriptArranque;

        // Assert
        script.Should().NotContain("{{");
        script.Should().Contain("azul-claro");
        script.Should().Contain("contraste-oscuro");
        script.Should().Contain("daltonismo-claro");
    }

    [Fact]
    public void ScriptArranque_Contenido_NoUsaLocalStorage()
    {
        // Assert (la fuente del tema es el servidor, no el almacenamiento del navegador)
        RecursosTemas.ScriptArranque.Should().NotContain("localStorage");
    }

    [Fact]
    public void ScriptTemas_Contenido_ExponeLaApiPublica()
    {
        // Act
        string script = RecursosTemas.ScriptTemas;

        // Assert
        script.Should().Contain("const RaTemas = (function");
        script.Should().Contain("'use strict';");
        script.Should().Contain("rampaWaterfall");
        script.Should().Contain("ra-tema-cambiado");
    }
}
