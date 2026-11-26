namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Causa tipada de un fallo al firmar un ADIF para LoTW.
/// </summary>
public enum ErrorFirma
{
    /// <summary>Sin error.</summary>
    Ninguno,

    /// <summary>La herramienta de firma (TQSL) no está instalada o no se encuentra.</summary>
    HerramientaAusente,

    /// <summary>No hay ubicación de estación configurada para el indicativo.</summary>
    UbicacionNoConfigurada,

    /// <summary>El certificado está caducado, ausente o protegido por contraseña.</summary>
    CertificadoNoValido,

    /// <summary>La herramienta superó el tiempo máximo y se terminó el proceso.</summary>
    TiempoAgotado,

    /// <summary>La herramienta terminó con error o no generó el fichero firmado.</summary>
    SalidaConError,

    /// <summary>Contenido ADIF vacío o argumentos inválidos.</summary>
    EntradaInvalida
}

/// <summary>
/// Resultado de firmar un ADIF.
/// </summary>
/// <param name="Exitoso">True si se generó el fichero firmado.</param>
/// <param name="Contenido">Bytes del fichero firmado (.tq8) cuando es exitoso.</param>
/// <param name="Error">Causa tipada del fallo.</param>
/// <param name="Mensaje">Mensaje para el usuario: qué pasó y qué hacer.</param>
public sealed record ResultadoFirma(bool Exitoso, byte[]? Contenido, ErrorFirma Error, string Mensaje);

/// <summary>
/// Firma ficheros ADIF con el certificado del usuario para poder subirlos a LoTW.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> LoTW solo acepta contactos firmados con el certificado del operador; esta interfaz abstrae la herramienta oficial TQSL.</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Confirmaciones.FirmadorTqsl</c>.</para>
/// <para><b>Registro DI:</b> Singleton en <c>AgregarCapaDeInfraestructura()</c>.</para>
/// <para><b>Configuración necesaria:</b> TQSL instalado y una ubicación de estación por indicativo (ver <see cref="ConfiguracionLoTW"/>).</para>
/// </remarks>
public interface IFirmadorLoTW
{
    /// <summary>
    /// Firma un ADIF con el certificado asociado al indicativo. Nunca lanza por errores esperados:
    /// los devuelve tipados en el resultado.
    /// </summary>
    /// <param name="contenidoAdif">Contenido ADIF a firmar.</param>
    /// <param name="indicativoPropio">Indicativo propio que decide la ubicación y el certificado; null usa el de la configuración.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado con el fichero firmado o el error tipado.</returns>
    Task<ResultadoFirma> FirmarAsync(string contenidoAdif, string? indicativoPropio, CancellationToken ct = default);
}
