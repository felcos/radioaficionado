using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Controllers;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>Pagina web "Mis dispositivos moviles": solo opera con el usuario autenticado, exige antifalsificacion y requiere sesion.</summary>
public sealed class DispositivosMovilControllerTests
{
    private static DispositivosMovilController Crear(Mock<IServicioDispositivosMovil> servicio, string usuario)
    {
        DispositivosMovilController controlador = new(servicio.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuario) }, "cookie")) }
            }
        };
        controlador.TempData = new TempDataDictionary(controlador.HttpContext, Mock.Of<ITempDataProvider>());
        return controlador;
    }

    [Fact]
    public async Task Index_ListaSoloLosDispositivosDelUsuarioAutenticado()
    {
        // Arrange
        Mock<IServicioDispositivosMovil> servicio = new();
        servicio.Setup(s => s.ListarAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync(new List<DispositivoMovil> { new() { Nombre = "A" } });
        DispositivosMovilController controlador = Crear(servicio, "u1");

        // Act
        IActionResult resultado = await controlador.Index(CancellationToken.None);

        // Assert
        ((IReadOnlyList<DispositivoMovil>)((ViewResult)resultado).Model!).Should().ContainSingle();
        servicio.Verify(s => s.ListarAsync("u2", It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Revocar_DispositivoAjeno_SeRechazaYSeInformaSinRevelarNada()
    {
        // Arrange
        Mock<IServicioDispositivosMovil> servicio = new();
        Guid id = Guid.NewGuid();
        servicio.Setup(s => s.RevocarAsync("u1", id, It.IsAny<CancellationToken>())).ReturnsAsync((bool?)null);
        DispositivosMovilController controlador = Crear(servicio, "u1");

        // Act
        await controlador.Revocar(id, CancellationToken.None);

        // Assert
        controlador.TempData["Resultado"].Should().Be("ajeno");
    }

    [Fact]
    public async Task RevocarTodos_RevocaLosDelUsuarioAutenticado()
    {
        // Arrange
        Mock<IServicioDispositivosMovil> servicio = new();
        servicio.Setup(s => s.RevocarTodosAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync(new List<Guid>());
        DispositivosMovilController controlador = Crear(servicio, "u1");

        // Act
        await controlador.RevocarTodos(CancellationToken.None);

        // Assert
        servicio.Verify(s => s.RevocarTodosAsync("u1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(nameof(DispositivosMovilController.Revocar))]
    [InlineData(nameof(DispositivosMovilController.RevocarTodos))]
    [InlineData(nameof(DispositivosMovilController.Confirmar))]
    public void Acciones_ExigenTokenAntifalsificacion(string accion)
    {
        // Act
        object[] atributos = typeof(DispositivosMovilController).GetMethod(accion)!.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), false);

        // Assert
        atributos.Should().NotBeEmpty();
    }

    [Fact]
    public void Controlador_RequiereSesion()
    {
        // Act
        object[] atributos = typeof(DispositivosMovilController).GetCustomAttributes(typeof(AuthorizeAttribute), false);

        // Assert
        atributos.Should().NotBeEmpty();
    }
}
