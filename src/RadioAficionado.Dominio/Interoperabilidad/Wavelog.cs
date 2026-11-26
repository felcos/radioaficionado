namespace RadioAficionado.Dominio.Interoperabilidad;

/// <summary>Resultado de una llamada a la API de Wavelog o Cloudlog.</summary>
public enum TipoResultadoWavelog
{
    /// <summary>La instancia creo los contactos.</summary>
    Creado,

    /// <summary>La instancia ya tenia los contactos.</summary>
    Duplicado,

    /// <summary>La instancia rechazo los contactos (datos invalidos).</summary>
    Rechazado,

    /// <summary>La clave de API no es valida (no se envia nada mas).</summary>
    ClaveInvalida,

    /// <summary>La clave no tiene permiso de escritura.</summary>
    SinPermisos,

    /// <summary>No hay respuesta o error de red o del servidor: se reintenta.</summary>
    SinRespuesta,

    /// <summary>La instancia pide esperar (limite de peticiones).</summary>
    LimiteExcedido
}

/// <summary>Resultado de una subida o validacion a Wavelog.</summary>
/// <param name="Tipo">Clasificacion del resultado.</param>
/// <param name="Mensaje">Mensaje para el usuario (nunca contiene la clave).</param>
/// <param name="Aceptados">Contactos aceptados por la instancia.</param>
public sealed record ResultadoWavelog(TipoResultadoWavelog Tipo, string Mensaje, int Aceptados);

/// <summary>Cliente HTTP de la API de Wavelog o Cloudlog.</summary>
public interface IClienteWavelog
{
    /// <summary>Valida la clave con una subida de prueba (sin crear contactos).</summary>
    /// <param name="urlBase">Direccion base de la instancia.</param>
    /// <param name="clave">Clave de API.</param>
    /// <param name="perfilEstacion">Identificador del perfil de estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<ResultadoWavelog> ValidarAsync(string urlBase, string clave, string perfilEstacion, CancellationToken ct);

    /// <summary>Sube un texto ADIF con uno o varios contactos.</summary>
    /// <param name="urlBase">Direccion base de la instancia.</param>
    /// <param name="clave">Clave de API.</param>
    /// <param name="perfilEstacion">Identificador del perfil de estacion.</param>
    /// <param name="adif">Texto ADIF.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<ResultadoWavelog> SubirAsync(string urlBase, string clave, string perfilEstacion, string adif, CancellationToken ct);
}

/// <summary>Resumen de una tanda de subida.</summary>
/// <param name="Enviados">Contactos enviados.</param>
/// <param name="Duplicados">Contactos que la instancia ya tenia.</param>
/// <param name="Rechazados">Contactos rechazados.</param>
/// <param name="Pendientes">Contactos que siguen pendientes (reintento).</param>
/// <param name="Mensaje">Explicacion para el usuario.</param>
/// <param name="Detenido">La tanda se detuvo por clave invalida, sin configurar o circuito abierto.</param>
public sealed record ResumenEntrega(int Enviados, int Duplicados, int Rechazados, int Pendientes, string Mensaje, bool Detenido);

/// <summary>Estado de la integracion con Wavelog para el panel.</summary>
/// <param name="Configurado">Hay direccion y clave guardadas.</param>
/// <param name="Activo">La subida esta habilitada.</param>
/// <param name="ModoAutomatico">Modo automatico activo.</param>
/// <param name="Pendientes">Contactos pendientes.</param>
/// <param name="Enviados">Contactos enviados.</param>
/// <param name="Duplicados">Contactos duplicados.</param>
/// <param name="Rechazados">Contactos rechazados.</param>
/// <param name="EnCurso">Hay una subida en curso.</param>
/// <param name="Direccion">Direccion de la instancia con la ruta y los parametros recortados (sin clave).</param>
/// <param name="UltimoResumen">Resultado de la ultima subida, para mostrarlo en el panel.</param>
/// <param name="PausadoHasta">Si el circuito esta abierto por fallos seguidos, hasta cuando.</param>
public sealed record EstadoWavelog(
    bool Configurado,
    bool Activo,
    bool ModoAutomatico,
    int Pendientes,
    int Enviados,
    int Duplicados,
    int Rechazados,
    bool EnCurso,
    string Direccion,
    string? UltimoResumen = null,
    DateTimeOffset? PausadoHasta = null);

/// <summary>Orquesta la entrega de contactos a Wavelog con estado por contacto, reintentos y circuit breaker.</summary>
public interface IServicioEntregaWavelog
{
    /// <summary>Estado actual.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task<EstadoWavelog> ObtenerEstadoAsync(CancellationToken ct);

    /// <summary>Guarda la direccion y la clave (cifradas) en el almacen.</summary>
    /// <param name="urlBase">Direccion de la instancia (https recomendado).</param>
    /// <param name="clave">Clave de API; vacia para conservar la actual.</param>
    /// <param name="ct">Cancelacion.</param>
    Task GuardarCredencialesAsync(string urlBase, string? clave, CancellationToken ct);

    /// <summary>Elimina la direccion y la clave guardadas.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task EliminarCredencialesAsync(CancellationToken ct);

    /// <summary>Prueba la conexion y la clave sin crear contactos.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task<ResultadoWavelog> ProbarAsync(CancellationToken ct);

    /// <summary>Sube todos los contactos pendientes (nunca enviados, o con fallo transitorio).</summary>
    /// <param name="ct">Cancelacion.</param>
    Task<ResumenEntrega> SubirPendientesAsync(CancellationToken ct);

    /// <summary>Reenvia los contactos de un rango de fechas que no esten en estado enviado o duplicado (o todos si se fuerza).</summary>
    /// <param name="desde">Fecha inicial (UTC, inclusive).</param>
    /// <param name="hasta">Fecha final (UTC, inclusive).</param>
    /// <param name="forzar">Reenviar tambien los ya enviados o duplicados.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<ResumenEntrega> ReenviarRangoAsync(DateOnly desde, DateOnly hasta, bool forzar, CancellationToken ct);
}
