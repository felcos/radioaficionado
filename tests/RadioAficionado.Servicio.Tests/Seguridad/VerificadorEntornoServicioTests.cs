using FluentAssertions;
using Microsoft.Extensions.Configuration;
using RadioAficionado.Compartido.Seguridad;
using RadioAficionado.Servicio.Seguridad;

namespace RadioAficionado.Servicio.Tests.Seguridad;

/// <summary>Cierre de la deuda de seguridad: CSP de estilos, escucha fuera de loopback y carpeta de datos en rutas sincronizadas.</summary>
public sealed class VerificadorEntornoServicioTests
{
    // ---------------------------------------------------------------- 4. Escucha fuera de loopback

    [Theory]
    [InlineData("http://localhost:5200")]
    [InlineData("http://127.0.0.1:5200")]
    [InlineData("http://[::1]:5200")]
    [InlineData("http://localhost:5200;http://127.0.0.1:5201")]
    public void UrlsFueraDeLoopback_ConDireccionesLocales_NoDevuelveNada(string urls)
    {
        // Act
        IReadOnlyList<string> expuestas = VerificadorEntornoServicio.UrlsFueraDeLoopback([urls]);

        // Assert
        expuestas.Should().BeEmpty();
    }

    [Theory]
    [InlineData("http://0.0.0.0:5200")]
    [InlineData("http://+:5200")]
    [InlineData("http://*:5200")]
    [InlineData("http://[::]:5200")]
    [InlineData("http://192.168.1.20:5200")]
    [InlineData("http://mi-equipo:5200")]
    public void UrlsFueraDeLoopback_ConComodinesOIpDeRed_LasDevuelve(string url)
    {
        // Act
        IReadOnlyList<string> expuestas = VerificadorEntornoServicio.UrlsFueraDeLoopback([url]);

        // Assert
        expuestas.Should().ContainSingle().Which.Should().Be(url);
    }

    [Fact]
    public void UrlsFueraDeLoopback_ConUnaUrlIlegible_NoLaDaPorSegura()
    {
        // Act
        IReadOnlyList<string> expuestas = VerificadorEntornoServicio.UrlsFueraDeLoopback(["esto no es una url"]);

        // Assert
        expuestas.Should().HaveCount(1);
    }

    [Fact]
    public void EvaluarEscucha_ExpuestoConAccesoRedDesactivado_EsIncoherente()
    {
        // Act
        ResultadoEscucha resultado = VerificadorEntornoServicio.EvaluarEscucha(["http://0.0.0.0:5200"], accesoRedActivo: false);

        // Assert
        resultado.Incoherente.Should().BeTrue();
    }

    [Fact]
    public void EvaluarEscucha_ExpuestoConAccesoRedActivo_EsCoherente()
    {
        // Act
        ResultadoEscucha resultado = VerificadorEntornoServicio.EvaluarEscucha(["http://0.0.0.0:5200"], accesoRedActivo: true);

        // Assert
        resultado.Incoherente.Should().BeFalse();
    }

    [Fact]
    public void EvaluarEscucha_SoloLoopback_EsCoherenteAunqueElAccesoRedEsteDesactivado()
    {
        // Act
        ResultadoEscucha resultado = VerificadorEntornoServicio.EvaluarEscucha(["http://localhost:5200"], accesoRedActivo: false);

        // Assert
        resultado.Incoherente.Should().BeFalse();
    }

    // ---------------------------------------------------------------- 5. Carpeta de datos en ruta sincronizada

    [Theory]
    [InlineData(@"C:\Users\ana\OneDrive\RadioAficionado", "OneDrive")]
    [InlineData(@"C:\Users\ana\OneDrive - Empresa SL\Datos", "OneDrive")]
    [InlineData(@"C:\Users\ana\Dropbox\ham", "Dropbox")]
    [InlineData(@"C:\Users\ana\Google Drive\ham", "Google Drive")]
    [InlineData(@"G:\GoogleDrive\ham", "Google Drive")]
    [InlineData(@"C:\Users\ana\iCloudDrive\ham", "iCloudDrive")]
    public void DetectarRutaSincronizada_ConCarpetaDeNube_DevuelveElServicio(string ruta, string esperado)
    {
        // Act
        string? servicio = VerificadorEntornoServicio.DetectarRutaSincronizada(ruta);

        // Assert
        servicio.Should().Be(esperado);
    }

