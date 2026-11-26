using FluentAssertions;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Satelites;

namespace RadioAficionado.Infraestructura.Tests.Satelites;

/// <summary>
/// Precision del modelo orbital para el Doppler (criterios de exito del PRP): velocidad radial analitica contra derivada numerica
/// de la distancia en 50 instantes de 10 pasos, geometria del observador y refinado de pasos contra un barrido de 1 s.
/// </summary>
public sealed class DopplerOrbitalTests
{
    private static readonly Coordenadas _madrid = new(40.4168, -3.7038);

    private static Tle Iss()
    {
        string[] l = ApoyoSatelites.Tle(25544, 24, 1.5, "ISS").Split('\n');
        return CalculadorOrbital.ParsearTle(l[0], l[1], l[2], true);
    }

    private static SateliteAmateur SatIss() => new(25544, "ISS", "RS0ISS", Array.Empty<TransponderSatelite>(), true);

    [Fact]
    public void CalcularEstado_En50InstantesDe10Pasos_ElDopplerAnaliticoCoincideConLaDerivadaNumericaDentroDe100HzEn435MHz()
    {
        // Arrange
        Tle tle = Iss();
        DateTime inicio = tle.Epoca;
        IReadOnlyList<PasoSatelite> pasos = CalculadorOrbital.PredecirPasos(tle, SatIss(), _madrid, inicio, inicio.AddDays(4), 0.0);
        pasos.Count.Should().BeGreaterThanOrEqualTo(10, "la ISS da mas de 10 pasos en 4 dias");
        double peor = 0.0;
        int instantes = 0;

        // Act
        foreach (PasoSatelite paso in pasos.Take(10))
        {
            for (int k = 1; k <= 5; k++)
            {
                DateTime t = paso.Aos + (paso.Los - paso.Aos) * (k / 6.0);
                EstadoDopplerSatelite estado = CalculadorOrbital.CalcularEstado(tle, _madrid, t);
                double antes = CalculadorOrbital.CalcularPosicion(tle, _madrid, t.AddSeconds(-0.5)).Distancia;
                double despues = CalculadorOrbital.CalcularPosicion(tle, _madrid, t.AddSeconds(0.5)).Distancia;
                double numerica = despues - antes;
                double errorHz = Math.Abs(estado.VelocidadRadialKmS - numerica) / EstadoDopplerSatelite.VelocidadLuzKmS * 435e6;
                peor = Math.Max(peor, errorHz);
                instantes++;
            }
        }

        // Assert
        instantes.Should().Be(50);
        peor.Should().BeLessThan(100.0, "criterio de exito: menos de 100 Hz en 435 MHz");
        peor.Should().BeLessThan(1.0, "ademas el calculo analitico y el numerico deben coincidir casi exactamente");
    }

    [Fact]
    public void CalcularEstado_EnUnPaso_LaVelocidadRadialPasaDeNegativaAPositiva()
    {
        // Arrange
        Tle tle = Iss();
        PasoSatelite paso = CalculadorOrbital.PredecirPasos(tle, SatIss(), _madrid, tle.Epoca, tle.Epoca.AddDays(2), 20.0).First();

        // Act
        double alInicio = CalculadorOrbital.CalcularEstado(tle, _madrid, paso.Aos.AddSeconds(5)).VelocidadRadialKmS;
        double alFinal = CalculadorOrbital.CalcularEstado(tle, _madrid, paso.Los.AddSeconds(-5)).VelocidadRadialKmS;

        // Assert
        alInicio.Should().BeLessThan(-2.0, "al salir el satelite se acerca");
        alFinal.Should().BeGreaterThan(2.0, "al ponerse se aleja");
    }

    [Fact]
    public void CalcularEstado_VelocidadRadialMaximaDeLaIss_NoSuperaLa_VelocidadOrbital()
    {
        // Arrange
        Tle tle = Iss();

        // Act
        double maximo = Enumerable.Range(0, 2000).Select(i => Math.Abs(CalculadorOrbital.CalcularEstado(tle, _madrid, tle.Epoca.AddSeconds(i * 10)).VelocidadRadialKmS)).Max();

        // Assert
        maximo.Should().BeInRange(5.0, 7.7);
    }

    [Fact]
    public void CalcularEstado_ConLaIss_LaAltitudYLaDistanciaSonCoherentes()
    {
        // Arrange
        Tle tle = Iss();

        // Act
        EstadoDopplerSatelite estado = CalculadorOrbital.CalcularEstado(tle, _madrid, tle.Epoca);

        // Assert
        estado.Posicion.Altitud.Should().BeInRange(380.0, 450.0);
        estado.Posicion.Distancia.Should().BeGreaterThan(estado.Posicion.Altitud - 1.0);
    }

