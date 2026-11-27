using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Data;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Tests.Cuenta;
using RadioAficionado.Web.Tests.Movil;

namespace RadioAficionado.Web.Tests.Admin;

/// <summary>
/// Web real en memoria para probar el panel de administracion: propietario "admin" (<c>Sitio:Propietarios</c>), carpeta de ajustes
/// temporal y correo capturado.
/// </summary>
public sealed class MundoAdmin : WebApplicationFactory<Program>
{
    /// <summary>Contrasena de los usuarios de prueba.</summary>
    public const string Contrasena = MundoCuenta.Contrasena;

    /// <summary>Identificador fijo del usuario "admin": el panel compara por Id, nunca por nombre (auditoria 2026-11-27, H1).</summary>
    public const string IdAdmin = "00000000-0000-0000-0000-00000000ad01";

    private readonly string _bd = "admin_" + Guid.NewGuid().ToString("N");

    /// <summary>Carpeta temporal de los ajustes del panel.</summary>
    public string CarpetaAjustes { get; } = Path.Combine(Path.GetTempPath(), "ra-admin-" + Guid.NewGuid().ToString("N"));

    /// <summary>Correo capturado.</summary>
    public EnviadorCorreoCaptura Correo { get; } = new();

    /// <summary>Registro capturado.</summary>
    public ProveedorLogCaptura Log { get; } = new();

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:RadioAficionado", "Host=127.0.0.1;Port=1;Database=prueba;Username=prueba;Timeout=1");
        builder.UseSetting("Sitio:Propietarios:0", IdAdmin);
        builder.UseSetting("Sitio:RutaAjustes", CarpetaAjustes);
        builder.ConfigureServices(servicios =>
        {
            List<ServiceDescriptor> eliminar = servicios
                .Where(d => d.ServiceType == typeof(DbContextOptions<ContextoIdentidadRadioAficionado>)
                    || d.ServiceType == typeof(ContextoIdentidadRadioAficionado)
                    || (d.ServiceType.IsGenericType && d.ServiceType.GenericTypeArguments.Contains(typeof(ContextoIdentidadRadioAficionado))))
                .ToList();
            foreach (ServiceDescriptor d in eliminar)
            {
                servicios.Remove(d);
            }

            servicios.AddDbContext<ContextoIdentidadRadioAficionado>(o => o.UseInMemoryDatabase(_bd));
            servicios.RemoveAll<IEnviadorCorreo>();
            servicios.AddSingleton<IEnviadorCorreo>(Correo);
            servicios.RemoveAll<IEjecutorSegundoPlano>();
            servicios.AddSingleton<IEjecutorSegundoPlano, EjecutorEnLinea>();
            servicios.AddSingleton<ILoggerProvider>(Log);
        });
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(CarpetaAjustes))
        {
            try
            {
                Directory.Delete(CarpetaAjustes, recursive: true);
            }
            catch (IOException)
            {
                // Carpeta temporal: si no se puede borrar ahora, el sistema la limpiara.
            }
        }
    }

    /// <summary>Crea un usuario con la contrasena de pruebas.</summary>
    /// <param name="nombre">Nombre de usuario (minusculas y digitos).</param>
    /// <returns>Identificador del usuario.</returns>
    public async Task<string> CrearUsuarioAsync(string nombre)
    {
        using IServiceScope ambito = Services.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        UsuarioRadio usuario = new() { Id = nombre == "admin" ? IdAdmin : Guid.NewGuid().ToString(), UserName = nombre, Email = nombre + "@ejemplo.test", Indicativo = nombre.ToUpperInvariant(), Nombre = nombre, FechaRegistro = DateTime.UtcNow };
        IdentityResult resultado = await usuarios.CreateAsync(usuario, Contrasena);
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(string.Join(";", resultado.Errors.Select(e => e.Description)));
        }

        return usuario.Id;
    }

    /// <summary>Lee un usuario de la base de datos.</summary>
    /// <param name="nombre">Nombre de usuario.</param>
    /// <returns>Usuario o null.</returns>
    public async Task<UsuarioRadio?> LeerUsuarioAsync(string nombre)
    {
        using IServiceScope ambito = Services.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        return await usuarios.FindByNameAsync(nombre);
    }

    /// <summary>Cliente HTTPS con cookies y sin redirecciones automaticas.</summary>
    /// <returns>Cliente.</returns>
    public HttpClient Cliente() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("https://localhost")
    });

    /// <summary>Crea el usuario y devuelve un cliente con la sesion iniciada.</summary>
    /// <param name="nombre">Nombre de usuario.</param>
    /// <returns>Cliente autenticado.</returns>
    public async Task<HttpClient> ClienteAutenticadoAsync(string nombre)
    {
        await CrearUsuarioAsync(nombre);
        HttpClient cliente = Cliente();
        if (!await MundoCuenta.IniciarSesionAsync(cliente, nombre + "@ejemplo.test"))
        {
            throw new InvalidOperationException("No se pudo iniciar sesion como " + nombre);
        }

        return cliente;
    }

    /// <summary>Envia un formulario tomando el token antiforgery de la pagina indicada.</summary>
    /// <param name="cliente">Cliente.</param>
    /// <param name="rutaFormulario">Pagina con el token.</param>
    /// <param name="rutaPost">Destino.</param>
    /// <param name="campos">Campos.</param>
    /// <returns>Estado, cuerpo y redireccion.</returns>
    public static Task<(HttpStatusCode Estado, string Cuerpo, Uri? Redireccion)> EnviarAsync(
        HttpClient cliente, string rutaFormulario, string rutaPost, IDictionary<string, string> campos)
        => MundoCuenta.EnviarFormularioAsync(cliente, rutaFormulario, rutaPost, campos);

    /// <summary>Extrae de la pagina el identificador del usuario (campo oculto) de la fila de un indicativo.</summary>
    /// <param name="html">HTML del listado.</param>
    /// <param name="indicativo">Indicativo.</param>
    /// <returns>Identificador.</returns>
    public static string IdDeFila(string html, string indicativo)
    {
        Match fila = Regex.Match(html, "<th scope=\"row\">\\s*" + Regex.Escape(indicativo) + "\\b.*?name=\"id\" value=\"([^\"]+)\"", RegexOptions.Singleline);
        if (!fila.Success)
        {
            throw new InvalidOperationException("No se encontro la fila de " + indicativo);
        }

        return fila.Groups[1].Value;
    }
}
