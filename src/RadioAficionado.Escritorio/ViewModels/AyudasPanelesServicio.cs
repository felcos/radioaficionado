using System.Globalization;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Confirmacion por doble pulsacion de las acciones peligrosas (transmitir, enviar una emergencia real, ampliar bandas). La primera
/// pulsacion con una clave queda pendiente; la segunda con la MISMA clave confirma. Cualquier otra clave reinicia la espera.
/// </summary>
public sealed class ConfirmacionDoble
{
    private string? _clave;

    /// <summary>Hay una confirmacion pendiente.</summary>
    public bool Pendiente => _clave is not null;

    /// <summary>Registra una pulsacion.</summary>
    /// <param name="clave">Identifica la accion y su objetivo (por ejemplo <c>enviar:ID</c>).</param>
    /// <returns>True si es la segunda pulsacion seguida con la misma clave (la accion se ejecuta).</returns>
    public bool Confirmada(string clave)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        if (string.Equals(_clave, clave, StringComparison.Ordinal))
        {
            _clave = null;
            return true;
        }

        _clave = clave;
        return false;
    }

    /// <summary>Descarta cualquier confirmacion pendiente.</summary>
    public void Reiniciar() => _clave = null;
}

/// <summary>Lectura tolerante de numeros escritos por el usuario (admite coma o punto decimal).</summary>
public static class EntradaNumerica
{
    /// <summary>Convierte un texto a decimal aceptando coma o punto.</summary>
    /// <param name="texto">Texto escrito.</param>
    /// <param name="valor">Valor leido.</param>
    /// <returns>True si es un numero finito.</returns>
    public static bool TryDecimal(string? texto, out double valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        return double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor) && double.IsFinite(valor);
    }

    /// <summary>Convierte un texto a entero.</summary>
    /// <param name="texto">Texto escrito.</param>
    /// <param name="valor">Valor leido.</param>
    /// <returns>True si es un entero.</returns>
    public static bool TryEntero(string? texto, out int valor)
    {
        valor = 0;
        return !string.IsNullOrWhiteSpace(texto) && int.TryParse(texto.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out valor);
    }
}
