using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.ServiciosLinea;

/// <summary>Fuente externa del bloque de servicios en linea (cada una con su ritmo, tope, estado y circuito propios).</summary>
public enum FuenteServicioLinea
{
    /// <summary>QRZ.com, datos de indicativo (XML).</summary>
    Qrz,

    /// <summary>HamQTH, datos de indicativo.</summary>
    HamQth,

    /// <summary>Calendario de concursos (WA7BNM y fuente alternativa).</summary>
    Calendario,

    /// <summary>Spots de Parks on the Air.</summary>
    Pota,

    /// <summary>Spots de Summits on the Air.</summary>
    Sota,

    /// <summary>Alertas push al movil (a traves de la Web).</summary>
    Push,

    /// <summary>Webhook generico elegido por el usuario.</summary>
    Webhook
}

/// <summary>Resultado de una consulta a una fuente externa (sin excepciones: el cliente falla de forma controlada).</summary>
public enum ResultadoFuente
{
    /// <summary>Respuesta correcta con datos.</summary>
    Ok,

    /// <summary>Respuesta correcta pero el elemento no existe.</summary>
    NoEncontrado,

    /// <summary>El servicio rechazo las credenciales.</summary>
    CredencialesRechazadas,

    /// <summary>Sin conexion, agotado el tiempo o error del servidor.</summary>
    SinRespuesta,

    /// <summary>La respuesta no tiene el formato esperado: se deja de insistir hasta nuevo arranque o prueba manual.</summary>
    FormatoNoReconocido,

    /// <summary>El servicio avisa de limite o saturacion (ver espera sugerida).</summary>
    Limitado,

    /// <summary>La fuente no esta configurada o activada: no se hizo ninguna peticion.</summary>
    NoDisponible
}

/// <summary>Respuesta de una fuente externa.</summary>
/// <typeparam name="T">Tipo de dato devuelto.</typeparam>
/// <param name="Resultado">Resultado de la consulta.</param>
/// <param name="Datos">Datos (nulo si no hubo).</param>
/// <param name="EsperaSugerida">Espera indicada por el servicio (Retry-After).</param>
/// <param name="FechaServidor">Hora que indica la cabecera de respuesta del servicio (para detectar reloj desfasado).</param>
/// <param name="Mensaje">Motivo legible sin datos sensibles.</param>
public sealed record RespuestaFuente<T>(ResultadoFuente Resultado, T? Datos, TimeSpan? EsperaSugerida = null, DateTimeOffset? FechaServidor = null, string? Mensaje = null)
{
    /// <summary>Atajo para una respuesta sin datos.</summary>
    /// <param name="resultado">Resultado.</param>
    /// <param name="mensaje">Motivo.</param>
    /// <param name="espera">Espera sugerida.</param>
    /// <param name="fecha">Hora del servidor.</param>
    /// <returns>Respuesta vacia.</returns>
    public static RespuestaFuente<T> Sin(ResultadoFuente resultado, string? mensaje = null, TimeSpan? espera = null, DateTimeOffset? fecha = null) => new(resultado, default, espera, fecha, mensaje);
}

/// <summary>Utilidades de las fuentes: nombre visible, atribucion, categorias de datos que salen y servicio de credenciales.</summary>
public static class CatalogoFuentes
{
    /// <summary>Todas las fuentes.</summary>
    public static IReadOnlyList<FuenteServicioLinea> Todas { get; } = Enum.GetValues<FuenteServicioLinea>();

    /// <summary>Nombre visible de la fuente (atribucion junto a los datos).</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>Nombre.</returns>
    public static string Nombre(FuenteServicioLinea fuente) => fuente switch
    {
        FuenteServicioLinea.Qrz => "QRZ.com",
        FuenteServicioLinea.HamQth => "HamQTH",
        FuenteServicioLinea.Calendario => "WA7BNM Contest Calendar",
        FuenteServicioLinea.Pota => "POTA",
        FuenteServicioLinea.Sota => "SOTA",
        FuenteServicioLinea.Push => "Push",
        FuenteServicioLinea.Webhook => "Webhook",
        _ => fuente.ToString()
    };

