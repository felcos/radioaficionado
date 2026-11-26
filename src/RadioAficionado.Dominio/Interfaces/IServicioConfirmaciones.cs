using RadioAficionado.Dominio.Entidades;

namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Servicios externos de confirmación de QSOs soportados por la aplicación.
/// </summary>
public enum ServicioExterno
{
    /// <summary>Logbook of the World (ARRL).</summary>
    LoTW,

    /// <summary>Electronic QSL (eQSL.cc).</summary>
    EQsl,

    /// <summary>Club Log (clublog.org).</summary>
    ClubLog,

    /// <summary>QSL en papel (registro manual: Enviado = enviada, Confirmado = recibida). No es un servicio en línea.</summary>
    QslPapel,

    /// <summary>Instancia propia de Wavelog o Cloudlog (PRP interoperabilidad-log). La direccion y la clave van al almacen cifrado.</summary>
    Wavelog,

    /// <summary>Clave de API de la app de casa hacia la Web publica (relay, PRP saneamiento-tecnico). No es un servicio de confirmaciones: reutiliza el almacen cifrado.</summary>
    RelayWeb,

    /// <summary>Codigo de acceso (passcode) de APRS-IS para el iGate (PRP packet-kiss-direwolf). Se guarda cifrado; nunca aparece en registros.</summary>
    AprsIs,

    /// <summary>Contrasena de la cuenta de Winlink (PRP winlink). Se guarda cifrada; nunca aparece en registros ni en la linea de comandos.</summary>
    Winlink,

    /// <summary>Cuenta de QRZ.com (PRP servicios-en-linea): contrasena cifrada; nunca aparece en registros ni direcciones registradas.</summary>
    Qrz,

    /// <summary>Cuenta de HamQTH (PRP servicios-en-linea): contrasena cifrada; nunca aparece en registros.</summary>
    HamQth,

    /// <summary>Direccion del webhook de alertas elegida por el usuario (PRP servicios-en-linea): se guarda cifrada porque puede incluir un token.</summary>
    Webhook
}

/// <summary>
/// Resultado de una operación de subida de QSOs a un servicio externo.
/// </summary>
/// <param name="Exitoso">Indica si la operación fue exitosa.</param>
/// <param name="QsosSubidos">Cantidad de QSOs aceptados por el servicio.</param>
/// <param name="QsosRechazados">Cantidad de QSOs rechazados por el servicio.</param>
/// <param name="Mensaje">Mensaje descriptivo del resultado o error.</param>
/// <param name="Servicio">Servicio externo al que se subieron los QSOs.</param>
/// <param name="EsFalloTransitorio">True si el fallo es de conexión, tiempo agotado o error del servidor (conviene reintentar).</param>
/// <param name="NoSeEnvioNada">True si no salió nada del equipo por un problema local (firma, certificado, configuración): los contactos siguen pendientes.</param>
public sealed record ResultadoSubida(
    bool Exitoso,
    int QsosSubidos,
    int QsosRechazados,
    string? Mensaje,
    ServicioExterno Servicio,
    bool EsFalloTransitorio = false,
    bool NoSeEnvioNada = false);

/// <summary>
/// Resumen de una descarga de confirmaciones cruzada con el log local.
/// </summary>
/// <param name="Servicio">Servicio consultado.</param>
/// <param name="Descargadas">Confirmaciones válidas recibidas del servicio.</param>
/// <param name="Confirmaciones">Confirmaciones que coinciden con contactos locales.</param>
/// <param name="NuevasConfirmadas">Contactos que pasan a confirmados en esta descarga.</param>
/// <param name="YaConfirmadas">Contactos coincidentes que ya estaban confirmados.</param>
/// <param name="Ignoradas">Confirmaciones sin contacto local que corresponda.</param>
/// <param name="Duplicadas">Confirmaciones redundantes de un contacto ya cubierto por otra.</param>
/// <param name="Ambiguas">Coincidencias con varios candidatos (se eligió el más cercano en tiempo).</param>
/// <param name="Mensaje">Mensaje descriptivo para el usuario.</param>
public sealed record ResultadoDescarga(
    ServicioExterno Servicio,
    int Descargadas,
    IReadOnlyList<ConfirmacionQso> Confirmaciones,
    int NuevasConfirmadas,
    int YaConfirmadas,
    int Ignoradas,
    int Duplicadas,
    int Ambiguas,
    string? Mensaje);

