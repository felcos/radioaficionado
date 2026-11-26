using FluentAssertions;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Satelites;

namespace RadioAficionado.Servicio.Tests.Satelites;

/// <summary>
/// Criterios de exito del PRP medidos con el modelo orbital real (SGP4) y la politica del planificador, sin red ni hardware:
/// tolerancia de frecuencia tras cada actualizacion y error de apuntado del rotor con velocidad limitada.
/// </summary>
public sealed class CriteriosDeExitoTests
{
    private static readonly Coordenadas _madrid = new(40.4168, -3.7038);

    private static string[] LineasIss()
    {
        string l1 = "1 25544U 98067A   24001.50000000  .00016717  00000-0  10270-3 0  900";
        string l2 = "2 25544  51.6400 208.5000 0007417  50.2000 100.3000 15.4956000040000";
        return new[] { "ISS", Suma(l1), Suma(l2) };
    }

    private static string Suma(string l68)
    {
        string l = l68.PadRight(68).Substring(0, 68);
        int suma = l.Sum(c => char.IsDigit(c) ? c - '0' : c == '-' ? 1 : 0);
        return l + (suma % 10);
    }

    private static (Tle Tle, IReadOnlyList<PasoSatelite> Pasos) Pasos(double elevacionMinima = 5.0, int dias = 3)
    {
        string[] l = LineasIss();
        Tle tle = CalculadorOrbital.ParsearTle(l[0], l[1], l[2], true);
        SateliteAmateur sat = new(25544, "ISS", "RS0ISS", Array.Empty<TransponderSatelite>(), true);
        return (tle, CalculadorOrbital.PredecirPasos(tle, sat, _madrid, tle.Epoca, tle.Epoca.AddDays(dias), elevacionMinima));
    }

    private static TransponderSatelite Transpondedor(ModoOperacion modo, double bajadaMHz, double subidaMHz)
    {
        return new TransponderSatelite("Prueba", Frecuencia.DesdeMHz(subidaMHz), Frecuencia.DesdeMHz(bajadaMHz), modo, modo == ModoOperacion.SSB)
        {
            AnchoBandaHz = modo == ModoOperacion.SSB ? 60000 : 0
        };
    }

    [Theory]
    [InlineData(ModoOperacion.FM, 436.795, 145.850, 200.0)]
    [InlineData(ModoOperacion.FM, 145.800, 145.200, 200.0)]
    [InlineData(ModoOperacion.SSB, 435.610, 145.965, 50.0)]
    [InlineData(ModoOperacion.CW, 435.605, 435.605, 50.0)]
    public void Frecuencia_TrasCadaActualizacion_QuedaDentroDeLaToleranciaDelCriterio(ModoOperacion modo, double bajadaMHz, double subidaMHz, double toleranciaHz)
    {
        // Arrange
        (Tle tle, IReadOnlyList<PasoSatelite> pasos) = Pasos(5.0, 3);
        pasos.Should().NotBeEmpty();
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(tle);
        TransponderSatelite transpondedor = Transpondedor(modo, bajadaMHz, subidaMHz);
        double peor = 0.0;
        int actualizaciones = 0;

        // Act
        foreach (PasoSatelite paso in pasos.Take(5))
        {
            PlanificadorSeguimiento planificador = new(new ConfiguracionSeguimiento(), transpondedor, new LimitadorRotor(new LimitesRotor()));
            long? enviada = null;
            for (DateTime t = paso.Aos; t <= paso.Los; t = t.AddSeconds(1))
            {
                EstadoDopplerSatelite estado = CalculadorOrbital.CalcularEstado(propagador, _madrid, t);
                if (estado.Posicion.Elevacion < 5.0)
                {
                    continue;
                }

                PlanDeOrdenes plan = planificador.Planificar(estado, estado, null, 1.0, false);
                long ideal = plan.Correccion.BajadaHz;
                if (plan.EnviarBajada)
                {
                    enviada = ideal;
                    planificador.ConfirmarBajada(ideal);
                }

                long aplicada = enviada ?? ideal;
                peor = Math.Max(peor, Math.Abs(ideal - aplicada));
                actualizaciones++;
            }
        }

        // Assert
        actualizaciones.Should().BeGreaterThan(500);
        peor.Should().BeLessThan(toleranciaHz, $"tras cada actualizacion la bajada debe estar a menos de {toleranciaHz} Hz de la ideal");
    }

