using RadioAficionado.Dominio.Entidades;

namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Registro manual de QSL en papel enviadas y recibidas por contacto.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> llevar el control de tarjetas de papel (buró o directas). Enviada = estado Enviado; recibida = estado Confirmado, que cuenta como confirmación para premios que admiten QSL de papel.</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Confirmaciones.ServicioQslPapel</c>.</para>
/// <para><b>Registro DI:</b> Scoped en <c>AgregarCapaDeInfraestructura()</c>.</para>
/// </remarks>
public interface IServicioQslPapel
{
    /// <summary>Registra que se envió la QSL de papel de un contacto.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>False si el contacto no existe o la QSL ya constaba como enviada o recibida.</returns>
    Task<bool> RegistrarEnviadaAsync(Guid qsoId, CancellationToken ct = default);

    /// <summary>Registra que se recibió la QSL de papel de un contacto.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="fechaRecepcion">Fecha de recepción; null usa la actual.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>False si el contacto no existe o la QSL ya constaba como recibida.</returns>
    Task<bool> RegistrarRecibidaAsync(Guid qsoId, DateTimeOffset? fechaRecepcion, CancellationToken ct = default);

    /// <summary>Lista los contactos cuya QSL de papel aún no se ha enviado.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Contactos pendientes de enviar.</returns>
    Task<IReadOnlyList<Qso>> ObtenerPendientesDeEnvioAsync(CancellationToken ct = default);

    /// <summary>Lista los contactos cuya QSL de papel se envió y aún no se ha recibido.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Contactos pendientes de recibir.</returns>
    Task<IReadOnlyList<Qso>> ObtenerPendientesDeRecepcionAsync(CancellationToken ct = default);
}
