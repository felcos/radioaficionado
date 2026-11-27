using Microsoft.Extensions.Options;
using RadioAficionado.Web.Servicios.Mensajeria;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Calcula las opciones de correo efectivas: los ajustes del panel mandan sobre <c>Email:*</c> de la configuracion.</summary>
public interface IProveedorOpcionesCorreo
{
    /// <summary>Obtiene las opciones efectivas en este momento (lectura en caliente).</summary>
    /// <returns>Opciones nuevas, no compartidas.</returns>
    OpcionesCorreo Obtener();

    /// <summary>Indica si el SMTP efectivo viene del panel (true) o de la configuracion (false).</summary>
    /// <returns>True si hay ajustes del panel vigentes.</returns>
    bool ProcedeDelPanel();
}

/// <inheritdoc />
public sealed class ProveedorOpcionesCorreo(IConfiguration configuracion, IAlmacenAjustesCorreo almacen) : IProveedorOpcionesCorreo
{
    /// <inheritdoc />
    public OpcionesCorreo Obtener()
    {
        OpcionesCorreo opciones = configuracion.GetSection(OpcionesCorreo.Seccion).Get<OpcionesCorreo>() ?? new OpcionesCorreo();
        AjustesCorreoGuardados? panel = almacen.Leer();
        if (panel is null)
        {
            return opciones;
        }

        opciones.Smtp.Host = panel.Host;
        opciones.Smtp.Puerto = panel.Puerto;
        opciones.Smtp.Usuario = panel.Usuario;
        opciones.Smtp.Contrasena = panel.Contrasena;
        opciones.Smtp.UsarSsl = panel.UsarSsl;
        opciones.Smtp.Remitente = panel.Remitente;
        opciones.Smtp.NombreRemitente = panel.NombreRemitente;
        if (!string.IsNullOrWhiteSpace(panel.UrlBase))
        {
            opciones.UrlBase = panel.UrlBase;
        }

        return opciones;
    }

    /// <inheritdoc />
    public bool ProcedeDelPanel() => almacen.Leer() is not null;
}

/// <summary>Opciones de correo por ambito de peticion: sustituye a <c>IOptions</c> singleton para que los cambios del panel apliquen sin reiniciar.</summary>
/// <param name="proveedor">Proveedor de opciones efectivas.</param>
public sealed class OpcionesCorreoEnCaliente(IProveedorOpcionesCorreo proveedor) : IOptions<OpcionesCorreo>
{
    private readonly Lazy<OpcionesCorreo> _valor = new(proveedor.Obtener);

    /// <inheritdoc />
    public OpcionesCorreo Value => _valor.Value;
}
