// Porte a C# de ft8_lib (https://github.com/kgoba/ft8_lib), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md. Origen: ft8/message.c y ft8/text.c.

using System.Globalization;
using System.Text;

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Tipo de mensaje FT8 segun los campos i3/n3 de la carga de 77 bits.
/// </summary>
public enum TipoMensajeFt8Gestionado
{
    /// <summary>Texto libre (i3=0, n3=0).</summary>
    TextoLibre,

    /// <summary>Mensaje estandar (i3=1 o 2).</summary>
    Estandar,

    /// <summary>Indicativo no estandar (i3=4).</summary>
    IndicativoNoEstandar,

    /// <summary>Tipo reconocido pero aun no soportado por el desempaquetador.</summary>
    NoSoportado,
}

/// <summary>
/// Resultado de desempaquetar una carga de 77 bits.
/// </summary>
/// <param name="Texto">Texto del mensaje, o "&lt;tipo no soportado&gt;".</param>
/// <param name="Tipo">Tipo de mensaje detectado.</param>
/// <param name="Soportado">True si el tipo se ha desempaquetado por completo.</param>
public sealed record ResultadoDesempaquetadoFt8(string Texto, TipoMensajeFt8Gestionado Tipo, bool Soportado);

/// <summary>
/// Desempaquetador de mensajes FT8 de 77 bits: estandar (i3=1/2), no estandar (i3=4) y texto libre.
/// Mantiene una tabla de hashes de indicativos vistos para resolver los indicativos entre corchetes angulares.
/// Los demas tipos devuelven "&lt;tipo no soportado&gt;" sin fallar.
/// </summary>
public sealed class DesempaquetadorMensajeFt8
{
    /// <summary>Texto devuelto para los tipos de mensaje aun no implementados.</summary>
    public const string TextoTipoNoSoportado = "<tipo no soportado>";

    private const uint Max22 = 4194304u;
    private const uint NumeroDeTokens = 2063592u;
    private const int MaximoGrid4 = 32400;

    private readonly object _bloqueo = new();
    private readonly Dictionary<uint, string> _porN22 = new();
    private readonly Dictionary<uint, string> _porN12 = new();
    private readonly Dictionary<uint, string> _porN10 = new();

    private enum TablaCaracteres
    {
        Completa,
        AlfanumericoEspacioBarra,
        AlfanumericoEspacio,
        LetrasEspacio,
        Alfanumerico,
        Numerico,
    }

    /// <summary>
    /// Registra un indicativo en la tabla de hashes para resolver futuras referencias entre corchetes angulares.
    /// </summary>
    /// <param name="indicativo">Indicativo (hasta 11 caracteres).</param>
    /// <returns>True si el indicativo es valido para el hash.</returns>
    public bool RegistrarIndicativo(string indicativo)
    {
        lock (_bloqueo)
        {
            return GuardarIndicativo(indicativo);
        }
    }

    /// <summary>
    /// Calcula el hash de 22 bits de un indicativo (sin registrarlo).
    /// </summary>
    /// <param name="indicativo">Indicativo (hasta 11 caracteres).</param>
    /// <returns>Hash de 22 bits, o null si hay caracteres no validos.</returns>
    public static uint? CalcularHash22(string indicativo)
    {
        ArgumentNullException.ThrowIfNull(indicativo);

        ulong n58 = 0;
        int i = 0;
        while (i < indicativo.Length && i < 11)
        {
            int j = IndiceDeCaracter(indicativo[i], TablaCaracteres.AlfanumericoEspacioBarra);
            if (j < 0)
            {
                return null;
            }

            n58 = (38UL * n58) + (ulong)j;
            i++;
        }

        while (i < 11)
        {
            n58 *= 38UL;
            i++;
        }

        unchecked
        {
            return (uint)(((47055833459UL * n58) >> (64 - 22)) & 0x3FFFFFUL);
        }
    }

