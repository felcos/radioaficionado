using System.Globalization;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Demo;

/// <summary>Generador pseudoaleatorio determinista (xorshift64*) independiente de la version de .NET.</summary>
public sealed class GeneradorAleatorioDemo
{
    private ulong _estado;

    /// <summary>Crea el generador con una semilla cualquiera (incluido 0).</summary>
    /// <param name="semilla">Semilla.</param>
    public GeneradorAleatorioDemo(long semilla)
    {
        ulong z = unchecked((ulong)semilla + 0x9E3779B97F4A7C15UL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        _estado = z ^ (z >> 31);
        if (_estado == 0)
        {
            _estado = 0x2545F4914F6CDD1DUL;
        }
    }

    /// <summary>Siguiente entero de 64 bits sin signo.</summary>
    /// <returns>Valor.</returns>
    public ulong SiguienteU64()
    {
        _estado ^= _estado >> 12;
        _estado ^= _estado << 25;
        _estado ^= _estado >> 27;
        return unchecked(_estado * 0x2545F4914F6CDD1DUL);
    }

    /// <summary>Numero uniforme en [0, 1).</summary>
    /// <returns>Valor.</returns>
    public double SiguienteDouble() => (SiguienteU64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Entero uniforme en [minimo, maximo).</summary>
    /// <param name="minimo">Minimo inclusivo.</param>
    /// <param name="maximo">Maximo exclusivo.</param>
    /// <returns>Valor.</returns>
    public int Siguiente(int minimo, int maximo) => maximo <= minimo ? minimo : minimo + (int)(SiguienteDouble() * (maximo - minimo));

    /// <summary>Numero gaussiano de media 0 y desviacion 1 (Box-Muller).</summary>
    /// <returns>Valor.</returns>
    public double SiguienteGaussiano()
    {
        double u1 = 1.0 - SiguienteDouble();
        double u2 = SiguienteDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}

/// <summary>Catalogo de escenarios predefinidos de la demo (los nombres se traducen con la clave <c>Demo_Esc_{Id}</c>).</summary>
public static class CatalogoEscenariosDemo
{
    /// <summary>Identificador del escenario por defecto.</summary>
    public const string IdPorDefecto = "ft8-concurrida-20m";

    /// <summary>Escenarios predefinidos.</summary>
    public static IReadOnlyList<EscenarioDemo> Todos { get; } = new List<EscenarioDemo>
    {
        new("ft8-concurrida-20m", "Banda FT8 concurrida en 20 m", ModoOperacion.FT8, 14_074_000, 20241, new ConfiguracionDificultad(28, -22, 8, 0.15, 3, 0.05, false, 600), FalloRadioDemo.Ninguno, 25, PerfilMedidoresDemo.PorDefecto, true, true),
        new("primer-contacto", "Primer contacto guiado", ModoOperacion.FT8, 14_074_000, 7, new ConfiguracionDificultad(6, -12, 8, 0.02, 1, 0.0, false, 600), FalloRadioDemo.Ninguno, 10, PerfilMedidoresDemo.PorDefecto, false, true),
        new("ft4-concurso", "FT4 de concurso", ModoOperacion.FT4, 14_080_000, 3131, new ConfiguracionDificultad(22, -18, 10, 0.2, 4, 0.08, false, 600), FalloRadioDemo.Ninguno, 50, PerfilMedidoresDemo.PorDefecto, true, true),
        new("llamada-general-avalancha", "Llamada general con avalancha", ModoOperacion.FT8, 7_074_000, 99, new ConfiguracionDificultad(45, -24, 12, 0.25, 4, 0.1, false, 600), FalloRadioDemo.Ninguno, 50, PerfilMedidoresDemo.PorDefecto, true, true),
        new("banda-casi-vacia", "Banda casi vacia con ruido", ModoOperacion.FT8, 28_074_000, 5, new ConfiguracionDificultad(2, -26, -8, 0.4, 2, 0.1, true, 300), FalloRadioDemo.Ninguno, 10, PerfilMedidoresDemo.PorDefecto, false, true),
        new("ruido-interferencias", "Mucho ruido e interferencias", ModoOperacion.FT8, 21_074_000, 4242, new ConfiguracionDificultad(14, -28, -4, 0.45, 6, 0.6, true, 480), FalloRadioDemo.Ninguno, 25, PerfilMedidoresDemo.PorDefecto, true, true),
        new("fallo-radio", "Fallo del radio", ModoOperacion.FT8, 14_074_000, 808, new ConfiguracionDificultad(10, -20, 5, 0.1, 2, 0.02, false, 600), FalloRadioDemo.TransmisionAtascada, 25, new PerfilMedidoresDemo(1.3, 4.0, 0.9), false, true)
    };

    /// <summary>Busca un escenario predefinido por identificador.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>Escenario o nulo.</returns>
    public static EscenarioDemo? Buscar(string? id) =>
        Todos.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Generador determinista de la banda simulada: dado un escenario y un indice de periodo devuelve siempre las mismas estaciones,
/// mensajes y niveles (misma semilla, misma secuencia) y se adapta a cambios de dificultad en caliente.
/// </summary>
public sealed class MotorEscenarioDemo
{
    /// <summary>Estaciones del roster fijo derivado de la semilla.</summary>
    public const int TamanoRoster = 64;

    /// <summary>Frecuencia de audio minima de las estaciones.</summary>
    public const int FrecuenciaMinimaHz = 300;

    private const int FranjaHz = 45;
    private const int Franjas = 56;
    private static readonly string[] _prefijos = { "K", "W", "N", "DL", "EA", "F", "G", "I", "JA", "VK", "PA", "SP", "OK", "ON", "LU", "PY", "VE", "HB9", "SM", "CT" };

    private readonly object _bloqueo = new();
    private readonly EstacionVirtual[] _roster;
    private ConfiguracionDificultad _dificultad;

    /// <summary>Crea el motor para un escenario.</summary>
    /// <param name="escenario">Escenario (se sanea su dificultad).</param>
    public MotorEscenarioDemo(EscenarioDemo escenario)
    {
        ArgumentNullException.ThrowIfNull(escenario);
        Escenario = escenario;
        _dificultad = escenario.Dificultad.Sanear();
        _roster = ConstruirRoster(escenario.Semilla);
    }

    /// <summary>Escenario del motor.</summary>
    public EscenarioDemo Escenario { get; }

    /// <summary>Dificultad vigente.</summary>
    public ConfiguracionDificultad Dificultad
    {
        get
        {
            lock (_bloqueo)
            {
                return _dificultad;
            }
        }
    }

    /// <summary>Estaciones del roster (para las estaciones virtuales que contestan).</summary>
    public IReadOnlyList<EstacionVirtual> Roster => _roster;

    /// <summary>Cambia la dificultad en caliente: la banda se adapta desde el siguiente periodo.</summary>
    /// <param name="dificultad">Nueva dificultad.</param>
    public void CambiarDificultad(ConfiguracionDificultad dificultad)
    {
        ArgumentNullException.ThrowIfNull(dificultad);
        lock (_bloqueo)
        {
            _dificultad = dificultad.Sanear();
        }
    }

    /// <summary>Busca una estacion del roster por indicativo.</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <returns>Estacion o nula.</returns>
    public EstacionVirtual? BuscarEstacion(string? indicativo) =>
        _roster.FirstOrDefault(e => string.Equals(e.Indicativo, indicativo, StringComparison.OrdinalIgnoreCase));

    /// <summary>Factor de apertura de la banda (0 a 1) en un periodo.</summary>
    /// <param name="indice">Indice del periodo.</param>
    /// <returns>Factor.</returns>
    public double FactorPropagacion(long indice)
    {
        ConfiguracionDificultad d = Dificultad;
        if (!d.PropagacionSimulada)
        {
            return 1.0;
        }

        double fase = 2.0 * Math.PI * (indice * 15.0) / d.PeriodoPropagacionSegundos;
        return 0.1 + (0.9 * (0.5 + (0.5 * Math.Sin(fase))));
    }

    /// <summary>Genera el periodo con el indice indicado (determinista en semilla, indice y dificultad).</summary>
    /// <param name="indice">Indice del periodo (0 es el primero).</param>
    /// <returns>Periodo con sus senales.</returns>
    public PeriodoDemo GenerarPeriodo(long indice)
    {
        ConfiguracionDificultad d = Dificultad;
        GeneradorAleatorioDemo azar = new(unchecked((Escenario.Semilla * 1_000_003L) + indice));
        double factor = FactorPropagacion(indice);
        double objetivo = d.EstacionesPorPeriodo * factor;
        int cantidad = (int)Math.Round(objetivo + ((azar.SiguienteDouble() - 0.5) * 0.2 * objetivo));
        cantidad = Math.Clamp(cantidad, d.EstacionesPorPeriodo > 0 && factor > 0.5 ? 1 : 0, _roster.Length);

        // Seleccion de estaciones: se baraja el roster por pares (para que las conversaciones sean coherentes).
        int pares = _roster.Length / 2;
        int[] orden = Enumerable.Range(0, pares).ToArray();
        for (int i = orden.Length - 1; i > 0; i--)
        {
            int j = azar.Siguiente(0, i + 1);
            (orden[i], orden[j]) = (orden[j], orden[i]);
        }

        List<SenalDemo> senales = new(cantidad);
        foreach (int par in orden)
        {
            if (senales.Count >= cantidad)
            {
                break;
            }

            for (int lado = 0; lado < 2 && senales.Count < cantidad; lado++)
            {
                EstacionVirtual estacion = _roster[(par * 2) + lado];
                EstacionVirtual pareja = _roster[(par * 2) + (1 - lado)];
                senales.Add(CrearSenal(estacion, pareja, lado == 0, par, indice, d, azar));
            }
        }

        bool interferencia = azar.SiguienteDouble() < d.ProbabilidadInterferencia;
        return new PeriodoDemo(indice, senales, interferencia, factor);
    }

    private SenalDemo CrearSenal(EstacionVirtual estacion, EstacionVirtual pareja, bool esA, int par, long indice, ConfiguracionDificultad d, GeneradorAleatorioDemo azar)
    {
        double rango = Math.Max(1, d.SnrMaximoDb - d.SnrMinimoDb);
        double snr = d.SnrMinimoDb + (estacion.NivelBase * rango) + (azar.SiguienteGaussiano() * 1.5);
        if (azar.SiguienteDouble() < d.ProbabilidadDesvanecimiento)
        {
            snr -= 6 + (azar.SiguienteDouble() * 6);
        }

        int snrEntero = (int)Math.Clamp(Math.Round(snr), -30, 30);
        int deriva = d.DerivaHz == 0 ? 0 : (int)Math.Round(Math.Sin((indice * 0.31) + estacion.Fase) * d.DerivaHz);
        int frecuencia = Math.Clamp(estacion.FrecuenciaBaseHz + deriva, FrecuenciaMinimaHz, 2900);
        double dt = Math.Round(-0.3 + (azar.SiguienteDouble() * 1.1), 1);
        string texto = ComponerMensaje(estacion, pareja, esA, par, indice, azar);
        return new SenalDemo(estacion.Indicativo, estacion.Localizador, frecuencia, snrEntero, dt, texto);
    }

    private string ComponerMensaje(EstacionVirtual e, EstacionVirtual pareja, bool esA, int par, long indice, GeneradorAleatorioDemo azar)
    {
        if (!Escenario.EstacionesConversan)
        {
            // Sin conversaciones: llamadas generales (CQ) y alguna respuesta suelta a una estacion al azar.
            if (azar.SiguienteDouble() < 0.7)
            {
                return $"CQ {e.Indicativo} {e.Localizador}";
            }

            EstacionVirtual otra = _roster[azar.Siguiente(0, _roster.Length)];
            return otra.Indicativo == e.Indicativo ? $"CQ {e.Indicativo} {e.Localizador}" : $"{otra.Indicativo} {e.Indicativo} {e.Localizador}";
        }

        // Conversacion sin estado: la pareja recorre CQ, grid, reporte, R-reporte, RR73 y 73 segun (indice + par).
        long paso = (indice + par) % 12;
        int reporte = ((par * 7) % 20) - 14;
        string reporteTexto = FormatearReporte(reporte);
        string reporteTexto2 = FormatearReporte(((par * 11) % 20) - 14);
        if (paso >= 6)
        {
            return $"CQ {e.Indicativo} {e.Localizador}";
        }

        // A emite en los pasos pares; B, en los impares.
        bool tocaA = paso % 2 == 0;
        if (tocaA != esA)
        {
            return $"CQ {e.Indicativo} {e.Localizador}";
        }

        return paso switch
        {
            0 => $"CQ {e.Indicativo} {e.Localizador}",
            1 => $"{pareja.Indicativo} {e.Indicativo} {e.Localizador}",
            2 => $"{pareja.Indicativo} {e.Indicativo} {reporteTexto}",
            3 => $"{pareja.Indicativo} {e.Indicativo} R{reporteTexto2}",
            4 => $"{pareja.Indicativo} {e.Indicativo} RR73",
            _ => $"{pareja.Indicativo} {e.Indicativo} 73"
        };
    }

    /// <summary>Formatea un reporte de FT8 (<c>-07</c>, <c>+03</c>).</summary>
    /// <param name="snr">Reporte en dB.</param>
    /// <returns>Texto con signo y dos cifras.</returns>
    public static string FormatearReporte(int snr)
    {
        int limitado = Math.Clamp(snr, -30, 30);
        return (limitado < 0 ? "-" : "+") + Math.Abs(limitado).ToString("00", CultureInfo.InvariantCulture);
    }

    private static EstacionVirtual[] ConstruirRoster(long semilla)
    {
        GeneradorAleatorioDemo azar = new(semilla ^ 0x5DEECE66DL);
        int[] franjas = Enumerable.Range(0, Franjas).ToArray();
        for (int i = franjas.Length - 1; i > 0; i--)
        {
            int j = azar.Siguiente(0, i + 1);
            (franjas[i], franjas[j]) = (franjas[j], franjas[i]);
        }

        HashSet<string> usados = new(StringComparer.Ordinal);
        EstacionVirtual[] roster = new EstacionVirtual[TamanoRoster];
        for (int i = 0; i < roster.Length; i++)
        {
            string indicativo;
            do
            {
                indicativo = IndicativoAleatorio(azar);
            }
            while (!usados.Add(indicativo));

            string localizador = string.Create(
                CultureInfo.InvariantCulture,
                $"{(char)('A' + azar.Siguiente(0, 17))}{(char)('A' + azar.Siguiente(0, 17))}{azar.Siguiente(0, 10)}{azar.Siguiente(0, 10)}");
            int frecuencia = FrecuenciaMinimaHz + (franjas[i % Franjas] * FranjaHz) + azar.Siguiente(0, 8);
            roster[i] = new EstacionVirtual(indicativo, localizador, frecuencia, azar.SiguienteDouble(), azar.SiguienteDouble() * Math.PI * 2);
        }

        return roster;
    }

    private static string IndicativoAleatorio(GeneradorAleatorioDemo azar)
    {
        string prefijo = _prefijos[azar.Siguiente(0, _prefijos.Length)];
        char digito = (char)('0' + azar.Siguiente(0, 10));
        int letras = azar.Siguiente(2, 4);
        char[] sufijo = new char[letras];
        for (int i = 0; i < letras; i++)
        {
            sufijo[i] = (char)('A' + azar.Siguiente(0, 26));
        }

        return prefijo.EndsWith('9') && prefijo.Length == 3 ? prefijo + new string(sufijo) : prefijo + digito + new string(sufijo);
    }
}

/// <summary>Estacion del roster fijo de un escenario.</summary>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Localizador">Cuadricula de 4 caracteres.</param>
/// <param name="FrecuenciaBaseHz">Frecuencia de audio base.</param>
/// <param name="NivelBase">Nivel base de senal (0 a 1) dentro del rango de dificultad.</param>
/// <param name="Fase">Fase de la deriva de frecuencia.</param>
public sealed record EstacionVirtual(string Indicativo, string Localizador, int FrecuenciaBaseHz, double NivelBase, double Fase);
