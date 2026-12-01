using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;
using Xunit.Abstractions;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Prueba de caracterizacion contra material real: decodifica WAVs de WSJT-X y mide que fraccion de lo que
/// WSJT-X decodifico (ALL.TXT) recupera el decodificador gestionado. Se omite si faltan los ficheros externos.
/// Variables de entorno opcionales: FT8_GESTIONADO_WAVS (numero de WAVs, 0 = todos; por defecto 40).
/// </summary>
public class CaracterizacionFt8GestionadoTests
{
    private const double SegundosMinimosDeWav = 14.0;

#if DEBUG
    // En Debug (sin optimizar) el decodificador es unas 3-4 veces mas lento que en Release (0,3 s por periodo).
    private const double LimiteSegundosPorPeriodo = 5.0;
#else
    private const double LimiteSegundosPorPeriodo = 2.0;
#endif
    private readonly ITestOutputHelper _salida;

    /// <summary>Crea la prueba.</summary>
    /// <param name="salida">Salida de la prueba.</param>
    public CaracterizacionFt8GestionadoTests(ITestOutputHelper salida)
    {
        _salida = salida;
    }

    [HechoSiHayMaterialWsjtx]
    public void DecodificarWavsReales_ContraAllTxt_ImprimeFraccionRecuperada()
    {
        // Arrange
        int cantidad = 40;
        string? entorno = Environment.GetEnvironmentVariable("FT8_GESTIONADO_WAVS");
        if (!string.IsNullOrWhiteSpace(entorno) && int.TryParse(entorno, out int pedido))
        {
            cantidad = pedido;
        }

        Dictionary<string, List<MensajeReferenciaWsjtx>> referencia = MaterialRealWsjtx.LeerReferencia();
        List<string> periodos = referencia.Keys
            .Where(p => File.Exists(Path.Combine(MaterialRealWsjtx.CarpetaWavs, p + ".wav")))
            .Where(p => new FileInfo(Path.Combine(MaterialRealWsjtx.CarpetaWavs, p + ".wav")).Length >= 44 + (SegundosMinimosDeWav * 24000))
            .OrderBy(p => p, StringComparer.Ordinal)
            .Where(p => MaterialRealWsjtx.TieneAudioEnTodoElPeriodo(Path.Combine(MaterialRealWsjtx.CarpetaWavs, p + ".wav")))
            .ToList();
        periodos.Should().NotBeEmpty("deben existir WAVs completos con mensajes en ALL.TXT");

        if (cantidad > 0 && cantidad < periodos.Count)
        {
            List<string> elegidos = new();
            for (int i = 0; i < cantidad; i++)
            {
                elegidos.Add(periodos[(int)((long)i * periodos.Count / cantidad)]);
            }

            periodos = elegidos;
        }

        DecodificadorFt8Gestionado decodificador = new();
        int esperados = 0;
        int recuperados = 0;
        int esperadosSinAPriori = 0;
        int recuperadosSinAPriori = 0;
        int extras = 0;
        int totalDecodificados = 0;
        double segundosTotales = 0;
        double segundosMaximo = 0;
        List<double> erroresDt = new();
        List<double> erroresSnr = new();
        List<double> erroresFrecuencia = new();
        List<string> perdidos = new();
        List<string> listaExtras = new();

        // Act
        foreach (string periodo in periodos)
        {
            float[]? audio = MaterialRealWsjtx.LeerWav(Path.Combine(MaterialRealWsjtx.CarpetaWavs, periodo + ".wav"), out int tasa);
            if (audio is null || tasa != 12000)
            {
                continue;
            }

            Stopwatch reloj = Stopwatch.StartNew();
            IReadOnlyList<SenalFt8Decodificada> senales = decodificador.DecodificarRanura(audio);
            reloj.Stop();
            segundosTotales += reloj.Elapsed.TotalSeconds;
            segundosMaximo = Math.Max(segundosMaximo, reloj.Elapsed.TotalSeconds);
            totalDecodificados += senales.Count;

            List<MensajeReferenciaWsjtx> esperadosPeriodo = referencia[periodo];
            HashSet<string> textos = senales.Select(s => s.Texto.ToUpperInvariant()).ToHashSet();
            foreach (MensajeReferenciaWsjtx esperado in esperadosPeriodo)
            {
                esperados++;
                if (!esperado.ConAPriori)
                {
                    esperadosSinAPriori++;
                }

                SenalFt8Decodificada? par = senales.FirstOrDefault(s => s.Texto.ToUpperInvariant() == esperado.Texto);
                if (par is not null)
                {
                    recuperados++;
                    if (!esperado.ConAPriori)
                    {
                        recuperadosSinAPriori++;
                    }

                    erroresDt.Add(par.DeltaTiempo - esperado.DeltaTiempo);
                    erroresSnr.Add(par.Snr - esperado.Snr);
                    erroresFrecuencia.Add(par.FrecuenciaHz - esperado.FrecuenciaHz);
                }
                else
                {
                    perdidos.Add($"{periodo} {esperado.Snr,3} {esperado.DeltaTiempo,5:0.0} {esperado.FrecuenciaHz,4} {(esperado.ConAPriori ? "AP" : "  ")} {esperado.Texto}");
                }
            }

            HashSet<string> esperadosTexto = esperadosPeriodo.Select(e => e.Texto).ToHashSet();
            foreach (SenalFt8Decodificada extra in senales.Where(t => !esperadosTexto.Contains(t.Texto.ToUpperInvariant())))
            {
                extras++;
                listaExtras.Add($"{periodo} {extra.Snr,3} {extra.DeltaTiempo,5:0.0} {extra.FrecuenciaHz,6:0.0} {extra.Texto}");
            }
        }

        // Assert
        double fraccion = esperados == 0 ? 0 : (double)recuperados / esperados;
        double fraccionSinAp = esperadosSinAPriori == 0 ? 0 : (double)recuperadosSinAPriori / esperadosSinAPriori;
        _salida.WriteLine($"WAVs: {periodos.Count}; mensajes WSJT-X: {esperados}; recuperados: {recuperados} ({fraccion:P1})");
        _salida.WriteLine($"Sin a priori: {recuperadosSinAPriori}/{esperadosSinAPriori} ({fraccionSinAp:P1})");
        _salida.WriteLine($"Mensajes decodificados no presentes en ALL.TXT: {extras} de {totalDecodificados} decodificados");
        _salida.WriteLine($"Tiempo medio por periodo: {segundosTotales / Math.Max(1, periodos.Count):0.000} s; maximo: {segundosMaximo:0.000} s");
        if (erroresDt.Count > 0)
        {
            _salida.WriteLine($"Error medio DT: {erroresDt.Average():0.000} s; SNR: {erroresSnr.Average():0.0} dB (|medio| {erroresSnr.Select(Math.Abs).Average():0.0}); frecuencia: {erroresFrecuencia.Average():0.00} Hz");
        }

        foreach (string linea in perdidos.Take(80))
        {
            _salida.WriteLine("PERDIDO " + linea);
        }

        foreach (string linea in listaExtras.Take(60))
        {
            _salida.WriteLine("EXTRA " + linea);
        }

        fraccion.Should().BeGreaterThan(0.7, "el decodificador debe recuperar la gran mayoria de lo decodificado por WSJT-X");
        (segundosTotales / Math.Max(1, periodos.Count)).Should().BeLessThan(LimiteSegundosPorPeriodo, "un periodo de 15 s debe decodificarse en menos de 2 s (en Release)");
    }
}
