using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;
using RadioAficionado.Servicio.Plataforma;

namespace RadioAficionado.Servicio.Tests.Plataforma;

/// <summary>Reglas de la credencial local con permisos y de la proteccion de escrituras frente a paginas ajenas.</summary>
public sealed class CredencialLocalMiddlewareTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-cred-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly AlmacenCredencialesLocales _almacen;
    private readonly ServicioAjustesPlataforma _ajustes;

    public CredencialLocalMiddlewareTests()
    {
        Directory.CreateDirectory(_carpeta);
        _almacen = new AlmacenCredencialesLocales(_carpeta);
        _ajustes = new ServicioAjustesPlataforma(_carpeta);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private async Task<(int Estado, bool LlegoAlSiguiente)> EjecutarAsync(string metodo, string ruta, string? credencial = null, string? sitio = null, string? origen = null, string? modo = "exigir", string entorno = "Production")
    {
        Dictionary<string, string?> valores = [];
        if (modo is not null)
        {
            valores[CredencialLocalMiddleware.ClaveModo] = modo;
        }

        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        Mock<IHostEnvironment> env = new();
        env.Setup(e => e.EnvironmentName).Returns(entorno);
        bool llego = false;
        CredencialLocalMiddleware middleware = new(_ =>
        {
            llego = true;
            return Task.CompletedTask;
        }, _almacen, _ajustes, configuracion, env.Object, NullLogger<CredencialLocalMiddleware>.Instance);

        DefaultHttpContext contexto = new();
        contexto.Request.Method = metodo;
        contexto.Request.Path = ruta;
        contexto.Response.Body = new MemoryStream();
        if (credencial is not null)
        {
            contexto.Request.Headers.Authorization = "Bearer " + credencial;
        }

        if (sitio is not null)
        {
            contexto.Request.Headers["Sec-Fetch-Site"] = sitio;
        }

        if (origen is not null)
        {
            contexto.Request.Headers.Origin = origen;
        }

        await middleware.InvokeAsync(contexto);
        return (contexto.Response.StatusCode, llego);
    }

    [Fact]
    public async Task Invoke_ProgramaExternoSinCredencial_Es401()
    {
        (int estado, bool llego) = await EjecutarAsync("GET", "/api/logbook");

        estado.Should().Be(StatusCodes.Status401Unauthorized);
        llego.Should().BeFalse();
    }

    [Theory]
    [InlineData("cross-site", "GET")]
    [InlineData("same-site", "GET")]
    [InlineData("cross-site", "POST")]
    [InlineData("same-site", "DELETE")]
    [InlineData("none", "POST")]
    public async Task Invoke_PaginaAjenaSinCredencial_Es403(string sitio, string metodo)
    {
        (int estado, bool llego) = await EjecutarAsync(metodo, "/api/configuracion/preferencias", sitio: sitio);

        estado.Should().Be(StatusCodes.Status403Forbidden);
        llego.Should().BeFalse();
    }

    [Theory]
    [InlineData("GET", "same-origin")]
    [InlineData("POST", "same-origin")]
    [InlineData("PUT", "same-origin")]
    [InlineData("GET", "none")]
    public async Task Invoke_PropiaInterfazDelNavegador_PasaSinCredencial(string metodo, string sitio)
    {
        (_, bool llego) = await EjecutarAsync(metodo, "/api/logbook", sitio: sitio);

        llego.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_NavegadorAntiguoSinSecFetchPeroConOrigen_PasaComoInterfazPropia()
    {
        (_, bool llego) = await EjecutarAsync("POST", "/api/logbook/registrar", origen: "http://localhost:5200");

        llego.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_CredencialConPermisoDeLectura_PuedeLeer()
    {
        CredencialCreada c = await _almacen.CrearAsync("lector", [PermisosLocales.Lectura]);

        (int estado, bool llego) = await EjecutarAsync("GET", "/api/logbook", c.Valor);

        llego.Should().BeTrue();
        estado.Should().Be(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData("POST", "/api/logbook/registrar")]
    [InlineData("POST", "/api/ptt/activar")]
    [InlineData("POST", "/api/configuracion/preferencias")]
    [InlineData("GET", "/api/plataforma/credenciales")]
    public async Task Invoke_CredencialSoloDeLectura_NoPuedeEscribirNiVerLoSensible(string metodo, string ruta)
    {
        CredencialCreada c = await _almacen.CrearAsync("lector", [PermisosLocales.Lectura]);

        (int estado, bool llego) = await EjecutarAsync(metodo, ruta, c.Valor);

        estado.Should().Be(StatusCodes.Status403Forbidden);
        llego.Should().BeFalse();
    }

    [Theory]
    [InlineData("escritura-log", "POST", "/api/logbook/registrar")]
    [InlineData("control", "POST", "/api/ptt/activar")]
    [InlineData("config", "POST", "/api/configuracion/preferencias")]
    public async Task Invoke_CredencialConElPermisoAdecuado_Pasa(string permiso, string metodo, string ruta)
    {
        CredencialCreada c = await _almacen.CrearAsync("p", [permiso]);

        (_, bool llego) = await EjecutarAsync(metodo, ruta, c.Valor);

        llego.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_CredencialRevocada_DejaDeFuncionarYDaElMismo401QueUnaDesconocida()
    {
        CredencialCreada c = await _almacen.CrearAsync("temporal", [PermisosLocales.Lectura]);
        await _almacen.RevocarAsync(c.Credencial.Id);

        (int revocada, _) = await EjecutarAsync("GET", "/api/logbook", c.Valor);
        (int desconocida, _) = await EjecutarAsync("GET", "/api/logbook", "ra_zzzzzzzz_credencialquenoexiste0123456789");

        revocada.Should().Be(StatusCodes.Status401Unauthorized);
        desconocida.Should().Be(revocada, "no se debe poder distinguir revocada de inexistente");
    }

    [Fact]
    public async Task Invoke_CredencialInvalidaAunqueElNavegadorSeaPropio_Es401()
    {
        (int estado, _) = await EjecutarAsync("GET", "/api/logbook", "ra_zzzzzzzz_falsa0123456789012345", sitio: "same-origin");

        estado.Should().Be(StatusCodes.Status401Unauthorized);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/health")]
    [InlineData("/Operacion")]
    [InlineData("/hubs/rig")]
    [InlineData("/apiario")]
    public async Task Invoke_RutasFueraDeApi_NoSeToca(string ruta)
    {
        (_, bool llego) = await EjecutarAsync("GET", ruta);

        llego.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_ModoApagado_DejaPasarTodo()
    {
        (_, bool llego) = await EjecutarAsync("POST", "/api/ptt/activar", modo: "apagado");

        llego.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_ModoAvisar_DejaPasarPeroNoRechaza()
    {
        (int estado, bool llego) = await EjecutarAsync("GET", "/api/logbook", modo: "avisar");

        llego.Should().BeTrue();
        estado.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Invoke_EnTestingSinModoForzado_SeApaga()
    {
        (_, bool llego) = await EjecutarAsync("POST", "/api/ptt/activar", modo: null, entorno: "Testing");

        llego.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_SinModoForzadoUsaLosAjustesDelUsuario()
    {
        _ajustes.Guardar(AjustesPlataforma.PorDefecto with { Seguridad = new AjustesSeguridadLocal("apagado") });

        (_, bool llego) = await EjecutarAsync("POST", "/api/ptt/activar", modo: null);

        llego.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_ElCuerpoDelRechazoNoRevelaElMotivoExacto()
    {
        DefaultHttpContext contexto = new();
        contexto.Request.Path = "/api/logbook";
        contexto.Request.Method = "GET";
        contexto.Response.Body = new MemoryStream();
        Mock<IHostEnvironment> env = new();
        env.Setup(e => e.EnvironmentName).Returns("Production");
        IConfiguration cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [CredencialLocalMiddleware.ClaveModo] = "exigir" }).Build();
        CredencialLocalMiddleware m = new(_ => Task.CompletedTask, _almacen, _ajustes, cfg, env.Object, NullLogger<CredencialLocalMiddleware>.Instance);

        await m.InvokeAsync(contexto);

        contexto.Response.Body.Position = 0;
        string cuerpo = await new StreamReader(contexto.Response.Body).ReadToEndAsync();
        cuerpo.Should().Contain("no_autorizado").And.NotContain("revocada").And.NotContain("caducada");
    }

    [Fact]
    public async Task SesionLocal_AlArrancarDejaUnaCredencialConTodosLosPermisos_YLaSiguienteAnulaLaAnterior()
    {
        ServicioSesionLocal primero = new(_almacen, _carpeta, NullLogger<ServicioSesionLocal>.Instance);
        await primero.StartAsync(CancellationToken.None);
        string valorUno = File.ReadAllText(Path.Combine(_carpeta, ServicioSesionLocal.NombreFichero));

        ServicioSesionLocal segundo = new(_almacen, _carpeta, NullLogger<ServicioSesionLocal>.Instance);
        await segundo.StartAsync(CancellationToken.None);
        string valorDos = File.ReadAllText(Path.Combine(_carpeta, ServicioSesionLocal.NombreFichero));

        valorDos.Should().NotBe(valorUno);
        _almacen.Validar(valorUno, PermisosLocales.Control).Should().Be(EstadoCredencial.Invalida);
        foreach (string permiso in PermisosLocales.Todos)
        {
            _almacen.Validar(valorDos, permiso).Should().Be(EstadoCredencial.Valida);
        }

        SesionLocal.LeerCredencial(_carpeta).Should().Be(valorDos);
    }

    [Fact]
    public async Task SesionLocal_Deshabilitada_NoEscribeNada()
    {
        ServicioSesionLocal servicio = new(_almacen, _carpeta, NullLogger<ServicioSesionLocal>.Instance, habilitado: false);

        await servicio.StartAsync(CancellationToken.None);

        File.Exists(Path.Combine(_carpeta, ServicioSesionLocal.NombreFichero)).Should().BeFalse();
    }

    [Fact]
    public void SesionLocal_CrearCliente_EnviaLaCredencialEnTodasLasPeticiones()
    {
        File.WriteAllText(Path.Combine(_carpeta, SesionLocal.NombreFichero), "ra_sesion_valor\n");

        using HttpClient cliente = SesionLocal.CrearCliente(TimeSpan.FromSeconds(1), _carpeta);

        cliente.DefaultRequestHeaders.Authorization!.ToString().Should().Be("Bearer ra_sesion_valor");
    }

    [Fact]
    public void SesionLocal_SinFichero_NoPoneCabecera()
    {
        using HttpClient cliente = SesionLocal.CrearCliente(TimeSpan.FromSeconds(1), _carpeta);

        cliente.DefaultRequestHeaders.Authorization.Should().BeNull();
    }
}
