namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>
/// Codigo convolucional de QPSK31/63/125: longitud de restriccion 5, tasa 1/2, polinomios 0x19 y 0x17 (valores tal como se recuerdan de la
/// descripcion de PSK31 y fldigi: NO verificados contra una senal real, ver PENDIENTES.md). El primer bit de salida usa el polinomio 0x19.
/// </summary>
public static class CodigoConvolucionalPsk
{
    /// <summary>Polinomio del primer bit de salida.</summary>
    public const int Polinomio1 = 0x19;

    /// <summary>Polinomio del segundo bit de salida.</summary>
    public const int Polinomio2 = 0x17;

    /// <summary>Estados del codificador (4 bits de memoria).</summary>
    public const int Estados = 16;

    /// <summary>Calcula el dibit de salida (bit alto = polinomio 1) para un registro de 5 bits (el bit de entrada es el menos significativo).</summary>
    /// <param name="registro">Registro de 5 bits.</param>
    /// <returns>Dibit 0 a 3.</returns>
    public static int Dibit(int registro)
    {
        int o1 = System.Numerics.BitOperations.PopCount((uint)(registro & Polinomio1)) & 1;
        int o2 = System.Numerics.BitOperations.PopCount((uint)(registro & Polinomio2)) & 1;
        return (o1 << 1) | o2;
    }

    /// <summary>Codifica una secuencia de bits (el registro empieza a cero).</summary>
    /// <param name="bits">Bits de entrada.</param>
    /// <returns>Un dibit por bit.</returns>
    public static IReadOnlyList<int> Codificar(IEnumerable<bool> bits)
    {
        ArgumentNullException.ThrowIfNull(bits);
        List<int> salida = new();
        int registro = 0;
        foreach (bool bit in bits)
        {
            registro = ((registro << 1) | (bit ? 1 : 0)) & 0x1F;
            salida.Add(Dibit(registro));
        }

        return salida;
    }

    /// <summary>Dibit asociado a cada salto de fase en cuartos de vuelta (0 = 0 grados, 1 = +90, 2 = 180, 3 = -90): 11, 10, 00, 01.</summary>
    public static ReadOnlySpan<int> DibitPorSalto => new[] { 3, 2, 0, 1 };

    /// <summary>Salto de fase (cuartos de vuelta) asociado a cada dibit.</summary>
    /// <param name="dibit">Dibit 0 a 3.</param>
    /// <returns>Salto 0 a 3.</returns>
    public static int SaltoDeDibit(int dibit) => dibit switch { 3 => 0, 2 => 1, 0 => 2, _ => 3 };
}

/// <summary>
/// Decodificador de Viterbi de decision dura para el codigo de QPSK31 (K = 5). Funciona en continuo con una ventana de traza de 32 simbolos:
/// cada simbolo nuevo libera el bit de hace 31 simbolos. <see cref="Vaciar"/> libera los bits pendientes.
/// </summary>
public sealed class ViterbiPsk
{
    private const int Ventana = 32;
    private const int Infinito = 1_000_000;

    private readonly int[] _metrica = new int[CodigoConvolucionalPsk.Estados];
    private readonly int[] _nueva = new int[CodigoConvolucionalPsk.Estados];
    private readonly List<byte[]> _historia = new();

    /// <summary>Crea el decodificador en el estado inicial (registro a cero).</summary>
    public ViterbiPsk()
    {
        Reiniciar();
    }

    /// <summary>Vuelve al estado inicial.</summary>
    public void Reiniciar()
    {
        for (int s = 0; s < _metrica.Length; s++)
        {
            _metrica[s] = s == 0 ? 0 : Infinito;
        }

        _historia.Clear();
    }

    /// <summary>Procesa un dibit recibido y anade a <paramref name="salida"/> el bit liberado (si ya hay ventana suficiente).</summary>
    /// <param name="dibit">Dibit 0 a 3.</param>
    /// <param name="salida">Lista de bits decodificados.</param>
    public void Alimentar(int dibit, List<bool> salida)
    {
        ArgumentNullException.ThrowIfNull(salida);
        byte[] previo = new byte[CodigoConvolucionalPsk.Estados];
        for (int s = 0; s < _nueva.Length; s++)
        {
            _nueva[s] = int.MaxValue;
        }

        for (int s = 0; s < CodigoConvolucionalPsk.Estados; s++)
        {
            if (_metrica[s] >= Infinito)
            {
                continue;
            }

            for (int b = 0; b < 2; b++)
            {
                int registro = (s << 1) | b;
                int coste = System.Numerics.BitOperations.PopCount((uint)(CodigoConvolucionalPsk.Dibit(registro) ^ dibit));
                int destino = registro & 0xF;
                int candidato = _metrica[s] + coste;
                if (candidato < _nueva[destino])
                {
                    _nueva[destino] = candidato;
                    previo[destino] = (byte)s;
                }
            }
        }

        int minimo = int.MaxValue;
        for (int s = 0; s < _nueva.Length; s++)
        {
            if (_nueva[s] < minimo)
            {
                minimo = _nueva[s];
            }
        }

        for (int s = 0; s < _nueva.Length; s++)
        {
            _metrica[s] = _nueva[s] == int.MaxValue ? Infinito : _nueva[s] - minimo;
        }

        _historia.Add(previo);
        if (_historia.Count >= Ventana)
        {
            int estado = MejorEstado();
            for (int i = 0; i < Ventana - 1; i++)
            {
                estado = _historia[_historia.Count - 1 - i][estado];
            }

            salida.Add((estado & 1) == 1);
            _historia.RemoveAt(0);
        }
    }

    /// <summary>Libera los bits que quedan en la ventana (al terminar la senal) y reinicia.</summary>
    /// <param name="salida">Lista de bits decodificados.</param>
    public void Vaciar(List<bool> salida)
    {
        ArgumentNullException.ThrowIfNull(salida);
        if (_historia.Count > 0)
        {
            int[] estados = new int[_historia.Count];
            int estado = MejorEstado();
            for (int i = _historia.Count - 1; i >= 0; i--)
            {
                estados[i] = estado;
                estado = _historia[i][estado];
            }

            foreach (int e in estados)
            {
                salida.Add((e & 1) == 1);
            }
        }

        Reiniciar();
    }

    private int MejorEstado()
    {
        int mejor = 0;
        for (int s = 1; s < _metrica.Length; s++)
        {
            if (_metrica[s] < _metrica[mejor])
            {
                mejor = s;
            }
        }

        return mejor;
    }
}
