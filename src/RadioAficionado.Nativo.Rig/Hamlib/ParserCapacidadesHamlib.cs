using System.Globalization;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Lee el volcado de capacidades de un modelo (<c>rigctl -m N -u</c>) para derivar valores propuestos de comunicacion.
/// </summary>
/// <remarks>
/// Formato verificado con Hamlib 4.6.1, por ejemplo <c>Serial speed: 4800..38400 baud, 8N2, ctrl=CTS/RTS</c>.
/// </remarks>
public static class ParserCapacidadesHamlib
{
    private static readonly Regex _regexSerie = new(
        @"^(?<min>\d+)\.\.(?<max>\d+)\s+baud,\s*(?<bits>\d)(?<paridad>[NOEMS])(?<parada>\d),\s*ctrl=(?<flujo>\S+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Interpreta el volcado de capacidades.
    /// </summary>
    /// <param name="volcado">Salida completa (o las primeras lineas) de <c>rigctl -m N -u</c>.</param>
    /// <param name="idHamlib">Identificador del modelo consultado.</param>
    /// <returns>Capacidades.</returns>
    /// <exception cref="FormatoHamlibInesperadoException">Si el texto no parece un volcado de capacidades.</exception>
    public static CapacidadesModelo Parsear(string volcado, int idHamlib)
    {
        if (string.IsNullOrWhiteSpace(volcado))
        {
            throw new FormatoHamlibInesperadoException("El volcado de capacidades esta vacio.");
        }

        string nombre = string.Empty;
        string fabricante = string.Empty;
        EstabilidadModelo estabilidad = EstabilidadModelo.Desconocida;
        TipoPuertoModelo tipoPuerto = TipoPuertoModelo.Desconocido;
        int? baudiosMin = null;
        int? baudiosMax = null;
        int? bitsDatos = null;
        ParidadSerie? paridad = null;
        int? bitsParada = null;
        ControlFlujoSerie? flujo = null;
        bool pttPorCat = false;
        bool split = false;
        bool swr = false;
        bool alc = false;
        bool vistoModelo = false;

        foreach (string lineaCruda in volcado.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            string linea = lineaCruda.TrimEnd();
            if (linea.StartsWith("Model name:", StringComparison.Ordinal))
            {
                nombre = ValorTrasDosPuntos(linea);
                vistoModelo = true;
            }
            else if (linea.StartsWith("Mfg name:", StringComparison.Ordinal))
            {
                fabricante = ValorTrasDosPuntos(linea);
            }
            else if (linea.StartsWith("Backend status:", StringComparison.Ordinal))
            {
                estabilidad = ParserCatalogoHamlib.ConvertirEstado(ValorTrasDosPuntos(linea));
            }
            else if (linea.StartsWith("Port type:", StringComparison.Ordinal))
            {
                tipoPuerto = ConvertirTipoPuerto(ValorTrasDosPuntos(linea));
            }
            else if (linea.StartsWith("Serial speed:", StringComparison.Ordinal))
            {
                Match m = _regexSerie.Match(ValorTrasDosPuntos(linea));
                if (m.Success)
                {
                    baudiosMin = int.Parse(m.Groups["min"].Value, CultureInfo.InvariantCulture);
                    baudiosMax = int.Parse(m.Groups["max"].Value, CultureInfo.InvariantCulture);
                    bitsDatos = int.Parse(m.Groups["bits"].Value, CultureInfo.InvariantCulture);
                    paridad = ConvertirParidad(m.Groups["paridad"].Value);
                    bitsParada = int.Parse(m.Groups["parada"].Value, CultureInfo.InvariantCulture);
                    flujo = ConvertirFlujo(m.Groups["flujo"].Value);
                }
            }
            else if (linea.StartsWith("Can set PTT:", StringComparison.Ordinal))
            {
                pttPorCat = ValorTrasDosPuntos(linea).StartsWith('Y');
            }
            else if (linea.StartsWith("Can set Split VFO:", StringComparison.Ordinal) || linea.StartsWith("Can set Split Freq:", StringComparison.Ordinal))
            {
                split |= ValorTrasDosPuntos(linea).StartsWith('Y');
            }
            else if (linea.StartsWith("Get level:", StringComparison.Ordinal))
            {
                swr = linea.Contains(" SWR(", StringComparison.Ordinal);
                alc = linea.Contains(" ALC(", StringComparison.Ordinal);
            }
        }

        if (!vistoModelo)
        {
            throw new FormatoHamlibInesperadoException("El volcado no contiene la linea 'Model name:'.");
        }

        return new CapacidadesModelo(
            idHamlib, nombre, fabricante, estabilidad, tipoPuerto,
            baudiosMin, baudiosMax, bitsDatos, paridad, bitsParada, flujo,
            pttPorCat, split, swr, alc);
    }

    private static string ValorTrasDosPuntos(string linea)
    {
        int indice = linea.IndexOf(':', StringComparison.Ordinal);
        return indice < 0 ? string.Empty : linea[(indice + 1)..].Trim();
    }

    private static TipoPuertoModelo ConvertirTipoPuerto(string texto)
    {
        string t = texto.Trim().ToUpperInvariant();
        if (t.StartsWith("RS-232", StringComparison.Ordinal) || t.StartsWith("SERIAL", StringComparison.Ordinal))
        {
            return TipoPuertoModelo.Serie;
        }

        if (t.Contains("NETWORK", StringComparison.Ordinal) || t.Contains("MULTICAST", StringComparison.Ordinal))
        {
            return TipoPuertoModelo.Red;
        }

        if (t == "USB")
        {
            return TipoPuertoModelo.Usb;
        }

        if (t == "NONE")
        {
            return TipoPuertoModelo.Ninguno;
        }

        return string.IsNullOrWhiteSpace(t) ? TipoPuertoModelo.Desconocido : TipoPuertoModelo.Otro;
    }

    private static ParidadSerie ConvertirParidad(string letra)
    {
        return letra switch
        {
            "O" => ParidadSerie.Impar,
            "E" => ParidadSerie.Par,
            "M" => ParidadSerie.Marca,
            "S" => ParidadSerie.Espacio,
            _ => ParidadSerie.Ninguna
        };
    }

    private static ControlFlujoSerie ConvertirFlujo(string texto)
    {
        return texto.ToUpperInvariant() switch
        {
            "CTS/RTS" => ControlFlujoSerie.Hardware,
            "XONXOFF" => ControlFlujoSerie.Software,
            _ => ControlFlujoSerie.Ninguno
        };
    }
}
