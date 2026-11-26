using System.Text.RegularExpressions;

namespace RadioAficionado.Dominio.Packet;

/// <summary>Un problema de validacion: campo y motivo (para el contrato de errores 400 de la API).</summary>
/// <param name="Campo">Nombre del campo (<c>tnc.puerto</c>).</param>
/// <param name="Motivo">Motivo en una frase corta.</param>
public sealed record ProblemaConfiguracion(string Campo, string Motivo);

/// <summary>Validacion de la configuracion del enlace con el TNC.</summary>
public static class ValidadorConfiguracionTnc
{
    private static readonly Regex _puertoSerie = new(@"^(COM\d{1,3}|/dev/[A-Za-z0-9._/\-]{1,64})$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex _host = new(@"^[A-Za-z0-9._\-:\[\]]{1,253}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Velocidades de puerto serie admitidas.</summary>
    public static readonly IReadOnlyList<int> BaudiosAdmitidos = new[] { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 };

    /// <summary>Valida una configuracion de TNC.</summary>
    /// <param name="c">Configuracion.</param>
    /// <returns>Lista de problemas (vacia si es valida).</returns>
    public static IReadOnlyList<ProblemaConfiguracion> Validar(ConfiguracionTnc c)
    {
        ArgumentNullException.ThrowIfNull(c);
        List<ProblemaConfiguracion> p = new();
        if (!Enum.IsDefined(c.Tipo))
        {
            p.Add(new ProblemaConfiguracion("tnc.tipo", "tipo de conexion desconocido"));
        }

        if (c.Tipo is TipoEnlaceTnc.KissTcp or TipoEnlaceTnc.Agw)
        {
            if (string.IsNullOrWhiteSpace(c.Host) || !_host.IsMatch(c.Host))
            {
                p.Add(new ProblemaConfiguracion("tnc.host", "direccion no valida"));
            }

            if (c.Puerto is < 1 or > 65535)
            {
                p.Add(new ProblemaConfiguracion("tnc.puerto", "el puerto va de 1 a 65535"));
            }
        }
        else if (c.Tipo == TipoEnlaceTnc.KissSerie)
        {
            if (string.IsNullOrWhiteSpace(c.PuertoSerie) || !_puertoSerie.IsMatch(c.PuertoSerie))
            {
                p.Add(new ProblemaConfiguracion("tnc.puertoSerie", "puerto serie no valido (COMn o /dev/...)"));
            }

            if (!BaudiosAdmitidos.Contains(c.Baudios))
            {
                p.Add(new ProblemaConfiguracion("tnc.baudios", "velocidad no admitida"));
            }
        }

        if (c.PuertoKiss is < 0 or > 15)
        {
            p.Add(new ProblemaConfiguracion("tnc.puertoKiss", "el puerto KISS va de 0 a 15"));
        }

        if (c.PuertoAgw is < 0 or > 255)
        {
            p.Add(new ProblemaConfiguracion("tnc.puertoAgw", "el puerto AGW va de 0 a 255"));
        }

        if (c.EsperaInicialSegundos is < 1 or > 60)
        {
            p.Add(new ProblemaConfiguracion("tnc.esperaInicialSegundos", "entre 1 y 60"));
        }

        if (c.EsperaMaximaSegundos < c.EsperaInicialSegundos || c.EsperaMaximaSegundos > 300)
        {
            p.Add(new ProblemaConfiguracion("tnc.esperaMaximaSegundos", "entre la espera inicial y 300"));
        }

        if (c.MaximoIntentosSeguidos is < 1 or > 100)
        {
            p.Add(new ProblemaConfiguracion("tnc.maximoIntentosSeguidos", "entre 1 y 100"));
        }

        if (c.MaximoBytesTrama is < 64 or > 4096)
        {
            p.Add(new ProblemaConfiguracion("tnc.maximoBytesTrama", "entre 64 y 4096"));
        }

        if (c.MaximoTramasPorSegundo is < 1 or > 500)
        {
            p.Add(new ProblemaConfiguracion("tnc.maximoTramasPorSegundo", "entre 1 y 500"));
        }

        if (c.TiempoEsperaSegundos is < 1 or > 60)
        {
            p.Add(new ProblemaConfiguracion("tnc.tiempoEsperaSegundos", "entre 1 y 60"));
        }

        return p;
    }
}

/// <summary>Validacion de la configuracion completa de Packet y APRS.</summary>
public static class ValidadorConfiguracionPacket
{
    private static readonly Regex _rutaDirewolf = new(@"^[^\x00-\x1F""<>|*?]{0,260}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Valida la configuracion completa.</summary>
    /// <param name="c">Configuracion.</param>
    /// <returns>Lista de problemas (vacia si es valida).</returns>
    public static IReadOnlyList<ProblemaConfiguracion> Validar(ConfiguracionPacket c)
    {
        ArgumentNullException.ThrowIfNull(c);
        List<ProblemaConfiguracion> p = new(ValidadorConfiguracionTnc.Validar(c.Tnc));

        ConfiguracionBaliza b = c.Baliza;
        if (b.IntervaloMinutos is < 1 or > 1440)
        {
            p.Add(new ProblemaConfiguracion("baliza.intervaloMinutos", "entre 1 y 1440"));
        }

        if (b.IntervaloMinimoMinutos is < ConfiguracionBaliza.SueloIntervaloMinimoMinutos or > 1440)
        {
            p.Add(new ProblemaConfiguracion("baliza.intervaloMinimoMinutos", "entre 1 y 1440"));
        }

        if (b.Ambiguedad is < 0 or > 4)
        {
            p.Add(new ProblemaConfiguracion("baliza.ambiguedad", "entre 0 y 4"));
        }

        if (b.Ssid is < 0 or > 15)
        {
            p.Add(new ProblemaConfiguracion("baliza.ssid", "entre 0 y 15"));
        }

        if (b.Latitud is < -90 or > 90 || (b.Latitud is null) != (b.Longitud is null) || b.Longitud is < -180 or > 180)
        {
            p.Add(new ProblemaConfiguracion("baliza.posicion", "latitud entre -90 y 90, longitud entre -180 y 180 y las dos a la vez"));
        }

        if (b.Comentario is null || b.Comentario.Length > 43 || b.Comentario.Any(char.IsControl))
        {
            p.Add(new ProblemaConfiguracion("baliza.comentario", "hasta 43 caracteres sin controles"));
        }

        if (b.Tabla is not ('/' or '\\') || b.Simbolo < '!' || b.Simbolo > '~')
        {
            p.Add(new ProblemaConfiguracion("baliza.simbolo", "tabla / o \\ y simbolo imprimible"));
        }

        if (!DireccionAx25.TryParse(b.Destino, out _))
        {
            p.Add(new ProblemaConfiguracion("baliza.destino", "destino no valido en AX.25"));
        }

        if (!RutaValida(b.Ruta))
        {
            p.Add(new ProblemaConfiguracion("baliza.ruta", "hasta 8 repetidores validos separados por comas"));
        }

        ConfiguracionDigipeater d = c.Digipeater;
        if (d.Alias.Count > 8 || d.Alias.Any(a => !DireccionAx25.TryParse(a, out DireccionAx25? x) || x.Ssid != 0))
        {
            p.Add(new ProblemaConfiguracion("digipeater.alias", "hasta 8 alias sin variante (WIDE1, WIDE2...)"));
        }

        if (d.VentanaDeduplicacionSegundos is < 1 or > 600)
        {
            p.Add(new ProblemaConfiguracion("digipeater.ventanaDeduplicacionSegundos", "entre 1 y 600"));
        }

        if (d.MaximoPorMinuto is < 1 or > 600)
        {
            p.Add(new ProblemaConfiguracion("digipeater.maximoPorMinuto", "entre 1 y 600"));
        }

        if (d.MaximoSaltosAceptados is < 1 or > 7)
        {
            p.Add(new ProblemaConfiguracion("digipeater.maximoSaltosAceptados", "entre 1 y 7"));
        }

        ConfiguracionIgate g = c.Igate;
        if (string.IsNullOrWhiteSpace(g.Servidor) || g.Servidor.Length > 253 || g.Servidor.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch)))
        {
            p.Add(new ProblemaConfiguracion("igate.servidor", "direccion no valida"));
        }

