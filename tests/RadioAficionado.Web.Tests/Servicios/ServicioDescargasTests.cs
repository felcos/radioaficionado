using FluentAssertions;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Servicios;

/// <summary>Solo se ofrece lo que existe en disco y con nombre seguro; el sistema recomendado sale del User-Agent.</summary>
public sealed class ServicioDescargasTests : IDisposable
{
    private static readonly string _sha = new('a', 64);
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-desc-" + Guid.NewGuid().ToString("N"));

    public ServicioDescargasTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        Directory.Delete(_carpeta, true);
    }

    private void Manifiesto(string archivosJson)
    {
        File.WriteAllText(Path.Combine(_carpeta, ServicioDescargas.NombreManifiesto), "{\"version\":\"1.0.0\",\"archivos\":" + archivosJson + "}");
    }

    [Fact]
    public void Listar_SinManifiesto_DevuelveVacio()
    {
        // Arrange / Act
        IReadOnlyList<DescargaDisponible> lista = new ServicioDescargas(_carpeta).Listar();

        // Assert
        lista.Should().BeEmpty();
    }

    [Fact]
    public void Listar_FicheroExistente_SeOfreceConSuTamanoReal()
    {
        // Arrange
        File.WriteAllBytes(Path.Combine(_carpeta, "setup.exe"), new byte[1234]);
        Manifiesto("[{\"archivo\":\"setup.exe\",\"sistema\":\"windows\",\"sha256\":\"" + _sha + "\"}]");

        // Act
        IReadOnlyList<DescargaDisponible> lista = new ServicioDescargas(_carpeta).Listar();

        // Assert
        lista.Should().ContainSingle().Which.Should().Be(new DescargaDisponible("windows", "setup.exe", "1.0.0", 1234, _sha));
    }

    [Fact]
    public void Listar_FicheroQueNoExiste_NoSeOfrece()
    {
        // Arrange
        Manifiesto("[{\"archivo\":\"fantasma.exe\",\"sistema\":\"windows\",\"sha256\":\"" + _sha + "\"}]");

        // Act
        IReadOnlyList<DescargaDisponible> lista = new ServicioDescargas(_carpeta).Listar();

        // Assert
        lista.Should().BeEmpty();
    }

    [Theory]
    [InlineData("..\\secreto.txt", "windows", "aaaa")]
    [InlineData("sub/x.exe", "windows", "aaaa")]
    [InlineData("x.exe", "plan9", "aaaa")]
    [InlineData("x.exe", "windows", "no-es-hex")]
    public void Listar_EntradaInsegura_SeDescarta(string archivo, string sistema, string sha)
    {
        // Arrange
        File.WriteAllBytes(Path.Combine(_carpeta, "x.exe"), [1]);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "secreto.txt"), "x");
        Manifiesto("[{\"archivo\":\"" + archivo + "\",\"sistema\":\"" + sistema + "\",\"sha256\":\"" + sha + "\"}]");

        // Act
        IReadOnlyList<DescargaDisponible> lista = new ServicioDescargas(_carpeta).Listar();

        // Assert
        lista.Should().BeEmpty();
    }

    [Fact]
    public void Listar_ManifiestoCorrupto_NoLanzaYDevuelveVacio()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_carpeta, ServicioDescargas.NombreManifiesto), "{ no es json");

        // Act
        IReadOnlyList<DescargaDisponible> lista = new ServicioDescargas(_carpeta).Listar();

        // Assert
        lista.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/130", "windows")]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64) Firefox/130", "linux")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Safari/605", "macos")]
    [InlineData("Mozilla/5.0 (Linux; Android 14) Chrome/130 Mobile", null)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)", null)]
    [InlineData("", null)]
    public void SistemaDelNavegador_UserAgent_DeduceElSistema(string userAgent, string? esperado)
    {
        // Arrange / Act
        string? sistema = ServicioDescargas.SistemaDelNavegador(userAgent);

        // Assert
        sistema.Should().Be(esperado);
    }
}
