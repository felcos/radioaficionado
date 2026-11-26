using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de <see cref="ServicioCatalogoRadios"/>: motor, copia local y respaldo de 41 modelos.
/// </summary>
public sealed class ServicioCatalogoRadiosTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-catalogo-" + Guid.NewGuid().ToString("N"));
    private readonly string _rutaCopia;

    public ServicioCatalogoRadiosTests()
    {
        _rutaCopia = Path.Combine(_carpeta, "catalogo.json");
    }

    [Fact]
    public async Task ObtenerAsync_MotorDisponible_DevuelveLos304ModelosDelMotor()
    {
        // Arrange
        ServicioCatalogoRadios servicio = new(new ProveedorSalidaHamlibFalso(), _rutaCopia);

        // Act
        CatalogoRadios catalogo = await servicio.ObtenerAsync();

        // Assert
        catalogo.Origen.Should().Be(OrigenCatalogo.Motor);
        catalogo.Modelos.Count.Should().BeGreaterThanOrEqualTo(300);
        catalogo.VersionMotor.Should().Contain("4.6.1");
        catalogo.FechaObtencion.Should().NotBeNull();
    }

    [Fact]
    public async Task ObtenerAsync_MotorDisponible_AnotaElModeloNativoEquivalente()
    {
        // Arrange
        ServicioCatalogoRadios servicio = new(new ProveedorSalidaHamlibFalso(), _rutaCopia);

        // Act
        CatalogoRadios catalogo = await servicio.ObtenerAsync();

        // Assert
        catalogo.Buscar(1036)!.ModeloNativo.Should().Be("YaesuFt891");
        catalogo.Buscar(1)!.ModeloNativo.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerAsync_MotorDisponible_GuardaLaCopiaEnDisco()
    {
        // Arrange
        ServicioCatalogoRadios servicio = new(new ProveedorSalidaHamlibFalso(), _rutaCopia);

        // Act
        await servicio.ObtenerAsync();

        // Assert
        File.Exists(_rutaCopia).Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerAsync_SegundaLlamadaSinForzar_NoVuelveAPedirloAlMotor()
    {
        // Arrange
        ProveedorSalidaHamlibFalso proveedor = new();
        ServicioCatalogoRadios servicio = new(proveedor, _rutaCopia);
        await servicio.ObtenerAsync();

        // Act
        await servicio.ObtenerAsync();

        // Assert
        proveedor.LlamadasListado.Should().Be(1);
    }

    [Fact]
    public async Task ObtenerAsync_Forzando_VuelveAPedirloAlMotor()
    {
        // Arrange
        ProveedorSalidaHamlibFalso proveedor = new();
        ServicioCatalogoRadios servicio = new(proveedor, _rutaCopia);
        await servicio.ObtenerAsync();

        // Act
        await servicio.ObtenerAsync(forzarActualizacion: true);

        // Assert
        proveedor.LlamadasListado.Should().Be(2);
    }

    [Fact]
    public async Task ObtenerAsync_MotorFallaPeroHayCopia_UsaLaUltimaCopiaValida()
    {
        // Arrange
        ProveedorSalidaHamlibFalso proveedor = new();
        await new ServicioCatalogoRadios(proveedor, _rutaCopia).ObtenerAsync();
        proveedor.ErrorAlListar = new TimeoutException("rigctl se colgo");
        ServicioCatalogoRadios nuevo = new(proveedor, _rutaCopia);

        // Act
        CatalogoRadios catalogo = await nuevo.ObtenerAsync();

        // Assert
        catalogo.Origen.Should().Be(OrigenCatalogo.CopiaLocal);
        catalogo.Modelos.Should().HaveCount(304);
        catalogo.VersionMotor.Should().Contain("4.6.1");
    }

    [Fact]
    public async Task ObtenerAsync_MotorNoInstaladoYConCopia_UsaLaCopia()
    {
        // Arrange
        await new ServicioCatalogoRadios(new ProveedorSalidaHamlibFalso(), _rutaCopia).ObtenerAsync();
        ProveedorSalidaHamlibFalso sinMotor = new() { EstaDisponible = false };

        // Act
        CatalogoRadios catalogo = await new ServicioCatalogoRadios(sinMotor, _rutaCopia).ObtenerAsync();

        // Assert
        catalogo.Origen.Should().Be(OrigenCatalogo.CopiaLocal);
    }

    [Fact]
    public async Task ObtenerAsync_MotorNoInstaladoYSinCopia_OfreceLos41ModelosDelRespaldo()
    {
        // Arrange
        ProveedorSalidaHamlibFalso sinMotor = new() { EstaDisponible = false };

        // Act
        CatalogoRadios catalogo = await new ServicioCatalogoRadios(sinMotor, _rutaCopia).ObtenerAsync();

        // Assert
        catalogo.Origen.Should().Be(OrigenCatalogo.Respaldo);
        catalogo.Modelos.Should().HaveCount(41);
    }

    [Fact]
    public async Task ObtenerAsync_FormatoNuevoDelMotorSinCopia_CaeAlRespaldo()
    {
        // Arrange: una version futura de Hamlib cambia el formato de rigctl -l.
        ProveedorSalidaHamlibFalso proveedor = new() { Listado = "ID;Maker;Name\n1;Hamlib;Dummy\n" };

        // Act
        CatalogoRadios catalogo = await new ServicioCatalogoRadios(proveedor, _rutaCopia).ObtenerAsync();

        // Assert
        catalogo.Origen.Should().Be(OrigenCatalogo.Respaldo);
    }

    [Fact]
    public async Task ObtenerAsync_CopiaCorrupta_SeIgnoraYUsaElRespaldo()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        await File.WriteAllTextAsync(_rutaCopia, "{ esto no es json");
        ProveedorSalidaHamlibFalso sinMotor = new() { EstaDisponible = false };

        // Act
        CatalogoRadios catalogo = await new ServicioCatalogoRadios(sinMotor, _rutaCopia).ObtenerAsync();

        // Assert
        catalogo.Origen.Should().Be(OrigenCatalogo.Respaldo);
    }

    [Fact]
    public async Task ObtenerAsync_ActualizacionDelMotorConModelosNuevos_LosModelosNuevosAparecenSinCambiarElPrograma()
    {
        // Arrange
        ProveedorSalidaHamlibFalso proveedor = new();
        proveedor.Listado += "  99999  Nuevo Fabricante         Radio Futuro            20270101.0      Stable      RIG_MODEL_FUTURO\r\n";
        ServicioCatalogoRadios servicio = new(proveedor, _rutaCopia);

        // Act
        CatalogoRadios catalogo = await servicio.ObtenerAsync();

        // Assert
        catalogo.Buscar(99999)!.Nombre.Should().Be("Radio Futuro");
        catalogo.Modelos.Should().HaveCount(305);
    }

    [Fact]
    public async Task ObtenerCapacidadesAsync_ModeloExistente_LeeYGuardaEnMemoria()
    {
        // Arrange
        ProveedorSalidaHamlibFalso proveedor = new();
        ServicioCatalogoRadios servicio = new(proveedor, _rutaCopia);

        // Act
        CapacidadesModelo? primera = await servicio.ObtenerCapacidadesAsync(1036);
        CapacidadesModelo? segunda = await servicio.ObtenerCapacidadesAsync(1036);

        // Assert
        primera.Should().NotBeNull();
        segunda.Should().BeSameAs(primera);
        proveedor.LlamadasCapacidades.Should().Be(1);
        primera!.BaudiosMaximo.Should().Be(38400);
    }

    [Fact]
    public async Task ObtenerCapacidadesAsync_MotorNoDisponible_DevuelveNull()
    {
        // Arrange
        ServicioCatalogoRadios servicio = new(new ProveedorSalidaHamlibFalso { EstaDisponible = false }, _rutaCopia);

        // Act
        CapacidadesModelo? caps = await servicio.ObtenerCapacidadesAsync(1036);

        // Assert
        caps.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerCapacidadesAsync_IdNoPositivo_DevuelveNull()
    {
        // Arrange
        ServicioCatalogoRadios servicio = new(new ProveedorSalidaHamlibFalso(), _rutaCopia);

        // Act
        CapacidadesModelo? caps = await servicio.ObtenerCapacidadesAsync(0);

        // Assert
        caps.Should().BeNull();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_carpeta))
            {
                Directory.Delete(_carpeta, true);
            }
        }
        catch (IOException)
        {
            // Limpieza de temporales: no es critico.
        }
    }
}
