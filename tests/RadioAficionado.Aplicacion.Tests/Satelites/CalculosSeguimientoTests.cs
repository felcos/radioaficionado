using FluentAssertions;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Aplicacion.Tests.Satelites;

/// <summary>Doppler, relacion de transpondedores, limitador de rotor y planificador del seguimiento.</summary>
public sealed class CalculosSeguimientoTests
{
    private static readonly DateTime _t0 = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);

    private static EstadoDopplerSatelite Estado(double velocidadRadialKmS, double azimut = 120.0, double elevacion = 30.0)
    {
        return new EstadoDopplerSatelite(new PosicionSatelite(0.0, 0.0, 400.0, azimut, elevacion, 1000.0, elevacion > 0.0), velocidadRadialKmS, _t0);
    }

    private static TransponderSatelite LinealInvertido()
    {
        return new TransponderSatelite("Lineal V/U", Frecuencia.DesdeMHz(145.965), Frecuencia.DesdeMHz(435.610), ModoOperacion.SSB, true) { AnchoBandaHz = 60000 };
    }

    private static TransponderSatelite LinealDirecto()
    {
        return new TransponderSatelite("Lineal directo", Frecuencia.DesdeMHz(145.965), Frecuencia.DesdeMHz(435.610), ModoOperacion.SSB, false) { AnchoBandaHz = 60000 };
    }

    private static TransponderSatelite Fm()
    {
        return new TransponderSatelite("FM", Frecuencia.DesdeMHz(145.850), Frecuencia.DesdeMHz(436.795), ModoOperacion.FM, false);
    }

    private static LimitesRotor Limites(double azMax = 360.0, double elMax = 90.0)
    {
        return new LimitesRotor { Configurado = true, AzimutMinimo = 0.0, AzimutMaximo = azMax, ElevacionMinima = 0.0, ElevacionMaxima = elMax, VelocidadMaximaAzimut = 6.0, VelocidadMaximaElevacion = 6.0 };
    }

    // ---- Doppler ----

    [Fact]
    public void BajadaRecibida_ConSatelitePorAcercarse_EsMayorQueLaNominal()
    {
        // Arrange
        double beta = -6.0 / EstadoDopplerSatelite.VelocidadLuzKmS;

        // Act
        long recibida = CalculadorDoppler.BajadaRecibidaHz(435_610_000, beta);

        // Assert
        recibida.Should().BeGreaterThan(435_610_000);
        (recibida - 435_610_000).Should().BeInRange(8_500, 8_900, "6 km/s a 435 MHz son unos 8,7 kHz");
    }

    [Fact]
    public void SubidaATransmitir_ConSatelitePorAcercarse_EsMenorQueLaNominal()
    {
        // Arrange
        double beta = -6.0 / EstadoDopplerSatelite.VelocidadLuzKmS;

        // Act
        long transmitida = CalculadorDoppler.SubidaATransmitirHz(145_965_000, beta);

        // Assert
        transmitida.Should().BeLessThan(145_965_000);
    }

    [Fact]
    public void Doppler_AlAlejarse_InvierteElSigno()
    {
        // Arrange
        double beta = 6.0 / EstadoDopplerSatelite.VelocidadLuzKmS;

        // Act
        long bajada = CalculadorDoppler.BajadaRecibidaHz(145_800_000, beta);
        long subida = CalculadorDoppler.SubidaATransmitirHz(145_800_000, beta);

        // Assert
        bajada.Should().BeLessThan(145_800_000);
        subida.Should().BeGreaterThan(145_800_000);
    }

    [Fact]
    public void SubidaATransmitir_RecibidaPorElSatelite_VuelveALaNominalConUnHzDeError()
    {
        // Arrange
        double beta = 4.2 / EstadoDopplerSatelite.VelocidadLuzKmS;
        long nominal = 435_040_000;

        // Act
        long transmitida = CalculadorDoppler.SubidaATransmitirHz(nominal, beta);
        double recibidaPorElSatelite = transmitida * (1.0 - beta);

        // Assert
        recibidaPorElSatelite.Should().BeApproximately(nominal, 1.0);
    }

    [Fact]
    public void Calcular_ConOffsetDeCalibracion_DesplazaAmbasFrecuenciasSinCambiarElDoppler()
    {
        // Arrange
        EstadoDopplerSatelite estado = Estado(-3.0);

        // Act
        CorreccionDoppler sin = CalculadorDoppler.Calcular(estado, 435_610_000, 145_965_000, 0);
        CorreccionDoppler con = CalculadorDoppler.Calcular(estado, 435_610_000, 145_965_000, 250);

        // Assert
        (con.BajadaHz - sin.BajadaHz).Should().Be(250);
        (con.SubidaHz - sin.SubidaHz).Should().Be(250);
        con.DopplerBajadaHz.Should().Be(sin.DopplerBajadaHz);
    }

    // ---- Transpondedores ----

    [Fact]
    public void CalcularSubidaNominal_EnLinealInvertido_AlSubirLaBajadaBajaLaSubida()
    {
        // Act
        long subida = ReglaRelacionTranspondedor.CalcularSubidaNominal(LinealInvertido(), 435_615_000);

        // Assert
        subida.Should().Be(145_960_000);
    }

    [Fact]
    public void CalcularSubidaNominal_EnLinealDirecto_AlSubirLaBajadaSubeLaSubida()
    {
        // Act
        long subida = ReglaRelacionTranspondedor.CalcularSubidaNominal(LinealDirecto(), 435_615_000);

        // Assert
        subida.Should().Be(145_970_000);
    }

    [Fact]
    public void CalcularSubidaNominal_EnFm_NoDependeDeLaBajada()
    {
        // Act
        long subida = ReglaRelacionTranspondedor.CalcularSubidaNominal(Fm(), 436_800_000);

        // Assert
        subida.Should().Be(145_850_000);
    }

    [Fact]
    public void CalcularBajadaNominal_EsLaOperacionInversaDeCalcularSubidaNominal()
    {
        // Arrange
        TransponderSatelite t = LinealInvertido();
        long subida = ReglaRelacionTranspondedor.CalcularSubidaNominal(t, 435_623_450);

        // Act
        long bajada = ReglaRelacionTranspondedor.CalcularBajadaNominal(t, subida);

        // Assert
        bajada.Should().Be(435_623_450);
    }

    [Theory]
    [InlineData(29_000, false)]
    [InlineData(31_000, true)]
    [InlineData(-31_000, true)]
    public void FueraDeBanda_SegunElAnchoDelTranspondedor(long delta, bool esperado)
    {
        // Act
        bool fuera = ReglaRelacionTranspondedor.FueraDeBanda(LinealInvertido(), 435_610_000 + delta);

        // Assert
        fuera.Should().Be(esperado);
    }

    [Fact]
    public void Modos_EnLinealInvertido_SubidaEnLaBandaLateralContraria()
    {
        // Act
        (ModoOperacion modoBajada, SubModoOperacion subBajada) = ReglaRelacionTranspondedor.ModoBajada(LinealInvertido());
        (ModoOperacion modoSubida, SubModoOperacion subSubida) = ReglaRelacionTranspondedor.ModoSubida(LinealInvertido());

        // Assert
        modoBajada.Should().Be(ModoOperacion.SSB);
        subBajada.Should().Be(SubModoOperacion.USB);
        modoSubida.Should().Be(ModoOperacion.SSB);
        subSubida.Should().Be(SubModoOperacion.LSB);
    }

    [Fact]
    public void Modos_EnLinealDirecto_MismaBandaLateral()
    {
        // Act
        (_, SubModoOperacion subSubida) = ReglaRelacionTranspondedor.ModoSubida(LinealDirecto());

        // Assert
        subSubida.Should().Be(SubModoOperacion.USB);
    }

    [Fact]
    public void Modos_EnFm_UsaFm()
    {
        // Act
        (ModoOperacion modo, SubModoOperacion sub) = ReglaRelacionTranspondedor.ModoSubida(Fm());

        // Assert
        modo.Should().Be(ModoOperacion.FM);
        sub.Should().Be(SubModoOperacion.Ninguno);
    }

    // ---- Limitador de rotor ----

    [Fact]
    public void Limitar_SinLimitesConfigurados_NoEnviaNada()
    {
        // Arrange
        LimitadorRotor limitador = new(new LimitesRotor { Configurado = false });

        // Act
        ResultadoLimitador r = limitador.Limitar(120.0, 30.0, new ObjetivoRotor(0, 0), 1.0);

        // Assert
        r.Enviar.Should().BeFalse();
        r.Motivo.Should().Be("sin_limites");
    }

    [Fact]
    public void Limitar_DentroDeLimites_DevuelveElObjetivo()
    {
        // Arrange
        LimitadorRotor limitador = new(Limites());

        // Act
        ResultadoLimitador r = limitador.Limitar(120.0, 30.0, new ObjetivoRotor(118.0, 28.0), 1.0);

        // Assert
        r.Enviar.Should().BeTrue();
        r.Objetivo.Azimut.Should().BeApproximately(120.0, 1e-9);
        r.Objetivo.Elevacion.Should().BeApproximately(30.0, 1e-9);
    }

    [Fact]
    public void Limitar_CruzandoElNorteConRecorridoExtendido_SigueSinPasarPorElTope()
    {
        // Arrange
        LimitadorRotor limitador = new(Limites(450.0));
        limitador.FijarReferencia(new ObjetivoRotor(355.0, 20.0));

        // Act
        ResultadoLimitador r = limitador.Limitar(5.0, 20.0, new ObjetivoRotor(355.0, 20.0), 0.0);

        // Assert
        r.Enviar.Should().BeTrue();
        r.Objetivo.Azimut.Should().BeApproximately(365.0, 1e-9);
    }

    [Fact]
    public void PlanificarGiro_PasoQueCruzaElNorteSinRecorridoExtendido_NoEsPosible()
    {
        // Arrange
        double[] azimuts = { 340.0, 350.0, 0.0, 10.0, 20.0 };

        // Act
        ResultadoPlanGiro plan = LimitadorRotor.PlanificarGiro(azimuts, 340.0, Limites(360.0));

        // Assert
        plan.Posible.Should().BeFalse();
        plan.Motivo.Should().Be("paso_imposible");
    }

    [Fact]
    public void PlanificarGiro_PasoQueCruzaElNorteConRecorridoExtendido_EmpiezaEnLaVueltaCorrecta()
    {
        // Arrange
        double[] azimuts = { 340.0, 350.0, 0.0, 10.0, 20.0 };

        // Act
        ResultadoPlanGiro plan = LimitadorRotor.PlanificarGiro(azimuts, 340.0, Limites(450.0));

        // Assert
        plan.Posible.Should().BeTrue();
        plan.AzimutInicial.Should().BeApproximately(340.0, 1e-9);
    }

    [Fact]
    public void PlanificarGiro_PasoEnSentidoAntihorarioPorElNorte_EligeLaVueltaSuperior()
    {
        // Arrange
        double[] azimuts = { 20.0, 10.0, 0.0, 350.0, 340.0 };

        // Act
        ResultadoPlanGiro plan = LimitadorRotor.PlanificarGiro(azimuts, 30.0, Limites(450.0));

        // Assert
        plan.Posible.Should().BeTrue();
        plan.AzimutInicial.Should().BeApproximately(380.0, 1e-9, "debe empezar en 20+360 para poder bajar hasta 340+... sin pasar por el tope");
    }

    [Fact]
    public void Limitar_ConVelocidadMaxima_RecortaElMovimiento()
    {
        // Arrange
        LimitadorRotor limitador = new(Limites());

        // Act
        ResultadoLimitador r = limitador.Limitar(90.0, 10.0, new ObjetivoRotor(0.0, 10.0), 1.0);

        // Assert
        r.LimitadoPorVelocidad.Should().BeTrue();
        r.Objetivo.Azimut.Should().BeApproximately(6.0, 1e-9);
    }

    [Fact]
    public void Limitar_CercaDelCenit_AvisaDePerdidaDeApuntado()
    {
        // Arrange
        LimitadorRotor limitador = new(Limites());

        // Act
        ResultadoLimitador r = limitador.Limitar(10.0, 88.0, new ObjetivoRotor(10.0, 85.0), 1.0);

        // Assert
        r.AvisoCenit.Should().BeTrue();
    }

    [Fact]
    public void Limitar_ConFlipPermitido_UsaLaPosicionVolteadaSiEstaMasCerca()
    {
        // Arrange
        LimitadorRotor limitador = new(Limites(360.0, 180.0));
        limitador.FijarReferencia(new ObjetivoRotor(190.0, 100.0));

        // Act
        ResultadoLimitador r = limitador.Limitar(10.0, 80.0, new ObjetivoRotor(190.0, 100.0), 0.0);

        // Assert
        r.Enviar.Should().BeTrue();
        r.Objetivo.Azimut.Should().BeApproximately(190.0, 1e-9);
        r.Objetivo.Elevacion.Should().BeApproximately(100.0, 1e-9);
    }

    [Fact]
    public void Limitar_ConObjetivoFueraDeElevacion_NoEnvia()
    {
        // Arrange
        LimitesRotor limites = Limites();
        limites.ElevacionMinima = 10.0;
        LimitadorRotor limitador = new(limites);

        // Act
        ResultadoLimitador r = limitador.Limitar(100.0, 3.0, new ObjetivoRotor(100.0, 10.0), 1.0);

        // Assert
        r.Enviar.Should().BeFalse();
        r.Fuera.Should().BeTrue();
    }

    [Fact]
    public void Limitar_ConRotorSoloDeAzimut_NoMueveLaElevacion()
    {
        // Arrange
        LimitesRotor limites = Limites();
        limites.SoportaElevacion = false;
        LimitadorRotor limitador = new(limites);

        // Act
        ResultadoLimitador r = limitador.Limitar(100.0, 40.0, new ObjetivoRotor(100.0, 0.0), 0.0);

        // Assert
        r.Enviar.Should().BeTrue();
        r.Objetivo.Elevacion.Should().Be(0.0);
    }

    // ---- Planificador ----

    private static PlanificadorSeguimiento Planificador(TransponderSatelite t, ConfiguracionSeguimiento? cfg = null)
    {
        return new PlanificadorSeguimiento(cfg ?? new ConfiguracionSeguimiento(), t, new LimitadorRotor(Limites()));
    }

    [Fact]
    public void Planificar_LaPrimeraVez_EnviaBajadaSubidaYRotor()
    {
        // Arrange
        PlanificadorSeguimiento p = Planificador(LinealInvertido());

        // Act
        PlanDeOrdenes plan = p.Planificar(Estado(-3.0), Estado(-3.0), new ObjetivoRotor(100, 20), 1.0, false);

        // Assert
        plan.EnviarBajada.Should().BeTrue();
        plan.EnviarSubida.Should().BeTrue();
        plan.EnviarRotor.Should().BeTrue();
    }

    [Fact]
    public void Planificar_ConVariacionMenorQueElPasoMinimo_NoEnviaOrdenNueva()
    {
        // Arrange
        PlanificadorSeguimiento p = Planificador(LinealInvertido());
        PlanDeOrdenes primera = p.Planificar(Estado(-3.0), Estado(-3.0), new ObjetivoRotor(100, 20), 1.0, false);
        p.ConfirmarBajada(primera.Correccion.BajadaHz);
        p.ConfirmarSubida(primera.Correccion.SubidaHz);
        p.ConfirmarRotor(primera.Rotor.Objetivo);

        // Act
        PlanDeOrdenes segunda = p.Planificar(Estado(-3.0), Estado(-3.0), new ObjetivoRotor(100, 20), 1.0, false);

        // Assert
        segunda.EnviarBajada.Should().BeFalse();
        segunda.EnviarSubida.Should().BeFalse();
        segunda.EnviarRotor.Should().BeFalse();
    }

    [Theory]
    [InlineData(50, false)]
    [InlineData(150, true)]
    public void Planificar_EnFm_UsaElPasoMinimoDe100Hz(int variacion, bool enviar)
    {
        // Arrange
        PlanificadorSeguimiento p = Planificador(Fm());
        PlanDeOrdenes primera = p.Planificar(Estado(-3.0), Estado(-3.0), null, 1.0, false);
        p.ConfirmarBajada(primera.Correccion.BajadaHz - variacion);

        // Act
        PlanDeOrdenes segunda = p.Planificar(Estado(-3.0), Estado(-3.0), null, 1.0, false);

        // Assert
        segunda.EnviarBajada.Should().Be(enviar);
    }

    [Fact]
    public void AjustarBajadaNominal_EnLinealInvertido_ReflejaLaSubida()
    {
        // Arrange
        PlanificadorSeguimiento p = Planificador(LinealInvertido());

        // Act
        p.AjustarBajadaNominal(435_613_000);

        // Assert
        p.SubidaNominalHz.Should().Be(145_962_000);
    }

    [Fact]
    public void Planificar_MientrasTransmiteConSaltoGrande_DifiereLaSubida()
    {
        // Arrange
        PlanificadorSeguimiento p = Planificador(LinealInvertido());
        PlanDeOrdenes primera = p.Planificar(Estado(-3.0), Estado(-3.0), null, 1.0, false);
        p.ConfirmarSubida(primera.Correccion.SubidaHz + 1000);

        // Act
        PlanDeOrdenes plan = p.Planificar(Estado(-3.0), Estado(-3.0), null, 1.0, true);

        // Assert
        plan.SubidaDiferida.Should().BeTrue();
        plan.EnviarSubida.Should().BeFalse();
    }

    [Fact]
    public void Planificar_ConOffsetDeCalibracion_LoAplicaALasFrecuencias()
    {
        // Arrange
        ConfiguracionSeguimiento cfg = new() { OffsetDopplerHz = 300 };
        PlanificadorSeguimiento p = Planificador(Fm(), cfg);

        // Act
        PlanDeOrdenes plan = p.Planificar(Estado(0.0), Estado(0.0), null, 1.0, false);

        // Assert
        plan.Correccion.BajadaHz.Should().Be(436_795_000 + 300);
    }

    [Fact]
    public void Planificar_ConElDesfaseDeTiempoDelRotor_UsaElEstadoAdelantado()
    {
        // Arrange
        PlanificadorSeguimiento p = Planificador(Fm());

        // Act
        PlanDeOrdenes plan = p.Planificar(Estado(0.0, 100.0, 30.0), Estado(0.0, 110.0, 31.0), null, 0.0, false);

        // Assert
        plan.Rotor.Objetivo.Azimut.Should().BeApproximately(110.0, 1e-9);
    }
}
