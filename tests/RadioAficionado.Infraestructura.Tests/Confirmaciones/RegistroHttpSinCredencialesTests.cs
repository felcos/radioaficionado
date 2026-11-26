using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Garantiza que ninguna contraseña aparece en los registros de la aplicación, ni siquiera en las
/// direcciones que registra IHttpClientFactory (la descarga de LoTW lleva login y password en la query).
/// </summary>
public class RegistroHttpSinCredencialesTests
{
    private const string PasswordLoTW = "S3cr3to-LoTW!X";
    private const string PasswordEQsl = "Pw-eQSL#1x";

    [Fact]
    public async Task DescargarConfirmacionesAsync_ConClientesRegistrados_NingunRegistroContieneLaContrasenaDeLoTW()
    {
        // Arrange
        (ServiceProvider proveedor, RegistroCapturado registro) = CrearProveedor(conRegistroHabitual: false);
        await using ServiceProvider _ = proveedor;
        IClienteLoTW cliente = proveedor.GetRequiredService<IClienteLoTW>();

        // Act
        await cliente.DescargarConfirmacionesAsync();

        // Assert
        ContieneAlgunaContrasena(registro, PasswordLoTW).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarConfirmacionesAsync_ConClientesRegistrados_NingunRegistroContieneElLoginEnLaUrl()
    {
        // Arrange
        (ServiceProvider proveedor, RegistroCapturado registro) = CrearProveedor(conRegistroHabitual: false);
        await using ServiceProvider _ = proveedor;
        IClienteLoTW cliente = proveedor.GetRequiredService<IClienteLoTW>();

        // Act
        await cliente.DescargarConfirmacionesAsync();

        // Assert
        registro.Mensajes.Any(m => m.Contains("password=", StringComparison.OrdinalIgnoreCase)).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarConfirmacionesAsync_ConClienteDeEQsl_NingunRegistroContieneLaContrasena()
    {
        // Arrange
        (ServiceProvider proveedor, RegistroCapturado registro) = CrearProveedor(conRegistroHabitual: false);
        await using ServiceProvider _ = proveedor;
        IClienteEQsl cliente = proveedor.GetRequiredService<IClienteEQsl>();

        // Act
        await cliente.DescargarConfirmacionesAsync("EA4ABC", PasswordEQsl);

        // Assert
        ContieneAlgunaContrasena(registro, PasswordEQsl).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarConfirmacionesAsync_ConClientesRegistrados_IHttpClientFactoryNoRegistraNingunaPeticion()
    {
        // Arrange: defensa en profundidad. Aunque las versiones recientes de IHttpClientFactory ocultan la query,
        // estos clientes no registran peticiones en absoluto, para no depender de ese comportamiento por defecto.
        (ServiceProvider proveedor, RegistroCapturado registro) = CrearProveedor(conRegistroHabitual: false);
        await using ServiceProvider _ = proveedor;
        IClienteLoTW cliente = proveedor.GetRequiredService<IClienteLoTW>();

        // Act
        await cliente.DescargarConfirmacionesAsync();

        // Assert
        registro.Mensajes.Any(m => m.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal)).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarConfirmacionesAsync_ConElRegistroHabitual_ElCaptadorVeLasPeticionesDeHttpClientFactory()
    {
        // Arrange: prueba de control. Demuestra que el captador funciona; si no viera estos mensajes,
        // las pruebas de "sin credenciales" no demostrarían nada.
        (ServiceProvider proveedor, RegistroCapturado registro) = CrearProveedor(conRegistroHabitual: true);
        await using ServiceProvider _ = proveedor;
        IClienteLoTW cliente = proveedor.GetRequiredService<IClienteLoTW>();

        // Act
        await cliente.DescargarConfirmacionesAsync();

        // Assert
        registro.Mensajes.Any(m => m.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal)).Should().BeTrue();
    }

    [Fact]
    public async Task DescargarConfirmacionesAsync_ConFalloDeRed_LaExcepcionRegistradaNoContieneLaContrasena()
    {
        // Arrange
        (ServiceProvider proveedor, RegistroCapturado registro) = CrearProveedor(conRegistroHabitual: false, fallarRed: true);
        await using ServiceProvider _ = proveedor;
        IClienteLoTW cliente = proveedor.GetRequiredService<IClienteLoTW>();

        // Act
        Func<Task> accion = () => cliente.DescargarConfirmacionesAsync();
        await accion.Should().ThrowAsync<HttpRequestException>();

        // Assert
        ContieneAlgunaContrasena(registro, PasswordLoTW).Should().BeFalse();
    }

    private static bool ContieneAlgunaContrasena(RegistroCapturado registro, string contrasena)
    {
        string escapada = Uri.EscapeDataString(contrasena);
        return registro.Mensajes.Any(m =>
            m.Contains(contrasena, StringComparison.Ordinal) || m.Contains(escapada, StringComparison.Ordinal));
    }

    private static (ServiceProvider Proveedor, RegistroCapturado Registro) CrearProveedor(bool conRegistroHabitual, bool fallarRed = false)
    {
        RegistroCapturado registro = new();
        ServiceCollection servicios = new();
        servicios.AddLogging(constructor =>
        {
            constructor.SetMinimumLevel(LogLevel.Trace);
            constructor.AddProvider(registro);
        });

        servicios.AddSingleton(new ConfiguracionLoTW { Usuario = "EA4ABC", Password = PasswordLoTW, IndicativoPropio = "EA4ABC" });
        servicios.AddSingleton(new ConfiguracionEQsl { Usuario = "EA4ABC", Password = PasswordEQsl });
        servicios.AddSingleton(new ConfiguracionClubLog { Email = "a@b.com", Password = "x", Indicativo = "EA4ABC", ApiKey = "k" });

        if (conRegistroHabitual)
        {
            // Registro "ingenuo", como el de cualquier AddHttpClient estándar.
            servicios.AddHttpClient<IClienteLoTW, ClienteLoTW>();
        }
        else
        {
            servicios.AgregarClientesDeConfirmaciones();
        }

        ManejadorHttpFalso manejador = new(_ => fallarRed
            ? throw new HttpRequestException("sin red")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<EOH>") });
        servicios.ConfigureHttpClientDefaults(constructor => constructor.ConfigurePrimaryHttpMessageHandler(() => manejador));

        return (servicios.BuildServiceProvider(), registro);
    }
}
