using RadioAficionado.Web.Servicios.Admin;

namespace RadioAficionado.Web.ViewModels.Admin;

/// <summary>Formulario de ajustes de correo. La contrasena nunca viaja de vuelta al navegador.</summary>
public sealed class CorreoAdminViewModel
{
    /// <summary>Servidor SMTP.</summary>
    public string? Host { get; set; }

    /// <summary>Puerto SMTP.</summary>
    public int Puerto { get; set; } = 587;

    /// <summary>Usuario de autenticacion.</summary>
    public string? Usuario { get; set; }

    /// <summary>Contrasena nueva; vacia = conservar la actual.</summary>
    public string? Contrasena { get; set; }

    /// <summary>Quitar la contrasena guardada.</summary>
    public bool QuitarContrasena { get; set; }

    /// <summary>Usar SSL/StartTLS.</summary>
    public bool UsarSsl { get; set; } = true;

    /// <summary>Correo del remitente.</summary>
    public string? Remitente { get; set; }

    /// <summary>Nombre del remitente.</summary>
    public string? NombreRemitente { get; set; } = "RadioAficionado";

    /// <summary>URL base publica.</summary>
    public string? UrlBase { get; set; }

    /// <summary>Solo lectura: hay una contrasena guardada.</summary>
    public bool ContrasenaEstablecida { get; set; }

    /// <summary>Solo lectura: el SMTP efectivo viene del panel.</summary>
    public bool ProcedeDelPanel { get; set; }

    /// <summary>Solo lectura: el fichero existe pero no se pudo descifrar.</summary>
    public bool FicheroIlegible { get; set; }

    /// <summary>Solo lectura: correo al que se enviara la prueba (el del administrador).</summary>
    public string? DestinoPrueba { get; set; }

    /// <summary>Errores por campo (clave de recurso), rellenados al validar.</summary>
    public Dictionary<string, string> Errores { get; set; } = new();
}

/// <summary>Fila del listado de usuarios.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Email">Correo.</param>
/// <param name="EmailVerificado">Correo verificado.</param>
/// <param name="FechaRegistro">Fecha de alta (UTC).</param>
/// <param name="Bloqueado">Bloqueado ahora.</param>
/// <param name="EsYo">Es el propio administrador.</param>
/// <param name="EsPropietario">Esta en la lista de propietarios.</param>
/// <param name="UltimoAcceso">Ultimo inicio de sesion conocido (de la auditoria del panel), o null.</param>
/// <param name="UltimaIp">IP del ultimo inicio de sesion, o null.</param>
public sealed record FilaUsuarioAdmin(string Id, string Indicativo, string? Email, bool EmailVerificado, DateTime FechaRegistro, bool Bloqueado, bool EsYo, bool EsPropietario, DateTimeOffset? UltimoAcceso = null, string? UltimaIp = null);

/// <summary>Listado de usuarios con filtros y paginacion.</summary>
public sealed class UsuariosAdminViewModel
{
    /// <summary>Texto buscado.</summary>
    public string? Busqueda { get; set; }

    /// <summary>Filtro: todos, noverificados, bloqueados.</summary>
    public string Filtro { get; set; } = "todos";

    /// <summary>Pagina actual (base 1).</summary>
    public int Pagina { get; set; } = 1;

    /// <summary>Tamano de pagina.</summary>
    public int TamanoPagina { get; set; } = 25;

    /// <summary>Total de usuarios que cumplen el filtro.</summary>
    public int Total { get; set; }

    /// <summary>Filas de la pagina.</summary>
    public IReadOnlyList<FilaUsuarioAdmin> Filas { get; set; } = Array.Empty<FilaUsuarioAdmin>();

    /// <summary>Numero de paginas.</summary>
    public int TotalPaginas => Math.Max(1, (int)Math.Ceiling(Total / (double)TamanoPagina));
}

/// <summary>Confirmacion de borrado de un usuario (segunda confirmacion).</summary>
public sealed class ConfirmarEliminarViewModel
{
    /// <summary>Identificador del usuario.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Indicativo que hay que escribir para confirmar.</summary>
    public string Indicativo { get; set; } = string.Empty;

    /// <summary>Correo del usuario.</summary>
    public string? Email { get; set; }
}

/// <summary>Estado del sitio para la pestana principal.</summary>
public sealed class SitioAdminViewModel
{
    /// <summary>Version del ensamblado.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>Entorno de alojamiento.</summary>
    public string Entorno { get; set; } = string.Empty;

    /// <summary>Hora del servidor (UTC).</summary>
    public DateTimeOffset HoraUtc { get; set; }

    /// <summary>El anillo de claves es persistente.</summary>
    public bool AnilloPersistente { get; set; }

    /// <summary>Claves activas en el anillo.</summary>
    public int ClavesActivas { get; set; }

    /// <summary>Hay SMTP utilizable.</summary>
    public bool SmtpConfigurado { get; set; }

    /// <summary>El SMTP procede del panel.</summary>
    public bool SmtpDelPanel { get; set; }

    /// <summary>Propietarios configurados (solo lectura).</summary>
    public IReadOnlyList<string> Propietarios { get; set; } = Array.Empty<string>();

    /// <summary>Envios de correo recientes.</summary>
    public IReadOnlyList<EventoPanelAdmin> Envios { get; set; } = Array.Empty<EventoPanelAdmin>();

    /// <summary>Carpeta/fichero de los ajustes del panel.</summary>
    public string RutaAjustes { get; set; } = string.Empty;
}

/// <summary>Seguridad del panel: accesos denegados y acciones recientes.</summary>
public sealed class SeguridadAdminViewModel
{
    /// <summary>Accesos denegados recientes.</summary>
    public IReadOnlyList<EventoPanelAdmin> Denegados { get; set; } = Array.Empty<EventoPanelAdmin>();

    /// <summary>Acciones recientes del administrador.</summary>
    public IReadOnlyList<EventoPanelAdmin> Acciones { get; set; } = Array.Empty<EventoPanelAdmin>();

    /// <summary>Ultimos inicios de sesion de usuarios (el actor es el identificador y el detalle "indicativo ip").</summary>
    public IReadOnlyList<EventoPanelAdmin> Accesos { get; set; } = Array.Empty<EventoPanelAdmin>();

    /// <summary>Fichero de auditoria persistente (vacio si solo hay memoria).</summary>
    public string RutaAuditoria { get; set; } = string.Empty;

    /// <summary>Intentos denegados permitidos por IP.</summary>
    public int MaximoDenegados { get; set; }

    /// <summary>Ventana del limite en minutos.</summary>
    public int VentanaMinutos { get; set; }
}
