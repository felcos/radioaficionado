using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del registro manual de QSL en papel.
/// </summary>
public sealed class ServicioQslPapelTests : IDisposable
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ContextoSqliteEnMemoria _bd = new();

    public void Dispose()
    {
        _bd.Dispose();
    }

    [Fact]
    public async Task RegistrarEnviadaAsync_ConContactoExistente_LaMarcaComoEnviada()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ServicioQslPapel servicio = CrearServicio();

        // Act
        bool registrada = await servicio.RegistrarEnviadaAsync(qso.Id);

        // Assert
        registrada.Should().BeTrue();
        (await _bd.Registros.SingleAsync()).Should().Match<RegistroConfirmacion>(
            r => r.Servicio == ServicioExterno.QslPapel && r.Estado == EstadoConfirmacion.Enviado);
    }

    [Fact]
    public async Task RegistrarEnviadaAsync_ConContactoInexistente_DevuelveFalso()
    {
        // Arrange
        ServicioQslPapel servicio = CrearServicio();

        // Act
        bool registrada = await servicio.RegistrarEnviadaAsync(Guid.NewGuid());

        // Assert
        registrada.Should().BeFalse();
    }

    [Fact]
    public async Task RegistrarEnviadaAsync_Repetida_DevuelveFalsoSinDuplicar()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ServicioQslPapel servicio = CrearServicio();
        await servicio.RegistrarEnviadaAsync(qso.Id);

        // Act
        bool segunda = await servicio.RegistrarEnviadaAsync(qso.Id);

        // Assert
        segunda.Should().BeFalse();
        (await _bd.Registros.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task RegistrarRecibidaAsync_TrasEnviarla_LaMarcaComoConfirmadaConLaFecha()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ServicioQslPapel servicio = CrearServicio();
        await servicio.RegistrarEnviadaAsync(qso.Id);
        DateTimeOffset fecha = new(2025, 6, 20, 0, 0, 0, TimeSpan.Zero);

        // Act
        await servicio.RegistrarRecibidaAsync(qso.Id, fecha);

        // Assert
        (await _bd.Registros.SingleAsync()).Should().Match<RegistroConfirmacion>(
            r => r.Estado == EstadoConfirmacion.Confirmado && r.FechaConfirmacion == fecha);
    }

    [Fact]
    public async Task RegistrarRecibidaAsync_SinHaberlaEnviado_LaMarcaComoConfirmada()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ServicioQslPapel servicio = CrearServicio();

        // Act
        bool registrada = await servicio.RegistrarRecibidaAsync(qso.Id, null);

        // Assert
        registrada.Should().BeTrue();
    }

    [Fact]
    public async Task RegistrarRecibidaAsync_Repetida_DevuelveFalso()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ServicioQslPapel servicio = CrearServicio();
        await servicio.RegistrarRecibidaAsync(qso.Id, null);

        // Act
        bool segunda = await servicio.RegistrarRecibidaAsync(qso.Id, null);

        // Assert
        segunda.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerPendientesDeEnvioAsync_ExcluyeLosYaEnviadosYRecibidos()
    {
        // Arrange
        Qso enviada = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso recibida = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        Qso pendiente = await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        ServicioQslPapel servicio = CrearServicio();
        await servicio.RegistrarEnviadaAsync(enviada.Id);
        await servicio.RegistrarRecibidaAsync(recibida.Id, null);

        // Act
        IReadOnlyList<Qso> pendientes = await servicio.ObtenerPendientesDeEnvioAsync();

        // Assert
        pendientes.Select(q => q.Id).Should().Equal(pendiente.Id);
    }

    [Fact]
    public async Task ObtenerPendientesDeRecepcionAsync_DevuelveSoloLasEnviadasSinRecibir()
    {
        // Arrange
        Qso enviada = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso recibida = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        ServicioQslPapel servicio = CrearServicio();
        await servicio.RegistrarEnviadaAsync(enviada.Id);
        await servicio.RegistrarEnviadaAsync(recibida.Id);
        await servicio.RegistrarRecibidaAsync(recibida.Id, null);

        // Act
        IReadOnlyList<Qso> pendientes = await servicio.ObtenerPendientesDeRecepcionAsync();

        // Assert
        pendientes.Select(q => q.Id).Should().Equal(enviada.Id);
    }

    [Fact]
    public async Task ConfirmacionesParaPremios_ConQslDePapelRecibida_LaCuentaComoQslFisica()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ServicioQslPapel servicio = CrearServicio();
        await servicio.RegistrarRecibidaAsync(qso.Id, null);
        IReadOnlyList<RegistroConfirmacion> registros = await new RepositorioConfirmaciones(_bd.Contexto).ObtenerTodosAsync(CancellationToken.None);

        // Act
        IReadOnlyList<RadioAficionado.Dominio.Dxcc.ConfirmacionQso> premios = ConfirmacionesParaPremios.Desde(registros);

        // Assert
        premios.Should().ContainSingle(c => c.TipoConfirmacion == TipoConfirmacion.QslFisica);
    }

    private ServicioQslPapel CrearServicio()
    {
        return new ServicioQslPapel(
            new RepositorioQso(_bd.Contexto),
            new RepositorioConfirmaciones(_bd.Contexto),
            new UnidadDeTrabajo(_bd.Contexto),
            new TiempoFalso(_ahora));
    }
}
