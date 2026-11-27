namespace RadioAficionado.Web.ViewModels;

/// <summary>
/// Datos de la pagina de invitado del SDR. El token de la invitacion NO viaja aqui: lo lee el navegador de la URL y no se escribe en el HTML.
/// </summary>
/// <param name="PropietarioId">Identificador de la estacion a escuchar, ya validado (null si falta o no es valido).</param>
/// <param name="BajaTasa">True para unirse en el modo de baja tasa de datos.</param>
public sealed record InvitadoSdrViewModel(string? PropietarioId, bool BajaTasa);
