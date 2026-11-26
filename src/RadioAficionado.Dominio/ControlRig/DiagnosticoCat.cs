namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Un intercambio con el radio (orden enviada y respuesta recibida) para la vista de diagnostico de CAT en vivo.
/// </summary>
/// <param name="Hora">Instante del intercambio.</param>
/// <param name="Origen">Quien lo genero ("rigctld" o "CAT").</param>
/// <param name="Orden">Orden enviada (texto de rigctld o bytes en hexadecimal).</param>
/// <param name="Respuesta">Respuesta recibida (o el motivo del fallo).</param>
/// <param name="EsError">True si el intercambio fallo.</param>
public sealed record IntercambioCat(DateTimeOffset Hora, string Origen, string Orden, string Respuesta, bool EsError);

/// <summary>
/// Un control de radio que publica sus intercambios con el equipo (para el diagnostico en vivo).
/// Nunca incluye claves ni credenciales: solo ordenes de CAT.
/// </summary>
public interface IDiagnosticoCat
{
    /// <summary>Se dispara por cada orden enviada al radio.</summary>
    event EventHandler<IntercambioCat>? IntercambioRealizado;
}
