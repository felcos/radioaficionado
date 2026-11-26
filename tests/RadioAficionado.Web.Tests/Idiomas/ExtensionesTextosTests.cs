using System.Globalization;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Idiomas;

namespace RadioAficionado.Web.Tests.Idiomas;

[Collection("Cultura")]
public sealed class ExtensionesTextosTests : IDisposable
{
    private readonly CultureInfo _culturaOriginal = CultureInfo.CurrentUICulture;

    public void Dispose()
    {
        CultureInfo.CurrentUICulture = _culturaOriginal;
    }

    private sealed class ControladorDePrueba : Controller
    {
    }

    [Fact]
    public void Texto_SinLocalizadorDisponible_DevuelveElEspanol()
    {
        // Arrange
        ControladorDePrueba controlador = new();

        // Act
        string texto = controlador.Texto("Perfil actualizado correctamente.");

        // Assert
        texto.Should().Be("Perfil actualizado correctamente.");
    }

    [Fact]
    public void Texto_SinLocalizadorConArgumentos_FormateaElEspanol()
    {
        // Arrange
        ControladorDePrueba controlador = new();

        // Act
        string texto = controlador.Texto("Hay {0} avisos", 4);

        // Assert
        texto.Should().Be("Hay 4 avisos");
    }

    [Fact]
    public void Texto_ConLocalizador_DevuelveElTextoTraducido()
    {
        // Arrange
        Mock<IStringLocalizer<RecursoWeb>> localizador = new();
        localizador.Setup(l => l["Perfil actualizado correctamente.", It.IsAny<object[]>()])
            .Returns(new LocalizedString("Perfil actualizado correctamente.", "Profile updated successfully."));
        ServiceCollection servicios = new();
        servicios.AddSingleton(localizador.Object);
        ControladorDePrueba controlador = new()
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = servicios.BuildServiceProvider() } }
        };

        // Act
        string texto = controlador.Texto("Perfil actualizado correctamente.");

        // Assert
        texto.Should().Be("Profile updated successfully.");
    }

    [Theory]
    [InlineData("es", 1, "uno")]
    [InlineData("es", 3, "varios")]
    [InlineData("en", 1, "uno")]
    [InlineData("pt", 0, "uno")]
    [InlineData("eu", 2, "varios")]
    public void Plural_ElijeLaFormaSegunElIdiomaActivo(string idioma, int cantidad, string esperado)
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo(idioma);
        Mock<IStringLocalizer> localizador = new();
        localizador.Setup(l => l["clave.one", It.IsAny<object[]>()]).Returns(new LocalizedString("clave.one", "uno"));
        localizador.Setup(l => l["clave.other", It.IsAny<object[]>()]).Returns(new LocalizedString("clave.other", "varios"));

        // Act
        string texto = localizador.Object.Plural("clave", cantidad, cantidad).Value;

        // Assert
        texto.Should().Be(esperado);
    }
}
