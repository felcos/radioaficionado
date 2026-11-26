using FluentAssertions;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Aplicacion.Tests.Demo;

/// <summary>Reloj de pruebas controlable a mano (sin esperas reales).</summary>
internal sealed class RelojDeSesionFalso : TimeProvider
{
    private DateTimeOffset _ahora;

    public RelojDeSesionFalso(DateTimeOffset inicio) => _ahora = inicio;

    public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;

    public override DateTimeOffset GetUtcNow() => _ahora;
}

/// <summary>Determinismo, densidad, dificultad en caliente y propagacion del motor de escenarios.</summary>
public sealed class MotorEscenarioDemoTests
{
    private static EscenarioDemo Concurrido() => CatalogoEscenariosDemo.Buscar("ft8-concurrida-20m")!;

    private static string Firma(PeriodoDemo p) =>
        string.Join("|", p.Senales.Select(s => $"{s.Indicativo},{s.FrecuenciaAudioHz},{s.SnrDb},{s.DeltaTiempo:0.0},{s.Texto}")) + $"#{p.Interferencia}";

    [Fact]
    public void GenerarPeriodo_MismaSemillaYEscenario_EsIdenticoEnTodasLasEjecuciones()
    {
        // Arrange
        MotorEscenarioDemo a = new(Concurrido());
        MotorEscenarioDemo b = new(Concurrido());

        // Act
        List<string> primera = Enumerable.Range(0, 60).Select(i => Firma(a.GenerarPeriodo(i))).ToList();
        List<string> segunda = Enumerable.Range(0, 60).Select(i => Firma(b.GenerarPeriodo(i))).ToList();

        // Assert
        segunda.Should().Equal(primera);
    }

    [Fact]
    public void GenerarPeriodo_SemillaDistinta_CambiaLaSecuencia()
    {
        // Arrange
        MotorEscenarioDemo a = new(Concurrido());
        MotorEscenarioDemo b = new(Concurrido() with { Semilla = 999 });

        // Act
        string uno = Firma(a.GenerarPeriodo(3));
        string otro = Firma(b.GenerarPeriodo(3));

        // Assert
        otro.Should().NotBe(uno);
    }

    [Fact]
    public void GenerarPeriodo_BandaConcurrida_ProduceAlMenos20MensajesPorPeriodo()
    {
        // Arrange
        MotorEscenarioDemo motor = new(Concurrido());

        // Act
        List<int> cantidades = Enumerable.Range(0, 200).Select(i => motor.GenerarPeriodo(i).Senales.Count).ToList();

        // Assert
        cantidades.Min().Should().BeGreaterThanOrEqualTo(20);
    }

    [Fact]
    public void GenerarPeriodo_SnrDentroDelRangoConfigurado()
    {
        // Arrange
        EscenarioDemo escenario = Concurrido() with { Dificultad = new ConfiguracionDificultad(30, -15, -5, 0, 0, 0, false, 600) };
        MotorEscenarioDemo motor = new(escenario);

        // Act
        List<int> niveles = Enumerable.Range(0, 40).SelectMany(i => motor.GenerarPeriodo(i).Senales.Select(s => s.SnrDb)).ToList();

        // Assert
        niveles.Average().Should().BeInRange(-15, -5);
    }

    [Fact]
    public void GenerarPeriodo_SinDeriva_NoMueveLaFrecuenciaDeUnaEstacion()
    {
        // Arrange
        EscenarioDemo escenario = Concurrido() with { Dificultad = new ConfiguracionDificultad(60, -15, 0, 0, 0, 0, false, 600) };
        MotorEscenarioDemo motor = new(escenario);

        // Act
        List<int> frecuencias = Enumerable.Range(0, 10).SelectMany(i => motor.GenerarPeriodo(i).Senales.Where(s => s.Indicativo == motor.Roster[0].Indicativo).Select(s => s.FrecuenciaAudioHz)).ToList();

        // Assert
        frecuencias.Distinct().Count().Should().Be(1);
    }

    [Fact]
    public void CambiarDificultad_EnCaliente_AdaptaLaBandaSinReiniciar()
    {
        // Arrange
        MotorEscenarioDemo motor = new(Concurrido());
        int antes = motor.GenerarPeriodo(5).Senales.Count;

        // Act
        motor.CambiarDificultad(new ConfiguracionDificultad(3, -20, 0, 0, 0, 0, false, 600));
        int despues = motor.GenerarPeriodo(5).Senales.Count;

        // Assert
        despues.Should().BeLessThan(antes);
    }

