using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Servicios.Idiomas;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Admin;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Controlador para la gestión de cuentas de usuario: registro, inicio de sesión, perfil y edición.
/// </summary>
public class CuentaController(
    UserManager<UsuarioRadio> userManager,
    SignInManager<UsuarioRadio> signInManager,
    ILogger<CuentaController> logger,
    IRepositorioPreferenciasUi repositorioPreferencias,
    IServicioCorreosCuenta correos,
    ILimitadorEnviosCorreo limitador,
    IOptions<OpcionesCorreo> opcionesCorreo,
    IEjecutorSegundoPlano ejecutor,
    RegistroPanelAdmin? registroPanel = null) : Controller
{
    private static readonly TimeSpan VentanaEnvios = TimeSpan.FromHours(1);

    /// <summary>Altas de cuenta permitidas por IP y hora.</summary>
    public const int MaximoRegistrosPorIpYHora = 5;

    /// <summary>Intentos de inicio de sesion permitidos por IP en <see cref="VentanaLoginPorIp"/>, contando todas las cuentas (credential stuffing).</summary>
    public const int MaximoLoginsPorIp = 30;

    /// <summary>Ventana del limite de intentos de login por IP.</summary>
    public static readonly TimeSpan VentanaLoginPorIp = TimeSpan.FromMinutes(15);

    /// <summary>Multiplicador del tope por correo de restablecimiento que se aplica a todos los origenes juntos (tope de correo basura; el de cada origen es el normal).</summary>
    public const int FactorTopeGlobalPorCorreo = 4;

    /// <summary>Hash de una contrasena que no pertenece a nadie, calculado una vez con el hasher de Identity para igualar el tiempo de un login de usuario inexistente.</summary>
    private static string? _hashFicticio;

    private readonly IEjecutorSegundoPlano _ejecutor = ejecutor;
    private readonly IServicioCorreosCuenta _correos = correos;
    private readonly ILimitadorEnviosCorreo _limitador = limitador;
    private readonly OpcionesCorreo _opcionesCorreo = opcionesCorreo.Value;
    private readonly IRepositorioPreferenciasUi _repositorioPreferencias = repositorioPreferencias;
    private readonly UserManager<UsuarioRadio> _userManager = userManager;
    private readonly SignInManager<UsuarioRadio> _signInManager = signInManager;
    private readonly ILogger<CuentaController> _logger = logger;

    /// <summary>
    /// Muestra el formulario de registro de usuario.
    /// </summary>
    /// <returns>Vista del formulario de registro.</returns>
    [HttpGet]
    public IActionResult Registrar()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction(nameof(Perfil));
        }

        return View();
    }

    /// <summary>
    /// Procesa el formulario de registro de usuario.
    /// </summary>
    /// <param name="modelo">Datos del formulario de registro.</param>
    /// <returns>Redirección al inicio si el registro es exitoso, o la vista con errores.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Registrar(RegistrarViewModel modelo)
    {
        if (!ModelState.IsValid)
        {
            return View(modelo);
        }

        // M13 (auditoria 2026-11-26): limite de altas por IP y hora contra el spam de cuentas y la suplantacion masiva de indicativos.
        string ipRegistro = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        if (!_limitador.Permitir($"registro:ip:{ipRegistro}", MaximoRegistrosPorIpYHora, VentanaEnvios))
        {
            _logger.LogWarning("Registro rechazado por exceso de altas desde la misma IP.");
            ModelState.AddModelError(string.Empty, this.Texto("Se han creado demasiadas cuentas desde esta conexion. Prueba de nuevo mas tarde."));
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return View(modelo);
        }

        UsuarioRadio usuario = new()
        {
            UserName = modelo.Indicativo.ToUpperInvariant(),
            Email = modelo.Email,
            Indicativo = modelo.Indicativo.ToUpperInvariant(),
            Nombre = modelo.Nombre,
            Localizador = modelo.Localizador?.ToUpperInvariant(),
            RegionItu = modelo.RegionItu,
            FechaRegistro = DateTime.UtcNow
        };

        IdentityResult resultado = await _userManager.CreateAsync(usuario, modelo.Contrasena);

        if (resultado.Succeeded)
        {
            _logger.LogInformation("Usuario registrado exitosamente: {Indicativo}", usuario.Indicativo);

            // El indicativo es lo que el usuario dice ser: queda marcado como NO verificado hasta una comprobacion posterior (no condiciona el acceso).
            await _userManager.AddClaimAsync(usuario, new System.Security.Claims.Claim(ClaimsCuenta.IndicativoVerificado, ClaimsCuenta.ValorNo));
            await _signInManager.SignInAsync(usuario, isPersistent: false);
            registroPanel?.AnotarAcceso(usuario.Id, usuario.Indicativo, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocida");

            // Envio opcional del enlace de verificacion: nunca bloquea el registro ni condiciona el acceso.
            if (_opcionesCorreo.EnviarVerificacionAlRegistrar && PermitirEnvio("verificar", null))
            {
                await IntentarEnviarVerificacionAsync(usuario);
            }

            return RedirectToAction("Index", "Inicio");
        }

        // M1: correo e indicativo duplicados comparten un unico mensaje, que no dice cual de los dos existe.
        bool duplicado = false;
        foreach (IdentityError error in resultado.Errors)
        {
            if (error.Code is "DuplicateUserName" or "DuplicateEmail")
            {
                duplicado = true;
                continue;
            }

            ModelState.AddModelError(string.Empty, TraducirErrorIdentity(error));
        }

        if (duplicado)
        {
            ModelState.AddModelError(string.Empty, this.Texto("No se pudo crear la cuenta con esos datos. Si ya tienes una cuenta, inicia sesion o restablece la contrasena."));
        }

        return View(modelo);
    }

    /// <summary>
    /// Muestra el formulario de inicio de sesión.
    /// </summary>
    /// <param name="urlRetorno">URL a la que redirigir tras el login exitoso.</param>
    /// <returns>Vista del formulario de inicio de sesión.</returns>
    [HttpGet]
    public IActionResult IniciarSesion(string? urlRetorno = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction(nameof(Perfil));
        }

        ViewData["UrlRetorno"] = urlRetorno;
        return View();
    }

    /// <summary>
    /// Procesa el formulario de inicio de sesión.
    /// </summary>
    /// <param name="modelo">Datos del formulario de login.</param>
    /// <param name="urlRetorno">URL a la que redirigir tras el login exitoso.</param>
    /// <returns>Redirección al inicio o URL de retorno si el login es exitoso, o la vista con errores.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IniciarSesion(IniciarSesionViewModel modelo, string? urlRetorno = null)
    {
        ViewData["UrlRetorno"] = urlRetorno;

        if (!ModelState.IsValid)
        {
            return View(modelo);
        }

        // M2 (revision 2026-11-27): limite por IP entre TODAS las cuentas (el bloqueo de Identity es por cuenta y no frena el relleno masivo de credenciales).
        // Pasado el limite se responde igual que con una credencial incorrecta, sin comprobar nada y con el mismo coste.
        string ipLogin = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        if (!_limitador.Permitir("login:ip:" + ipLogin, MaximoLoginsPorIp, VentanaLoginPorIp))
        {
            IgualarTiempoDeLogin(modelo.Contrasena);
            _logger.LogWarning("Demasiados intentos de inicio de sesion desde {Ip}.", ipLogin);
            ModelState.AddModelError(string.Empty, this.Texto("Correo electrónico o contraseña incorrectos."));
            return View(modelo);
        }

        UsuarioRadio? usuario = await _userManager.FindByEmailAsync(modelo.Email);

        if (usuario is null)
        {
            // Mismo coste que con una cuenta existente (PBKDF2): el tiempo de respuesta no revela si el correo esta registrado.
            IgualarTiempoDeLogin(modelo.Contrasena);
            ModelState.AddModelError(string.Empty, this.Texto("Correo electrónico o contraseña incorrectos."));
            return View(modelo);
        }

        Microsoft.AspNetCore.Identity.SignInResult resultado = await _signInManager.PasswordSignInAsync(
            usuario,
            modelo.Contrasena,
            modelo.Recordarme,
            lockoutOnFailure: true);

        if (resultado.Succeeded)
        {
            _logger.LogInformation("Inicio de sesión exitoso: {Indicativo}", usuario.Indicativo);
            registroPanel?.AnotarAcceso(usuario.Id, usuario.Indicativo, ipLogin);

            await AplicarTemaGuardadoAsync(usuario.Id);

            if (!string.IsNullOrWhiteSpace(urlRetorno) && Url.IsLocalUrl(urlRetorno))
            {
                return Redirect(urlRetorno);
            }

            return RedirectToAction("Index", "Inicio");
        }

        if (resultado.IsLockedOut)
        {
            // M1 (auditoria 2026-11-27): mensaje unico; "cuenta bloqueada" solo aparecia para correos registrados (oraculo de enumeracion)
            // y mentia con "unos minutos" cuando el bloqueo lo puso el administrador (L1).
            _logger.LogWarning("Cuenta bloqueada: {UsuarioId}", usuario.Id);
        }

        ModelState.AddModelError(string.Empty, this.Texto("Correo electrónico o contraseña incorrectos."));
        return View(modelo);
    }

    /// <summary>
    /// Cierra la sesión del usuario actual.
    /// </summary>
    /// <returns>Redirección a la página de inicio.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> CerrarSesion()
    {
        await _signInManager.SignOutAsync();
        _logger.LogInformation("Usuario cerró sesión");
        return RedirectToAction("Index", "Inicio");
    }

    /// <summary>
    /// Muestra el perfil del usuario autenticado.
    /// </summary>
    /// <returns>Vista del perfil del usuario.</returns>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Perfil()
    {
        UsuarioRadio? usuario = await _userManager.GetUserAsync(User);

        if (usuario is null)
        {
            return RedirectToAction(nameof(IniciarSesion));
        }

        PerfilViewModel modelo = new()
        {
            Indicativo = usuario.Indicativo,
            Nombre = usuario.Nombre,
            Email = usuario.Email ?? string.Empty,
            Localizador = usuario.Localizador,
            Biografia = usuario.Biografia,
            RegionItu = usuario.RegionItu,
            FechaRegistro = usuario.FechaRegistro
        };

        return View(modelo);
    }

    /// <summary>
    /// Muestra el formulario de edición de perfil.
    /// </summary>
    /// <returns>Vista del formulario de edición.</returns>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> EditarPerfil()
    {
        UsuarioRadio? usuario = await _userManager.GetUserAsync(User);

        if (usuario is null)
        {
            return RedirectToAction(nameof(IniciarSesion));
        }

        EditarPerfilViewModel modelo = new()
        {
            Indicativo = usuario.Indicativo,
            Nombre = usuario.Nombre,
            Localizador = usuario.Localizador,
            Biografia = usuario.Biografia,
            RegionItu = usuario.RegionItu
        };

        return View(modelo);
    }

    /// <summary>
    /// Procesa el formulario de edición de perfil.
    /// </summary>
    /// <param name="modelo">Datos del formulario de edición.</param>
    /// <returns>Redirección al perfil si la edición es exitosa, o la vista con errores.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> EditarPerfil(EditarPerfilViewModel modelo)
    {
        if (!ModelState.IsValid)
        {
            return View(modelo);
        }

        UsuarioRadio? usuario = await _userManager.GetUserAsync(User);

        if (usuario is null)
        {
            return RedirectToAction(nameof(IniciarSesion));
        }

        usuario.Indicativo = modelo.Indicativo.ToUpperInvariant();
        usuario.UserName = modelo.Indicativo.ToUpperInvariant();
        usuario.Nombre = modelo.Nombre;
        usuario.Localizador = modelo.Localizador?.ToUpperInvariant();
        usuario.Biografia = modelo.Biografia;
        usuario.RegionItu = modelo.RegionItu;

        IdentityResult resultado = await _userManager.UpdateAsync(usuario);

        if (resultado.Succeeded)
        {
            _logger.LogInformation("Perfil actualizado: {Indicativo}", usuario.Indicativo);
            TempData["MensajeExito"] = this.Texto("Perfil actualizado correctamente.");
            return RedirectToAction(nameof(Perfil));
        }

        foreach (IdentityError error in resultado.Errors)
        {
            ModelState.AddModelError(string.Empty, TraducirErrorIdentity(error));
        }

        return View(modelo);
    }

    /// <summary>
    /// Pagina Mi cuenta: agrupa estado del correo, cambio de contrasena y edicion de perfil.
    /// </summary>
    /// <returns>Vista de Mi cuenta.</returns>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> MiCuenta()
    {
        UsuarioRadio? usuario = await _userManager.GetUserAsync(User);
        if (usuario is null)
        {
            return RedirectToAction(nameof(IniciarSesion));
        }

        return View(new MiCuentaViewModel
        {
            Indicativo = usuario.Indicativo,
            Email = usuario.Email ?? string.Empty,
            EmailVerificado = await _userManager.IsEmailConfirmedAsync(usuario)
        });
    }

    /// <summary>
    /// Muestra el formulario de cambio de contrasena.
    /// </summary>
    /// <returns>Vista del formulario.</returns>
    [HttpGet]
    [Authorize]
    public IActionResult CambiarContrasena() => View(new CambiarContrasenaViewModel());

    /// <summary>
    /// Cambia la contrasena del usuario autenticado (pide la actual, valida la politica y renueva sello y sesion).
    /// </summary>
    /// <param name="modelo">Datos del formulario.</param>
    /// <returns>Redireccion a Mi cuenta si va bien, o la vista con errores.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> CambiarContrasena(CambiarContrasenaViewModel modelo)
    {
        if (!ModelState.IsValid)
        {
            return View(modelo);
        }

        UsuarioRadio? usuario = await _userManager.GetUserAsync(User);
        if (usuario is null)
        {
            return RedirectToAction(nameof(IniciarSesion));
        }

        // Limite anti fuerza bruta de la contrasena actual (ChangePasswordAsync no cuenta fallos de bloqueo).
        if (!_limitador.Permitir("cambiopass:" + usuario.Id, 10, VentanaEnvios))
        {
            ModelState.AddModelError(string.Empty, this.Texto("Demasiados intentos. Inténtalo de nuevo más tarde."));
            return View(modelo);
        }

        IdentityResult resultado = await _userManager.ChangePasswordAsync(usuario, modelo.ContrasenaActual, modelo.ContrasenaNueva);
        if (!resultado.Succeeded)
        {
            foreach (IdentityError error in resultado.Errors)
            {
                ModelState.AddModelError(string.Empty, TraducirErrorIdentity(error));
            }

            return View(modelo);
        }

        // El sello de seguridad cambio: se renueva la cookie de esta sesion (las demas quedan invalidadas).
        await _signInManager.RefreshSignInAsync(usuario);
        _logger.LogInformation("Contraseña cambiada: {Indicativo}", usuario.Indicativo);
        TempData["MensajeExito"] = this.Texto("Contraseña cambiada correctamente.");
        return RedirectToAction(nameof(MiCuenta));
    }

    /// <summary>
    /// Envia (o reenvia) el enlace de verificacion del correo al usuario autenticado.
    /// </summary>
    /// <returns>Redireccion a Mi cuenta con el resultado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> EnviarVerificacion()
    {
        UsuarioRadio? usuario = await _userManager.GetUserAsync(User);
        if (usuario is null)
        {
            return RedirectToAction(nameof(IniciarSesion));
        }

        if (await _userManager.IsEmailConfirmedAsync(usuario))
        {
            TempData["MensajeExito"] = this.Texto("Tu correo ya está verificado.");
            return RedirectToAction(nameof(MiCuenta));
        }

        if (!PermitirEnvio("verificar", usuario.Id))
        {
            TempData["MensajeError"] = this.Texto("Demasiadas solicitudes. Inténtalo de nuevo más tarde.");
            return RedirectToAction(nameof(MiCuenta));
        }

        bool enviado = await IntentarEnviarVerificacionAsync(usuario);
        if (enviado)
        {
            TempData["MensajeExito"] = this.Texto("Te hemos enviado un enlace de verificación. Caduca y solo sirve una vez.");
        }
        else
        {
            TempData["MensajeError"] = this.Texto("No se pudo enviar el correo ahora. Inténtalo más tarde.");
        }

        return RedirectToAction(nameof(MiCuenta));
    }

    /// <summary>
    /// Pagina de confirmacion de correo a la que lleva el enlace. Solo muestra el boton: confirma el POST, para que un
    /// escaner de correo que abra el enlace no consuma el token.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <param name="token">Token codificado.</param>
    /// <returns>Vista de confirmacion.</returns>
    [HttpGet]
    public IActionResult ConfirmarEmail(string? usuarioId, string? token)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return View(new ConfirmarEmailViewModel { UsuarioId = usuarioId ?? string.Empty, Token = token ?? string.Empty });
    }

    /// <summary>
    /// Confirma el correo con el token (un solo uso: la confirmacion renueva el sello de seguridad).
    /// </summary>
    /// <param name="modelo">Identificador y token.</param>
    /// <returns>Vista con el resultado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmarEmail(ConfirmarEmailViewModel modelo)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        string? token = ServicioCorreosCuenta.DecodificarToken(modelo.Token);
        UsuarioRadio? usuario = string.IsNullOrWhiteSpace(modelo.UsuarioId) ? null : await _userManager.FindByIdAsync(modelo.UsuarioId);

        bool correcto = false;
        // Un enlace ya usado no vale: si el correo ya esta verificado el token se da por consumido.
        if (usuario is not null && token is not null && !usuario.EmailConfirmed)
        {
            IdentityResult resultado = await _userManager.ConfirmEmailAsync(usuario, token);
            correcto = resultado.Succeeded;
            if (correcto)
            {
                _logger.LogInformation("Correo verificado: {Indicativo}", usuario.Indicativo);
            }
        }

        modelo.Resultado = correcto;
        return View(modelo);
    }

    /// <summary>
    /// Muestra el formulario para pedir el enlace de restablecimiento de contrasena.
    /// </summary>
    /// <returns>Vista del formulario.</returns>
    [HttpGet]
    public IActionResult OlvideContrasena() => View(new OlvideContrasenaViewModel());

    /// <summary>
    /// Envia el enlace de restablecimiento si el correo existe. La respuesta es siempre la misma (no revela si existe).
    /// </summary>
    /// <param name="modelo">Correo de la cuenta.</param>
    /// <returns>Vista de confirmacion neutra.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> OlvideContrasena(OlvideContrasenaViewModel modelo)
    {
        if (!ModelState.IsValid)
        {
            return View(modelo);
        }

        string correo = modelo.Email.Trim();
        if (PermitirEnvio("restablecer", correo.ToUpperInvariant()))
        {
            UsuarioRadio? usuario = await _userManager.FindByEmailAsync(correo);
            if (usuario is not null)
            {
                // El token y el envio (SMTP, hasta 15 s) van fuera de la peticion: con cuenta o sin ella la respuesta tarda lo mismo.
                string usuarioId = usuario.Id;
                Func<string, string, string> constructor = ConstructorDeEnlaceIndependiente(nameof(RestablecerContrasena));
                _ejecutor.Encolar(async (proveedor, ct) =>
                {
                    UserManager<UsuarioRadio> gestor = proveedor.GetRequiredService<UserManager<UsuarioRadio>>();
                    UsuarioRadio? destino = await gestor.FindByIdAsync(usuarioId);
                    if (destino is null)
                    {
                        return;
                    }

                    try
                    {
                        await proveedor.GetRequiredService<IServicioCorreosCuenta>().EnviarRestablecimientoAsync(destino, constructor, ct);
                    }
                    catch (Exception ex)
                    {
                        proveedor.GetRequiredService<ILogger<CuentaController>>().LogError(ex, "No se pudo enviar el correo de restablecimiento a {UsuarioId}.", usuarioId);
                    }
                });
            }
        }
        else
        {
            _logger.LogWarning("Limite de restablecimientos superado desde {Ip}.", HttpContext.Connection.RemoteIpAddress);
        }

        return View("OlvideContrasenaEnviada");
    }

    /// <summary>
    /// Muestra el formulario para fijar la contrasena nueva con el enlace recibido.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <param name="token">Token codificado.</param>
    /// <returns>Vista del formulario.</returns>
    [HttpGet]
    public IActionResult RestablecerContrasena(string? usuarioId, string? token)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return View(new RestablecerContrasenaViewModel { UsuarioId = usuarioId ?? string.Empty, Token = token ?? string.Empty });
    }

    /// <summary>
    /// Restablece la contrasena con el token (un solo uso y con caducidad).
    /// </summary>
    /// <param name="modelo">Datos del formulario.</param>
    /// <returns>Vista de exito o el formulario con errores.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RestablecerContrasena(RestablecerContrasenaViewModel modelo)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!ModelState.IsValid)
        {
            return View(modelo);
        }

        string? token = ServicioCorreosCuenta.DecodificarToken(modelo.Token);
        UsuarioRadio? usuario = await _userManager.FindByIdAsync(modelo.UsuarioId);
        if (usuario is null || token is null)
        {
            ModelState.AddModelError(string.Empty, this.Texto("El enlace no es válido o ha caducado."));
            return View(modelo);
        }

        IdentityResult resultado = await _userManager.ResetPasswordAsync(usuario, token, modelo.ContrasenaNueva);
        if (!resultado.Succeeded)
        {
            foreach (IdentityError error in resultado.Errors)
            {
                ModelState.AddModelError(string.Empty, TraducirErrorIdentity(error));
            }

            return View(modelo);
        }

        // Recibir el enlace en el correo demuestra su propiedad.
        if (!await _userManager.IsEmailConfirmedAsync(usuario))
        {
            string tokenEmail = await _userManager.GenerateEmailConfirmationTokenAsync(usuario);
            await _userManager.ConfirmEmailAsync(usuario, tokenEmail);
        }

        _logger.LogInformation("Contraseña restablecida: {Indicativo}", usuario.Indicativo);
        return View("ContrasenaRestablecida");
    }

    /// <summary>Aplica los limites por IP y por usuario/correo a un tipo de envio.</summary>
    private bool PermitirEnvio(string tipo, string? clavePersona)
    {
        string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        if (!_limitador.Permitir($"{tipo}:ip:{ip}", Math.Max(1, _opcionesCorreo.MaximoPorIpYHora), VentanaEnvios))
        {
            return false;
        }

        if (clavePersona is null)
        {
            return true;
        }

        int maximoPersona = Math.Max(1, _opcionesCorreo.MaximoPorUsuarioYHora);
        if (tipo == "restablecer")
        {
            // M2 (revision 2026-11-27): la cuota por correo se cuenta tambien por origen. Un tercero que escribe el correo de otra persona gasta SU cuota de
            // origen, no la de la victima desde su propia IP; el tope global por correo es mayor y solo frena el correo basura.
            return _limitador.Permitir($"{tipo}:u:{clavePersona}:ip:{ip}", maximoPersona, VentanaEnvios)
                && _limitador.Permitir($"{tipo}:u:{clavePersona}", maximoPersona * FactorTopeGlobalPorCorreo, VentanaEnvios);
        }

        return _limitador.Permitir($"{tipo}:u:{clavePersona}", maximoPersona, VentanaEnvios);
    }

    /// <summary>Calcula una verificacion de contrasena contra un hash ficticio para que un login de cuenta inexistente cueste lo mismo que uno real.</summary>
    /// <param name="contrasena">Contrasena escrita.</param>
    private void IgualarTiempoDeLogin(string? contrasena)
    {
        string hash = _hashFicticio ??= _userManager.PasswordHasher.HashPassword(new UsuarioRadio(), Guid.NewGuid().ToString("N"));
        _userManager.PasswordHasher.VerifyHashedPassword(new UsuarioRadio(), hash, contrasena ?? string.Empty);
    }

    /// <summary>
    /// Devuelve un constructor de enlaces que no depende de la peticion (que habra terminado cuando se use): resuelve ahora la ruta y la
    /// base y sustituye despues el identificador y el token.
    /// </summary>
    /// <param name="accion">Accion del controlador de cuenta.</param>
    /// <returns>Funcion que construye el enlace absoluto.</returns>
    private Func<string, string, string> ConstructorDeEnlaceIndependiente(string accion)
    {
        const string MarcaUsuario = "MARCAUSUARIOZZ";
        const string MarcaToken = "MARCATOKENZZ";
        string plantilla = ConstruirEnlace(accion, MarcaUsuario, MarcaToken);
        return (usuarioId, token) => plantilla
            .Replace(MarcaUsuario, Uri.EscapeDataString(usuarioId), StringComparison.Ordinal)
            .Replace(MarcaToken, Uri.EscapeDataString(token), StringComparison.Ordinal);
    }

    /// <summary>Construye la URL absoluta de un enlace de cuenta (URL base configurada o la de la peticion).</summary>
    private string ConstruirEnlace(string accion, string usuarioId, string token)
    {
        string ruta = Url.Action(accion, "Cuenta", new { usuarioId, token }) ?? string.Empty;
        string baseUrl = string.IsNullOrWhiteSpace(_opcionesCorreo.UrlBase)
            ? $"{Request.Scheme}://{Request.Host}"
            : _opcionesCorreo.UrlBase.TrimEnd('/');
        return baseUrl + ruta;
    }

    /// <summary>Envia el correo de verificacion sin propagar fallos (Art. 19).</summary>
    private async Task<bool> IntentarEnviarVerificacionAsync(UsuarioRadio usuario)
    {
        try
        {
            await _correos.EnviarVerificacionAsync(usuario, (id, token) => ConstruirEnlace(nameof(ConfirmarEmail), id, token), HttpContext.RequestAborted);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo enviar el correo de verificación a {UsuarioId}.", usuario.Id);
            return false;
        }
    }

    /// <summary>
    /// Traduce los mensajes de error de ASP.NET Identity al español.
    /// </summary>
    /// <param name="error">Error de Identity a traducir.</param>
    /// <returns>Mensaje de error traducido al español.</returns>
    private string TraducirErrorIdentity(IdentityError error)
    {
        return error.Code switch
        {
            "DuplicateUserName" => this.Texto("Ya existe un usuario con ese indicativo."),
            "DuplicateEmail" => this.Texto("Ya existe un usuario con ese correo electrónico."),
            "InvalidEmail" => this.Texto("El correo electrónico no es válido."),
            "PasswordTooShort" => this.Texto("La contraseña es demasiado corta (mínimo 8 caracteres)."),
            "PasswordRequiresDigit" => this.Texto("La contraseña debe contener al menos un número."),
            "PasswordRequiresLower" => this.Texto("La contraseña debe contener al menos una letra minúscula."),
            "PasswordRequiresUpper" => this.Texto("La contraseña debe contener al menos una letra mayúscula."),
            "PasswordRequiresNonAlphanumeric" => this.Texto("La contraseña debe contener al menos un carácter especial."),
            "PasswordRequiresUniqueChars" => this.Texto("La contraseña debe contener caracteres más variados."),
            "InvalidUserName" => this.Texto("El indicativo contiene caracteres no permitidos."),
            "PasswordMismatch" => this.Texto("La contraseña actual no es correcta."),
            "InvalidToken" => this.Texto("El enlace no es válido o ha caducado."),
            _ => error.Description
        };
    }

    /// <summary>
    /// Tras iniciar sesion, lleva el tema guardado en <c>preferencias_ui</c> a la cookie del navegador para que
    /// le acompane desde cualquier dispositivo. Nunca rompe el inicio de sesion: si la columna no existe o la
    /// lectura falla, se conserva el tema que ya tuviera el navegador (Art. 19).
    /// </summary>
    private async Task AplicarTemaGuardadoAsync(string usuarioId)
    {
        try
        {
            string? json = await _repositorioPreferencias.ObtenerJsonAsync(usuarioId, HttpContext.RequestAborted);
            string? tema = PreferenciasApariencia.ExtraerTema(json);
            if (!string.IsNullOrWhiteSpace(tema))
            {
                CookieTema.Escribir(Response, tema, Request.IsHttps);
            }

            // Idioma (PRP i18n-web): si el perfil tiene idioma se aplica y se actualiza la cookie; si no, se guarda
            // en el perfil el de la cookie.
            string? idiomaPerfil = PreferenciaIdioma.Extraer(json, IdiomasDisponibles.Registro);
            if (idiomaPerfil is not null)
            {
                CookieIdioma.Escribir(Response, idiomaPerfil, Request.IsHttps);
            }
            else
            {
                string? idiomaCookie = CookieIdioma.Leer(Request, IdiomasDisponibles.Registro);
                if (idiomaCookie is not null)
                {
                    await _repositorioPreferencias.GuardarJsonAsync(usuarioId, PreferenciaIdioma.Fusionar(json, idiomaCookie), HttpContext.RequestAborted);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudieron leer las preferencias de apariencia de {UsuarioId}; se usa el tema del navegador.", usuarioId);
        }
    }
}
