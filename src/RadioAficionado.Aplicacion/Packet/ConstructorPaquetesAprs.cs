using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Packet;

/// <summary>
/// Construye el campo de informacion de los paquetes APRS que la app transmite: posicion (normal o comprimida, con ambiguedad),
/// mensajes, confirmaciones, objetos y estado. Funciones puras: no transmiten nada.
/// </summary>
public static class ConstructorPaquetesAprs
{
    /// <summary>Longitud maxima del texto de un mensaje APRS.</summary>
    public const int MaximoTextoMensaje = 67;

    /// <summary>Longitud maxima del campo de informacion que se emite.</summary>
    public const int MaximoInformacion = 256;

    /// <summary>
    /// Posicion sin marca de hora con capacidad de mensajes (<c>=</c>): <c>=DDMM.hhN/DDDMM.hhEscomentario</c>.
    /// </summary>
    /// <param name="coordenadas">Posicion.</param>
    /// <param name="simbolo">Simbolo APRS.</param>
    /// <param name="tabla">Tabla (<c>/</c> o <c>\</c>).</param>
    /// <param name="comentario">Comentario.</param>
    /// <param name="ambiguedad">Ambiguedad 0 a 4: oculta los digitos menos significativos con espacios (privacidad).</param>
    /// <param name="comprimida">True para la forma comprimida (base 91); la ambiguedad no se aplica a la comprimida, que solo se usa con precision completa.</param>
    /// <returns>Campo de informacion.</returns>
    public static string Posicion(Coordenadas coordenadas, char simbolo, char tabla, string? comentario, int ambiguedad = 0, bool comprimida = false)
    {
        if (ambiguedad is < 0 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(ambiguedad), "La ambiguedad va de 0 a 4.");
        }

        string texto = LimpiarTexto(comentario);
        StringBuilder sb = new();
        sb.Append('=');
        if (comprimida && ambiguedad == 0)
        {
            sb.Append(tabla).Append(CodificarBase91(380926.0 * (90.0 - coordenadas.Latitud), 4)).Append(CodificarBase91(190463.0 * (180.0 + coordenadas.Longitud), 4))
              .Append(simbolo).Append(' ').Append(' ').Append('!');
        }
        else
        {
            sb.Append(Latitud(coordenadas.Latitud, ambiguedad)).Append(tabla).Append(Longitud(coordenadas.Longitud, ambiguedad)).Append(simbolo);
        }

