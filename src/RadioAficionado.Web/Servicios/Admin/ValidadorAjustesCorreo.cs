using System.Net.Mail;
using System.Text.RegularExpressions;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Validacion estricta de los ajustes de correo del panel. Devuelve claves de recurso (<c>RecursoAdminWeb</c>) por campo.</summary>
public static partial class ValidadorAjustesCorreo
{
    [GeneratedRegex(@"^(?=.{1,253}$)([A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)(\.[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$")]
    private static partial Regex ExpresionHost();

    /// <summary>Valida un conjunto de ajustes.</summary>
    /// <param name="host">Servidor.</param>
    /// <param name="puerto">Puerto.</param>
    /// <param name="usuario">Usuario.</param>
    /// <param name="contrasena">Contrasena nueva (o vacia para conservar).</param>
    /// <param name="remitente">Correo del remitente.</param>
    /// <param name="nombreRemitente">Nombre del remitente.</param>
    /// <param name="urlBase">URL base.</param>
    /// <returns>Pares campo/clave de error; vacio si todo es valido.</returns>
    public static IReadOnlyList<(string Campo, string Clave)> Validar(
        string? host, int puerto, string? usuario, string? contrasena, string? remitente, string? nombreRemitente, string? urlBase)
    {
        List<(string, string)> errores = new();

        if (string.IsNullOrWhiteSpace(host) || !ExpresionHost().IsMatch(host.Trim()))
        {
            errores.Add(("Host", "Admin_Val_Host"));
        }

        if (puerto < 1 || puerto > 65535)
        {
            errores.Add(("Puerto", "Admin_Val_Puerto"));
        }

        if (!string.IsNullOrWhiteSpace(usuario) && (usuario.Trim().Length > 256 || TieneControl(usuario)))
        {
            errores.Add(("Usuario", "Admin_Val_Usuario"));
        }

        if (!string.IsNullOrEmpty(contrasena) && (contrasena.Length > 256 || TieneControl(contrasena)))
        {
            errores.Add(("Contrasena", "Admin_Val_Contrasena"));
        }

        if (!EsCorreoValido(remitente))
        {
            errores.Add(("Remitente", "Admin_Val_Remitente"));
        }

        if (!string.IsNullOrWhiteSpace(nombreRemitente) && (nombreRemitente.Trim().Length > 100 || TieneControl(nombreRemitente)))
        {
            errores.Add(("NombreRemitente", "Admin_Val_NombreRemitente"));
        }

        if (!string.IsNullOrWhiteSpace(urlBase) && !EsUrlBaseValida(urlBase.Trim()))
        {
            errores.Add(("UrlBase", "Admin_Val_UrlBase"));
        }

        return errores;
    }

    /// <summary>Comprueba que un texto es una direccion de correo simple, sin nombre visible ni caracteres de control.</summary>
    /// <param name="valor">Texto.</param>
    /// <returns>True si es valida.</returns>
    public static bool EsCorreoValido(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor) || valor.Length > 254 || TieneControl(valor) || valor.Contains(' ', StringComparison.Ordinal))
        {
            return false;
        }

        return MailAddress.TryCreate(valor.Trim(), out MailAddress? direccion)
            && string.Equals(direccion.Address, valor.Trim(), StringComparison.OrdinalIgnoreCase)
            && direccion.Host.Contains('.', StringComparison.Ordinal);
    }

    private static bool EsUrlBaseValida(string valor)
    {
        if (valor.Length > 300 || TieneControl(valor) || valor.Contains(' ', StringComparison.Ordinal))
        {
            return false;
        }

        return Uri.TryCreate(valor, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) && string.IsNullOrEmpty(uri.UserInfo);
    }

    private static bool TieneControl(string valor) => valor.Any(char.IsControl);
}
