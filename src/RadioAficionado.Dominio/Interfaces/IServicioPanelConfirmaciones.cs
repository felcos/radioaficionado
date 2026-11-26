using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Estado de la herramienta de firma TQSL.
/// </summary>
/// <param name="Detectada">True si se encontró el ejecutable.</param>
/// <param name="Ruta">Ruta del ejecutable detectado, o null.</param>
/// <param name="Mensaje">Qué pasa y cómo instalarla si falta.</param>
public sealed record EstadoTqsl(bool Detectada, string? Ruta, string Mensaje);

/// <summary>
/// Ajustes visibles en el panel: los guardados más el estado de las credenciales (nunca su valor).
/// </summary>
/// <param name="Ajustes">Ajustes sin secretos.</param>
/// <param name="Tqsl">Estado de TQSL.</param>
/// <param name="TieneContrasena">Servicios con contraseña guardada.</param>
/// <param name="TieneClaveApi">True si hay clave de API de Club Log guardada.</param>
public sealed record AjustesPanelConfirmaciones(
    ConfiguracionConfirmacionesGuardada Ajustes,
    EstadoTqsl Tqsl,
    IReadOnlyDictionary<ServicioExterno, bool> TieneContrasena,
    bool TieneClaveApi);

/// <summary>
/// Resultado de comprobar que la configuración de un servicio es válida.
/// </summary>
/// <param name="Servicio">Servicio comprobado.</param>
/// <param name="Correcto">True si no hay problemas.</param>
/// <param name="Problemas">Qué falta y cómo resolverlo.</param>
/// <param name="Mensaje">Resumen para mostrar.</param>
public sealed record ResultadoPruebaConfirmaciones(
    ServicioExterno Servicio,
    bool Correcto,
    IReadOnlyList<string> Problemas,
    string Mensaje);

/// <summary>
/// Estado de un servicio para el resumen del panel.
/// </summary>
/// <param name="Servicio">Servicio o medio.</param>
/// <param name="Configurado">True si tiene lo necesario para operar (los medios sin configuración siempre).</param>
/// <param name="Cuenta">Cuenta o usuario configurado (vacío si no hay).</param>
/// <param name="SinEnviar">Contactos con registro en estado SinEnviar.</param>
/// <param name="Enviados">Contactos enviados sin confirmar.</param>
/// <param name="Confirmados">Contactos confirmados.</param>
/// <param name="Rechazados">Contactos rechazados.</param>
/// <param name="PendientesDeEnviar">Contactos del log que aún no están enviados ni confirmados en el servicio.</param>
/// <param name="Pausado">True si el disyuntor está abierto.</param>
/// <param name="PausadoHasta">Hasta cuándo dura la pausa.</param>
/// <param name="EnCurso">True si hay un envío en curso.</param>
public sealed record EstadoServicioConfirmaciones(
    ServicioExterno Servicio,
    bool Configurado,
    string Cuenta,
    int SinEnviar,
    int Enviados,
    int Confirmados,
    int Rechazados,
    int PendientesDeEnviar,
    bool Pausado,
    DateTimeOffset? PausadoHasta,
    bool EnCurso);

/// <summary>
/// Resumen general del panel de confirmaciones.
/// </summary>
/// <param name="Servicios">Estado por servicio (incluye QSL en papel).</param>
/// <param name="Tqsl">Estado de TQSL.</param>
/// <param name="TotalContactos">Contactos en el log.</param>
/// <param name="PapelPendientesEnvio">QSL de papel sin enviar.</param>
/// <param name="PapelPendientesRecepcion">QSL de papel enviadas y sin recibir.</param>
/// <param name="ModoAutomatico">Modo de envío automático activo.</param>
/// <param name="DescargaAutomatica">True si la descarga periódica está activa.</param>
/// <param name="AvisosSinLeer">Avisos de la automatización sin leer.</param>
public sealed record ResumenPanelConfirmaciones(
    IReadOnlyList<EstadoServicioConfirmaciones> Servicios,
    EstadoTqsl Tqsl,
    int TotalContactos,
    int PapelPendientesEnvio,
    int PapelPendientesRecepcion,
    ModoEnvioAutomatico ModoAutomatico,
    bool DescargaAutomatica,
    int AvisosSinLeer);

