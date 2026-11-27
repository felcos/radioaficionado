using FluentAssertions;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Servicios.Demo;

namespace RadioAficionado.Web.Tests.Demo;

/// <summary>Pruebas del proveedor de datos de demostracion de la Web.</summary>
public sealed class ProveedorDatosDemoWebTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 26, 18, 30, 7, TimeSpan.Zero);

    private static ProveedorDatosDemoWeb Crear() => new(new RelojFijo(Ahora));

    private static string Huella(Qso q) => q.IndicativoContacto.Valor + "|" + q.FechaHoraInicio.ToString("O") + "|" + q.Frecuencia.Hz + "|" + q.Modo;

    [Fact]
    public void ObtenerQsos_DevuelveElTotalDeDemostracionConIndicativoPropioFicticio()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        IReadOnlyList<Qso> qsos = proveedor.ObtenerQsos();

        // Assert
        qsos.Should().HaveCount(ProveedorDatosDemoWeb.TotalQsosDemo);
        qsos.Should().OnlyContain(q => q.IndicativoPropio.Valor == proveedor.IndicativoDemo);
    }

    [Fact]
    public void ObtenerQsos_NingunContactoEsFuturoYVanDelMasRecienteAlMasAntiguo()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        IReadOnlyList<Qso> qsos = proveedor.ObtenerQsos();

        // Assert
        qsos.Should().OnlyContain(q => q.FechaHoraInicio <= Ahora);
        qsos.Select(q => q.FechaHoraInicio).Should().BeInDescendingOrder();
    }

    [Fact]
    public void ObtenerQsos_MismoDiaYSemilla_DaLaMismaSecuenciaDeContactos()
    {
        // Arrange
        ProveedorDatosDemoWeb primero = Crear();
        ProveedorDatosDemoWeb segundo = Crear();

        // Act
        List<string> claveA = primero.ObtenerQsos().Select(Huella).ToList();
        List<string> claveB = segundo.ObtenerQsos().Select(Huella).ToList();

        // Assert
        claveA.Should().Equal(claveB);
    }

    [Fact]
    public void ObtenerQsos_VariasLlamadas_DevuelvenLosMismosIdentificadores()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        List<Guid> primera = proveedor.ObtenerQsos().Select(q => q.Id).ToList();
        List<Guid> segunda = proveedor.ObtenerQsos().Select(q => q.Id).ToList();

        // Assert
        segunda.Should().Equal(primera);
    }

    [Fact]
    public void ObtenerQsos_MezclaBandasYModos()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        IReadOnlyList<Qso> qsos = proveedor.ObtenerQsos();

        // Assert
        qsos.Select(q => q.Modo).Distinct().Should().Contain(new[] { ModoOperacion.FT8, ModoOperacion.SSB, ModoOperacion.CW });
        qsos.Select(q => q.Frecuencia.ObtenerBanda()).Distinct().Count().Should().BeGreaterThan(5);
    }

    [Fact]
    public void ObtenerQsos_TodosLlevanLocalizadorYEstanCompletados()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        IReadOnlyList<Qso> qsos = proveedor.ObtenerQsos();

        // Assert
        qsos.Should().OnlyContain(q => q.LocalizadorContacto.HasValue && q.FechaHoraFin.HasValue && q.SenalRecibida.Length > 0);
    }

    [Fact]
    public void ObtenerInstantanea_MismoInstante_EsDeterminista()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        InstantaneaOperacionDemoWeb a = proveedor.ObtenerInstantanea("ft8-concurrida-20m", Ahora, 5);
        InstantaneaOperacionDemoWeb b = proveedor.ObtenerInstantanea("ft8-concurrida-20m", Ahora, 5);

        // Assert
        a.Periodos.Select(p => string.Join(";", p.Senales.Select(s => s.Texto)))
            .Should().Equal(b.Periodos.Select(p => string.Join(";", p.Senales.Select(s => s.Texto))));
        a.Spots.Select(s => s.Dx).Should().Equal(b.Spots.Select(s => s.Dx));
    }

    [Fact]
    public void ObtenerInstantanea_LimitaElNumeroDePeriodos()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        InstantaneaOperacionDemoWeb muchos = proveedor.ObtenerInstantanea(null, Ahora, 9999);
        InstantaneaOperacionDemoWeb ninguno = proveedor.ObtenerInstantanea(null, Ahora, -3);

        // Assert
        muchos.Periodos.Should().HaveCount(40);
        ninguno.Periodos.Should().HaveCount(1);
    }

    [Fact]
    public void ObtenerInstantanea_EscenarioDesconocido_UsaElPorDefecto()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        InstantaneaOperacionDemoWeb instantanea = proveedor.ObtenerInstantanea("no-existe", Ahora, 1);

        // Assert
        instantanea.Escenario.Id.Should().Be("ft8-concurrida-20m");
    }

    [Fact]
    public void ObtenerInstantanea_UltimoPeriodoCoincideConElInstanteYLosPeriodosSonConsecutivos()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();
        long esperado = Ahora.ToUnixTimeSeconds() / 15;

        // Act
        InstantaneaOperacionDemoWeb instantanea = proveedor.ObtenerInstantanea("ft4-concurso", Ahora, 6);

        // Assert
        instantanea.Periodos[^1].Indice.Should().Be(esperado);
        instantanea.Periodos.Select(p => p.Indice).Should().Equal(Enumerable.Range(0, 6).Select(i => esperado - 5 + i));
    }

    [Fact]
    public void ObtenerInstantanea_CadaEscenarioTieneFrecuenciaYModo()
    {
        // Arrange
        ProveedorDatosDemoWeb proveedor = Crear();

        // Act
        List<InstantaneaOperacionDemoWeb> instantaneas = proveedor.Escenarios
            .Select(e => proveedor.ObtenerInstantanea(e.Id, Ahora, 1))
            .ToList();

        // Assert
        instantaneas.Should().HaveCount(7);
        instantaneas.Should().OnlyContain(i => i.FrecuenciaHz > 0 && i.Escenario.Modo.Length > 0 && i.Escenario.Banda.Length > 0);
    }

    [Theory]
    [InlineData(0.0, "S1")]
    [InlineData(0.5, "S6")]
    [InlineData(0.75, "S9")]
    [InlineData(1.0, "S9+30")]
    [InlineData(5.0, "S9+30")]
    [InlineData(-1.0, "S1")]
    public void TextoSMeter_ConvierteElNivelAlTextoEsperado(double nivel, string esperado)
    {
        // Act
        string texto = ProveedorDatosDemoWeb.TextoSMeter(nivel);

        // Assert
        texto.Should().Be(esperado);
    }
}
