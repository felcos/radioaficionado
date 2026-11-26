namespace RadioAficionado.Dominio.Packet;

/// <summary>Trama KISS decodificada.</summary>
/// <param name="Puerto">Puerto KISS (nibble alto del primer byte, 0 a 15).</param>
/// <param name="Comando">Comando (nibble bajo: 0 = datos, 1 = TxDelay, 2 = P, 3 = SlotTime, 4 = TxTail, 5 = FullDuplex, 6 = SetHardware, 15 = Return).</param>
/// <param name="Datos">Contenido sin escapes (una trama AX.25 si el comando es 0).</param>
public sealed record TramaKiss(int Puerto, int Comando, byte[] Datos);

/// <summary>
/// Codificador de KISS: delimita con FEND (0xC0) y escapa FEND como FESC TFEND (0xDB 0xDC) y FESC como FESC TFESC (0xDB 0xDD).
/// El primer byte lleva el puerto en el nibble alto y el comando en el bajo.
/// </summary>
/// <remarks>Protocolo contrastado con la descripcion de KISS (Chepponis y Karn, 1987) y con la practica de Direwolf; ver PENDIENTES.md.</remarks>
public static class CodificadorKiss
{
    /// <summary>Delimitador de trama.</summary>
    public const byte Fend = 0xC0;

    /// <summary>Byte de escape.</summary>
    public const byte Fesc = 0xDB;

    /// <summary>FEND transpuesto.</summary>
    public const byte Tfend = 0xDC;

    /// <summary>FESC transpuesto.</summary>
    public const byte Tfesc = 0xDD;

    /// <summary>Comando de datos.</summary>
    public const int ComandoDatos = 0;

    /// <summary>
    /// Codifica una trama AX.25 como una trama KISS de datos.
    /// </summary>
    /// <param name="ax25">Trama AX.25 cruda.</param>
    /// <param name="puerto">Puerto KISS, 0 a 15.</param>
    /// <param name="comando">Comando KISS, 0 a 15 (0 = datos).</param>
    /// <returns>Bytes listos para enviar al TNC.</returns>
    public static byte[] Codificar(ReadOnlySpan<byte> ax25, int puerto = 0, int comando = ComandoDatos)
    {
        if (puerto is < 0 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(puerto), "El puerto KISS va de 0 a 15.");
        }

        if (comando is < 0 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(comando), "El comando KISS va de 0 a 15.");
        }

        List<byte> salida = new(ax25.Length + 4) { Fend };
        Escapar(salida, (byte)((puerto << 4) | comando));
        foreach (byte b in ax25)
        {
            Escapar(salida, b);
        }

        salida.Add(Fend);
        return salida.ToArray();
    }

    private static void Escapar(List<byte> salida, byte valor)
    {
        if (valor == Fend)
        {
            salida.Add(Fesc);
            salida.Add(Tfend);
        }
        else if (valor == Fesc)
        {
            salida.Add(Fesc);
            salida.Add(Tfesc);
        }
        else
        {
            salida.Add(valor);
        }
    }
}

/// <summary>
/// Decodificador incremental de KISS: admite tramas partidas entre lecturas, varias tramas en una misma lectura, FEND repetidos,
/// secuencias de escape invalidas y un tamano maximo (descarta y cuenta las mayores).
/// </summary>
public sealed class DecodificadorKiss
{
    private readonly int _maximoBytes;
    private readonly List<byte> _actual = new();
    private bool _escapando;
    private bool _desbordada;

    /// <summary>Crea el decodificador.</summary>
    /// <param name="maximoBytes">Tamano maximo del contenido de una trama (las mayores se descartan).</param>
    public DecodificadorKiss(int maximoBytes = 1024)
    {
        if (maximoBytes < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(maximoBytes), "El tamano maximo debe ser al menos 16 bytes.");
        }

        _maximoBytes = maximoBytes;
    }

    /// <summary>Tramas descartadas por superar el tamano maximo.</summary>
    public long DescartadasPorTamano { get; private set; }

    /// <summary>Tramas descartadas por una secuencia de escape invalida.</summary>
    public long DescartadasInvalidas { get; private set; }

    /// <summary>
    /// Alimenta el decodificador con los bytes recibidos y devuelve las tramas que se completaron.
    /// </summary>
    /// <param name="bytes">Bytes leidos del transporte.</param>
    /// <returns>Tramas completas (puede estar vacia).</returns>
    public IReadOnlyList<TramaKiss> Alimentar(ReadOnlySpan<byte> bytes)
    {
        List<TramaKiss>? resultado = null;

        foreach (byte b in bytes)
        {
            if (b == CodificadorKiss.Fend)
            {
                if (!_desbordada && !_escapando && _actual.Count >= 1)
                {
                    resultado ??= new List<TramaKiss>();
                    byte cabecera = _actual[0];
                    resultado.Add(new TramaKiss(cabecera >> 4, cabecera & 0x0F, _actual.Skip(1).ToArray()));
                }
                else if (_escapando)
                {
                    DescartadasInvalidas++;
                }

                _actual.Clear();
                _escapando = false;
                _desbordada = false;
                continue;
            }

            if (_desbordada)
            {
                continue;
            }

            byte valor = b;
            if (_escapando)
            {
                _escapando = false;
                if (b == CodificadorKiss.Tfend)
                {
                    valor = CodificadorKiss.Fend;
                }
                else if (b == CodificadorKiss.Tfesc)
                {
                    valor = CodificadorKiss.Fesc;
                }
                else
                {
                    // Escape invalido: se descarta la trama entera.
                    DescartadasInvalidas++;
                    _actual.Clear();
                    _desbordada = true;
                    continue;
                }
            }
            else if (b == CodificadorKiss.Fesc)
            {
                _escapando = true;
                continue;
            }

            _actual.Add(valor);
            if (_actual.Count > _maximoBytes + 1)
            {
                DescartadasPorTamano++;
                _actual.Clear();
                _desbordada = true;
            }
        }

        return resultado is null ? Array.Empty<TramaKiss>() : resultado.AsReadOnly();
    }

    /// <summary>Descarta cualquier trama a medias (por ejemplo, tras reconectar).</summary>
    public void Reiniciar()
    {
        _actual.Clear();
        _escapando = false;
        _desbordada = false;
    }
}
