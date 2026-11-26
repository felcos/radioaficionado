namespace RadioAficionado.Dominio.Entidades;

/// <summary>
/// Telefono autorizado a operar la radio de un usuario. Guarda solo el hash de la credencial de renovacion.
/// </summary>
public class DispositivoMovil
{
    /// <summary>Identificador del dispositivo.</summary>
    public Guid Id { get; set; }

    /// <summary>Propietario.</summary>
    public string UsuarioId { get; set; } = string.Empty;

    /// <summary>Nombre dado por el usuario (1 a 60 caracteres).</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>android o ios.</summary>
    public string Plataforma { get; set; } = string.Empty;

    /// <summary>SHA-256 (base64) de la credencial de renovacion actual.</summary>
    public string HashRenovacion { get; set; } = string.Empty;

    /// <summary>Hash de la credencial anterior (ventana de gracia de 60 s).</summary>
    public string? HashRenovacionAnterior { get; set; }

    /// <summary>Cuando se roto la credencial (UTC).</summary>
    public DateTime? RotadoEn { get; set; }

    /// <summary>Alta (UTC).</summary>
    public DateTime CreadoEn { get; set; }

    /// <summary>Ultima renovacion o conexion (UTC).</summary>
    public DateTime? UltimoUso { get; set; }

    /// <summary>Caducidad: ultimo uso mas 30 dias, con tope absoluto de 90 dias desde el alta (UTC).</summary>
    public DateTime CaducaEn { get; set; }

    /// <summary>Si no es nulo el dispositivo no puede operar (UTC).</summary>
    public DateTime? RevocadoEn { get; set; }

    /// <summary>Version de la app.</summary>
    public string? VersionApp { get; set; }

    /// <summary>Identificador push cifrado con Data Protection; nunca en claro ni en registros.</summary>
    public string? TokenPushCifrado { get; set; }

    /// <summary>true si ya se aviso al propietario de que se estreno el dispositivo.</summary>
    public bool PrimerUsoAvisado { get; set; }

    /// <summary>Sello de seguridad de la cuenta al iniciar sesion: si cambia (cambio de contrasena) el dispositivo queda invalidado.</summary>
    public string? SelloSeguridad { get; set; }

    /// <summary>Navegacion al propietario.</summary>
    public UsuarioRadio? Usuario { get; set; }
}
