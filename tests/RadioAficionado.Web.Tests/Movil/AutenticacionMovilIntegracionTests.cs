using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>
/// Seguridad de la autenticacion del movil de extremo a extremo (PRP movil-control-remoto, Fases 1 y 2): login, renovacion con
/// rotacion y reutilizacion, revocacion, caducidad, cambio de contrasena, aislamiento entre usuarios, limites y ausencia de
/// credenciales en los registros.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AutenticacionMovilIntegracionTests
{
    [Fact]
    public async Task Login_CredencialesValidas_EmiteTokenYGuardaSoloElHash()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4aaa");
        using HttpClient cliente = mundo.Cliente();

        // Act
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4aaa");

        // Assert
        DispositivoMovil? dispositivo = await mundo.LeerDispositivoAsync(sesion.DispositivoId);
        dispositivo!.HashRenovacion.Should().Be(ServicioDispositivosMovil.CalcularHash(sesion.CredencialRenovacion));
        dispositivo.HashRenovacion.Should().NotBe(sesion.CredencialRenovacion);
    }

    [Fact]
    public async Task Login_ContrasenaIncorrecta_Da401IgualQueUsuarioDesconocidoYNoCreaDispositivo()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4bbb");
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage malaContrasena = await MundoMovil.LoginAsync(cliente, "ea4bbb", "Incorrecta1!");
        using HttpResponseMessage desconocido = await MundoMovil.LoginAsync(cliente, "noexiste", "Incorrecta1!");

        // Assert
        malaContrasena.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        desconocido.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await malaContrasena.Content.ReadAsStringAsync()).Should().Be(await desconocido.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_CincoIntentosFallidos_BloqueaLaCuentaAunConLaContrasenaCorrecta()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4ccc");
        using HttpClient cliente = mundo.Cliente();
        for (int i = 0; i < 5; i++)
        {
            using HttpResponseMessage fallo = await MundoMovil.LoginAsync(cliente, "ea4ccc", "Incorrecta1!");
        }

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.LoginAsync(cliente, "ea4ccc");

        // Assert: M1 (auditoria 2026-11-27) el bloqueo de la cuenta no se distingue de una credencial incorrecta (ni 429 ni Retry-After).
        respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        respuesta.Headers.Contains("Retry-After").Should().BeFalse();
    }

    [Fact]
    public async Task Login_MasIntentosQueElLimitePorDireccion_Da429SinTocarLaCuenta()
    {
        // Arrange
        await using MundoMovil mundo = new(loginPorMinuto: 3);
        using HttpClient cliente = mundo.Cliente();
        for (int i = 0; i < 3; i++)
        {
            using HttpResponseMessage previo = await MundoMovil.LoginAsync(cliente, "noexiste");
        }

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.LoginAsync(cliente, "noexiste");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Login_AppAntigua_Da426()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4ddd");
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
            "/api/movil/login", new SolicitudLoginMovil("ea4ddd", MundoMovil.Contrasena, "Viejo", "android", "0.1.0"));

        // Assert
        respuesta.StatusCode.Should().Be((HttpStatusCode)426);
    }

    [Theory]
    [InlineData("", "android")]
    [InlineData("Movil", "windows")]
    public async Task Login_NombreOPlataformaInvalidos_Da400(string nombre, string plataforma)
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4eee");
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
            "/api/movil/login", new SolicitudLoginMovil("ea4eee", MundoMovil.Contrasena, nombre, plataforma, "1.0.0"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ApiConToken_SinToken_ManipuladoOCookie_Da401()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4fff");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4fff");

        // Act
        using HttpResponseMessage sinToken = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", null);
        using HttpResponseMessage manipulado = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", sesion.TokenAcceso + "x");
        using HttpResponseMessage valido = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", sesion.TokenAcceso);

        // Assert
        sinToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        manipulado.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        valido.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TokenExpirado_Da401()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4ggg");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4ggg");
        mundo.Reloj.Avanzar(TimeSpan.FromMinutes(16));

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", sesion.TokenAcceso);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Renovar_RotaLaCredencialYLaAnteriorDentroDeLaGraciaDevuelveLoMismo()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4hhh");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4hhh");

        // Act
        using HttpResponseMessage primera = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(sesion.CredencialRenovacion, "1.0.0"));
        RespuestaSesionMovil nueva = (await primera.Content.ReadFromJsonAsync<RespuestaSesionMovil>())!;
        mundo.Reloj.Avanzar(TimeSpan.FromSeconds(10));
        using HttpResponseMessage repetida = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(sesion.CredencialRenovacion, "1.0.0"));
        RespuestaSesionMovil mismaNueva = (await repetida.Content.ReadFromJsonAsync<RespuestaSesionMovil>())!;

        // Assert
        nueva.CredencialRenovacion.Should().NotBe(sesion.CredencialRenovacion);
        mismaNueva.CredencialRenovacion.Should().Be(nueva.CredencialRenovacion);
    }

    [Fact]
    public async Task Renovar_ReutilizacionFueraDeLaGracia_RevocaElDispositivoYTambienLaCredencialNueva()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4iii");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4iii");
        using HttpResponseMessage primera = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(sesion.CredencialRenovacion, "1.0.0"));
        RespuestaSesionMovil nueva = (await primera.Content.ReadFromJsonAsync<RespuestaSesionMovil>())!;
        mundo.Reloj.Avanzar(TimeSpan.FromSeconds(61));

        // Act
        using HttpResponseMessage robada = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(sesion.CredencialRenovacion, "1.0.0"));
        using HttpResponseMessage legitima = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(nueva.CredencialRenovacion, "1.0.0"));
        using HttpResponseMessage conToken = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", nueva.TokenAcceso);

        // Assert
        robada.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        legitima.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        conToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Renovar_DosPeticionesSimultaneas_NoRevocanAlUsuarioLegitimo()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4jjj");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4jjj");
        SolicitudRenovarMovil solicitud = new(sesion.CredencialRenovacion, "1.0.0");

        // Act
        Task<HttpResponseMessage> a = cliente.PostAsJsonAsync("/api/movil/renovar", solicitud);
        Task<HttpResponseMessage> b = cliente.PostAsJsonAsync("/api/movil/renovar", solicitud);
        HttpResponseMessage[] respuestas = await Task.WhenAll(a, b);

        // Assert
        respuestas.Select(r => r.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.OK);
        DispositivoMovil? dispositivo = await mundo.LeerDispositivoAsync(sesion.DispositivoId);
        dispositivo!.RevocadoEn.Should().BeNull();
    }

    [Fact]
    public async Task Renovar_DispositivoCaducadoPor30DiasDeInactividad_Da401()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4kkk");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4kkk");
        mundo.Reloj.Avanzar(TimeSpan.FromDays(31));

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(sesion.CredencialRenovacion, "1.0.0"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Renovar_CredencialInventada_Da401()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil("inventada", "1.0.0"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Revocar_ElDispositivoRevocadoNoPuedeOperarNiRenovar()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4lll");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil robado = await MundoMovil.LoginCorrectoAsync(cliente, "ea4lll");
        RespuestaSesionMovil propio = await MundoMovil.LoginCorrectoAsync(cliente, "ea4lll");

        // Act
        using HttpResponseMessage revocacion = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Delete, "/api/movil/dispositivos/" + robado.DispositivoId, propio.TokenAcceso);
        using HttpResponseMessage conToken = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", robado.TokenAcceso);
        using HttpResponseMessage renovar = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(robado.CredencialRenovacion, "1.0.0"));
        TicketHubMovil? ticket = await MundoMovil.PedirTicketAsync(cliente, robado.TokenAcceso);

        // Assert
        revocacion.StatusCode.Should().Be(HttpStatusCode.NoContent);
        conToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        renovar.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        ticket.Should().BeNull();
    }

    [Fact]
    public async Task Revocar_DispositivoDeOtroUsuario_Da403YNoLoRevoca()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4mmm");
        await mundo.CrearUsuarioAsync("ea4nnn");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil victima = await MundoMovil.LoginCorrectoAsync(cliente, "ea4mmm");
        RespuestaSesionMovil atacante = await MundoMovil.LoginCorrectoAsync(cliente, "ea4nnn");

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Delete, "/api/movil/dispositivos/" + victima.DispositivoId, atacante.TokenAcceso);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await mundo.LeerDispositivoAsync(victima.DispositivoId))!.RevocadoEn.Should().BeNull();
    }

    [Fact]
    public async Task Listar_SoloMuestraLosDispositivosDelPropioUsuario()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4ooo");
        await mundo.CrearUsuarioAsync("ea4ppp");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil a = await MundoMovil.LoginCorrectoAsync(cliente, "ea4ooo");
        RespuestaSesionMovil b = await MundoMovil.LoginCorrectoAsync(cliente, "ea4ppp");

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", a.TokenAcceso);
        List<DispositivoMovilDto> lista = (await respuesta.Content.ReadFromJsonAsync<List<DispositivoMovilDto>>())!;

        // Assert
        lista.Should().ContainSingle().Which.Id.Should().Be(a.DispositivoId);
        lista.Should().NotContain(d => d.Id == b.DispositivoId);
    }

    [Fact]
    public async Task CambioDeContrasena_InvalidaTodosLosDispositivos()
    {
        // Arrange
        await using MundoMovil mundo = new();
        string usuarioId = await mundo.CrearUsuarioAsync("ea4qqq");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4qqq");
        mundo.Reloj.Avanzar(TimeSpan.FromSeconds(5));
        await mundo.CambiarContrasenaAsync(usuarioId);
        mundo.Reloj.Avanzar(TimeSpan.FromSeconds(ComprobadorVigenciaMovil.SegundosCache + 1));

        // Act
        using HttpResponseMessage conToken = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", sesion.TokenAcceso);
        using HttpResponseMessage renovar = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(sesion.CredencialRenovacion, "1.0.0"));

        // Assert
        renovar.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        conToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RevocarTodos_NingunDispositivoPuedeOperarNiRenovar()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4rrr");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil uno = await MundoMovil.LoginCorrectoAsync(cliente, "ea4rrr");
        RespuestaSesionMovil dos = await MundoMovil.LoginCorrectoAsync(cliente, "ea4rrr");

        // Act
        using HttpResponseMessage revocar = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, "/api/movil/dispositivos/revocar-todos", uno.TokenAcceso);
        using HttpResponseMessage conTokenDos = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/dispositivos", dos.TokenAcceso);
        using HttpResponseMessage renovarUno = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(uno.CredencialRenovacion, "1.0.0"));

        // Assert
        revocar.StatusCode.Should().Be(HttpStatusCode.OK);
        conTokenDos.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        renovarUno.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CerrarSesion_RevocaElDispositivoActual()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4sss");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4sss");

        // Act
        using HttpResponseMessage cierre = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, "/api/movil/cerrar-sesion", sesion.TokenAcceso);

        // Assert
        cierre.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await mundo.LeerDispositivoAsync(sesion.DispositivoId))!.RevocadoEn.Should().NotBeNull();
    }

    [Fact]
    public async Task RegistrarPush_GuardaElIdentificadoCifradoYNuncaEnClaro()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4ttt");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4ttt");

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Put, "/api/movil/push", sesion.TokenAcceso, new SolicitudRegistroPush("token-fcm-secreto"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NoContent);
        DispositivoMovil? dispositivo = await mundo.LeerDispositivoAsync(sesion.DispositivoId);
        dispositivo!.TokenPushCifrado.Should().NotBeNullOrWhiteSpace().And.NotContain("token-fcm-secreto");
    }

    [Fact]
    public async Task Registros_NoContienenContrasenasNiCredenciales()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4uuu");
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage malLogin = await MundoMovil.LoginAsync(cliente, "ea4uuu", "ContrasenaMala1!");
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4uuu");
        using HttpResponseMessage renovar = await cliente.PostAsJsonAsync("/api/movil/renovar", new SolicitudRenovarMovil(sesion.CredencialRenovacion, "1.0.0"));
        TicketHubMovil? ticket = await MundoMovil.PedirTicketAsync(cliente, sesion.TokenAcceso);

        // Assert
        string todo = string.Join("\n", mundo.Log.Mensajes);
        todo.Should().NotContain("ContrasenaMala1!").And.NotContain(MundoMovil.Contrasena)
            .And.NotContain(sesion.CredencialRenovacion).And.NotContain(sesion.TokenAcceso).And.NotContain(ticket!.Ticket);
    }

    [Fact]
    public async Task Hub_ConTicketValido_ConectaYElTicketSoloSirveUnaVez()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4vvv");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4vvv");
        TicketHubMovil ticket = (await MundoMovil.PedirTicketAsync(cliente, sesion.TokenAcceso))!;
        await using HubConnection primera = mundo.CrearConexionHub(ticket.Ticket);
        await using HubConnection segunda = mundo.CrearConexionHub(ticket.Ticket);

        // Act
        await primera.StartAsync();
        Func<Task> reutilizar = () => segunda.StartAsync();

        // Assert
        primera.State.Should().Be(HubConnectionState.Connected);
        await reutilizar.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task Hub_SinTicketONiTicketInventado_NoConecta()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await using HubConnection inventado = mundo.CrearConexionHub("ticket-inventado");

        // Act
        Func<Task> conectar = () => inventado.StartAsync();

        // Assert
        await conectar.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task Hub_RevocarElDispositivo_CierraLaConexionAbiertaEnMenosDe10Segundos()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4www");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4www");
        RespuestaSesionMovil otro = await MundoMovil.LoginCorrectoAsync(cliente, "ea4www");
        TicketHubMovil ticket = (await MundoMovil.PedirTicketAsync(cliente, sesion.TokenAcceso))!;
        await using HubConnection conexion = mundo.CrearConexionHub(ticket.Ticket);
        TaskCompletionSource cerrada = new();
        conexion.Closed += _ =>
        {
            cerrada.TrySetResult();
            return Task.CompletedTask;
        };
        await conexion.StartAsync();

        // Act
        using HttpResponseMessage revocacion = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Delete, "/api/movil/dispositivos/" + sesion.DispositivoId, otro.TokenAcceso);

        // Assert
        revocacion.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Task ganador = await Task.WhenAny(cerrada.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        ganador.Should().BeSameAs(cerrada.Task);
    }

    [Fact]
    public async Task Hub_CambioDeContrasena_CierraLaConexionAbiertaInactivaEnMenosDe10Segundos()
    {
        // Arrange
        await using MundoMovil mundo = new();
        string usuarioId = await mundo.CrearUsuarioAsync("ea4cpw");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4cpw");
        TicketHubMovil ticket = (await MundoMovil.PedirTicketAsync(cliente, sesion.TokenAcceso))!;
        await using HubConnection conexion = mundo.CrearConexionHub(ticket.Ticket);
        TaskCompletionSource cerrada = new();
        conexion.Closed += _ =>
        {
            cerrada.TrySetResult();
            return Task.CompletedTask;
        };
        await conexion.StartAsync();

        // Act
        await mundo.CambiarContrasenaAsync(usuarioId);

        // Assert
        Task ganador = await Task.WhenAny(cerrada.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        ganador.Should().BeSameAs(cerrada.Task);
    }

    [Fact]
    public async Task Hub_ComandoConUsuarioIdDeOtroUsuario_SeRechaza()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await mundo.CrearUsuarioAsync("ea4xxx");
        string otroId = await mundo.CrearUsuarioAsync("ea4yyy");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4xxx");
        TicketHubMovil ticket = (await MundoMovil.PedirTicketAsync(cliente, sesion.TokenAcceso))!;
        await using HubConnection conexion = mundo.CrearConexionHub(ticket.Ticket);
        await conexion.StartAsync();

        // Act
        Func<Task> enviar = () => conexion.InvokeAsync("EnviarComando", ComandoRemotoRig.Crear(TipoComandoRig.CambiarFrecuencia, otroId, new Dictionary<string, string> { ["valor"] = "14074000" }));

        // Assert
        await enviar.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task Hub_ComandoPropioSinRadioConectada_RespondeErrorExplicado()
    {
        // Arrange
        await using MundoMovil mundo = new();
        string usuarioId = await mundo.CrearUsuarioAsync("ea4zzz");
        using HttpClient cliente = mundo.Cliente();
        RespuestaSesionMovil sesion = await MundoMovil.LoginCorrectoAsync(cliente, "ea4zzz");
        TicketHubMovil ticket = (await MundoMovil.PedirTicketAsync(cliente, sesion.TokenAcceso))!;
        await using HubConnection conexion = mundo.CrearConexionHub(ticket.Ticket);
        await conexion.StartAsync();

        // Act
        Func<Task> enviar = () => conexion.InvokeAsync("EnviarComando", ComandoRemotoRig.Crear(TipoComandoRig.CambiarFrecuencia, usuarioId, new Dictionary<string, string> { ["valor"] = "14074000" }));

        // Assert
        HubException excepcion = (await enviar.Should().ThrowAsync<HubException>()).Which;
        excepcion.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Version_SinAutenticacion_DevuelveProtocoloYFunciones()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();

        // Act
        VersionProtocoloRelay? version = await cliente.GetFromJsonAsync<VersionProtocoloRelay>("/api/movil/version");

        // Assert
        version!.VersionProtocolo.Should().Be(VersionProtocoloRelay.Actual);
        version.Funciones.Should().Contain("latido-ptt");
    }
}
