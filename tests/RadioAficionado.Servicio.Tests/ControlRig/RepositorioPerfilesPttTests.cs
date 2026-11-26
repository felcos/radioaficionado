using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Persistencia de los ajustes de PTT dentro del perfil: ida y vuelta sin perdidas y lectura de archivos anteriores al bloque.
/// </summary>
public sealed class RepositorioPerfilesPttTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-perfiles-ptt-" + Guid.NewGuid().ToString("N"));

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
            // Limpieza de temporales.
        }
    }

    [Fact]
    public async Task GuardarYLeer_ConservaTodosLosAjustesDePtt()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "perfiles-radio.json");
        ConfiguracionPtt ptt = new()
        {
            Dispositivo = "hid-7", PinTarjeta = 4, ChipGpio = "gpiochip4", LineaGpio = 27, PolaridadInvertida = true,
            RetardoPrevioMs = 90, ColaMs = 40, LimiteSegundos = 75, DeteccionPttPegado = true
        };
        PerfilRadio perfil = EntornoConexionRig.PerfilHamlib("PTT") with { MetodoPtt = MetodoPttPerfil.TarjetaCm108, Ptt = ptt };
        await new RepositorioPerfilesRadioJson(ruta).GuardarAsync(perfil);

        // Act
        PerfilRadio? leido = await new RepositorioPerfilesRadioJson(ruta).ObtenerAsync(perfil.Id);

        // Assert
        leido.Should().NotBeNull();
        leido!.MetodoPtt.Should().Be(MetodoPttPerfil.TarjetaCm108);
        leido.Ptt.Should().Be(ptt);
    }

    [Fact]
    public async Task Leer_UnArchivoAnteriorSinElBloquePtt_DaLosValoresPorDefectoYConservaElMetodo()
    {
        // Arrange: formato guardado antes de este PRP (campos planos metodoPtt y puertoPtt, sin "ptt").
        Directory.CreateDirectory(_carpeta);
        string ruta = Path.Combine(_carpeta, "perfiles-radio.json");
        Guid id = Guid.NewGuid();
        string json = "{\"version\":1,\"perfiles\":[{\"id\":\"" + id + "\",\"nombre\":\"Antiguo\",\"fabricante\":\"Yaesu\",\"nombreModelo\":\"FT-891\","
            + "\"idModeloHamlib\":1036,\"puerto\":\"COM3\",\"baudios\":38400,\"metodoPtt\":\"Rts\",\"puertoPtt\":\"COM4\",\"estado\":\"Aprobado\"}]}";
        await File.WriteAllTextAsync(ruta, json);

        // Act
        PerfilRadio? leido = await new RepositorioPerfilesRadioJson(ruta).ObtenerAsync(id);

        // Assert
        leido.Should().NotBeNull();
        leido!.MetodoPtt.Should().Be(MetodoPttPerfil.Rts);
        leido.PuertoPtt.Should().Be("COM4");
        leido.Ptt.Should().Be(ConfiguracionPtt.PorDefecto);
    }

    [Fact]
    public async Task GuardarYLeer_ElArchivoNoContieneLosIntervalosCalculados()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "perfiles-radio.json");
        await new RepositorioPerfilesRadioJson(ruta).GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        string contenido = await File.ReadAllTextAsync(ruta);

        // Assert
        contenido.Should().Contain("\"Ptt\"").And.Contain("LimiteSegundos");
        contenido.Should().NotContain("\"RetardoPrevio\":").And.NotContain("\"Cola\":").And.NotContain("\"Limite\":");
    }
}
