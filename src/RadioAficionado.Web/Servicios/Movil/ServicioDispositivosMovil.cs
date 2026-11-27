using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Data;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>Resultado de iniciar o renovar una sesion movil.</summary>
/// <param name="Estado">Estado (mapea a 200, 400, 401, 426, 429).</param>
/// <param name="Respuesta">Datos de sesion si fue correcto.</param>
/// <param name="EsperaSegundos">Espera sugerida si esta bloqueado.</param>
/// <param name="VersionMinima">Version minima si la app es antigua.</param>
public sealed record ResultadoSesionMovil(EstadoSesionMovil Estado, RespuestaSesionMovil? Respuesta, int EsperaSegundos = 0, VersionProtocoloRelay? VersionMinima = null);

/// <summary>Resultado de una operacion de sesion movil.</summary>
public enum EstadoSesionMovil
{
    /// <summary>Correcto.</summary>
    Correcto,
    /// <summary>Credenciales o credencial de dispositivo invalidas (401, sin distinguir causa).</summary>
    NoAutorizado,
    /// <summary>Cuenta bloqueada o demasiados intentos (429).</summary>
    Bloqueado,
    /// <summary>Parametros invalidos (400).</summary>
    Invalido,
    /// <summary>La app es demasiado antigua (426).</summary>
    VersionAntigua
}

/// <summary>Inicio, renovacion y emision de tickets de la sesion movil.</summary>
public interface IServicioSesionMovil
{
    /// <summary>Inicia sesion con usuario y contrasena y da de alta el dispositivo.</summary>
    /// <param name="solicitud">Credenciales y datos del telefono.</param>
    /// <param name="direccion">Direccion del cliente (limitacion de peticiones).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoSesionMovil> IniciarSesionAsync(SolicitudLoginMovil solicitud, string direccion, CancellationToken ct = default);

    /// <summary>Renueva la sesion rotando la credencial de renovacion.</summary>
    /// <param name="solicitud">Credencial de renovacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoSesionMovil> RenovarAsync(SolicitudRenovarMovil solicitud, CancellationToken ct = default);

    /// <summary>Informacion de version y funciones del servidor.</summary>
    /// <returns>Version del protocolo.</returns>
    VersionProtocoloRelay ObtenerVersion();

    /// <summary>Emite el ticket de un solo uso para el hub.</summary>
    /// <param name="usuarioId">Usuario del token.</param>
    /// <param name="dispositivoId">Dispositivo del token.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ticket o null si el dispositivo ya no es vigente.</returns>
    Task<TicketHubMovil?> EmitirTicketHubAsync(string usuarioId, Guid dispositivoId, CancellationToken ct = default);
}