    [Fact]
    public void CambiarDificultad_ValoresFueraDeRango_SeSanean()
    {
        // Arrange
        MotorEscenarioDemo motor = new(Concurrido());

        // Act
        motor.CambiarDificultad(new ConfiguracionDificultad(500, 90, -90, 7, 900, 3, true, 1));

        // Assert
        motor.Dificultad.EstacionesPorPeriodo.Should().Be(60);
        motor.Dificultad.SnrMinimoDb.Should().Be(-30);
        motor.Dificultad.ProbabilidadDesvanecimiento.Should().Be(1.0);
        motor.Dificultad.PeriodoPropagacionSegundos.Should().Be(60);
    }

    [Fact]
    public void GenerarPeriodo_ConPropagacionSimulada_ElNumeroDeEstacionesCambiaConLaAperturaDeBanda()
    {
        // Arrange
        EscenarioDemo escenario = Concurrido() with { Dificultad = new ConfiguracionDificultad(30, -20, 0, 0, 0, 0, true, 600) };
        MotorEscenarioDemo motor = new(escenario);

        // Act: 40 periodos de 15 s recorren un ciclo completo de 600 s.
        List<int> cantidades = Enumerable.Range(0, 40).Select(i => motor.GenerarPeriodo(i).Senales.Count).ToList();

        // Assert
        (cantidades.Max() - cantidades.Min()).Should().BeGreaterThan(10);
    }

    [Fact]
    public void GenerarPeriodo_EstacionesQueConversan_EmitenLaSecuenciaCompletaDelModo()
    {
        // Arrange
        MotorEscenarioDemo motor = new(Concurrido() with { Dificultad = new ConfiguracionDificultad(60, -10, 5, 0, 0, 0, false, 600) });

        // Act
        List<string> mensajes = Enumerable.Range(0, 12).SelectMany(i => motor.GenerarPeriodo(i).Senales.Select(s => s.Texto)).ToList();

        // Assert
        mensajes.Should().Contain(m => m.EndsWith(" RR73")).And.Contain(m => m.EndsWith(" 73")).And.Contain(m => m.StartsWith("CQ "));
    }

    [Fact]
    public void Roster_MismaSemilla_TieneLasMismasEstacionesYTodasSonUnicas()
    {
        // Arrange
        MotorEscenarioDemo a = new(Concurrido());
        MotorEscenarioDemo b = new(Concurrido());

        // Assert
        a.Roster.Select(e => e.Indicativo).Should().Equal(b.Roster.Select(e => e.Indicativo));
        a.Roster.Select(e => e.Indicativo).Distinct().Count().Should().Be(MotorEscenarioDemo.TamanoRoster);
    }

    [Fact]
    public void Catalogo_TieneLosEscenariosPrevistosYBuscarNoDistingueMayusculas()
    {
        // Assert
        CatalogoEscenariosDemo.Todos.Count.Should().BeGreaterThanOrEqualTo(7);
        CatalogoEscenariosDemo.Buscar("PRIMER-CONTACTO").Should().NotBeNull();
        CatalogoEscenariosDemo.Buscar("no-existe").Should().BeNull();
    }
}

/// <summary>Estaciones virtuales: contactos completos, secuencia equivocada y limite de repeticiones.</summary>
public sealed class ReaccionEstacionVirtualTests
{
    private const string Yo = "EA4TST";

    private static MotorEscenarioDemo Motor() => new(CatalogoEscenariosDemo.Buscar("primer-contacto")!);

    [Fact]
    public void Reaccionar_ElUsuarioLlamaCq_ContestaUnaEstacionConSuLocalizador()
    {
        // Arrange
        ReaccionEstacionVirtual reaccion = new(Motor(), Yo);

        // Act
        RespuestaVirtual? r = reaccion.Reaccionar($"CQ {Yo} IN80", 4);

        // Assert
        r.Should().NotBeNull();
        r!.Texto.Should().StartWith($"{Yo} {r.Indicativo} ");
        r.ContactoCompletado.Should().BeFalse();
    }

    [Fact]
    public void Reaccionar_ContactoCompletoTrasUnCq_SeCierraConUnSetentaYTres()
    {
        // Arrange
        ReaccionEstacionVirtual reaccion = new(Motor(), Yo);
        RespuestaVirtual llamada = reaccion.Reaccionar($"CQ {Yo} IN80", 1)!;

        // Act
        RespuestaVirtual? rReporte = reaccion.Reaccionar($"{llamada.Indicativo} {Yo} -05", 2);
        RespuestaVirtual? cierre = reaccion.Reaccionar($"{llamada.Indicativo} {Yo} RR73", 3);

        // Assert
        rReporte!.Texto.Should().Contain(" R");
        cierre!.Texto.Should().EndWith(" 73");
        cierre.ContactoCompletado.Should().BeTrue();
        cierre.SnrEnviadoPorUsuario.Should().Be(-5);
    }

