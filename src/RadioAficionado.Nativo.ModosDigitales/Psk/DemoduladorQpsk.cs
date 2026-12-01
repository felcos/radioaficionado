namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>
/// Demodulador QPSK (QPSK31/63/125): el demodulador comun en modo de orden 4 entrega el salto de fase de cada simbolo, que se convierte en
/// un dibit y pasa por el decodificador de Viterbi. Los bits resultantes son Varicode como en BPSK. El mapa de dibits a saltos de fase y los
/// polinomios son los recordados de PSK31 y NO estan verificados contra una senal real.
/// </summary>
public sealed class DemoduladorQpsk : IFuenteBitsPsk
{
    private readonly DemoduladorBpsk _nucleo;
    private readonly ViterbiPsk _viterbi = new();
    private readonly List<int> _cuadrantes = new();

    /// <summary>Crea el demodulador.</summary>
    /// <param name="tasaDeMuestreo">Muestras por segundo.</param>
    /// <param name="frecuenciaPortadoraHz">Frecuencia de audio esperada de la portadora.</param>
    /// <param name="baudios">Velocidad de simbolos.</param>
    /// <param name="umbralAmplitud">Amplitud minima normalizada para considerar que hay senal.</param>
    public DemoduladorQpsk(int tasaDeMuestreo, double frecuenciaPortadoraHz, double baudios, double umbralAmplitud = 0.02)
    {
        _nucleo = new DemoduladorBpsk(tasaDeMuestreo, frecuenciaPortadoraHz, baudios, umbralAmplitud, 4);
    }

    /// <inheritdoc />
    public bool PortadoraPresente => _nucleo.PortadoraPresente;

    /// <inheritdoc />
    public double DesvioEstimadoHz => _nucleo.DesvioEstimadoHz;

    /// <inheritdoc />
    public void Reiniciar()
    {
        _nucleo.Reiniciar();
        _viterbi.Reiniciar();
    }

    /// <inheritdoc />
    public void Procesar(ReadOnlySpan<short> datos, List<bool> bits)
    {
        ArgumentNullException.ThrowIfNull(bits);
        _cuadrantes.Clear();
        _nucleo.ProcesarCuadrantes(datos, _cuadrantes);
        foreach (int salto in _cuadrantes)
        {
            _viterbi.Alimentar(CodigoConvolucionalPsk.DibitPorSalto[salto], bits);
        }
    }

    /// <inheritdoc />
    public void Vaciar(List<bool> bits)
    {
        _viterbi.Vaciar(bits);
    }
}
