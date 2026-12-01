namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>Origen de bits Varicode a partir de audio (BPSK directo, o QPSK con decodificador Viterbi).</summary>
public interface IFuenteBitsPsk
{
    /// <summary>True si hay una portadora por encima del umbral.</summary>
    bool PortadoraPresente { get; }

    /// <summary>Error de frecuencia estimado respecto a la portadora configurada, en Hz.</summary>
    double DesvioEstimadoHz { get; }

    /// <summary>Vuelve al estado inicial.</summary>
    void Reiniciar();

    /// <summary>Procesa audio y anade a <paramref name="bits"/> los bits decididos.</summary>
    /// <param name="datos">Muestras PCM de 16 bits.</param>
    /// <param name="bits">Lista de salida.</param>
    void Procesar(ReadOnlySpan<short> datos, List<bool> bits);

    /// <summary>Libera los bits retenidos por el decodificador (por ejemplo la ventana del Viterbi). Por defecto no hay ninguno.</summary>
    /// <param name="bits">Lista de salida.</param>
    void Vaciar(List<bool> bits)
    {
    }
}
