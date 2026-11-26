using FluentAssertions;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Compliance;
using Xunit;

namespace RadioAficionado.Infraestructura.Tests.Estaciones;

public class CalculadorLimitesEfectivosTests
{
    private static readonly DateTimeOffset _ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero); // miercoles
    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;
    private readonly CalculadorLimitesEfectivos _calculador = new(new ServicioCompliance());

    private static DatosOperador Operador(NivelLicencia? nivel = NivelLicencia.Basico, DateOnly? caduca = null, bool comprobada = true)
        => new("EA1ABC", "ES", nivel, RegionItu.Region1, caduca, comprobada);

    private ResultadoValidacionOrden Validar(DatosOperador op, LimitesOperador miembro, LimitesOperador? estacion = null, double mhz = 7.048, ModoOperacion modo = ModoOperacion.FT8, double? potencia = null, bool sinComprobar = false)
        => _calculador.Validar(op, miembro, estacion, Frecuencia.DesdeMHz(mhz), modo, potencia, _ahora, _utc, sinComprobar);

    [Fact]
    public void Validar_LicenciaBasicaEnSegmentoPermitido_EsPermitida()
    {
        Validar(Operador(), LimitesOperador.SinRestricciones).Permitida.Should().BeTrue();
    }

    [Fact]
    public void Validar_SinLicenciaDeclarada_SeRechaza()
    {
        ResultadoValidacionOrden r = Validar(Operador(nivel: null), LimitesOperador.SinRestricciones);

        r.Motivo.Should().Be(MotivoDenegacion.SinLicenciaDeclarada);
    }

    [Fact]
    public void Validar_LicenciaCaducada_SeRechaza()
    {
        ResultadoValidacionOrden r = Validar(Operador(caduca: new DateOnly(2026, 11, 24)), LimitesOperador.SinRestricciones);

        r.Motivo.Should().Be(MotivoDenegacion.LicenciaCaducada);
    }

    [Fact]
    public void Validar_LicenciaQueCaducaHoy_AunEsValida()
    {
        Validar(Operador(caduca: new DateOnly(2026, 11, 25)), LimitesOperador.SinRestricciones).Permitida.Should().BeTrue();
    }

    [Fact]
    public void Validar_LicenciaSinComprobar_SeRechazaSalvoPermisoExpreso()
    {
        Validar(Operador(comprobada: false), LimitesOperador.SinRestricciones).Motivo.Should().Be(MotivoDenegacion.LicenciaNoComprobada);
        Validar(Operador(comprobada: false), LimitesOperador.SinRestricciones, sinComprobar: true).Permitida.Should().BeTrue();
    }

    [Fact]
    public void Validar_PrivilegioDeClaseInsuficiente_SeRechazaConElMotivo()
    {
        ResultadoValidacionOrden r = Validar(Operador(NivelLicencia.Basico), LimitesOperador.SinRestricciones, mhz: 1.810, modo: ModoOperacion.CW);

        r.Motivo.Should().Be(MotivoDenegacion.LicenciaInsuficiente);
    }

    [Fact]
    public void Validar_FrecuenciaFueraDeBanda_SeRechaza()
    {
        Validar(Operador(), LimitesOperador.SinRestricciones, mhz: 5.0).Motivo.Should().Be(MotivoDenegacion.FueraDeBanda);
    }

    [Fact]
    public void Validar_BandaNoPermitidaPorElPropietario_SeRechaza()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { Bandas = [BandaRadio.Banda20m] };

        Validar(Operador(), limites).Motivo.Should().Be(MotivoDenegacion.FueraDeBanda);
    }

    [Fact]
    public void Validar_BandaPermitidaPorElPropietario_EsPermitida()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { Bandas = [BandaRadio.Banda40m] };

        Validar(Operador(), limites).Permitida.Should().BeTrue();
    }

    [Fact]
    public void Validar_ModoNoPermitidoPorElPropietario_SeRechaza()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { Modos = [ModoOperacion.CW] };

        Validar(Operador(), limites).Motivo.Should().Be(MotivoDenegacion.ModoNoPermitido);
    }

    [Fact]
    public void Validar_LimitesDeLaEstacion_RestringenAUnSiElMiembroNoLosTiene()
    {
        LimitesOperador estacion = LimitesOperador.SinRestricciones with { Bandas = [BandaRadio.Banda20m] };

        Validar(Operador(), LimitesOperador.SinRestricciones, estacion).Motivo.Should().Be(MotivoDenegacion.FueraDeBanda);
    }

    [Fact]
    public void Validar_FueraDeLaFranjaHoraria_SeRechazaConLaFranja()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { Franjas = [new FranjaHoraria([], new TimeOnly(18, 0), new TimeOnly(23, 0))] };

        ResultadoValidacionOrden r = Validar(Operador(), limites);

        r.Motivo.Should().Be(MotivoDenegacion.FueraDeFranja);
        r.Detalle.Should().Contain("18:00-23:00");
    }

    [Fact]
    public void Validar_FranjaEnLaZonaHorariaDeLaEstacion_UsaLaHoraLocal()
    {
        TimeZoneInfo madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"); // 13:00 locales en noviembre
        LimitesOperador limites = LimitesOperador.SinRestricciones with { Franjas = [new FranjaHoraria([], new TimeOnly(12, 30), new TimeOnly(13, 30))] };

        ResultadoValidacionOrden r = _calculador.Validar(Operador(), limites, null, Frecuencia.DesdeMHz(7.048), ModoOperacion.FT8, null, _ahora, madrid, false);

        r.Permitida.Should().BeTrue();
    }

    [Fact]
    public void Validar_PotenciaSuperiorSinRecortar_SeRechaza()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { PotenciaMaximaVatios = 20, LimitarPotencia = false };

        ResultadoValidacionOrden r = Validar(Operador(), limites, potencia: 100);

        r.Motivo.Should().Be(MotivoDenegacion.PotenciaExcedida);
    }

    [Fact]
    public void Validar_PotenciaSuperiorConRecorte_SeLimitaAlMaximo()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { PotenciaMaximaVatios = 20, LimitarPotencia = true };

        ResultadoValidacionOrden r = Validar(Operador(), limites, potencia: 100);

        r.Permitida.Should().BeTrue();
        r.PotenciaAjustada.Should().Be(20);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-5)]
    public void Validar_PotenciaNoValida_SeRechaza(double potencia)
    {
        Validar(Operador(), LimitesOperador.SinRestricciones, potencia: potencia).Permitida.Should().BeFalse();
    }

    [Fact]
    public void PotenciaMaximaEfectiva_EsElMinimoDeLicenciaEstacionYMiembro()
    {
        LimitesOperador miembro = LimitesOperador.SinRestricciones with { PotenciaMaximaVatios = 80 };
        LimitesOperador estacion = LimitesOperador.SinRestricciones with { PotenciaMaximaVatios = 30 };

        _calculador.PotenciaMaximaEfectiva(NivelLicencia.Avanzado, miembro, estacion).Should().Be(30);
        _calculador.PotenciaMaximaEfectiva(NivelLicencia.Basico, miembro, null).Should().Be(50);
        _calculador.PotenciaMaximaEfectiva(NivelLicencia.Avanzado, LimitesOperador.SinRestricciones, null).Should().Be(1000);
    }

    [Fact]
    public void Validar_LimitesBloqueados_NuncaPermiten()
    {
        Validar(Operador(), LimitesOperador.Bloqueados).Motivo.Should().Be(MotivoDenegacion.FueraDeFranja);
    }

    [Fact]
    public void Validar_IndicativoInvalido_SeRechazaSinLanzar()
    {
        DatosOperador op = new("???", "ES", NivelLicencia.Basico, RegionItu.Region1, null, true);

        Validar(op, LimitesOperador.SinRestricciones).Motivo.Should().Be(MotivoDenegacion.LicenciaNoValida);
    }

    [Fact]
    public void Validar_LicenciaInsuficienteTrasPasarLimitesDelPropietario_PrevaleceLaLicencia()
    {
        LimitesOperador miembro = LimitesOperador.SinRestricciones with { Bandas = [BandaRadio.Banda160m] };

        Validar(Operador(NivelLicencia.Basico), miembro, mhz: 1.810, modo: ModoOperacion.CW).Motivo.Should().Be(MotivoDenegacion.LicenciaInsuficiente);
    }
}
