using System.Net;
using System.Reflection;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using RadioAficionado.Compartido.Seguridad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Api;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Tests.Admin;
using RadioAficionado.Web.Tests.Idiomas;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>
/// Regresion de la revision de codigo y seguridad 2026-11-27: H2 (ADIF), H3 (datos reales sin sesion), H4 (bloqueo corta todo), M1 (enumeracion),
/// M4 (CSP) y L3 (Html.Raw en script).
/// </summary>
public sealed class RevisionAuditoria20261127Tests
{
    // ------------------------------------------------------------------ H2

    [Theory]
    [InlineData(nameof(AdifApiController.Importar))]
    [InlineData(nameof(AdifApiController.Exportar))]
    public void AdifApi_ImportarYExportar_ExigenLaPoliticaDePropietario(string accion)
    {
        // Act
        MethodInfo metodo = typeof(AdifApiController).GetMethod(accion)!;
        IEnumerable<string?> politicas = metodo.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy);

        // Assert
        politicas.Should().Contain(PoliticasWeb.PropietarioDelSitio);
        metodo.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
    }

    [Fact]
    public async Task AdifApi_Exportar_NoIncluyeLasNotasDeLosContactos()
    {
        // Arrange
        Mock<IRepositorioQso> repositorio = new();
        Qso qso = Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("W1AW"), DateTimeOffset.UtcNow.AddHours(-1),
            Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10", potencia: 100, notas: "nota privada de tercero");
        repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { qso });
        AdifApiController controlador = new(repositorio.Object, new Mock<IUnidadDeTrabajo>().Object, new Mock<ILogger<AdifApiController>>().Object);

        // Act
        IActionResult resultado = await controlador.Exportar(CancellationToken.None);

        // Assert
        FileContentResult archivo = resultado.Should().BeOfType<FileContentResult>().Subject;
        string adif = Encoding.UTF8.GetString(archivo.FileContents);
        adif.Should().Contain("W1AW").And.NotContain("nota privada");
    }

    // ------------------------------------------------------------------ H3

    [Theory]
    [InlineData(nameof(QsoApiController.ObtenerTodos))]
    [InlineData(nameof(QsoApiController.ObtenerPorId))]
    public void QsoApi_LecturasDelLogGlobal_YaNoSonAnonimas(string accion)
    {
        // Act
        MethodInfo metodo = typeof(QsoApiController).GetMethod(accion)!;

        // Assert
        metodo.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
        metodo.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).Should().Contain(PoliticasWeb.PropietarioDelSitio);
    }

    [Fact]
    public void LogbookYEstadisticas_SinServicioDeDatos_FallanCerrado()
    {
        // Act
        Action logbook = () => _ = new LogbookController(new Mock<IRepositorioQso>().Object, new Mock<ILogger<LogbookController>>().Object, null!);
        Action estadisticas = () => _ = new EstadisticasController(new Mock<IRepositorioQso>().Object, new Mock<ILogger<EstadisticasController>>().Object, null!);

        // Assert
        logbook.Should().Throw<ArgumentNullException>();
        estadisticas.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Logbook_Anonimo_NuncaLeeElRepositorioDelLogReal()
    {
        // Arrange
        Mock<IRepositorioQso> repositorio = new(MockBehavior.Strict);
        Mock<IServicioDatosWeb> datos = new();
        datos.Setup(d => d.ObtenerQsosAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Demo, Array.Empty<Qso>(), "EA0DEMO"));
        LogbookController controlador = new(repositorio.Object, new Mock<ILogger<LogbookController>>().Object, datos.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() }
        };

        // Act
        IActionResult indice = await controlador.Index(ct: CancellationToken.None);
        IActionResult mapa = await controlador.MapaDatos(CancellationToken.None);
        IActionResult detalle = await controlador.Detalle(Guid.NewGuid(), CancellationToken.None);

        // Assert: el repositorio es estricto (cualquier llamada habria lanzado) y la lectura salio del servicio de datos.
        indice.Should().BeOfType<ViewResult>();
        mapa.Should().BeOfType<JsonResult>();
        detalle.Should().BeOfType<NotFoundResult>();
    }

    // ------------------------------------------------------------------ H4

    [Fact]
    public async Task ClaveDeApi_DeUsuarioBloqueado_SeRechaza()
    {
        // Arrange
        using MundoAdmin mundo = new();
        string id = await mundo.CrearUsuarioAsync("ea1bloq");
        using IServiceScope ambito = mundo.Services.CreateScope();
        IServicioApiKeys claves = ambito.ServiceProvider.GetRequiredService<IServicioApiKeys>();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        (string clave, _) = await claves.GenerarClaveAsync(id, "casa");
        ClaveApi? antes = await claves.ValidarClaveAsync(clave);

        // Act
        UsuarioRadio usuario = (await usuarios.FindByIdAsync(id))!;
        await usuarios.SetLockoutEnabledAsync(usuario, true);
        await usuarios.SetLockoutEndDateAsync(usuario, DateTimeOffset.MaxValue);
        ClaveApi? despues = await claves.ValidarClaveAsync(clave);

        // Assert
        antes.Should().NotBeNull();
        despues.Should().BeNull();
    }

    [Fact]
    public void CookieDeSesion_SeRevalidaCadaMinutoComoMaximo()
    {
        // Arrange
        using MundoAdmin mundo = new();

        // Act
        SecurityStampValidatorOptions opciones = mundo.Services.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;

        // Assert
        opciones.ValidationInterval.Should().BeLessThanOrEqualTo(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void RegistroConexionesHub_Cortar_AbortaTodasLasConexionesDelUsuarioYSoloLasSuyas()
    {
        // Arrange
        RegistroConexionesHub registro = new();
        Mock<HubCallerContext> a = ContextoHub("c1");
        Mock<HubCallerContext> b = ContextoHub("c2");
        Mock<HubCallerContext> ajena = ContextoHub("c3");
        registro.Registrar("u1", a.Object);
        registro.Registrar("u1", b.Object);
        registro.Registrar("u2", ajena.Object);

        // Act
        int cortadas = registro.Cortar("u1");

        // Assert
        cortadas.Should().Be(2);
        a.Verify(c => c.Abort(), Times.Once);
        b.Verify(c => c.Abort(), Times.Once);
        ajena.Verify(c => c.Abort(), Times.Never);
        registro.Contar("u1").Should().Be(0);
    }

    [Fact]
    public async Task Panel_Bloquear_CortaLasConexionesDeHubDelUsuario()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        string id = await mundo.CrearUsuarioAsync("ea1hub");
        Mock<HubCallerContext> conexion = ContextoHub("c-hub");
        mundo.Services.GetRequiredService<RegistroConexionesHub>().Registrar(id, conexion.Object);

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Bloquear", new Dictionary<string, string> { ["id"] = id });

        // Assert
        conexion.Verify(c => c.Abort(), Times.Once);
    }

    private static Mock<HubCallerContext> ContextoHub(string idConexion)
    {
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.ConnectionId).Returns(idConexion);
        return contexto;
    }

    // ------------------------------------------------------------------ M1

    [Fact]
    public async Task Registrar_CorreoOIndicativoDuplicado_DanElMismoMensajeSinRevelarCualExiste()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1dupl");
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        (_, string porCorreo, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/Registrar", "/Cuenta/Registrar", CamposRegistro("ea9otro", "ea1dupl@ejemplo.test"));
        (_, string porIndicativo, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/Registrar", "/Cuenta/Registrar", CamposRegistro("ea1dupl", "otro@ejemplo.test"));

        // Assert
        foreach (string cuerpo in new[] { porCorreo, porIndicativo })
        {
            cuerpo.Should().Contain("No se pudo crear la cuenta con esos datos");
            cuerpo.Should().NotContain("Ya existe un usuario");
        }
    }

    [Fact]
    public async Task Login_CuentaBloqueada_NoSeDistingueDeUnaContrasenaIncorrecta()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1lock");
        using HttpClient cliente = mundo.ClienteConCookies();
        for (int i = 0; i < 5; i++)
        {
            await MundoCuenta.IniciarSesionAsync(cliente, "ea1lock@ejemplo.test", "Incorrecta1!");
        }

        // Act
        (HttpStatusCode estado, string cuerpo, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/IniciarSesion", "/Cuenta/IniciarSesion",
            new Dictionary<string, string> { ["Email"] = "ea1lock@ejemplo.test", ["Contrasena"] = MundoCuenta.Contrasena });

        // Assert
        estado.Should().Be(HttpStatusCode.OK);
        cuerpo.Should().NotContain("bloqueada");
    }

    private static Dictionary<string, string> CamposRegistro(string indicativo, string correo) => new()
    {
        ["Indicativo"] = indicativo,
        ["Nombre"] = "Prueba",
        ["Email"] = correo,
        ["Contrasena"] = MundoCuenta.Contrasena,
        ["ConfirmarContrasena"] = MundoCuenta.Contrasena
    };

    // ------------------------------------------------------------------ M4, L3

    [Fact]
    public void Csp_ConnectSrc_NoAbreWsNiWssAHostsArbitrarios()
    {
        // Act
        string csp = PoliticaCabecerasSeguridad.ConstruirCsp("abc123");

        // Assert
        csp.Should().Contain("connect-src 'self';");
        csp.Should().NotContain(" ws:").And.NotContain(" wss:");
    }

    [Fact]
    public void VistaPerfilOperador_NoVuelcaElIndicativoConHtmlRawEnElScript()
    {
        // Act
        string vista = File.ReadAllText(RutasRepositorio.De("src", "RadioAficionado.Web", "Views", "Operadores", "Perfil.cshtml"));

        // Assert
        vista.Should().NotContain("Html.Raw(Model.Indicativo)");
        vista.Should().Contain("Json.Serialize(Model.Indicativo)");
    }
}
