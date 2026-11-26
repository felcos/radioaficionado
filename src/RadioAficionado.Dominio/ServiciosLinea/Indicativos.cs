namespace RadioAficionado.Dominio.ServiciosLinea;

/// <summary>Datos de un corresponsal. Solo lo necesario: la direccion postal y el correo solo se conservan con activacion expresa.</summary>
/// <param name="Indicativo">Indicativo consultado.</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="Localidad">Localidad.</param>
/// <param name="Pais">Pais.</param>
/// <param name="Cuadricula">Cuadricula Maidenhead.</param>
/// <param name="ZonaCq">Zona CQ.</param>
/// <param name="ZonaItu">Zona ITU.</param>
/// <param name="Isla">Referencia IOTA.</param>
/// <param name="Estado">Estado o provincia.</param>
/// <param name="GestorQsl">Gestor de QSL.</param>
/// <param name="Continente">Continente.</param>
/// <param name="Fuente">Nombre visible de la fuente (atribucion).</param>
/// <param name="ObtenidoEn">Fecha de obtencion.</param>
/// <param name="Aproximado">true si salen del prefijo y no de un servicio.</param>
/// <param name="Direccion">Direccion postal (descartada salvo activacion expresa).</param>
/// <param name="Correo">Correo (descartado salvo activacion expresa).</param>
public sealed record DatosIndicativo(
    string Indicativo,
    string? Nombre,
    string? Localidad,
    string? Pais,
    string? Cuadricula,
    int? ZonaCq,
    int? ZonaItu,
    string? Isla,
    string? Estado,
    string? GestorQsl,
    string? Continente,
    string Fuente,
    DateTimeOffset ObtenidoEn,
    bool Aproximado = false,
    string? Direccion = null,
    string? Correo = null)
{
    /// <summary>Devuelve una copia sin direccion postal ni correo.</summary>
    /// <returns>Datos minimos.</returns>
    public DatosIndicativo SinDatosPrivados() => this with { Direccion = null, Correo = null };

    /// <summary>Indica si hay algun dato util distinto del indicativo.</summary>
    /// <returns>true si trae algo.</returns>
    public bool TieneContenido() => !string.IsNullOrWhiteSpace(Nombre) || !string.IsNullOrWhiteSpace(Localidad) || !string.IsNullOrWhiteSpace(Pais)
        || !string.IsNullOrWhiteSpace(Cuadricula) || ZonaCq is not null || ZonaItu is not null || !string.IsNullOrWhiteSpace(Isla);
}

/// <summary>Estado de una consulta de indicativo.</summary>
public enum EstadoConsultaIndicativo
{
    /// <summary>Datos de un servicio (o de la cache de un servicio).</summary>
    Encontrado,

    /// <summary>Solo datos deducidos del prefijo.</summary>
    Aproximado,

    /// <summary>Ni servicios ni prefijo conocen el indicativo.</summary>
    NoEncontrado,

    /// <summary>Indicativo o parametros invalidos.</summary>
    Invalido
}

/// <summary>Motivo por el que una consulta no pudo usar un servicio.</summary>
public enum MotivoDegradacion
{
    /// <summary>Ninguno.</summary>
    Ninguno,

    /// <summary>Ningun servicio configurado y activado.</summary>
    SinServicios,

    /// <summary>Modo sin conexion, demo o servicios caidos.</summary>
    SinConexion,

    /// <summary>Tope diario o ritmo superado.</summary>
    LimiteAlcanzado,

    /// <summary>El servicio rechazo las credenciales.</summary>
    CredencialesRechazadas,

    /// <summary>Formato de respuesta no reconocido.</summary>
    FormatoNoReconocido,

    /// <summary>Los servicios respondieron que no existe.</summary>
    NoEncontradoEnServicios
}

/// <summary>Resultado de la cadena de consulta de indicativos.</summary>
/// <param name="Estado">Estado.</param>
/// <param name="Datos">Datos (nulos si no hay ni prefijo).</param>
/// <param name="FuenteUsada">Fuente que respondio (QRZ.com, HamQTH, Prefijo o Cache + fuente).</param>
/// <param name="DeCache">true si salio de la cache sin peticion externa.</param>
/// <param name="Motivo">Motivo de degradacion.</param>
/// <param name="Avisos">Avisos para el usuario (claves estables).</param>
/// <param name="ReinicioEn">Hora de reinicio del tope diario si aplica.</param>
/// <param name="IndicativoConsultado">Indicativo realmente consultado (base si lleva sufijo).</param>
public sealed record ResultadoConsultaIndicativo(
    EstadoConsultaIndicativo Estado,
    DatosIndicativo? Datos,
    string FuenteUsada,
    bool DeCache,
    MotivoDegradacion Motivo,
    IReadOnlyList<string> Avisos,
    DateTimeOffset? ReinicioEn,
    string IndicativoConsultado);