    /// <summary>
    /// Desempaqueta una carga de 77 bits (10 bytes, MSB primero).
    /// </summary>
    /// <param name="carga">Bytes de la carga; solo se usan los 77 primeros bits.</param>
    /// <returns>Texto y tipo del mensaje.</returns>
    public ResultadoDesempaquetadoFt8 Desempaquetar(ReadOnlySpan<byte> carga)
    {
        if (carga.Length < 10)
        {
            throw new ArgumentException("La carga debe tener al menos 10 bytes.", nameof(carga));
        }

        int i3 = (carga[9] >> 3) & 0x07;
        int n3 = ((carga[8] << 2) & 0x04) | ((carga[9] >> 6) & 0x03);

        lock (_bloqueo)
        {
            if (i3 == 1 || i3 == 2)
            {
                string? texto = DesempaquetarEstandar(carga, i3);
                return texto is null
                    ? NoSoportado()
                    : new ResultadoDesempaquetadoFt8(texto, TipoMensajeFt8Gestionado.Estandar, true);
            }

            if (i3 == 4)
            {
                return new ResultadoDesempaquetadoFt8(
                    DesempaquetarNoEstandar(carga), TipoMensajeFt8Gestionado.IndicativoNoEstandar, true);
            }

            if (i3 == 0 && n3 == 0)
            {
                return new ResultadoDesempaquetadoFt8(DesempaquetarTextoLibre(carga), TipoMensajeFt8Gestionado.TextoLibre, true);
            }
        }

        return NoSoportado();
    }

    private static ResultadoDesempaquetadoFt8 NoSoportado()
    {
        return new ResultadoDesempaquetadoFt8(TextoTipoNoSoportado, TipoMensajeFt8Gestionado.NoSoportado, false);
    }

    private string? DesempaquetarEstandar(ReadOnlySpan<byte> p, int i3)
    {
        uint n29a = ((uint)p[0] << 21) | ((uint)p[1] << 13) | ((uint)p[2] << 5) | ((uint)p[3] >> 3);
        uint n29b = ((uint)(p[3] & 0x07) << 26) | ((uint)p[4] << 18) | ((uint)p[5] << 10) | ((uint)p[6] << 2) | ((uint)p[7] >> 6);
        int ir = (p[7] & 0x20) >> 5;
        int igrid4 = ((p[7] & 0x1F) << 10) | (p[8] << 2) | (p[9] >> 6);

        string? llamado = Desempaquetar28(n29a >> 1, (int)(n29a & 1u), i3);
        if (llamado is null)
        {
            return null;
        }

        string? llamante = Desempaquetar28(n29b >> 1, (int)(n29b & 1u), i3);
        if (llamante is null)
        {
            return null;
        }

        string extra = DesempaquetarGrid(igrid4, ir);
        StringBuilder sb = new();
        sb.Append(llamado).Append(' ').Append(llamante);
        if (extra.Length > 0)
        {
            sb.Append(' ').Append(extra);
        }

        return sb.ToString();
    }

    private string DesempaquetarNoEstandar(ReadOnlySpan<byte> p)
    {
        uint n12 = ((uint)p[0] << 4) | ((uint)p[1] >> 4);
        ulong n58 = ((ulong)(p[1] & 0x0F) << 54)
            | ((ulong)p[2] << 46)
            | ((ulong)p[3] << 38)
            | ((ulong)p[4] << 30)
            | ((ulong)p[5] << 22)
            | ((ulong)p[6] << 14)
            | ((ulong)p[7] << 6)
            | ((ulong)p[8] >> 2);

        int iflip = (p[8] >> 1) & 0x01;
        int nrpt = ((p[8] & 0x01) << 1) | (p[9] >> 7);
        int icq = (p[9] >> 6) & 0x01;

        string llamadoDecodificado = Desempaquetar58(n58);
        string tercero = BuscarIndicativo(_porN12, n12);

        string uno = iflip != 0 ? llamadoDecodificado : tercero;
        string dos = iflip != 0 ? tercero : llamadoDecodificado;

        string destino;
        string extra;
        if (icq == 0)
        {
            destino = uno;
            extra = nrpt switch
            {
                1 => "RRR",
                2 => "RR73",
                3 => "73",
                _ => string.Empty,
            };
        }
        else
        {
            destino = "CQ";
            extra = string.Empty;
        }

        StringBuilder sb = new();
        sb.Append(destino).Append(' ').Append(dos);
        if (extra.Length > 0)
        {
            sb.Append(' ').Append(extra);
        }

        return sb.ToString();
    }

