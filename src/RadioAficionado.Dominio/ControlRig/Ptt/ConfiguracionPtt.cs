using System.Text.Json.Serialization;

namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Ajustes de PTT de un perfil que van mas alla del metodo (<see cref="PerfilRadio.MetodoPtt"/>): dispositivo, pin, polaridad,
/// retardo previo, cola, limite de tiempo y vigilancia.
/// </summary>
/// <remarks>
/// <para>Se incrusta en <see cref="PerfilRadio.Ptt"/>. Los campos planos anteriores (<c>MetodoPtt</c> y <c>PuertoPtt</c>) se conservan por
/// compatibilidad hacia atras con los perfiles ya guardados; un perfil sin este bloque se lee con los valores por defecto.</para>
/// <para>Nunca contiene credenciales. <see cref="Dispositivo"/> es una ruta local y se retira al exportar el perfil.</para>
/// </remarks>
public sealed record ConfiguracionPtt
{
    /// <summary>Limite maximo absoluto de transmision continua, en segundos (no se puede aumentar).</summary>
    public const int LimiteMaximoSegundos = 180;

    /// <summary>Limite minimo configurable, en segundos.</summary>
    public const int LimiteMinimoSegundos = 10;

    /// <summary>Retardo previo y cola maximos, en milisegundos.</summary>
    public const int TiempoMaximoMs = 2000;

    /// <summary>Numero maximo de salida de las tarjetas con chip de la familia CM108 (CM109 y CM119 llegan a 8).</summary>
    public const int PinTarjetaMaximo = 8;

    /// <summary>Version del esquema del bloque (para migrar formatos futuros).</summary>
    public int VersionEsquema { get; init; } = 1;

    /// <summary>Ruta del dispositivo HID de la tarjeta (<see cref="MetodoPttPerfil.TarjetaCm108"/>); vacio usa el primero compatible.</summary>
    public string? Dispositivo { get; init; }

    /// <summary>Numero de salida digital de la tarjeta, de 1 a 8 (la mayoria de interfaces usan la 3).</summary>
    public int PinTarjeta { get; init; } = 3;

    /// <summary>Chip GPIO de la placa (<see cref="MetodoPttPerfil.PinGpio"/>), por ejemplo <c>gpiochip0</c>.</summary>
    public string? ChipGpio { get; init; }

    /// <summary>Numero de linea del chip GPIO (de 0 a 511).</summary>
    public int LineaGpio { get; init; }

    /// <summary>True para invertir la polaridad: la linea en reposo adopta el nivel contrario y el PTT activo el opuesto.</summary>
    public bool PolaridadInvertida { get; init; }

    /// <summary>Tiempo en ms entre activar el PTT y dar por transmitiendo (el audio no empieza antes). De 0 a 2000.</summary>
    public int RetardoPrevioMs { get; init; }

    /// <summary>Tiempo en ms entre acabar el audio y soltar el PTT. De 0 a 2000.</summary>
    public int ColaMs { get; init; }

    /// <summary>Limite de transmision continua en segundos (de 10 a 180).</summary>
    public int LimiteSegundos { get; init; } = LimiteMaximoSegundos;

    /// <summary>
    /// True para contrastar el estado de PTT con el que informa la radio y forzar la liberacion si discrepan (apagado por defecto: con
    /// un microfono de mano o un pedal conectado a la radio daria falsos positivos).
    /// </summary>
    public bool DeteccionPttPegado { get; init; }

    /// <summary>Valores por defecto.</summary>
    public static ConfiguracionPtt PorDefecto { get; } = new();

    /// <summary>Limite de transmision como intervalo, acotado al rango permitido.</summary>
    [JsonIgnore]
    public TimeSpan Limite => TimeSpan.FromSeconds(Math.Clamp(LimiteSegundos, LimiteMinimoSegundos, LimiteMaximoSegundos));

    /// <summary>Retardo previo como intervalo, acotado.</summary>
    [JsonIgnore]
    public TimeSpan RetardoPrevio => TimeSpan.FromMilliseconds(Math.Clamp(RetardoPrevioMs, 0, TiempoMaximoMs));

    /// <summary>Cola como intervalo, acotada.</summary>
    [JsonIgnore]
    public TimeSpan Cola => TimeSpan.FromMilliseconds(Math.Clamp(ColaMs, 0, TiempoMaximoMs));
}
