using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Aplicacion.Satelites;

/// <summary>Alerta de un paso proximo.</summary>
/// <param name="Paso">Paso que se avisa.</param>
/// <param name="MinutosRestantes">Minutos que faltan para el inicio.</param>
public sealed record AlertaPaso(PasoSatelite Paso, double MinutosRestantes);

/// <summary>
/// Posicion del sol para decidir si un paso es de dia (aproximacion NOAA, error menor de 0,5 grados).
/// </summary>
public static class PosicionSolar
{
    /// <summary>
    /// Elevacion del sol sobre el horizonte.
    /// </summary>
    /// <param name="momentoUtc">Instante UTC.</param>
    /// <param name="observador">Ubicacion del observador.</param>
    /// <returns>Elevacion en grados (negativa de noche).</returns>
    public static double Elevacion(DateTime momentoUtc, Coordenadas observador)
    {
        DateTime utc = momentoUtc.Kind == DateTimeKind.Local ? momentoUtc.ToUniversalTime() : DateTime.SpecifyKind(momentoUtc, DateTimeKind.Utc);
        double dia = utc.DayOfYear;
        double horas = utc.Hour + utc.Minute / 60.0 + utc.Second / 3600.0;
        double gamma = 2.0 * Math.PI / 365.0 * (dia - 1.0 + (horas - 12.0) / 24.0);
        double ecuacionTiempo = 229.18 * (0.000075 + 0.001868 * Math.Cos(gamma) - 0.032077 * Math.Sin(gamma)
            - 0.014615 * Math.Cos(2.0 * gamma) - 0.040849 * Math.Sin(2.0 * gamma));
        double declinacion = 0.006918 - 0.399912 * Math.Cos(gamma) + 0.070257 * Math.Sin(gamma)
            - 0.006758 * Math.Cos(2.0 * gamma) + 0.000907 * Math.Sin(2.0 * gamma)
            - 0.002697 * Math.Cos(3.0 * gamma) + 0.00148 * Math.Sin(3.0 * gamma);
        double minutosVerdaderos = horas * 60.0 + ecuacionTiempo + 4.0 * observador.Longitud;
        double anguloHorario = (minutosVerdaderos / 4.0 - 180.0) * Math.PI / 180.0;
        double lat = observador.Latitud * Math.PI / 180.0;
        double seno = Math.Sin(lat) * Math.Sin(declinacion) + Math.Cos(lat) * Math.Cos(declinacion) * Math.Cos(anguloHorario);
        return Math.Asin(Math.Clamp(seno, -1.0, 1.0)) * 180.0 / Math.PI;
    }
}

