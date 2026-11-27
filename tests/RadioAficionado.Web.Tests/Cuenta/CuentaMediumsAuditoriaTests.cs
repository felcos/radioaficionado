using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Tests.Movil;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>Regresiones de los MEDIUM de la auditoria 2026-11-26 en la Web: limitador de correo, correo sin destinatario o remitente y enumeracion de cuentas por tiempo.</summary>
public sealed class CuentaMediumsAuditoriaTests
{
    [Fact]
    public void Purgar_ColaConEnviosVigentes_NoSePierdeLaCuenta()
    {
        // Arrange
        RelojDePrueba reloj = new();
        LimitadorEnviosCorreo limitador = new(reloj);
        TimeSpan ventana = TimeSpan.FromHours(1);
        limitador.Permitir("vieja-y-reciente", 3, ventana);
        reloj.Avanzar(TimeSpan.FromMinutes(59));
        limitador.Permitir("vieja-y-reciente", 3, ventana);
        limitador.Permitir("vieja-y-reciente", 3, ventana);
        reloj.Avanzar(TimeSpan.FromMinutes(2));
        for (int i = 0; i < LimitadorEnviosCorreo.MaximoClaves; i++)
        {
            limitador.Permitir("relleno:" + i, 1, ventana);
        }

        // Act
        limitador.Permitir("vieja-y-reciente", 3, ventana);
        bool cuarto = limitador.Permitir("vieja-y-reciente", 3, ventana);

        // Assert
        cuarto.Should().BeFalse("la purga no debe olvidar los dos envios vigentes: con el nuevo ya son tres dentro de la ventana");
    }

    [Fact]
    public void Permitir_SuperadoElTopeDeClaves_RechazaClavesNuevasSinCrecerSinLimite()
    {
        // Arrange
        LimitadorEnviosCorreo limitador = new(new RelojDePrueba());
        TimeSpan ventana = TimeSpan.FromHours(1);
        for (int i = 0; i < LimitadorEnviosCorreo.MaximoClaves; i++)
        {
            limitador.Permitir("k:" + i, 1, ventana);
        }

        // Act
        bool nueva = limitador.Permitir("clave-nueva", 1, ventana);

        // Assert
        nueva.Should().BeFalse();
        limitador.Claves.Should().Be(LimitadorEnviosCorreo.MaximoClaves);
    }

    [Fact]
    public void Purgar_ClavesCaducadas_SeLiberanYPermitenNuevas()
    {
        // Arrange
        RelojDePrueba reloj = new();
        LimitadorEnviosCorreo limitador = new(reloj);
        TimeSpan ventana = TimeSpan.FromHours(1);
        for (int i = 0; i < LimitadorEnviosCorreo.MaximoClaves; i++)
        {
            limitador.Permitir("k:" + i, 1, ventana);
        }

        reloj.Avanzar(ventana + TimeSpan.FromSeconds(1));

        // Act
        bool nueva = limitador.Permitir("clave-nueva", 1, ventana);

        // Assert
        nueva.Should().BeTrue();
        limitador.Claves.Should().BeLessThan(10);
    }

    [Fact]
    public async Task EnviarVerificacion_UsuarioSinCorreo_LanzaExcepcionClaraYNoEnvia()
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AddDataProtection();
        servicios.AddSingleton<IEnviadorCorreo, EnviadorCorreoCaptura>();
        servicios.AddSingleton<IOptions<OpcionesCorreo>>(Options.Create(new OpcionesCorreo()));
        servicios.AddSingleton<IStringLocalizer<RecursoWeb>, LocalizadorDePrueba>();
        servicios.AddSingleton<IUserStore<UsuarioRadio>, AlmacenVacio>();
        servicios.AddIdentityCore<UsuarioRadio>().AddDefaultTokenProviders();
        servicios.AddSingleton<IServicioCorreosCuenta, ServicioCorreosCuenta>();
        using ServiceProvider proveedor = servicios.BuildServiceProvider();
        IServicioCorreosCuenta servicio = proveedor.GetRequiredService<IServicioCorreosCuenta>();
        UsuarioRadio sinCorreo = new() { Id = "u1", UserName = "ea1xxx", Indicativo = "EA1XXX", Email = null };

