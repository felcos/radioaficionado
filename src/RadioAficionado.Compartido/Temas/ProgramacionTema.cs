using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Programacion del tema por hora local o por puesta de sol: de dia se usa un tema y de noche otro, y el cambio se hace
/// solo, sin recargar. La decision la toma siempre este tipo (el navegador solo pregunta "que tema toca ahora").
/// </summary>
/// <param name="Modo">"desactivada" (por defecto), "hora" (franja fija) o "sol" (salida y puesta de sol de la estacion).</param>
/// <param name="TemaDia">Tema de dia (id del catalogo o propio).</param>
/// <param name="TemaNoche">Tema de noche.</param>
/// <param name="InicioNoche">Modo hora: hora local a la que empieza la noche (HH:mm).</param>
/// <param name="FinNoche">Modo hora: hora local a la que acaba la noche (HH:mm).</param>
/// <param name="DesplazamientoMinutos">Modo sol: minutos que se adelanta (negativo) o retrasa (positivo) el cambio respecto de la salida y la puesta.</param>
public sealed record ProgramacionTema(
    string Modo = ProgramacionTema.ModoDesactivada,
    string TemaDia = CatalogoTemas.IdPorDefecto,
    string TemaNoche = CatalogoTemas.IdOscuro,
    string InicioNoche = "20:00",
    string FinNoche = "07:00",
    int DesplazamientoMinutos = 0)
{
    /// <summary>Sin programacion (valor por defecto).</summary>
    public const string ModoDesactivada = "desactivada";

    /// <summary>Franja horaria fija en hora local.</summary>
    public const string ModoHora = "hora";

    /// <summary>Segun la salida y la puesta de sol de la estacion.</summary>
    public const string ModoSol = "sol";

    /// <summary>Desplazamiento maximo permitido en minutos (valor absoluto).</summary>
    public const int DesplazamientoMaximo = 180;

    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    /// <summary>Si la programacion esta activa.</summary>
    [JsonIgnore]
    public bool Activa => Modo is ModoHora or ModoSol;

    /// <summary>
    /// Valida todos los campos.
    /// </summary>
    /// <returns>Lista de errores "campo: motivo"; vacia si es valida.</returns>
    public IReadOnlyList<string> Validar()
    {
        List<string> errores = new();
        if (Modo is not (ModoDesactivada or ModoHora or ModoSol))
        {
            errores.Add("modo: debe ser 'desactivada', 'hora' o 'sol'");
        }

        if (!CatalogoTemas.EsTemaConcreto(TemaDia))
        {
            errores.Add("temaDia: tema desconocido");
        }

        if (!CatalogoTemas.EsTemaConcreto(TemaNoche))
        {
            errores.Add("temaNoche: tema desconocido");
        }

        if (!TryHora(InicioNoche, out _))
        {
            errores.Add("inicioNoche: debe ser HH:mm");
        }

        if (!TryHora(FinNoche, out _))
        {
            errores.Add("finNoche: debe ser HH:mm");
        }

        if (Math.Abs(DesplazamientoMinutos) > DesplazamientoMaximo)
        {
            errores.Add($"desplazamientoMinutos: debe estar entre -{DesplazamientoMaximo} y {DesplazamientoMaximo}");
        }

        return errores;
    }

    /// <summary>
    /// Decide que tema toca en un instante.
    /// </summary>
    /// <param name="ahora">Instante a evaluar.</param>
    /// <param name="zona">Zona horaria local de la estacion.</param>
    /// <param name="latitud">Latitud de la estacion (modo sol), o null si se desconoce.</param>
    /// <param name="longitud">Longitud de la estacion (modo sol), o null si se desconoce.</param>
    /// <returns>Id del tema que toca, o null si la programacion esta desactivada. Si falta la posicion en modo sol se usa la franja horaria.</returns>
    public string? TemaEn(DateTimeOffset ahora, TimeZoneInfo zona, double? latitud, double? longitud)
    {
        ArgumentNullException.ThrowIfNull(zona);
        if (!Activa)
        {
            return null;
        }

        DateTime local = TimeZoneInfo.ConvertTime(ahora, zona).DateTime;
        if (Modo == ModoSol && latitud.HasValue && longitud.HasValue)
        {
            DateOnly fecha = DateOnly.FromDateTime(ahora.UtcDateTime);
            (DateTime? salida, DateTime? puesta) = CalculadorSolar.Calcular(fecha, latitud.Value, longitud.Value);
            if (salida.HasValue && puesta.HasValue)
            {
                DateTime instante = ahora.UtcDateTime;
                DateTime inicioDia = salida.Value.AddMinutes(DesplazamientoMinutos);
                DateTime finDia = puesta.Value.AddMinutes(DesplazamientoMinutos);
                bool esDeDia = inicioDia <= finDia
                    ? instante >= inicioDia && instante < finDia
                    : instante >= inicioDia || instante < finDia;
                return esDeDia ? TemaDia : TemaNoche;
            }
        }

        TryHora(InicioNoche, out TimeSpan inicio);
        TryHora(FinNoche, out TimeSpan fin);
        TimeSpan hora = local.TimeOfDay;
        bool esNoche = inicio <= fin ? hora >= inicio && hora < fin : hora >= inicio || hora < fin;
        return esNoche ? TemaNoche : TemaDia;
    }

    /// <summary>
    /// Lee una programacion desde JSON de forma tolerante: un contenido ilegible o invalido da la programacion desactivada.
    /// </summary>
    /// <param name="json">Contenido guardado.</param>
    /// <returns>Programacion valida (nunca null).</returns>
    public static ProgramacionTema Leer(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 8192)
        {
            return new ProgramacionTema();
        }

        try
        {
            ProgramacionTema? leida = JsonSerializer.Deserialize<ProgramacionTema>(json, _json);
            return leida is not null && leida.Validar().Count == 0 ? leida : new ProgramacionTema();
        }
        catch (JsonException)
        {
            return new ProgramacionTema();
        }
    }

    /// <summary>
    /// Serializa la programacion.
    /// </summary>
    /// <returns>Texto JSON.</returns>
    public string Escribir() => JsonSerializer.Serialize(this, _json);

    private static bool TryHora(string? texto, out TimeSpan hora)
    {
        return TimeSpan.TryParseExact(texto, @"hh\:mm", CultureInfo.InvariantCulture, out hora) && hora < TimeSpan.FromDays(1);
    }
}
