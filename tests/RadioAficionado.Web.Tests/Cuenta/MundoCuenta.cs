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
using RadioAficionado.Web.Tests.Movil;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>Enviador de pruebas que guarda los mensajes en memoria.</summary>
public sealed class EnviadorCorreoCaptura : IEnviadorCorreo
{
    private readonly List<MensajeCorreo> _mensajes = new();

    /// <summary>Mensajes enviados.</summary>
    public IReadOnlyList<MensajeCorreo> Mensajes
    {
        get
        {
            lock (_mensajes)
            {
                return _mensajes.ToList();
            }
        }
    }

    /// <inheritdoc />
    public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken cancelacion = default)
    {
        lock (_mensajes)
        {
            _mensajes.Add(mensaje);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Ejecutor de pruebas que hace el trabajo en la propia llamada (la peticion termina con el correo ya enviado: pruebas deterministas).</summary>
/// <param name="ambitos">Fabrica de ambitos.</param>
public sealed class EjecutorEnLinea(IServiceScopeFactory ambitos) : IEjecutorSegundoPlano
{
    /// <inheritdoc />
    public void Encolar(Func<IServiceProvider, CancellationToken, Task> trabajo)
    {
        using IServiceScope ambito = ambitos.CreateScope();
        trabajo(ambito.ServiceProvider, CancellationToken.None).GetAwaiter().GetResult();
    }
}

/// <summary>Ejecutor de pruebas que guarda los trabajos sin ejecutarlos hasta que se pide.</summary>
/// <param name="ambitos">Fabrica de ambitos.</param>
public sealed class EjecutorDiferido(IServiceScopeFactory ambitos) : IEjecutorSegundoPlano
{
    private readonly List<Func<IServiceProvider, CancellationToken, Task>> _pendientes = new();

    /// <summary>Trabajos encolados y aun sin ejecutar.</summary>
    public int Pendientes => _pendientes.Count;

    /// <inheritdoc />
    public void Encolar(Func<IServiceProvider, CancellationToken, Task> trabajo) => _pendientes.Add(trabajo);

    /// <summary>Ejecuta todos los trabajos pendientes.</summary>
    /// <returns>Tarea.</returns>
    public async Task EjecutarTodosAsync()
    {
        foreach (Func<IServiceProvider, CancellationToken, Task> trabajo in _pendientes.ToList())
        {
            using IServiceScope ambito = ambitos.CreateScope();
            await trabajo(ambito.ServiceProvider, CancellationToken.None);
        }

        _pendientes.Clear();
    }
}

/// <summary>
/// Web real en memoria (EF InMemory, correo capturado) para probar de extremo a extremo la seguridad de la cuenta.
/// </summary>
public sealed class MundoCuenta : WebApplicationFactory<Program>
{
    /// <summary>Contrasena valida de los usuarios de prueba.</summary>
    public const string Contrasena = "Abcdef1!xyz";

    private readonly string _bd = "cuenta_" + Guid.NewGuid().ToString("N");

    /// <summary>Correo capturado.</summary>
    public EnviadorCorreoCaptura Correo { get; } = new();

    /// <summary>Registro capturado.</summary>
    public ProveedorLogCaptura Log { get; } = new();

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:RadioAficionado", "Host=127.0.0.1;Port=1;Database=prueba;Username=prueba;Timeout=1");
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

    /// <summary>Crea un usuario con la contrasena de pruebas.</summary>
    /// <param name="nombre">Nombre de usuario (minusculas y digitos).</param>
    /// <returns>Identificador del usuario.</returns>
    public async Task<string> CrearUsuarioAsync(string nombre)
    {
        using IServiceScope ambito = Services.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        UsuarioRadio usuario = new() { UserName = nombre, Email = nombre + "@ejemplo.test", Indicativo = nombre.ToUpperInvariant(), Nombre = nombre, FechaRegistro = DateTime.UtcNow };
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

    /// <summary>Cliente HTTPS con cookies y sin redirecciones automaticas (la cookie de sesion es Secure).</summary>
    /// <returns>Cliente.</returns>
    public HttpClient ClienteConCookies() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("https://localhost")
    });

    /// <summary>Descarga una pagina.</summary>
    /// <param name="cliente">Cliente.</param>
    /// <param name="ruta">Ruta.</param>
    /// <returns>Cuerpo HTML.</returns>
    public static async Task<string> PedirAsync(HttpClient cliente, string ruta)
    {
        using HttpResponseMessage respuesta = await cliente.GetAsync(ruta);
        return await respuesta.Content.ReadAsStringAsync();
    }

    /// <summary>Envia un formulario obteniendo antes el token antiforgery de la pagina indicada.</summary>
    /// <param name="cliente">Cliente.</param>
    /// <param name="rutaFormulario">Pagina que contiene el token antiforgery.</param>
    /// <param name="rutaPost">Destino del POST.</param>
    /// <param name="campos">Campos del formulario.</param>
    /// <returns>Respuesta y cuerpo.</returns>
    public static async Task<(HttpStatusCode Estado, string Cuerpo, Uri? Redireccion)> EnviarFormularioAsync(
        HttpClient cliente, string rutaFormulario, string rutaPost, IDictionary<string, string> campos)
    {
        string html = await PedirAsync(cliente, rutaFormulario);
        Match coincidencia = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!coincidencia.Success)
        {
            throw new InvalidOperationException("La pagina " + rutaFormulario + " no trae token antiforgery.");
        }

        Dictionary<string, string> datos = new(campos) { ["__RequestVerificationToken"] = coincidencia.Groups[1].Value };
        using HttpResponseMessage respuesta = await cliente.PostAsync(rutaPost, new FormUrlEncodedContent(datos));
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(), respuesta.Headers.Location);
    }

    /// <summary>Inicia sesion con correo y contrasena.</summary>
    /// <param name="cliente">Cliente.</param>
    /// <param name="correo">Correo.</param>
    /// <param name="contrasena">Contrasena.</param>
    /// <returns>True si el inicio de sesion redirige (correcto).</returns>
    public static async Task<bool> IniciarSesionAsync(HttpClient cliente, string correo, string contrasena = Contrasena)
    {
        (HttpStatusCode estado, _, _) = await EnviarFormularioAsync(cliente, "/Cuenta/IniciarSesion", "/Cuenta/IniciarSesion",
            new Dictionary<string, string> { ["Email"] = correo, ["Contrasena"] = contrasena });
        return estado == HttpStatusCode.Redirect;
    }

    /// <summary>Extrae de un correo capturado el enlace (ruta y consulta) con el token.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <returns>Ruta relativa con consulta.</returns>
    public static string RutaDelEnlace(MensajeCorreo mensaje)
    {
        return new Uri(mensaje.EnlaceSensible!).PathAndQuery;
    }
}
