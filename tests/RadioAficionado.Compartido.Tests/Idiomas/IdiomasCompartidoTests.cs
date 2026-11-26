using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Compartido.Tests.Idiomas;

public sealed class RegistroIdiomasTests
{
    [Fact]
    public void Registro_PorDefecto_TieneEspanolYComoDefectoEIngles()
    {
        // Arrange
        RegistroIdiomas registro = IdiomasDisponibles.Registro;

        // Act
        string defecto = registro.CodigoPorDefecto;

        // Assert
        defecto.Should().Be("es");
        registro.Soporta("en").Should().BeTrue();
    }

    [Fact]
    public void Visibles_SoloEspanolEIngles_HastaRevisionHumana()
    {
        // Act
        IReadOnlyList<string> visibles = IdiomasDisponibles.Registro.Visibles.Select(i => i.Codigo).ToList();

        // Assert
        visibles.Should().Equal("es", "en");
    }

    [Fact]
    public void Todos_IncluyePortuguesCatalanGallegoYEuskera()
    {
        // Act
        IReadOnlyList<string> codigos = IdiomasDisponibles.Registro.Codigos;

        // Assert
        codigos.Should().Contain(new[] { "pt", "ca", "gl", "eu" });
    }

    [Theory]
    [InlineData("fr", "es")]
    [InlineData(null, "es")]
    [InlineData("", "es")]
    [InlineData("en-GB", "en")]
    [InlineData("EN", "en")]
    [InlineData("pt_BR", "pt")]
    public void Resolver_CodigoPedido_DevuelveRegistradoOEspanol(string? pedido, string esperado)
    {
        // Act
        string resuelto = IdiomasDisponibles.Registro.Resolver(pedido);

        // Assert
        resuelto.Should().Be(esperado);
    }

    [Theory]
    [InlineData("en-US,en;q=0.9,es;q=0.8", "en")]
    [InlineData("fr-FR,fr;q=0.9", "es")]
    [InlineData("fr;q=0.9, en-GB;q=0.8", "en")]
    [InlineData("pt-BR,pt;q=0.9", "es")]
    [InlineData("es;q=0.4, en;q=0.9", "en")]
    [InlineData("", "es")]
    public void ElegirDeCabecera_AcceptLanguage_ElijeIdiomaVisibleOEspanol(string cabecera, string esperado)
    {
        // Act
        string elegido = IdiomasDisponibles.Registro.ElegirDeCabecera(cabecera);

        // Assert
        elegido.Should().Be(esperado);
    }

    [Fact]
    public void ExpresionRutaCultura_SeDerivaDelRegistro()
    {
        // Act
        string expresion = IdiomasDisponibles.Registro.ExpresionRutaCultura;

        // Assert
        expresion.Should().Be("^(es|en|pt|ca|gl|eu)$");
    }

    [Fact]
    public void AnadirIdioma_UnaLineaDeRegistro_AparecenSelectorCulturasYRuta()
    {
        // Arrange: portugues de prueba, visible.
        RegistroIdiomas registro = new(new[]
        {
            new DefinicionIdioma("es", "Español", true),
            new DefinicionIdioma("en", "English", true),
            new DefinicionIdioma("pt", "Português", true)
        }, "es");

        // Act
        IReadOnlyList<string> selector = registro.Visibles.Select(i => i.Autoglotonimo).ToList();

        // Assert
        selector.Should().Equal("Español", "English", "Português");
        registro.Culturas.Select(c => c.Name).Should().Contain("pt");
        registro.ExpresionRutaCultura.Should().Contain("pt");
        registro.ElegirDeCabecera("pt-PT").Should().Be("pt");
    }