/// <summary>
/// Filtros de pasos por satelite favorito: elevacion minima, solo de dia y solo de alta elevacion.
/// </summary>
public static class FiltroPasos
{
    /// <summary>
    /// Indica si un paso cumple los filtros de un favorito.
    /// </summary>
    /// <param name="paso">Paso a evaluar.</param>
    /// <param name="favorito">Filtros.</param>
    /// <param name="observador">Ubicacion del observador (para el criterio de dia).</param>
    /// <returns>True si el paso cumple todos los filtros.</returns>
    public static bool Cumple(PasoSatelite paso, FavoritoSatelite favorito, Coordenadas observador)
    {
        ArgumentNullException.ThrowIfNull(paso);
        ArgumentNullException.ThrowIfNull(favorito);
        if (paso.ElevacionMaxima < favorito.ElevacionMinima)
        {
            return false;
        }

        if (favorito.SoloAltaElevacion && !paso.EsAltaElevacion)
        {
            return false;
        }

        if (favorito.SoloDia)
        {
            DateTime medio = paso.Aos + (paso.Los - paso.Aos) / 2.0;
            if (PosicionSolar.Elevacion(medio, observador) <= 0.0)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Filtro por franja horaria (hora UTC del inicio del paso).</summary>
public static class FiltroFranjaHoraria
{
    /// <summary>
    /// Indica si el inicio del paso cae dentro de la franja [desde, hasta) en horas UTC; admite franjas que cruzan la medianoche
    /// (por ejemplo de 22 a 6). Si desde y hasta son iguales no se filtra.
    /// </summary>
    /// <param name="paso">Paso a evaluar.</param>
    /// <param name="horaDesdeUtc">Hora de inicio de la franja (0 a 23).</param>
    /// <param name="horaHastaUtc">Hora de fin de la franja (0 a 24).</param>
    /// <returns>True si el paso cumple la franja.</returns>
    public static bool Cumple(PasoSatelite paso, int horaDesdeUtc, int horaHastaUtc)
    {
        ArgumentNullException.ThrowIfNull(paso);
        if (horaDesdeUtc == horaHastaUtc)
        {
            return true;
        }

        int hora = paso.Aos.ToUniversalTime().Hour;
        return horaDesdeUtc < horaHastaUtc
            ? hora >= horaDesdeUtc && hora < horaHastaUtc
            : hora >= horaDesdeUtc || hora < horaHastaUtc;
    }
}

/// <summary>
/// Decide que pasos hay que avisar ahora segun los favoritos y la antelacion configurada. Pura: no usa reloj ni red.
/// </summary>
public static class EvaluadorAlertasPasos
{
    /// <summary>
    /// Devuelve las alertas que toca emitir ahora (una sola vez por paso).
    /// </summary>
    /// <param name="pasos">Pasos futuros de los satelites favoritos (ya filtrados o no).</param>
    /// <param name="ahoraUtc">Instante actual UTC.</param>
    /// <param name="configuracion">Ajustes (alertas activadas, antelacion, favoritos).</param>
    /// <param name="observador">Ubicacion del observador.</param>
    /// <param name="yaAvisados">Pasos ya avisados (norad y AOS); se actualiza con las alertas devueltas.</param>
    /// <returns>Alertas debidas.</returns>
    public static IReadOnlyList<AlertaPaso> Evaluar(
        IEnumerable<PasoSatelite> pasos,
        DateTime ahoraUtc,
        ConfiguracionSeguimiento configuracion,
        Coordenadas observador,
        ISet<(int Norad, DateTime Aos)> yaAvisados)
    {
        ArgumentNullException.ThrowIfNull(pasos);
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(yaAvisados);

        List<AlertaPaso> alertas = new();
        if (!configuracion.AlertasActivadas)
        {
            return alertas;
        }

        TimeSpan antelacion = TimeSpan.FromMinutes(configuracion.AntelacionAlertaMinutos);
        foreach (PasoSatelite paso in pasos.OrderBy(p => p.Aos))
        {
            TimeSpan falta = paso.Aos - ahoraUtc;
            if (falta > antelacion || paso.Los <= ahoraUtc)
            {
                continue;
            }

            FavoritoSatelite? favorito = configuracion.Favoritos.FirstOrDefault(f => f.NumeroNorad == paso.Satelite.NumeroNorad);
            if (favorito is null || !FiltroPasos.Cumple(paso, favorito, observador))
            {
                continue;
            }

            if (yaAvisados.Add((paso.Satelite.NumeroNorad, paso.Aos)))
            {
                alertas.Add(new AlertaPaso(paso, Math.Max(0.0, falta.TotalMinutes)));
            }
        }

        return alertas;
    }
}

/// <summary>Puntos de la rosa de los vientos como texto independiente del idioma (N, NE, E...).</summary>
public static class RosaDeVientos
{
    private static readonly string[] _puntos = { "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW" };

    /// <summary>
    /// Convierte un azimut en el punto cardinal de 16 vientos.
    /// </summary>
    /// <param name="azimut">Azimut en grados.</param>
    /// <returns>Texto cardinal (N, NNE, NE...).</returns>
    public static string Texto(double azimut)
    {
        double normalizado = ((azimut % 360.0) + 360.0) % 360.0;
        int indice = (int)Math.Round(normalizado / 22.5) % 16;
        return _puntos[indice];
    }
}

/// <summary>
/// Genera un calendario iCalendar (.ics) con los pasos de satelites.
/// </summary>
public static class GeneradorCalendarioIcs
{
    /// <summary>
    /// Genera el contenido del calendario.
    /// </summary>
    /// <param name="pasos">Pasos a exportar.</param>
    /// <param name="ahoraUtc">Instante de generacion (marca DTSTAMP).</param>
    /// <returns>Texto .ics con saltos de linea CRLF.</returns>
    public static string Generar(IEnumerable<PasoSatelite> pasos, DateTime ahoraUtc)
    {
        ArgumentNullException.ThrowIfNull(pasos);
        StringBuilder sb = new();
        sb.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//RadioAficionado//Satelites//ES\r\nCALSCALE:GREGORIAN\r\n");
        foreach (PasoSatelite paso in pasos)
        {
            string direccion = RosaDeVientos.Texto(paso.AzimutAos) + " > " + RosaDeVientos.Texto(paso.AzimutLos);
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append("UID:").Append(paso.Satelite.NumeroNorad.ToString(CultureInfo.InvariantCulture)).Append('-')
                .Append(Formato(paso.Aos)).Append("@radioaficionado\r\n");
            sb.Append("DTSTAMP:").Append(Formato(ahoraUtc)).Append("\r\n");
            sb.Append("DTSTART:").Append(Formato(paso.Aos)).Append("\r\n");
            sb.Append("DTEND:").Append(Formato(paso.Los)).Append("\r\n");
            sb.Append("SUMMARY:").Append(Escapar(paso.Satelite.Nombre)).Append(" (")
                .Append(paso.ElevacionMaxima.ToString("F0", CultureInfo.InvariantCulture)).Append("°)\r\n");
            sb.Append("DESCRIPTION:").Append(Escapar(
                $"{paso.Satelite.Nombre} ({paso.Satelite.Indicativo}). AOS az {paso.AzimutAos:F0}, LOS az {paso.AzimutLos:F0}, "
                + $"max el {paso.ElevacionMaxima:F0}, dir {direccion}")).Append("\r\n");
            sb.Append("END:VEVENT\r\n");
        }

        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    private static string Formato(DateTime fecha)
    {
        return fecha.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
    }

    private static string Escapar(string texto)
    {
        return texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
    }
}

/// <summary>Ubicacion que el usuario decide incluir al exportar los ajustes.</summary>
/// <param name="Latitud">Latitud en grados.</param>
/// <param name="Longitud">Longitud en grados.</param>
public sealed record UbicacionExportada(double Latitud, double Longitud);

/// <summary>Archivo de exportacion de los ajustes de seguimiento y favoritos.</summary>
/// <param name="Version">Version del formato.</param>
/// <param name="Ajustes">Ajustes y favoritos.</param>
/// <param name="Ubicacion">Ubicacion de la estacion (solo si el usuario la incluye).</param>
public sealed record ArchivoAjustesSeguimiento(int Version, ConfiguracionSeguimiento Ajustes, UbicacionExportada? Ubicacion);

/// <summary>Resultado de importar ajustes.</summary>
/// <param name="Exito">Se importo.</param>
/// <param name="Ajustes">Ajustes importados y saneados.</param>
/// <param name="Ubicacion">Ubicacion incluida en el archivo, si la habia.</param>
/// <param name="Error">Codigo del error si fallo.</param>
public sealed record ResultadoImportacionAjustes(bool Exito, ConfiguracionSeguimiento? Ajustes, UbicacionExportada? Ubicacion, string? Error);

/// <summary>
/// Exporta e importa los ajustes de seguimiento. La ubicacion exacta solo viaja si el usuario la incluye; la confirmacion de zona
/// despejada y los limites confirmados del rotor NUNCA se importan: el equipo nuevo exige confirmarlos de nuevo.
/// </summary>
public static class PortabilidadAjustesSeguimiento
{
    /// <summary>Version actual del formato.</summary>
    public const int VersionFormato = 1;

    /// <summary>Tamano maximo aceptado al importar, en caracteres.</summary>
    public const int TamanoMaximo = 256 * 1024;

    private static readonly JsonSerializerOptions _opciones = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Serializa los ajustes.
    /// </summary>
    /// <param name="ajustes">Ajustes a exportar.</param>
    /// <param name="ubicacion">Ubicacion a incluir (null para no incluirla).</param>
    /// <returns>Texto JSON.</returns>
    public static string Exportar(ConfiguracionSeguimiento ajustes, UbicacionExportada? ubicacion)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        ConfiguracionSeguimiento copia = Clonar(ajustes);
        copia.ConfirmacionZonaDespejadaUtc = null;
        return JsonSerializer.Serialize(new ArchivoAjustesSeguimiento(VersionFormato, copia, ubicacion), _opciones);
    }

    /// <summary>
    /// Valida e importa un archivo de ajustes.
    /// </summary>
    /// <param name="json">Contenido del archivo.</param>
    /// <returns>Resultado con los ajustes saneados o el codigo de error.</returns>
    public static ResultadoImportacionAjustes Importar(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > TamanoMaximo)
        {
            return new ResultadoImportacionAjustes(false, null, null, "archivo_invalido");
        }

        ArchivoAjustesSeguimiento? archivo;
        try
        {
            archivo = JsonSerializer.Deserialize<ArchivoAjustesSeguimiento>(json, _opciones);
        }
        catch (JsonException)
        {
            return new ResultadoImportacionAjustes(false, null, null, "archivo_invalido");
        }

        if (archivo?.Ajustes is null || archivo.Version != VersionFormato)
        {
            return new ResultadoImportacionAjustes(false, null, null, "version_no_soportada");
        }

        ConfiguracionSeguimiento ajustes = archivo.Ajustes;
        ajustes.ConfirmacionZonaDespejadaUtc = null;
        ajustes.SeguimientoAutomatico = false;
        ajustes.Rotor ??= new PerfilRotor();
        ajustes.Rotor.Limites ??= new LimitesRotor();
        ajustes.Rotor.Limites.Configurado = false;
        ajustes.Favoritos ??= new List<FavoritoSatelite>();

        if (ajustes.Validar().Count > 0)
        {
            return new ResultadoImportacionAjustes(false, null, null, "valores_invalidos");
        }

        UbicacionExportada? ubicacion = archivo.Ubicacion;
        if (ubicacion is not null && (Math.Abs(ubicacion.Latitud) > 90.0 || Math.Abs(ubicacion.Longitud) > 180.0))
        {
            ubicacion = null;
        }

        return new ResultadoImportacionAjustes(true, ajustes, ubicacion, null);
    }

    private static ConfiguracionSeguimiento Clonar(ConfiguracionSeguimiento origen)
    {
        string json = JsonSerializer.Serialize(origen, _opciones);
        return JsonSerializer.Deserialize<ConfiguracionSeguimiento>(json, _opciones) ?? new ConfiguracionSeguimiento();
    }
}
