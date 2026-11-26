using System.Text;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Pseudo-localizacion: alarga el texto un 30 % y sustituye vocales por letras acentuadas, conservando los
/// marcadores <c>{...}</c>. Sirve para detectar desbordes y literales fijos sin necesitar traductor: lo que
/// sigue legible tal cual en pantalla es un texto que no pasa por los recursos.
/// </summary>
public static class PseudoLocalizador
{
    private static readonly Dictionary<char, char> _mapa = new()
    {
        ['a'] = 'á', ['e'] = 'é', ['i'] = 'í', ['o'] = 'ó', ['u'] = 'ú',
        ['A'] = 'Á', ['E'] = 'É', ['I'] = 'Í', ['O'] = 'Ó', ['U'] = 'Ú'
    };

    /// <summary>
    /// Transforma un texto. Se rodea de corchetes para ver donde empieza y acaba.
    /// </summary>
    /// <param name="texto">Texto original.</param>
    /// <returns>Texto pseudo-localizado.</returns>
    public static string Transformar(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        StringBuilder resultado = new(texto.Length * 2);
        resultado.Append('[');
        bool dentroMarcador = false;
        int letras = 0;
        foreach (char c in texto)
        {
            if (c == '{')
            {
                dentroMarcador = true;
            }

            if (!dentroMarcador && _mapa.TryGetValue(c, out char acentuada))
            {
                resultado.Append(acentuada);
            }
            else
            {
                resultado.Append(c);
            }

            if (!dentroMarcador && char.IsLetter(c))
            {
                letras++;
            }

            if (c == '}')
            {
                dentroMarcador = false;
            }
        }

        int relleno = (int)Math.Ceiling(letras * 0.3);
        resultado.Append(' ');
        resultado.Append('~', Math.Max(relleno, 1));
        resultado.Append(']');
        return resultado.ToString();
    }
}
