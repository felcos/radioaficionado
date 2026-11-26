using System.Numerics;

namespace RadioAficionado.Nativo.Dsp.Sdr;

/// <summary>
/// Filtro FIR sobre senal compleja (muestras I/Q entrelazadas) con diezmado opcional. Los coeficientes pueden ser reales (pasa bajos) o
/// complejos (paso banda desplazado, para banda lateral y CW). Los coeficientes se pueden sustituir en caliente sin cortar la senal.
/// </summary>
/// <remarks>
/// Cómo se usa: se crea con el factor de diezmado y el maximo de coeficientes; <see cref="EstablecerCoeficientes"/> fija el filtro y
/// <see cref="Procesar"/> consume un bloque entrelazado y escribe la salida diezmada. Sin asignaciones en el camino caliente.
/// </remarks>
public sealed class FiltroDiezmadorComplejo
{
    private sealed record Coeficientes(float[] Real, float[]? Imaginaria, int Longitud);

    private const int CapacidadBloque = 8192;

    private readonly int _factor;
    private readonly int _historia;
    private readonly float[] _xr;
    private readonly float[] _xi;
    private volatile Coeficientes _coeficientes;
    private int _siguiente;

    /// <summary>Factor de diezmado.</summary>
    public int Factor => _factor;

    /// <summary>Crea el filtro.</summary>
    /// <param name="factor">Factor de diezmado (1 = sin diezmar).</param>
    /// <param name="maximoCoeficientes">Maximo de coeficientes que se podran establecer.</param>
    public FiltroDiezmadorComplejo(int factor, int maximoCoeficientes)
    {
        if (factor < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "El factor debe ser al menos 1.");
        }

        if (maximoCoeficientes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximoCoeficientes));
        }

        _factor = factor;
        _historia = maximoCoeficientes - 1;
        _xr = new float[_historia + CapacidadBloque];
        _xi = new float[_historia + CapacidadBloque];
        _coeficientes = new Coeficientes(new[] { 1.0f }, null, 1);
    }

    /// <summary>Establece los coeficientes (se aplican desde el siguiente bloque, sin interrumpir).</summary>
    /// <param name="real">Parte real.</param>
    /// <param name="imaginaria">Parte imaginaria (null para filtro real).</param>
    public void EstablecerCoeficientes(float[] real, float[]? imaginaria = null)
    {
        ArgumentNullException.ThrowIfNull(real);
        if (real.Length == 0 || real.Length > _historia + 1)
        {
            throw new ArgumentException($"El filtro debe tener entre 1 y {_historia + 1} coeficientes.", nameof(real));
        }

        if (imaginaria is not null && imaginaria.Length != real.Length)
        {
            throw new ArgumentException("La parte imaginaria debe tener la misma longitud.", nameof(imaginaria));
        }

        int n = real.Length;
        float[] r = new float[n];
        float[]? i = imaginaria is null ? null : new float[n];
        for (int k = 0; k < n; k++)
        {
            r[k] = real[n - 1 - k];
            if (i is not null && imaginaria is not null)
            {
                i[k] = imaginaria[n - 1 - k];
            }
        }

        _coeficientes = new Coeficientes(r, i, n);
    }

    /// <summary>Muestras complejas maximas de salida para un numero de muestras de entrada.</summary>
    /// <param name="muestrasEntrada">Muestras complejas de entrada.</param>
    /// <returns>Maximo de muestras complejas de salida.</returns>
    public int MaximoSalida(int muestrasEntrada) => (muestrasEntrada / _factor) + 2;

    /// <summary>Reinicia el estado (historia a cero).</summary>
    public void Reiniciar()
    {
        Array.Clear(_xr);
        Array.Clear(_xi);
        _siguiente = 0;
    }

    /// <summary>Filtra y diezma un bloque.</summary>
    /// <param name="entrada">Muestras entrelazadas I/Q.</param>
    /// <param name="salida">Destino entrelazado (al menos <c>2 x MaximoSalida</c> valores).</param>
    /// <returns>Numero de muestras complejas escritas.</returns>
    public int Procesar(ReadOnlySpan<float> entrada, Span<float> salida)
    {
        int total = entrada.Length / 2;
        int escritas = 0;
        int consumidas = 0;
        while (consumidas < total)
        {
            int n = Math.Min(CapacidadBloque, total - consumidas);
            escritas += ProcesarTramo(entrada.Slice(consumidas * 2, n * 2), n, salida.Slice(escritas * 2));
            consumidas += n;
        }

        return escritas;
    }

    private int ProcesarTramo(ReadOnlySpan<float> entrada, int n, Span<float> salida)
    {
        Coeficientes c = _coeficientes;
        for (int k = 0; k < n; k++)
        {
            _xr[_historia + k] = entrada[2 * k];
            _xi[_historia + k] = entrada[(2 * k) + 1];
        }

        int escritas = 0;
        int p = _siguiente;
        while (p < n)
        {
            int inicio = _historia + p - (c.Longitud - 1);
            float re;
            float im;
            if (c.Imaginaria is null)
            {
                re = Producto(c.Real, _xr, inicio, c.Longitud);
                im = Producto(c.Real, _xi, inicio, c.Longitud);
            }
            else
            {
                float rr = Producto(c.Real, _xr, inicio, c.Longitud);
                float ii = Producto(c.Imaginaria, _xi, inicio, c.Longitud);
                float ri = Producto(c.Real, _xi, inicio, c.Longitud);
                float ir = Producto(c.Imaginaria, _xr, inicio, c.Longitud);
                re = rr - ii;
                im = ri + ir;
            }

            salida[2 * escritas] = re;
            salida[(2 * escritas) + 1] = im;
            escritas++;
            p += _factor;
        }

        _siguiente = p - n;
        if (_historia > 0)
        {
            Array.Copy(_xr, n, _xr, 0, _historia);
            Array.Copy(_xi, n, _xi, 0, _historia);
        }

        return escritas;
    }

    private static float Producto(float[] a, float[] b, int inicioB, int longitud)
    {
        int vs = Vector<float>.Count;
        Vector<float> acumulado = Vector<float>.Zero;
        int i = 0;
        for (; i <= longitud - vs; i += vs)
        {
            acumulado += new Vector<float>(a, i) * new Vector<float>(b, inicioB + i);
        }

        float suma = Vector.Sum(acumulado);
        for (; i < longitud; i++)
        {
            suma += a[i] * b[inicioB + i];
        }

        return suma;
    }
}