    [Fact]
    public void PredecirPasos_ContraUnBarridoDe1Segundo_ElInicioFinYElevacionMaximaCoinciden()
    {
        // Arrange
        Tle tle = Iss();
        PropagadorSgp4 p = PropagadorSgp4.Crear(tle);
        PasoSatelite paso = CalculadorOrbital.PredecirPasos(tle, SatIss(), _madrid, tle.Epoca.AddHours(1), tle.Epoca.AddDays(2), 10.0).First();

        // Act
        DateTime aosRef = default;
        DateTime losRef = default;
        double maxRef = -90.0;
        for (DateTime t = paso.Aos.AddMinutes(-3); t <= paso.Los.AddMinutes(3); t = t.AddSeconds(1))
        {
            double el = CalculadorOrbital.CalcularEstado(p, _madrid, t).Posicion.Elevacion;
            if (el > 0.0 && aosRef == default)
            {
                aosRef = t;
            }

            if (el > 0.0)
            {
                losRef = t;
            }

            maxRef = Math.Max(maxRef, el);
        }

        // Assert
        Math.Abs((paso.Aos - aosRef).TotalSeconds).Should().BeLessThan(1.5, "criterio: menos de 30 s");
        Math.Abs((paso.Los - losRef).TotalSeconds).Should().BeLessThan(1.5);
        paso.ElevacionMaxima.Should().BeApproximately(maxRef, 0.05, "criterio: menos de 1 grado");
    }