    private static string DesempaquetarTextoLibre(ReadOnlySpan<byte> p)
    {
        // Los 71 bits de texto: carga desplazada un bit a la derecha.
        byte[] b71 = new byte[9];
        int acarreo = 0;
        for (int i = 0; i < 9; i++)
        {
            b71[i] = (byte)((acarreo << 7) | (p[i] >> 1));
            acarreo = p[i] & 0x01;
        }

        char[] c14 = new char[13];
        for (int idx = 12; idx >= 0; idx--)
        {
            int resto = 0;
            for (int i = 0; i < 9; i++)
            {
                resto = (resto << 8) | b71[i];
                b71[i] = (byte)(resto / 42);
                resto %= 42;
            }

            c14[idx] = CaracterDeIndice(resto, TablaCaracteres.Completa);
        }

        return new string(c14).Trim(' ');
    }

    private string? Desempaquetar28(uint n28, int ip, int i3)
    {
        if (n28 < NumeroDeTokens)
        {
            if (n28 <= 2u)
            {
                return n28 == 0 ? "DE" : (n28 == 1 ? "QRZ" : "CQ");
            }

            if (n28 <= 1002u)
            {
                return "CQ " + (n28 - 3).ToString("D3", CultureInfo.InvariantCulture);
            }

            if (n28 <= 532443u)
            {
                uint n = n28 - 1003u;
                char[] aaaa = new char[4];
                for (int i = 3; i >= 0; i--)
                {
                    aaaa[i] = CaracterDeIndice((int)(n % 27u), TablaCaracteres.LetrasEspacio);
                    n /= 27u;
                }

                return "CQ " + new string(aaaa).TrimStart(' ');
            }

            return null;
        }

        n28 -= NumeroDeTokens;
        if (n28 < Max22)
        {
            return BuscarIndicativo(_porN22, n28);
        }

        uint m = n28 - Max22;
        char[] c = new char[6];
        c[5] = CaracterDeIndice((int)(m % 27), TablaCaracteres.LetrasEspacio);
        m /= 27;
        c[4] = CaracterDeIndice((int)(m % 27), TablaCaracteres.LetrasEspacio);
        m /= 27;
        c[3] = CaracterDeIndice((int)(m % 27), TablaCaracteres.LetrasEspacio);
        m /= 27;
        c[2] = CaracterDeIndice((int)(m % 10), TablaCaracteres.Numerico);
        m /= 10;
        c[1] = CaracterDeIndice((int)(m % 36), TablaCaracteres.Alfanumerico);
        m /= 36;
        c[0] = CaracterDeIndice((int)(m % 37), TablaCaracteres.AlfanumericoEspacio);

        string cs = new string(c);
        string resultado;
        if (cs.StartsWith("3D0", StringComparison.Ordinal) && cs[3] != ' ')
        {
            resultado = "3DA0" + cs.Substring(3).Trim(' ');
        }
        else if (cs[0] == 'Q' && cs[1] >= 'A' && cs[1] <= 'Z')
        {
            resultado = "3X" + cs.Substring(1).Trim(' ');
        }
        else
        {
            resultado = cs.Trim(' ');
        }

        if (resultado.Length < 3)
        {
            return null;
        }

        if (ip != 0)
        {
            if (i3 == 1)
            {
                resultado += "/R";
            }
            else if (i3 == 2)
            {
                resultado += "/P";
            }
            else
            {
                return null;
            }
        }

        GuardarIndicativo(resultado);
        return resultado;
    }

