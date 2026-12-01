using System.Numerics;

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// FFT compleja de base mixta (factores 2, 3 y 5) para los tamanos que usa FT8 (por ejemplo 3840 = 2^8 * 3 * 5).
/// No es seguro entre hilos: cada hilo debe usar su propia instancia.
/// </summary>
public sealed class FftMixto
{
    private readonly int _n;
    private readonly int[] _factores;
    private readonly Complex[] _giros;
    private readonly Complex[] _salida;

    /// <summary>
    /// Crea un plan de FFT para el tamano indicado.
    /// </summary>
    /// <param name="n">Tamano; debe factorizar en 2, 3 y 5.</param>
    public FftMixto(int n)
    {
        if (n < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(n));
        }

        _n = n;
        List<int> factores = new();
        int resto = n;
        foreach (int primo in new[] { 5, 3, 2 })
        {
            while (resto % primo == 0)
            {
                factores.Add(primo);
                resto /= primo;
            }
        }

        if (resto != 1)
        {
            throw new ArgumentException("El tamano debe factorizar en 2, 3 y 5.", nameof(n));
        }

        // Los factores grandes primero deja las mariposas pequenas al final de la recursion.
        _factores = factores.ToArray();
        _giros = new Complex[n];
        for (int k = 0; k < n; k++)
        {
            double angulo = -2.0 * Math.PI * k / n;
            _giros[k] = new Complex(Math.Cos(angulo), Math.Sin(angulo));
        }

        _salida = new Complex[n];
    }

    /// <summary>Tamano de la transformada.</summary>
    public int Tamano => _n;

    /// <summary>
    /// Calcula la DFT directa de <paramref name="entrada"/> y la deja en <paramref name="resultado"/>.
    /// </summary>
    /// <param name="entrada">Muestras complejas (longitud igual al tamano del plan).</param>
    /// <param name="resultado">Espectro (longitud igual al tamano del plan).</param>
    public void Transformar(Complex[] entrada, Complex[] resultado)
    {
        if (entrada.Length != _n || resultado.Length != _n)
        {
            throw new ArgumentException("Longitud distinta del tamano del plan.");
        }

        Recursion(entrada, 0, 1, resultado, 0, _n, 0);
    }

    private void Recursion(Complex[] x, int xOff, int paso, Complex[] y, int yOff, int n, int idxFactor)
    {
        if (n == 1)
        {
            y[yOff] = x[xOff];
            return;
        }

        int p = _factores[idxFactor];
        int m = n / p;
        for (int r = 0; r < p; r++)
        {
            Recursion(x, xOff + (r * paso), paso * p, y, yOff + (r * m), m, idxFactor + 1);
        }

        int saltoGiro = _n / n;
        int saltoP = _n / p;
        Span<Complex> temp = stackalloc Complex[5];
        for (int k = 0; k < m; k++)
        {
            for (int r = 0; r < p; r++)
            {
                temp[r] = y[yOff + (r * m) + k] * _giros[r * k * saltoGiro];
            }

            for (int q = 0; q < p; q++)
            {
                Complex suma = temp[0];
                for (int r = 1; r < p; r++)
                {
                    suma += temp[r] * _giros[saltoP * ((r * q) % p)];
                }

                _salida[yOff + k + (q * m)] = suma;
            }
        }

        Array.Copy(_salida, yOff, y, yOff, n);
    }
}
