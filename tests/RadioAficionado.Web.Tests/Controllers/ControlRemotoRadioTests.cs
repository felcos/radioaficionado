using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Controllers;

/// <summary>
/// Pruebas de la pantalla de radio remota de la Web (PRP control-rig-hamlib, Fase 5): requiere sesion, entrega el usuario y no puede aprobar perfiles.
/// </summary>
public sealed class ControlRemotoRadioTests
{
    private readonly RegistroServiciosConectados _registro = new();

    private ControlRemotoController Crear(string usuarioId)
    {
        ControlRemotoController controlador = new(_registro, NullLogger<ControlRemotoController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuarioId) }, "prueba"))
                }
            }
        };
        return controlador;
    }

    [Fact]
    public void Radio_UsuarioAutenticado_DevuelveLaVistaConSuUsuarioId()
    {
        // Act
        IActionResult resultado = Crear("u1").Radio();

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        vista.ViewData["UsuarioId"].Should().Be("u1");
        vista.ViewData["ServicioConectado"].Should().Be(false);
    }

    [Fact]
    public void Radio_ConElServicioConectado_LoIndica()
    {
        // Arrange
        _registro.Registrar("u1", "svc");

        // Act
        ViewResult vista = Crear("u1").Radio().Should().BeOfType<ViewResult>().Subject;

        // Assert
        vista.ViewData["ServicioConectado"].Should().Be(true);
    }

    [Fact]
    public void ElControlador_ExigeSesionIniciada()
    {
        typeof(ControlRemotoController).GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();
    }

    [Fact]
    public void LosHubsDeLaWeb_NoTienenNingunMetodoParaAprobarPerfiles()
    {
        // Act
        IEnumerable<string> metodos = new[] { typeof(HubRelayRig), typeof(HubTunelServicio) }
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Select(m => m.Name);

        // Assert
        metodos.Should().NotContain(n => n.Contains("Aprobar", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ElHubDelNavegador_ExigeAutenticacion()
    {
        typeof(HubRelayRig).GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();
    }

    [Fact]
    public void LaPantallaDeRadioDeLaWeb_CargaLosTextosElControlYLaInterfaz()
    {
        // Arrange
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
        {
            directorio = directorio.Parent;
        }

        string vista = File.ReadAllText(Path.Combine(directorio!.FullName, "src", "RadioAficionado.Web", "Views", "ControlRemoto", "Radio.cshtml"));

        // Assert
        vista.Should().Contain("radioTextos.js").And.Contain("radioConfigUi.js").And.Contain("controlRadio.js").And.Contain("rig-raiz");
        vista.Should().NotContain("innerHTML");
    }
}