    /// <summary>Indica si la fuente exige cuenta.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>true si pide credenciales.</returns>
    public static bool RequiereCuenta(FuenteServicioLinea fuente) => fuente is FuenteServicioLinea.Qrz or FuenteServicioLinea.HamQth or FuenteServicioLinea.Webhook;

    /// <summary>Servicio del almacen cifrado asociado a la fuente (nulo si no guarda secretos).</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>Servicio externo del almacen.</returns>
    public static ServicioExterno? ServicioDeCredenciales(FuenteServicioLinea fuente) => fuente switch
    {
        FuenteServicioLinea.Qrz => ServicioExterno.Qrz,
        FuenteServicioLinea.HamQth => ServicioExterno.HamQth,
        FuenteServicioLinea.Webhook => ServicioExterno.Webhook,
        _ => null
    };

    /// <summary>Categorias de datos que salen del equipo hacia la fuente (panel de transparencia).</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>Categorias (claves de recurso, no texto).</returns>
    public static IReadOnlyList<string> CategoriasEnviadas(FuenteServicioLinea fuente) => fuente switch
    {
        FuenteServicioLinea.Qrz => ["usuario", "contrasena", "indicativo_consultado"],
        FuenteServicioLinea.HamQth => ["usuario", "contrasena", "indicativo_consultado"],
        FuenteServicioLinea.Calendario => ["ninguno"],
        FuenteServicioLinea.Pota => ["ninguno"],
        FuenteServicioLinea.Sota => ["ninguno"],
        FuenteServicioLinea.Push => ["aviso_de_alerta"],
        FuenteServicioLinea.Webhook => ["aviso_de_alerta"],
        _ => []
    };
}

/// <summary>Nombre corto y estable de las bandas (20m, 40m, 70cm...) que usan filtros, reglas, premios y ficheros del bloque.</summary>
public static class NombresBanda
{
    /// <summary>Nombre corto de una banda.</summary>
    /// <param name="banda">Banda.</param>
    /// <returns>Texto como 20m o 70cm.</returns>
    public static string Corto(RadioAficionado.Dominio.ObjetosDeValor.BandaRadio banda) => banda.ToString().Replace("Banda", string.Empty, StringComparison.Ordinal).Replace('_', '.');

    /// <summary>Nombre corto de la banda de una frecuencia (nulo si esta fuera de las bandas conocidas).</summary>
    /// <param name="frecuenciaHz">Frecuencia en hercios.</param>
    /// <returns>Texto o nulo.</returns>
    public static string? DeFrecuencia(long frecuenciaHz)
    {
        if (frecuenciaHz <= 0)
        {
            return null;
        }

        RadioAficionado.Dominio.ObjetosDeValor.BandaRadio? b = RadioAficionado.Dominio.ObjetosDeValor.Frecuencia.DesdeHz(frecuenciaHz).ObtenerBanda();
        return b is null ? null : Corto(b.Value);
    }
}

/// <summary>Puerta unica de salida a Internet del bloque: ninguna fuente sale sin estar activada, sin modo sin conexion ni demo.</summary>
public interface IPuertaDeSalida
{
    /// <summary>Comprueba si una fuente puede hacer peticiones externas ahora.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="motivo">Motivo de la negativa (vacio si se permite).</param>
    /// <returns>true si se permite.</returns>
    bool Permitida(FuenteServicioLinea fuente, out string motivo);
}

/// <summary>Almacen de la ultima copia de un conjunto de datos para uso sin conexion.</summary>
/// <typeparam name="T">Tipo almacenado.</typeparam>
public interface ICopiaLocal<T>
    where T : class
{
    /// <summary>Carga la ultima copia (nulo si no hay).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Copia y hora de guardado.</returns>
    Task<(T Datos, DateTimeOffset GuardadoEn)?> CargarAsync(CancellationToken ct = default);

    /// <summary>Guarda la copia.</summary>
    /// <param name="datos">Datos.</param>
    /// <param name="ahora">Hora de guardado.</param>
    /// <param name="ct">Cancelacion.</param>
    Task GuardarAsync(T datos, DateTimeOffset ahora, CancellationToken ct = default);

    /// <summary>Elimina la copia.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task BorrarAsync(CancellationToken ct = default);
}
