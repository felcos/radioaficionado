using System.Security.Cryptography;
using System.Text;

namespace RadioAficionado.Servicio.Seguridad;

/// <summary>
/// Valida las credenciales locales de la API del Servicio (token de sesion con permisos).
/// </summary>
/// <remarks>
/// Es el contrato minimo del "middleware de credencial local con permisos" cuyo dueno es el PRP <c>prp-plataforma-accesibilidad</c>
/// (aun sin construir). Este PRP crea solo lo necesario para la aprobacion local de perfiles (permiso <c>control</c>); cuando exista el
/// middleware definitivo, basta con sustituir la implementacion registrada.
/// </remarks>
public interface IValidadorCredencialLocal
{
    /// <summary>Comprueba una credencial para un permiso.</summary>
    /// <param name="token">Credencial presentada.</param>
    /// <param name="permiso">Permiso necesario (por ejemplo <c>control</c>).</param>
    /// <returns>True si la credencial es valida y concede el permiso.</returns>
    bool Validar(string? token, string permiso);
}

/// <summary>
/// Token de sesion local: se genera al arrancar el Servicio (256 bits aleatorios), solo existe en memoria y solo se entrega a las
/// paginas que sirve el propio Servicio a conexiones del mismo equipo. Concede el permiso <c>control</c>.
/// </summary>
/// <remarks>
/// Protege la aprobacion de perfiles frente a paginas de otros origenes (CORS), a la web y al movil (el relay no tiene ninguna orden
/// de aprobar). No protege frente a un programa hostil que ya se ejecute en el mismo equipo y pueda leer la pagina: para eso hay que
/// confiar en el sistema operativo (ver DEUDA.md).
/// </remarks>
public sealed class ServicioTokenSesionLocal : IValidadorCredencialLocal
{
    /// <summary>Permiso de control del radio (aprobar perfiles).</summary>
    public const string PermisoControl = "control";

    /// <summary>Nombre de la cabecera HTTP en la que viaja el token.</summary>
    public const string NombreCabecera = "X-Token-Sesion-Local";

    /// <summary>Crea el servicio con un token nuevo.</summary>
    public ServicioTokenSesionLocal()
    {
        byte[] aleatorio = RandomNumberGenerator.GetBytes(32);
        Token = Convert.ToBase64String(aleatorio).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Token de la sesion actual. Solo se debe entregar a paginas locales.</summary>
    public string Token { get; }

    /// <inheritdoc />
    public bool Validar(string? token, string permiso)
    {
        if (string.IsNullOrWhiteSpace(token) || !string.Equals(permiso, PermisoControl, StringComparison.Ordinal))
        {
            return false;
        }

        byte[] presentado = Encoding.UTF8.GetBytes(token);
        byte[] esperado = Encoding.UTF8.GetBytes(Token);
        return CryptographicOperations.FixedTimeEquals(presentado, esperado);
    }
}