/// <summary>
/// Servicio de dispositivos moviles: credencial de renovacion opaca con rotacion y deteccion de reutilizacion (hash SHA-256 en BD),
/// token de acceso corto, revocacion y push cifrado.
/// </summary>
public sealed class ServicioDispositivosMovil(
    ContextoIdentidadRadioAficionado _contexto,
    IUnidadDeTrabajoIdentidad _unidad,
    UserManager<UsuarioRadio> _usuarios,
    SignInManager<UsuarioRadio> _signIn,
    FormatoTokenMovil _formato,
    RegistroDispositivosRevocados _revocados,
    RegistroConexionesMovil _conexiones,
    CacheGraciaRotacion _gracia,
    TicketsHub _tickets,
    LimitadorLoginMovil _limitador,
    IDataProtectionProvider _proteccion,
    IOptions<OpcionesMovil> _opciones,
    TimeProvider _reloj,
    ILogger<ServicioDispositivosMovil> _logger) : IServicioDispositivosMovil, IServicioSesionMovil
{
    private static readonly string[] _plataformas = ["android", "ios"];

    /// <summary>Hash SHA-256 (base64) de una credencial opaca.</summary>
    /// <param name="credencial">Credencial en claro.</param>
    /// <returns>Hash.</returns>
    public static string CalcularHash(string credencial) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(credencial)));

    private static string NuevaCredencial() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    /// <inheritdoc />
    public VersionProtocoloRelay ObtenerVersion()
    {
        OpcionesMovil o = _opciones.Value;
        return new VersionProtocoloRelay(
            VersionProtocoloRelay.Actual,
            o.VersionMinimaApp,
            ["espectro", "decodificaciones", "latido-ptt", "satelites", "perfiles", "push-registro"],
            o.UrlActualizacion);
    }

    /// <inheritdoc />
    public async Task<ResultadoSesionMovil> IniciarSesionAsync(SolicitudLoginMovil solicitud, string direccion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        (bool permitido, int espera) = _limitador.Intentar(string.IsNullOrWhiteSpace(direccion) ? "desconocida" : direccion);
        if (!permitido)
        {
            return new ResultadoSesionMovil(EstadoSesionMovil.Bloqueado, null, espera);
        }

        string nombre = solicitud.NombreDispositivo?.Trim() ?? string.Empty;
        string plataforma = solicitud.Plataforma?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(solicitud.Usuario) || string.IsNullOrEmpty(solicitud.Contrasena)
            || nombre.Length is < 1 or > 60 || !_plataformas.Contains(plataforma))
        {
            return new ResultadoSesionMovil(EstadoSesionMovil.Invalido, null);
        }

        VersionProtocoloRelay version = ObtenerVersion();
        if (!VersionProtocoloRelay.CumpleMinima(solicitud.VersionApp, version.VersionMinimaApp))
        {
            return new ResultadoSesionMovil(EstadoSesionMovil.VersionAntigua, null, 0, version);
        }

        string usuarioTexto = solicitud.Usuario.Trim();
        UsuarioRadio? usuario = await _usuarios.FindByNameAsync(usuarioTexto)
            ?? await _usuarios.FindByEmailAsync(usuarioTexto);
        if (usuario is null)
        {
            // M1 (auditoria 2026-11-27): mismo coste que con una cuenta existente, para que el tiempo no revele si existe.
            IgualarTiempoDeLogin(solicitud.Contrasena);
            _logger.LogWarning("Inicio de sesion movil fallido: usuario desconocido");
            return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
        }

        Microsoft.AspNetCore.Identity.SignInResult resultado = await _signIn.CheckPasswordSignInAsync(usuario, solicitud.Contrasena, lockoutOnFailure: true);
        if (resultado.IsLockedOut)
        {
            // M1: el bloqueo de la cuenta no se distingue de una credencial incorrecta (solo existe para cuentas registradas, seria un oraculo).
            // El bloqueo por IP (arriba) si informa de la espera, porque no depende de que la cuenta exista.
            _logger.LogWarning("Inicio de sesion movil bloqueado por intentos para el usuario {UsuarioId}", usuario.Id);
            return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
        }

        if (!resultado.Succeeded)
        {
            _logger.LogWarning("Inicio de sesion movil fallido para el usuario {UsuarioId}", usuario.Id);
            return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
        }

        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        int activos = await _contexto.DispositivosMovil.CountAsync(d => d.UsuarioId == usuario.Id && d.RevocadoEn == null && d.CaducaEn > ahora, ct);
        if (activos >= _opciones.Value.MaxDispositivosPorUsuario)
        {
            return new ResultadoSesionMovil(EstadoSesionMovil.Invalido, null);
        }

        string credencial = NuevaCredencial();
        DispositivoMovil dispositivo = new()
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuario.Id,
            Nombre = nombre,
            Plataforma = plataforma,
            HashRenovacion = CalcularHash(credencial),
            CreadoEn = ahora,
            UltimoUso = ahora,
            CaducaEn = ahora.AddDays(_opciones.Value.DiasInactividad),
            VersionApp = solicitud.VersionApp,
            SelloSeguridad = await _usuarios.GetSecurityStampAsync(usuario)
        };
        _contexto.DispositivosMovil.Add(dispositivo);
        await _unidad.GuardarCambiosAsync(ct);

        _logger.LogInformation("Dispositivo movil {DispositivoId} dado de alta para el usuario {UsuarioId}", dispositivo.Id, usuario.Id);
        return new ResultadoSesionMovil(EstadoSesionMovil.Correcto, Emitir(dispositivo, usuario, credencial));
    }

    private string? _hashFicticio;

    private void IgualarTiempoDeLogin(string? contrasena)
    {
        string hash = _hashFicticio ??= _usuarios.PasswordHasher.HashPassword(new UsuarioRadio(), Guid.NewGuid().ToString("N"));
        _usuarios.PasswordHasher.VerifyHashedPassword(new UsuarioRadio(), hash, contrasena ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<ResultadoSesionMovil> RenovarAsync(SolicitudRenovarMovil solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (string.IsNullOrWhiteSpace(solicitud.CredencialRenovacion) || solicitud.CredencialRenovacion.Length > 200)
        {
            return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
        }

        VersionProtocoloRelay version = ObtenerVersion();
        if (!VersionProtocoloRelay.CumpleMinima(solicitud.VersionApp, version.VersionMinimaApp))
        {
            return new ResultadoSesionMovil(EstadoSesionMovil.VersionAntigua, null, 0, version);
        }

        string hash = CalcularHash(solicitud.CredencialRenovacion);
        SemaphoreSlim candado = _gracia.Candado(hash);
        await candado.WaitAsync(ct);
        try
        {
            DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
            DispositivoMovil? dispositivo = await _contexto.DispositivosMovil.Include(d => d.Usuario)
                .FirstOrDefaultAsync(d => d.HashRenovacion == hash, ct);

            if (dispositivo is null)
            {
                return await ResolverCredencialAnteriorAsync(hash, ahora, ct);
            }

            if (dispositivo.RevocadoEn is not null || dispositivo.CaducaEn <= ahora || dispositivo.Usuario is null)
            {
                return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
            }

            string sello = await _usuarios.GetSecurityStampAsync(dispositivo.Usuario);
            if (!string.Equals(sello, dispositivo.SelloSeguridad, StringComparison.Ordinal))
            {
                await RevocarInternoAsync(dispositivo, ct);
                _logger.LogWarning("Dispositivo {DispositivoId} revocado: cambio de sello de seguridad de la cuenta", dispositivo.Id);
                return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
            }

            OpcionesMovil o = _opciones.Value;
            string nueva = NuevaCredencial();
            dispositivo.HashRenovacionAnterior = hash;
            dispositivo.HashRenovacion = CalcularHash(nueva);
            dispositivo.RotadoEn = ahora;
            dispositivo.UltimoUso = ahora;
            dispositivo.VersionApp = solicitud.VersionApp;
            DateTime tope = dispositivo.CreadoEn.AddDays(o.DiasAbsolutos);
            DateTime porInactividad = ahora.AddDays(o.DiasInactividad);
            dispositivo.CaducaEn = porInactividad < tope ? porInactividad : tope;
            await _unidad.GuardarCambiosAsync(ct);

            RespuestaSesionMovil respuesta = Emitir(dispositivo, dispositivo.Usuario, nueva);
            _gracia.Guardar(hash, respuesta, o.GraciaRotacionSegundos);
            return new ResultadoSesionMovil(EstadoSesionMovil.Correcto, respuesta);
        }
        finally
        {
            candado.Release();
        }
    }

    private async Task<ResultadoSesionMovil> ResolverCredencialAnteriorAsync(string hash, DateTime ahora, CancellationToken ct)
    {
        DispositivoMovil? dispositivo = await _contexto.DispositivosMovil.FirstOrDefaultAsync(d => d.HashRenovacionAnterior == hash, ct);
        if (dispositivo is null || dispositivo.RevocadoEn is not null)
        {
            return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
        }

        bool dentroDeGracia = dispositivo.RotadoEn is not null
            && (ahora - dispositivo.RotadoEn.Value).TotalSeconds <= _opciones.Value.GraciaRotacionSegundos;
        if (dentroDeGracia)
        {
            RespuestaSesionMovil? repetida = _gracia.Obtener(hash);
            return repetida is null
                ? new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null)
                : new ResultadoSesionMovil(EstadoSesionMovil.Correcto, repetida);
        }

        // Credencial ya consumida fuera de la ventana de gracia: se considera robada o reutilizada.
        await RevocarInternoAsync(dispositivo, ct);
        _logger.LogWarning("Reutilizacion de credencial de renovacion: dispositivo {DispositivoId} revocado", dispositivo.Id);
        return new ResultadoSesionMovil(EstadoSesionMovil.NoAutorizado, null);
    }

    private RespuestaSesionMovil Emitir(DispositivoMovil dispositivo, UsuarioRadio usuario, string credencial)
    {
        DateTimeOffset caduca = _reloj.GetUtcNow().AddMinutes(_opciones.Value.DuracionTokenMinutos);
        List<Claim> claims =
        [
            new Claim(ClaimTypes.NameIdentifier, usuario.Id),
            new Claim(ClaimTypes.Name, usuario.UserName ?? usuario.Indicativo),
            new Claim(ClaimsMovil.DispositivoId, dispositivo.Id.ToString()),
            new Claim(ClaimsMovil.Sello, dispositivo.SelloSeguridad ?? string.Empty)
        ];
        ClaimsPrincipal principal = new(new ClaimsIdentity(claims, ManejadoresMovil.EsquemaBearer));
        AuthenticationTicket ticket = new(principal, new AuthenticationProperties { ExpiresUtc = caduca }, ManejadoresMovil.EsquemaBearer);
        return new RespuestaSesionMovil(
            _formato.Proteger(ticket), caduca.UtcDateTime, credencial, dispositivo.Id, usuario.Id, usuario.Indicativo, ObtenerVersion());
    }

    /// <inheritdoc />
    public async Task<TicketHubMovil?> EmitirTicketHubAsync(string usuarioId, Guid dispositivoId, CancellationToken ct = default)
    {
        DispositivoMovil? dispositivo = await _contexto.DispositivosMovil.Include(d => d.Usuario)
            .FirstOrDefaultAsync(d => d.Id == dispositivoId && d.UsuarioId == usuarioId, ct);
        if (dispositivo?.Usuario is null || dispositivo.RevocadoEn is not null || dispositivo.CaducaEn <= _reloj.GetUtcNow().UtcDateTime)
        {
            return null;
        }

        string sello = await _usuarios.GetSecurityStampAsync(dispositivo.Usuario);
        if (!string.Equals(sello, dispositivo.SelloSeguridad, StringComparison.Ordinal))
        {
            return null;
        }

        // Primer uso: el dispositivo sigue marcado como "nuevo" en la web hasta que el propietario lo confirma.
        if (!dispositivo.PrimerUsoAvisado)
        {
            _logger.LogInformation("Primer uso del dispositivo movil {DispositivoId} del usuario {UsuarioId}", dispositivo.Id, usuarioId);
        }

        return _tickets.Emitir(usuarioId, dispositivo.Usuario.UserName ?? dispositivo.Usuario.Indicativo, dispositivoId, sello);
    }

    /// <inheritdoc />
    public async Task<bool> EstaVigenteAsync(Guid dispositivoId, string usuarioId, string? sello, CancellationToken ct = default)
    {
        if (_revocados.EstaRevocado(dispositivoId))
        {
            return false;
        }

        DispositivoMovil? dispositivo = await _contexto.DispositivosMovil.AsNoTracking()
            .Include(d => d.Usuario)
            .FirstOrDefaultAsync(d => d.Id == dispositivoId && d.UsuarioId == usuarioId, ct);
        if (dispositivo?.Usuario is null || dispositivo.RevocadoEn is not null || dispositivo.CaducaEn <= _reloj.GetUtcNow().UtcDateTime)
        {
            return false;
        }

        string actual = dispositivo.Usuario.SecurityStamp ?? string.Empty;
        return string.Equals(actual, dispositivo.SelloSeguridad ?? string.Empty, StringComparison.Ordinal)
            && (sello is null || string.Equals(sello, actual, StringComparison.Ordinal));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispositivoMovil>> ListarAsync(string usuarioId, CancellationToken ct = default)
    {
        return await _contexto.DispositivosMovil.AsNoTracking()
            .Where(d => d.UsuarioId == usuarioId)
            .OrderByDescending(d => d.CreadoEn)
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<bool?> RevocarAsync(string usuarioId, Guid dispositivoId, CancellationToken ct = default)
    {
        DispositivoMovil? dispositivo = await _contexto.DispositivosMovil.FirstOrDefaultAsync(d => d.Id == dispositivoId, ct);
        if (dispositivo is null)
        {
            return false;
        }

        if (!string.Equals(dispositivo.UsuarioId, usuarioId, StringComparison.Ordinal))
        {
            _logger.LogWarning("El usuario {UsuarioId} intento revocar un dispositivo de otro usuario", usuarioId);
            return null;
        }

        await RevocarInternoAsync(dispositivo, ct);
        _logger.LogInformation("Dispositivo movil {DispositivoId} revocado por su propietario {UsuarioId}", dispositivoId, usuarioId);
        return true;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> RevocarTodosAsync(string usuarioId, CancellationToken ct = default)
    {
        List<DispositivoMovil> activos = await _contexto.DispositivosMovil
            .Where(d => d.UsuarioId == usuarioId && d.RevocadoEn == null).ToListAsync(ct);
        foreach (DispositivoMovil d in activos)
        {
            d.RevocadoEn = _reloj.GetUtcNow().UtcDateTime;
        }

        await _unidad.GuardarCambiosAsync(ct);
        foreach (DispositivoMovil d in activos)
        {
            _revocados.Marcar(d.Id);
            _conexiones.Abortar(d.Id);
        }

        _logger.LogInformation("Todos los dispositivos moviles del usuario {UsuarioId} revocados ({Cantidad})", usuarioId, activos.Count);
        return activos.Select(d => d.Id).ToList();
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmarNuevoAsync(string usuarioId, Guid dispositivoId, CancellationToken ct = default)
    {
        DispositivoMovil? dispositivo = await _contexto.DispositivosMovil.FirstOrDefaultAsync(d => d.Id == dispositivoId && d.UsuarioId == usuarioId, ct);
        if (dispositivo is null)
        {
            return false;
        }

        dispositivo.PrimerUsoAvisado = true;
        await _unidad.GuardarCambiosAsync(ct);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> RegistrarPushAsync(string usuarioId, Guid dispositivoId, string? tokenPush, CancellationToken ct = default)
    {
        DispositivoMovil? dispositivo = await _contexto.DispositivosMovil.FirstOrDefaultAsync(d => d.Id == dispositivoId && d.UsuarioId == usuarioId, ct);
        if (dispositivo is null)
        {
            return false;
        }

        dispositivo.TokenPushCifrado = string.IsNullOrWhiteSpace(tokenPush)
            ? null
            : _proteccion.CreateProtector("RadioAficionado.Movil.TokenPush.v1").Protect(tokenPush.Trim());
        await _unidad.GuardarCambiosAsync(ct);
        return true;
    }

    private async Task RevocarInternoAsync(DispositivoMovil dispositivo, CancellationToken ct)
    {
        dispositivo.RevocadoEn = _reloj.GetUtcNow().UtcDateTime;
        await _unidad.GuardarCambiosAsync(ct);
        _revocados.Marcar(dispositivo.Id);
        _conexiones.Abortar(dispositivo.Id);
    }
}
