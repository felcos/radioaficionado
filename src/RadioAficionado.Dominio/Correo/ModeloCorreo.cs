namespace RadioAficionado.Dominio.Correo;

/// <summary>Carpeta del buzon de correo de radio.</summary>
public enum CarpetaCorreo
{
    /// <summary>Mensajes recibidos.</summary>
    Entrada,

    /// <summary>Mensajes en cola de envio.</summary>
    Salida,

    /// <summary>Mensajes entregados.</summary>
    Enviados,

    /// <summary>Borradores en edicion.</summary>
    Borradores,

    /// <summary>Mensajes archivados.</summary>
    Archivo,

    /// <summary>Papelera (recuperable hasta vaciarla).</summary>
    Papelera
}

/// <summary>Estado de un mensaje.</summary>
public enum EstadoMensajeCorreo
{
    /// <summary>Se esta escribiendo.</summary>
    Borrador,

    /// <summary>Listo para la proxima sesion.</summary>
    EnCola,

    /// <summary>Una sesion lo esta entregando.</summary>
    Enviando,

    /// <summary>Entregado y confirmado.</summary>
    Enviado,

    /// <summary>Recibido de Winlink.</summary>
    Recibido,

    /// <summary>La entrega fallo (ver motivo).</summary>
    Error
}

/// <summary>Transporte de una sesion de correo.</summary>
public enum TransporteCorreo
{
    /// <summary>Internet (telnet a un servidor CMS) a traves de la pasarela.</summary>
    Internet,

    /// <summary>Packet (AX.25) a traves de la pasarela y el TNC.</summary>
    Packet,

    /// <summary>ARDOP a traves de la pasarela y un modem de software externo.</summary>
    Ardop
}

/// <summary>Resultado global de una sesion.</summary>
public enum ResultadoSesionCorreo
{
    /// <summary>Todo se entrego y se recibio.</summary>
    Correcta,

    /// <summary>Se entrego o recibio parte.</summary>
    Parcial,

    /// <summary>No se pudo hacer nada.</summary>
    Fallida
}

/// <summary>Fichero adjunto de un mensaje.</summary>
public sealed class AdjuntoCorreo
{
    /// <summary>Identificador local.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre del fichero.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Contenido en claro.</summary>
    public byte[] Contenido { get; set; } = [];

    /// <summary>Tamano en bytes.</summary>
    public int Tamano => Contenido.Length;
}

/// <summary>Mensaje de correo de Winlink (con cuerpo y adjuntos en claro; el cifrado en reposo lo aplica el repositorio).</summary>
public sealed class MensajeCorreo
{
    /// <summary>Longitud maxima del identificador de mensaje de Winlink.</summary>
    public const int LongitudMaximaMid = 12;

    /// <summary>Identificador local.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Identificador de mensaje de Winlink (12 caracteres como maximo); clave de deduplicacion.</summary>
    public string? Mid { get; set; }

    /// <summary>Carpeta actual.</summary>
    public CarpetaCorreo Carpeta { get; set; } = CarpetaCorreo.Borradores;

    /// <summary>Estado.</summary>
    public EstadoMensajeCorreo Estado { get; set; } = EstadoMensajeCorreo.Borrador;

    /// <summary>Remitente.</summary>
    public string Origen { get; set; } = string.Empty;

    /// <summary>Destinatarios.</summary>
    public List<string> Destinos { get; set; } = [];

    /// <summary>En copia.</summary>
    public List<string> Copia { get; set; } = [];

    /// <summary>Asunto.</summary>
    public string Asunto { get; set; } = string.Empty;

    /// <summary>Cuerpo en texto.</summary>
    public string Cuerpo { get; set; } = string.Empty;

    /// <summary>Adjuntos.</summary>
    public List<AdjuntoCorreo> Adjuntos { get; set; } = [];

    /// <summary>Marca de leido.</summary>
    public bool Leido { get; set; }

