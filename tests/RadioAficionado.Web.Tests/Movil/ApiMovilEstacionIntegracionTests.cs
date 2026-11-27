using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>
/// API REST de la estacion compartida para el movil (<c>api/movil/estacion/*</c>) de extremo a extremo con la Web real en memoria:
/// autenticacion Bearer, union con invitacion, roles y permisos, aislamiento y turno.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ApiMovilEstacionIntegracionTests
{
    private static async Task<(string PropietarioId, string Codigo)> PrepararEstacionAsync(MundoMovil mundo, string nombrePropietario, RolEstacion rol, int usos = 1)
    {
        string propietarioId = await mundo.CrearUsuarioAsync(nombrePropietario);
        using IServiceScope ambito = mundo.Services.CreateScope();
        ServicioEstacionCompartida servicio = ambito.ServiceProvider.GetRequiredService<ServicioEstacionCompartida>();
        (await servicio.HabilitarAsync(propietarioId, true, AvisosLegales.VersionActual)).Exito.Should().BeTrue();
        // Sin modo estricto el miembro queda activo al unirse (en estricto quedaria Pendiente hasta que el propietario lo apruebe en casa).
        (await servicio.EstablecerModoEstrictoAsync(propietarioId, false, true)).Exito.Should().BeTrue();
        ResultadoEstacion<InvitacionCreada> invitacion = await servicio.CrearInvitacionAsync(propietarioId, new SolicitudInvitacion(rol, Usos: usos));
        invitacion.Exito.Should().BeTrue();
        return (propietarioId, invitacion.Valor!.Codigo);
    }

    private static async Task<string> TokenAsync(MundoMovil mundo, HttpClient cliente, string usuario)
    {
        await mundo.CrearUsuarioAsync(usuario);
        return (await MundoMovil.LoginCorrectoAsync(cliente, usuario)).TokenAcceso;
    }

    private static Task<HttpResponseMessage> UnirseAsync(HttpClient cliente, string token, string codigo, bool aceptaAviso = true)
        => MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, "/api/movil/estacion/unirse", token, new SolicitudUnirseEstacionMovil(codigo, aceptaAviso, aceptaAviso, "ES", "Avanzado"));

    [Theory]
    [InlineData("GET", "/api/movil/estacion/mis")]
    [InlineData("POST", "/api/movil/estacion/unirse")]
    [InlineData("GET", "/api/movil/estacion/abc/estado")]
    [InlineData("POST", "/api/movil/estacion/abc/turno/pedir")]
    [InlineData("POST", "/api/movil/estacion/abc/turno/liberar")]
    [InlineData("POST", "/api/movil/emergencias/mensajes")]
    [InlineData("GET", "/api/movil/servicios/indicativo/EA4ABC")]
    public async Task Endpoints_SinToken_Dan401(string metodo, string ruta)
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, new HttpMethod(metodo), ruta, null, metodo == "POST" ? new { } : null);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Unirse_InvitacionValida_ConcedeElRolYApareceEnMis()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (string propietarioId, string codigo) = await PrepararEstacionAsync(mundo, "ea4dueno", RolEstacion.Invitado);
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4miembro");

        // Act
        using HttpResponseMessage unirse = await UnirseAsync(cliente, token, codigo);
        using HttpResponseMessage mis = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/estacion/mis", token);

        // Assert
        unirse.StatusCode.Should().Be(HttpStatusCode.OK);
        ResultadoUnirseEstacionMovil resultado = (await unirse.Content.ReadFromJsonAsync<ResultadoUnirseEstacionMovil>())!;
        resultado.PropietarioId.Should().Be(propietarioId);
        resultado.Rol.Should().Be("Invitado");
        EstacionMiembroMovilDto[] lista = (await mis.Content.ReadFromJsonAsync<EstacionMiembroMovilDto[]>())!;
        lista.Should().ContainSingle();
        lista[0].IndicativoPropietario.Should().Be("EA4DUENO");
        lista[0].AvisoLegalVigente.Should().BeTrue();
        lista[0].Permisos.Should().Contain("Transmitir");
        lista[0].Disponible.Should().BeFalse("la estacion de casa no esta conectada");
    }

    [Fact]
    public async Task Unirse_SinAceptarElAvisoLegal_Da400ConCodigoEstable()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (_, string codigo) = await PrepararEstacionAsync(mundo, "ea4due2", RolEstacion.Invitado);
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4miem2");

        // Act
        using HttpResponseMessage respuesta = await UnirseAsync(cliente, token, codigo, aceptaAviso: false);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await respuesta.Content.ReadFromJsonAsync<ErrorApiMovil>())!.Codigo.Should().Be("aviso_legal_obligatorio");
    }

    [Fact]
    public async Task Unirse_CodigoInexistenteOMalFormado_Da404ConCodigoY400()
    {
        // Arrange
        await using MundoMovil mundo = new();
        await PrepararEstacionAsync(mundo, "ea4due3", RolEstacion.Invitado);
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4miem3");

        // Act
        using HttpResponseMessage inexistente = await UnirseAsync(cliente, token, "CodigoQueNoExiste123456");
        using HttpResponseMessage malFormado = await UnirseAsync(cliente, token, "x y");

        // Assert
        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await inexistente.Content.ReadFromJsonAsync<ErrorApiMovil>())!.Codigo.Should().Be("no_encontrado");
        malFormado.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unirse_InvitacionAgotada_Da410()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (_, string codigo) = await PrepararEstacionAsync(mundo, "ea4due4", RolEstacion.Invitado, usos: 1);
        using HttpClient cliente = mundo.Cliente();
        string tokenA = await TokenAsync(mundo, cliente, "ea4miem4");
        string tokenB = await TokenAsync(mundo, cliente, "ea4miem5");

        // Act
        using HttpResponseMessage primera = await UnirseAsync(cliente, tokenA, codigo);
        using HttpResponseMessage segunda = await UnirseAsync(cliente, tokenB, codigo);

        // Assert
        primera.StatusCode.Should().Be(HttpStatusCode.OK);
        segunda.StatusCode.Should().Be(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task Unirse_MasIntentosQueElLimite_Da429ConEspera()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4fuerza");
        HttpStatusCode ultimo = HttpStatusCode.OK;

        // Act
        for (int i = 0; i <= EstacionMovilController.MaximoUnionesPorVentana; i++)
        {
            using HttpResponseMessage r = await UnirseAsync(cliente, token, "CodigoQueNoExiste" + i.ToString("D6"));
            ultimo = r.StatusCode;
        }

        // Assert
        ultimo.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Estado_QuienNoEsMiembroOEsElPropietario_Da404SinRevelarLaEstacion()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (string propietarioId, _) = await PrepararEstacionAsync(mundo, "ea4due5", RolEstacion.Invitado);
        using HttpClient cliente = mundo.Cliente();
        string ajeno = await TokenAsync(mundo, cliente, "ea4ajeno");
        string propietario = (await MundoMovil.LoginCorrectoAsync(cliente, "ea4due5")).TokenAcceso;

        // Act
        using HttpResponseMessage comoAjeno = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, $"/api/movil/estacion/{propietarioId}/estado", ajeno);
        using HttpResponseMessage comoPropietario = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, $"/api/movil/estacion/{propietarioId}/estado", propietario);
        using HttpResponseMessage inexistente = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/estacion/no-existe/estado", ajeno);

        // Assert
        comoAjeno.StatusCode.Should().Be(HttpStatusCode.NotFound);
        comoPropietario.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await comoAjeno.Content.ReadAsStringAsync()).Should().Be(await inexistente.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PedirTurno_SoloEscucha_Da403YNoLlegaALaEstacion()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (string propietarioId, string codigo) = await PrepararEstacionAsync(mundo, "ea4due6", RolEstacion.SoloEscucha);
        mundo.Services.GetRequiredService<RegistroServiciosConectados>().Registrar(propietarioId, "conexion-casa");
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4oyente");
        (await UnirseAsync(cliente, token, codigo)).Dispose();

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, $"/api/movil/estacion/{propietarioId}/turno/pedir", token);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await respuesta.Content.ReadFromJsonAsync<ErrorApiMovil>())!.Codigo.Should().Be("no_autorizado");
    }

    [Fact]
    public async Task Estado_SoloEscuchaConEstacionDesconectada_Da503()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (string propietarioId, string codigo) = await PrepararEstacionAsync(mundo, "ea4due7", RolEstacion.SoloEscucha);
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4oyen2");
        (await UnirseAsync(cliente, token, codigo)).Dispose();

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, $"/api/movil/estacion/{propietarioId}/estado", token);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task PedirTurno_EstacionConectada_DevuelveElEstadoQueComunicaLaEstacion()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (string propietarioId, string codigo) = await PrepararEstacionAsync(mundo, "ea4due8", RolEstacion.Operador);
        mundo.Services.GetRequiredService<RegistroServiciosConectados>().Registrar(propietarioId, "conexion-casa");
        CacheEstadoEstacion cache = mundo.Services.GetRequiredService<CacheEstadoEstacion>();
        cache.EsperaMaxima = TimeSpan.FromSeconds(5);
        using HttpClient cliente = mundo.Cliente();
        await mundo.CrearUsuarioAsync("ea4operad");
        RespuestaSesionMovilAlias sesion = new(await MundoMovil.LoginCorrectoAsync(cliente, "ea4operad"));
        (await UnirseAsync(cliente, sesion.Token, codigo)).Dispose();
        Task simulacion = Task.Run(async () =>
        {
            await Task.Delay(200);
            cache.Guardar(propietarioId, new EstadoEstacionDto(sesion.UsuarioId, [], false, null, false, true, false, []));
        });

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, $"/api/movil/estacion/{propietarioId}/turno/pedir", sesion.Token);
        await simulacion;

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        EstadoEstacionDto estado = (await respuesta.Content.ReadFromJsonAsync<EstadoEstacionDto>())!;
        estado.Titular.Should().NotBeNullOrWhiteSpace();
        estado.PropietarioPresente.Should().BeTrue();
    }

    [Fact]
    public async Task LiberarTurno_EstacionConectadaSinRespuesta_DevuelveEstadoVacioYNoFalla()
    {
        // Arrange
        await using MundoMovil mundo = new();
        (string propietarioId, string codigo) = await PrepararEstacionAsync(mundo, "ea4due9", RolEstacion.Invitado);
        mundo.Services.GetRequiredService<RegistroServiciosConectados>().Registrar(propietarioId, "conexion-casa");
        mundo.Services.GetRequiredService<CacheEstadoEstacion>().EsperaMaxima = TimeSpan.FromMilliseconds(150);
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4invit");
        (await UnirseAsync(cliente, token, codigo)).Dispose();

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, $"/api/movil/estacion/{propietarioId}/turno/liberar", token);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await respuesta.Content.ReadFromJsonAsync<EstadoEstacionDto>())!.Titular.Should().BeNull();
    }

    [Fact]
    public async Task Emergencias_Mensajes_AhoraSeGuardanEnElBuzonYYaNoDan501()
    {
        // Arrange (el 501 anterior lo sustituye el buzon minimo de ADR-043; el detalle esta en BuzonEmergenciasMovilIntegracionTests)
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4emerg");

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, "/api/movil/emergencias/mensajes", token,
            new EnvioEmergenciaPrueba(Guid.NewGuid(), "checkin", new Dictionary<string, string> { ["estado"] = "operativo" }, DateTime.UtcNow, "movil"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await respuesta.Content.ReadFromJsonAsync<EstadoMensajeEmergenciaMovilDto>())!.Estado.Should().Be("recibido");
    }

    [Fact]
    public async Task Indicativo_PrefijoConocido_DevuelveDatosAproximadosSinDireccionNiCorreo()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4consu");

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/servicios/indicativo/EA4ABC", token);
        string cuerpo = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        cuerpo.Should().Contain("\"aproximado\":true");
        cuerpo.Should().Contain("\"direccion\":null");
        cuerpo.Should().Contain("\"correo\":null");
    }

    [Fact]
    public async Task Indicativo_TextoNoValido_Da400()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4consv");

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, "/api/movil/servicios/indicativo/%3Cscript%3E", token);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record EnvioEmergenciaPrueba(Guid Id, string Formulario, IReadOnlyDictionary<string, string> Campos, DateTime CreadoUtc, string Origen);

    private sealed record RespuestaSesionMovilAlias(string Token, string UsuarioId)
    {
        public RespuestaSesionMovilAlias(RadioAficionado.Compartido.Movil.RespuestaSesionMovil sesion)
            : this(sesion.TokenAcceso, sesion.UsuarioId)
        {
        }
    }
}
