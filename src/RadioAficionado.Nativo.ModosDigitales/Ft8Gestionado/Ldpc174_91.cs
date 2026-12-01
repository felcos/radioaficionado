// Porte a C# de ft8_lib (https://github.com/kgoba/ft8_lib), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md. Origen: ft8/ldpc.c y ft8/constants.c.

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Codigo LDPC(174,91) de FT8: codificacion sistematica y decodificacion de decision blanda por
/// propagacion de creencias (suma-producto).
/// </summary>
public static class Ldpc174_91
{
    /// <summary>Bits del codeword.</summary>
    public const int N = 174;

    /// <summary>Bits de carga util (77 de mensaje + 14 de CRC).</summary>
    public const int K = 91;

    /// <summary>Bits de paridad / numero de comprobaciones.</summary>
    public const int M = 83;

    /// <summary>
    /// Codifica 91 bits (12 bytes, MSB primero) en un codeword de 174 bits (un bit por byte, 0/1).
    /// Los primeros 91 bits son los de entrada y los 83 siguientes la paridad.
    /// </summary>
    /// <param name="a91">Bloque de 12 bytes con 91 bits utiles.</param>
    /// <returns>Array de 174 valores 0/1.</returns>
    public static byte[] Codificar(ReadOnlySpan<byte> a91)
    {
        byte[] codeword = new byte[N];
        for (int i = 0; i < K; i++)
        {
            codeword[i] = (byte)((a91[i / 8] >> (7 - (i % 8))) & 1);
        }

        for (int fila = 0; fila < M; fila++)
        {
            int suma = 0;
            for (int j = 0; j < K; j++)
            {
                int bitGenerador = (TablasLdpc174_91.Generador[fila, j / 8] >> (7 - (j % 8))) & 1;
                suma ^= bitGenerador & codeword[j];
            }

            codeword[K + fila] = (byte)suma;
        }

        return codeword;
    }

    /// <summary>
    /// Cuenta cuantas de las 83 comprobaciones de paridad fallan para un codeword de 174 bits.
    /// </summary>
    /// <param name="codeword">174 valores 0/1.</param>
    /// <returns>Numero de comprobaciones fallidas (0 = codeword valido).</returns>
    public static int ComprobarParidad(ReadOnlySpan<byte> codeword)
    {
        int errores = 0;
        for (int m = 0; m < M; m++)
        {
            int x = 0;
            int filas = TablasLdpc174_91.NumFilas[m];
            for (int i = 0; i < filas; i++)
            {
                x ^= codeword[TablasLdpc174_91.Nm[m, i] - 1];
            }

            if (x != 0)
            {
                errores++;
            }
        }

        return errores;
    }

    private static readonly int[] _variablesPorComprobacion = new int[M * 7];
    private static readonly int[] _posicionEnVariable = new int[M * 7];
    private static readonly int[] _comprobacionesPorVariable = new int[N * 3];

    static Ldpc174_91()
    {
        for (int m = 0; m < M; m++)
        {
            int filas = TablasLdpc174_91.NumFilas[m];
            for (int i = 0; i < filas; i++)
            {
                int n = TablasLdpc174_91.Nm[m, i] - 1;
                _variablesPorComprobacion[(m * 7) + i] = n;
                int posicion = -1;
                for (int k = 0; k < 3; k++)
                {
                    if (TablasLdpc174_91.Mn[n, k] - 1 == m)
                    {
                        posicion = k;
                    }
                }

                _posicionEnVariable[(m * 7) + i] = posicion;
            }
        }

        for (int n = 0; n < N; n++)
        {
            for (int k = 0; k < 3; k++)
            {
                _comprobacionesPorVariable[(n * 3) + k] = TablasLdpc174_91.Mn[n, k] - 1;
            }
        }
    }

    /// <summary>
    /// Decodificador de propagacion de creencias (equivalente a bp_decode de ft8_lib, con la actualizacion
    /// de comprobaciones reorganizada con productos prefijo/sufijo).
    /// </summary>
    /// <param name="llr">174 logaritmos de verosimilitud log(p(1)/p(0)) (positivo = bit 1).</param>
    /// <param name="maximoIteraciones">Iteraciones maximas.</param>
    /// <param name="salida">Recibe los 174 bits decididos (0/1).</param>
    /// <returns>Numero de comprobaciones fallidas de la mejor decision (0 = exito).</returns>
    public static int Decodificar(ReadOnlySpan<float> llr, int maximoIteraciones, Span<byte> salida)
    {
        return Decodificar(llr, maximoIteraciones, salida, int.MaxValue, 0);
    }

