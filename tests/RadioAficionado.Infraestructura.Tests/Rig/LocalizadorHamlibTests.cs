using FluentAssertions;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de <see cref="LocalizadorHamlib"/> (deteccion de Hamlib instalado) con carpetas temporales.
/// </summary>
public sealed class LocalizadorHamlibTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-hamlib-" + Guid.NewGuid().ToString("N"));

    private static string Extension => OperatingSystem.IsWindows() ? ".exe" : string.Empty;

    private void CrearEjecutable(string nombre)
    {
        Directory.CreateDirectory(_carpeta);
        File.WriteAllText(Path.Combine(_carpeta, nombre + Extension), "no es un ejecutable real");
    }

    [Fact]
    public void Localizar_VariableDeEntornoConRigctld_LaEncuentra()
    {
        // Arrange
        CrearEjecutable("rigctld");
        CrearEjecutable("rigctl");
        LocalizadorHamlib localizador = new(null, nombre => nombre == LocalizadorHamlib.VariableDirectorio ? _carpeta : null, incluirHabituales: false);

        // Act
        InstalacionHamlib? instalacion = localizador.Localizar();

        // Assert
        instalacion.Should().NotBeNull();
        instalacion!.RutaRigctld.Should().Be(Path.Combine(_carpeta, "rigctld" + Extension));
        instalacion.RutaRigctl.Should().Be(Path.Combine(_carpeta, "rigctl" + Extension));
        instalacion.Origen.Should().Contain(LocalizadorHamlib.VariableDirectorio);
    }

    [Fact]
    public void Localizar_CopiaDeWsjtxConSufijo_LaEncuentra()
    {
        // Arrange
        CrearEjecutable("rigctld-wsjtx");
        CrearEjecutable("rigctl-wsjtx");
        LocalizadorHamlib localizador = new(new[] { (_carpeta, "carpeta de prueba") }, _ => null, incluirHabituales: false);

        // Act
        InstalacionHamlib? instalacion = localizador.Localizar();

        // Assert
        instalacion.Should().NotBeNull();
        instalacion!.RutaRigctld.Should().EndWith("rigctld-wsjtx" + Extension);
    }

    [Fact]
    public void Localizar_SoloRigctldSinRigctl_DevuelveRigctlNull()
    {
        // Arrange
        CrearEjecutable("rigctld");
        LocalizadorHamlib localizador = new(new[] { (_carpeta, "carpeta de prueba") }, _ => null, incluirHabituales: false);

        // Act
        InstalacionHamlib? instalacion = localizador.Localizar();

        // Assert
        instalacion.Should().NotBeNull();
        instalacion!.RutaRigctl.Should().BeNull();
    }

    [Fact]
    public void Localizar_CarpetaSinHamlib_DevuelveNull()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        LocalizadorHamlib localizador = new(new[] { (_carpeta, "vacia") }, _ => null, incluirHabituales: false);

        // Act & Assert
        localizador.Localizar().Should().BeNull();
    }

    [Fact]
    public void Localizar_CarpetaInexistente_DevuelveNullSinLanzar()
    {
        // Arrange
        LocalizadorHamlib localizador = new(new[] { (Path.Combine(_carpeta, "no-existe"), "inexistente") }, _ => null, incluirHabituales: false);

        // Act & Assert
        localizador.Localizar().Should().BeNull();
    }

    [Fact]
    public void Localizar_EnElPath_LaEncuentra()
    {
        // Arrange
        CrearEjecutable("rigctld");
        LocalizadorHamlib localizador = new(null, nombre => nombre == "PATH" ? _carpeta : null, incluirHabituales: true);

        // Act
        InstalacionHamlib? instalacion = localizador.Localizar();

        // Assert
        instalacion.Should().NotBeNull();
        instalacion!.Origen.Should().Contain("PATH");
    }

    [Fact]
    public void Localizar_SegundaLlamada_UsaElResultadoGuardado()
    {
        // Arrange
        CrearEjecutable("rigctld");
        LocalizadorHamlib localizador = new(new[] { (_carpeta, "prueba") }, _ => null, incluirHabituales: false);
        InstalacionHamlib? primera = localizador.Localizar();
        Directory.Delete(_carpeta, true);

        // Act
        InstalacionHamlib? segunda = localizador.Localizar();

        // Assert
        segunda.Should().BeSameAs(primera);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_carpeta))
            {
                Directory.Delete(_carpeta, true);
            }
        }
        catch (IOException)
        {
            // Limpieza de temporales: no es critico.
        }
    }
}
