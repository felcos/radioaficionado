using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Backup;

namespace RadioAficionado.Infraestructura.Tests.Correo;

/// <summary>Punto de extension de fuentes opt-in de <see cref="ServicioBackup"/> (el buzon de correo de radio entra por aqui).</summary>
public sealed class ServicioBackupFuentesTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "ra-backup-" + Guid.NewGuid().ToString("N"));
    private readonly string _datos;
    private readonly string _backups;

    public ServicioBackupFuentesTests()
    {
        _datos = Path.Combine(_raiz, "datos");
        _backups = Path.Combine(_raiz, "backups");
        Directory.CreateDirectory(_datos);
        File.WriteAllText(Path.Combine(_datos, "configuracion.json"), "{}");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_raiz, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    private static Mock<IFuenteBackup> Fuente(bool habilitada, int ficheros = 1, string aviso = "clave_cifrado_aparte")
    {
        Mock<IFuenteBackup> fuente = new();
        fuente.SetupGet(f => f.Nombre).Returns("correo");
        fuente.Setup(f => f.Habilitada()).Returns(habilitada);
        fuente.Setup(f => f.CopiarAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string destino, CancellationToken _) =>
            {
                Directory.CreateDirectory(destino);
                File.WriteAllText(Path.Combine(destino, "correo.db"), "x");
                return Task.FromResult<(int, IReadOnlyList<string>)>((ficheros, new[] { aviso }));
            });
        return fuente;
    }

    [Fact]
    public async Task CrearBackup_FuenteDesactivada_NoEntraEnLaCopia()
    {
        // Arrange
        Mock<IFuenteBackup> fuente = Fuente(habilitada: false);
        ServicioBackup servicio = new(_datos, _backups, NullLogger<ServicioBackup>.Instance, [fuente.Object]);

        // Act
        ResultadoBackup resultado = await servicio.CrearBackupAsync();

        // Assert
        resultado.Exitoso.Should().BeTrue();
        Directory.Exists(Path.Combine(resultado.RutaArchivo, "correo")).Should().BeFalse();
        fuente.Verify(f => f.CopiarAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CrearBackup_FuenteActivada_SeIncluyeYAvisaDeLaClave()
    {
        // Arrange
        ServicioBackup servicio = new(_datos, _backups, NullLogger<ServicioBackup>.Instance, [Fuente(habilitada: true).Object]);

        // Act
        ResultadoBackup resultado = await servicio.CrearBackupAsync();

        // Assert
        File.Exists(Path.Combine(resultado.RutaArchivo, "correo", "correo.db")).Should().BeTrue();
        resultado.Mensaje.Should().Contain("clave_cifrado_aparte");
    }

    [Fact]
    public async Task CrearBackup_FuenteQueFalla_NoTumbaLaCopiaPrincipal()
    {
        // Arrange
        Mock<IFuenteBackup> rota = new();
        rota.SetupGet(f => f.Nombre).Returns("rota");
        rota.Setup(f => f.Habilitada()).Returns(true);
        rota.Setup(f => f.CopiarAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("disco"));
        ServicioBackup servicio = new(_datos, _backups, NullLogger<ServicioBackup>.Instance, [rota.Object]);

        // Act
        ResultadoBackup resultado = await servicio.CrearBackupAsync();

        // Assert
        resultado.Exitoso.Should().BeTrue();
        File.Exists(Path.Combine(resultado.RutaArchivo, "configuracion.json")).Should().BeTrue();
        resultado.Mensaje.Should().Contain("rota: error");
    }

    [Fact]
    public async Task CrearBackup_SinFuentes_ComportamientoOriginalIntacto()
    {
        // Arrange
        ServicioBackup servicio = new(_datos, _backups, NullLogger<ServicioBackup>.Instance);

        // Act
        ResultadoBackup resultado = await servicio.CrearBackupAsync();

        // Assert
        resultado.Exitoso.Should().BeTrue();
        resultado.Mensaje.Should().Be("Backup creado: 1 archivo(s) respaldados.");
    }
}