        sb.Append(texto);
        return Recortar(sb.ToString());
    }

    /// <summary>Latitud en formato APRS <c>DDMM.hhN</c> con la ambiguedad aplicada.</summary>
    /// <param name="latitud">Latitud en grados.</param>
    /// <param name="ambiguedad">Ambiguedad 0 a 4.</param>
    /// <returns>Texto de 8 caracteres.</returns>
    public static string Latitud(double latitud, int ambiguedad = 0)
    {
        (int grados, int centesimas) = Dividir(Math.Abs(latitud));
        string texto = $"{grados:D2}{centesimas / 100:D2}.{centesimas % 100:D2}{(latitud >= 0 ? 'N' : 'S')}";
        return Ocultar(texto, ambiguedad, 0);
    }

    /// <summary>Longitud en formato APRS <c>DDDMM.hhE</c> con la ambiguedad aplicada.</summary>
    /// <param name="longitud">Longitud en grados.</param>
    /// <param name="ambiguedad">Ambiguedad 0 a 4.</param>
    /// <returns>Texto de 9 caracteres.</returns>
    public static string Longitud(double longitud, int ambiguedad = 0)
    {
        (int grados, int centesimas) = Dividir(Math.Abs(longitud));
        string texto = $"{grados:D3}{centesimas / 100:D2}.{centesimas % 100:D2}{(longitud >= 0 ? 'E' : 'W')}";
        return Ocultar(texto, ambiguedad, 1);
    }

    /// <summary>Mensaje dirigido: <c>:DESTINO  :texto{numero</c>.</summary>
    /// <param name="destinatario">Destinatario.</param>
    /// <param name="texto">Texto (se limpia y se recorta a 67 caracteres).</param>
    /// <param name="numero">Numero de seguimiento (null: sin confirmacion).</param>
    /// <returns>Campo de informacion.</returns>
    public static string Mensaje(IdentificadorAprs destinatario, string texto, string? numero)
    {
        ArgumentNullException.ThrowIfNull(destinatario);
        string limpio = LimpiarTexto(texto);
        if (limpio.Length > MaximoTextoMensaje)
        {
            limpio = limpio[..MaximoTextoMensaje];
        }

        string sufijo = string.IsNullOrWhiteSpace(numero) ? string.Empty : "{" + LimpiarNumero(numero);
        return ":" + destinatario.Texto.PadRight(IdentificadorAprs.LongitudMaximaTexto) + ":" + limpio + sufijo;
    }

    /// <summary>Confirmacion de un mensaje recibido: <c>:DESTINO  :ackNNN</c>.</summary>
    /// <param name="destinatario">Estacion que envio el mensaje.</param>
    /// <param name="numero">Numero recibido.</param>
    /// <returns>Campo de informacion.</returns>
    public static string Confirmacion(IdentificadorAprs destinatario, string numero)
    {
        ArgumentNullException.ThrowIfNull(destinatario);
        return ":" + destinatario.Texto.PadRight(IdentificadorAprs.LongitudMaximaTexto) + ":ack" + LimpiarNumero(numero);
    }

    /// <summary>Objeto: <c>;NOMBRE   *DDHHMMzposicion</c> (vivo) o con <c>_</c> (eliminado).</summary>
    /// <param name="nombre">Nombre de 1 a 9 caracteres.</param>
    /// <param name="vivo">True si esta activo.</param>
    /// <param name="ahoraUtc">Instante para la marca de hora.</param>
    /// <param name="coordenadas">Posicion.</param>
    /// <param name="simbolo">Simbolo.</param>
    /// <param name="tabla">Tabla.</param>
    /// <param name="comentario">Comentario.</param>
    /// <returns>Campo de informacion.</returns>
    public static string Objeto(string nombre, bool vivo, DateTime ahoraUtc, Coordenadas coordenadas, char simbolo, char tabla, string? comentario)
    {
        string nombreLimpio = LimpiarTexto(nombre);
        if (nombreLimpio.Length is < 1 or > 9)
        {
            throw new ArgumentException("El nombre del objeto va de 1 a 9 caracteres.", nameof(nombre));
        }

        string hora = ahoraUtc.ToString("ddHHmm", CultureInfo.InvariantCulture) + "z";
        string cuerpo = ";" + nombreLimpio.PadRight(9) + (vivo ? '*' : '_') + hora + Latitud(coordenadas.Latitud) + tabla + Longitud(coordenadas.Longitud) + simbolo + LimpiarTexto(comentario);
        return Recortar(cuerpo);
    }

    /// <summary>Informe de estado: <c>&gt;texto</c>.</summary>
    /// <param name="texto">Texto (hasta 62 caracteres).</param>
    /// <returns>Campo de informacion.</returns>
    public static string Estado(string texto)
    {
        string limpio = LimpiarTexto(texto);
        if (limpio.Length > 62)
        {
            limpio = limpio[..62];
        }

        return ">" + limpio;
    }

    /// <summary>Quita caracteres de control y los que APRS reserva (<c>|</c>, <c>~</c>) de un texto libre.</summary>
    /// <param name="texto">Texto.</param>
    /// <returns>Texto limpio.</returns>
    public static string LimpiarTexto(string? texto)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        StringBuilder sb = new(texto.Length);
        foreach (char c in texto)
        {
            if (char.IsControl(c) || c is '|' or '~' || c > 'ÿ')
            {
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString().Trim();
    }

    private static string LimpiarNumero(string numero)
    {
        string limpio = new(numero.Where(char.IsLetterOrDigit).Take(5).ToArray());
        return limpio.Length == 0 ? "1" : limpio;
    }

    private static string Recortar(string informacion)
    {
        return informacion.Length > MaximoInformacion ? informacion[..MaximoInformacion] : informacion;
    }

    private static (int Grados, int Centesimas) Dividir(double valorAbsoluto)
    {
        int grados = (int)valorAbsoluto;
        int centesimas = (int)Math.Round((valorAbsoluto - grados) * 60.0 * 100.0, MidpointRounding.AwayFromZero);
        if (centesimas >= 6000)
        {
            grados++;
            centesimas -= 6000;
        }

        return (grados, centesimas);
    }

    /// <summary>
    /// Sustituye por espacios los digitos menos significativos. Latitud <c>DDMM.hhN</c>: indices 6 y 5 (centesimas), 3 (unidades de minuto), 2 (decenas).
    /// En la longitud todo se desplaza una posicion.
    /// </summary>
    private static string Ocultar(string texto, int ambiguedad, int desplazamiento)
    {
        if (ambiguedad == 0)
        {
            return texto;
        }

        char[] c = texto.ToCharArray();
        int[] orden = { 6 + desplazamiento, 5 + desplazamiento, 3 + desplazamiento, 2 + desplazamiento };
        for (int i = 0; i < ambiguedad; i++)
        {
            c[orden[i]] = ' ';
        }

        return new string(c);
    }

    private static string CodificarBase91(double valor, int digitos)
    {
        long v = (long)Math.Floor(valor);
        char[] salida = new char[digitos];
        for (int i = digitos - 1; i >= 0; i--)
        {
            salida[i] = (char)(33 + (v % 91));
            v /= 91;
        }

        return new string(salida);
    }
}