    [Fact]
    public void Rotor_ConVelocidadLimitadaA6GradosPorSegundo_SigueAlSatelitePorDebajoDeTresGradosEnPasosNoCenitales()
    {
        // Arrange
        (Tle tle, IReadOnlyList<PasoSatelite> pasos) = Pasos(10.0, 4);
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(tle);
        List<PasoSatelite> candidatos = pasos.Where(p => p.ElevacionMaxima is >= 10.0 and <= 70.0).Take(6).ToList();
        candidatos.Should().NotBeEmpty();
        LimitesRotor limites = new() { Configurado = true, AzimutMinimo = 0.0, AzimutMaximo = 450.0, ElevacionMinima = 0.0, ElevacionMaxima = 90.0, VelocidadMaximaAzimut = 6.0, VelocidadMaximaElevacion = 6.0 };
        double peor = 0.0;

        // Act
        foreach (PasoSatelite paso in candidatos)
        {
            List<double> azimuts = new();
            for (DateTime t = paso.Aos; t <= paso.Los; t = t.AddSeconds(10))
            {
                azimuts.Add(CalculadorOrbital.CalcularEstado(propagador, _madrid, t).Posicion.Azimut);
            }

            ResultadoPlanGiro plan = LimitadorRotor.PlanificarGiro(azimuts, null, limites);
            plan.Posible.Should().BeTrue();
            LimitadorRotor limitador = new(limites);
            ObjetivoRotor rotor = new(plan.AzimutInicial, 0.0);
            limitador.FijarReferencia(rotor);
            bool colocado = false;
            for (DateTime t = paso.Aos; t <= paso.Los; t = t.AddSeconds(1))
            {
                PosicionSatelite pos = CalculadorOrbital.CalcularEstado(propagador, _madrid, t).Posicion;
                if (pos.Elevacion < 5.0)
                {
                    continue;
                }

                if (!colocado)
                {
                    // Preparacion del servicio: el rotor espera ya en el punto donde empieza el seguimiento.
                    rotor = limitador.Limitar(pos.Azimut, pos.Elevacion, rotor, 0.0).Objetivo;
                    colocado = true;
                }

                ResultadoLimitador r = limitador.Limitar(pos.Azimut, pos.Elevacion, rotor, 1.0);
                r.Enviar.Should().BeTrue();
                rotor = r.Objetivo;
                double dAz = Math.Abs(((rotor.Azimut - pos.Azimut + 540.0) % 360.0) - 180.0);
                double error = Math.Max(Math.Abs(rotor.Elevacion - pos.Elevacion), dAz * Math.Cos(pos.Elevacion * Math.PI / 180.0));
                peor = Math.Max(peor, error);
            }
        }

        // Assert
        peor.Should().BeLessThan(3.0, "criterio de exito: error de apuntado menor de 3 grados cuando la velocidad del rotor lo permite");
    }

    [Fact]
    public void Rotor_NuncaSaleDeLosLimitesConfigurados_EnVariosPasos()
    {
        // Arrange
        (Tle tle, IReadOnlyList<PasoSatelite> pasos) = Pasos(5.0, 3);
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(tle);
        LimitesRotor limites = new() { Configurado = true, AzimutMinimo = 0.0, AzimutMaximo = 450.0, ElevacionMinima = 0.0, ElevacionMaxima = 90.0, VelocidadMaximaAzimut = 6.0, VelocidadMaximaElevacion = 6.0 };
        int incumplimientos = 0;
        int ordenes = 0;

        // Act
        foreach (PasoSatelite paso in pasos.Take(8))
        {
            List<double> azimuts = new();
            for (DateTime t = paso.Aos; t <= paso.Los; t = t.AddSeconds(10))
            {
                azimuts.Add(CalculadorOrbital.CalcularEstado(propagador, _madrid, t).Posicion.Azimut);
            }

            ResultadoPlanGiro plan = LimitadorRotor.PlanificarGiro(azimuts, null, limites);
            if (!plan.Posible)
            {
                continue;
            }

            LimitadorRotor limitador = new(limites);
            ObjetivoRotor rotor = new(plan.AzimutInicial, 0.0);
            limitador.FijarReferencia(rotor);
            for (DateTime t = paso.Aos; t <= paso.Los; t = t.AddSeconds(1))
            {
                PosicionSatelite pos = CalculadorOrbital.CalcularEstado(propagador, _madrid, t).Posicion;
                ResultadoLimitador r = limitador.Limitar(pos.Azimut, Math.Max(0.0, pos.Elevacion), rotor, 1.0);
                if (!r.Enviar)
                {
                    continue;
                }

                ordenes++;
                rotor = r.Objetivo;
                if (rotor.Azimut < limites.AzimutMinimo - 1e-9 || rotor.Azimut > limites.AzimutMaximo + 1e-9
                    || rotor.Elevacion < limites.ElevacionMinima - 1e-9 || rotor.Elevacion > limites.ElevacionMaxima + 1e-9)
                {
                    incumplimientos++;
                }
            }
        }

        // Assert
        ordenes.Should().BeGreaterThan(1000);
        incumplimientos.Should().Be(0, "criterio de exito: 0 incumplimientos de los limites");
    }

    [Fact]
    public void Doppler_EntreActualizaciones_ElDesfaseMaximoEnUhfFmQuedaDocumentado()
    {
        // Arrange (medida para DEUDA.md: la deriva de la bajada entre dos ordenes de 1 s en el peor paso)
        (Tle tle, IReadOnlyList<PasoSatelite> pasos) = Pasos(5.0, 2);
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(tle);
        double maximoHzPorSegundo = 0.0;

        // Act
        foreach (PasoSatelite paso in pasos.Take(6))
        {
            long? anterior = null;
            for (DateTime t = paso.Aos; t <= paso.Los; t = t.AddSeconds(1))
            {
                EstadoDopplerSatelite e = CalculadorOrbital.CalcularEstado(propagador, _madrid, t);
                long f = CalculadorDoppler.BajadaRecibidaHz(436_795_000, e.Beta);
                if (anterior.HasValue)
                {
                    maximoHzPorSegundo = Math.Max(maximoHzPorSegundo, Math.Abs(f - anterior.Value));
                }

                anterior = f;
            }
        }

        // Assert
        maximoHzPorSegundo.Should().BeInRange(20.0, 300.0, "a 437 MHz en orbita baja la bajada cambia hasta ~200 Hz por segundo en un paso cenital");
    }
}
