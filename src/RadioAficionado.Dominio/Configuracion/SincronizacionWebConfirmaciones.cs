namespace RadioAficionado.Dominio.Configuracion;

/// <summary>
/// Ajustes de la sincronización opcional del estado de confirmaciones con la Web (Fase 7 del PRP). Desactivada por defecto.
/// La clave de API NO está aquí: es la del relay y vive cifrada en el almacén de credenciales.
/// </summary>
public sealed class SincronizacionWebConfirmaciones
{
    /// <summary>Máximo de registros por petición.</summary>
    public const int TamanoMaximoLote = 200;

    /// <summary>Intervalo mínimo entre sincronizaciones automáticas, en minutos.</summary>
    public const int IntervaloMinimoMinutos = 5;

    /// <summary>Si es true, el estado se envía a la Web (por defecto false: nada sale del equipo).</summary>
    public bool Activada { get; set; }

    /// <summary>Dirección base de la Web (por ejemplo https://ham.felcos.es). Debe ser HTTPS salvo localhost.</summary>
    public string UrlServidor { get; set; } = string.Empty;

    /// <summary>Minutos entre sincronizaciones automáticas (mínimo 5).</summary>
    public int IntervaloMinutos { get; set; } = 30;
}
