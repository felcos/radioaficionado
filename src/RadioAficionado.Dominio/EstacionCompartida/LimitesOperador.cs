using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Estaciones;

/// <summary>Franja horaria semanal en la que se permite operar (en la zona horaria de la estacion).</summary>
/// <param name="Dias">Dias de la semana en que aplica (vacio = todos).</param>
/// <param name="Desde">Hora de inicio (inclusive).</param>
/// <param name="Hasta">Hora de fin (exclusive). Si es menor que <paramref name="Desde"/> la franja cruza la medianoche.</param>
public sealed record FranjaHoraria(IReadOnlyList<DayOfWeek> Dias, TimeOnly Desde, TimeOnly Hasta)
{
    /// <summary>True si la hora local cae dentro de la franja.</summary>
    /// <param name="local">Hora local de la estacion.</param>
    /// <returns>True si esta dentro.</returns>
    public bool Contiene(DateTime local)
    {
        TimeOnly hora = TimeOnly.FromDateTime(local);
        bool todosLosDias = Dias.Count == 0;
        if (Desde <= Hasta)
        {
            return (todosLosDias || Dias.Contains(local.DayOfWeek)) && hora >= Desde && hora < Hasta;
        }

        // Cruza la medianoche: la parte posterior a Desde es del dia, la anterior a Hasta es del dia siguiente.
        DayOfWeek ayer = local.AddDays(-1).DayOfWeek;
        return (hora >= Desde && (todosLosDias || Dias.Contains(local.DayOfWeek)))
            || (hora < Hasta && (todosLosDias || Dias.Contains(ayer)));
    }
}

/// <summary>Cuotas de un miembro. El valor 0 significa "sin limite".</summary>
/// <param name="TransmisionMinutosDia">Minutos de transmision por dia.</param>
/// <param name="TransmisionMinutosSemana">Minutos de transmision por semana.</param>
/// <param name="TransmisionMinutosMes">Minutos de transmision por mes.</param>
/// <param name="ConexionMinutosDia">Minutos conectado por dia.</param>
/// <param name="ConexionMinutosSemana">Minutos conectado por semana.</param>
/// <param name="ConexionMinutosMes">Minutos conectado por mes.</param>
/// <param name="SesionesDia">Sesiones por dia.</param>
public sealed record CuotasOperador(
    int TransmisionMinutosDia = 0,
    int TransmisionMinutosSemana = 0,
    int TransmisionMinutosMes = 0,
    int ConexionMinutosDia = 0,
    int ConexionMinutosSemana = 0,
    int ConexionMinutosMes = 0,
    int SesionesDia = 0)
{
    /// <summary>Sin ninguna cuota.</summary>
    public static CuotasOperador SinLimite { get; } = new();
}

/// <summary>
/// Limites que fija el propietario a un miembro (bandas, modos, potencia, franjas y cuotas). Las listas vacias significan "sin restriccion
/// propia" (siguen aplicando los privilegios de la licencia y los de la estacion).
/// </summary>
/// <param name="Bandas">Bandas permitidas (vacio = las que permita la licencia).</param>
/// <param name="Modos">Modos permitidos (vacio = los que permita la licencia).</param>
/// <param name="PotenciaMaximaVatios">Potencia maxima (null = la de la licencia).</param>
/// <param name="LimitarPotencia">True para recortar la potencia al maximo; false para rechazar la orden.</param>
/// <param name="Franjas">Franjas horarias permitidas (vacio = siempre).</param>
/// <param name="Cuotas">Cuotas.</param>
/// <param name="IndicativoPropio">True para transmitir con el indicativo del invitado (desactivado por defecto: se usa el de la estacion).</param>
public sealed record LimitesOperador(
    IReadOnlyList<BandaRadio> Bandas,
    IReadOnlyList<ModoOperacion> Modos,
    double? PotenciaMaximaVatios,
    bool LimitarPotencia,
    IReadOnlyList<FranjaHoraria> Franjas,
    CuotasOperador Cuotas,
    bool IndicativoPropio = false)
{
    /// <summary>Limites vacios: no anaden restriccion propia.</summary>
    public static LimitesOperador SinRestricciones { get; } = new([], [], null, false, [], CuotasOperador.SinLimite);

    /// <summary>Limites de partida para un invitado: potencia 50 W (valor de partida no verificado) y cuota diaria de 60 minutos.</summary>
    public static LimitesOperador PorDefectoInvitado { get; } = new([], [], 50, true, [], new CuotasOperador(TransmisionMinutosDia: 60, SesionesDia: 10));

    /// <summary>Limites que no permiten operar nunca (franja vacia): se usan cuando los datos guardados estan danados.</summary>
    public static LimitesOperador Bloqueados { get; } = new([], [], null, false, [new FranjaHoraria([], TimeOnly.MinValue, TimeOnly.MinValue)], CuotasOperador.SinLimite);
}

/// <summary>Serializacion de los limites a JSON (columna <c>jsonb</c>) con valores estables.</summary>
public static class SerializadorLimites
{
    private static readonly JsonSerializerOptions _opciones = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(), new ConvertidorTimeOnly() },
        WriteIndented = false
    };

    /// <summary>Convierte los limites a JSON.</summary>
    /// <param name="limites">Limites.</param>
    /// <returns>JSON.</returns>
    public static string Serializar(LimitesOperador limites)
    {
        ArgumentNullException.ThrowIfNull(limites);
        return JsonSerializer.Serialize(limites, _opciones);
    }

    /// <summary>Lee los limites de un JSON. Un JSON vacio es "sin restricciones propias"; uno danado es "bloqueados": nunca abre mas de lo previsto.</summary>
    /// <param name="json">JSON.</param>
    /// <returns>Limites.</returns>
    public static LimitesOperador Deserializar(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return LimitesOperador.SinRestricciones;
        }

        try
        {
            return JsonSerializer.Deserialize<LimitesOperador>(json, _opciones) ?? LimitesOperador.SinRestricciones;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return LimitesOperador.Bloqueados;
        }
    }

    private sealed class ConvertidorTimeOnly : JsonConverter<TimeOnly>
    {
        public override TimeOnly Read(ref Utf8JsonReader reader, Type tipo, JsonSerializerOptions opciones)
            => TimeOnly.ParseExact(reader.GetString() ?? "00:00", "HH:mm", CultureInfo.InvariantCulture);

        public override void Write(Utf8JsonWriter writer, TimeOnly valor, JsonSerializerOptions opciones)
            => writer.WriteStringValue(valor.ToString("HH:mm", CultureInfo.InvariantCulture));
    }
}