    [Theory]
    [InlineData(@"C:\Users\ana\AppData\Roaming\RadioAficionado")]
    [InlineData(@"D:\datos\ham")]
    [InlineData(@"C:\Users\ana\Documentos\MiOneDriveNo")]
    public void DetectarRutaSincronizada_ConCarpetaNormal_DevuelveNull(string ruta)
    {
        // Act
        string? servicio = VerificadorEntornoServicio.DetectarRutaSincronizada(ruta);

        // Assert
        servicio.Should().BeNull();
    }

    [Fact]
    public void DetectarRutaSincronizada_ConRaizDeOneDriveDelEntorno_LaReconoceAunqueElNombreNoLoDiga()
    {
        // Act
        string? servicio = VerificadorEntornoServicio.DetectarRutaSincronizada(@"C:\Users\ana\Trabajo\Datos\ham", [@"C:\Users\ana\Trabajo"]);

        // Assert
        servicio.Should().Be("OneDrive");
    }

    [Fact]
    public void DetectarRutaSincronizada_ConRutaVacia_DevuelveNull()
    {
        // Act
        string? servicio = VerificadorEntornoServicio.DetectarRutaSincronizada("  ");

        // Assert
        servicio.Should().BeNull();
    }

    [Fact]
    public void ResolverCarpetaDatos_UsaElAjusteDeConfiguracion()
    {
        // Arrange
        IConfiguration configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ControlRig:CarpetaDatos"] = @"D:\datos\ham" })
            .Build();

        // Act
        string carpeta = VerificadorEntornoServicio.ResolverCarpetaDatos(configuracion);

        // Assert
        carpeta.Should().Be(@"D:\datos\ham");
    }

    // ---------------------------------------------------------------- 1. CSP sin unsafe-inline en estilos

    [Fact]
    public void Csp_StyleSrcNoAdmiteUnsafeInline()
    {
        // Act
        string csp = PoliticaCabecerasSeguridad.ConstruirCsp("abc123");

        // Assert
        csp.Split(';').Select(d => d.Trim()).Single(d => d.StartsWith("style-src", StringComparison.Ordinal)).Should().Be("style-src 'self'");
    }

    [Fact]
    public void Vistas_NoUsanAtributosStyleEnLinea()
    {
        // Arrange
        string src = RaizDeSrc();

        // Act
        List<string> culpables = Directory.EnumerateFiles(Path.Combine(src, "RadioAficionado.Servicio", "Views"), "*.cshtml", SearchOption.AllDirectories)
            .Where(f => TieneAtributoStyle(File.ReadAllText(f)))
            .ToList();

        // Assert
        culpables.Should().BeEmpty("la CSP style-src 'self' bloquea los atributos style en el HTML");
    }

    [Fact]
    public void ScriptsDelServicio_NoGeneranAtributosStyleEnHtml()
    {
        // Arrange
        string js = Path.Combine(RaizDeSrc(), "RadioAficionado.Servicio", "wwwroot", "js");

        // Act
        List<string> culpables = Directory.EnumerateFiles(js, "*.js", SearchOption.AllDirectories)
            .Where(f => TieneAtributoStyle(File.ReadAllText(f)))
            .ToList();

        // Assert
        culpables.Should().BeEmpty("el HTML insertado con innerHTML tampoco admite el atributo style con la CSP actual");
    }

    private static bool TieneAtributoStyle(string texto)
        => System.Text.RegularExpressions.Regex.IsMatch(texto, @"\sstyle\s*=\s*\\?[""']");

    private static string RaizDeSrc()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "RadioAficionado.Servicio")))
        {
            dir = dir.Parent;
        }

        return dir is null ? throw new DirectoryNotFoundException("No se encontro la carpeta src.") : Path.Combine(dir.FullName, "src");
    }
}
