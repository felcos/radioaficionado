using System.Net;
using System.Web;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Servicios.Mensajeria;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>
/// Cambio de contrasena, verificacion de correo y restablecimiento con la aplicacion real en memoria.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CuentaSeguridadIntegracionTests
{
    private const string NuevaContrasena = "Nueva9Clave!xyz";

    private static string TokenDe(MensajeCorreo mensaje)
    {
        return HttpUtility.ParseQueryString(new Uri(mensaje.EnlaceSensible!).Query)["token"]!;
    }

    [Fact]
    public async Task MiCuenta_SinSesion_RedirigeAlLogin()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/Cuenta/MiCuenta");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task MiCuenta_UsuarioNoVerificado_MuestraEstadoNoVerificado()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1aaa");
        using HttpClient cliente = mundo.ClienteConCookies();
        (await MundoCuenta.IniciarSesionAsync(cliente, "ea1aaa@ejemplo.test")).Should().BeTrue();

        // Act
        string html = await MundoCuenta.PedirAsync(cliente, "/Cuenta/MiCuenta");

        // Assert
        html.Should().Contain("data-estado-correo=\"no-verificado\"");
    }

    [Fact]
    public async Task Verificacion_FlujoCompleto_MarcaVerificadoYElEnlaceSoloSirveUnaVez()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1bbb");
        using HttpClient cliente = mundo.ClienteConCookies();
        await MundoCuenta.IniciarSesionAsync(cliente, "ea1bbb@ejemplo.test");

        // Act
        (HttpStatusCode envio, _, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/MiCuenta", "/Cuenta/EnviarVerificacion", new Dictionary<string, string>());
        MensajeCorreo mensaje = mundo.Correo.Mensajes.Single();
        string ruta = MundoCuenta.RutaDelEnlace(mensaje);
        string pagina = await MundoCuenta.PedirAsync(cliente, ruta);
        string usuarioId = HttpUtility.ParseQueryString(new Uri(mensaje.EnlaceSensible!).Query)["usuarioId"]!;
        Dictionary<string, string> campos = new() { ["UsuarioId"] = usuarioId, ["Token"] = TokenDe(mensaje) };
        (_, string primera, _) = await MundoCuenta.EnviarFormularioAsync(cliente, ruta, "/Cuenta/ConfirmarEmail", campos);
        (_, string segunda, _) = await MundoCuenta.EnviarFormularioAsync(cliente, ruta, "/Cuenta/ConfirmarEmail", campos);
        UsuarioRadio? usuario = await mundo.LeerUsuarioAsync("ea1bbb");

        // Assert
        envio.Should().Be(HttpStatusCode.Redirect);
        pagina.Should().NotContain("verificado.", "el GET del enlace solo muestra el boton y no consume el token");
        usuario!.EmailConfirmed.Should().BeTrue();
        primera.Should().Contain("alert-success");
        segunda.Should().Contain("alert-danger");
    }

    [Fact]
    public async Task OlvideContrasena_CorreoInexistente_DaLaMismaRespuestaYNoEnvia()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1ccc");
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        (_, string inexistente, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena",
            new Dictionary<string, string> { ["Email"] = "nadie@ejemplo.test" });
        (_, string existente, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena",
            new Dictionary<string, string> { ["Email"] = "ea1ccc@ejemplo.test" });

        // Assert
        StripToken(inexistente).Should().Be(StripToken(existente));
        mundo.Correo.Mensajes.Should().ContainSingle().Which.Destinatario.Should().Be("ea1ccc@ejemplo.test");
    }

    [Fact]
    public async Task Restablecer_FlujoCompleto_CambiaContrasenaYElEnlaceSoloSirveUnaVez()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1ddd");
        using HttpClient cliente = mundo.ClienteConCookies();
        (_, string cuerpoSolicitud, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena",
            new Dictionary<string, string> { ["Email"] = "ea1ddd@ejemplo.test" });
        MensajeCorreo mensaje = mundo.Correo.Mensajes.Single();
        string ruta = MundoCuenta.RutaDelEnlace(mensaje);
        string usuarioId = HttpUtility.ParseQueryString(new Uri(mensaje.EnlaceSensible!).Query)["usuarioId"]!;
        Dictionary<string, string> campos = new()
        {
            ["UsuarioId"] = usuarioId,
            ["Token"] = TokenDe(mensaje),
            ["ContrasenaNueva"] = NuevaContrasena,
            ["ConfirmarContrasenaNueva"] = NuevaContrasena
        };

        // Act
        (_, string primera, _) = await MundoCuenta.EnviarFormularioAsync(cliente, ruta, "/Cuenta/RestablecerContrasena", campos);
        (_, string segunda, _) = await MundoCuenta.EnviarFormularioAsync(cliente, ruta, "/Cuenta/RestablecerContrasena", campos);
        using HttpClient otro = mundo.ClienteConCookies();
        bool conNueva = await MundoCuenta.IniciarSesionAsync(otro, "ea1ddd@ejemplo.test", NuevaContrasena);
        using HttpClient tercero = mundo.ClienteConCookies();
        bool conVieja = await MundoCuenta.IniciarSesionAsync(tercero, "ea1ddd@ejemplo.test");

        // Assert
        cuerpoSolicitud.Should().NotContain(TokenDe(mensaje), "el token nunca viaja en una respuesta HTTP");
        primera.Should().Contain("alert-success");
        segunda.Should().Contain("alert-danger");
        conNueva.Should().BeTrue();
        conVieja.Should().BeFalse();
    }

    [Fact]
    public async Task Restablecer_ContrasenaQueNoCumplePolitica_NoCambiaNada()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1eee");
        using HttpClient cliente = mundo.ClienteConCookies();
        await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena",
            new Dictionary<string, string> { ["Email"] = "ea1eee@ejemplo.test" });
        MensajeCorreo mensaje = mundo.Correo.Mensajes.Single();
        Dictionary<string, string> campos = new()
        {
            ["UsuarioId"] = HttpUtility.ParseQueryString(new Uri(mensaje.EnlaceSensible!).Query)["usuarioId"]!,
            ["Token"] = TokenDe(mensaje),
            ["ContrasenaNueva"] = "aaaaaaaaaa",
            ["ConfirmarContrasenaNueva"] = "aaaaaaaaaa"
        };

        // Act
        (_, string cuerpo, _) = await MundoCuenta.EnviarFormularioAsync(cliente, MundoCuenta.RutaDelEnlace(mensaje), "/Cuenta/RestablecerContrasena", campos);
        using HttpClient otro = mundo.ClienteConCookies();
        bool conVieja = await MundoCuenta.IniciarSesionAsync(otro, "ea1eee@ejemplo.test");

        // Assert
        cuerpo.Should().Contain("alert-danger");
        conVieja.Should().BeTrue();
    }

    [Fact]
    public async Task OlvideContrasena_MasEnviosQueElLimite_NoEnviaMasPeroResponde()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1fff");
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        for (int i = 0; i < 6; i++)
        {
            (HttpStatusCode estado, _, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena",
                new Dictionary<string, string> { ["Email"] = "ea1fff@ejemplo.test" });
            estado.Should().Be(HttpStatusCode.OK);
        }

        // Assert
        mundo.Correo.Mensajes.Should().HaveCount(3);
    }

    [Fact]
    public async Task CambiarContrasena_ActualIncorrecta_NoCambia()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1ggg");
        using HttpClient cliente = mundo.ClienteConCookies();
        await MundoCuenta.IniciarSesionAsync(cliente, "ea1ggg@ejemplo.test");

        // Act
        (_, string cuerpo, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/CambiarContrasena", "/Cuenta/CambiarContrasena",
            new Dictionary<string, string> { ["ContrasenaActual"] = "Incorrecta1!", ["ContrasenaNueva"] = NuevaContrasena, ["ConfirmarContrasenaNueva"] = NuevaContrasena });
        using HttpClient otro = mundo.ClienteConCookies();
        bool conVieja = await MundoCuenta.IniciarSesionAsync(otro, "ea1ggg@ejemplo.test");

        // Assert
        cuerpo.Should().Contain("alert-danger");
        conVieja.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarContrasena_Correcta_CambiaYMantieneLaSesionActual()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1hhh");
        using HttpClient cliente = mundo.ClienteConCookies();
        await MundoCuenta.IniciarSesionAsync(cliente, "ea1hhh@ejemplo.test");

        // Act
        (HttpStatusCode estado, _, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/CambiarContrasena", "/Cuenta/CambiarContrasena",
            new Dictionary<string, string> { ["ContrasenaActual"] = MundoCuenta.Contrasena, ["ContrasenaNueva"] = NuevaContrasena, ["ConfirmarContrasenaNueva"] = NuevaContrasena });
        using HttpResponseMessage miCuenta = await cliente.GetAsync("/Cuenta/MiCuenta");
        using HttpClient otro = mundo.ClienteConCookies();
        bool conNueva = await MundoCuenta.IniciarSesionAsync(otro, "ea1hhh@ejemplo.test", NuevaContrasena);

        // Assert
        estado.Should().Be(HttpStatusCode.Redirect);
        miCuenta.StatusCode.Should().Be(HttpStatusCode.OK, "la sesion actual se renueva con el sello nuevo");
        conNueva.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarContrasena_SinAntiforgery_Rechaza()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1iii");
        using HttpClient cliente = mundo.ClienteConCookies();
        await MundoCuenta.IniciarSesionAsync(cliente, "ea1iii@ejemplo.test");

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsync("/Cuenta/CambiarContrasena", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ContrasenaActual"] = MundoCuenta.Contrasena,
            ["ContrasenaNueva"] = NuevaContrasena,
            ["ConfirmarContrasenaNueva"] = NuevaContrasena
        }));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Registrar_EnviaVerificacionSinExigirlaParaEntrar()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        (HttpStatusCode estado, _, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/Registrar", "/Cuenta/Registrar", new Dictionary<string, string>
        {
            ["Indicativo"] = "EA1JJJ",
            ["Nombre"] = "Prueba",
            ["Email"] = "ea1jjj@ejemplo.test",
            ["Contrasena"] = MundoCuenta.Contrasena,
            ["ConfirmarContrasena"] = MundoCuenta.Contrasena
        });
        UsuarioRadio? usuario = await mundo.LeerUsuarioAsync("EA1JJJ");

        // Assert
        estado.Should().Be(HttpStatusCode.Redirect);
        usuario.Should().NotBeNull();
        usuario!.EmailConfirmed.Should().BeFalse();
        mundo.Correo.Mensajes.Should().ContainSingle().Which.Destinatario.Should().Be("ea1jjj@ejemplo.test");
    }

    private static string StripToken(string html)
    {
        return System.Text.RegularExpressions.Regex.Replace(html, "__RequestVerificationToken\" type=\"hidden\" value=\"[^\"]+\"|value=\"[^\"]{40,}\"|nonce=\"[^\"]+\"", "T");
    }
}
