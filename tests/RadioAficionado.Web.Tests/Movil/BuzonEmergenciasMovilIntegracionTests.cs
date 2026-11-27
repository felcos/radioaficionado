using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Npgsql;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>Buzon de emergencias del movil (ADR-043) de extremo a extremo con la Web real y base de datos en memoria.</summary>
[Trait("Category", "Integration")]
public sealed class BuzonEmergenciasMovilIntegracionTests
{
    private const string Ruta = "/api/movil/emergencias/mensajes";

    private sealed record Envio(Guid Id, string Formulario, Dictionary<string, string> Campos, DateTime CreadoUtc, string Origen);

    private static Envio NuevoEnvio(Guid? id = null, string texto = "Estoy bien") => new(id ?? Guid.NewGuid(), "CHECKIN", new Dictionary<string, string> { ["estado"] = "operativo", ["notas"] = texto }, DateTime.UtcNow, "movil");

    private static async Task<string> TokenAsync(MundoMovil mundo, HttpClient cliente, string usuario)
    {
        await mundo.CrearUsuarioAsync(usuario);
        return (await MundoMovil.LoginCorrectoAsync(cliente, usuario)).TokenAcceso;
    }

    [Fact]
    public async Task Post_MensajeValido_Da200ConEstadoRecibidoYGetLoDevuelveSinContenido()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4buz1");
        Envio envio = NuevoEnvio(texto: "texto-privado-123");

