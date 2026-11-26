using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Nativo.ModosDigitales.Sintetico;

/// <summary>
/// Genera el audio de un periodo de la demo (FT8) con las senales del escenario y ruido blanco calibrado, reutilizando el sintetizador
/// y el generador de ruido de <see cref="GeneradorMaterialSintetico"/>. Los tonos de canal los da un <see cref="ICodificadorTonos"/>
/// opcional (<c>ft8code</c>): sin el no hay audio y la demo usa decodificaciones sinteticas directas, avisando de ello.
/// </summary>
public sealed class GeneradorSenalSintetica : IGeneradorSenalSintetica
{
    private const int MuestrasPeriodo = 15 * SintetizadorFt8.TasaHz;
    private const double InicioNominalSegundos = 0.5;

    private readonly ICodificadorTonos? _codificador;
    private readonly Dictionary<string, IReadOnlyList<int>?> _cacheTonos = new(StringComparer.Ordinal);

    /// <summary>Crea el generador.</summary>
    /// <param name="codificador">Codificador de tonos (nulo si no hay).</param>
    public GeneradorSenalSintetica(ICodificadorTonos? codificador)
    {
        _codificador = codificador;
    }

    /// <inheritdoc />
    public EstadoDisponibilidad Disponibilidad(ModoOperacion modo)
    {
        if (modo != ModoOperacion.FT8)
        {
            return EstadoDisponibilidad.No("sin_codificador_para_el_modo");
        }

        if (_codificador is null)
        {
            return EstadoDisponibilidad.No("codificador_no_instalado");
        }

        EstadoDisponibilidad estado = _codificador.Disponibilidad;
        return estado.Disponible ? estado : EstadoDisponibilidad.No(estado.Motivo ?? "codificador_no_disponible");
    }

    /// <inheritdoc />
    public async Task<short[]?> GenerarPeriodoAsync(ModoOperacion modo, PeriodoDemo periodo, long semilla, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        if (!Disponibilidad(modo).Disponible)
        {
            return null;
        }

        AleatorioDeterminista azar = new(unchecked((semilla * 1_000_003L) + periodo.Indice));
        double[] mezcla = new double[MuestrasPeriodo];
        for (int i = 0; i < mezcla.Length; i++)
        {
            mezcla[i] = GeneradorMaterialSintetico.SigmaRuido * azar.SiguienteGaussiano();
        }

        foreach (SenalDemo senal in periodo.Senales)
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<int>? tonos = await ObtenerTonosAsync(modo, senal.Texto, ct).ConfigureAwait(false);
            if (tonos is not { Count: SintetizadorFt8.Simbolos })
            {
                continue;
            }

            double[] muestras = SintetizadorFt8.Generar(tonos, senal.FrecuenciaAudioHz, GeneradorMaterialSintetico.AmplitudParaSnr(senal.SnrDb));
            int inicio = (int)Math.Round((InicioNominalSegundos + senal.DeltaTiempo) * SintetizadorFt8.TasaHz);
            for (int k = 0; k < muestras.Length; k++)
            {
                int destino = inicio + k;
                if (destino >= 0 && destino < mezcla.Length)
                {
                    mezcla[destino] += muestras[k];
                }
            }
        }

        if (periodo.Interferencia)
        {
            // Portadora continua que cae en una frecuencia fija del escenario.
            double frecuencia = 1000 + (azar.SiguienteDouble() * 1500);
            double amplitud = GeneradorMaterialSintetico.AmplitudParaSnr(-5);
            for (int k = 0; k < mezcla.Length; k++)
            {
                mezcla[k] += amplitud * Math.Sin(2.0 * Math.PI * frecuencia * k / SintetizadorFt8.TasaHz);
            }
        }

        short[] pcm = new short[mezcla.Length];
        for (int i = 0; i < pcm.Length; i++)
        {
            pcm[i] = (short)Math.Clamp(Math.Round(mezcla[i]), short.MinValue, short.MaxValue);
        }

        return pcm;
    }

    private async Task<IReadOnlyList<int>?> ObtenerTonosAsync(ModoOperacion modo, string texto, CancellationToken ct)
    {
        lock (_cacheTonos)
        {
            if (_cacheTonos.TryGetValue(texto, out IReadOnlyList<int>? ya))
            {
                return ya;
            }
        }

        IReadOnlyList<int>? tonos = await _codificador!.CodificarAsync(modo, texto, ct).ConfigureAwait(false);
        lock (_cacheTonos)
        {
            if (_cacheTonos.Count > 4096)
            {
                _cacheTonos.Clear();
            }

            _cacheTonos[texto] = tonos;
        }

        return tonos;
    }
}