        // Act
        Func<Task> accion = () => servicio.EnviarVerificacionAsync(sinCorreo, (_, _) => "https://x/y");

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>().WithMessage("*correo*");
        proveedor.GetRequiredService<IEnviadorCorreo>().As<EnviadorCorreoCaptura>().Mensajes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "smtp.ejemplo.test")]
    [InlineData("   ", "smtp.ejemplo.test")]
    [InlineData("no-responder@ejemplo.test", null)]
    public async Task EnviadorSmtp_ConfiguracionAMedias_LanzaInvalidOperationEnLugarDeNullReference(string? remitente, string? host)
    {
        // Arrange
        OpcionesCorreo opciones = new();
        opciones.Smtp.Remitente = remitente;
        opciones.Smtp.Host = host;
        EnviadorCorreoSmtp enviador = new(Options.Create(opciones), NullLogger<EnviadorCorreoSmtp>.Instance);

        // Act
        Func<Task> accion = () => enviador.EnviarAsync(new MensajeCorreo("a@ejemplo.test", "Asunto", "Cuerpo", null));

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task OlvideContrasena_CuentaExistente_NoEnviaDentroDeLaPeticionSinoEnSegundoPlano()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea1bgr");
        EjecutorDiferido diferido = null!;
        using WebApplicationFactory<Program> mundoDiferido = mundo.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEjecutorSegundoPlano>();
            s.AddSingleton<IEjecutorSegundoPlano>(p => diferido = ActivatorUtilities.CreateInstance<EjecutorDiferido>(p));
        }));
        using HttpClient cliente = ClienteConCookies(mundoDiferido);

        // Act
        (_, string cuerpo, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena",
            new Dictionary<string, string> { ["Email"] = "ea1bgr@ejemplo.test" });
        int pendientesTrasLaPeticion = diferido.Pendientes;
        int enviadosTrasLaPeticion = mundo.Correo.Mensajes.Count;
        await diferido.EjecutarTodosAsync();

        // Assert
        cuerpo.Should().NotBeNullOrWhiteSpace();
        pendientesTrasLaPeticion.Should().Be(1);
        enviadosTrasLaPeticion.Should().Be(0, "el envio no forma parte del tiempo de respuesta");
        mundo.Correo.Mensajes.Should().ContainSingle().Which.Destinatario.Should().Be("ea1bgr@ejemplo.test");
        MundoCuenta.RutaDelEnlace(mundo.Correo.Mensajes[0]).Should().Contain("usuarioId=").And.Contain("token=");
    }

    [Fact]
    public async Task OlvideContrasena_CuentaInexistente_NoEncolaNadaYRespondeIgual()
    {
        // Arrange
        using MundoCuenta mundo = new();
        EjecutorDiferido diferido = null!;
        using WebApplicationFactory<Program> mundoDiferido = mundo.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEjecutorSegundoPlano>();
            s.AddSingleton<IEjecutorSegundoPlano>(p => diferido = ActivatorUtilities.CreateInstance<EjecutorDiferido>(p));
        }));
        using HttpClient cliente = ClienteConCookies(mundoDiferido);

        // Act
        (System.Net.HttpStatusCode estado, _, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena",
            new Dictionary<string, string> { ["Email"] = "nadie@ejemplo.test" });

        // Assert
        estado.Should().Be(System.Net.HttpStatusCode.OK);
        diferido.Pendientes.Should().Be(0);
    }

    [Fact]
    public async Task IniciarSesion_CorreoInexistente_CalculaUnHashFicticioParaIgualarTiempos()
    {
        // Arrange
        ContadorHasher contador = new();
        using MundoCuenta mundo = new();
        using WebApplicationFactory<Program> conContador = mundo.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IPasswordHasher<UsuarioRadio>>();
            s.AddSingleton<IPasswordHasher<UsuarioRadio>>(contador);
        }));
        using HttpClient cliente = ClienteConCookies(conContador);

        // Act
        bool entro = await MundoCuenta.IniciarSesionAsync(cliente, "nadie@ejemplo.test");

        // Assert
        entro.Should().BeFalse();
        contador.Verificaciones.Should().BeGreaterThanOrEqualTo(1, "un correo inexistente debe costar lo mismo que uno real");
    }

    private static HttpClient ClienteConCookies(WebApplicationFactory<Program> fabrica) => fabrica.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("https://localhost")
    });

    private sealed class ContadorHasher : IPasswordHasher<UsuarioRadio>
    {
        private readonly PasswordHasher<UsuarioRadio> _real = new();
        private int _verificaciones;

        public int Verificaciones => _verificaciones;

        public string HashPassword(UsuarioRadio user, string password) => _real.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(UsuarioRadio user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref _verificaciones);
            return _real.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    private sealed class LocalizadorDePrueba : IStringLocalizer<RecursoWeb>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name + " {0}", arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class AlmacenVacio : IUserStore<UsuarioRadio>
    {
        public void Dispose()
        {
        }

        public Task<string> GetUserIdAsync(UsuarioRadio user, CancellationToken cancellationToken) => Task.FromResult(user.Id);

        public Task<string?> GetUserNameAsync(UsuarioRadio user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);

        public Task SetUserNameAsync(UsuarioRadio user, string? userName, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string?> GetNormalizedUserNameAsync(UsuarioRadio user, CancellationToken cancellationToken) => Task.FromResult(user.NormalizedUserName);

        public Task SetNormalizedUserNameAsync(UsuarioRadio user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IdentityResult> CreateAsync(UsuarioRadio user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);

        public Task<IdentityResult> UpdateAsync(UsuarioRadio user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);

        public Task<IdentityResult> DeleteAsync(UsuarioRadio user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);

        public Task<UsuarioRadio?> FindByIdAsync(string userId, CancellationToken cancellationToken) => Task.FromResult<UsuarioRadio?>(null);

        public Task<UsuarioRadio?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => Task.FromResult<UsuarioRadio?>(null);
    }
}