    [Fact]
    public void Reaccionar_ElUsuarioRespondeAUnaLlamada_LaEstacionDaReporteYCierraConRr73()
    {
        // Arrange
        ReaccionEstacionVirtual reaccion = new(Motor(), Yo);
        EstacionVirtual estacion = Motor().Roster[3];

        // Act
        RespuestaVirtual? reporte = reaccion.Reaccionar($"{estacion.Indicativo} {Yo} IN80", 1);
        RespuestaVirtual? rr73 = reaccion.Reaccionar($"{estacion.Indicativo} {Yo} R-07", 2);
        RespuestaVirtual? fin = reaccion.Reaccionar($"{estacion.Indicativo} {Yo} 73", 3);

        // Assert
        reporte!.Texto.Should().StartWith($"{Yo} {estacion.Indicativo} ");
        rr73!.Texto.Should().EndWith(" RR73");
        fin!.ContactoCompletado.Should().BeTrue();
        fin.Texto.Should().BeEmpty();
    }

    [Fact]
    public void Reaccionar_ContactoCompleto_EntraEnMenosDeTresMinutosDeSesion()
    {
        // Arrange: cada intercambio ocupa un periodo de 15 s (el usuario transmite y la estacion contesta en el siguiente).
        ReaccionEstacionVirtual reaccion = new(Motor(), Yo);
        int periodos = 0;

        // Act
        RespuestaVirtual llamada = reaccion.Reaccionar($"CQ {Yo} IN80", periodos++)!;
        periodos++;
        reaccion.Reaccionar($"{llamada.Indicativo} {Yo} -05", periodos++);
        periodos++;
        RespuestaVirtual cierre = reaccion.Reaccionar($"{llamada.Indicativo} {Yo} RR73", periodos++)!;
        periodos++;

        // Assert
        cierre.ContactoCompletado.Should().BeTrue();
        (periodos * 15).Should().BeLessThan(180);
    }

    [Fact]
    public void Reaccionar_SecuenciaEquivocada_RepiteElUltimoMensajeHastaTresVecesYLuegoIgnora()
    {
        // Arrange
        ReaccionEstacionVirtual reaccion = new(Motor(), Yo);
        RespuestaVirtual llamada = reaccion.Reaccionar($"CQ {Yo} IN80", 1)!;
        string equivocado = $"{llamada.Indicativo} {Yo} RR73";

        // Act
        List<RespuestaVirtual?> respuestas = Enumerable.Range(0, ReaccionEstacionVirtual.RepeticionesMaximas + 2).Select(i => reaccion.Reaccionar(equivocado, 2 + i)).ToList();

        // Assert
        respuestas.Take(ReaccionEstacionVirtual.RepeticionesMaximas).Should().OnlyContain(r => r != null && r.Texto == llamada.Texto);
        respuestas.Skip(ReaccionEstacionVirtual.RepeticionesMaximas).Should().OnlyContain(r => r == null);
    }

    [Fact]
    public void Reaccionar_MensajeNoDirigidoAEstacionVirtual_Ignora()
    {
        // Arrange
        ReaccionEstacionVirtual reaccion = new(Motor(), Yo);

        // Act
        RespuestaVirtual? r = reaccion.Reaccionar("K1ABC W9XYZ -10", 1);

        // Assert
        r.Should().BeNull();
    }

    [Fact]
    public void Reaccionar_MismaSemillaYMismoIndice_ContestaLaMismaEstacion()
    {
        // Arrange
        ReaccionEstacionVirtual a = new(Motor(), Yo);
        ReaccionEstacionVirtual b = new(Motor(), Yo);

        // Act
        RespuestaVirtual? ra = a.Reaccionar($"CQ {Yo} IN80", 7);
        RespuestaVirtual? rb = b.Reaccionar($"CQ {Yo} IN80", 7);

        // Assert
        rb!.Indicativo.Should().Be(ra!.Indicativo);
    }

    [Fact]
    public void Constructor_SinIndicativo_Lanza()
    {
        // Act
        Action accion = () => new ReaccionEstacionVirtual(Motor(), " ");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }
}
