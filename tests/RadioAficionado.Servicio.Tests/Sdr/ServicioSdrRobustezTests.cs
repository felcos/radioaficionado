using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Sdr;

namespace RadioAficionado.Servicio.Tests.Sdr;

/// <summary>Regresiones de la revision de codigo 2026-11-26: H-3 (aviso por bloque tras disco lleno) y M-6 (tick que muere en silencio).</summary>
public sealed class ServicioSdrRobustezTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-svc-sdr-rob-" + Guid.NewGuid().ToString("N"));
    private readonly MotorReceptores _motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
    private readonly Mock<IClienteHubSdr> _clienteHub = new();
    private readonly ServicioSdr _servicio;

    public ServicioSdrRobustezTests()
    {
        Directory.CreateDirectory(_carpeta);
        Mock<IHubClients<IClienteHubSdr>> clientes = new();
        clientes.SetupGet(c => c.All).Returns(_clienteHub.Object);
        Mock<IHubContext<HubSdr, IClienteHubSdr>> hub = new();
        hub.SetupGet(h => h.Clients).Returns(clientes.Object);
        ProveedorInvitacionesSdrMinimo proveedor = new(Path.Combine(_carpeta, "inv.json"), Path.Combine(_carpeta, "inv.clave"));
        PoliticaComparticionSdr politica = new(RegionItu.Region1);
        ServicioComparticionSdr comparticion = new(proveedor, _motor, politica);
        _servicio = new ServicioSdr(
            _motor,
            Mock.Of<IReceptorSdr>(),
            proveedor,
            comparticion,
            politica,
            new AlmacenMemoriasSdr(Path.Combine(_carpeta, "mem.json")),
            new RepositorioPerfilesSdr(Path.Combine(_carpeta, "perf.json")),
            hub.Object,
            NullLogger<ServicioSdr>.Instance,
            Path.Combine(_carpeta, "grabaciones"));
    }

    public void Dispose()
    {
        _servicio.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _motor.DisposeAsync().AsTask().GetAwaiter().GetResult();
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    private sealed class GrabadorParadoPorDisco : IGrabadorIq
    {
        public bool Grabando => false;

        public long Muestras => 0;

        public string? MotivoParada => "Disco casi lleno: grabacion detenida.";

        public void Iniciar(string ruta, MetadatosGrabacionIq metadatos)
        {
        }

        public void Escribir(BloqueIq bloque)
        {
        }

        public ResultadoGrabacionIq Detener() => new("x", 0, MotivoParada);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public void AlRecibirBloque_TrasPararseLaGrabacionPorDisco_AvisaUnaSolaVez()
    {
        // Arrange
        _servicio.AsignarGrabadorParaPruebas(new GrabadorParadoPorDisco());
        BloqueIq bloque = new(new float[16], 7_100_000, 240_000, 0, DateTimeOffset.UnixEpoch);
        _clienteHub.Setup(c => c.Aviso(It.IsAny<string>())).Returns(Task.CompletedTask);

        // Act
        for (int i = 0; i < 100; i++)
        {
            _servicio.AlRecibirBloque(bloque);
        }

        // Assert
        _clienteHub.Verify(c => c.Aviso(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public void AlRecibirBloque_SiElAvisoAlHubLanza_NoPropagaLaExcepcion()
    {
        // Arrange
        _servicio.AsignarGrabadorParaPruebas(new GrabadorParadoPorDisco());
        BloqueIq bloque = new(new float[16], 7_100_000, 240_000, 0, DateTimeOffset.UnixEpoch);
        _clienteHub.Setup(c => c.Aviso(It.IsAny<string>())).Throws(new InvalidOperationException("hub caido"));

        // Act
        Action recibir = () => _servicio.AlRecibirBloque(bloque);

        // Assert
        recibir.Should().NotThrow();
    }

    [Fact]
    public async Task Tick_SiElHubFallaEnUnaPasada_ElBucleSigueVivo()
    {
        // Arrange
        int llamadas = 0;
        _clienteHub.Setup(c => c.Estado(It.IsAny<EstadoSdrDto>())).Returns(() =>
        {
            Interlocked.Increment(ref llamadas);
            throw new InvalidOperationException("hub caido");
        });
        _servicio.IntervaloTick = TimeSpan.FromMilliseconds(20);

        // Act
        await _servicio.StartAsync(CancellationToken.None);
        DateTime limite = DateTime.UtcNow.AddSeconds(10);
        while (Volatile.Read(ref llamadas) < 3 && DateTime.UtcNow < limite)
        {
            await Task.Delay(20);
        }

        await _servicio.StopAsync(CancellationToken.None);

        // Assert
        Volatile.Read(ref llamadas).Should().BeGreaterThanOrEqualTo(3, "una excepcion en un tick no debe matar la tarea");
    }
}
