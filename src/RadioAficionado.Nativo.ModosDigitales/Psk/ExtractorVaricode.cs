using RadioAficionado.Nativo.ModosDigitales.Psk31;

namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>
/// Convierte un flujo de bits Varicode en caracteres. Los caracteres se separan por dos o mas ceros; ningun codigo
/// Varicode contiene dos ceros seguidos ni empieza o termina en cero, de modo que un cero aislado pertenece al
/// cuerpo del codigo y la pareja de ceros lo cierra.
/// </summary>
public sealed class ExtractorVaricode
{
    private readonly List<bool> _cuerpo = new();
    private int _ceros;

    /// <summary>Descarta el estado acumulado.</summary>
    public void Reiniciar()
    {
        _cuerpo.Clear();
        _ceros = 0;
    }

    /// <summary>Procesa un bit.</summary>
    /// <param name="bit">true para 1, false para 0.</param>
    /// <returns>El caracter completado, o null si aun no hay ninguno (o el codigo no existe).</returns>
    public char? Procesar(bool bit)
    {
        if (bit)
        {
            if (_ceros == 1 && _cuerpo.Count > 0)
            {
                _cuerpo.Add(false);
            }

            _ceros = 0;
            _cuerpo.Add(true);
            return null;
        }

        _ceros++;
        if (_ceros == 2 && _cuerpo.Count > 0)
        {
            char? caracter = TablaVaricode.DecodificarVaricode(_cuerpo);
            _cuerpo.Clear();
            return caracter;
        }

        return null;
    }
}
