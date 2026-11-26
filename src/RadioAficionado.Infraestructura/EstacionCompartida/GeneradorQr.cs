using System.Text;

namespace RadioAficionado.Infraestructura.EstacionCompartida;

/// <summary>
/// Generador propio de codigos QR (ISO/IEC 18004) en local, sin dependencias ni servicios externos: modo de bytes, nivel de correccion M,
/// versiones 1 a 10 (hasta 213 bytes). Se escribio porque no se evaluo una biblioteca NuGet adecuada (Art. 22) y el enlace de invitacion nunca
/// debe salir a un servicio de terceros (Art. 6).
/// </summary>
/// <remarks>Verificado con vectores conocidos (Reed-Solomon e informacion de formato). Pendiente de escanear con un telefono real (ver PENDIENTES.md).</remarks>
public static class GeneradorQr
{
    /// <summary>Capacidad maxima en bytes (version 10, nivel M).</summary>
    public const int CapacidadMaximaBytes = 213;

    // Por version (indice 1..10): codewords totales, ecc por bloque, bloques del grupo 1, datos del grupo 1, bloques del grupo 2, datos del grupo 2.
    private static readonly int[][] _tablaM =
    [
        [],
        [26, 10, 1, 16, 0, 0],
        [44, 16, 1, 28, 0, 0],
        [70, 26, 1, 44, 0, 0],
        [100, 18, 2, 32, 0, 0],
        [134, 24, 2, 43, 0, 0],
        [172, 16, 4, 27, 0, 0],
        [196, 18, 4, 31, 0, 0],
        [242, 22, 2, 38, 2, 39],
        [292, 22, 3, 36, 2, 37],
        [346, 26, 4, 43, 1, 44]
    ];

    private static readonly int[][] _alineacion =
    [
        [],
        [],
        [6, 18],
        [6, 22],
        [6, 26],
        [6, 30],
        [6, 34],
        [6, 22, 38],
        [6, 24, 42],
        [6, 26, 46],
        [6, 28, 50]
    ];

    private static readonly byte[] _exp = new byte[512];
    private static readonly byte[] _log = new byte[256];

    static GeneradorQr()
    {
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            _exp[i] = (byte)x;
            _log[x] = (byte)i;
            x <<= 1;
            if ((x & 0x100) != 0)
            {
                x ^= 0x11D;
            }
        }