/// <summary>Frecuencias de APRS por region (ver el plan de bandas de tu pais: son las habituales, no una norma).</summary>
public static class PresetsFrecuenciaAprs
{
    /// <summary>Lista de presets.</summary>
    public static readonly IReadOnlyList<PresetFrecuenciaAprs> Todos = new[]
    {
        new PresetFrecuenciaAprs("Europa y Africa (Region 1)", RegionItu.Region1, 144_800_000, "144,800 MHz, 1200 baudios AFSK."),
        new PresetFrecuenciaAprs("Americas (Region 2)", RegionItu.Region2, 144_390_000, "144,390 MHz en Norteamerica; en Sudamerica varia por pais (por ejemplo 144,930 en Brasil)."),
        new PresetFrecuenciaAprs("Asia-Pacifico (Region 3)", RegionItu.Region3, 145_175_000, "145,175 MHz en Australia; Japon usa 144,640 y Nueva Zelanda 144,575."),
        new PresetFrecuenciaAprs("Digipeater de la ISS", RegionItu.Region1, 145_825_000, "145,825 MHz, solo cuando la estacion espacial pasa por encima.")
    };

    /// <summary>Preset principal de una region.</summary>
    /// <param name="region">Region ITU.</param>
    /// <returns>El preset principal.</returns>
    public static PresetFrecuenciaAprs Principal(RegionItu region)
    {
        return Todos.First(p => p.Region == region && !p.Nombre.Contains("ISS", StringComparison.Ordinal));
    }

    /// <summary>
    /// Indica si la frecuencia del radio coincide (con 10 kHz de margen) con alguna frecuencia de APRS conocida de la region.
    /// </summary>
    /// <param name="frecuenciaHz">Frecuencia del radio.</param>
    /// <param name="region">Region del usuario.</param>
    /// <returns>True si coincide con una frecuencia de APRS de la region.</returns>
    public static bool CoincideConRegion(long frecuenciaHz, RegionItu region)
    {
        return Todos.Any(p => p.Region == region && Math.Abs(p.FrecuenciaHz - frecuenciaHz) <= 10_000);
    }
}

/// <summary>Limitador de tramas por ventana movil (se usa para baliza, digipeater, iGate y transmision global).</summary>
public sealed class LimitadorPorVentana
{
    private readonly TimeProvider _reloj;
    private readonly TimeSpan _ventana;
    private readonly Queue<DateTime> _marcas = new();
    private readonly object _cerrojo = new();

    /// <summary>Crea el limitador.</summary>
    /// <param name="ventana">Duracion de la ventana.</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public LimitadorPorVentana(TimeSpan ventana, TimeProvider? reloj = null)
    {
        _ventana = ventana;
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Elementos contados en la ventana actual.</summary>
    /// <returns>Numero de elementos.</returns>
    public int Contados()
    {
        lock (_cerrojo)
        {
            Purgar();
            return _marcas.Count;
        }
    }

    /// <summary>Comprueba sin contar si cabria un elemento mas.</summary>
    /// <param name="maximo">Maximo por ventana.</param>
    /// <returns>True si cabe.</returns>
    public bool Cabe(int maximo)
    {
        lock (_cerrojo)
        {
            Purgar();
            return _marcas.Count < maximo;
        }
    }

    /// <summary>Intenta contar un elemento.</summary>
    /// <param name="maximo">Maximo por ventana.</param>
    /// <returns>True si se conto (cabia).</returns>
    public bool TryContar(int maximo)
    {
        lock (_cerrojo)
        {
            Purgar();
            if (_marcas.Count >= maximo)
            {
                return false;
            }

            _marcas.Enqueue(_reloj.GetUtcNow().UtcDateTime);
            return true;
        }
    }

    private void Purgar()
    {
        DateTime limite = _reloj.GetUtcNow().UtcDateTime - _ventana;
        while (_marcas.Count > 0 && _marcas.Peek() <= limite)
        {
            _marcas.Dequeue();
        }
    }
}
