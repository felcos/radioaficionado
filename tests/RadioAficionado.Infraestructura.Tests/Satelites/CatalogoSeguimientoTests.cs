using FluentAssertions;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Satelites;

namespace RadioAficionado.Infraestructura.Tests.Satelites;

/// <summary>Catalogo ampliado: rangos lineales, tonos de acceso, ARISS y balizas. Los datos NO estan verificados con AMSAT (PENDIENTES.md).</summary>
public sealed class CatalogoSeguimientoTests
{
    private static IEnumerable<TransponderSatelite> Todos() => CatalogoSatelites.ObtenerTodos().SelectMany(s => s.Transponders);

    [Fact]
    public void Rs44_TieneUnRangoLinealInvertidoDe60kHzCentradoEnLasFrecuenciasPublicadas()
    {
        // Act
        TransponderSatelite t = CatalogoSatelites.BuscarPorNorad(44909)!.Transponders.First(x => x.Nombre.StartsWith("Lineal", StringComparison.Ordinal));

        // Assert
        t.EsLineal.Should().BeTrue();
        t.Invertido.Should().BeTrue();
        t.AnchoBandaHz.Should().Be(60000);
        t.EnlaceSubida.Hz.Should().Be(145_965_000);
        t.EnlaceBajada.Hz.Should().Be(435_610_000);
    }

    [Fact]
    public void LosTranspondedoresLinealesInvertidos_TienenAnchoDeBandaCuandoSonLinealesDeVoz()
    {
        // Act
        List<TransponderSatelite> lineales = Todos().Where(t => t.Modo == ModoOperacion.SSB && t.Invertido).ToList();

        // Assert
        lineales.Should().NotBeEmpty();
        lineales.Where(t => t.EsLineal).Should().HaveCountGreaterThan(5);
    }

    [Fact]
    public void LosSatelitesFmConAcceso_LlevanTonoYNoEstanMarcadosComoVerificados()
    {
        // Act
        List<TransponderSatelite> conTono = Todos().Where(t => t.TonoAccesoHz.HasValue).ToList();

        // Assert
        conTono.Should().NotBeEmpty();
        conTono.Should().OnlyContain(t => t.Modo == ModoOperacion.FM && t.TonoAccesoHz!.Value > 60.0 && t.TonoAccesoHz.Value < 260.0);
        Todos().Should().OnlyContain(t => !t.Verificado, "ningun dato se ha contrastado todavia con AMSAT");
    }

    [Fact]
    public void LaIss_IncluyeVozAprsYRepetidorConSusNotas()
    {
        // Act
        SateliteAmateur iss = CatalogoSatelites.BuscarPorNorad(25544)!;

        // Assert
        iss.Transponders.Select(t => t.Nombre).Should().Contain(new[] { "ARISS VHF Voz", "ARISS APRS", "Repetidor FM U/V" });
        iss.Transponders.First(t => t.Nombre == "ARISS VHF Voz").Notas.Should().Contain("ARISS");
    }

    [Fact]
    public void LasBalizasDeCw_ExplicanSuCalendario()
    {
        // Act
        TransponderSatelite baliza = CatalogoSatelites.BuscarPorNorad(44909)!.Transponders.First(t => t.Modo == ModoOperacion.CW);

        // Assert
        baliza.Notas.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Frecuencia_DesdeMHz_RedondeaEnLugarDeTruncar()
    {
        // Act & Assert
        Frecuencia.DesdeMHz(145.965).Hz.Should().Be(145_965_000);
        Frecuencia.DesdeMHz(435.610).Hz.Should().Be(435_610_000);
        Frecuencia.DesdeMHz(436.795).Hz.Should().Be(436_795_000);
    }
}
