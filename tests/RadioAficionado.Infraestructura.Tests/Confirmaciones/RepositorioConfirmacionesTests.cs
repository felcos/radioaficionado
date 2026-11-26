using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del repositorio de estado de confirmaciones sobre SQLite en memoria con el esquema real
/// (índice único, claves foráneas y restricciones CHECK).
/// </summary>
public sealed class RepositorioConfirmacionesTests : IDisposable
{
    private static readonly DateTimeOffset _fecha = new(2025, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ContextoSqliteEnMemoria _bd = new();

    public void Dispose()
    {
        _bd.Dispose();
    }

    [Fact]
    public async Task AgregarAsync_ConRegistro_SePersisteYSeRecuperaEnOtroContexto()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW);
        registro.MarcarEnviado(_fecha);
        await repositorio.AgregarAsync(registro, CancellationToken.None);
        await _bd.Contexto.SaveChangesAsync();

        // Act
        using ContextoRadioAficionado otroContexto = _bd.NuevoContexto();
        RegistroConfirmacion? leido = await new RepositorioConfirmaciones(otroContexto)
            .ObtenerAsync(qso.Id, ServicioExterno.LoTW, CancellationToken.None);

        // Assert
        leido.Should().NotBeNull();
        leido!.Should().Match<RegistroConfirmacion>(r => r.Estado == EstadoConfirmacion.Enviado && r.FechaEnvio == _fecha);
    }

    [Fact]
    public async Task ObtenerAsync_SinRegistro_DevuelveNulo()
    {
        // Arrange
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);

        // Act
        RegistroConfirmacion? leido = await repositorio.ObtenerAsync(Guid.NewGuid(), ServicioExterno.LoTW, CancellationToken.None);

        // Assert
        leido.Should().BeNull();
    }

    [Fact]
    public async Task SaveChangesAsync_ConDosRegistrosDelMismoContactoYServicio_LanzaPorElIndiceUnico()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        await repositorio.AgregarAsync(RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW), CancellationToken.None);
        await repositorio.AgregarAsync(RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW), CancellationToken.None);

        // Act
        Func<Task> accion = () => _bd.Contexto.SaveChangesAsync();

        // Assert
        await accion.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task SaveChangesAsync_ConElMismoContactoEnDosServicios_LoPermite()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        await repositorio.AgregarAsync(RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW), CancellationToken.None);
        await repositorio.AgregarAsync(RegistroConfirmacion.Crear(qso.Id, ServicioExterno.EQsl), CancellationToken.None);

        // Act
        int guardados = await _bd.Contexto.SaveChangesAsync();

        // Assert
        guardados.Should().Be(2);
    }

    [Fact]
    public async Task SaveChangesAsync_ConContactoInexistente_LanzaPorLaClaveForanea()
    {
        // Arrange
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        await repositorio.AgregarAsync(RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW), CancellationToken.None);

        // Act
        Func<Task> accion = () => _bd.Contexto.SaveChangesAsync();

        // Assert
        await accion.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task EliminarContacto_ConRegistros_EliminaTambienSusRegistrosEnCascada()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        await repositorio.AgregarAsync(RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW), CancellationToken.None);
        await _bd.Contexto.SaveChangesAsync();

        // Act
        _bd.Contexto.Qsos.Remove(qso);
        await _bd.Contexto.SaveChangesAsync();

        // Assert
        (await repositorio.ObtenerTodosAsync(CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task InsertarConSql_ConServicioNoPermitido_LoRechazaElCheck()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        string sql = $"INSERT INTO RegistrosConfirmacion (Id, QsoId, Servicio, Estado) VALUES ('{Guid.NewGuid().ToString().ToUpperInvariant()}', '{qso.Id.ToString().ToUpperInvariant()}', 'Otro', 'SinEnviar')";

        // Act
        Func<Task> accion = () => _bd.Contexto.Database.ExecuteSqlRawAsync(sql);

        // Assert
        await accion.Should().ThrowAsync<SqliteException>();
    }

    [Fact]
    public async Task InsertarConSql_ConEstadoNoPermitido_LoRechazaElCheck()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        string sql = $"INSERT INTO RegistrosConfirmacion (Id, QsoId, Servicio, Estado) VALUES ('{Guid.NewGuid().ToString().ToUpperInvariant()}', '{qso.Id.ToString().ToUpperInvariant()}', 'LoTW', 'Raro')";

        // Act
        Func<Task> accion = () => _bd.Contexto.Database.ExecuteSqlRawAsync(sql);

        // Assert
        await accion.Should().ThrowAsync<SqliteException>();
    }

    [Fact]
    public async Task InsertarConSql_ConRechazadoSinMotivo_LoRechazaElCheck()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        string sql = $"INSERT INTO RegistrosConfirmacion (Id, QsoId, Servicio, Estado) VALUES ('{Guid.NewGuid().ToString().ToUpperInvariant()}', '{qso.Id.ToString().ToUpperInvariant()}', 'LoTW', 'Rechazado')";

        // Act
        Func<Task> accion = () => _bd.Contexto.Database.ExecuteSqlRawAsync(sql);

        // Assert
        await accion.Should().ThrowAsync<SqliteException>();
    }

    [Fact]
    public async Task ContarPorEstadoAsync_ConRegistrosEnVariosEstados_AgrupaCorrectamente()
    {
        // Arrange
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        Qso a = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso b = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        Qso c = await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        RegistroConfirmacion enviadoA = RegistroConfirmacion.Crear(a.Id, ServicioExterno.LoTW);
        enviadoA.MarcarEnviado(_fecha);
        RegistroConfirmacion enviadoB = RegistroConfirmacion.Crear(b.Id, ServicioExterno.LoTW);
        enviadoB.MarcarEnviado(_fecha);
        RegistroConfirmacion confirmadoC = RegistroConfirmacion.Crear(c.Id, ServicioExterno.LoTW);
        confirmadoC.MarcarConfirmado(_fecha);
        foreach (RegistroConfirmacion registro in new[] { enviadoA, enviadoB, confirmadoC })
        {
            await repositorio.AgregarAsync(registro, CancellationToken.None);
        }

        await _bd.Contexto.SaveChangesAsync();

        // Act
        IReadOnlyDictionary<EstadoConfirmacion, int> conteo = await repositorio.ContarPorEstadoAsync(ServicioExterno.LoTW, CancellationToken.None);

        // Assert
        conteo.Should().BeEquivalentTo(new Dictionary<EstadoConfirmacion, int>
        {
            [EstadoConfirmacion.Enviado] = 2,
            [EstadoConfirmacion.Confirmado] = 1
        });
    }

    [Fact]
    public async Task ObtenerPorEstadoAsync_FiltraPorServicioYEstado()
    {
        // Arrange
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        Qso a = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RegistroConfirmacion enviadoLoTW = RegistroConfirmacion.Crear(a.Id, ServicioExterno.LoTW);
        enviadoLoTW.MarcarEnviado(_fecha);
        RegistroConfirmacion enviadoEQsl = RegistroConfirmacion.Crear(a.Id, ServicioExterno.EQsl);
        enviadoEQsl.MarcarEnviado(_fecha);
        await repositorio.AgregarAsync(enviadoLoTW, CancellationToken.None);
        await repositorio.AgregarAsync(enviadoEQsl, CancellationToken.None);
        await _bd.Contexto.SaveChangesAsync();

        // Act
        IReadOnlyList<RegistroConfirmacion> resultado = await repositorio
            .ObtenerPorEstadoAsync(ServicioExterno.EQsl, EstadoConfirmacion.Enviado, CancellationToken.None);

        // Assert
        resultado.Should().ContainSingle(r => r.Servicio == ServicioExterno.EQsl);
    }

    [Fact]
    public async Task SaveChangesAsync_TrasModificarUnRegistroLeido_PersisteLaTransicion()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RepositorioConfirmaciones repositorio = new(_bd.Contexto);
        await repositorio.AgregarAsync(RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW), CancellationToken.None);
        await _bd.Contexto.SaveChangesAsync();
        RegistroConfirmacion registro = (await repositorio.ObtenerAsync(qso.Id, ServicioExterno.LoTW, CancellationToken.None))!;

        // Act
        registro.MarcarRechazado("Falta la ubicacion");
        await _bd.Contexto.SaveChangesAsync();

        // Assert
        using ContextoRadioAficionado otro = _bd.NuevoContexto();
        RegistroConfirmacion? leido = await new RepositorioConfirmaciones(otro).ObtenerAsync(qso.Id, ServicioExterno.LoTW, CancellationToken.None);
        leido!.Should().Match<RegistroConfirmacion>(r => r.Estado == EstadoConfirmacion.Rechazado && r.Motivo == "Falta la ubicacion");
    }
}