/// <summary>Fuente concreta de datos de indicativo (QRZ o HamQTH).</summary>
public interface IFuenteIndicativos
{
    /// <summary>Fuente que representa.</summary>
    FuenteServicioLinea Fuente { get; }

    /// <summary>Consulta un indicativo (inicia o renueva la sesion si hace falta; falla de forma controlada).</summary>
    /// <param name="indicativo">Indicativo base en mayusculas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Respuesta.</returns>
    Task<RespuestaFuente<DatosIndicativo>> ConsultarAsync(string indicativo, CancellationToken ct = default);

    /// <summary>Comprueba las credenciales iniciando sesion (boton Probar).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Respuesta sin datos con el resultado.</returns>
    Task<RespuestaFuente<string>> ProbarAsync(CancellationToken ct = default);
}

/// <summary>Consulta de indicativos con cadena, cache y limites.</summary>
public interface IConsultaIndicativos
{
    /// <summary>Consulta los datos de un indicativo.</summary>
    /// <param name="indicativo">Indicativo escrito por el usuario.</param>
    /// <param name="ignorarCache">true para forzar la consulta externa.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoConsultaIndicativo> ConsultarAsync(string indicativo, bool ignorarCache = false, CancellationToken ct = default);
}

/// <summary>Entrada de la cache de indicativos.</summary>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Fuente">Fuente (QRZ o HamQTH).</param>
/// <param name="Datos">Datos (nulos si es negativa).</param>
/// <param name="EsNegativo">true si el servicio dijo que no existe.</param>
/// <param name="ObtenidoEn">Cuando se obtuvo.</param>
/// <param name="CaducaEn">Cuando caduca.</param>
public sealed record EntradaCacheIndicativo(string Indicativo, FuenteServicioLinea Fuente, DatosIndicativo? Datos, bool EsNegativo, DateTimeOffset ObtenidoEn, DateTimeOffset CaducaEn);

/// <summary>Cache desechable de indicativos (nunca viaja a la Web).</summary>
public interface ICacheIndicativos
{
    /// <summary>Obtiene una entrada (aunque haya caducado: la caducidad la decide el llamante).</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entrada o nulo.</returns>
    Task<EntradaCacheIndicativo?> ObtenerAsync(string indicativo, FuenteServicioLinea fuente, CancellationToken ct = default);

    /// <summary>Guarda o reemplaza una entrada.</summary>
    /// <param name="entrada">Entrada.</param>
    /// <param name="ct">Cancelacion.</param>
    Task GuardarAsync(EntradaCacheIndicativo entrada, CancellationToken ct = default);

    /// <summary>Borra todo lo procedente de una fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas borradas.</returns>
    Task<int> BorrarPorFuenteAsync(FuenteServicioLinea fuente, CancellationToken ct = default);

    /// <summary>Borra todos los datos de un corresponsal.</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas borradas.</returns>
    Task<int> BorrarIndicativoAsync(string indicativo, CancellationToken ct = default);

    /// <summary>Vacia la cache.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas borradas.</returns>
    Task<int> VaciarAsync(CancellationToken ct = default);

    /// <summary>Lista las entradas vigentes de datos (para el paquete sin conexion).</summary>
    /// <param name="ahora">Hora actual.</param>
    /// <param name="maximo">Maximo de entradas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas.</returns>
    Task<IReadOnlyList<EntradaCacheIndicativo>> ListarVigentesAsync(DateTimeOffset ahora, int maximo, CancellationToken ct = default);
}

/// <summary>Una consulta del historial.</summary>
/// <param name="Indicativo">Indicativo consultado.</param>
/// <param name="Fuente">Fuente usada.</param>
/// <param name="Fecha">Fecha.</param>
public sealed record ConsultaHistorial(string Indicativo, string Fuente, DateTimeOffset Fecha);
