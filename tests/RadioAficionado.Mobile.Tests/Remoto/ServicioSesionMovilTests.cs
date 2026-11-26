using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.Tests.Remoto;

/// <summary>Sesion del telefono: login, almacen seguro (nunca la contrasena), renovacion, caducidad, revocacion y errores de red.</summary>
public sealed class ServicioSesionMovilTests
{
    private const string Contrasena = "ContrasenaSecreta1!";

    private sealed class ManejadorFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<(HttpMethod Metodo, string Ruta, string Cuerpo)> Peticiones { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken ct)
        {
            string cuerpo = peticion.Content is null ? string.Empty : await peticion.Content.ReadAsStringAsync(ct);
            Peticiones.Add((peticion.Method, peticion.RequestUri!.AbsolutePath, cuerpo));
            return responder(peticion);
        }
    }

    private static RespuestaSesionMovil Sesion(string credencial = "cred-1", string token = "token-1", DateTime? caduca = null, Guid? dispositivo = null)
        => new(token, caduca ?? new DateTime(2026, 11, 25, 12, 15, 0, DateTimeKind.Utc), credencial, dispositivo ?? Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), "u1", "EA4ABC",
            new VersionProtocoloRelay(1, "1.0.0", new[] { "latido-ptt" }, string.Empty));

    private static HttpResponseMessage Json(HttpStatusCode codigo, object cuerpo) => new(codigo) { Content = JsonContent.Create(cuerpo, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) };

    private static (ServicioSesionMovil Servicio, ManejadorFalso Manejador, AlmacenSeguroEnMemoria Almacen, RelojManual Reloj) Crear(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        ManejadorFalso manejador = new(responder);
        AlmacenSeguroEnMemoria almacen = new();
        RelojManual reloj = new();
        ServicioSesionMovil servicio = new(new HttpClient(manejador), almacen, NullLogger<ServicioSesionMovil>.Instance, reloj);
        return (servicio, manejador, almacen, reloj);
    }

    [Fact]
    public async Task IniciarSesion_Correcta_GuardaSoloLaCredencialDelDispositivoNuncaLaContrasena()
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, AlmacenSeguroEnMemoria almacen, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil de Felipe");

        // Assert
        resultado.Exito.Should().BeTrue();
        servicio.Estado.Should().Be(EstadoSesion.Activa);
        string guardado = string.Concat(almacen.Contenido.Values);
        guardado.Should().Contain("cred-1").And.NotContain(Contrasena);
    }

    [Fact]
    public async Task IniciarSesion_LaContrasenaSoloViajaEnLaPeticionDeLogin()
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, _, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));

        // Act
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");
        await servicio.ObtenerTicketHubAsync();

        // Assert
        manejador.Peticiones.Where(p => p.Cuerpo.Contains(Contrasena)).Should().ContainSingle().Which.Ruta.Should().Be("/api/movil/login");
    }

    [Fact]
    public async Task IniciarSesion_SinAlmacenSeguro_FuncionaPeroAvisaYNoGuardaNada()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, AlmacenSeguroEnMemoria almacen, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));
        almacen.DisponibleSimulado = false;

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.AlmacenSeguroDisponible.Should().BeFalse();
        almacen.Contenido.Should().BeEmpty();
    }

    [Theory]
    [InlineData("http://ham.ejemplo.test")]
    [InlineData("ftp://ham.ejemplo.test")]
    [InlineData("no es una direccion")]
    [InlineData("https://usuario:clave@ham.ejemplo.test")]
    [InlineData("")]
    public async Task IniciarSesion_ServidorNoSeguroONoValido_SeRechazaSinContactar(string servidor)
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, _, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync(servidor, "ea4abc", Contrasena, "Movil");

        // Assert
        resultado.Motivo.Should().Be(MotivoSesion.Servidor);
        manejador.Peticiones.Should().BeEmpty();
    }

    [Theory]
    [InlineData("http://localhost:5700")]
    [InlineData("http://127.0.0.1:5700")]
    [InlineData("http://10.0.2.2:5700")]
    [InlineData("https://ham.felcos.es/")]
    public void ValidarServidor_AdmiteHttpsYLoopbackDeDesarrollo(string servidor)
    {
        // Act
        bool valido = ServicioSesionMovil.ValidarServidor(servidor, out Uri direccion);

        // Assert
        valido.Should().BeTrue();
        direccion.AbsolutePath.Should().Be("/");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, MotivoSesion.Credenciales)]
    [InlineData(HttpStatusCode.BadRequest, MotivoSesion.Datos)]
    [InlineData((HttpStatusCode)426, MotivoSesion.VersionAntigua)]
    [InlineData(HttpStatusCode.InternalServerError, MotivoSesion.Credenciales)]
    public async Task IniciarSesion_ErroresDelServidor_SeTraducenAMotivos(HttpStatusCode codigo, MotivoSesion esperado)
    {
        // Arrange
        (ServicioSesionMovil servicio, _, AlmacenSeguroEnMemoria almacen, _) = Crear(_ => new HttpResponseMessage(codigo));

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Motivo.Should().Be(esperado);
        servicio.Estado.Should().Be(EstadoSesion.SinSesion);
        almacen.Contenido.Should().BeEmpty();
    }

    [Fact]
    public async Task IniciarSesion_CuentaBloqueada_DevuelveLaEsperaDelServidor()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, _, _) = Crear(_ =>
        {
            HttpResponseMessage r = new(HttpStatusCode.TooManyRequests);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
            return r;
        });

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Assert
        resultado.Motivo.Should().Be(MotivoSesion.Bloqueado);
        resultado.EsperaSegundos.Should().Be(120);
    }

    [Fact]
    public async Task IniciarSesion_SinRed_DaMotivoRed()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, _, _) = Crear(_ => throw new HttpRequestException("sin red"));

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Assert
        resultado.Motivo.Should().Be(MotivoSesion.Red);
    }

    [Fact]
    public async Task IniciarSesion_CertificadoNoValido_SeRechazaSinOpcionDeContinuar()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, _, _) = Crear(_ => throw new HttpRequestException("ssl", new System.Security.Authentication.AuthenticationException("cert")));

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Assert
        resultado.Motivo.Should().Be(MotivoSesion.Certificado);
    }

    [Theory]
    [InlineData("", "x", "Movil")]
    [InlineData("ea4abc", "", "Movil")]
    [InlineData("ea4abc", "x", "")]
    public async Task IniciarSesion_DatosVacios_NoContacta(string usuario, string contrasena, string nombre)
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, _, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));

        // Act
        ResultadoSesion resultado = await servicio.IniciarSesionAsync("https://ham.ejemplo.test", usuario, contrasena, nombre);

        // Assert
        resultado.Motivo.Should().Be(MotivoSesion.Datos);
        manejador.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task ObtenerToken_Caducado_RenuevaYGuardaLaNuevaCredencial()
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, AlmacenSeguroEnMemoria almacen, RelojManual reloj) = Crear(peticion =>
        {
            return peticion.RequestUri!.AbsolutePath.EndsWith("login", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, Sesion(caduca: reloj_(peticion).AddMinutes(15)))
                : Json(HttpStatusCode.OK, Sesion("cred-2", "token-2", reloj_(peticion).AddMinutes(45)));
        });
        static DateTime reloj_(HttpRequestMessage _) => new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");
        reloj.Avanzar(TimeSpan.FromMinutes(14.5));

        // Act
        string? token = await servicio.ObtenerTokenAsync();

        // Assert
        token.Should().Be("token-2");
        string guardado = string.Concat(almacen.Contenido.Values);
        guardado.Should().Contain("cred-2").And.NotContain("cred-1");
        manejador.Peticiones.Should().Contain(p => p.Ruta == "/api/movil/renovar");
    }

    [Fact]
    public async Task ObtenerToken_Vigente_NoRenueva()
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, _, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion(caduca: new DateTime(2026, 11, 25, 12, 15, 0, DateTimeKind.Utc))));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Act
        string? token = await servicio.ObtenerTokenAsync();

        // Assert
        token.Should().Be("token-1");
        manejador.Peticiones.Should().NotContain(p => p.Ruta == "/api/movil/renovar");
    }

    [Fact]
    public async Task Renovar_ElServidorRevocaLaSesion_TerminaBorraLaCredencialYAvisa()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, AlmacenSeguroEnMemoria almacen, RelojManual reloj) = Crear(peticion =>
            peticion.RequestUri!.AbsolutePath.EndsWith("login", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, Sesion(caduca: new DateTime(2026, 11, 25, 12, 15, 0, DateTimeKind.Utc)))
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");
        int avisos = 0;
        servicio.SesionTerminada += () => avisos++;
        reloj.Avanzar(TimeSpan.FromMinutes(20));

        // Act
        string? token = await servicio.ObtenerTokenAsync();

        // Assert
        token.Should().BeNull();
        servicio.Estado.Should().Be(EstadoSesion.Caducada);
        avisos.Should().Be(1);
        almacen.Contenido.Should().BeEmpty();
    }

    [Fact]
    public async Task Renovar_SinRed_NoCierraLaSesion()
    {
        // Arrange
        bool sinRed = false;
        (ServicioSesionMovil servicio, _, AlmacenSeguroEnMemoria almacen, RelojManual reloj) = Crear(peticion =>
            sinRed ? throw new HttpRequestException("sin red") : Json(HttpStatusCode.OK, Sesion(caduca: new DateTime(2026, 11, 25, 12, 15, 0, DateTimeKind.Utc))));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");
        reloj.Avanzar(TimeSpan.FromMinutes(20));
        sinRed = true;

        // Act
        string? token = await servicio.ObtenerTokenAsync();

        // Assert
        token.Should().BeNull();
        servicio.Estado.Should().Be(EstadoSesion.Activa);
        almacen.Contenido.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Restaurar_ConCredencialGuardada_RenuevaYQuedaActiva()
    {
        // Arrange
        (ServicioSesionMovil primero, _, AlmacenSeguroEnMemoria almacen, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));
        await primero.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");
        ManejadorFalso manejador = new(_ => Json(HttpStatusCode.OK, Sesion("cred-2", "token-2")));
        ServicioSesionMovil segundo = new(new HttpClient(manejador), almacen, NullLogger<ServicioSesionMovil>.Instance, new RelojManual());

        // Act
        bool activa = await segundo.RestaurarAsync();

        // Assert
        activa.Should().BeTrue();
        segundo.Indicativo.Should().Be("EA4ABC");
        manejador.Peticiones.Should().ContainSingle(p => p.Ruta == "/api/movil/renovar");
    }

    [Fact]
    public async Task Restaurar_SinNada_NoHaySesion()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, _, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));

        // Act
        bool activa = await servicio.RestaurarAsync();

        // Assert
        activa.Should().BeFalse();
    }

    [Fact]
    public async Task Restaurar_ConAlmacenManipulado_LoDescartaYNoHaySesion()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, AlmacenSeguroEnMemoria almacen, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));
        await almacen.GuardarAsync("sesion", "{ esto no es un json");

        // Act
        bool activa = await servicio.RestaurarAsync();

        // Assert
        activa.Should().BeFalse();
        almacen.Contenido.Should().BeEmpty();
    }

    [Fact]
    public async Task Restaurar_ConServidorHttpGuardadoEnElAlmacen_LoDescarta()
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, AlmacenSeguroEnMemoria almacen, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));
        CredencialGuardada manipulada = new("http://servidor-malicioso.test", Guid.NewGuid(), "cred", "u1", "EA4ABC");
        await almacen.GuardarAsync("sesion", JsonSerializer.Serialize(manipulada, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        // Act
        bool activa = await servicio.RestaurarAsync();

        // Assert
        activa.Should().BeFalse();
        manejador.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task CerrarSesion_RevocaEnElServidorYBorraLaCredencialDelTelefono()
    {
        // Arrange
        (ServicioSesionMovil servicio, ManejadorFalso manejador, AlmacenSeguroEnMemoria almacen, _) = Crear(peticion =>
            peticion.RequestUri!.AbsolutePath.EndsWith("login", StringComparison.Ordinal) ? Json(HttpStatusCode.OK, Sesion()) : new HttpResponseMessage(HttpStatusCode.NoContent));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Act
        await servicio.CerrarSesionAsync();

        // Assert
        manejador.Peticiones.Should().Contain(p => p.Ruta == "/api/movil/cerrar-sesion");
        almacen.Contenido.Should().BeEmpty();
        servicio.Estado.Should().Be(EstadoSesion.SinSesion);
    }

    [Fact]
    public async Task RevocarDispositivo_EsteMismo_LaSesionTermina()
    {
        // Arrange
        Guid este = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        (ServicioSesionMovil servicio, _, AlmacenSeguroEnMemoria almacen, _) = Crear(peticion =>
            peticion.RequestUri!.AbsolutePath.EndsWith("login", StringComparison.Ordinal) ? Json(HttpStatusCode.OK, Sesion(dispositivo: este)) : new HttpResponseMessage(HttpStatusCode.NoContent));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Act
        bool hecho = await servicio.RevocarDispositivoAsync(este);

        // Assert
        hecho.Should().BeTrue();
        servicio.Estado.Should().Be(EstadoSesion.SinSesion);
        almacen.Contenido.Should().BeEmpty();
    }

    [Fact]
    public async Task RevocarDispositivo_OtroDispositivo_LaSesionSigue()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, _, _) = Crear(peticion =>
            peticion.RequestUri!.AbsolutePath.EndsWith("login", StringComparison.Ordinal) ? Json(HttpStatusCode.OK, Sesion()) : new HttpResponseMessage(HttpStatusCode.NoContent));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Act
        bool hecho = await servicio.RevocarDispositivoAsync(Guid.NewGuid());

        // Assert
        hecho.Should().BeTrue();
        servicio.Estado.Should().Be(EstadoSesion.Activa);
    }

    [Fact]
    public async Task Peticion_ConToken401_TerminaLaSesion()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, _, _) = Crear(peticion =>
            peticion.RequestUri!.AbsolutePath.EndsWith("login", StringComparison.Ordinal) ? Json(HttpStatusCode.OK, Sesion()) : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Act
        IReadOnlyList<DispositivoMovilDto>? lista = await servicio.ListarDispositivosAsync();

        // Assert
        lista.Should().BeNull();
        servicio.Estado.Should().Be(EstadoSesion.Caducada);
    }

    [Fact]
    public async Task ListarDispositivos_ConSesion_DevuelveLaLista()
    {
        // Arrange
        DispositivoMovilDto dto = new(Guid.NewGuid(), "Movil", "android", DateTime.UtcNow, null, false, true, true);
        (ServicioSesionMovil servicio, _, _, _) = Crear(peticion =>
            peticion.RequestUri!.AbsolutePath.EndsWith("login", StringComparison.Ordinal) ? Json(HttpStatusCode.OK, Sesion()) : Json(HttpStatusCode.OK, new[] { dto }));
        await servicio.IniciarSesionAsync("https://ham.ejemplo.test", "ea4abc", Contrasena, "Movil");

        // Act
        IReadOnlyList<DispositivoMovilDto>? lista = await servicio.ListarDispositivosAsync();

        // Assert
        lista.Should().ContainSingle().Which.Nombre.Should().Be("Movil");
    }

    [Fact]
    public async Task ObtenerToken_SinSesion_DevuelveNull()
    {
        // Arrange
        (ServicioSesionMovil servicio, _, _, _) = Crear(_ => Json(HttpStatusCode.OK, Sesion()));

        // Act
        string? token = await servicio.ObtenerTokenAsync();

        // Assert
        token.Should().BeNull();
    }
}
