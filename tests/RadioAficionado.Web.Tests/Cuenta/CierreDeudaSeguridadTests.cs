using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Middleware;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>Cierre de la deuda de seguridad (M3-M14): CSP sin estilos en linea, SameSite, limites de hubs y de login, y "sin verificar" en la estacion compartida.</summary>
public sealed class CierreDeudaSeguridadTests
{
    // ---------------------------------------------------------------- 1. CSP sin unsafe-inline en style-src

    [Fact]
    public async Task Csp_StyleSrcNoAdmiteUnsafeInline()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/");
        string csp = respuesta.Headers.GetValues("Content-Security-Policy").Single();

        // Assert
        string styleSrc = csp.Split(';').Select(d => d.Trim()).Single(d => d.StartsWith("style-src", StringComparison.Ordinal));
        styleSrc.Should().NotContain("unsafe-inline");
    }

    [Fact]
    public void Vistas_NoUsanAtributosStyleEnLinea()
    {
        // Arrange
        string raiz = RaizDeSrc();

        // Act
        List<string> culpables = Directory.EnumerateFiles(Path.Combine(raiz, "RadioAficionado.Web", "Views"), "*.cshtml", SearchOption.AllDirectories)
            .Where(f => ContieneAtributoStyle(File.ReadAllText(f)))
            .ToList();

        // Assert
        culpables.Should().BeEmpty("la CSP style-src 'self' bloquea los atributos style en el HTML");
    }

    [Fact]
    public void ScriptsDeLaWeb_NoGeneranAtributosStyleEnHtml()
    {
        // Arrange
        string js = Path.Combine(RaizDeSrc(), "RadioAficionado.Web", "wwwroot", "js");

        // Act
        List<string> culpables = Directory.EnumerateFiles(js, "*.js", SearchOption.AllDirectories)
            .Where(f => ContieneAtributoStyle(File.ReadAllText(f)))
            .ToList();

        // Assert
        culpables.Should().BeEmpty("el HTML insertado con innerHTML tampoco admite el atributo style con la CSP actual");
    }

    private static bool ContieneAtributoStyle(string texto)
        => Regex.IsMatch(texto, @"\sstyle\s*=\s*\\?[""']");

    private static string RaizDeSrc()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "RadioAficionado.Web")))
        {
            dir = dir.Parent;
        }

        return dir is null ? throw new DirectoryNotFoundException("No se encontro la carpeta src.") : Path.Combine(dir.FullName, "src");
    }

    // ---------------------------------------------------------------- 2. SameSite

    [Fact]
    public void CookieDeSesion_UsaSameSiteLaxPorEnlacesDeCorreoExternos()
    {
        // Arrange
        using MundoCuenta mundo = new();
        IOptionsMonitor<CookieAuthenticationOptions> opciones = mundo.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>();

        // Act
        CookieAuthenticationOptions cookie = opciones.Get(IdentityConstants.ApplicationScheme);

        // Assert
        (cookie.Cookie.SameSite, cookie.Cookie.HttpOnly, cookie.Cookie.SecurePolicy)
            .Should().Be((SameSiteMode.Lax, true, CookieSecurePolicy.Always));
    }

    // ---------------------------------------------------------------- 3a. Limite de invocaciones de hubs

    [Fact]
    public void FiltroHub_AdmiteHastaElMaximoYRechazaElSiguiente()
    {
        // Arrange
        DateTime ahora = new(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);
        FiltroLimiteInvocacionesHub filtro = new(new OpcionesLimiteInvocacionesHub { Maximo = 3, VentanaSegundos = 10 }, () => ahora);

        // Act
        bool[] resultados = [filtro.Admitir("c1"), filtro.Admitir("c1"), filtro.Admitir("c1"), filtro.Admitir("c1")];

        // Assert
        resultados.Should().Equal(true, true, true, false);
    }

    [Fact]
    public void FiltroHub_LaVentanaDeslizaYLiberaCupo()
    {
        // Arrange
        DateTime ahora = new(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);
        FiltroLimiteInvocacionesHub filtro = new(new OpcionesLimiteInvocacionesHub { Maximo = 2, VentanaSegundos = 10 }, () => ahora);
        filtro.Admitir("c1");
        ahora = ahora.AddSeconds(6);
        filtro.Admitir("c1");

        // Act
        bool llena = filtro.Admitir("c1");
        ahora = ahora.AddSeconds(5);
        bool trasSalirLaPrimera = filtro.Admitir("c1");

        // Assert
        (llena, trasSalirLaPrimera).Should().Be((false, true));
    }

    [Fact]
    public void FiltroHub_CadaConexionTieneSuPropioCupo()
    {
        // Arrange
        FiltroLimiteInvocacionesHub filtro = new(new OpcionesLimiteInvocacionesHub { Maximo = 1, VentanaSegundos = 10 });
        filtro.Admitir("c1");

        // Act
        bool otraConexion = filtro.Admitir("c2");

        // Assert
        otraConexion.Should().BeTrue();
    }

    [Fact]
    public async Task FiltroHub_InvokeMethodAsync_LanzaHubExceptionAlSuperarElLimite()
    {
        // Arrange
        FiltroLimiteInvocacionesHub filtro = new(new OpcionesLimiteInvocacionesHub { Maximo = 1, VentanaSegundos = 10 });
        Mock<HubCallerContext> hubContexto = new();
        hubContexto.SetupGet(c => c.ConnectionId).Returns("conexion-1");
        HubInvocationContext invocacion = new(hubContexto.Object, Mock.Of<IServiceProvider>(), new Mock<Hub>().Object, typeof(object).GetMethod(nameof(ToString))!, []);
        int llamadas = 0;
        ValueTask<object?> Siguiente(HubInvocationContext _)
        {
            llamadas++;
            return ValueTask.FromResult<object?>(null);
        }

        await filtro.InvokeMethodAsync(invocacion, Siguiente);

        // Act
        Func<Task> segunda = async () => await filtro.InvokeMethodAsync(invocacion, Siguiente);

        // Assert
        await segunda.Should().ThrowAsync<HubException>();
        llamadas.Should().Be(1);
    }

    [Fact]
    public async Task FiltroHub_AlDesconectar_OlvidaLaConexion()
    {
        // Arrange
        FiltroLimiteInvocacionesHub filtro = new(new OpcionesLimiteInvocacionesHub());
        filtro.Admitir("conexion-1");
        Mock<HubCallerContext> hubContexto = new();
        hubContexto.SetupGet(c => c.ConnectionId).Returns("conexion-1");
        HubLifetimeContext vida = new(hubContexto.Object, Mock.Of<IServiceProvider>(), new Mock<Hub>().Object);

        // Act
        await filtro.OnDisconnectedAsync(vida, null, (_, _) => Task.CompletedTask);

        // Assert
        filtro.ConexionesSeguidas.Should().Be(0);
    }

    // ---------------------------------------------------------------- 3b. Limite estricto de login/registro/restablecer por IP

    [Theory]
    [InlineData("/Cuenta/IniciarSesion", true)]
    [InlineData("/es/Cuenta/Registrar", true)]
    [InlineData("/en/cuenta/restablecercontrasena", true)]
    [InlineData("/Cuenta/OlvideContrasena", true)]
    [InlineData("/Cuenta/Perfil", false)]
    [InlineData("/Logbook/Registrar", false)]
    [InlineData("/", false)]
    public void EsRutaDeCuentaSensible_ReconoceLasRutasDeAutenticacion(string ruta, bool esperado)
    {
        // Act
        bool resultado = RateLimitingMiddleware.EsRutaDeCuentaSensible(ruta);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public async Task Middleware_PostALoginSuperaElMaximoPorIp_Devuelve429ConRetryAfter()
    {
        // Arrange
        int pasadas = 0;
        using RateLimitingMiddleware middleware = new(_ => { pasadas++; return Task.CompletedTask; }, Mock.Of<ILogger<RateLimitingMiddleware>>());
        int ultimoEstado = 0;
        string retryAfter = string.Empty;

        // Act
        for (int i = 0; i < RateLimitingMiddleware.MaximoCuentaPorMinutoPorDefecto + 1; i++)
        {
            DefaultHttpContext contexto = CrearPost("/Cuenta/IniciarSesion", "10.0.0.1");
            await middleware.InvokeAsync(contexto);
            ultimoEstado = contexto.Response.StatusCode;
            retryAfter = contexto.Response.Headers["Retry-After"].ToString();
        }

        // Assert
        (ultimoEstado, retryAfter, pasadas).Should().Be(((int)HttpStatusCode.TooManyRequests, "60", RateLimitingMiddleware.MaximoCuentaPorMinutoPorDefecto));
    }

    [Fact]
    public async Task Middleware_LimiteDeCuenta_EsPorIpYNoAfectaAOtraIp()
    {
        // Arrange
        using RateLimitingMiddleware middleware = new(_ => Task.CompletedTask, Mock.Of<ILogger<RateLimitingMiddleware>>());
        for (int i = 0; i < RateLimitingMiddleware.MaximoCuentaPorMinutoPorDefecto + 3; i++)
        {
            await middleware.InvokeAsync(CrearPost("/Cuenta/IniciarSesion", "10.0.0.1"));
        }

        DefaultHttpContext otra = CrearPost("/Cuenta/IniciarSesion", "10.0.0.2");

        // Act
        await middleware.InvokeAsync(otra);

        // Assert
        otra.Response.StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Middleware_LimiteDeCuenta_NoAplicaAGet()
    {
        // Arrange
        using RateLimitingMiddleware middleware = new(_ => Task.CompletedTask, Mock.Of<ILogger<RateLimitingMiddleware>>());
        DefaultHttpContext ultimo = new();

        // Act
        for (int i = 0; i < RateLimitingMiddleware.MaximoCuentaPorMinutoPorDefecto + 5; i++)
        {
            ultimo = CrearPost("/Cuenta/IniciarSesion", "10.0.0.3");
            ultimo.Request.Method = HttpMethods.Get;
            await middleware.InvokeAsync(ultimo);
        }

        // Assert
        ultimo.Response.StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Middleware_LimiteDeCuenta_SeConfiguraPorAjuste()
    {
        // Arrange
        Microsoft.Extensions.Configuration.IConfiguration configuracion = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [RateLimitingMiddleware.ClaveConfiguracionCuenta] = "2" })
            .Build();
        using RateLimitingMiddleware middleware = new(_ => Task.CompletedTask, Mock.Of<ILogger<RateLimitingMiddleware>>(), configuracion);
        await middleware.InvokeAsync(CrearPost("/Cuenta/Registrar", "10.0.0.4"));
        await middleware.InvokeAsync(CrearPost("/Cuenta/Registrar", "10.0.0.4"));
        DefaultHttpContext tercera = CrearPost("/Cuenta/Registrar", "10.0.0.4");

        // Act
        await middleware.InvokeAsync(tercera);

        // Assert
        tercera.Response.StatusCode.Should().Be(429);
    }

    private static DefaultHttpContext CrearPost(string ruta, string ip)
    {
        DefaultHttpContext contexto = new();
        contexto.Request.Method = HttpMethods.Post;
        contexto.Request.Path = ruta;
        contexto.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        return contexto;
    }

    // ---------------------------------------------------------------- 6. "Sin verificar" en la estacion compartida

    [Fact]
    public async Task ProveedorDatosUsuario_ClaimNo_MarcaElIndicativoComoNoVerificado()
    {
        // Arrange
        using MundoCuenta mundo = new();
        string id = await mundo.CrearUsuarioAsync("ea1sinv");
        await AnadirClaimAsync(mundo, id, ClaimsCuenta.ValorNo);

        // Act
        DatosUsuarioEstacion? datos = await ObtenerDatosAsync(mundo, id);

        // Assert
        datos!.IndicativoVerificado.Should().BeFalse();
    }

    [Fact]
    public async Task ProveedorDatosUsuario_ClaimSi_MarcaElIndicativoComoVerificado()
    {
        // Arrange
        using MundoCuenta mundo = new();
        string id = await mundo.CrearUsuarioAsync("ea1conv");
        await AnadirClaimAsync(mundo, id, ClaimsCuenta.ValorSi);

        // Act
        DatosUsuarioEstacion? datos = await ObtenerDatosAsync(mundo, id);

        // Assert
        datos!.IndicativoVerificado.Should().BeTrue();
    }

    [Fact]
    public async Task PanelDeLaEstacion_MuestraSinVerificarSoloParaMiembrosConClaimNo()
    {
        // Arrange
        using MundoCuenta mundo = new();
        string propietario = await mundo.CrearUsuarioAsync("ea1prop");
        string miembroSinVerificar = await mundo.CrearUsuarioAsync("ea1mnov");
        string miembroVerificado = await mundo.CrearUsuarioAsync("ea1mver");
        await AnadirClaimAsync(mundo, miembroSinVerificar, ClaimsCuenta.ValorNo);
        await AnadirClaimAsync(mundo, miembroVerificado, ClaimsCuenta.ValorSi);
        await AnadirMiembroAsync(mundo, propietario, miembroSinVerificar, "EA1MNOV");
        await AnadirMiembroAsync(mundo, propietario, miembroVerificado, "EA1MVER");
        using HttpClient cliente = mundo.ClienteConCookies();
        (await MundoCuenta.IniciarSesionAsync(cliente, "ea1prop@ejemplo.test")).Should().BeTrue();

        // Act
        string html = await MundoCuenta.PedirAsync(cliente, "/EstacionCompartida");

        // Assert
        int filaNoVerificada = html.IndexOf("EA1MNOV", StringComparison.Ordinal);
        int filaVerificada = html.IndexOf("EA1MVER", StringComparison.Ordinal);
        filaNoVerificada.Should().BeGreaterThan(0);
        filaVerificada.Should().BeGreaterThan(filaNoVerificada);
        html[filaNoVerificada..filaVerificada].Should().Contain("Sin verificar");
        html[filaVerificada..].Should().NotContain("Sin verificar");
    }

    private static async Task AnadirMiembroAsync(MundoCuenta mundo, string propietario, string usuarioId, string indicativo)
    {
        using IServiceScope ambito = mundo.Services.CreateScope();
        ServicioEstacionCompartida servicio = ambito.ServiceProvider.GetRequiredService<ServicioEstacionCompartida>();
        IRepositorioEstacionCompartida repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioEstacionCompartida>();
        await servicio.HabilitarAsync(propietario, true, AvisosLegales.VersionActual);
        EstacionCompartida estacion = await servicio.ObtenerOCrearAsync(propietario);
        await repositorio.AgregarMiembroAsync(new MiembroEstacion
        {
            Id = Guid.NewGuid(),
            EstacionId = estacion.Id,
            UsuarioId = usuarioId,
            Indicativo = indicativo,
            Rol = RolEstacion.SoloEscucha,
            Estado = EstadoMiembro.Activo,
            LimitesJson = SerializadorLimites.Serializar(LimitesOperador.SinRestricciones)
        });
        await repositorio.GuardarCambiosAsync();
    }

    private static async Task AnadirClaimAsync(MundoCuenta mundo, string id, string valor)
    {
        using IServiceScope ambito = mundo.Services.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        UsuarioRadio usuario = (await usuarios.FindByIdAsync(id))!;
        await usuarios.AddClaimAsync(usuario, new Claim(ClaimsCuenta.IndicativoVerificado, valor));
    }

    private static async Task<DatosUsuarioEstacion?> ObtenerDatosAsync(MundoCuenta mundo, string id)
    {
        using IServiceScope ambito = mundo.Services.CreateScope();
        IProveedorDatosUsuarioEstacion proveedor = ambito.ServiceProvider.GetRequiredService<IProveedorDatosUsuarioEstacion>();
        return await proveedor.ObtenerAsync(id);
    }
}
