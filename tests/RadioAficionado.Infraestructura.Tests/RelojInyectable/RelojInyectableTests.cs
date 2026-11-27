using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Propagacion;
using RadioAficionado.Infraestructura.Backup;
using RadioAficionado.Infraestructura.Packet;
using RadioAficionado.Infraestructura.Propagacion;
using RadioAficionado.Infraestructura.Tests.Emergencias;

namespace RadioAficionado.Infraestructura.Tests.RelojInyectable;

/// <summary>
/// Tests con reloj fijo (TimeProvider) de los servicios de Infraestructura que antes leian UtcNow directamente.
/// </summary>
public sealed class RelojInyectableTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "reloj_inyectable_" + Guid.NewGuid().ToString("N")[..8]);

    public RelojInyectableTests()
    {
        Directory.CreateDirectory(_raiz);
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    [Fact]
    public async Task CrearBackupAsync_RelojFijo_NombraLaCarpetaConLaMarcaDelReloj()
    {
        // Arrange
        string datos = Path.Combine(_raiz, "datos");
        string backups = Path.Combine(_raiz, "backups");
        Directory.CreateDirectory(datos);
        await File.WriteAllTextAsync(Path.Combine(datos, "configuracion.json"), "{}");
        RelojDePrueba reloj = new(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero));
        ServicioBackup servicio = new(datos, backups, NullLogger<ServicioBackup>.Instance, reloj: reloj);

        // Act
        ResultadoBackup resultado = await servicio.CrearBackupAsync();

        // Assert
        Path.GetFileName(resultado.RutaArchivo).Should().Be("backup_20260304_050607");
    }

    [Fact]
    public async Task ObtenerIndicesSolaresAsync_DentroDelIntervalo_DevuelveLosIndicesCacheados()
    {
        // Arrange
        RelojDePrueba reloj = new(new DateTimeOffset(2026, 3, 4, 12, 0, 0, TimeSpan.Zero));
        using HttpClient http = new(new ManejadorQueFalla());
        ServicioPropagacion servicio = new(NullLogger<ServicioPropagacion>.Instance, http, new ConfiguracionPropagacion { IntervaloActualizacionMinutos = 30 }, reloj);
        servicio.EstablecerIndicesSolares(new IndicesSolares(Sfi: 200, Kp: 1, Ap: 5, NumeroManchasSolares: 150.0, FechaActualizacion: reloj.GetUtcNow().UtcDateTime));
        reloj.Avanzar(TimeSpan.FromMinutes(29));

        // Act
        IndicesSolares indices = await servicio.ObtenerIndicesSolaresAsync();

        // Assert
        indices.Sfi.Should().Be(200);
    }

    [Fact]
    public async Task ObtenerIndicesSolaresAsync_TrasCaducarLaCache_UsaElRespaldo()
    {
        // Arrange
        RelojDePrueba reloj = new(new DateTimeOffset(2026, 3, 4, 12, 0, 0, TimeSpan.Zero));
        using HttpClient http = new(new ManejadorQueFalla());
        ServicioPropagacion servicio = new(NullLogger<ServicioPropagacion>.Instance, http, new ConfiguracionPropagacion { IntervaloActualizacionMinutos = 30 }, reloj);
        servicio.EstablecerIndicesSolares(new IndicesSolares(Sfi: 200, Kp: 1, Ap: 5, NumeroManchasSolares: 150.0, FechaActualizacion: reloj.GetUtcNow().UtcDateTime));
        reloj.Avanzar(TimeSpan.FromMinutes(31));

        // Act
        IndicesSolares indices = await servicio.ObtenerIndicesSolaresAsync();

        // Assert
        indices.FechaActualizacion.Should().Be(reloj.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public void Cargar_FicheroDanado_ConservaCopiaConLaMarcaDelReloj()
    {
        // Arrange
        string ruta = Path.Combine(_raiz, "mensajes-aprs.json");
        File.WriteAllText(ruta, "{ esto no es json");
        RelojDePrueba reloj = new(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero));
        AlmacenMensajesAprsJson almacen = new(ruta, reloj);

        // Act
        almacen.Cargar();

        // Assert
        File.Exists(ruta + ".danado-20260304050607").Should().BeTrue();
    }

    private sealed class ManejadorQueFalla : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("sin red (prueba)", null, HttpStatusCode.ServiceUnavailable);
    }
}
