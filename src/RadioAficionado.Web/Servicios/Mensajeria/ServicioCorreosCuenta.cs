using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Resources;

namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Genera los tokens de Identity y envia los correos de cuenta (verificacion de email y restablecimiento de contrasena).
/// </summary>
public interface IServicioCorreosCuenta
{
    /// <summary>Envia el enlace de verificacion de correo.</summary>
    /// <param name="usuario">Usuario destinatario.</param>
    /// <param name="construirEnlace">Funcion que construye la URL absoluta a partir del identificador y el token codificado.</param>
    /// <param name="cancelacion">Token de cancelacion.</param>
    /// <returns>Tarea completada al enviar.</returns>
    Task EnviarVerificacionAsync(UsuarioRadio usuario, Func<string, string, string> construirEnlace, CancellationToken cancelacion = default);

    /// <summary>Envia el enlace de restablecimiento de contrasena.</summary>
    /// <param name="usuario">Usuario destinatario.</param>
    /// <param name="construirEnlace">Funcion que construye la URL absoluta a partir del identificador y el token codificado.</param>
    /// <param name="cancelacion">Token de cancelacion.</param>
    /// <returns>Tarea completada al enviar.</returns>
    Task EnviarRestablecimientoAsync(UsuarioRadio usuario, Func<string, string, string> construirEnlace, CancellationToken cancelacion = default);
}

/// <inheritdoc />
public sealed class ServicioCorreosCuenta(
    UserManager<UsuarioRadio> userManager,
    IEnviadorCorreo enviador,
    IStringLocalizer<RecursoWeb> textos,
    IOptions<OpcionesCorreo> opciones) : IServicioCorreosCuenta
{
    private readonly UserManager<UsuarioRadio> _userManager = userManager;
    private readonly IEnviadorCorreo _enviador = enviador;
    private readonly IStringLocalizer<RecursoWeb> _textos = textos;
    private readonly OpcionesCorreo _opciones = opciones.Value;

    /// <summary>Codifica un token de Identity para ir en una URL.</summary>
    /// <param name="token">Token en bruto.</param>
    /// <returns>Token en Base64Url.</returns>
    public static string CodificarToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    /// <summary>Decodifica un token recibido por URL.</summary>
    /// <param name="codificado">Token en Base64Url.</param>
    /// <returns>Token en bruto, o null si el formato no es valido.</returns>
    public static string? DecodificarToken(string? codificado)
    {
        if (string.IsNullOrWhiteSpace(codificado))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(codificado));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task EnviarVerificacionAsync(UsuarioRadio usuario, Func<string, string, string> construirEnlace, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        ArgumentNullException.ThrowIfNull(construirEnlace);
        string token = CodificarToken(await _userManager.GenerateEmailConfirmationTokenAsync(usuario));
        string enlace = construirEnlace(usuario.Id, token);
        await EnviarAsync(usuario, "Correo_Verificar_Asunto", "Correo_Verificar_Cuerpo", enlace, cancelacion);
    }

    /// <inheritdoc />
    public async Task EnviarRestablecimientoAsync(UsuarioRadio usuario, Func<string, string, string> construirEnlace, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        ArgumentNullException.ThrowIfNull(construirEnlace);
        string token = CodificarToken(await _userManager.GeneratePasswordResetTokenAsync(usuario));
        string enlace = construirEnlace(usuario.Id, token);
        await EnviarAsync(usuario, "Correo_Restablecer_Asunto", "Correo_Restablecer_Cuerpo", enlace, cancelacion);
    }

    private Task EnviarAsync(UsuarioRadio usuario, string claveAsunto, string claveCuerpo, string enlace, CancellationToken cancelacion)
    {
        // Un usuario sin correo no se puede avisar: se informa con una excepcion clara que los controladores registran sin romper la peticion.
        if (string.IsNullOrWhiteSpace(usuario.Email))
        {
            throw new InvalidOperationException("La cuenta no tiene correo electronico: no se puede enviar el mensaje.");
        }

        // El enlace real caduca con el mismo rango que se aplica al proveedor de tokens (Program.cs): el texto no puede prometer mas.
        int horas = Math.Clamp(_opciones.CaducidadEnlaceHoras, 1, 72);
        string cuerpo = _textos[claveCuerpo, usuario.Indicativo, enlace, horas].Value;
        MensajeCorreo mensaje = new(usuario.Email, _textos[claveAsunto].Value, cuerpo, enlace);
        return _enviador.EnviarAsync(mensaje, cancelacion);
    }
}
