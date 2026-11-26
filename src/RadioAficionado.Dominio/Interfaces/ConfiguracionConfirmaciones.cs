namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Ajustes comunes del envío y el cruce de confirmaciones. Todos tienen un valor por defecto sensato.
/// </summary>
public sealed class ConfiguracionConfirmaciones
{
    /// <summary>Tolerancia horaria del cruce, en minutos (±).</summary>
    public int ToleranciaCruceMinutos { get; set; } = 30;

    /// <summary>Margen en minutos para considerar duplicados dos contactos con mismo indicativo, banda y modo.</summary>
    public int ToleranciaDuplicadosMinutos { get; set; } = 10;

    /// <summary>Contactos por lote de envío; el estado se guarda tras cada lote.</summary>
    public int TamanoLote { get; set; } = 500;

    /// <summary>Intentos máximos por lote ante fallos transitorios.</summary>
    public int MaximoIntentos { get; set; } = 3;

    /// <summary>Espera base antes del primer reintento, en segundos (se duplica en cada intento).</summary>
    public double EsperaBaseSegundos { get; set; } = 2;

    /// <summary>Tope de la espera entre reintentos, en segundos.</summary>
    public double EsperaMaximaSegundos { get; set; } = 60;

    /// <summary>Fallos seguidos que pausan los envíos (disyuntor).</summary>
    public int FallosSeguidosParaPausar { get; set; } = 5;

    /// <summary>Duración de la pausa del disyuntor, en minutos.</summary>
    public int PausaMinutos { get; set; } = 15;
}
