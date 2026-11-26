using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Comprueba que el grafo de dependencias de confirmaciones se resuelve completo desde el registro real.
/// </summary>
public sealed class RegistroDeConfirmacionesEnDiTests : IDisposable
{
    private readonly SqliteConnection _conexion = new("DataSource=:memory:");

    public void Dispose()
    {
        _conexion.Dispose();
    }

    [Fact]
    public void AgregarCapaDeInfraestructura_ResuelveTodosLosServiciosDeConfirmaciones()
    {
        // Arrange
        _conexion.Open();
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AddDbContext<ContextoRadioAficionado>(o => o.UseSqlite(_conexion));
        servicios.AgregarCapaDeInfraestructura();

        // El almacén real escribiría en la carpeta de datos del usuario: se sustituye por uno simulado.
        servicios.AddSingleton(new Mock<IAlmacenCredenciales>().Object);
        using ServiceProvider proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false });
        using IServiceScope ambito = proveedor.CreateScope();

        // Act
        object[] resueltos =
        {
            ambito.ServiceProvider.GetRequiredService<IServicioConfirmaciones>(),
            ambito.ServiceProvider.GetRequiredService<IServicioEnvioConfirmaciones>(),
            ambito.ServiceProvider.GetRequiredService<IServicioQslPapel>(),
            ambito.ServiceProvider.GetRequiredService<IRepositorioConfirmaciones>(),
            ambito.ServiceProvider.GetRequiredService<IFirmadorLoTW>(),
            ambito.ServiceProvider.GetRequiredService<IClienteLoTW>(),
            ambito.ServiceProvider.GetRequiredService<IServicioPanelConfirmaciones>(),
            ambito.ServiceProvider.GetRequiredService<EjecutorAutomatizacionConfirmaciones>(),
            ambito.ServiceProvider.GetRequiredService<BucleAutomatizacionConfirmaciones>(),
            ambito.ServiceProvider.GetRequiredService<EstadoAutomatizacionConfirmaciones>()
        };

        // Assert
        resueltos.Should().AllSatisfy(r => r.Should().NotBeNull());
    }

    [Fact]
    public void AgregarCapaDeInfraestructura_ElFirmadorRegistradoEsFirmadorTqsl()
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarCapaDeInfraestructura();
        using ServiceProvider proveedor = servicios.BuildServiceProvider();

        // Act
        IFirmadorLoTW firmador = proveedor.GetRequiredService<IFirmadorLoTW>();

        // Assert
        firmador.Should().BeOfType<FirmadorTqsl>();
    }
}