    /// <summary>Fecha del mensaje (UTC).</summary>
    public DateTimeOffset Fecha { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Sesion que lo entrego o recibio.</summary>
    public Guid? SesionId { get; set; }

    /// <summary>Motivo del error.</summary>
    public string? Motivo { get; set; }

    /// <summary>Modulo que lo encolo (por ejemplo "emergencias"); nulo si lo escribio el usuario.</summary>
    public string? OrigenModulo { get; set; }

    /// <summary>Si el cuerpo y los adjuntos estan cifrados en reposo (lo fija el repositorio al leer).</summary>
    public bool Cifrado { get; set; }

    /// <summary>True si el contenido esta cifrado y la clave local no esta disponible (cuerpo y adjuntos no se pueden leer).</summary>
    public bool ContenidoIlegible { get; set; }

    /// <summary>Tamano total aproximado en bytes (cuerpo mas adjuntos).</summary>
    public int Tamano => System.Text.Encoding.UTF8.GetByteCount(Cuerpo ?? string.Empty) + Adjuntos.Sum(a => a.Tamano);
}

/// <summary>Resumen de un mensaje para listados (sin cuerpo ni adjuntos: no se descifra nada).</summary>
/// <param name="Id">Identificador local.</param>
/// <param name="Mid">Identificador de Winlink.</param>
/// <param name="Carpeta">Carpeta.</param>
/// <param name="Estado">Estado.</param>
/// <param name="Origen">Remitente.</param>
/// <param name="Destinos">Destinatarios (texto separado por punto y coma).</param>
/// <param name="Asunto">Asunto.</param>
/// <param name="Leido">Leido.</param>
/// <param name="Tamano">Bytes totales.</param>
/// <param name="Fecha">Fecha.</param>
/// <param name="Motivo">Motivo del error.</param>
/// <param name="TieneAdjuntos">Si lleva adjuntos.</param>
public sealed record ResumenMensajeCorreo(
    Guid Id,
    string? Mid,
    CarpetaCorreo Carpeta,
    EstadoMensajeCorreo Estado,
    string Origen,
    string Destinos,
    string Asunto,
    bool Leido,
    int Tamano,
    DateTimeOffset Fecha,
    string? Motivo,
    bool TieneAdjuntos);

/// <summary>Criterio de busqueda en el buzon.</summary>
/// <param name="Texto">Texto a buscar en remitente, destinatarios y asunto (y cuerpo si <paramref name="BuscarEnCuerpo"/>).</param>
/// <param name="Carpeta">Carpeta, o nulo para todas salvo la papelera.</param>
/// <param name="Desde">Fecha minima.</param>
/// <param name="Hasta">Fecha maxima.</param>
/// <param name="BuscarEnCuerpo">Solo cubre los mensajes sin cifrar.</param>
/// <param name="Limite">Maximo de resultados.</param>
public sealed record CriterioBusquedaCorreo(
    string? Texto,
    CarpetaCorreo? Carpeta = null,
    DateTimeOffset? Desde = null,
    DateTimeOffset? Hasta = null,
    bool BuscarEnCuerpo = false,
    int Limite = 500);

/// <summary>Sesion de correo registrada en la bitacora.</summary>
public sealed class SesionCorreo
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Inicio.</summary>
    public DateTimeOffset Inicio { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Fin.</summary>
    public DateTimeOffset? Fin { get; set; }

    /// <summary>Transporte.</summary>
    public TransporteCorreo Transporte { get; set; }

    /// <summary>Pasarela o servidor.</summary>
    public string Destino { get; set; } = string.Empty;

    /// <summary>Resultado.</summary>
    public ResultadoSesionCorreo Resultado { get; set; } = ResultadoSesionCorreo.Fallida;

    /// <summary>Mensajes enviados.</summary>
    public int Enviados { get; set; }

    /// <summary>Mensajes recibidos.</summary>
    public int Recibidos { get; set; }

    /// <summary>Bytes enviados.</summary>
    public long BytesEnviados { get; set; }

    /// <summary>Bytes recibidos.</summary>
    public long BytesRecibidos { get; set; }

    /// <summary>Causa y accion recomendada (sin credenciales).</summary>
    public string? Resumen { get; set; }

    /// <summary>Codigo estable de la causa (por ejemplo <c>credenciales_rechazadas</c>).</summary>
    public string? Causa { get; set; }
}

/// <summary>Plantilla de mensaje con campos <c>{{campo}}</c> rellenables.</summary>
public sealed class PlantillaCorreo
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Categoria.</summary>
    public string Categoria { get; set; } = string.Empty;

    /// <summary>Asunto con campos.</summary>
    public string Asunto { get; set; } = string.Empty;

    /// <summary>Cuerpo con campos.</summary>
    public string Cuerpo { get; set; } = string.Empty;

    /// <summary>Si viene de fabrica (no se borra: se oculta).</summary>
    public bool DeFabrica { get; set; }

    /// <summary>Si esta oculta.</summary>
    public bool Oculta { get; set; }
}

/// <summary>Contacto de la libreta de direcciones.</summary>
public sealed class ContactoCorreo
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Direccion (indicativo o correo de Internet).</summary>
    public string Direccion { get; set; } = string.Empty;
}

/// <summary>Estado de un mensaje encolado por otro modulo.</summary>
/// <param name="Estado">Estado actual.</param>
/// <param name="Motivo">Motivo si hubo error.</param>
/// <param name="Existe">False si el mensaje no existe.</param>
public sealed record EstadoEncolado(EstadoMensajeCorreo Estado, string? Motivo, bool Existe);
