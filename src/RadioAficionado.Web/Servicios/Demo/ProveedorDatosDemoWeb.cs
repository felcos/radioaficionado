using System.Globalization;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Web.Servicios.Demo;

/// <summary>Escenario de operacion que la Web ofrece en su vista de demostracion.</summary>
/// <param name="Id">Identificador estable del escenario del motor demo.</param>
/// <param name="ClaveNombre">Clave de recurso (<c>RecursoDemoWeb</c>) con el nombre legible.</param>
/// <param name="FrecuenciaHz">Frecuencia del dial.</param>
/// <param name="Modo">Modo (FT8 o FT4).</param>
/// <param name="Banda">Nombre de la banda.</param>
public sealed record EscenarioOperacionDemoWeb(string Id, string ClaveNombre, long FrecuenciaHz, string Modo, string Banda);

/// <summary>Un spot simulado del DX Cluster de demostracion.</summary>
/// <param name="Dx">Indicativo de la estacion reportada.</param>
/// <param name="Spotter">Indicativo de quien la reporta.</param>
/// <param name="FrecuenciaKhz">Frecuencia en kHz.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Snr">Relacion senal a ruido en dB.</param>
/// <param name="Utc">Instante UTC del spot.</param>
public sealed record SpotDemoWeb(string Dx, string Spotter, double FrecuenciaKhz, string Modo, int Snr, DateTimeOffset Utc);

/// <summary>Periodo de 15 s de la banda simulada, listo para serializar.</summary>
/// <param name="Indice">Indice absoluto del periodo (segundos Unix / 15).</param>
/// <param name="InicioUtc">Inicio del periodo.</param>
/// <param name="Senales">Senales del periodo (indicativo, cuadricula, tono, SNR, DT y mensaje).</param>
/// <param name="Interferencia">True si hay una portadora interferente.</param>
/// <param name="FactorPropagacion">Apertura de la banda, de 0 a 1.</param>
public sealed record PeriodoOperacionDemoWeb(long Indice, DateTimeOffset InicioUtc, IReadOnlyList<SenalDemo> Senales, bool Interferencia, double FactorPropagacion);

/// <summary>Estado simulado de la radio mas lo ultimo que "oye" la estacion de demostracion.</summary>
/// <param name="Escenario">Escenario activo.</param>
/// <param name="FrecuenciaHz">Frecuencia del dial.</param>
/// <param name="PotenciaVatios">Potencia simulada.</param>
/// <param name="Roe">ROE simulado.</param>
/// <param name="NivelSMeter">Nivel de 0 a 1 para la barra del S-meter.</param>
/// <param name="TextoSMeter">Texto del S-meter (por ejemplo <c>S7</c> o <c>S9+10</c>).</param>
/// <param name="Periodos">Periodos recientes, del mas antiguo al mas reciente.</param>
/// <param name="Spots">Spots recientes del DX Cluster simulado, del mas nuevo al mas antiguo.</param>
/// <param name="UtcActual">Instante UTC de la instantanea.</param>
public sealed record InstantaneaOperacionDemoWeb(
    EscenarioOperacionDemoWeb Escenario,
    long FrecuenciaHz,
    double PotenciaVatios,
    double Roe,
    double NivelSMeter,
    string TextoSMeter,
    IReadOnlyList<PeriodoOperacionDemoWeb> Periodos,
    IReadOnlyList<SpotDemoWeb> Spots,
    DateTimeOffset UtcActual);

/// <summary>
/// Origen de los datos de demostracion de la Web publica (PRP paridad web/app). Determinista, en memoria y sin base de datos:
/// reutiliza el motor de escenarios del modo demo (<see cref="MotorEscenarioDemo"/>) y nunca escribe nada. Lo que genera no se
/// mezcla jamas con datos reales: lo ve el visitante anonimo (o quien pida la demostracion de forma explicita).
/// </summary>
public interface IProveedorDatosDemoWeb
{
    /// <summary>Indicativo ficticio del propietario de la demostracion.</summary>
    string IndicativoDemo { get; }

    /// <summary>Escenarios de operacion disponibles.</summary>
    IReadOnlyList<EscenarioOperacionDemoWeb> Escenarios { get; }

    /// <summary>Libro de contactos de demostracion (mas reciente primero). Los ids son estables mientras viva el proceso y el dia.</summary>
    /// <returns>Contactos simulados.</returns>
    IReadOnlyList<Qso> ObtenerQsos();

    /// <summary>Genera la instantanea de operacion para un escenario y un instante.</summary>
    /// <param name="escenarioId">Identificador del escenario; si no existe se usa el de por defecto.</param>
    /// <param name="ahora">Instante UTC de referencia.</param>
    /// <param name="periodos">Numero de periodos recientes a incluir (1 a 40).</param>
    /// <returns>Instantanea simulada.</returns>
    InstantaneaOperacionDemoWeb ObtenerInstantanea(string? escenarioId, DateTimeOffset ahora, int periodos);
}