    [Fact]
    public void Constructor_IdiomaPorDefectoNoRegistrado_Lanza()
    {
        // Act
        Action accion = () => new RegistroIdiomas(new[] { new DefinicionIdioma("en", "English", true) }, "es");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_IdiomasRepetidos_Lanza()
    {
        // Act
        Action accion = () => new RegistroIdiomas(new[]
        {
            new DefinicionIdioma("es", "Español", true), new DefinicionIdioma("ES", "Español", true)
        }, "es");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CadenaRespaldo_IdiomaNoDefecto_IncluyeEspanolAlFinal()
    {
        // Act
        IReadOnlyList<string> cadena = IdiomasDisponibles.Registro.CadenaRespaldo("en");

        // Assert
        cadena.Should().Equal("en", "es");
    }
}

public sealed class ReglasPluralTests
{
    [Theory]
    [InlineData("es", 1, "one")]
    [InlineData("es", 0, "other")]
    [InlineData("es", 3, "other")]
    [InlineData("en", 1, "one")]
    [InlineData("en", 2, "other")]
    [InlineData("pt", 0, "one")]
    [InlineData("pt", 1, "one")]
    [InlineData("pt", 2, "other")]
    [InlineData("eu", 1, "one")]
    [InlineData("eu", 5, "other")]
    public void Categoria_SegunIdioma_AplicaLaReglaCorrecta(string idioma, double cantidad, string esperada)
    {
        // Act
        string categoria = ReglasPlural.Categoria(idioma, cantidad);

        // Assert
        categoria.Should().Be(esperada);
    }

    [Fact]
    public void Elegir_UnContactoYTresContactos_UsaLaFormaCorrecta()
    {
        // Act
        string uno = ReglasPlural.Elegir("es", 1, "contacto", "contactos");
        string tres = ReglasPlural.Elegir("es", 3, "contacto", "contactos");

        // Assert
        uno.Should().Be("contacto");
        tres.Should().Be("contactos");
    }
}

public sealed class ValidadorMarcadoresTests
{
    [Fact]
    public void Extraer_MarcadoresNombradosYNumericos_LosDevuelveOrdenadosYSinRepetir()
    {
        // Act
        IReadOnlyList<string> marcadores = ValidadorMarcadores.Extraer("{cantidad} contactos de {nombre} ({cantidad}) {0}");

        // Assert
        marcadores.Should().Equal("0", "cantidad", "nombre");
    }

    [Fact]
    public void Coinciden_TraduccionReordenaMarcadores_EsValida()
    {
        // Act
        bool coinciden = ValidadorMarcadores.Coinciden("{nombre} tiene {cantidad}", "{cantidad} for {nombre}");

        // Assert
        coinciden.Should().BeTrue();
    }

    [Fact]
    public void Coinciden_TraduccionPierdeUnMarcador_EsInvalida()
    {
        // Act
        bool coinciden = ValidadorMarcadores.Coinciden("{nombre} tiene {cantidad}", "{nombre} has some");

        // Assert
        coinciden.Should().BeFalse();
    }

    [Fact]
    public void Extraer_TextoVacio_DevuelveListaVacia()
    {
        // Act
        IReadOnlyList<string> marcadores = ValidadorMarcadores.Extraer(null);

        // Assert
        marcadores.Should().BeEmpty();
    }
}

public sealed class PseudoLocalizadorTests
{
    [Fact]
    public void Transformar_Texto_AcentuaVocalesYAlarga()
    {
        // Act
        string resultado = PseudoLocalizador.Transformar("Guardar perfil");

        // Assert
        resultado.Should().StartWith("[").And.EndWith("]").And.Contain("Gúárdár pérfíl");
        resultado.Length.Should().BeGreaterThan("Guardar perfil".Length);
    }

    [Fact]
    public void Transformar_ConMarcadores_LosConservaIntactos()
    {
        // Act
        string resultado = PseudoLocalizador.Transformar("Hola {nombre}");

        // Assert
        resultado.Should().Contain("{nombre}");
    }
}

public sealed class DiccionarioJsTests
{
    private static readonly string[] TextosPeligrosos =
    {
        "Dijo \"hola\" y 'adios'",
        @"Ruta C:\datos\nuevo",
        "Linea 1\nLinea 2\r\nLinea 3",
        "</script><script>alert(1)</script>",
        "Apostrofe ' y comilla \" y barra \\ y \u2028 separador"
    };

    [Fact]
    public void Serializar_TextosConComillasBarrasYSaltos_SeRecuperanIntactos()
    {
        // Arrange
        Dictionary<string, string> textos = new();
        for (int i = 0; i < TextosPeligrosos.Length; i++)
        {
            textos["js.prueba" + i] = TextosPeligrosos[i];
        }

        // Act
        string json = DiccionarioJs.Serializar("es", textos);
        using JsonDocument documento = JsonDocument.Parse(json);

        // Assert
        for (int i = 0; i < TextosPeligrosos.Length; i++)
        {
            documento.RootElement.GetProperty("textos").GetProperty("js.prueba" + i).GetString().Should().Be(TextosPeligrosos[i]);
        }
    }

    [Fact]
    public void EnvolverComoScript_TextoConEtiquetaScript_NoCierraElScript()
    {
        // Arrange
        string json = DiccionarioJs.Serializar("es", new Dictionary<string, string> { ["js.x"] = "</script><b>" });

        // Act
        string script = DiccionarioJs.EnvolverComoScript(json);

        // Assert
        script.Should().NotContain("</script>").And.NotContain("<b>");
        script.Should().StartWith("window.RA_I18N=");
    }

    [Fact]
    public void Combinar_IdiomaIncompleto_CaeAlEspanolSinClavesNiVacios()
    {
        // Arrange
        Dictionary<string, string> es = new() { ["js.a"] = "Hola", ["js.b"] = "Adios", ["Otra"] = "no js" };
        Dictionary<string, string> en = new() { ["js.a"] = "Hello", ["js.b"] = "  " };

        // Act
        IReadOnlyDictionary<string, string> resultado = DiccionarioJs.Combinar(es, en);

        // Assert
        resultado["js.a"].Should().Be("Hello");
        resultado["js.b"].Should().Be("Adios");
        resultado.Should().NotContainKey("Otra");
    }

    [Fact]
    public void Combinar_SoloClavesConPrefijoJs_NoFiltraOtrosTextos()
    {
        // Arrange
        Dictionary<string, string> es = new() { ["Secreto"] = "x", ["js.ok"] = "y" };

        // Act
        IReadOnlyDictionary<string, string> resultado = DiccionarioJs.Combinar(es, null);

        // Assert
        resultado.Keys.Should().Equal("js.ok");
    }

    [Fact]
    public void CalcularVersion_CambiaConElContenidoYLaVersionDeLaApp()
    {
        // Act
        string a = DiccionarioJs.CalcularVersion("x", "1.0");
        string b = DiccionarioJs.CalcularVersion("x", "1.1");
        string c = DiccionarioJs.CalcularVersion("y", "1.0");

        // Assert
        a.Should().HaveLength(16);
        a.Should().NotBe(b);
        a.Should().NotBe(c);
        a.Should().Be(DiccionarioJs.CalcularVersion("x", "1.0"));
    }

    [Fact]
    public void LeerIdioma_RecursoInexistente_DevuelveVacio()
    {
        // Arrange
        System.Resources.ResourceManager gestor = new("RadioAficionado.NoExiste", typeof(DiccionarioJs).Assembly);

        // Act
        IReadOnlyDictionary<string, string> textos = DiccionarioJs.LeerIdioma(gestor, "pt");

        // Assert
        textos.Should().BeEmpty();
    }
}

public sealed class PreferenciaIdiomaTests
{
    [Fact]
    public void Extraer_IdiomaRegistrado_LoDevuelve()
    {
        // Act
        string? idioma = PreferenciaIdioma.Extraer("{\"tema\":\"oscuro\",\"idioma\":\"en\"}", IdiomasDisponibles.Registro);

        // Assert
        idioma.Should().Be("en");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no json")]
    [InlineData("{\"idioma\":\"xx\"}")]
    [InlineData("{\"idioma\":5}")]
    public void Extraer_SinIdiomaValido_DevuelveNull(string? json)
    {
        // Act
        string? idioma = PreferenciaIdioma.Extraer(json, IdiomasDisponibles.Registro);

        // Assert
        idioma.Should().BeNull();
    }

    [Fact]
    public void Fusionar_ConservaLasDemasClaves()
    {
        // Act
        string json = PreferenciaIdioma.Fusionar("{\"tema\":\"oscuro\",\"tamanoTexto\":120}", "en");

        // Assert
        using JsonDocument documento = JsonDocument.Parse(json);
        documento.RootElement.GetProperty("idioma").GetString().Should().Be("en");
        documento.RootElement.GetProperty("tema").GetString().Should().Be("oscuro");
        documento.RootElement.GetProperty("tamanoTexto").GetInt32().Should().Be(120);
    }

    [Fact]
    public void Fusionar_JsonCorrupto_ReescribeSoloConElIdioma()
    {
        // Act
        string json = PreferenciaIdioma.Fusionar("{{{", "es");

        // Assert
        json.Should().Be("{\"idioma\":\"es\"}");
    }
}

public sealed class FormatosRegionalesTests
{
    [Fact]
    public void Numero_Ingles_UsaPuntoDecimalYComaDeMiles()
    {
        // Act
        string texto = FormatosRegionales.Numero(1234.5, 2, FormatosRegionales.Cultura("en"));

        // Assert
        texto.Should().Be("1,234.50");
    }

    [Fact]
    public void Numero_Espanol_UsaComaDecimalYPuntoDeMiles()
    {
        // Act
        string texto = FormatosRegionales.Numero(12345.5, 2, FormatosRegionales.Cultura("es"));

        // Assert
        texto.Should().Be("12.345,50");
    }

    [Fact]
    public void FrecuenciaMhz_Espanol_UsaComaDecimal()
    {
        // Act
        string texto = FormatosRegionales.FrecuenciaMhz(14_074_000, FormatosRegionales.Cultura("es"));

        // Assert
        texto.Should().Be("14,074 MHz");
    }

    [Fact]
    public void FrecuenciaMhz_Ingles_UsaPuntoDecimal()
    {
        // Act
        string texto = FormatosRegionales.FrecuenciaMhz(14_074_000, FormatosRegionales.Cultura("en"));

        // Assert
        texto.Should().Be("14.074 MHz");
    }

    [Fact]
    public void FechaHora_Ingles_UsaOrdenMesDia()
    {
        // Arrange
        DateTimeOffset fecha = new(2026, 11, 24, 18, 30, 0, TimeSpan.Zero);

        // Act
        string texto = FormatosRegionales.FechaHora(fecha, new CultureInfo("en-US"));

        // Assert
        texto.Should().StartWith("11/24/2026");
    }

    [Fact]
    public void Cultura_CodigoInvalido_DevuelveInvariante()
    {
        // Act
        CultureInfo cultura = FormatosRegionales.Cultura("###");

        // Assert
        cultura.Should().Be(CultureInfo.InvariantCulture);
    }
}

public sealed class RecursosIdiomasTests
{
    [Fact]
    public void ScriptI18n_EsElEmbebidoYExponeLaApi()
    {
        // Act
        string script = RecursosIdiomas.ScriptI18n;

        // Assert
        script.Should().StartWith("'use strict';");
        script.Should().Contain("RA.i18n").And.Contain("plural").And.Contain("RA_I18N");
        RecursosIdiomas.VersionScriptI18n.Should().HaveLength(16);
    }
}