        if (g.Puerto is < 1 or > 65535)
        {
            p.Add(new ProblemaConfiguracion("igate.puerto", "entre 1 y 65535"));
        }

        if (g.Ssid is < 0 or > 15)
        {
            p.Add(new ProblemaConfiguracion("igate.ssid", "entre 0 y 15"));
        }

        if (g.Filtro is null || g.Filtro.Length > 200 || g.Filtro.Any(char.IsControl))
        {
            p.Add(new ProblemaConfiguracion("igate.filtro", "hasta 200 caracteres sin controles"));
        }

        if (g.VentanaEstacionLocalMinutos is < 1 or > 1440)
        {
            p.Add(new ProblemaConfiguracion("igate.ventanaEstacionLocalMinutos", "entre 1 y 1440"));
        }

        if (g.MaximoPorMinuto is < 1 or > 1000)
        {
            p.Add(new ProblemaConfiguracion("igate.maximoPorMinuto", "entre 1 y 1000"));
        }

        ConfiguracionTransmision t = c.Transmision;
        if (t.MaximoTramasPorMinuto is < 1 or > 600)
        {
            p.Add(new ProblemaConfiguracion("transmision.maximoTramasPorMinuto", "entre 1 y 600"));
        }

        if (t.RetardoPreviPttMs is < 0 or > 5000)
        {
            p.Add(new ProblemaConfiguracion("transmision.retardoPreviPttMs", "entre 0 y 5000"));
        }