        // Act
        using HttpResponseMessage post = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, envio);
        using HttpResponseMessage get = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, Ruta + "/" + envio.Id, token);
        using HttpResponseMessage lista = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, Ruta, token);

        // Assert
        post.StatusCode.Should().Be(HttpStatusCode.OK);
        EstadoMensajeEmergenciaMovilDto estado = (await post.Content.ReadFromJsonAsync<EstadoMensajeEmergenciaMovilDto>())!;
        estado.Id.Should().Be(envio.Id);
        estado.Estado.Should().Be("recibido");
        estado.Duplicado.Should().BeFalse();
        get.StatusCode.Should().Be(HttpStatusCode.OK);
        (await get.Content.ReadAsStringAsync()).Should().NotContain("texto-privado-123");
        lista.StatusCode.Should().Be(HttpStatusCode.OK);
        (await lista.Content.ReadAsStringAsync()).Should().NotContain("texto-privado-123").And.Contain(envio.Id.ToString());
    }

    [Fact]
    public async Task Post_ElMismoMensajeDosVeces_EsIdempotenteYMarcaDuplicado()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4buz2");
        Envio envio = NuevoEnvio();

        // Act
        (await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, envio)).Dispose();
        using HttpResponseMessage segunda = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, envio);
        using HttpResponseMessage lista = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, Ruta, token);

        // Assert
        segunda.StatusCode.Should().Be(HttpStatusCode.OK);
        (await segunda.Content.ReadFromJsonAsync<EstadoMensajeEmergenciaMovilDto>())!.Duplicado.Should().BeTrue();
        (await lista.Content.ReadFromJsonAsync<EstadoMensajeEmergenciaMovilDto[]>())!.Should().ContainSingle();
    }

    [Fact]
    public async Task Get_MensajeDeOtraPersona_Da404SinRevelarSiExiste()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string tokenA = await TokenAsync(mundo, cliente, "ea4buza");
        string tokenB = await TokenAsync(mundo, cliente, "ea4buzb");
        Envio envio = NuevoEnvio();
        (await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, tokenA, envio)).Dispose();

        // Act
        using HttpResponseMessage ajeno = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, Ruta + "/" + envio.Id, tokenB);
        using HttpResponseMessage inexistente = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, Ruta + "/" + Guid.NewGuid(), tokenB);
        using HttpResponseMessage listaB = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, Ruta, tokenB);

        // Assert
        ajeno.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ajeno.Content.ReadAsStringAsync()).Should().Be(await inexistente.Content.ReadAsStringAsync());
        (await listaB.Content.ReadFromJsonAsync<EstadoMensajeEmergenciaMovilDto[]>())!.Should().BeEmpty();
    }

    [Fact]
    public async Task Post_ElMismoIdDeOtraPersona_CreaOtroMensajeSinColision()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string tokenA = await TokenAsync(mundo, cliente, "ea4buzc");
        string tokenB = await TokenAsync(mundo, cliente, "ea4buzd");
        Envio envio = NuevoEnvio();
        (await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, tokenA, envio)).Dispose();

        // Act
        using HttpResponseMessage deB = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, tokenB, envio);

        // Assert
        deB.StatusCode.Should().Be(HttpStatusCode.OK);
        (await deB.Content.ReadFromJsonAsync<EstadoMensajeEmergenciaMovilDto>())!.Duplicado.Should().BeFalse();
    }

    [Fact]
    public async Task Post_CuerpoInvalido_Da400ConCodigoEstable()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4buz3");

        // Act
        using HttpResponseMessage sinCampos = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, new Envio(Guid.NewGuid(), "CHECKIN", new Dictionary<string, string>(), DateTime.UtcNow, "movil"));
        using HttpResponseMessage formularioRaro = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, new Envio(Guid.NewGuid(), "x;y", new Dictionary<string, string> { ["a"] = "b" }, DateTime.UtcNow, "movil"));
        using HttpResponseMessage idVacio = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, new Envio(Guid.Empty, "CHECKIN", new Dictionary<string, string> { ["a"] = "b" }, DateTime.UtcNow, "movil"));

        // Assert
        sinCampos.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await sinCampos.Content.ReadFromJsonAsync<ErrorApiMovil>())!.Codigo.Should().Be("campos_invalidos");
        formularioRaro.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await formularioRaro.Content.ReadFromJsonAsync<ErrorApiMovil>())!.Codigo.Should().Be("mensaje_invalido");
        idVacio.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_ContenidoDemasiadoGrande_Da413ConCodigoEstable()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4buz4");
        Dictionary<string, string> grande = Enumerable.Range(0, 10).ToDictionary(i => "c" + i, _ => new string('x', 2000));

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, new Envio(Guid.NewGuid(), "CHECKIN", grande, DateTime.UtcNow, "movil"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await respuesta.Content.ReadFromJsonAsync<ErrorApiMovil>())!.Codigo.Should().Be("mensaje_demasiado_grande");
    }

    [Fact]
    public async Task Post_RafagaSuperiorAlLimite_Da429ConRetryAfter()
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();
        string token = await TokenAsync(mundo, cliente, "ea4buz5");
        HttpResponseMessage? ultima = null;

        // Act
        for (int i = 0; i <= EmergenciasMovilController.MaximoEnviosPorVentana; i++)
        {
            ultima?.Dispose();
            ultima = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, NuevoEnvio());
        }

        // Assert
        ultima!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        ultima.Headers.RetryAfter.Should().NotBeNull("el 429 puede venir del limitador global de la Web o del propio del buzon; ambos indican cuando reintentar");
        ultima.Dispose();
    }

    [Theory]
    [InlineData("GET", Ruta)]
    [InlineData("GET", Ruta + "/00000000-0000-0000-0000-000000000001")]
    public async Task Get_SinToken_Da401(string metodo, string ruta)
    {
        // Arrange
        await using MundoMovil mundo = new();
        using HttpClient cliente = mundo.Cliente();

        // Act
        using HttpResponseMessage respuesta = await MundoMovil.ConTokenAsync(cliente, new HttpMethod(metodo), ruta, null);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Post_SinLaTablaEnProduccion_Da503UniformeNuncaUn500()
    {
        // Arrange: el repositorio real falla con 42P01 (la migracion esta preparada y no aplicada)
        await using MundoMovil mundo = new();
        Mock<IRepositorioBuzonEmergenciasMovil> sinTabla = new();
        PostgresException falta = new("no existe la relacion", "ERROR", "ERROR", PostgresErrorCodes.UndefinedTable);
        sinTabla.Setup(r => r.AplicarRetencionAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ThrowsAsync(falta);
        sinTabla.Setup(r => r.ObtenerAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(falta);
        sinTabla.Setup(r => r.ListarAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ThrowsAsync(falta);
        using WebApplicationFactory<Program> sinTablaMundo = mundo.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            ServiceDescriptor? original = s.FirstOrDefault(d => d.ServiceType == typeof(IRepositorioBuzonEmergenciasMovil));
            if (original is not null)
            {
                s.Remove(original);
            }

            s.AddScoped(_ => sinTabla.Object);
        }));
        using HttpClient cliente = sinTablaMundo.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        string token = await TokenAsync(mundo, cliente, "ea4buz6");

        // Act
        using HttpResponseMessage post = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Post, Ruta, token, NuevoEnvio());
        using HttpResponseMessage get = await MundoMovil.ConTokenAsync(cliente, HttpMethod.Get, Ruta + "/" + Guid.NewGuid(), token);

        // Assert
        post.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        post.Headers.RetryAfter.Should().NotBeNull();
        (await post.Content.ReadFromJsonAsync<ErrorApiMovil>())!.Codigo.Should().Be(EmergenciasMovilController.CodigoNoDisponible);
        get.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }
}
