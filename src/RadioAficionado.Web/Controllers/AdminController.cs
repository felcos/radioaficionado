using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Admin;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Servicios.Movil;
using RadioAficionado.Web.ViewModels.Admin;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Panel de administracion del sitio. Solo el propietario (<c>Sitio:Propietarios</c>) accede; el resto recibe un 404 uniforme.
/// Todas las acciones que cambian algo son POST con antiforgery y quedan auditadas en el registro.
/// </summary>
[FiltroAccesoAdmin]
public sealed class AdminController(
    UserManager<UsuarioRadio> usuarios,
    IAlmacenAjustesCorreo almacen,
    IProveedorOpcionesCorreo proveedorOpciones,
    IOptions<OpcionesCorreo> opcionesCorreo,
    IEnviadorCorreo enviador,
    IServicioCorreosCuenta correos,
    ILimitadorEnviosCorreo limitador,
    RegistroPanelAdmin registro,
    IServicioEliminacionUsuarios eliminacion,
    VerificadorAnilloClaves anillo,
    IConfiguration configuracion,
    IWebHostEnvironment entorno,
    TimeProvider reloj,
    IStringLocalizer<RecursoAdminWeb> textos,
    ILogger<AdminController> logger,
    RadioAficionado.Web.Hubs.RegistroConexionesHub? conexionesHub = null) : Controller
{
    private const int TamanoPagina = 25;
    private const int MaximoFilasCsv = 50_000;
    private static readonly TimeSpan VentanaEnvios = TimeSpan.FromHours(1);
    private const int MaximoEnviosPorHora = 20;

    /// <summary>Portada del panel: lleva al estado del sitio.</summary>
    /// <returns>Redireccion.</returns>
    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(Sitio));

    // ------------------------------------------------------------------ Sitio

    /// <summary>Estado del sitio.</summary>
    /// <returns>Vista de estado.</returns>
    [HttpGet]
    public IActionResult Sitio()
    {
        EstadoAnilloClaves estadoAnillo = anillo.Comprobar();
        OpcionesCorreo efectivas = proveedorOpciones.Obtener();
        SitioAdminViewModel modelo = new()
        {
            Version = typeof(AdminController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? typeof(AdminController).Assembly.GetName().Version?.ToString() ?? "?",
            Entorno = entorno.EnvironmentName,
            HoraUtc = reloj.GetUtcNow(),
            AnilloPersistente = estadoAnillo.Persistente,
            ClavesActivas = estadoAnillo.ClavesActivas,
            SmtpConfigurado = efectivas.Smtp.EstaConfigurado,
            SmtpDelPanel = proveedorOpciones.ProcedeDelPanel(),
            Propietarios = Propietarios(),
            Envios = registro.Envios(),
            RutaAjustes = almacen.RutaFichero
        };
        return View(modelo);
    }

    // ----------------------------------------------------------------- Correo

    /// <summary>Formulario de ajustes de correo.</summary>
    /// <returns>Vista del formulario.</returns>
    [HttpGet]
    public async Task<IActionResult> Correo()
    {
        return View(await ConstruirModeloCorreoAsync());
    }

    /// <summary>Guarda los ajustes de correo (cifrados en fichero).</summary>
    /// <param name="modelo">Datos del formulario.</param>
    /// <returns>Redireccion o el formulario con errores.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Correo(CorreoAdminViewModel modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        IReadOnlyList<(string Campo, string Clave)> errores = ValidadorAjustesCorreo.Validar(
            modelo.Host, modelo.Puerto, modelo.Usuario, modelo.Contrasena, modelo.Remitente, modelo.NombreRemitente, modelo.UrlBase);
        if (errores.Count > 0)
        {
            CorreoAdminViewModel conErrores = await ConstruirModeloCorreoAsync();
            conErrores.Host = modelo.Host;
            conErrores.Puerto = modelo.Puerto;
            conErrores.Usuario = modelo.Usuario;
            conErrores.UsarSsl = modelo.UsarSsl;
            conErrores.Remitente = modelo.Remitente;
            conErrores.NombreRemitente = modelo.NombreRemitente;
            conErrores.UrlBase = modelo.UrlBase;
            foreach ((string campo, string clave) in errores)
            {
                conErrores.Errores[campo] = textos[clave].Value;
            }

            Auditar("correo: guardado rechazado por validacion");
            return View(conErrores);
        }

        AjustesCorreoGuardados? existente = almacen.Leer();
        string? contrasena;
        if (modelo.QuitarContrasena)
        {
            contrasena = null;
        }
        else if (!string.IsNullOrWhiteSpace(modelo.Contrasena))
        {
            contrasena = modelo.Contrasena;
        }
        else
        {
            contrasena = existente?.Contrasena ?? proveedorOpciones.Obtener().Smtp.Contrasena;
        }

        AjustesCorreoGuardados nuevos = new()
        {
            Host = modelo.Host!.Trim(),
            Puerto = modelo.Puerto,
            Usuario = string.IsNullOrWhiteSpace(modelo.Usuario) ? null : modelo.Usuario.Trim(),
            Contrasena = contrasena,
            UsarSsl = modelo.UsarSsl,
            Remitente = modelo.Remitente!.Trim(),
            NombreRemitente = string.IsNullOrWhiteSpace(modelo.NombreRemitente) ? "RadioAficionado" : modelo.NombreRemitente.Trim(),
            UrlBase = string.IsNullOrWhiteSpace(modelo.UrlBase) ? null : modelo.UrlBase.Trim().TrimEnd('/')
        };
        almacen.Guardar(nuevos);
        Auditar($"correo: ajustes guardados (host {nuevos.Host}, puerto {nuevos.Puerto}, ssl {nuevos.UsarSsl}, contrasena {(string.IsNullOrWhiteSpace(contrasena) ? "no" : "si")})");
        TempData["AdminOk"] = textos["Admin_Correo_Guardado"].Value;
        return RedirectToAction(nameof(Correo));
    }

    /// <summary>Envia un correo de prueba al propio administrador.</summary>
    /// <returns>Redireccion con el resultado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorreoPrueba()
    {
        UsuarioRadio? yo = await usuarios.GetUserAsync(User);
        if (yo is null || string.IsNullOrWhiteSpace(yo.Email))
        {
            TempData["AdminError"] = textos["Admin_Prueba_SinCorreo"].Value;
            return RedirectToAction(nameof(Correo));
        }

        if (!limitador.Permitir("admin:envio:" + yo.Id, MaximoEnviosPorHora, VentanaEnvios))
        {
            TempData["AdminError"] = textos["Admin_Prueba_Limite"].Value;
            return RedirectToAction(nameof(Correo));
        }

        bool smtp = opcionesCorreo.Value.Smtp.EstaConfigurado;
        try
        {
            MensajeCorreo mensaje = new(yo.Email, textos["Admin_Prueba_Asunto"].Value, textos["Admin_Prueba_Cuerpo", reloj.GetUtcNow().ToString("u")].Value);
            await enviador.EnviarAsync(mensaje, HttpContext.RequestAborted);
            Auditar($"correo: prueba enviada a {yo.Email} (smtp {(smtp ? "si" : "no")})");
            TempData[smtp ? "AdminOk" : "AdminAviso"] = smtp
                ? textos["Admin_Prueba_Ok", yo.Email].Value
                : textos["Admin_Prueba_SinSmtp"].Value;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Fallo el correo de prueba del panel de administracion.");
            Auditar("correo: prueba fallida (" + ex.GetType().Name + ")");
            TempData["AdminError"] = textos["Admin_Prueba_Error", ex.GetType().Name, ex.Message].Value;
        }

        return RedirectToAction(nameof(Correo));
    }

    /// <summary>Elimina los ajustes del panel y vuelve a la configuracion Email:*.</summary>
    /// <returns>Redireccion.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult CorreoRestablecer()
    {
        almacen.Restablecer();
        Auditar("correo: ajustes del panel restablecidos a la configuracion");
        TempData["AdminOk"] = textos["Admin_Correo_Restablecido"].Value;
        return RedirectToAction(nameof(Correo));
    }

    // --------------------------------------------------------------- Usuarios

    /// <summary>Listado de usuarios con buscador, filtro y paginacion.</summary>
    /// <param name="busqueda">Texto a buscar en indicativo o correo.</param>
    /// <param name="filtro">todos, noverificados o bloqueados.</param>
    /// <param name="pagina">Pagina (base 1).</param>
    /// <returns>Vista del listado.</returns>
    [HttpGet]
    public IActionResult Usuarios(string? busqueda, string? filtro, int pagina = 1)
    {
        (string texto, string filtroNormalizado, IQueryable<UsuarioRadio> consulta) = ConsultaDeUsuarios(busqueda, filtro);
        DateTimeOffset ahora = reloj.GetUtcNow();
        int total = consulta.Count();
        int paginas = Math.Max(1, (int)Math.Ceiling(total / (double)TamanoPagina));
        int actual = Math.Clamp(pagina, 1, paginas);
        List<UsuarioRadio> pagina1 = consulta.OrderByDescending(u => u.FechaRegistro).Skip((actual - 1) * TamanoPagina).Take(TamanoPagina).ToList();
        string? idYo = User.FindFirstValue(ClaimTypes.NameIdentifier);
        List<FilaUsuarioAdmin> filas = pagina1
            .Select(u => new FilaUsuarioAdmin(
                u.Id, u.Indicativo, u.Email, u.EmailConfirmed, u.FechaRegistro,
                u.LockoutEnd.HasValue && u.LockoutEnd.Value > ahora,
                string.Equals(u.Id, idYo, StringComparison.Ordinal),
                EsPropietario(u),
                registro.UltimoAcceso(u.Id)?.Momento,
                registro.UltimoAcceso(u.Id)?.Ip))
            .ToList();
        return View(new UsuariosAdminViewModel { Busqueda = texto, Filtro = filtroNormalizado, Pagina = actual, TamanoPagina = TamanoPagina, Total = total, Filas = filas });
    }

    /// <summary>
    /// Exporta a CSV los usuarios que cumplen el buscador y el filtro del listado. Solo datos de gestion: nunca contrasenas, hashes, sellos de seguridad,
    /// tokens ni telefono. Queda anotado en la auditoria.
    /// </summary>
    /// <param name="busqueda">Texto a buscar.</param>
    /// <param name="filtro">todos, noverificados o bloqueados.</param>
    /// <returns>Fichero CSV (UTF-8 con BOM, para que Excel respete los acentos).</returns>
    [HttpGet]
    public IActionResult ExportarUsuarios(string? busqueda, string? filtro)
    {
        (_, _, IQueryable<UsuarioRadio> consulta) = ConsultaDeUsuarios(busqueda, filtro);
        DateTimeOffset ahora = reloj.GetUtcNow();
        List<UsuarioRadio> lista = consulta.OrderBy(u => u.Indicativo).Take(MaximoFilasCsv).ToList();
        string csv = GeneradorCsvUsuarios.Generar(lista.Select(u => new FilaCsvUsuario(
            u.Id,
            u.Indicativo,
            u.UserName,
            u.Email,
            u.EmailConfirmed,
            u.FechaRegistro,
            u.LockoutEnd.HasValue && u.LockoutEnd.Value > ahora,
            registro.UltimoAcceso(u.Id)?.Momento,
            registro.UltimoAcceso(u.Id)?.Ip)));
        Auditar($"usuarios: exportacion CSV ({lista.Count} filas, filtro {(string.IsNullOrWhiteSpace(filtro) ? "todos" : filtro)})");
        Response.Headers.CacheControl = "no-store";
        byte[] bytes = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray();
        return File(bytes, "text/csv; charset=utf-8", "usuarios-" + ahora.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture) + ".csv");
    }

    /// <summary>Cierra todas las sesiones de un usuario (cookie web, token del movil y conexiones SignalR) sin bloquear la cuenta.</summary>
    /// <param name="id">Identificador del usuario.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CerrarSesiones(string id)
    {
        UsuarioRadio? usuario = await BuscarAsync(id);
        if (usuario is null)
        {
            return VolverAUsuarios(error: "Admin_Usu_NoExiste");
        }

        if (EsYo(usuario))
        {
            Auditar($"usuario {usuario.Indicativo}: cierre de sesiones rechazado (propio)");
            return VolverAUsuarios(error: "Admin_Usu_NoCerrarseASiMismo");
        }

        // Cambiar el sello invalida la cookie y el token del movil en su siguiente peticion; las conexiones de hub abiertas se cortan al momento.
        IdentityResult resultado = await usuarios.UpdateSecurityStampAsync(usuario);
        int cortadas = conexionesHub?.Cortar(usuario.Id) ?? 0;
        Auditar($"usuario {usuario.Indicativo}: sesiones cerradas a la fuerza ({(resultado.Succeeded ? "ok" : "error")}, conexiones de hub cortadas: {cortadas})");
        return resultado.Succeeded ? VolverAUsuarios(ok: "Admin_Usu_SesionesCerradas") : VolverAUsuarios(error: "Admin_Usu_ErrorGenerico");
    }

    /// <summary>Marca el correo de un usuario como verificado.</summary>
    /// <param name="id">Identificador del usuario.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerificarEmail(string id)
    {
        UsuarioRadio? usuario = await BuscarAsync(id);
        if (usuario is null)
        {
            return VolverAUsuarios(error: "Admin_Usu_NoExiste");
        }

        usuario.EmailConfirmed = true;
        IdentityResult resultado = await usuarios.UpdateAsync(usuario);
        Auditar($"usuario {usuario.Indicativo}: correo marcado como verificado ({(resultado.Succeeded ? "ok" : "error")})");
        return resultado.Succeeded ? VolverAUsuarios(ok: "Admin_Usu_Verificado") : VolverAUsuarios(error: "Admin_Usu_ErrorGenerico");
    }

    /// <summary>Envia al usuario el enlace de restablecimiento de contrasena.</summary>
    /// <param name="id">Identificador del usuario.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnviarRestablecimiento(string id)
    {
        UsuarioRadio? usuario = await BuscarAsync(id);
        if (usuario is null)
        {
            return VolverAUsuarios(error: "Admin_Usu_NoExiste");
        }

        if (string.IsNullOrWhiteSpace(usuario.Email))
        {
            return VolverAUsuarios(error: "Admin_Usu_SinCorreo");
        }

        string? idYo = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!limitador.Permitir("admin:envio:" + idYo, MaximoEnviosPorHora, VentanaEnvios))
        {
            return VolverAUsuarios(error: "Admin_Prueba_Limite");
        }

        try
        {
            string baseUrl = string.IsNullOrWhiteSpace(opcionesCorreo.Value.UrlBase) ? $"{Request.Scheme}://{Request.Host}" : opcionesCorreo.Value.UrlBase.TrimEnd('/');
            await correos.EnviarRestablecimientoAsync(
                usuario,
                (usuarioId, token) => baseUrl + (Url.Action("RestablecerContrasena", "Cuenta", new { usuarioId, token }) ?? string.Empty),
                HttpContext.RequestAborted);
            Auditar($"usuario {usuario.Indicativo}: enlace de restablecimiento enviado");
            return VolverAUsuarios(ok: opcionesCorreo.Value.Smtp.EstaConfigurado ? "Admin_Usu_EnlaceEnviado" : "Admin_Usu_EnlaceSoloLog");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo enviar el enlace de restablecimiento desde el panel.");
            Auditar($"usuario {usuario.Indicativo}: fallo al enviar el enlace de restablecimiento ({ex.GetType().Name})");
            return VolverAUsuarios(error: "Admin_Usu_ErrorEnvio");
        }
    }

    /// <summary>Bloquea a un usuario (sin fecha de fin) e invalida sus sesiones.</summary>
    /// <param name="id">Identificador del usuario.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Bloquear(string id)
    {
        UsuarioRadio? usuario = await BuscarAsync(id);
        if (usuario is null)
        {
            return VolverAUsuarios(error: "Admin_Usu_NoExiste");
        }

        if (EsYo(usuario) || EsPropietario(usuario))
        {
            Auditar($"usuario {usuario.Indicativo}: bloqueo rechazado (propio o propietario)");
            return VolverAUsuarios(error: "Admin_Usu_NoBloquearse");
        }

        await usuarios.SetLockoutEnabledAsync(usuario, true);
        IdentityResult resultado = await usuarios.SetLockoutEndDateAsync(usuario, DateTimeOffset.MaxValue);
        await usuarios.UpdateSecurityStampAsync(usuario);
        // H4 (auditoria 2026-11-27): ademas del sello (cookie y movil) y del bloqueo (clave de API), se cortan las conexiones SignalR ya abiertas.
        int cortadas = conexionesHub?.Cortar(usuario.Id) ?? 0;
        Auditar($"usuario {usuario.Indicativo}: bloqueado ({(resultado.Succeeded ? "ok" : "error")}, conexiones de hub cortadas: {cortadas})");
        return resultado.Succeeded ? VolverAUsuarios(ok: "Admin_Usu_OkBloqueado") : VolverAUsuarios(error: "Admin_Usu_ErrorGenerico");
    }

    /// <summary>Desbloquea a un usuario y reinicia sus intentos fallidos.</summary>
    /// <param name="id">Identificador del usuario.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Desbloquear(string id)
    {
        UsuarioRadio? usuario = await BuscarAsync(id);
        if (usuario is null)
        {
            return VolverAUsuarios(error: "Admin_Usu_NoExiste");
        }

        IdentityResult resultado = await usuarios.SetLockoutEndDateAsync(usuario, null);
        await usuarios.ResetAccessFailedCountAsync(usuario);
        Auditar($"usuario {usuario.Indicativo}: desbloqueado ({(resultado.Succeeded ? "ok" : "error")})");
        return resultado.Succeeded ? VolverAUsuarios(ok: "Admin_Usu_Desbloqueado") : VolverAUsuarios(error: "Admin_Usu_ErrorGenerico");
    }

    /// <summary>Primera confirmacion del borrado: pagina de aviso donde hay que escribir el indicativo.</summary>
    /// <param name="id">Identificador del usuario.</param>
    /// <returns>Vista de confirmacion o redireccion si no procede.</returns>
    [HttpGet]
    public async Task<IActionResult> ConfirmarEliminar(string id)
    {
        UsuarioRadio? usuario = await BuscarAsync(id);
        if (usuario is null)
        {
            return VolverAUsuarios(error: "Admin_Usu_NoExiste");
        }

        if (EsYo(usuario) || EsPropietario(usuario))
        {
            return VolverAUsuarios(error: "Admin_Usu_NoEliminarse");
        }

        return View(new ConfirmarEliminarViewModel { Id = usuario.Id, Indicativo = usuario.Indicativo, Email = usuario.Email });
    }

    /// <summary>Segunda confirmacion: elimina al usuario si se escribio su indicativo y se marco la casilla.</summary>
    /// <param name="id">Identificador del usuario.</param>
    /// <param name="confirmacion">Indicativo escrito por el administrador.</param>
    /// <param name="entiendo">Casilla de aceptacion.</param>
    /// <returns>Redireccion al listado o a la confirmacion.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Eliminar(string id, string? confirmacion, bool entiendo)
    {
        UsuarioRadio? usuario = await BuscarAsync(id);
        if (usuario is null)
        {
            return VolverAUsuarios(error: "Admin_Usu_NoExiste");
        }

        if (EsYo(usuario) || EsPropietario(usuario))
        {
            Auditar($"usuario {usuario.Indicativo}: borrado rechazado (propio o propietario)");
            return VolverAUsuarios(error: "Admin_Usu_NoEliminarse");
        }

        if (!entiendo || !string.Equals(confirmacion?.Trim(), usuario.Indicativo, StringComparison.OrdinalIgnoreCase))
        {
            TempData["AdminError"] = textos["Admin_Eliminar_ConfirmacionIncorrecta"].Value;
            return RedirectToAction(nameof(ConfirmarEliminar), new { id });
        }

        string indicativo = usuario.Indicativo;
        try
        {
            // L7 (revision 2026-11-27): los mensajes del foro del usuario pasan a "usuario eliminado" y la cuenta se borra (antes fallaba por la FK Restrict).
            ResultadoEliminacionUsuario resultado = await eliminacion.EliminarAsync(usuario, HttpContext.RequestAborted);
            Auditar($"usuario {indicativo}: ELIMINADO ({(resultado.Correcto ? "ok" : "error")}, hilos reasignados: {resultado.HilosReasignados}, respuestas reasignadas: {resultado.RespuestasReasignadas})");
            if (!resultado.Correcto)
            {
                return VolverAUsuarios(error: "Admin_Usu_ErrorGenerico");
            }

            if (resultado.HilosReasignados + resultado.RespuestasReasignadas > 0)
            {
                TempData["AdminOk"] = textos["Admin_Usu_EliminadoForo", resultado.HilosReasignados, resultado.RespuestasReasignadas].Value;
                return RedirectToAction(nameof(Usuarios));
            }

            return VolverAUsuarios(ok: "Admin_Usu_Eliminado");
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            // L7 (auditoria 2026-11-27): el autor de hilos o respuestas del foro tiene FK Restrict; antes salia un error generico.
            logger.LogWarning(ex, "No se pudo eliminar al usuario {Indicativo}: tiene datos dependientes (foro).", indicativo);
            Auditar($"usuario {indicativo}: borrado rechazado por datos del foro");
            return VolverAUsuarios(error: "Admin_Usu_ErrorForo");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo eliminar al usuario {Indicativo}.", indicativo);
            Auditar($"usuario {indicativo}: fallo al eliminar ({ex.GetType().Name})");
            return VolverAUsuarios(error: "Admin_Usu_ErrorGenerico");
        }
    }

    // -------------------------------------------------------------- Seguridad

    /// <summary>Accesos denegados y acciones recientes.</summary>
    /// <returns>Vista de seguridad.</returns>
    [HttpGet]
    public IActionResult Seguridad()
    {
        return View(new SeguridadAdminViewModel
        {
            Denegados = registro.Denegados(),
            Acciones = registro.Acciones(),
            Accesos = registro.Accesos().Take(100).ToList(),
            RutaAuditoria = registro.RutaAuditoria,
            MaximoDenegados = FiltroAccesoAdmin.MaximoDenegadosPorIp,
            VentanaMinutos = (int)FiltroAccesoAdmin.Ventana.TotalMinutes
        });
    }

    // ---------------------------------------------------------------- Ayudas

    private async Task<CorreoAdminViewModel> ConstruirModeloCorreoAsync()
    {
        OpcionesCorreo efectivas = proveedorOpciones.Obtener();
        UsuarioRadio? yo = await usuarios.GetUserAsync(User);
        return new CorreoAdminViewModel
        {
            Host = efectivas.Smtp.Host,
            Puerto = efectivas.Smtp.Puerto,
            Usuario = efectivas.Smtp.Usuario,
            UsarSsl = efectivas.Smtp.UsarSsl,
            Remitente = efectivas.Smtp.Remitente,
            NombreRemitente = efectivas.Smtp.NombreRemitente,
            UrlBase = efectivas.UrlBase,
            ContrasenaEstablecida = !string.IsNullOrWhiteSpace(efectivas.Smtp.Contrasena),
            ProcedeDelPanel = proveedorOpciones.ProcedeDelPanel(),
            FicheroIlegible = almacen.Ilegible,
            DestinoPrueba = yo?.Email
        };
    }

    private async Task<UsuarioRadio?> BuscarAsync(string? id)
    {
        // La cuenta reservada "usuario eliminado" no se gestiona desde el panel.
        return string.IsNullOrWhiteSpace(id) || ServicioEliminacionUsuarios.EsUsuarioEliminado(id) ? null : await usuarios.FindByIdAsync(id);
    }

    private (string Texto, string Filtro, IQueryable<UsuarioRadio> Consulta) ConsultaDeUsuarios(string? busqueda, string? filtro)
    {
        string texto = (busqueda ?? string.Empty).Trim();
        if (texto.Length > 100)
        {
            texto = texto[..100];
        }

        string filtroNormalizado = filtro is "noverificados" or "bloqueados" ? filtro : "todos";
        IQueryable<UsuarioRadio> consulta = usuarios.Users.Where(u => u.Id != ServicioEliminacionUsuarios.IdUsuarioEliminado);
        if (!string.IsNullOrWhiteSpace(texto))
        {
            string t = texto.ToUpperInvariant();
            consulta = consulta.Where(u => u.Indicativo.ToUpper().Contains(t) || (u.Email != null && u.Email.ToUpper().Contains(t)) || (u.UserName != null && u.UserName.ToUpper().Contains(t)));
        }

        DateTimeOffset ahora = reloj.GetUtcNow();
        if (filtroNormalizado == "noverificados")
        {
            consulta = consulta.Where(u => !u.EmailConfirmed);
        }
        else if (filtroNormalizado == "bloqueados")
        {
            consulta = consulta.Where(u => u.LockoutEnd != null && u.LockoutEnd > ahora);
        }

        return (texto, filtroNormalizado, consulta);
    }

    private IReadOnlyList<string> Propietarios()
    {
        return (configuracion.GetSection(RadioAficionado.Web.Autenticacion.PoliticasWeb.ClaveConfiguracionPropietarios).Get<string[]>() ?? Array.Empty<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();
    }

    private bool EsPropietario(UsuarioRadio usuario)
    {
        // Solo por Id (inmutable): el nombre de usuario es editable y no esta verificado (auditoria 2026-11-27, H1).
        return Propietarios().Any(p => string.Equals(p, usuario.Id, StringComparison.OrdinalIgnoreCase));
    }

    private bool EsYo(UsuarioRadio usuario)
    {
        return string.Equals(usuario.Id, User.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal);
    }

    private IActionResult VolverAUsuarios(string? ok = null, string? error = null)
    {
        if (ok is not null)
        {
            TempData["AdminOk"] = textos[ok].Value;
        }

        if (error is not null)
        {
            TempData["AdminError"] = textos[error].Value;
        }

        return RedirectToAction(nameof(Usuarios));
    }

    private void Auditar(string accion)
    {
        string admin = User.Identity?.Name ?? "?";
        registro.AnotarAccion(admin, accion);
        logger.LogInformation("AUDITORIA-ADMIN {Administrador}: {Accion}", admin, accion);
    }
}