        if (t.ReservaMaximaSegundos is < 10 or > 3600)
        {
            p.Add(new ProblemaConfiguracion("transmision.reservaMaximaSegundos", "entre 10 y 3600"));
        }

        ConfiguracionRegistroTramas r = c.Registro;
        if (r.TamanoMaximoMb is < 1 or > 200 || r.Ficheros is < 1 or > 50)
        {
            p.Add(new ProblemaConfiguracion("registro", "tamano entre 1 y 200 MB y ficheros entre 1 y 50"));
        }

        ConfiguracionMensajesAprs m = c.Mensajes;
        if (m.MaximoIntentos is < 1 or > 20 || m.EsperaInicialSegundos is < 5 or > 3600 || m.EsperaMaximaSegundos < m.EsperaInicialSegundos || m.EsperaMaximaSegundos > 7200)
        {
            p.Add(new ProblemaConfiguracion("mensajes", "intentos 1 a 20, espera inicial 5 a 3600 s y tope mayor o igual que la inicial"));
        }

        if (c.CaducidadEstacionMinutos is < 1 or > 10080 || c.MaximoEstaciones is < 10 or > 100000)
        {
            p.Add(new ProblemaConfiguracion("estaciones", "caducidad 1 a 10080 min y maximo 10 a 100000"));
        }

        if (c.Region.Length > 0 && c.Region is not ("Region1" or "Region2" or "Region3"))
        {
            p.Add(new ProblemaConfiguracion("region", "Region1, Region2 o Region3"));
        }

        ConfiguracionDirewolf w = c.Direwolf;
        if (w.Ruta is null || !_rutaDirewolf.IsMatch(w.Ruta))
        {
            p.Add(new ProblemaConfiguracion("direwolf.ruta", "ruta no valida"));
        }

        if (w.PuertoKiss is < 1 or > 65535 || w.PuertoAgw is < 1 or > 65535)
        {
            p.Add(new ProblemaConfiguracion("direwolf.puertos", "entre 1 y 65535"));
        }

        if (w.MetodoPtt is not ("Ninguno" or "Serie" or "Rigctld"))
        {
            p.Add(new ProblemaConfiguracion("direwolf.metodoPtt", "Ninguno, Serie o Rigctld"));
        }

        if (w.MaximoReinicios is < 1 or > 20)
        {
            p.Add(new ProblemaConfiguracion("direwolf.maximoReinicios", "entre 1 y 20"));
        }

        foreach (string texto in new[] { w.DispositivoEntrada, w.DispositivoSalida, w.PuertoPtt, w.DireccionRigctld })
        {
            if (texto is null || texto.Length > 200 || texto.Any(char.IsControl))
            {
                p.Add(new ProblemaConfiguracion("direwolf.texto", "hasta 200 caracteres sin controles"));
                break;
            }
        }

        return p;
    }

    /// <summary>Indica si una ruta de repetidores (<c>WIDE1-1,WIDE2-1</c>) es valida: vacia o hasta 8 direcciones AX.25 validas.</summary>
    /// <param name="ruta">Ruta separada por comas.</param>
    /// <returns>True si es valida.</returns>
    public static bool RutaValida(string? ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return true;
        }

        string[] partes = ruta.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return partes.Length <= TramaAx25.MaximoRepetidores && partes.All(x => DireccionAx25.TryParse(x, out DireccionAx25? d) && !d.Repetido);
    }
}