    private string Desempaquetar58(ulong n58)
    {
        char[] c11 = new char[11];
        for (int i = 10; i >= 0; i--)
        {
            c11[i] = CaracterDeIndice((int)(n58 % 38UL), TablaCaracteres.AlfanumericoEspacioBarra);
            n58 /= 38UL;
        }

        string indicativo = new string(c11).Trim(' ');
        if (indicativo.Length >= 3)
        {
            GuardarIndicativo(indicativo);
        }

        return indicativo;
    }

    private static string DesempaquetarGrid(int igrid4, int ir)
    {
        if (igrid4 <= MaximoGrid4)
        {
            int n = igrid4;
            char d3 = (char)('0' + (n % 10));
            n /= 10;
            char d2 = (char)('0' + (n % 10));
            n /= 10;
            char l1 = (char)('A' + (n % 18));
            n /= 18;
            char l0 = (char)('A' + (n % 18));
            string grid = new string(new[] { l0, l1, d2, d3 });
            return ir > 0 ? "R " + grid : grid;
        }

        int irpt = igrid4 - MaximoGrid4;
        switch (irpt)
        {
            case 1:
                return string.Empty;
            case 2:
                return "RRR";
            case 3:
                return "RR73";
            case 4:
                return "73";
            default:
                int valor = irpt - 35;
                string numero = (valor < 0 ? "-" : "+") + Math.Abs(valor).ToString("D2", CultureInfo.InvariantCulture);
                return ir > 0 ? "R" + numero : numero;
        }
    }

    private bool GuardarIndicativo(string indicativo)
    {
        uint? hash = CalcularHash22(indicativo);
        if (hash is null)
        {
            return false;
        }

        uint n22 = hash.Value;
        string recortado = indicativo.Length > 11 ? indicativo.Substring(0, 11) : indicativo;
        _porN22[n22] = recortado;
        _porN12[n22 >> 10] = recortado;
        _porN10[n22 >> 12] = recortado;
        return true;
    }

    private static string BuscarIndicativo(Dictionary<uint, string> tabla, uint hash)
    {
        return tabla.TryGetValue(hash, out string? valor) ? "<" + valor + ">" : "<...>";
    }

    private static char CaracterDeIndice(int c, TablaCaracteres tabla)
    {
        if (tabla != TablaCaracteres.Alfanumerico && tabla != TablaCaracteres.Numerico)
        {
            if (c == 0)
            {
                return ' ';
            }

            c -= 1;
        }

        if (tabla != TablaCaracteres.LetrasEspacio)
        {
            if (c < 10)
            {
                return (char)('0' + c);
            }

            c -= 10;
        }

        if (tabla != TablaCaracteres.Numerico)
        {
            if (c < 26)
            {
                return (char)('A' + c);
            }

            c -= 26;
        }

        if (tabla == TablaCaracteres.Completa)
        {
            if (c < 5)
            {
                return "+-./?"[c];
            }
        }
        else if (tabla == TablaCaracteres.AlfanumericoEspacioBarra && c == 0)
        {
            return '/';
        }

        return '_';
    }

    private static int IndiceDeCaracter(char c, TablaCaracteres tabla)
    {
        int n = 0;
        if (tabla != TablaCaracteres.Alfanumerico && tabla != TablaCaracteres.Numerico)
        {
            if (c == ' ')
            {
                return n;
            }

            n += 1;
        }

        if (tabla != TablaCaracteres.LetrasEspacio)
        {
            if (c >= '0' && c <= '9')
            {
                return n + (c - '0');
            }

            n += 10;
        }

        if (tabla != TablaCaracteres.Numerico)
        {
            if (c >= 'A' && c <= 'Z')
            {
                return n + (c - 'A');
            }

            n += 26;
        }

        if (tabla == TablaCaracteres.AlfanumericoEspacioBarra && c == '/')
        {
            return n;
        }

        return -1;
    }
}
