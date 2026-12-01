using System.Globalization;
using System.Text.RegularExpressions;
using Xunit.Sdk;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Un mensaje que WSJT-X decodifico en un periodo, segun ALL.TXT.
/// </summary>
/// <param name="Texto">Texto normalizado (sin la marca de decodificacion con a priori).</param>
/// <param name="Snr">SNR indicado por WSJT-X.</param>
/// <param name="DeltaTiempo">DT indicado por WSJT-X.</param>
/// <param name="FrecuenciaHz">Frecuencia de audio indicada por WSJT-X.</param>
/// <param name="ConAPriori">True si WSJT-X lo obtuvo con decodificacion a priori (marcas a1..a7).</param>
public sealed record MensajeReferenciaWsjtx(string Texto, int Snr, double DeltaTiempo, int FrecuenciaHz, bool ConAPriori);

/// <summary>
/// Acceso al material real de WSJT-X de esta maquina (WAVs guardados y ALL.TXT). Todo es opcional:
/// si no existe, las pruebas que lo usan se omiten.
/// </summary>
public static class MaterialRealWsjtx
{
    private static readonly Regex _lineaRx = new(
        @"^(\d{6}_\d{6})\s+[\d.]+\s+Rx\s+FT8\s+(-?\d+)\s+(-?[\d.]+)\s+(\d+)\s+(.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Carpeta de datos de WSJT-X (LOCALAPPDATA\WSJT-X).</summary>
    public static string CarpetaWsjtx =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WSJT-X");

    /// <summary>Carpeta con los WAVs guardados.</summary>
    public static string CarpetaWavs => Path.Combine(CarpetaWsjtx, "save");

    /// <summary>Busca un ejecutable de WSJT-X (jt9, ft8code) en rutas habituales.</summary>
    /// <param name="nombre">Nombre del ejecutable sin extension.</param>
    /// <returns>Ruta completa o null si no existe.</returns>
    public static string? BuscarEjecutable(string nombre)
    {
        string[] carpetas =
        {
            @"C:\WSJT\wsjtx\bin",
            @"C:\Program Files\wsjtx\bin",
            @"C:\Program Files (x86)\wsjtx\bin",
        };

        foreach (string carpeta in carpetas)
        {
            string ruta = Path.Combine(carpeta, nombre + ".exe");
            if (File.Exists(ruta))
            {
                return ruta;
            }
        }

        return null;
    }

    /// <summary>Indica si hay WAVs y ALL.TXT disponibles.</summary>
    public static bool Disponible()
    {
        return Directory.Exists(CarpetaWavs)
            && Directory.EnumerateFiles(CarpetaWavs, "*.wav").Any()
            && Directory.EnumerateFiles(CarpetaWsjtx, "*ALL.TXT").Any();
    }

    /// <summary>
    /// Lee todos los ALL.TXT y agrupa por periodo (yyMMdd_HHmmss) los mensajes recibidos en FT8.
    /// </summary>
    /// <returns>Diccionario periodo a mensajes (sin duplicados).</returns>
    public static Dictionary<string, List<MensajeReferenciaWsjtx>> LeerReferencia()
    {
        Dictionary<string, List<MensajeReferenciaWsjtx>> resultado = new();
        foreach (string fichero in Directory.EnumerateFiles(CarpetaWsjtx, "*ALL.TXT"))
        {
            using FileStream fs = new(fichero, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using StreamReader lector = new(fs);
            string? linea;
            while ((linea = lector.ReadLine()) is not null)
            {
                Match m = _lineaRx.Match(linea.TrimEnd());
                if (!m.Success)
                {
                    continue;
                }

                string periodo = m.Groups[1].Value;
                string resto = m.Groups[5].Value;
                bool apriori = false;
                int corte = resto.IndexOf("  ", StringComparison.Ordinal);
                string texto = resto;
                if (corte >= 0)
                {
                    texto = resto.Substring(0, corte);
                    apriori = true;
                }

                texto = Regex.Replace(texto.Trim(), @"\s+", " ").ToUpperInvariant();
                int snr = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                double dt = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                int frec = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);

                if (!resultado.TryGetValue(periodo, out List<MensajeReferenciaWsjtx>? lista))
                {
                    lista = new List<MensajeReferenciaWsjtx>();
                    resultado[periodo] = lista;
                }

                if (!lista.Any(x => x.Texto == texto && Math.Abs(x.FrecuenciaHz - frec) < 3))
                {
                    lista.Add(new MensajeReferenciaWsjtx(texto, snr, dt, frec, apriori));
                }
            }
        }

        return resultado;
    }

    /// <summary>
    /// Indica si un WAV tiene audio real en los primeros 14 s: algunos ficheros guardados por WSJT-X miden 15 s
    /// pero estan rellenos de ceros salvo el principio (grabacion interrumpida), y no sirven como referencia.
    /// </summary>
    /// <param name="ruta">Ruta del WAV (12000 Hz, 16 bits, mono).</param>
    /// <returns>True si todos los segundos 0..13 contienen senal.</returns>
    public static bool TieneAudioEnTodoElPeriodo(string ruta)
    {
        float[]? audio = LeerWav(ruta, out int tasa);
        if (audio is null || tasa != 12000 || audio.Length < 14 * 12000)
        {
            return false;
        }

        for (int segundo = 0; segundo < 14; segundo++)
        {
            double energia = 0;
            for (int i = segundo * 12000; i < (segundo + 1) * 12000; i++)
            {
                energia += (double)audio[i] * audio[i];
            }

            if (energia <= 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Lee un WAV PCM de 16 bits mono y lo devuelve normalizado (-1..1).
    /// </summary>
    /// <param name="ruta">Ruta del WAV.</param>
    /// <param name="tasa">Tasa de muestreo del fichero.</param>
    /// <returns>Muestras o null si el formato no es el esperado.</returns>
    public static float[]? LeerWav(string ruta, out int tasa)
    {
        tasa = 0;
        byte[] datos = File.ReadAllBytes(ruta);
        if (datos.Length < 44 || datos[0] != 'R' || datos[1] != 'I' || datos[2] != 'F' || datos[3] != 'F')
        {
            return null;
        }

        int pos = 12;
        int canales = 1;
        int bits = 16;
        while (pos + 8 <= datos.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(datos, pos, 4);
            int tam = BitConverter.ToInt32(datos, pos + 4);
            if (id == "fmt ")
            {
                canales = BitConverter.ToInt16(datos, pos + 10);
                tasa = BitConverter.ToInt32(datos, pos + 12);
                bits = BitConverter.ToInt16(datos, pos + 22);
            }
            else if (id == "data")
            {
                if (bits != 16 || canales != 1)
                {
                    return null;
                }

                int disponibles = Math.Min(tam, datos.Length - (pos + 8));
                int muestras = disponibles / 2;
                float[] audio = new float[muestras];
                for (int i = 0; i < muestras; i++)
                {
                    audio[i] = BitConverter.ToInt16(datos, pos + 8 + (2 * i)) / 32768.0f;
                }

                return audio;
            }

            pos += 8 + tam + (tam & 1);
        }

        return null;
    }
}

/// <summary>
/// [Fact] que se omite dinamicamente si faltan los ficheros externos de WSJT-X (WAVs y ALL.TXT).
/// </summary>
public sealed class HechoSiHayMaterialWsjtxAttribute : FactAttribute
{
    /// <summary>Crea el atributo y decide si se omite.</summary>
    public HechoSiHayMaterialWsjtxAttribute()
    {
        if (!MaterialRealWsjtx.Disponible())
        {
            Skip = "Faltan los WAVs o el ALL.TXT de WSJT-X en %LOCALAPPDATA%\\WSJT-X.";
        }
    }
}

/// <summary>
/// [Fact] que se omite dinamicamente si falta ft8code.exe de WSJT-X.
/// </summary>
public sealed class HechoSiHayFt8CodeAttribute : FactAttribute
{
    /// <summary>Crea el atributo y decide si se omite.</summary>
    public HechoSiHayFt8CodeAttribute()
    {
        if (MaterialRealWsjtx.BuscarEjecutable("ft8code") is null)
        {
            Skip = "No se encuentra ft8code.exe de WSJT-X.";
        }
    }
}