        for (int i = 255; i < 512; i++)
        {
            _exp[i] = _exp[i - 255];
        }
    }

    /// <summary>Genera la matriz de modulos (true = oscuro) de un texto UTF-8.</summary>
    /// <param name="texto">Texto a codificar (hasta 213 bytes en UTF-8).</param>
    /// <returns>Matriz cuadrada de modulos.</returns>
    public static bool[,] Generar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        byte[] datos = Encoding.UTF8.GetBytes(texto);
        if (datos.Length > CapacidadMaximaBytes)
        {
            throw new ArgumentException($"El texto no cabe en un QR de version 10 ({CapacidadMaximaBytes} bytes).", nameof(texto));
        }

        int version = ElegirVersion(datos.Length);
        byte[] codewords = Intercalar(CodificarDatos(datos, version), version);
        int tam = 17 + (4 * version);
        bool[,] modulos = new bool[tam, tam];
        bool[,] funcion = new bool[tam, tam];
        DibujarFuncion(modulos, funcion, version);
        ColocarDatos(modulos, funcion, codewords);

        int mejorMascara = 0;
        int mejorPuntos = int.MaxValue;
        for (int mascara = 0; mascara < 8; mascara++)
        {
            bool[,] copia = (bool[,])modulos.Clone();
            AplicarMascara(copia, funcion, mascara);
            DibujarFormato(copia, mascara);
            int puntos = Penalizacion(copia);
            if (puntos < mejorPuntos)
            {
                mejorPuntos = puntos;
                mejorMascara = mascara;
            }
        }

        AplicarMascara(modulos, funcion, mejorMascara);
        DibujarFormato(modulos, mejorMascara);
        return modulos;
    }

    /// <summary>Genera el QR como SVG (sin colores: los pone la hoja de estilos con los tokens <c>--qr-fondo</c> y <c>--qr-modulo</c>).</summary>
    /// <param name="texto">Texto a codificar.</param>
    /// <param name="titulo">Texto accesible del grafico.</param>
    /// <returns>SVG listo para incrustar.</returns>
    public static string GenerarSvg(string texto, string titulo = "QR")
    {
        bool[,] m = Generar(texto);
        int n = m.GetLength(0);
        const int Margen = 4;
        StringBuilder sb = new();
        int total = n + (2 * Margen);
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 ").Append(total).Append(' ').Append(total).Append("\" role=\"img\" shape-rendering=\"crispEdges\" class=\"qr-svg\">");
        sb.Append("<title>").Append(System.Net.WebUtility.HtmlEncode(titulo)).Append("</title>");
        sb.Append("<rect class=\"qr-fondo\" width=\"").Append(total).Append("\" height=\"").Append(total).Append("\"/>");
        sb.Append("<path class=\"qr-modulo\" d=\"");
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                if (m[y, x])
                {
                    sb.Append('M').Append(x + Margen).Append(' ').Append(y + Margen).Append("h1v1h-1z");
                }
            }
        }

        sb.Append("\"/></svg>");
        return sb.ToString();
    }

    /// <summary>Codigos de correccion de errores de Reed-Solomon para unos datos (expuesto para las pruebas con vectores conocidos).</summary>
    /// <param name="datos">Codewords de datos.</param>
    /// <param name="cantidadEcc">Numero de codewords de correccion.</param>
    /// <returns>Codewords de correccion.</returns>
    public static byte[] CodigosReedSolomon(byte[] datos, int cantidadEcc)
    {
        ArgumentNullException.ThrowIfNull(datos);
        byte[] generador = PolinomioGenerador(cantidadEcc);
        byte[] resto = new byte[cantidadEcc];
        foreach (byte b in datos)
        {
            byte factor = (byte)(b ^ resto[0]);
            Array.Copy(resto, 1, resto, 0, cantidadEcc - 1);
            resto[cantidadEcc - 1] = 0;
            if (factor != 0)
            {
                for (int i = 0; i < cantidadEcc; i++)
                {
                    resto[i] ^= Multiplicar(generador[i], factor);
                }
            }
        }

        return resto;
    }

    /// <summary>Bits de informacion de formato (15 bits) para el nivel M y una mascara.</summary>
    /// <param name="mascara">Mascara 0 a 7.</param>
    /// <returns>Bits de formato.</returns>
    public static int BitsDeFormato(int mascara)
    {
        int datos = (0b00 << 3) | mascara; // nivel M = 00
        int resto = datos;
        for (int i = 0; i < 10; i++)
        {
            resto = (resto << 1) ^ ((resto >> 9) * 0x537);
        }

        return ((datos << 10) | resto) ^ 0x5412;
    }

    private static int ElegirVersion(int bytes)
    {
        for (int v = 1; v <= 10; v++)
        {
            int[] t = _tablaM[v];
            int datosTotales = (t[2] * t[3]) + (t[4] * t[5]);
            int bitsCuenta = v < 10 ? 8 : 16;
            if ((4 + bitsCuenta + (8 * bytes) + 7) / 8 <= datosTotales)
            {
                return v;
            }
        }

        throw new ArgumentException("El texto no cabe.");
    }

    private static byte[] CodificarDatos(byte[] datos, int version)
    {
        int[] t = _tablaM[version];
        int capacidad = (t[2] * t[3]) + (t[4] * t[5]);
        List<bool> bits = new();
        void Anadir(int valor, int cuenta)
        {
            for (int i = cuenta - 1; i >= 0; i--)
            {
                bits.Add(((valor >> i) & 1) != 0);
            }
        }

        Anadir(0b0100, 4);
        Anadir(datos.Length, version < 10 ? 8 : 16);
        foreach (byte b in datos)
        {
            Anadir(b, 8);
        }

        int maxBits = capacidad * 8;
        Anadir(0, Math.Min(4, maxBits - bits.Count));
        while (bits.Count % 8 != 0)
        {
            bits.Add(false);
        }

        byte[] resultado = new byte[capacidad];
        for (int i = 0; i < bits.Count / 8; i++)
        {
            int b = 0;
            for (int j = 0; j < 8; j++)
            {
                b = (b << 1) | (bits[(i * 8) + j] ? 1 : 0);
            }

            resultado[i] = (byte)b;
        }

        byte relleno = 0xEC;
        for (int i = bits.Count / 8; i < capacidad; i++)
        {
            resultado[i] = relleno;
            relleno = relleno == 0xEC ? (byte)0x11 : (byte)0xEC;
        }

        return resultado;
    }

    private static byte[] Intercalar(byte[] datos, int version)
    {
        int[] t = _tablaM[version];
        int eccPorBloque = t[1];
        List<byte[]> bloquesDatos = new();
        int pos = 0;
        for (int g = 0; g < 2; g++)
        {
            int bloques = t[2 + (g * 2)];
            int tam = t[3 + (g * 2)];
            for (int b = 0; b < bloques; b++)
            {
                bloquesDatos.Add(datos[pos..(pos + tam)]);
                pos += tam;
            }
        }

        List<byte[]> bloquesEcc = bloquesDatos.Select(b => CodigosReedSolomon(b, eccPorBloque)).ToList();
        List<byte> salida = new();
        int maxDatos = bloquesDatos.Max(b => b.Length);
        for (int i = 0; i < maxDatos; i++)
        {
            foreach (byte[] b in bloquesDatos)
            {
                if (i < b.Length)
                {
                    salida.Add(b[i]);
                }
            }
        }

        for (int i = 0; i < eccPorBloque; i++)
        {
            foreach (byte[] b in bloquesEcc)
            {
                salida.Add(b[i]);
            }
        }

        return salida.ToArray();
    }

    private static void DibujarFuncion(bool[,] m, bool[,] f, int version)
    {
        int n = m.GetLength(0);
        void Poner(int x, int y, bool oscuro)
        {
            m[y, x] = oscuro;
            f[y, x] = true;
        }

        // Patrones de busqueda con separadores.
        void Buscador(int cx, int cy)
        {
            for (int dy = -1; dy <= 7; dy++)
            {
                for (int dx = -1; dx <= 7; dx++)
                {
                    int x = cx + dx;
                    int y = cy + dy;
                    if (x < 0 || y < 0 || x >= n || y >= n)
                    {
                        continue;
                    }

                    bool oscuro = dx is >= 0 and <= 6 && dy is >= 0 and <= 6 && (dx is 0 or 6 || dy is 0 or 6 || (dx is >= 2 and <= 4 && dy is >= 2 and <= 4));
                    Poner(x, y, oscuro);
                }
            }
        }

        Buscador(0, 0);
        Buscador(n - 7, 0);
        Buscador(0, n - 7);

        // Temporizacion.
        for (int i = 8; i < n - 8; i++)
        {
            Poner(i, 6, i % 2 == 0);
            Poner(6, i, i % 2 == 0);
        }

        // Alineacion.
        int[] pos = _alineacion[version];
        for (int a = 0; a < pos.Length; a++)
        {
            for (int b = 0; b < pos.Length; b++)
            {
                if ((a == 0 && b == 0) || (a == 0 && b == pos.Length - 1) || (a == pos.Length - 1 && b == 0))
                {
                    continue;
                }

                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        Poner(pos[b] + dx, pos[a] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                    }
                }
            }
        }

        // Modulo oscuro fijo y reserva de formato.
        Poner(8, (4 * version) + 9, true);
        for (int i = 0; i < 9; i++)
        {
            f[8, i] = true;
            f[i, 8] = true;
        }

        for (int i = 0; i < 8; i++)
        {
            f[8, n - 1 - i] = true;
            f[n - 1 - i, 8] = true;
        }

        // Informacion de version (version 7 o mayor).
        if (version >= 7)
        {
            int resto = version;
            for (int i = 0; i < 12; i++)
            {
                resto = (resto << 1) ^ ((resto >> 11) * 0x1F25);
            }

            int bitsVersion = (version << 12) | resto;
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((bitsVersion >> i) & 1) != 0;
                int a = n - 11 + (i % 3);
                int b = i / 3;
                Poner(a, b, bit);
                Poner(b, a, bit);
            }
        }
    }

    private static void ColocarDatos(bool[,] m, bool[,] f, byte[] codewords)
    {
        int n = m.GetLength(0);
        int bit = 0;
        int totalBits = codewords.Length * 8;
        bool haciaArriba = true;
        for (int x = n - 1; x >= 1; x -= 2)
        {
            if (x == 6)
            {
                x = 5;
            }

            for (int i = 0; i < n; i++)
            {
                int y = haciaArriba ? n - 1 - i : i;
                for (int dx = 0; dx < 2; dx++)
                {
                    int cx = x - dx;
                    if (f[y, cx])
                    {
                        continue;
                    }

                    bool oscuro = bit < totalBits && ((codewords[bit >> 3] >> (7 - (bit & 7))) & 1) != 0;
                    m[y, cx] = oscuro;
                    bit++;
                }
            }

            haciaArriba = !haciaArriba;
        }
    }

    private static bool Mascara(int mascara, int x, int y) => mascara switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => ((y / 2) + (x / 3)) % 2 == 0,
        5 => ((x * y) % 2) + ((x * y) % 3) == 0,
        6 => ((((x * y) % 2) + ((x * y) % 3)) % 2) == 0,
        _ => ((((x + y) % 2) + ((x * y) % 3)) % 2) == 0
    };

    private static void AplicarMascara(bool[,] m, bool[,] f, int mascara)
    {
        int n = m.GetLength(0);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                if (!f[y, x] && Mascara(mascara, x, y))
                {
                    m[y, x] = !m[y, x];
                }
            }
        }
    }

    private static void DibujarFormato(bool[,] m, int mascara)
    {
        int n = m.GetLength(0);
        int bits = BitsDeFormato(mascara);
        bool Bit(int i) => ((bits >> i) & 1) != 0;
        for (int i = 0; i <= 5; i++)
        {
            m[i, 8] = Bit(i);
        }

        m[7, 8] = Bit(6);
        m[8, 8] = Bit(7);
        m[8, 7] = Bit(8);
        for (int i = 9; i < 15; i++)
        {
            m[8, 14 - i] = Bit(i);
        }

        for (int i = 0; i < 8; i++)
        {
            m[8, n - 1 - i] = Bit(i);
        }

        for (int i = 8; i < 15; i++)
        {
            m[n - 15 + i, 8] = Bit(i);
        }

        m[n - 8, 8] = true;
    }

    private static int Penalizacion(bool[,] m)
    {
        int n = m.GetLength(0);
        int puntos = 0;

        // Regla 1: tiras de 5 o mas modulos iguales.
        for (int pasada = 0; pasada < 2; pasada++)
        {
            for (int a = 0; a < n; a++)
            {
                int racha = 1;
                for (int b = 1; b < n; b++)
                {
                    bool actual = pasada == 0 ? m[a, b] : m[b, a];
                    bool anterior = pasada == 0 ? m[a, b - 1] : m[b - 1, a];
                    if (actual == anterior)
                    {
                        racha++;
                        if (racha == 5)
                        {
                            puntos += 3;
                        }
                        else if (racha > 5)
                        {
                            puntos++;
                        }
                    }
                    else
                    {
                        racha = 1;
                    }
                }
            }
        }

        // Regla 2: bloques de 2x2.
        for (int y = 0; y < n - 1; y++)
        {
            for (int x = 0; x < n - 1; x++)
            {
                bool c = m[y, x];
                if (c == m[y, x + 1] && c == m[y + 1, x] && c == m[y + 1, x + 1])
                {
                    puntos += 3;
                }
            }
        }

        // Regla 3: patrones parecidos a los de busqueda.
        bool[] p1 = [true, false, true, true, true, false, true, false, false, false, false];
        bool[] p2 = [false, false, false, false, true, false, true, true, true, false, true];
        for (int pasada = 0; pasada < 2; pasada++)
        {
            for (int a = 0; a < n; a++)
            {
                for (int b = 0; b <= n - 11; b++)
                {
                    bool coincide1 = true;
                    bool coincide2 = true;
                    for (int k = 0; k < 11; k++)
                    {
                        bool v = pasada == 0 ? m[a, b + k] : m[b + k, a];
                        coincide1 &= v == p1[k];
                        coincide2 &= v == p2[k];
                    }

                    if (coincide1 || coincide2)
                    {
                        puntos += 40;
                    }
                }
            }
        }

        // Regla 4: proporcion de modulos oscuros.
        int oscuros = 0;
        foreach (bool v in m)
        {
            if (v)
            {
                oscuros++;
            }
        }

        int porcentaje = oscuros * 100 / (n * n);
        puntos += Math.Abs((porcentaje - 50) / 5) * 10;
        return puntos;
    }

    private static byte Multiplicar(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : _exp[_log[a] + _log[b]];

    private static byte[] PolinomioGenerador(int grado)
    {
        byte[] resultado = new byte[grado];
        resultado[grado - 1] = 1;
        byte raiz = 1;
        for (int i = 0; i < grado; i++)
        {
            for (int j = 0; j < grado; j++)
            {
                resultado[j] = Multiplicar(resultado[j], raiz);
                if (j + 1 < grado)
                {
                    resultado[j] ^= resultado[j + 1];
                }
            }

            raiz = Multiplicar(raiz, 2);
        }

        return resultado;
    }
}