/// <summary>Implementacion por defecto de <see cref="IProveedorDatosDemoWeb"/>.</summary>
public sealed class ProveedorDatosDemoWeb : IProveedorDatosDemoWeb
{
    /// <summary>Numero de contactos del libro de demostracion.</summary>
    public const int TotalQsosDemo = 420;

    private const string IndicativoPropioDemo = "EA0DEMO";
    private const double SegundosPorPeriodo = 15.0;
    private const long SemillaLibro = 20_261_126;

    // Frecuencias de dial y modos del libro (ademas de las de los escenarios FT8/FT4): mezcla de SSB, CW y digitales.
    private static readonly (long Hz, ModoOperacion Modo)[] _ranuras =
    {
        (3_750_000, ModoOperacion.SSB), (7_150_000, ModoOperacion.SSB), (14_250_000, ModoOperacion.SSB), (21_300_000, ModoOperacion.SSB),
        (28_450_000, ModoOperacion.SSB), (144_300_000, ModoOperacion.SSB), (7_030_000, ModoOperacion.CW), (14_025_000, ModoOperacion.CW),
        (10_118_000, ModoOperacion.CW), (18_100_000, ModoOperacion.FT8), (10_136_000, ModoOperacion.FT8), (50_313_000, ModoOperacion.FT8)
    };

    private readonly TimeProvider _reloj;
    private readonly Dictionary<string, MotorEscenarioDemo> _motores = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _bloqueo = new();
    private DateOnly _diaLibro;
    private IReadOnlyList<Qso> _libro = Array.Empty<Qso>();

    /// <summary>Crea el proveedor.</summary>
    /// <param name="reloj">Reloj (se inyecta uno fijo en las pruebas).</param>
    public ProveedorDatosDemoWeb(TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        List<EscenarioOperacionDemoWeb> escenarios = new();
        foreach (EscenarioDemo escenario in CatalogoEscenariosDemo.Todos)
        {
            _motores[escenario.Id] = new MotorEscenarioDemo(escenario);
            BandaRadio? banda = Frecuencia.DesdeHz(escenario.FrecuenciaHz).ObtenerBanda();
            escenarios.Add(new EscenarioOperacionDemoWeb(
                escenario.Id,
                "Demo_Op_Esc_" + escenario.Id,
                escenario.FrecuenciaHz,
                escenario.Modo.ToString(),
                banda?.ObtenerNombre() ?? string.Empty));
        }

        Escenarios = escenarios;
    }

    /// <inheritdoc />
    public string IndicativoDemo => IndicativoPropioDemo;

    /// <inheritdoc />
    public IReadOnlyList<EscenarioOperacionDemoWeb> Escenarios { get; }

