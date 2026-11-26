using System.Text;
using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Seguridad;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del almacén de credenciales cifradas (Data Protection) en una carpeta de usuario.
/// </summary>
public sealed class AlmacenCredencialesProtegidoTests : IDisposable
{
    private const string SecretoDePrueba = "Sup3r-Secreta_#2025!";

    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-tests-almacen-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    [Fact]
    public async Task ObtenerAsync_TrasGuardar_DevuelveElSecretoOriginal()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);

        // Act
        string? recuperado = await almacen.ObtenerAsync(ServicioExterno.LoTW, "EA4ABC", "password");

        // Assert
        recuperado.Should().Be(SecretoDePrueba);
    }

    [Fact]
    public async Task GuardarAsync_ConSecreto_NingunFicheroContieneElTextoEnClaro()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);

        // Act
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);

        // Assert
        bool aparece = Directory
            .EnumerateFiles(_carpeta, "*", SearchOption.AllDirectories)
            .Any(f => ContieneTexto(File.ReadAllBytes(f), SecretoDePrueba));
        aparece.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarAsync_ConSecreto_CreaElFicheroEnLaCarpetaIndicada()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);

        // Act
        await almacen.GuardarAsync(ServicioExterno.EQsl, "EA4ABC", "password", SecretoDePrueba);

        // Assert
        File.Exists(Path.Combine(_carpeta, "credenciales.dat")).Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerAsync_ConCuentaDistinta_DevuelveNulo()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);

        // Act
        string? recuperado = await almacen.ObtenerAsync(ServicioExterno.LoTW, "EA4XYZ", "password");

        // Assert
        recuperado.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerAsync_ConServicioDistinto_DevuelveNulo()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);

        // Act
        string? recuperado = await almacen.ObtenerAsync(ServicioExterno.EQsl, "EA4ABC", "password");

        // Assert
        recuperado.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerAsync_ConIndicativoEnMinusculas_EncuentraElSecreto()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);

        // Act
        string? recuperado = await almacen.ObtenerAsync(ServicioExterno.LoTW, "ea4abc", "PASSWORD");

        // Assert
        recuperado.Should().Be(SecretoDePrueba);
    }

    [Fact]
    public async Task GuardarAsync_ConSecretoExistente_LoReemplaza()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", "primera");

        // Act
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", "segunda");

        // Assert
        (await almacen.ObtenerAsync(ServicioExterno.LoTW, "EA4ABC", "password")).Should().Be("segunda");
    }

    [Fact]
    public async Task ObtenerAsync_ConOtraInstanciaSobreLaMismaCarpeta_RecuperaElSecreto()
    {
        // Arrange
        using (AlmacenCredencialesProtegido primero = new(_carpeta))
        {
            await primero.GuardarAsync(ServicioExterno.ClubLog, "a@b.com", "password", SecretoDePrueba);
        }

        using AlmacenCredencialesProtegido segundo = new(_carpeta);

        // Act
        string? recuperado = await segundo.ObtenerAsync(ServicioExterno.ClubLog, "a@b.com", "password");

        // Assert
        recuperado.Should().Be(SecretoDePrueba);
    }

    [Fact]
    public async Task EliminarAsync_ConSecretoExistente_DevuelveVerdadero()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);

        // Act
        bool eliminado = await almacen.EliminarAsync(ServicioExterno.LoTW, "EA4ABC", "password");

        // Assert
        eliminado.Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerAsync_TrasEliminar_DevuelveNulo()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);
        await almacen.EliminarAsync(ServicioExterno.LoTW, "EA4ABC", "password");

        // Act
        string? recuperado = await almacen.ObtenerAsync(ServicioExterno.LoTW, "EA4ABC", "password");

        // Assert
        recuperado.Should().BeNull();
    }

    [Fact]
    public async Task EliminarAsync_ConSecretoInexistente_DevuelveFalso()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);

        // Act
        bool eliminado = await almacen.EliminarAsync(ServicioExterno.LoTW, "EA4ABC", "password");

        // Assert
        eliminado.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerAsync_ConFicheroCorrupto_DevuelveNuloSinLanzar()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await File.WriteAllTextAsync(Path.Combine(_carpeta, "credenciales.dat"), "esto no es json {{{");

        // Act
        string? recuperado = await almacen.ObtenerAsync(ServicioExterno.LoTW, "EA4ABC", "password");

        // Assert
        recuperado.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerAsync_ConValorCopiadoAOtraEntrada_NoLoDescifra()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);
        await almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", SecretoDePrueba);
        string ruta = Path.Combine(_carpeta, "credenciales.dat");
        Dictionary<string, string> datos = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(ruta))!;
        string cifrado = datos.Values.Single();
        datos["EQsl|EA4ABC|password"] = cifrado;
        await File.WriteAllTextAsync(ruta, JsonSerializer.Serialize(datos));

        // Act
        string? recuperado = await almacen.ObtenerAsync(ServicioExterno.EQsl, "EA4ABC", "password");

        // Assert
        recuperado.Should().BeNull();
    }

    [Fact]
    public async Task GuardarAsync_ConSecretoVacio_LanzaExcepcion()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);

        // Act
        Func<Task> accion = () => almacen.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", string.Empty);

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GuardarAsync_ConCuentaVacia_LanzaExcepcion()
    {
        // Arrange
        using AlmacenCredencialesProtegido almacen = new(_carpeta);

        // Act
        Func<Task> accion = () => almacen.GuardarAsync(ServicioExterno.LoTW, " ", "password", "x");

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void ObtenerCarpetaPorDefecto_DevuelveUnaRutaFueraDelRepositorio()
    {
        // Act
        string carpeta = AlmacenCredencialesProtegido.ObtenerCarpetaPorDefecto();

        // Assert
        carpeta.Should().EndWith(Path.Combine("RadioAficionado", "seguridad"));
    }

    private static bool ContieneTexto(byte[] contenido, string texto)
    {
        string comoUtf8 = Encoding.UTF8.GetString(contenido);
        string comoUtf16 = Encoding.Unicode.GetString(contenido);
        return comoUtf8.Contains(texto, StringComparison.Ordinal) || comoUtf16.Contains(texto, StringComparison.Ordinal);
    }
}
