using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Middleware;
using RadioAficionado.Web.Servicios.Movil;
using RadioAficionado.Web.Tests.Idiomas;
using RadioAficionado.Web.Tests.Movil;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>Revision 2026-11-27, hallazgos bajos: proxies por CIDR (L6), anillo de claves (L8), origen del hub (L12), cache de estado de estacion (L12) y token de SDR (L10).</summary>
public sealed class BajosRevision20261127Tests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-bajos-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, recursive: true);
        }
        catch (IOException)
        {
            // Carpeta temporal: limpieza de mejor esfuerzo.
        }
    }

    // ------------------------------------------------------------- L6 proxies

    [Fact]
    public void ProxiesReenviados_RangoCidr_SeAnadeComoRedConfiable()
    {
        // Arrange
        ForwardedHeadersOptions opciones = new();
        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Proxy:Confiables:0"] = "172.17.0.0/16",
            ["Proxy:Confiables:1"] = "10.9.9.9",
            ["Proxy:Confiables:2"] = "300.1.1.1/8"
        }).Build();

        // Act
        ProxiesReenviados.Configurar(opciones, configuracion);

        // Assert
        opciones.KnownIPNetworks.Should().ContainSingle().Which.Contains(IPAddress.Parse("172.17.5.4")).Should().BeTrue();
        opciones.KnownProxies.Should().Contain(IPAddress.Parse("10.9.9.9"));
    }

    // ------------------------------------------------------- L8 anillo de claves

    [Fact]
    public void PrepararCarpeta_ConFicherosAjenos_NoEsDedicada()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        File.WriteAllText(Path.Combine(_carpeta, "key-1234.xml"), "<key/>");
        File.WriteAllText(Path.Combine(_carpeta, "ajustes-correo.protegido"), "x");
        DirectoryInfo propia = new(_carpeta);
        bool dedicadaAntes = ConfiguracionDataProtectionWeb.EsCarpetaDedicada(propia);
        File.WriteAllText(Path.Combine(_carpeta, "appsettings.json"), "{}");

        // Act
        bool dedicadaDespues = ConfiguracionDataProtectionWeb.EsCarpetaDedicada(propia);

        // Assert
        dedicadaAntes.Should().BeTrue();
        dedicadaDespues.Should().BeFalse("una carpeta con la configuracion de la aplicacion no se toca");
    }

    [Fact]
    public void PrepararCarpeta_CarpetaAjenaYaExistente_ConservaSusPermisos()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(_carpeta);
        File.WriteAllText(Path.Combine(_carpeta, "appsettings.json"), "{}");
        UnixFileMode compartido = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        File.SetUnixFileMode(_carpeta, compartido);

        // Act
        ConfiguracionDataProtectionWeb.PrepararCarpeta(_carpeta);

        // Assert
        File.GetUnixFileMode(_carpeta).Should().Be(compartido);
    }

    [Fact]
    public void AnilloDeClaves_ConCertificadoConfigurado_GuardaLasClavesCifradas()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string rutaClaves = Path.Combine(_carpeta, "claves");
        string rutaPfx = Path.Combine(_carpeta, "anillo.pfx");
        using (RSA rsa = RSA.Create(2048))
        {
            CertificateRequest peticion = new("CN=RadioAficionado.Pruebas", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using X509Certificate2 autofirmado = peticion.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
            File.WriteAllBytes(rutaPfx, autofirmado.Export(X509ContentType.Pfx, "clave-de-prueba"));
        }

        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ConfiguracionDataProtectionWeb.ClaveRuta] = rutaClaves,
            [ConfiguracionDataProtectionWeb.ClaveCertificado] = rutaPfx,
            [ConfiguracionDataProtectionWeb.ClaveCertificadoContrasena] = "clave-de-prueba"
        }).Build();
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarDataProtectionWeb(configuracion);
        using ServiceProvider proveedor = servicios.BuildServiceProvider();

        // Act
        IDataProtector protector = proveedor.GetRequiredService<IDataProtectionProvider>().CreateProtector("prueba");
        string cifrado = protector.Protect("secreto");
        string xml = string.Concat(Directory.GetFiles(rutaClaves, "key-*.xml").Select(File.ReadAllText));

        // Assert
        protector.Unprotect(cifrado).Should().Be("secreto");
        xml.Should().Contain("EncryptedData").And.Contain("encryptedSecret").And.NotContain("masterKey");
    }

    [Fact]
    public void AnilloDeClaves_SinCertificado_SigueFuncionandoComoAntes()
    {
        // Arrange
        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ConfiguracionDataProtectionWeb.ClaveRuta] = Path.Combine(_carpeta, "claves-claro")
        }).Build();
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarDataProtectionWeb(configuracion);
        using ServiceProvider proveedor = servicios.BuildServiceProvider();

        // Act
        string cifrado = proveedor.GetRequiredService<IDataProtectionProvider>().CreateProtector("p").Protect("x");

        // Assert
        cifrado.Should().NotBeNullOrWhiteSpace();
    }

    // ------------------------------------------------------------ L12 origen del hub

    [Theory]
    [InlineData("https://ham.felcos.es", "localhost:5700", "ham.felcos.es;localhost;127.0.0.1", true)]
    [InlineData("https://evil.example", "localhost:5700", "ham.felcos.es;localhost;127.0.0.1", false)]
    [InlineData("https://evil.example", "localhost:5700", "*", false)]
    [InlineData("https://sub.felcos.es", "localhost:5700", "*.felcos.es", false)]
    [InlineData("https://ham.felcos.es", "ham.felcos.es", null, true)]
    public void ComprobadorOrigenHub_SinHostReenviado_UsaLaListaExplicitaDeAllowedHosts(string origen, string host, string? allowedHosts, bool esperado)
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AllowedHosts"] = allowedHosts }).Build());
        using ServiceProvider proveedor = servicios.BuildServiceProvider();
        DefaultHttpContext http = new() { RequestServices = proveedor };
        http.Request.Host = new HostString(host);
        http.Request.Headers.Origin = origen;

        // Act
        bool permitido = ComprobadorOrigenHub.Permitido(http);

        // Assert
        permitido.Should().Be(esperado);
    }

    // ------------------------------------------------- L12 cache de estado de estacion

    private static EstadoEstacionDto Estado(string id) => new(id, [], false, null, false, true, false, []);

    [Fact]
    public void ReservarPeticionFresca_DosSeguidas_SoloLaPrimeraEnviaOrden()
    {
        // Arrange
        RelojDePrueba reloj = new();
        CacheEstadoEstacion cache = new(reloj);

        // Act
        bool primera = cache.ReservarPeticionFresca("ana");
        bool segunda = cache.ReservarPeticionFresca("ana");
        bool otraEstacion = cache.ReservarPeticionFresca("luis");
        reloj.Avanzar(CacheEstadoEstacion.IntervaloMinimoEntrePeticiones + TimeSpan.FromMilliseconds(1));
        bool pasadoElIntervalo = cache.ReservarPeticionFresca("ana");

        // Assert
        (primera, segunda, otraEstacion, pasadoElIntervalo).Should().Be((true, false, true, true));
    }

    [Fact]
    public void Guardar_ConLaCacheLlena_ExpulsaLaMasAntiguaYAdmiteLaNueva()
    {
        // Arrange
        RelojDePrueba reloj = new();
        CacheEstadoEstacion cache = new(reloj);
        cache.Guardar("la-mas-antigua", Estado("a"));
        for (int i = 0; i < 9_999; i++)
        {
            reloj.Avanzar(TimeSpan.FromMilliseconds(1));
            cache.Guardar("e" + i, Estado("e"));
        }

        // Act
        reloj.Avanzar(TimeSpan.FromMilliseconds(1));
        cache.Guardar("nueva", Estado("n"));

        // Assert
        cache.Obtener("nueva").Should().NotBeNull();
        cache.Obtener("la-mas-antigua").Should().BeNull();
        cache.Obtener("e5000").Should().NotBeNull();
    }

    // ------------------------------------------------------------ L10 token del SDR

    [Fact]
    public void SdrInvitado_NoLeeElTokenDeLaConsulta()
    {
        // Arrange
        string js = File.ReadAllText(RutasRepositorio.De("src", "RadioAficionado.Web", "wwwroot", "js", "sdrInvitado.js"));

        // Assert: el unico `get('token')` es el del fragmento; la consulta solo se limpia.
        System.Text.RegularExpressions.Regex.Matches(js, @"\.get\('token'\)").Should().HaveCount(1);
        js.Should().Contain("fragmento.get('token')");
        js.Should().NotContain("consulta.get('token')");
    }
}
