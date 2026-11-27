using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Servicios.Admin;
using RadioAficionado.Web.Servicios.Mensajeria;

namespace RadioAficionado.Web.Tests.Admin;

/// <summary>Panel de administracion de la Web con la aplicacion real en memoria.</summary>
[Trait("Category", "Integration")]
public sealed class PanelAdminIntegracionTests
{
    private static Dictionary<string, string> CamposSmtp(string contrasena = "SecretoSMTP-12345") => new()
    {
        ["Host"] = "smtp.ejemplo.org",
        ["Puerto"] = "2525",
        ["Usuario"] = "buzon",
        ["Contrasena"] = contrasena,
        ["Remitente"] = "web@ejemplo.org",
        ["NombreRemitente"] = "Sitio",
        ["UrlBase"] = "https://ham.ejemplo.org",
        ["UsarSsl"] = "true"
    };

    [Theory]
    [InlineData("/Admin")]
    [InlineData("/Admin/Sitio")]
    [InlineData("/Admin/Correo")]
    [InlineData("/Admin/Usuarios")]
    [InlineData("/Admin/Seguridad")]
    public async Task Panel_Anonimo_Recibe404(string ruta)
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync(ruta);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/Admin/Sitio")]
    [InlineData("/Admin/Correo")]
    [InlineData("/Admin/Usuarios")]
    [InlineData("/Admin/Seguridad")]
    public async Task Panel_UsuarioNormal_Recibe404(string ruta)
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("normal1");

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync(ruta);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Correo_Post_UsuarioNormal_Recibe404YNoGuarda()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("normal2");

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsync("/Admin/Correo", new FormUrlEncodedContent(CamposSmtp()));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        File.Exists(Path.Combine(mundo.CarpetaAjustes, AlmacenAjustesCorreo.NombreFichero)).Should().BeFalse();
    }

    [Fact]
    public async Task Panel_UsuarioNormal_NoVeEnlaceDeAdministracion()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("normal3");

        // Act
        string html = await MundoAdmin_Pedir(cliente, "/");

        // Assert
        html.Should().NotContain("/Admin");
    }

    [Fact]
    public async Task Panel_Admin_VeEnlaceYAccedeATodasLasPestanas()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");

        // Act
        string inicio = await MundoAdmin_Pedir(cliente, "/");
        List<HttpStatusCode> estados = new();
        foreach (string ruta in new[] { "/Admin/Sitio", "/Admin/Correo", "/Admin/Usuarios", "/Admin/Seguridad" })
        {
            using HttpResponseMessage respuesta = await cliente.GetAsync(ruta);
            estados.Add(respuesta.StatusCode);
        }

        // Assert
        inicio.Should().Contain("/Admin");
        estados.Should().OnlyContain(e => e == HttpStatusCode.OK);
    }

    [Fact]
    public async Task Panel_AdminIndex_RedirigeAlEstadoDelSitio()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/Admin");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Panel_AccesosDenegados_SeRegistranYSeLimitan()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = mundo.Cliente();
        List<HttpStatusCode> estados = new();

        // Act
        for (int i = 0; i < FiltroAccesoAdmin.MaximoDenegadosPorIp + 2; i++)
        {
            using HttpResponseMessage respuesta = await cliente.GetAsync("/Admin/Usuarios");
            estados.Add(respuesta.StatusCode);
        }

        // Assert
        estados.Take(FiltroAccesoAdmin.MaximoDenegadosPorIp).Should().OnlyContain(e => e == HttpStatusCode.NotFound);
        // M5 (auditoria 2026-11-27): al limitar sigue el 404 uniforme (un 429 delataria que /Admin existe).
        estados.Last().Should().Be(HttpStatusCode.NotFound);
        estados.Should().OnlyContain(e => e == HttpStatusCode.NotFound);
        mundo.Services.GetRequiredService<RegistroPanelAdmin>().Denegados().Should().NotBeEmpty();
    }

    [Fact]
    public async Task Correo_GuardarAjustes_PersisteCifradoYSinContrasenaEnClaro()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");

        // Act
        (HttpStatusCode estado, _, _) = await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", CamposSmtp());
        string fichero = Path.Combine(mundo.CarpetaAjustes, AlmacenAjustesCorreo.NombreFichero);
        string contenido = File.Exists(fichero) ? await File.ReadAllTextAsync(fichero) : string.Empty;

        // Assert
        estado.Should().Be(HttpStatusCode.Redirect);
        contenido.Should().NotBeEmpty();
        contenido.Should().NotContain("SecretoSMTP-12345").And.NotContain("smtp.ejemplo.org").And.NotContain("buzon");
    }

    [Fact]
    public async Task Correo_TrasGuardar_NuncaMuestraLaContrasenaYDiceEstablecida()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", CamposSmtp());

        // Act
        string html = await MundoAdmin_Pedir(cliente, "/Admin/Correo");

        // Assert
        html.Should().NotContain("SecretoSMTP-12345");
        html.Should().Contain("smtp.ejemplo.org");
        html.Should().Contain("Establecida");
    }

    [Fact]
    public async Task Correo_ReemplazarSinContrasena_ConservaLaAnterior()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", CamposSmtp());
        Dictionary<string, string> sinContrasena = CamposSmtp(string.Empty);
        sinContrasena["Host"] = "smtp2.ejemplo.org";

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", sinContrasena);
        OpcionesCorreo efectivas = mundo.Services.GetRequiredService<IProveedorOpcionesCorreo>().Obtener();

        // Assert
        efectivas.Smtp.Host.Should().Be("smtp2.ejemplo.org");
        efectivas.Smtp.Contrasena.Should().Be("SecretoSMTP-12345");
    }

    [Fact]
    public async Task Correo_AjustesNuevos_LosUsaElEnviadorSinReiniciar()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        using (IServiceScope antes = mundo.Services.CreateScope())
        {
            antes.ServiceProvider.GetRequiredService<IOptions<OpcionesCorreo>>().Value.Smtp.EstaConfigurado.Should().BeFalse();
        }

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", CamposSmtp());
        using IServiceScope despues = mundo.Services.CreateScope();
        OpcionesCorreo opciones = despues.ServiceProvider.GetRequiredService<IOptions<OpcionesCorreo>>().Value;
        IEnviadorCorreo enviador = SelectorEnviadorCorreo.Crear(despues.ServiceProvider);

        // Assert
        opciones.Smtp.Host.Should().Be("smtp.ejemplo.org");
        opciones.Smtp.Puerto.Should().Be(2525);
        opciones.UrlBase.Should().Be("https://ham.ejemplo.org");
        enviador.Should().BeOfType<EnviadorCorreoConRegistro>().Which.Interno.Should().BeOfType<EnviadorCorreoSmtp>();
    }

    [Theory]
    [InlineData("Host", "smtp.ejemplo.org\r\nBcc: x@y.z")]
    [InlineData("Host", "")]
    [InlineData("Puerto", "0")]
    [InlineData("Puerto", "70000")]
    [InlineData("Remitente", "no-es-correo")]
    [InlineData("Remitente", "a@ejemplo.org\r\nBcc: b@ejemplo.org")]
    [InlineData("UrlBase", "javascript:alert(1)")]
    public async Task Correo_ValoresInvalidos_NoSeGuardan(string campo, string valor)
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        Dictionary<string, string> campos = CamposSmtp();
        campos[campo] = valor;

        // Act
        (HttpStatusCode estado, string cuerpo, _) = await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", campos);

        // Assert
        estado.Should().Be(HttpStatusCode.OK);
        cuerpo.Should().Contain("is-invalid");
        File.Exists(Path.Combine(mundo.CarpetaAjustes, AlmacenAjustesCorreo.NombreFichero)).Should().BeFalse();
    }

    [Fact]
    public async Task Correo_Post_SinAntiforgery_Devuelve400()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsync("/Admin/Correo", new FormUrlEncodedContent(CamposSmtp()));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CorreoPrueba_ConSmtp_EnviaAlAdminYDiceCorrecto()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", CamposSmtp());

        // Act
        (HttpStatusCode estado, _, _) = await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/CorreoPrueba", new Dictionary<string, string>());
        string resultado = await MundoAdmin_Pedir(cliente, "/Admin/Correo");

        // Assert
        estado.Should().Be(HttpStatusCode.Redirect);
        mundo.Correo.Mensajes.Should().ContainSingle(m => m.Destinatario == "admin@ejemplo.test");
        resultado.Should().Contain("Correo de prueba enviado a admin@ejemplo.test");
    }

    [Fact]
    public async Task CorreoPrueba_SinSmtp_AvisaDeQueSoloSeRegistro()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/CorreoPrueba", new Dictionary<string, string>());
        string resultado = await MundoAdmin_Pedir(cliente, "/Admin/Correo");

        // Assert
        resultado.Should().Contain("No hay SMTP configurado");
    }

    [Fact]
    public async Task CorreoRestablecer_EliminaElFicheroYVuelveALaConfiguracion()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", CamposSmtp());

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/CorreoRestablecer", new Dictionary<string, string>());

        // Assert
        File.Exists(Path.Combine(mundo.CarpetaAjustes, AlmacenAjustesCorreo.NombreFichero)).Should().BeFalse();
        mundo.Services.GetRequiredService<IProveedorOpcionesCorreo>().Obtener().Smtp.EstaConfigurado.Should().BeFalse();
    }

    [Fact]
    public async Task Usuarios_Buscador_FiltraPorIndicativo()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.CrearUsuarioAsync("ea1abc");
        await mundo.CrearUsuarioAsync("ea2xyz");

        // Act
        string html = await MundoAdmin_Pedir(cliente, "/Admin/Usuarios?busqueda=ea1");

        // Assert
        html.Should().Contain("EA1ABC").And.NotContain("EA2XYZ");
    }

    [Fact]
    public async Task Usuarios_NoMuestraHashes()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        UsuarioRadio? usuario = await mundo.LeerUsuarioAsync("admin");

        // Act
        string html = await MundoAdmin_Pedir(cliente, "/Admin/Usuarios");

        // Assert
        html.Should().NotContain(usuario!.PasswordHash!);
        html.Should().NotContain(usuario.SecurityStamp!);
    }

    [Fact]
    public async Task Usuarios_MarcarVerificado_ActualizaElCorreo()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.CrearUsuarioAsync("ea3pru");
        string id = MundoAdmin.IdDeFila(await MundoAdmin_Pedir(cliente, "/Admin/Usuarios"), "EA3PRU");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/VerificarEmail", new Dictionary<string, string> { ["id"] = id });
        UsuarioRadio? usuario = await mundo.LeerUsuarioAsync("ea3pru");

        // Assert
        usuario!.EmailConfirmed.Should().BeTrue();
    }

    [Fact]
    public async Task Usuarios_BloquearYDesbloquear_CambiaLockoutEnd()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.CrearUsuarioAsync("ea4blq");
        string id = MundoAdmin.IdDeFila(await MundoAdmin_Pedir(cliente, "/Admin/Usuarios"), "EA4BLQ");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Bloquear", new Dictionary<string, string> { ["id"] = id });
        UsuarioRadio? bloqueado = await mundo.LeerUsuarioAsync("ea4blq");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Desbloquear", new Dictionary<string, string> { ["id"] = id });
        UsuarioRadio? desbloqueado = await mundo.LeerUsuarioAsync("ea4blq");

        // Assert
        bloqueado!.LockoutEnd.Should().NotBeNull().And.Subject.Should().BeAfter(DateTimeOffset.UtcNow);
        desbloqueado!.LockoutEnd.Should().BeNull();
    }

    [Fact]
    public async Task Usuarios_BloquearseAUnoMismo_Rechaza()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        UsuarioRadio? yo = await mundo.LeerUsuarioAsync("admin");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Bloquear", new Dictionary<string, string> { ["id"] = yo!.Id });
        UsuarioRadio? despues = await mundo.LeerUsuarioAsync("admin");

        // Assert
        despues!.LockoutEnd.Should().BeNull();
    }

    [Fact]
    public async Task Usuarios_EnviarEnlaceDeRestablecimiento_LlegaAlCorreoDelUsuario()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.CrearUsuarioAsync("ea5rst");
        string id = MundoAdmin.IdDeFila(await MundoAdmin_Pedir(cliente, "/Admin/Usuarios"), "EA5RST");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/EnviarRestablecimiento", new Dictionary<string, string> { ["id"] = id });

        // Assert
        MensajeCorreo mensaje = mundo.Correo.Mensajes.Should().ContainSingle(m => m.Destinatario == "ea5rst@ejemplo.test").Subject;
        mensaje.EnlaceSensible.Should().Contain("/Cuenta/RestablecerContrasena");
    }

    [Fact]
    public async Task Usuarios_Eliminar_ConConfirmacionIncorrecta_NoBorra()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        string id = await mundo.CrearUsuarioAsync("ea6del");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/ConfirmarEliminar?id=" + id, "/Admin/Eliminar",
            new Dictionary<string, string> { ["id"] = id, ["confirmacion"] = "OTRO", ["entiendo"] = "true" });

        // Assert
        (await mundo.LeerUsuarioAsync("ea6del")).Should().NotBeNull();
    }

    [Fact]
    public async Task Usuarios_Eliminar_SinCasilla_NoBorra()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        string id = await mundo.CrearUsuarioAsync("ea7del");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/ConfirmarEliminar?id=" + id, "/Admin/Eliminar",
            new Dictionary<string, string> { ["id"] = id, ["confirmacion"] = "EA7DEL" });

        // Assert
        (await mundo.LeerUsuarioAsync("ea7del")).Should().NotBeNull();
    }

    [Fact]
    public async Task Usuarios_Eliminar_ConDobleConfirmacion_Borra()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        string id = await mundo.CrearUsuarioAsync("ea8del");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/ConfirmarEliminar?id=" + id, "/Admin/Eliminar",
            new Dictionary<string, string> { ["id"] = id, ["confirmacion"] = "ea8del", ["entiendo"] = "true" });

        // Assert
        (await mundo.LeerUsuarioAsync("ea8del")).Should().BeNull();
    }

    [Fact]
    public async Task Usuarios_EliminarseAUnoMismo_Rechaza()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        UsuarioRadio? yo = await mundo.LeerUsuarioAsync("admin");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Eliminar",
            new Dictionary<string, string> { ["id"] = yo!.Id, ["confirmacion"] = "ADMIN", ["entiendo"] = "true" });

        // Assert
        (await mundo.LeerUsuarioAsync("admin")).Should().NotBeNull();
    }

    [Fact]
    public async Task Panel_Acciones_QuedanAuditadasEnElLogYEnLaPestanaDeSeguridad()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Correo", "/Admin/Correo", CamposSmtp());

        // Act
        string seguridad = await MundoAdmin_Pedir(cliente, "/Admin/Seguridad");

        // Assert
        IReadOnlyList<EventoPanelAdmin> acciones = mundo.Services.GetRequiredService<RegistroPanelAdmin>().Acciones();
        acciones.Should().Contain(a => a.Actor == "admin" && a.Detalle.Contains("ajustes guardados"));
        acciones.Should().NotContain(a => a.Detalle.Contains("SecretoSMTP-12345"));
        seguridad.Should().Contain("ajustes guardados");
    }

    [Fact]
    public async Task Sitio_MuestraPropietariosEnSoloLecturaYEstadoDelAnillo()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");

        // Act
        string html = await MundoAdmin_Pedir(cliente, "/Admin/Sitio");

        // Assert
        html.Should().Contain("list-group-item").And.Contain("admin");
        html.Should().Contain("Anillo de claves persistente");
    }

    private static async Task<string> MundoAdmin_Pedir(HttpClient cliente, string ruta)
    {
        using HttpResponseMessage respuesta = await cliente.GetAsync(ruta);
        return await respuesta.Content.ReadAsStringAsync();
    }
}