/// <summary>
/// Estado de un contacto en un servicio concreto.
/// </summary>
/// <param name="Servicio">Servicio o medio.</param>
/// <param name="Estado">Estado actual.</param>
/// <param name="FechaEnvio">Fecha de envío, si consta.</param>
/// <param name="FechaConfirmacion">Fecha de confirmación, si consta.</param>
/// <param name="Motivo">Motivo del rechazo, si lo hay.</param>
public sealed record EstadoContactoServicio(
    ServicioExterno Servicio,
    EstadoConfirmacion Estado,
    DateTimeOffset? FechaEnvio,
    DateTimeOffset? FechaConfirmacion,
    string? Motivo);

/// <summary>
/// Contacto con el estado de confirmación en cada servicio.
/// </summary>
/// <param name="Qso">Contacto.</param>
/// <param name="Estados">Registros existentes (los servicios sin registro cuentan como sin enviar).</param>
/// <param name="Confirmado">True si hay una confirmación real (LoTW, eQSL o QSL de papel recibida); Club Log no confirma.</param>
public sealed record ContactoConConfirmaciones(
    Qso Qso,
    IReadOnlyList<EstadoContactoServicio> Estados,
    bool Confirmado);

/// <summary>
/// Filtro del logbook por estado de confirmación, combinable con el filtro básico de contactos.
/// </summary>
/// <param name="Basico">Filtro por indicativo, banda, modo y fechas del contacto.</param>
/// <param name="Servicio">Servicio o medio; null para cualquiera.</param>
/// <param name="Estado">Estado buscado (SinEnviar incluye contactos sin registro); null para cualquiera.</param>
/// <param name="UltimoEnvioDesde">Fecha de último envío desde (inclusive).</param>
/// <param name="UltimoEnvioHasta">Fecha de último envío hasta (inclusive, hasta el final del día).</param>
public sealed record FiltroConfirmacionesContactos(
    FiltroQso? Basico = null,
    ServicioExterno? Servicio = null,
    EstadoConfirmacion? Estado = null,
    DateTimeOffset? UltimoEnvioDesde = null,
    DateTimeOffset? UltimoEnvioHasta = null)
{
    /// <summary>True si el filtro restringe por estado, servicio o fecha de envío.</summary>
    public bool TieneFiltroDeConfirmacion => Servicio is not null || Estado is not null || UltimoEnvioDesde is not null || UltimoEnvioHasta is not null;
}

/// <summary>
/// Página de contactos con su estado de confirmación.
/// </summary>
/// <param name="Contactos">Contactos de la página.</param>
/// <param name="Total">Total que cumple el filtro.</param>
public sealed record PaginaContactosConfirmaciones(IReadOnlyList<ContactoConConfirmaciones> Contactos, int Total);

/// <summary>
/// Gravedad de un aviso de la automatización.
/// </summary>
public enum NivelAviso
{
    /// <summary>Novedad informativa (por ejemplo confirmaciones nuevas).</summary>
    Informacion,

    /// <summary>Algo requiere atención (pausa, rechazos, servicio sin configurar).</summary>
    Advertencia,

    /// <summary>Un ciclo falló.</summary>
    Error
}

/// <summary>
/// Aviso generado por la automatización de confirmaciones.
/// </summary>
/// <param name="Fecha">Cuándo se generó.</param>
/// <param name="Nivel">Gravedad.</param>
/// <param name="Servicio">Servicio al que se refiere, o null.</param>
/// <param name="Mensaje">Texto para el usuario.</param>
public sealed record AvisoAutomatizacion(DateTimeOffset Fecha, NivelAviso Nivel, ServicioExterno? Servicio, string Mensaje);

/// <summary>
/// Fachada del panel de confirmaciones: ajustes, credenciales, comprobación, envío, descarga, estado por contacto e informe de pendientes.
/// La usan el Servicio web local y el Escritorio, para que ambos hagan exactamente lo mismo.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> aplicar la configuración guardada a los clientes, guardar credenciales cifradas (nunca se devuelven) y orquestar envío y descarga.</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Confirmaciones.ServicioPanelConfirmaciones</c>.</para>
/// <para><b>Registro DI:</b> Scoped en <c>AgregarCapaDeInfraestructura()</c>.</para>
/// </remarks>
public interface IServicioPanelConfirmaciones
{
    /// <summary>Obtiene los ajustes guardados y el estado de las credenciales y de TQSL.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Ajustes del panel.</returns>
    Task<AjustesPanelConfirmaciones> ObtenerAjustesAsync(CancellationToken ct = default);

