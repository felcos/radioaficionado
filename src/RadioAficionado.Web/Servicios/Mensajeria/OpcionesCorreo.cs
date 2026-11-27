namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Opciones de correo de la seccion <c>Email</c> de la configuracion. Las credenciales SMTP deben venir de variables de entorno
/// o de la configuracion del servidor (<c>Email__Smtp__Contrasena</c>), nunca del codigo.
/// </summary>
public sealed class OpcionesCorreo
{
    /// <summary>Nombre de la seccion de configuracion.</summary>
    public const string Seccion = "Email";

    /// <summary>Configuracion SMTP (<c>Email:Smtp</c>). Sin <c>Host</c> se usa el respaldo que solo registra el enlace.</summary>
    public OpcionesSmtp Smtp { get; set; } = new();

    /// <summary>URL publica base (ej. https://ham.felcos.es) para construir enlaces; si esta vacia se usa la de la peticion.</summary>
    public string? UrlBase { get; set; }

    /// <summary>Si es true, tras registrarse se envia el enlace de verificacion (nunca bloquea el registro ni el acceso).</summary>
    public bool EnviarVerificacionAlRegistrar { get; set; } = true;

    /// <summary>Horas de validez de los enlaces (verificacion y restablecimiento).</summary>
    public int CaducidadEnlaceHoras { get; set; } = 24;

    /// <summary>Maximo de envios por direccion IP y hora.</summary>
    public int MaximoPorIpYHora { get; set; } = 10;

    /// <summary>Maximo de envios por usuario o correo y hora.</summary>
    public int MaximoPorUsuarioYHora { get; set; } = 3;
}

/// <summary>
/// Configuracion del servidor SMTP (<c>Email:Smtp</c>).
/// </summary>
public sealed class OpcionesSmtp
{
    /// <summary>Servidor SMTP; vacio = no configurado.</summary>
    public string? Host { get; set; }

    /// <summary>Puerto SMTP.</summary>
    public int Puerto { get; set; } = 587;

    /// <summary>Usuario de autenticacion (opcional).</summary>
    public string? Usuario { get; set; }

    /// <summary>Contrasena de autenticacion (opcional; solo por entorno).</summary>
    public string? Contrasena { get; set; }

    /// <summary>Usar STARTTLS/TLS.</summary>
    public bool UsarSsl { get; set; } = true;

    /// <summary>Direccion del remitente.</summary>
    public string? Remitente { get; set; }

    /// <summary>Nombre visible del remitente.</summary>
    public string NombreRemitente { get; set; } = "RadioAficionado";

    /// <summary>Indica si hay un servidor SMTP utilizable.</summary>
    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(Remitente);
}
