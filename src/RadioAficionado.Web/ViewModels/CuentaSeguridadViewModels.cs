using System.ComponentModel.DataAnnotations;

namespace RadioAficionado.Web.ViewModels;

/// <summary>
/// Formulario para cambiar la contrasena de un usuario con sesion iniciada.
/// </summary>
public class CambiarContrasenaViewModel
{
    /// <summary>Contrasena actual.</summary>
    [Required(ErrorMessage = "La contraseña actual es obligatoria.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña actual")]
    public string ContrasenaActual { get; set; } = string.Empty;

    /// <summary>Contrasena nueva.</summary>
    [Required(ErrorMessage = "La contraseña nueva es obligatoria.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña nueva")]
    public string ContrasenaNueva { get; set; } = string.Empty;

    /// <summary>Confirmacion de la contrasena nueva.</summary>
    [Required(ErrorMessage = "Confirma la contraseña.")]
    [DataType(DataType.Password)]
    [Compare(nameof(ContrasenaNueva), ErrorMessage = "Las contraseñas no coinciden.")]
    [Display(Name = "Confirmar contraseña nueva")]
    public string ConfirmarContrasenaNueva { get; set; } = string.Empty;
}

/// <summary>
/// Formulario para pedir el enlace de restablecimiento de contrasena.
/// </summary>
public class OlvideContrasenaViewModel
{
    /// <summary>Correo de la cuenta.</summary>
    [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
    [EmailAddress(ErrorMessage = "Introduce un correo electrónico válido.")]
    [Display(Name = "Correo electrónico")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>
/// Formulario para fijar la contrasena nueva con el token recibido por correo.
/// </summary>
public class RestablecerContrasenaViewModel
{
    /// <summary>Identificador del usuario (viene en el enlace).</summary>
    [Required]
    public string UsuarioId { get; set; } = string.Empty;

    /// <summary>Token codificado (viene en el enlace).</summary>
    [Required]
    public string Token { get; set; } = string.Empty;

    /// <summary>Contrasena nueva.</summary>
    [Required(ErrorMessage = "La contraseña nueva es obligatoria.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña nueva")]
    public string ContrasenaNueva { get; set; } = string.Empty;

    /// <summary>Confirmacion de la contrasena nueva.</summary>
    [Required(ErrorMessage = "Confirma la contraseña.")]
    [DataType(DataType.Password)]
    [Compare(nameof(ContrasenaNueva), ErrorMessage = "Las contraseñas no coinciden.")]
    [Display(Name = "Confirmar contraseña nueva")]
    public string ConfirmarContrasenaNueva { get; set; } = string.Empty;
}

/// <summary>
/// Datos de la pagina Mi cuenta.
/// </summary>
public class MiCuentaViewModel
{
    /// <summary>Indicativo del usuario.</summary>
    public string Indicativo { get; set; } = string.Empty;

    /// <summary>Correo del usuario.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Si el correo esta verificado.</summary>
    public bool EmailVerificado { get; set; }
}

/// <summary>
/// Datos de la pagina de confirmacion de correo (el enlace solo muestra el boton; confirma el POST).
/// </summary>
public class ConfirmarEmailViewModel
{
    /// <summary>Identificador del usuario.</summary>
    public string UsuarioId { get; set; } = string.Empty;

    /// <summary>Token codificado.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>Resultado ya conocido: null = pendiente de confirmar, true = verificado, false = enlace invalido o caducado.</summary>
    public bool? Resultado { get; set; }
}
