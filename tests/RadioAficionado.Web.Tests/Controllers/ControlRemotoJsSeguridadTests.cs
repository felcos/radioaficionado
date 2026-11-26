using System.Text.RegularExpressions;
using FluentAssertions;

namespace RadioAficionado.Web.Tests.Controllers;

/// <summary>
/// Guardia de seguridad (XSS) para los scripts de radio de la Web: ningun texto que pueda venir del equipo de casa o del usuario
/// (errores, nombres de perfil, cuerpos de respuesta) se inserta como HTML.
/// </summary>
public sealed class ControlRemotoJsSeguridadTests
{
    private static string LeerScript(string nombre)
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
        {
            directorio = directorio.Parent;
        }

        return File.ReadAllText(Path.Combine(directorio!.FullName, "src", "RadioAficionado.Web", "wwwroot", "js", nombre));
    }

    [Theory]
    [InlineData("controlRemoto.js")]
    [InlineData("radioConfigUi.js")]
    [InlineData("controlRadio.js")]
    [InlineData("radioTextos.js")]
    public void ScriptsDeRadio_NoAsignanHtmlConContenidoDinamico(string script)
    {
        // Arrange
        string codigo = LeerScript(script);

        // Act: cualquier asignacion a innerHTML/outerHTML/insertAdjacentHTML que no sea vaciar con una cadena vacia
        MatchCollection peligrosas = Regex.Matches(codigo, @"(\.innerHTML\s*=\s*(?!''|"")|\.outerHTML\s*=|insertAdjacentHTML\s*\(|document\.write\s*\()");

        // Assert
        peligrosas.Should().BeEmpty($"{script} no debe construir HTML con texto dinamico");
    }

    [Fact]
    public void ControlRemoto_ElLogDeComandosInsertaElMensajeComoTexto()
    {
        // Arrange
        string codigo = LeerScript("controlRemoto.js");

        // Assert
        codigo.Should().Contain("createTextNode");
        codigo.Should().NotContain("log-timestamp\">[");
    }
}
