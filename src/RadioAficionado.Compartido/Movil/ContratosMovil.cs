namespace RadioAficionado.Compartido.Movil;

/// <summary>Peticion de inicio de sesion de un telefono (la contrasena solo viaja en esta peticion y nunca se guarda).</summary>
/// <param name="Usuario">Indicativo o correo de la cuenta.</param>
/// <param name="Contrasena">Contrasena de la cuenta.</param>
/// <param name="NombreDispositivo">Nombre dado al telefono (1 a 60 caracteres).</param>
/// <param name="Plataforma">android o ios.</param>
/// <param name="VersionApp">Version de la app (por ejemplo 1.0.0).</param>
public sealed record SolicitudLoginMovil(string Usuario, string Contrasena, string NombreDispositivo, string Plataforma, string VersionApp);

/// <summary>Peticion de renovacion con la credencial de renovacion opaca.</summary>
/// <param name="CredencialRenovacion">Credencial opaca vigente del dispositivo.</param>
/// <param name="VersionApp">Version de la app.</param>
public sealed record SolicitudRenovarMovil(string CredencialRenovacion, string VersionApp);

/// <summary>Resultado de iniciar o renovar la sesion.</summary>
/// <param name="TokenAcceso">Token de acceso corto (15 min).</param>
/// <param name="CaducaTokenEn">Caducidad UTC del token de acceso.</param>
/// <param name="CredencialRenovacion">Nueva credencial de renovacion (rotada).</param>
/// <param name="DispositivoId">Identificador del dispositivo.</param>
/// <param name="UsuarioId">Identificador de la cuenta.</param>
/// <param name="Indicativo">Indicativo de la cuenta.</param>
/// <param name="Version">Version del protocolo y funciones del servidor.</param>
public sealed record RespuestaSesionMovil(
    string TokenAcceso,
    DateTime CaducaTokenEn,
    string CredencialRenovacion,
    Guid DispositivoId,
    string UsuarioId,
    string Indicativo,
    VersionProtocoloRelay Version);

/// <summary>Version del protocolo del relay, minima de app admitida y funciones que ofrece el servidor.</summary>
/// <param name="VersionProtocolo">Numero de version del protocolo.</param>
/// <param name="VersionMinimaApp">Version minima de la app admitida.</param>
/// <param name="Funciones">Funciones disponibles (espectro, decodificaciones, latido-ptt, satelites...).</param>
/// <param name="UrlActualizacion">Enlace de actualizacion (puede estar vacio).</param>
public sealed record VersionProtocoloRelay(int VersionProtocolo, string VersionMinimaApp, IReadOnlyList<string> Funciones, string UrlActualizacion)
{
    /// <summary>Version actual del protocolo.</summary>
    public const int Actual = 1;

    /// <summary>Compara versiones con formato x.y.z; una version no valida se considera antigua.</summary>
    /// <param name="version">Version de la app.</param>
    /// <param name="minima">Version minima.</param>
    /// <returns>true si la version cumple la minima.</returns>
    public static bool CumpleMinima(string? version, string? minima)
    {
        if (string.IsNullOrWhiteSpace(minima))
        {
            return true;
        }

        if (!Version.TryParse(version, out Version? v) || !Version.TryParse(minima, out Version? m))
        {
            return false;
        }

        return v >= m;
    }
}

/// <summary>Dispositivo movil autorizado, sin datos secretos.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Nombre">Nombre del telefono.</param>
/// <param name="Plataforma">android o ios.</param>
/// <param name="CreadoEn">Alta (UTC).</param>
/// <param name="UltimoUso">Ultimo uso (UTC).</param>
/// <param name="Revocado">true si esta revocado.</param>
/// <param name="Nuevo">true hasta que el propietario lo confirma.</param>
/// <param name="EsEsteDispositivo">true si es el que hace la consulta.</param>
public sealed record DispositivoMovilDto(Guid Id, string Nombre, string Plataforma, DateTime CreadoEn, DateTime? UltimoUso, bool Revocado, bool Nuevo, bool EsEsteDispositivo);

/// <summary>Suscripcion al espectro: el movil elige la tasa; los navegadores quedan suscritos por defecto.</summary>
/// <param name="Activa">true para recibir espectro.</param>
/// <param name="LineasPorSegundo">Tasa pedida (1 a 10); 2 o menos usa el nivel de bajo consumo.</param>
public sealed record SuscripcionEspectro(bool Activa, int LineasPorSegundo)
{
    /// <summary>true si la tasa corresponde al nivel de bajo consumo (resolucion reducida).</summary>
    public bool EsBajoConsumo => LineasPorSegundo <= 2;
}

/// <summary>Registro de push de un telefono (el identificador del proveedor viaja solo por HTTPS y se guarda cifrado).</summary>
/// <param name="TokenPush">Identificador del proveedor push.</param>
public sealed record SolicitudRegistroPush(string TokenPush);

/// <summary>Ticket de un solo uso (30 s) para conectar con el hub sin poner el token en la URL.</summary>
/// <param name="Ticket">Valor opaco.</param>
/// <param name="CaducaEn">Caducidad UTC.</param>
public sealed record TicketHubMovil(string Ticket, DateTime CaducaEn);
