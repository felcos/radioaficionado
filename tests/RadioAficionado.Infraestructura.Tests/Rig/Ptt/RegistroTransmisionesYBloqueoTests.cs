using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Ptt;

namespace RadioAficionado.Infraestructura.Tests.Rig.Ptt;

/// <summary>
/// Pruebas del historial de transmisiones (JSON Lines) y de la persistencia del modo bloqueo, con carpeta temporal.
/// </summary>
public sealed class RegistroTransmisionesYBloqueoTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-ptt-" + Guid.NewGuid().ToString("N"));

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

    private static RegistroTransmision Tx(int minuto, MotivoLiberacionPtt causa = MotivoLiberacionPtt.Solicitada, string origen = "local") =>
        new(new DateTimeOffset(2026, 11, 25, 12, minuto % 60, 0, TimeSpan.Zero).AddHours(minuto / 60), 1500, MetodoPttPerfil.TarjetaCm108, origen, causa);

    [Fact]
    public void Registrar_AnotaInicioDuracionMetodoOrigenYCausa()
    {
        // Arrange
        RegistroTransmisionesJsonl registro = new(Path.Combine(_carpeta, "tx.jsonl"));

        // Act
        registro.Registrar(Tx(1, MotivoLiberacionPtt.LimiteDeTiempo, "web"));
        IReadOnlyList<RegistroTransmision> ultimas = registro.Ultimas();

        // Assert
        ultimas.Should().ContainSingle();
        ultimas[0].DuracionMs.Should().Be(1500);
        ultimas[0].Metodo.Should().Be(MetodoPttPerfil.TarjetaCm108);
        ultimas[0].Origen.Should().Be("web");
        ultimas[0].Causa.Should().Be(MotivoLiberacionPtt.LimiteDeTiempo);
    }

    [Fact]
    public void Ultimas_DevuelveLaMasRecientePrimero()
    {
        // Arrange
        RegistroTransmisionesJsonl registro = new(Path.Combine(_carpeta, "tx.jsonl"));
        registro.Registrar(Tx(1));
        registro.Registrar(Tx(3));
        registro.Registrar(Tx(2));

        // Act
        IReadOnlyList<RegistroTransmision> ultimas = registro.Ultimas();

        // Assert
        ultimas.Select(r => r.Inicio.Minute).Should().Equal(3, 2, 1);
    }

    [Fact]
    public void Registrar_ConservaSoloLas500UltimasVisibles()
    {
        // Arrange
        RegistroTransmisionesJsonl registro = new(Path.Combine(_carpeta, "tx.jsonl"));

        // Act
        for (int i = 0; i < 520; i++)
        {
            registro.Registrar(Tx(i));
        }

        // Assert
        IReadOnlyList<RegistroTransmision> ultimas = registro.Ultimas(1000);
        ultimas.Should().HaveCount(500);
        ultimas[0].Inicio.Should().Be(Tx(519).Inicio);
    }

    [Fact]
    public void Registrar_SePersisteYLoLeeOtraInstancia()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "tx.jsonl");
        new RegistroTransmisionesJsonl(ruta).Registrar(Tx(5, MotivoLiberacionPtt.Suspension));

        // Act
        IReadOnlyList<RegistroTransmision> leidas = new RegistroTransmisionesJsonl(ruta).Ultimas();

        // Assert
        leidas.Should().ContainSingle().Which.Causa.Should().Be(MotivoLiberacionPtt.Suspension);
    }

    [Fact]
    public void Ultimas_UnaLineaDanada_NoInvalidaElRestoDelHistorial()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "tx.jsonl");
        new RegistroTransmisionesJsonl(ruta).Registrar(Tx(1));
        File.AppendAllText(ruta, "esto no es json\n");
        new RegistroTransmisionesJsonl(ruta).Registrar(Tx(2));

        // Act
        IReadOnlyList<RegistroTransmision> leidas = new RegistroTransmisionesJsonl(ruta).Ultimas();

        // Assert
        leidas.Should().HaveCount(2);
    }

    [Fact]
    public void Registrar_ConUnaRutaImposible_NoLanza_PorqueUnFalloDeDiscoNoPuedeImpedirSoltarElPtt()
    {
        // Arrange: la "carpeta" es en realidad un archivo.
        Directory.CreateDirectory(_carpeta);
        string archivo = Path.Combine(_carpeta, "ocupado");
        File.WriteAllText(archivo, "x");
        RegistroTransmisionesJsonl registro = new(Path.Combine(archivo, "tx.jsonl"));

        // Act
        Action accion = () => registro.Registrar(Tx(1));

        // Assert
        accion.Should().NotThrow();
    }

    [Fact]
    public void ExportarCsv_LlevaCabeceraYSinDatosDeAcceso()
    {
        // Arrange
        RegistroTransmisionesJsonl registro = new(Path.Combine(_carpeta, "tx.jsonl"));
        registro.Registrar(Tx(1, MotivoLiberacionPtt.Bloqueo, "movil"));

        // Act
        string csv = registro.ExportarCsv();

        // Assert
        string[] lineas = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lineas[0].Should().Be("inicio_utc,duracion_ms,metodo,origen,causa");
        lineas[1].Should().Contain("TarjetaCm108").And.Contain("movil").And.Contain("Bloqueo");
        csv.Should().NotContainEquivalentOf("token").And.NotContainEquivalentOf("clave").And.NotContainEquivalentOf("password");
    }

    [Fact]
    public void ExportarCsv_NeutralizaElOrigenParaQueNoSeaUnaFormulaDeHojaDeCalculo()
    {
        // Arrange
        RegistroTransmisionesJsonl registro = new(Path.Combine(_carpeta, "tx.jsonl"));
        registro.Registrar(Tx(1, origen: "=HIPERVINCULO(\"x\")"));

        // Act
        string csv = registro.ExportarCsv();

        // Assert
        csv.Split('\n')[1].Split(',')[3].Should().StartWith("'");
    }

    // ---------------------------------------------------------------- bloqueo

    [Fact]
    public void Bloqueo_SinArchivo_ArrancaDesbloqueado()
    {
        // Act / Assert
        new AlmacenBloqueoPttJson(Path.Combine(_carpeta, "bloqueo.json")).Cargar().Should().BeFalse();
    }

    [Fact]
    public void Bloqueo_GuardaYConservaElEstadoAlReiniciar()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "bloqueo.json");
        new AlmacenBloqueoPttJson(ruta).Guardar(true, "local");

        // Act
        bool bloqueado = new AlmacenBloqueoPttJson(ruta).Cargar();
        new AlmacenBloqueoPttJson(ruta).Guardar(false, "local");
        bool desbloqueado = new AlmacenBloqueoPttJson(ruta).Cargar();

        // Assert
        bloqueado.Should().BeTrue();
        desbloqueado.Should().BeFalse();
    }

    [Fact]
    public void Bloqueo_ArchivoCorrupto_ArrancaDesbloqueadoSinLanzar()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string ruta = Path.Combine(_carpeta, "bloqueo.json");
        File.WriteAllText(ruta, "{ no es json");

        // Act
        bool bloqueado = new AlmacenBloqueoPttJson(ruta).Cargar();

        // Assert
        bloqueado.Should().BeFalse();
    }
}
