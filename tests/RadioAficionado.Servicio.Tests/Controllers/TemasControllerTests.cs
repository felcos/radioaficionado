using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Tests del controlador que sirve la hoja de estilo de temas y ra-temas.js generados desde el catalogo.
/// </summary>
[Collection("RegistroTemasPropios")]
public sealed class TemasControllerTests
{
    private static TemasController Crear(string? ifNoneMatch = null)
    {
        DefaultHttpContext contexto = new();
        if (ifNoneMatch is not null)
        {
            contexto.Request.Headers.IfNoneMatch = ifNoneMatch;
        }

        return new TemasController { ControllerContext = new ControllerContext { HttpContext = contexto } };
    }

    [Fact]
    public void HojaDeEstilo_PrimeraPeticion_DevuelveCssConLosOchoTemas()
    {
        // Arrange
        TemasController controlador = Crear();

        // Act
        IActionResult resultado = controlador.HojaDeEstilo();

        // Assert
        ContentResult contenido = resultado.Should().BeOfType<ContentResult>().Subject;
        contenido.ContentType.Should().StartWith("text/css");
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            contenido.Content.Should().Contain($":root[data-tema=\"{tema.Id}\"]");
        }

        controlador.Response.Headers.ETag.ToString().Should().Contain(ExportadorTemaCss.VersionDelCatalogo);
    }

    [Fact]
    public void HojaDeEstilo_ConEtagVigente_Devuelve304()
    {
        // Arrange
        TemasController controlador = Crear($"\"{ExportadorTemaCss.VersionDelCatalogo}\"");

        // Act
        IActionResult resultado = controlador.HojaDeEstilo();

        // Assert
        resultado.Should().BeOfType<StatusCodeResult>().Which.StatusCode.Should().Be(StatusCodes.Status304NotModified);
    }

    [Fact]
    public void ScriptTemas_PrimeraPeticion_DevuelveElScriptDeTemas()
    {
        // Arrange
        TemasController controlador = Crear();

        // Act
        IActionResult resultado = controlador.ScriptTemas();

        // Assert
        ContentResult contenido = resultado.Should().BeOfType<ContentResult>().Subject;
        contenido.ContentType.Should().StartWith("text/javascript");
        contenido.Content.Should().Contain("const RaTemas = (function");
    }
}