    /// <summary>Valida y guarda los ajustes (sin secretos) y los aplica a los clientes.</summary>
    /// <param name="ajustes">Ajustes nuevos.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <exception cref="ArgumentException">Un campo no es válido; el mensaje es "campo: motivo".</exception>
    Task GuardarAjustesAsync(ConfiguracionConfirmacionesGuardada ajustes, CancellationToken ct = default);

    /// <summary>Guarda un secreto cifrado (contraseña o clave de API) para la cuenta configurada del servicio.</summary>
    /// <param name="servicio">LoTW, eQSL o Club Log.</param>
    /// <param name="nombreSecreto">"password" o "apikey" (esta última solo en Club Log).</param>
    /// <param name="secreto">Valor a cifrar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <exception cref="ArgumentException">Servicio, nombre o valor inválidos, o cuenta sin configurar.</exception>
    Task GuardarSecretoAsync(ServicioExterno servicio, string nombreSecreto, string secreto, CancellationToken ct = default);

    /// <summary>Elimina las credenciales guardadas de un servicio.</summary>
    /// <param name="servicio">LoTW, eQSL o Club Log.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>True si había algo que eliminar.</returns>
    Task<bool> EliminarCredencialesAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>Comprueba (sin red) que la configuración del servicio está completa y explica qué falta.</summary>
    /// <param name="servicio">Servicio a comprobar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado de la comprobación.</returns>
    Task<ResultadoPruebaConfirmaciones> ProbarAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>Obtiene el resumen del panel: estado por servicio, TQSL, papel y automatización.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resumen del panel.</returns>
    Task<ResumenPanelConfirmaciones> ObtenerResumenAsync(CancellationToken ct = default);

    /// <summary>Aplica la configuración guardada a los clientes y carga las claves cifradas en memoria.</summary>
    /// <param name="ct">Token de cancelación.</param>
    Task AplicarConfiguracionAsync(CancellationToken ct = default);

    /// <summary>Calcula la vista previa de un envío (no envía nada).</summary>
    /// <param name="servicio">Servicio de destino.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Vista previa.</returns>
    Task<VistaPreviaEnvio> VistaPreviaAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>Envía los contactos pendientes a un servicio.</summary>
    /// <param name="servicio">Servicio de destino.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resumen del envío.</returns>
    Task<ResumenEnvio> EnviarAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>Descarga las confirmaciones de un servicio y las cruza con el log.</summary>
    /// <param name="servicio">Servicio a consultar (LoTW o eQSL).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resumen de la descarga.</returns>
    Task<ResultadoDescarga> DescargarAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>Lista contactos con su estado de confirmación, con filtros y paginación.</summary>
    /// <param name="filtro">Filtro combinado.</param>
    /// <param name="pagina">Página (base 1).</param>
    /// <param name="tamano">Tamaño de página.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Página de contactos.</returns>
    Task<PaginaContactosConfirmaciones> ListarContactosAsync(FiltroConfirmacionesContactos filtro, int pagina, int tamano, CancellationToken ct = default);

    /// <summary>Obtiene los estados de confirmación de un conjunto de contactos.</summary>
    /// <param name="qsoIds">Contactos a consultar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Estados por contacto (los contactos sin registros no aparecen).</returns>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<EstadoContactoServicio>>> ObtenerEstadosAsync(IReadOnlyCollection<Guid> qsoIds, CancellationToken ct = default);

    /// <summary>Genera el informe CSV de pendientes: por enviar y enviados sin confirmar, por servicio.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Contenido CSV (UTF-8) con cabecera.</returns>
    Task<string> ExportarPendientesCsvAsync(CancellationToken ct = default);

    /// <summary>Obtiene los avisos recientes de la automatización (los más nuevos primero).</summary>
    /// <returns>Avisos.</returns>
    IReadOnlyList<AvisoAutomatizacion> ObtenerAvisos();

    /// <summary>Marca todos los avisos como leídos.</summary>
    void MarcarAvisosLeidos();
}
