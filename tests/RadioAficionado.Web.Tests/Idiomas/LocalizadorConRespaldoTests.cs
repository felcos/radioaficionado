using System.Globalization;
using FluentAssertions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Servicios.Idiomas;

namespace RadioAficionado.Web.Tests.Idiomas;

[Collection("Cultura")]
public sealed class LocalizadorConRespaldoTests : IDisposable
{
    private readonly CultureInfo _culturaOriginal = CultureInfo.CurrentUICulture;

    public void Dispose()
    {
        CultureInfo.CurrentUICulture = _culturaOriginal;
    }

    /// <summary>
    /// Localizador interno simulado: el espanol tiene "Hola" y "Plural {0}", el ingles solo "Hola".
    /// </summary>
    private static IStringLocalizer CrearInterno()
    {
        Mock<IStringLocalizer> interno = new();
        interno.Setup(l => l[It.IsAny<string>()]).Returns((string nombre) =>
        {
            string idioma = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            string? texto = (idioma, nombre) switch
            {
                ("es", "Hola") => "Hola",
                ("en", "Hola") => "Hello",
                ("es", "Cuenta") => "Tienes {0} avisos",
                ("es", "Vacio") => " ",
                _ => null
            };
            return texto is null
                ? new LocalizedString(nombre, nombre, resourceNotFound: true)
                : new LocalizedString(nombre, texto, resourceNotFound: false);
        });
        return interno.Object;
    }

    private static LocalizadorConRespaldo Crear(bool clavesVisibles = false, bool pseudo = false)
    {
        return new LocalizadorConRespaldo(CrearInterno(), IdiomasDisponibles.Registro,
            new OpcionesDepuracionIdioma(clavesVisibles, pseudo), NullLogger.Instance);
    }

    [Fact]
    public void Indexador_IdiomaConTraduccion_DevuelveElTextoDelIdioma()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en");

        // Act
        LocalizedString texto = Crear()["Hola"];

        // Assert
        texto.Value.Should().Be("Hello");
        texto.ResourceNotFound.Should().BeFalse();
    }

    [Fact]
    public void Indexador_ClaveSinTraduccionEnIdioma_CaeAlEspanol()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en");

        // Act
        LocalizedString texto = Crear()["Cuenta"];

        // Assert
        texto.Value.Should().Be("Tienes {0} avisos");
    }

    [Fact]
    public void Indexador_IdiomaSinFicheroDeTextos_CaeAlEspanolNuncaMuestraLaClave()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("pt");

        // Act
        LocalizedString texto = Crear()["Hola"];

        // Assert
        texto.Value.Should().Be("Hola");
        texto.Value.Should().NotBe("Hola" + "_");
    }

    [Fact]
    public void Indexador_TextoVacioEnIdioma_CaeAlEspanol()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en");

        // Act
        LocalizedString texto = Crear()["Vacio"];

        // Assert: en ingles no existe; en espanol es solo un espacio, que tampoco vale: queda la clave marcada como no encontrada.
        texto.ResourceNotFound.Should().BeTrue();
    }

    [Fact]
    public void Indexador_ClaveInexistenteEnTodos_DevuelveLaClaveMarcadaComoNoEncontrada()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en");

        // Act
        LocalizedString texto = Crear()["NoExiste"];

        // Assert
        texto.ResourceNotFound.Should().BeTrue();
        texto.Value.Should().Be("NoExiste");
    }

    [Fact]
    public void Indexador_ConArgumentos_FormateaConLaCulturaActual()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en");

        // Act
        LocalizedString texto = Crear()["Cuenta", 3];

        // Assert
        texto.Value.Should().Be("Tienes 3 avisos");
    }

    [Fact]
    public void Indexador_TrasElRespaldo_RestauraLaCulturaDeLaPeticion()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("pt");

        // Act
        _ = Crear()["Hola"];

        // Assert
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Should().Be("pt");
    }

    [Fact]
    public void Indexador_ModoClavesVisibles_DevuelveLaClave()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("es");

        // Act
        LocalizedString texto = Crear(clavesVisibles: true)["Hola"];

        // Assert
        texto.Value.Should().Be("Hola");
        Crear(clavesVisibles: true)["Cuenta"].Value.Should().Be("Cuenta");
    }

    [Fact]
    public void Indexador_ModoPseudo_AlargaYAcentuaElTexto()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("es");

        // Act
        LocalizedString texto = Crear(pseudo: true)["Hola"];

        // Assert
        texto.Value.Should().StartWith("[").And.EndWith("]").And.Contain("Hólá");
    }

    [Fact]
    public void Indexador_ModoPseudoConMarcador_ConservaLosArgumentos()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("es");

        // Act
        LocalizedString texto = Crear(pseudo: true)["Cuenta", 7];

        // Assert
        texto.Value.Should().Contain("7");
    }
}

/// <summary>Agrupa los tests que cambian la cultura del hilo para que no se ejecuten en paralelo.</summary>
[CollectionDefinition("Cultura", DisableParallelization = true)]
public sealed class ColeccionCultura
{
}