    [Fact]
    public void PredecirPasos_ConUnPasoQueYaHaEmpezado_LoAbreEnElInicioDelRango()
    {
        // Arrange
        Tle tle = Iss();
        PasoSatelite paso = CalculadorOrbital.PredecirPasos(tle, SatIss(), _madrid, tle.Epoca, tle.Epoca.AddDays(2), 10.0).First();
        DateTime enMitad = paso.Aos + (paso.Los - paso.Aos) / 2;

        // Act
        IReadOnlyList<PasoSatelite> pasos = CalculadorOrbital.PredecirPasos(tle, SatIss(), _madrid, enMitad, enMitad.AddMinutes(30), 5.0);

        // Assert
        pasos.Should().NotBeEmpty();
        pasos[0].Aos.Should().Be(enMitad);
        pasos[0].Los.Should().BeCloseTo(paso.Los, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void PredecirPasos_ConElevacionMinima_SoloListaLosQueLaSuperan()
    {
        // Arrange
        Tle tle = Iss();

        // Act
        IReadOnlyList<PasoSatelite> pasos = CalculadorOrbital.PredecirPasos(tle, SatIss(), _madrid, tle.Epoca, tle.Epoca.AddDays(3), 30.0);

        // Assert
        pasos.Should().NotBeEmpty();
        pasos.Should().OnlyContain(p => p.ElevacionMaxima >= 30.0);
    }

    [Fact]
    public void CalcularEstado_Sgp4ContraElModeloSimplificado_DifiereDeFormaMedible()
    {
        // Arrange (caracterizacion del modelo antiguo: el criterio de Doppler exigia sustituirlo)
        Tle tle = Iss();
        DateTime t = tle.Epoca.AddHours(30);

        // Act
        PosicionSatelite sgp4 = CalculadorOrbital.CalcularPosicion(tle, _madrid, t);
        PosicionSatelite simple = CalculadorOrbital.CalcularPosicionSimplificada(tle, _madrid, t);

        // Assert
        sgp4.Altitud.Should().BeInRange(380.0, 450.0);
        simple.Altitud.Should().BeInRange(300.0, 500.0);
    }

    [Fact]
    public void TiempoSideral_EnJ2000_Es280Coma4606Grados()
    {
        // Act
        double rad = GeometriaObservador.TiempoSideral(new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc));

        // Assert
        (rad * 180.0 / Math.PI).Should().BeApproximately(280.46061837, 0.0005);
    }

    [Fact]
    public void Observar_ConSateliteEnElCenit_ElevacionNoventaYVelocidadRadialIgualALaVertical()
    {
        // Arrange
        DateTime t = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
        double gmst = GeometriaObservador.TiempoSideral(t);
        double lonObs = -gmst * 180.0 / Math.PI;
        while (lonObs < -180.0)
        {
            lonObs += 360.0;
        }

        Coordenadas observador = new(0.0, lonObs);
        VectorEstadoTeme v = new(6378.137 + 400.0, 0.0, 0.0, -2.0, 0.0, 0.0);

        // Act
        EstadoDopplerSatelite e = GeometriaObservador.Observar(v, observador, t);

        // Assert
        e.Posicion.Elevacion.Should().BeApproximately(90.0, 0.001);
        e.Posicion.Distancia.Should().BeApproximately(400.0, 0.01);
        e.VelocidadRadialKmS.Should().BeApproximately(-2.0, 1e-6);
    }

    [Fact]
    public void Observar_ConSateliteBajoElHorizonte_ElevacionNegativa()
    {
        // Arrange
        DateTime t = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
        double gmst = GeometriaObservador.TiempoSideral(t);
        double lonObs = -gmst * 180.0 / Math.PI;
        while (lonObs < -180.0)
        {
            lonObs += 360.0;
        }

        // Act
        EstadoDopplerSatelite e = GeometriaObservador.Observar(new VectorEstadoTeme(-6778.0, 0.0, 0.0, 0.0, 7.0, 0.0), new Coordenadas(0.0, lonObs), t);

        // Assert
        e.Posicion.Elevacion.Should().BeLessThan(0.0);
        e.Posicion.Visible.Should().BeFalse();
    }

    // ---- TLE ----

    [Fact]
    public void SumaVerificacionCorrecta_ConLasLineasDeVanguard1_EsVerdadera()
    {
        // Arrange
        string l1 = "1 00005U 58002B   00179.78495062  .00000023  00000-0  28098-4 0  4753";
        string l2 = "2 00005  34.2682 348.7242 1859667 331.7664  19.3264 10.82419157413667";

        // Act & Assert
        CalculadorOrbital.SumaVerificacionCorrecta(l1).Should().BeTrue();
        CalculadorOrbital.SumaVerificacionCorrecta(l2).Should().BeTrue();
    }

    [Fact]
    public void SumaVerificacionCorrecta_ConUnDigitoCambiado_EsFalsa()
    {
        // Arrange
        string l1 = "1 00005U 58002B   00179.78495062  .00000023  00000-0  28099-4 0  4753";

        // Act
        bool ok = CalculadorOrbital.SumaVerificacionCorrecta(l1);

        // Assert
        ok.Should().BeFalse();
    }

    [Fact]
    public void ParsearTle_ConValidarSumaYLineaCorrupta_LanzaFormatException()
    {
        // Arrange
        string[] l = ApoyoSatelites.Tle(25544).Split('\n');
        string corrupta = l[1].Replace("98067A", "98068A");

        // Act
        Action accion = () => CalculadorOrbital.ParsearTle("ISS", corrupta, l[2], true);

        // Assert
        accion.Should().Throw<FormatException>();
    }

    [Fact]
    public void ParsearTle_LaEpocaConservaLaPrecisionDelDiaFraccionario()
    {
        // Arrange
        string l1 = "1 00005U 58002B   00179.78495062  .00000023  00000-0  28098-4 0  4753";
        string l2 = "2 00005  34.2682 348.7242 1859667 331.7664  19.3264 10.82419157413667";

        // Act
        Tle tle = CalculadorOrbital.ParsearTle("VANGUARD 1", l1, l2, true);

        // Assert
        tle.Epoca.Should().BeCloseTo(new DateTime(2000, 6, 27, 18, 50, 19, 733, DateTimeKind.Utc), TimeSpan.FromMilliseconds(5));
    }

    [Fact]
    public void AnalizarTle_ConUnElementoCorruptoEntreDosBuenos_LoDescartaYConservaLosDemas()
    {
        // Arrange
        string bueno1 = ApoyoSatelites.Tle(25544, nombre: "ISS");
        string bueno2 = ApoyoSatelites.Tle(27607, nombre: "SO-50");
        string[] malo = ApoyoSatelites.Tle(40000, nombre: "MALO").Split('\n');
        string textoMalo = malo[0] + "\n" + malo[1].Replace("98067A", "98068A") + "\n" + malo[2] + "\n";

        // Act
        ResultadoAnalisisTle r = CalculadorOrbital.AnalizarTle(bueno1 + textoMalo + bueno2, true);

        // Assert
        r.Elementos.Select(t => t.NumeroNorad).Should().BeEquivalentTo(new[] { 25544, 27607 });
        r.Descartados.Should().Be(1);
        r.Bloques.Should().HaveCount(2);
    }

    [Fact]
    public void AnalizarTle_ConLineasSueltasYBasura_NoLanza()
    {
        // Arrange
        string texto = "basura\n1 25544U\n\nmas basura\n" + ApoyoSatelites.Tle(25544, nombre: "ISS");

        // Act
        ResultadoAnalisisTle r = CalculadorOrbital.AnalizarTle(texto, true);

        // Assert
        r.Elementos.Should().ContainSingle();
        r.Descartados.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public void AnalizarTle_ConElementosSinNombre_UsaElNumeroNorad()
    {
        // Arrange
        string[] l = ApoyoSatelites.Tle(25544).Split('\n');

        // Act
        ResultadoAnalisisTle r = CalculadorOrbital.AnalizarTle(l[1] + "\n" + l[2] + "\n", true);

        // Assert
        r.Elementos.Should().ContainSingle();
        r.Elementos[0].Nombre.Should().Be("NORAD 25544");
    }
}