/// <summary>
/// Representa la confirmación de un QSO individual por parte de un servicio externo.
/// </summary>
/// <param name="QsoId">Identificador del QSO confirmado.</param>
/// <param name="Servicio">Servicio externo que emitió la confirmación.</param>
/// <param name="FechaConfirmacion">Fecha y hora en que se confirmó el QSO.</param>
/// <param name="Estado">Estado de la confirmación (por ejemplo, "Matched", "Pending").</param>
public sealed record ConfirmacionQso(
    Guid QsoId,
    ServicioExterno Servicio,
    DateTime FechaConfirmacion,
    string? Estado);

/// <summary>
/// Servicio orquestador para gestionar la subida y consulta de confirmaciones de QSOs
/// en servicios externos (LoTW, eQSL, ClubLog).
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> Orquesta la subida de QSOs y descarga de confirmaciones desde servicios externos de verificación (LoTW, eQSL, ClubLog). Abstrae los detalles de cada servicio detrás de una interfaz unificada.</para>
/// <para><b>Cómo se usa:</b> Se inyecta por constructor. Se llama a <see cref="SubirQsosAsync"/> para enviar QSOs y a <see cref="ConsultarConfirmacionesAsync"/> para descargar confirmaciones.</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Confirmaciones.ServicioConfirmaciones</c>.</para>
/// <para><b>Registro DI:</b> Registrada como Scoped en <c>RadioAficionado.Infraestructura.ConfiguracionServicios.AgregarCapaDeInfraestructura()</c>.</para>
/// <para><b>Configuración necesaria:</b> Credenciales de cada servicio externo (<see cref="ConfiguracionLoTW"/>, <see cref="ConfiguracionEQsl"/>, <see cref="ConfiguracionClubLog"/>).</para>
/// <para><b>Dependencias:</b> <see cref="IClienteLoTW"/>, <see cref="IClienteEQsl"/>, <see cref="IClienteClubLog"/>.</para>
/// </remarks>
public interface IServicioConfirmaciones
{
    /// <summary>
    /// Sube una lista de QSOs al servicio externo especificado.
    /// </summary>
    /// <param name="qsos">Lista de QSOs a subir.</param>
    /// <param name="servicio">Servicio externo de destino.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado de la operación de subida.</returns>
    Task<ResultadoSubida> SubirQsosAsync(IReadOnlyList<Qso> qsos, ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>
    /// Sube QSOs de un mismo indicativo propio; para LoTW el indicativo decide la ubicación y el certificado de firma.
    /// </summary>
    /// <param name="qsos">Lista de QSOs a subir (todos del mismo indicativo propio).</param>
    /// <param name="servicio">Servicio externo de destino.</param>
    /// <param name="indicativoPropio">Indicativo propio de los contactos.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado de la operación de subida.</returns>
    Task<ResultadoSubida> SubirQsosDeIndicativoAsync(IReadOnlyList<Qso> qsos, ServicioExterno servicio, string indicativoPropio, CancellationToken ct = default);

    /// <summary>
    /// Descarga las confirmaciones, las cruza con los contactos locales, persiste las confirmadas y devuelve el resumen.
    /// </summary>
    /// <param name="servicio">Servicio externo a consultar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resumen con confirmadas nuevas, ignoradas, duplicadas y ambiguas.</returns>
    Task<ResultadoDescarga> DescargarYCruzarAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>
    /// Consulta las confirmaciones disponibles en el servicio externo especificado.
    /// </summary>
    /// <param name="servicio">Servicio externo a consultar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Lista de confirmaciones obtenidas.</returns>
    Task<IReadOnlyList<ConfirmacionQso>> ConsultarConfirmacionesAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>
    /// Verifica si el servicio externo especificado está configurado y disponible.
    /// </summary>
    /// <param name="servicio">Servicio externo a verificar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>True si el servicio está configurado y listo para usar.</returns>
    Task<bool> ObtenerEstadoAsync(ServicioExterno servicio, CancellationToken ct = default);
}