    /// <inheritdoc />
    public IReadOnlyList<Qso> ObtenerQsos()
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        DateOnly dia = DateOnly.FromDateTime(ahora.UtcDateTime);
        lock (_bloqueo)
        {
            if (_libro.Count == 0 || _diaLibro != dia)
            {
                _libro = ConstruirLibro(ahora);
                _diaLibro = dia;
            }

            return _libro;
        }
    }

    /// <inheritdoc />
    public InstantaneaOperacionDemoWeb ObtenerInstantanea(string? escenarioId, DateTimeOffset ahora, int periodos)
    {
        EscenarioOperacionDemoWeb escenario = Escenarios.FirstOrDefault(e => string.Equals(e.Id, escenarioId, StringComparison.OrdinalIgnoreCase))
            ?? Escenarios.First(e => e.Id == CatalogoEscenariosDemo.IdPorDefecto);
        MotorEscenarioDemo motor = _motores[escenario.Id];
        int cantidad = Math.Clamp(periodos, 1, 40);
        long indiceActual = (long)Math.Floor(ahora.ToUnixTimeSeconds() / SegundosPorPeriodo);

        List<PeriodoOperacionDemoWeb> lista = new(cantidad);
        for (long indice = indiceActual - cantidad + 1; indice <= indiceActual; indice++)
        {
            PeriodoDemo periodo = motor.GenerarPeriodo(indice);
            lista.Add(new PeriodoOperacionDemoWeb(
                indice,
                DateTimeOffset.FromUnixTimeSeconds((long)(indice * SegundosPorPeriodo)),
                periodo.Senales,
                periodo.Interferencia,
                periodo.FactorPropagacion));
        }

        PeriodoOperacionDemoWeb ultimo = lista[^1];
        int mejorSnr = ultimo.Senales.Count == 0 ? -30 : ultimo.Senales.Max(s => s.SnrDb);
        double nivel = Math.Clamp((mejorSnr + 30) / 60.0, 0.0, 1.0);

        EscenarioDemo origen = motor.Escenario;
        return new InstantaneaOperacionDemoWeb(
            escenario,
            origen.FrecuenciaHz,
            origen.PotenciaVatios,
            Math.Round(origen.Medidores.RoeBase, 1),
            nivel,
            TextoSMeter(nivel),
            lista,
            ConstruirSpots(motor, escenario, indiceActual, ahora),
            ahora);
    }

    /// <summary>Convierte un nivel de 0 a 1 en el texto de un S-meter (S1 a S9 y S9 mas dB).</summary>
    /// <param name="nivel">Nivel de 0 a 1.</param>
    /// <returns>Texto como <c>S6</c> o <c>S9+20</c>.</returns>
    public static string TextoSMeter(double nivel)
    {
        double acotado = Math.Clamp(nivel, 0.0, 1.0);
        double s = acotado * 12.0;
        if (s <= 9.0)
        {
            return "S" + Math.Max(1, (int)Math.Round(s)).ToString(CultureInfo.InvariantCulture);
        }

        int mas = (int)Math.Round((s - 9.0) * 10.0 / 10.0) * 10;
        return "S9+" + mas.ToString(CultureInfo.InvariantCulture);
    }

    private static IReadOnlyList<SpotDemoWeb> ConstruirSpots(MotorEscenarioDemo motor, EscenarioOperacionDemoWeb escenario, long indiceActual, DateTimeOffset ahora)
    {
        // Un spot nuevo cada minuto aproximadamente: 15 spots estables para un mismo instante.
        long ventana = indiceActual / 4;
        List<SpotDemoWeb> spots = new(15);
        IReadOnlyList<EstacionVirtual> roster = motor.Roster;
        for (int i = 0; i < 15; i++)
        {
            long n = ventana - i;
            GeneradorAleatorioDemo azar = new(unchecked((motor.Escenario.Semilla * 7_919L) + n));
            int posicionDx = azar.Siguiente(0, roster.Count);
            int posicionSpotter = azar.Siguiente(0, roster.Count);
            if (posicionSpotter == posicionDx)
            {
                posicionSpotter = (posicionDx + 1) % roster.Count;
            }

            EstacionVirtual dx = roster[posicionDx];
            EstacionVirtual spotter = roster[posicionSpotter];
            double khz = (escenario.FrecuenciaHz / 1000.0) + (dx.FrecuenciaBaseHz / 1000.0);
            spots.Add(new SpotDemoWeb(
                dx.Indicativo,
                spotter.Indicativo,
                Math.Round(khz, 1),
                escenario.Modo,
                azar.Siguiente(-22, 12),
                ahora - TimeSpan.FromSeconds((i * 60) + azar.Siguiente(0, 45))));
        }

        return spots;
    }

    private IReadOnlyList<Qso> ConstruirLibro(DateTimeOffset ahora)
    {
        GeneradorAleatorioDemo azar = new(SemillaLibro);
        Indicativo propio = new(IndicativoPropioDemo);
        List<(MotorEscenarioDemo Motor, EscenarioDemo Escenario)> fuentes = CatalogoEscenariosDemo.Todos
            .Select(e => (_motores[e.Id], e))
            .ToList();
        DateTimeOffset inicioHoy = new(ahora.UtcDateTime.Date, TimeSpan.Zero);
        DateTimeOffset limite = ahora - TimeSpan.FromHours(1);
        int[] potencias = { 5, 10, 25, 50, 100 };
        List<Qso> qsos = new(TotalQsosDemo);

        for (int i = 0; i < TotalQsosDemo; i++)
        {
            (MotorEscenarioDemo motor, EscenarioDemo escenario) = fuentes[azar.Siguiente(0, fuentes.Count)];
            EstacionVirtual estacion = motor.Roster[azar.Siguiente(0, motor.Roster.Count)];

            long hz;
            ModoOperacion modo;
            if (azar.SiguienteDouble() < 0.55)
            {
                hz = escenario.FrecuenciaHz;
                modo = escenario.Modo;
            }
            else
            {
                (long ranuraHz, ModoOperacion ranuraModo) = _ranuras[azar.Siguiente(0, _ranuras.Length)];
                hz = ranuraHz;
                modo = ranuraModo;
            }

            // Mas contactos recientes que antiguos (actividad de unos 13 meses).
            int dias = (int)(Math.Pow(azar.SiguienteDouble(), 1.7) * 395);
            DateTimeOffset inicio = inicioHoy.AddDays(-dias).AddMinutes(azar.Siguiente(0, 24 * 60));
            while (inicio > limite)
            {
                inicio = inicio.AddDays(-1);
            }

            bool digital = modo is ModoOperacion.FT8 or ModoOperacion.FT4;
            string enviado = digital ? MotorEscenarioDemo.FormatearReporte(azar.Siguiente(-20, 8)) : (modo == ModoOperacion.CW ? "599" : "59");
            string recibido = digital ? MotorEscenarioDemo.FormatearReporte(azar.Siguiente(-20, 8)) : (modo == ModoOperacion.CW ? "579" : "57");

            Qso qso = Qso.Crear(
                propio,
                new Indicativo(estacion.Indicativo),
                inicio,
                Frecuencia.DesdeHz(hz),
                modo,
                enviado,
                potencias[azar.Siguiente(0, potencias.Length)],
                new Localizador(estacion.Localizador));
            qso.Completar(inicio.AddMinutes(1 + azar.Siguiente(0, 4)), recibido);
            qsos.Add(qso);
        }

        return qsos.OrderByDescending(q => q.FechaHoraInicio).ToList();
    }
}
