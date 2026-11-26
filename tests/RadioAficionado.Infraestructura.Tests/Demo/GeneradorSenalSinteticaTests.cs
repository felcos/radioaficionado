using FluentAssertions;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Sintetico;

namespace RadioAficionado.Infraestructura.Tests.Demo;

/// <summary>Codificador de tonos de pruebas: reparte tonos de forma determinista a partir del texto (no necesita ft8code).</summary>
internal sealed class CodificadorTonosFalso : ICodificadorTonos
{
    public CodificadorTonosFalso(bool disponible = true) => Disponibilidad = disponible ? EstadoDisponibilidad.Si : EstadoDisponibilidad.No("falso_no_disponible");

    public EstadoDisponibilidad Disponibilidad { get; }

    public int Llamadas { get; private set; }

    public Task<IReadOnlyList<int>?> CodificarAsync(ModoOperacion modo, string mensaje, CancellationToken ct = default)
    {
        Llamadas++;
        int semilla = mensaje.Aggregate(17, (h, c) => unchecked((h * 31) + c));
        IReadOnlyList<int>? tonos = Enumerable.Range(0, 79).Select(i => Math.Abs(unchecked(semilla + (i * 7))) % 8).ToList();
        return Task.FromResult(tonos);
    }
}

/// <summary>Generador de audio de la demo: determinista, con ruido calibrado y con respaldo sin audio.</summary>
public sealed class GeneradorSenalSinteticaTests
{
    private static PeriodoDemo Periodo(long indice = 0, bool interferencia = false) =>
        new(indice, new List<SenalDemo> { new("K1ABC", "FN42", 1000, -5, 0.2, "CQ K1ABC FN42"), new("W9XYZ", "EN52", 1800, -10, 0.1, "K1ABC W9XYZ -07") }, interferencia, 1.0);

    [Fact]
    public async Task GenerarPeriodoAsync_Ft8ConCodificador_Produce15SegundosA12000Hz()
    {
        // Arrange
        GeneradorSenalSintetica generador = new(new CodificadorTonosFalso());

        // Act
        short[]? pcm = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(), 42);

        // Assert
        pcm.Should().NotBeNull();
        pcm!.Length.Should().Be(15 * 12000);
        pcm.Should().Contain(m => Math.Abs(m) > 3000);
    }

    [Fact]
    public async Task GenerarPeriodoAsync_MismaSemillaYPeriodo_EsIdenticoBitABit()
    {
        // Arrange
        GeneradorSenalSintetica generador = new(new CodificadorTonosFalso());

        // Act
        short[]? a = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(3), 42);
        short[]? b = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(3), 42);
        short[]? otra = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(3), 43);

        // Assert
        b.Should().Equal(a);
        otra.Should().NotEqual(a);
    }

    [Fact]
    public async Task GenerarPeriodoAsync_ConInterferencia_AnadeUnaPortadoraContinua()
    {
        // Arrange
        GeneradorSenalSintetica generador = new(new CodificadorTonosFalso());

        // Act
        short[]? sin = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(1, false), 7);
        short[]? con = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(1, true), 7);

        // Assert
        con.Should().NotEqual(sin);
    }

    [Fact]
    public async Task GenerarPeriodoAsync_SinCodificador_DevuelveNuloYDisponibilidadNegativa()
    {
        // Arrange
        GeneradorSenalSintetica generador = new(null);

        // Act
        short[]? pcm = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(), 1);

        // Assert
        pcm.Should().BeNull();
        generador.Disponibilidad(ModoOperacion.FT8).Disponible.Should().BeFalse();
        generador.Disponibilidad(ModoOperacion.FT8).Motivo.Should().Be("codificador_no_instalado");
    }

    [Fact]
    public async Task GenerarPeriodoAsync_CodificadorNoDisponibleOModoSinGenerador_DevuelveNulo()
    {
        // Arrange
        GeneradorSenalSintetica noDisponible = new(new CodificadorTonosFalso(false));
        GeneradorSenalSintetica disponible = new(new CodificadorTonosFalso());

        // Act
        short[]? a = await noDisponible.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(), 1);
        short[]? b = await disponible.GenerarPeriodoAsync(ModoOperacion.FT4, Periodo(), 1);

        // Assert
        a.Should().BeNull();
        b.Should().BeNull();
        disponible.Disponibilidad(ModoOperacion.FT4).Motivo.Should().Be("sin_codificador_para_el_modo");
    }

    [Fact]
    public async Task GenerarPeriodoAsync_ElMismoMensajeSeCodificaUnaSolaVez()
    {
        // Arrange
        CodificadorTonosFalso codificador = new();
        GeneradorSenalSintetica generador = new(codificador);

        // Act
        await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(1), 1);
        await generador.GenerarPeriodoAsync(ModoOperacion.FT8, Periodo(2), 1);

        // Assert
        codificador.Llamadas.Should().Be(2);
    }

    [Fact]
    public async Task MotorYGenerador_ElAudioDeUnEscenarioTieneLaLongitudEsperada()
    {
        // Arrange
        MotorEscenarioDemo motor = new(CatalogoEscenariosDemo.Buscar("primer-contacto")!);
        GeneradorSenalSintetica generador = new(new CodificadorTonosFalso());

        // Act
        short[]? pcm = await generador.GenerarPeriodoAsync(ModoOperacion.FT8, motor.GenerarPeriodo(0), motor.Escenario.Semilla);

        // Assert
        pcm!.Length.Should().Be(180000);
    }
}