    /// <summary>
    /// Igual que <see cref="Decodificar(ReadOnlySpan{float}, int, Span{byte})"/> pero abandona pronto cuando,
    /// pasadas <paramref name="iteracionAbandono"/> iteraciones, aun quedan mas de <paramref name="erroresAbandono"/>
    /// comprobaciones fallidas (tipico de ruido puro).
    /// </summary>
    /// <param name="llr">174 logaritmos de verosimilitud.</param>
    /// <param name="maximoIteraciones">Iteraciones maximas.</param>
    /// <param name="salida">Recibe los 174 bits decididos.</param>
    /// <param name="erroresAbandono">Umbral de comprobaciones fallidas para abandonar.</param>
    /// <param name="iteracionAbandono">Iteracion a partir de la cual se aplica el abandono.</param>
    /// <returns>Numero de comprobaciones fallidas de la mejor decision.</returns>
    public static int Decodificar(
        ReadOnlySpan<float> llr, int maximoIteraciones, Span<byte> salida, int erroresAbandono, int iteracionAbandono)
    {
        Span<float> tov = stackalloc float[N * 3];
        Span<float> toc = stackalloc float[M * 7];
        Span<float> izquierda = stackalloc float[8];
        int minimoErrores = M;
        tov.Clear();

        for (int iter = 0; iter < maximoIteraciones; iter++)
        {
            int sumaBits = 0;
            for (int n = 0; n < N; n++)
            {
                float total = llr[n] + tov[n * 3] + tov[(n * 3) + 1] + tov[(n * 3) + 2];
                salida[n] = total > 0 ? (byte)1 : (byte)0;
                sumaBits += salida[n];
            }

            if (sumaBits == 0)
            {
                break;
            }

            int errores = ComprobarParidad(salida);
            if (errores < minimoErrores)
            {
                minimoErrores = errores;
                if (errores == 0)
                {
                    break;
                }
            }

            if (iter >= iteracionAbandono && minimoErrores > erroresAbandono)
            {
                break;
            }

            // Bits a comprobaciones: mensaje extrinseco = llr + resto de mensajes entrantes del bit.
            for (int m = 0; m < M; m++)
            {
                int filas = TablasLdpc174_91.NumFilas[m];
                for (int idx = 0; idx < filas; idx++)
                {
                    int n = _variablesPorComprobacion[(m * 7) + idx];
                    int pos = _posicionEnVariable[(m * 7) + idx];
                    float tnm = llr[n] + tov[n * 3] + tov[(n * 3) + 1] + tov[(n * 3) + 2] - tov[(n * 3) + pos];
                    toc[(m * 7) + idx] = TanhRapida(-tnm / 2f);
                }
            }

            // Comprobaciones a bits: producto de todos los demas (prefijo * sufijo).
            for (int m = 0; m < M; m++)
            {
                int filas = TablasLdpc174_91.NumFilas[m];
                izquierda[0] = 1f;
                for (int idx = 0; idx < filas; idx++)
                {
                    izquierda[idx + 1] = izquierda[idx] * toc[(m * 7) + idx];
                }

                float derecha = 1f;
                for (int idx = filas - 1; idx >= 0; idx--)
                {
                    float producto = izquierda[idx] * derecha;
                    int n = _variablesPorComprobacion[(m * 7) + idx];
                    int pos = _posicionEnVariable[(m * 7) + idx];
                    tov[(n * 3) + pos] = -2f * AtanhRapida(producto);
                    derecha *= toc[(m * 7) + idx];
                }
            }
        }

        return minimoErrores;
    }

    private static float TanhRapida(float x)
    {
        if (x < -4.97f)
        {
            return -1f;
        }

        if (x > 4.97f)
        {
            return 1f;
        }

        float x2 = x * x;
        float a = x * (945f + x2 * (105f + x2));
        float b = 945f + x2 * (420f + x2 * 15f);
        return a / b;
    }

    private static float AtanhRapida(float x)
    {
        float x2 = x * x;
        float a = x * (945f + x2 * (-735f + x2 * 64f));
        float b = 945f + x2 * (-1050f + x2 * 225f);
        return a / b;
    }
}
