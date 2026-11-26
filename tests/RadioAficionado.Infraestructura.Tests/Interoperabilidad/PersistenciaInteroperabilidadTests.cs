using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Tests.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Interoperabilidad;

/// <summary>Mapeo EF (SQLite real en memoria) de la entrega de contactos y de los campos ADIF conservados.</summary>
public sealed class PersistenciaInteroperabilidadTests
{
    [Fact]
    public async Task Entregas_UnaPorContactoYDestino_ElSegundoInsertaFallaPorElIndiceUnico()
    {
        // Arrange
        using ContextoSqliteEnMemoria banco = new();
        Qso qso = await banco.AgregarQsoAsync("EA4TST", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-03-02T18:30:00Z");
        RepositorioEntregas repositorio = new(banco.Contexto);
        await repositorio.AgregarAsync(EntregaQso.Crear(qso.Id, DestinoEntrega.Wavelog), CancellationToken.None);
        await banco.Contexto.SaveChangesAsync();

        // Act
        await repositorio.AgregarAsync(EntregaQso.Crear(qso.Id, DestinoEntrega.Wavelog), CancellationToken.None);
        Func<Task> duplicado = () => banco.Contexto.SaveChangesAsync();

        // Assert
        await duplicado.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Entregas_MismoContactoEnOtroDestino_Permitido_YElEstadoSePersiste()
    {
        // Arrange
        using ContextoSqliteEnMemoria banco = new();
        Qso qso = await banco.AgregarQsoAsync("EA4TST", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-03-02T18:30:00Z");
        RepositorioEntregas repositorio = new(banco.Contexto);
        EntregaQso wavelog = EntregaQso.Crear(qso.Id, DestinoEntrega.Wavelog);
        wavelog.MarcarRechazado(new DateTimeOffset(2025, 3, 2, 19, 0, 0, TimeSpan.Zero), "Station not accessible");
        await repositorio.AgregarAsync(wavelog, CancellationToken.None);
        await repositorio.AgregarAsync(EntregaQso.Crear(qso.Id, DestinoEntrega.N1mm), CancellationToken.None);
        await banco.Contexto.SaveChangesAsync();

        // Act
        using ContextoRadioAficionado otro = banco.NuevoContexto();
        RepositorioEntregas lector = new(otro);
        EntregaQso? leida = await lector.ObtenerAsync(qso.Id, DestinoEntrega.Wavelog, CancellationToken.None);
        IReadOnlyDictionary<EstadoEntrega, int> conteo = await lector.ContarPorEstadoAsync(DestinoEntrega.Wavelog, CancellationToken.None);

        // Assert
        leida!.Estado.Should().Be(EstadoEntrega.Rechazado);
        leida.Motivo.Should().Be("Station not accessible");
        leida.FechaEnvio.Should().Be(new DateTimeOffset(2025, 3, 2, 19, 0, 0, TimeSpan.Zero));
        conteo[EstadoEntrega.Rechazado].Should().Be(1);
    }

    [Fact]
    public async Task Entregas_ElMotivoEsObligatorioAlRechazar_PorLaRestriccionCheck()
    {
        // Arrange
        using ContextoSqliteEnMemoria banco = new();
        Qso qso = await banco.AgregarQsoAsync("EA4TST", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-03-02T18:30:00Z");

        // Act
        Func<Task> insertar = () => banco.Contexto.Database.ExecuteSqlRawAsync(
            "INSERT INTO EntregasQso (Id, QsoId, Destino, Estado, Intentos) VALUES ({0}, {1}, 'Wavelog', 'Rechazado', 1)",
            Guid.NewGuid(),
            qso.Id);

        // Assert
        await insertar.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task Entregas_AlBorrarElContacto_SeBorranSusEntregasYCamposEnCascada()
    {
        // Arrange
        using ContextoSqliteEnMemoria banco = new();
        Qso qso = await banco.AgregarQsoAsync("EA4TST", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-03-02T18:30:00Z");
        await new RepositorioEntregas(banco.Contexto).AgregarAsync(EntregaQso.Crear(qso.Id, DestinoEntrega.Wavelog), CancellationToken.None);
        await new RepositorioCamposAdif(banco.Contexto).GuardarAsync(qso.Id, "{\"STATE\":\"NY\"}", CancellationToken.None);
        await banco.Contexto.SaveChangesAsync();

        // Act
        banco.Contexto.Qsos.Remove(qso);
        await banco.Contexto.SaveChangesAsync();

        // Assert
        (await banco.Contexto.EntregasQso.CountAsync()).Should().Be(0);
        (await banco.Contexto.CamposAdifQsos.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task CamposAdif_GuardarDosVeces_ActualizaYObtenerVariosLosDevuelve()
    {
        // Arrange
        using ContextoSqliteEnMemoria banco = new();
        Qso a = await banco.AgregarQsoAsync("EA4TST", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-03-02T18:30:00Z");
        Qso b = await banco.AgregarQsoAsync("EA4TST", "F5ABC", 14.074, ModoOperacion.FT8, "2025-03-02T18:40:00Z");
        RepositorioCamposAdif repositorio = new(banco.Contexto);

        // Act
        await repositorio.GuardarAsync(a.Id, "{\"STATE\":\"NY\"}", CancellationToken.None);
        await banco.Contexto.SaveChangesAsync();
        await repositorio.GuardarAsync(a.Id, "{\"STATE\":\"CA\"}", CancellationToken.None);
        await repositorio.GuardarAsync(b.Id, "{\"NAME\":\"Jean\"}", CancellationToken.None);
        await banco.Contexto.SaveChangesAsync();
        IReadOnlyDictionary<Guid, string> todos = await repositorio.ObtenerVariosAsync(new[] { a.Id, b.Id }, CancellationToken.None);

        // Assert
        todos.Should().HaveCount(2);
        todos[a.Id].Should().Contain("CA");
    }

    [Fact]
    public void Entrega_Transiciones_ActualizanIntentosFechaYMotivo()
    {
        // Arrange
        EntregaQso entrega = EntregaQso.Crear(Guid.NewGuid(), DestinoEntrega.Wavelog);

        // Act
        entrega.RegistrarFalloTransitorio("sin respuesta");
        entrega.RegistrarFalloTransitorio("sin respuesta");
        EstadoEntrega trasFallos = entrega.Estado;
        entrega.MarcarEnviado(DateTimeOffset.UtcNow);

        // Assert
        trasFallos.Should().Be(EstadoEntrega.Pendiente);
        entrega.Intentos.Should().Be(3);
        entrega.Estado.Should().Be(EstadoEntrega.Enviado);
        entrega.Motivo.Should().BeNull();
    }

    [Fact]
    public void Entrega_Crear_ConDatosInvalidos_Lanza()
    {
        // Act
        Action vacio = () => EntregaQso.Crear(Guid.Empty, DestinoEntrega.Wavelog);
        Action destino = () => EntregaQso.Crear(Guid.NewGuid(), (DestinoEntrega)99);

        // Assert
        vacio.Should().Throw<ArgumentException>();
        destino.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task RegistrosConfirmacion_AceptaElServicioWavelogEnLaRestriccion()
    {
        // Arrange (el valor nuevo del enum ServicioExterno entra en el CHECK de la tabla de confirmaciones)
        using ContextoSqliteEnMemoria banco = new();
        Qso qso = await banco.AgregarQsoAsync("EA4TST", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-03-02T18:30:00Z");

        // Act
        banco.Contexto.RegistrosConfirmacion.Add(RadioAficionado.Dominio.Confirmaciones.RegistroConfirmacion.Crear(qso.Id, RadioAficionado.Dominio.Interfaces.ServicioExterno.Wavelog));
        Func<Task> guardar = () => banco.Contexto.SaveChangesAsync();

        // Assert
        await guardar.Should().NotThrowAsync();
    }
}
