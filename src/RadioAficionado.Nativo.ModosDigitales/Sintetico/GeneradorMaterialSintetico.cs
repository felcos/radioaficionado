using System.Globalization;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Nativo.ModosDigitales.Sintetico;

/// <summary>Generador pseudoaleatorio determinista (xorshift64*) independiente de la version de .NET.</summary>
public sealed class AleatorioDeterminista
{
    private ulong _estado;

    /// <summary>Crea el generador con una semilla (cualquier valor, incluido 0).</summary>
    /// <param name="semilla">Semilla.</param>
    public AleatorioDeterminista(long semilla)
    {
        // splitmix64 para repartir bien semillas cercanas.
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
    /// <returns>Valor pseudoaleatorio.</returns>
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
    public int Siguiente(int minimo, int maximo) => minimo + (int)(SiguienteDouble() * (maximo - minimo));

    /// <summary>Numero gaussiano de media 0 y desviacion 1 (Box-Muller).</summary>
    /// <returns>Valor.</returns>
    public double SiguienteGaussiano()
    {
        double u1 = 1.0 - SiguienteDouble();
        double u2 = SiguienteDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}

/// <summary>Sintetiza la senal de audio de FT8 (8-GFSK) a 12000 Hz a partir de los 79 tonos de canal.</summary>
public static class SintetizadorFt8
{
    /// <summary>Tasa de muestreo del audio sintetico.</summary>
    public const int TasaHz = 12000;

    /// <summary>Muestras por simbolo (0,16 s).</summary>
    public const int MuestrasPorSimbolo = 1920;

    /// <summary>Numero de simbolos.</summary>
    public const int Simbolos = 79;

    /// <summary>Espaciado entre tonos en Hz.</summary>
    public const double EspaciadoHz = 6.25;

    private const double ProductoAnchoBanda = 2.0;

    /// <summary>Funcion de error (aproximacion de Abramowitz y Stegun 7.1.26, error maximo 1,5e-7).</summary>
    /// <param name="x">Argumento.</param>
    /// <returns>erf(x).</returns>
    public static double Erf(double x)
    {
        double signo = x < 0 ? -1.0 : 1.0;
        double ax = Math.Abs(x);
        double t = 1.0 / (1.0 + (0.3275911 * ax));
        double polinomio = ((((((1.061405429 * t) - 1.453152027) * t) + 1.421413741) * t) - 0.284496736) * t;
        double y = 1.0 - ((polinomio + 0.254829592) * t * Math.Exp(-ax * ax));
        return signo * y;
    }

    /// <summary>
    /// Genera la senal con amplitud de pico dada. El primer tono empieza en la muestra 0 del resultado.
    /// </summary>
    /// <param name="tonos">79 tonos de 0 a 7.</param>
    /// <param name="frecuenciaHz">Frecuencia de audio del tono 0.</param>
    /// <param name="amplitud">Amplitud de pico (en unidades de muestra de 16 bits).</param>
    /// <returns>Muestras (79 x 1920).</returns>
    public static double[] Generar(IReadOnlyList<int> tonos, double frecuenciaHz, double amplitud)
    {
        ArgumentNullException.ThrowIfNull(tonos);
        if (tonos.Count != Simbolos)
        {
            throw new ArgumentException("Se requieren 79 tonos.", nameof(tonos));
        }

        int n = MuestrasPorSimbolo;
        double c = Math.PI * Math.Sqrt(2.0 / Math.Log(2.0));
        double[] pulso = new double[3 * n];
        for (int i = 0; i < pulso.Length; i++)
        {
            double tt = ((i + 0.5) - (1.5 * n)) / n;
            pulso[i] = 0.5 * (Erf(c * ProductoAnchoBanda * (tt + 0.5)) - Erf(c * ProductoAnchoBanda * (tt - 0.5)));
        }

        double picoFase = 2.0 * Math.PI / n;
        double[] dphi = new double[(Simbolos + 2) * n];
        for (int j = 0; j < Simbolos; j++)
        {
            int inicio = j * n;
            for (int i = 0; i < pulso.Length; i++)
            {
                dphi[inicio + i] += picoFase * tonos[j] * pulso[i];
            }
        }

        // Extremos: la primera y la ultima transicion no tienen simbolo vecino.
        for (int i = 0; i < 2 * n; i++)
        {
            dphi[i] += picoFase * tonos[0] * pulso[n + i];
            dphi[(Simbolos * n) + i] += picoFase * tonos[Simbolos - 1] * pulso[i];
        }

        double portadora = 2.0 * Math.PI * frecuenciaHz / TasaHz;
        double[] salida = new double[Simbolos * n];
        double fase = 0.0;
        for (int k = 0; k < salida.Length; k++)
        {
            salida[k] = amplitud * Math.Sin(fase);
            fase += dphi[n + k] + portadora;
        }

        // Rampa de un octavo de simbolo en los extremos para evitar clics.
        int rampa = n / 8;
        for (int i = 0; i < rampa; i++)
        {
            double f = 0.5 * (1.0 - Math.Cos(Math.PI * i / rampa));
            salida[i] *= f;
            salida[salida.Length - 1 - i] *= f;
        }

        return salida;
    }
}

/// <summary>
/// Generador de material sintetico con verdad conocida: senales FT8 con mensajes validos aleatorios, frecuencia y desfase de tiempo
/// aleatorios y ruido blanco gaussiano calibrado, todo con semilla fija (determinista).
/// </summary>
/// <remarks>
/// <para>Calibracion del ruido: la SNR es la de WSJT-X (potencia de senal entre potencia de ruido en 2500 Hz). Con ruido blanco de
/// desviacion tipica sigma a 12000 Hz, la potencia de ruido en 2500 Hz es sigma^2 * 2500 / 6000 y la de la senal (envolvente constante) es
/// A^2 / 2, de donde A = sigma * sqrt(2 * SNR * 2500 / 6000).</para>
/// <para>Los tonos de canal los da un <see cref="ICodificadorTonos"/> (hoy <c>ft8code</c> de WSJT-X, programa aparte opcional): sin
/// codificador el generador no esta disponible y el banco lo marca "no disponible" con el motivo.</para>
/// </remarks>
public sealed class GeneradorMaterialSintetico : IGeneradorMaterialSintetico
{
    /// <summary>Desviacion tipica del ruido blanco en unidades de muestra de 16 bits.</summary>
    public const double SigmaRuido = 1500.0;

    private const int MuestrasPeriodo = 15 * SintetizadorFt8.TasaHz;
    private const double InicioNominalSegundos = 0.5;
    private const double DtMinimo = -0.45;
    private const double DtMaximo = 1.0;
    private const int FrecuenciaMinima = 200;
    private const int SeparacionHz = 60;
    private const int Franjas = 45;

    private static readonly string[] _prefijos = { "K", "W", "N", "DL", "EA", "F", "G", "I", "JA", "VK", "PA", "SP", "OK", "ON", "UA", "LU", "PY", "VE", "HB9", "SM" };
    private static readonly string[] _tiposMensaje = { "CQ", "GRID", "REPORT", "RREPORT", "RR73", "73" };

    private readonly ICodificadorTonos _codificador;
    private readonly Dictionary<string, IReadOnlyList<int>?> _cacheTonos = new(StringComparer.Ordinal);

    /// <summary>Crea el generador.</summary>
    /// <param name="codificador">Codificador de tonos (externo y opcional).</param>
    public GeneradorMaterialSintetico(ICodificadorTonos codificador)
    {
        _codificador = codificador ?? throw new ArgumentNullException(nameof(codificador));
    }

    /// <summary>True (por defecto) para pedir los tonos al codificador en paralelo antes de sintetizar; el resultado es identico.</summary>
    public bool Precarga { get; init; } = true;

    /// <summary>Amplitud de pico necesaria para una SNR (dB en 2500 Hz) con el ruido de <see cref="SigmaRuido"/>.</summary>
    /// <param name="snrDb">SNR en dB.</param>
    /// <returns>Amplitud de pico.</returns>
    public static double AmplitudParaSnr(double snrDb) => SigmaRuido * Math.Sqrt(2.0 * Math.Pow(10.0, snrDb / 10.0) * 2500.0 / 6000.0);

    /// <inheritdoc />
    public EstadoDisponibilidad Disponibilidad(ModoOperacion modo)
    {
        if (modo != ModoOperacion.FT8)
        {
            return EstadoDisponibilidad.No("sin_codificador_para_el_modo");
        }

        EstadoDisponibilidad estado = _codificador.Disponibilidad;
        return estado.Disponible ? estado : EstadoDisponibilidad.No(estado.Motivo ?? "codificador_no_disponible");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CasoSintetico>> GenerarAsync(ConfiguracionSintetico configuracion, string carpetaDestino, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        if (string.IsNullOrWhiteSpace(carpetaDestino))
        {
            throw new ArgumentException("Carpeta vacia.", nameof(carpetaDestino));
        }

        EstadoDisponibilidad disponible = Disponibilidad(configuracion.Modo);
        if (!disponible.Disponible)
        {
            throw new InvalidOperationException("Generador no disponible: " + disponible.Motivo);
        }

        int densidad = Math.Clamp(configuracion.Densidad, 1, 30);
        int paso = Math.Max(1, configuracion.Paso);
        Directory.CreateDirectory(carpetaDestino);

        if (Precarga)
        {
            await PrecargarTonosAsync(configuracion, densidad, paso, ct).ConfigureAwait(false);
        }

        List<CasoSintetico> casos = new();
        int indice = 0;
        DateTime dia = new DateTime(2025, 11, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(densidad - 1);
        for (int nivel = configuracion.SnrMinimo; nivel <= configuracion.SnrMaximo; nivel += paso)
        {
            for (int caso = 0; caso < configuracion.CasosPorNivel; caso++)
            {
                ct.ThrowIfCancellationRequested();
                AleatorioDeterminista azar = new((configuracion.Semilla * 1_000_003L) + indice);
                DateTime periodo = dia.AddSeconds(indice * 15L);
                string id = periodo.ToString("yyMMdd_HHmmss", CultureInfo.InvariantCulture);

                List<SenalSintetica> senales = new();
                double[] mezcla = new double[MuestrasPeriodo];
                for (int i = 0; i < mezcla.Length; i++)
                {
                    mezcla[i] = SigmaRuido * azar.SiguienteGaussiano();
                }

                // Franjas de frecuencia distintas para que las senales no se solapen.
                int[] franjas = Enumerable.Range(0, Franjas).ToArray();
                for (int i = franjas.Length - 1; i > 0; i--)
                {
                    int j = azar.Siguiente(0, i + 1);
                    (franjas[i], franjas[j]) = (franjas[j], franjas[i]);
                }

                for (int s = 0; s < densidad; s++)
                {
                    (string texto, IReadOnlyList<int>? tonos) = await ObtenerMensajeAsync(azar, ct).ConfigureAwait(false);
                    if (tonos is null)
                    {
                        throw new InvalidOperationException("El codificador no pudo codificar ningun mensaje.");
                    }

                    int frecuencia = FrecuenciaMinima + (franjas[s % Franjas] * SeparacionHz) + azar.Siguiente(0, 10);
                    double dt = Math.Round(DtMinimo + (azar.SiguienteDouble() * (DtMaximo - DtMinimo)), 1);
                    double[] senal = SintetizadorFt8.Generar(tonos, frecuencia, AmplitudParaSnr(nivel));
                    int inicio = (int)Math.Round((InicioNominalSegundos + dt) * SintetizadorFt8.TasaHz);
                    for (int k = 0; k < senal.Length && inicio + k < mezcla.Length; k++)
                    {
                        if (inicio + k >= 0)
                        {
                            mezcla[inicio + k] += senal[k];
                        }
                    }

                    senales.Add(new SenalSintetica(texto, frecuencia, dt, nivel));
                }

                short[] pcm = new short[mezcla.Length];
                for (int i = 0; i < pcm.Length; i++)
                {
                    pcm[i] = (short)Math.Clamp(Math.Round(mezcla[i]), short.MinValue, short.MaxValue);
                }

                string ruta = Path.Combine(carpetaDestino, id + ".wav");
                FormatoWav.Escribir(ruta, pcm, SintetizadorFt8.TasaHz);
                casos.Add(new CasoSintetico(ruta, id, configuracion.Modo, nivel, densidad, senales));
                indice++;
            }
        }

        return casos;
    }

    /// <summary>Ejecuciones simultaneas del codificador externo al precargar los tonos.</summary>
    public const int ParalelismoPrecarga = 8;

    /// <summary>
    /// Acelera la generacion: recorre en seco los mismos numeros aleatorios de cada caso (sin sintetizar audio) para conocer los mensajes
    /// y pide sus tonos al codificador en paralelo. Es solo una optimizacion: el resultado es identico al de pedirlos uno a uno, porque la
    /// generacion real vuelve a pedir cualquier mensaje que no estuviera precargado (por ejemplo tras un mensaje no codificable).
    /// </summary>
    private async Task PrecargarTonosAsync(ConfiguracionSintetico configuracion, int densidad, int paso, CancellationToken ct)
    {
        HashSet<string> textos = new(StringComparer.Ordinal);
        int indice = 0;
        for (int nivel = configuracion.SnrMinimo; nivel <= configuracion.SnrMaximo; nivel += paso)
        {
            for (int caso = 0; caso < configuracion.CasosPorNivel; caso++)
            {
                AleatorioDeterminista azar = new((configuracion.Semilla * 1_000_003L) + indice);

                // Ruido: cada muestra gaussiana consume dos numeros uniformes.
                for (int i = 0; i < MuestrasPeriodo * 2; i++)
                {
                    azar.SiguienteU64();
                }

                // Barajado de franjas.
                for (int i = Franjas - 1; i > 0; i--)
                {
                    azar.Siguiente(0, i + 1);
                }

                for (int s = 0; s < densidad; s++)
                {
                    textos.Add(MensajeAleatorio(azar));
                    azar.Siguiente(0, 10);
                    azar.SiguienteDouble();
                }

                indice++;
            }
        }

        List<string> pendientes = textos.Where(t => !_cacheTonos.ContainsKey(t)).OrderBy(t => t, StringComparer.Ordinal).ToList();
        object bloqueo = new();
        await Parallel.ForEachAsync(pendientes, new ParallelOptions { MaxDegreeOfParallelism = ParalelismoPrecarga, CancellationToken = ct }, async (texto, token) =>
        {
            IReadOnlyList<int>? tonos = await _codificador.CodificarAsync(ModoOperacion.FT8, texto, token).ConfigureAwait(false);
            lock (bloqueo)
            {
                _cacheTonos[texto] = tonos;
            }
        }).ConfigureAwait(false);
    }

    private async Task<(string Texto, IReadOnlyList<int>? Tonos)> ObtenerMensajeAsync(AleatorioDeterminista azar, CancellationToken ct)
    {
        for (int intento = 0; intento < 8; intento++)
        {
            string texto = MensajeAleatorio(azar);
            if (!_cacheTonos.TryGetValue(texto, out IReadOnlyList<int>? tonos))
            {
                tonos = await _codificador.CodificarAsync(ModoOperacion.FT8, texto, ct).ConfigureAwait(false);
                _cacheTonos[texto] = tonos;
            }

            if (tonos is { Count: SintetizadorFt8.Simbolos })
            {
                return (texto, tonos);
            }
        }

        return (string.Empty, null);
    }

    /// <summary>Genera un mensaje FT8 estandar aleatorio (CQ, localizador, reporte, R reporte, RR73 o 73).</summary>
    /// <param name="azar">Generador determinista.</param>
    /// <returns>Texto del mensaje.</returns>
    public static string MensajeAleatorio(AleatorioDeterminista azar)
    {
        ArgumentNullException.ThrowIfNull(azar);
        string a = IndicativoAleatorio(azar);
        string b = IndicativoAleatorio(azar);
        string tipo = _tiposMensaje[azar.Siguiente(0, _tiposMensaje.Length)];
        int reporte = azar.Siguiente(-24, 10);
        string signo = reporte < 0 ? "-" : "+";
        string numero = Math.Abs(reporte).ToString("00", CultureInfo.InvariantCulture);
        return tipo switch
        {
            "CQ" => $"CQ {a} {Localizador(azar)}",
            "GRID" => $"{a} {b} {Localizador(azar)}",
            "REPORT" => $"{a} {b} {signo}{numero}",
            "RREPORT" => $"{a} {b} R{signo}{numero}",
            "RR73" => $"{a} {b} RR73",
            _ => $"{a} {b} 73"
        };
    }

    private static string IndicativoAleatorio(AleatorioDeterminista azar)
    {
        string prefijo = _prefijos[azar.Siguiente(0, _prefijos.Length)];
        char digito = (char)('0' + azar.Siguiente(0, 10));
        int letras = prefijo.Length >= 2 && char.IsDigit(prefijo[^1]) ? azar.Siguiente(1, 3) : azar.Siguiente(1, 4);
        char[] sufijo = new char[letras];
        for (int i = 0; i < letras; i++)
        {
            sufijo[i] = (char)('A' + azar.Siguiente(0, 26));
        }

        return prefijo.EndsWith('9') && prefijo.Length == 3 ? prefijo + new string(sufijo) : prefijo + digito + new string(sufijo);
    }

    private static string Localizador(AleatorioDeterminista azar)
    {
        // Letras de A a Q: se evita RR73, que se confundiria con el cierre del mensaje.
        char l1 = (char)('A' + azar.Siguiente(0, 17));
        char l2 = (char)('A' + azar.Siguiente(0, 17));
        return string.Create(CultureInfo.InvariantCulture, $"{l1}{l2}{azar.Siguiente(0, 10)}{azar.Siguiente(0, 10)}");
    }
}
