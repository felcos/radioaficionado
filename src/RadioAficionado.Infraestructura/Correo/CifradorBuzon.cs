using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>
/// Cifra y descifra el cuerpo y los adjuntos del buzon en reposo con <see cref="IProtectorDatosLocales"/> (un proposito distinto para cuerpos y para adjuntos).
/// </summary>
/// <remarks>Solo protege el almacenamiento local. Lo que se transmite por radio NO se cifra (la radioaficion no permite ocultar el sentido de los mensajes).</remarks>
public sealed class CifradorBuzon
{
    /// <summary>Proposito del cuerpo.</summary>
    public const string PropositoCuerpo = "correo.buzon.cuerpo";

    /// <summary>Proposito de los adjuntos.</summary>
    public const string PropositoAdjunto = "correo.buzon.adjunto";

    private readonly IProtectorDatosLocales _protector;

    /// <summary>Crea el cifrador.</summary>
    /// <param name="protector">Protector local.</param>
    public CifradorBuzon(IProtectorDatosLocales protector)
    {
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    /// <summary>Cifra o deja en claro el cuerpo.</summary>
    /// <param name="claro">Cuerpo.</param>
    /// <param name="cifrar">Si se cifra.</param>
    /// <returns>Bytes a guardar.</returns>
    public byte[] ProtegerCuerpo(byte[] claro, bool cifrar) => cifrar ? _protector.Proteger(PropositoCuerpo, claro) : claro;

    /// <summary>Cifra o deja en claro un adjunto.</summary>
    /// <param name="claro">Contenido.</param>
    /// <param name="cifrar">Si se cifra.</param>
    /// <returns>Bytes a guardar.</returns>
    public byte[] ProtegerAdjunto(byte[] claro, bool cifrar) => cifrar ? _protector.Proteger(PropositoAdjunto, claro) : claro;

    /// <summary>Recupera el cuerpo en claro.</summary>
    /// <param name="guardado">Bytes guardados.</param>
    /// <param name="cifrado">Si estaban cifrados.</param>
    /// <returns>Cuerpo, o nulo si no se puede descifrar.</returns>
    public byte[]? RecuperarCuerpo(byte[] guardado, bool cifrado) => cifrado ? _protector.Desproteger(PropositoCuerpo, guardado) : guardado;

    /// <summary>Recupera un adjunto en claro.</summary>
    /// <param name="guardado">Bytes guardados.</param>
    /// <param name="cifrado">Si estaban cifrados.</param>
    /// <returns>Contenido, o nulo si no se puede descifrar.</returns>
    public byte[]? RecuperarAdjunto(byte[] guardado, bool cifrado) => cifrado ? _protector.Desproteger(PropositoAdjunto, guardado) : guardado;
}
