using FluentAssertions;
using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Compartido.Tests.Idiomas;

/// <summary>Nombres de modos, bandas y entidades localizados con respaldo en ingles (PRP i18n-web, Fase 6).</summary>
public sealed class NombresRadioTests
{
    [Theory]
    [InlineData("SSB", "es", "Banda lateral única (SSB)")]
    [InlineData("SSB", "en", "Single sideband (SSB)")]
    [InlineData("CW", "en", "Morse code (CW)")]
    public void Modo_ConNombreDescriptivo_DevuelveElDelIdioma(string modo, string idioma, string esperado)
    {
        // Act
        string nombre = NombresRadio.Modo(modo, idioma);

        // Assert
        nombre.Should().Be(esperado);
    }

    [Fact]
    public void Modo_SinNombreDescriptivo_DevuelveElCodigo()
    {
        // Act
        string nombre = NombresRadio.Modo("PSK31", "en");

        // Assert
        nombre.Should().Be("PSK31");
    }

    [Theory]
    [InlineData("Banda40m", "es", "40 metros")]
    [InlineData("40m", "en", "40 meters")]
    [InlineData("Banda70cm", "en", "70 centimeters")]
    [InlineData("Banda1_25m", "es", "1.25 metros")]
    public void Banda_AceptaNombreCortoYDelEnum(string banda, string idioma, string esperado)
    {
        // Act
        string nombre = NombresRadio.Banda(banda, idioma);

        // Assert
        nombre.Should().Be(esperado);
    }

    [Theory]
    [InlineData("Alemania", "es", "Alemania")]
    [InlineData("Alemania", "en", "Germany")]
    [InlineData("España", "en", "Spain")]
    public void Entidad_DevuelveElNombreDelIdioma(string entidad, string idioma, string esperado)
    {
        // Act
        string nombre = NombresRadio.Entidad(entidad, idioma);

        // Assert
        nombre.Should().Be(esperado);
    }

    [Theory]
    [InlineData("pt")]
    [InlineData("ca")]
    [InlineData("xx")]
    public void Entidad_IdiomaSinFichero_CaeAIngles(string idioma)
    {
        // Act
        string nombre = NombresRadio.Entidad("Alemania", idioma);

        // Assert
        nombre.Should().Be("Germany");
    }

    [Fact]
    public void Entidad_SinIdioma_UsaElIdiomaPorDefecto()
    {
        // Act
        string nombre = NombresRadio.Entidad("Alemania", null);

        // Assert
        nombre.Should().Be("Alemania");
    }

    [Fact]
    public void Entidad_Desconocida_DevuelveElNombreRecibido()
    {
        // Act
        string nombre = NombresRadio.Entidad("Atlantida", "en");

        // Assert
        nombre.Should().Be("Atlantida");
    }

    [Theory]
    [InlineData("en-GB")]
    [InlineData("EN")]
    public void Idioma_ConRegionOMayusculas_SeNormaliza(string idioma)
    {
        // Act
        string nombre = NombresRadio.Entidad("Japón", idioma);

        // Assert
        nombre.Should().Be("Japan");
    }

    [Fact]
    public void Ficheros_EspanolEIngles_TienenLasMismasClaves()
    {
        // Arrange
        NombresRadio.DatosIdioma es = NombresRadio.Datos("es")!;
        NombresRadio.DatosIdioma en = NombresRadio.Datos("en")!;

        // Assert
        en.Modos.Keys.Should().BeEquivalentTo(es.Modos.Keys);
        en.Bandas.Keys.Should().BeEquivalentTo(es.Bandas.Keys);
        en.CategoriasBanda.Keys.Should().BeEquivalentTo(es.CategoriasBanda.Keys);
        en.Entidades.Keys.Should().BeEquivalentTo(es.Entidades.Keys);
    }
}
