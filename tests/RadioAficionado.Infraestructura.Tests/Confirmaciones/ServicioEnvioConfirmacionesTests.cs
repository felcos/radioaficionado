using System.Diagnostics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del envío incremental e idempotente, con base SQLite en memoria y servicios externos simulados.
/// </summary>
public sealed class ServicioEnvioConfirmacionesTests : IDisposable
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ContextoSqliteEnMemoria _bd = new();
    private readonly Mock<IServicioConfirmaciones> _servicioExterno = new();
    private readonly ConfiguracionLoTW _configuracionLoTW = new() { IndicativoPropio = "EA4ABC", NombreUbicacionTqsl = "Casa" };
    private readonly ConfiguracionConfirmaciones _ajustes = new() { TamanoLote = 500, MaximoIntentos = 3, EsperaBaseSegundos = 2, EsperaMaximaSegundos = 60 };
    private readonly ControlEnviosConfirmaciones _control;
    private readonly TiempoFalso _tiempo = new(_ahora);
    private readonly List<TimeSpan> _esperas = new();

    public ServicioEnvioConfirmacionesTests()
    {
        _control = new ControlEnviosConfirmaciones(_tiempo);
    }

    public void Dispose()
    {
        _bd.Dispose();
    }

    [Fact]
    public async Task PrepararVistaPreviaAsync_ConContactosPendientes_NoEnviaNadaNiGuardaEstado()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        VistaPreviaEnvio vista = await servicio.PrepararVistaPreviaAsync(ServicioExterno.EQsl);

        // Assert
        vista.ParaEnviar.Should().HaveCount(2);
        _servicioExterno.VerifyNoOtherCalls();
        (await _bd.Registros.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task PrepararVistaPreviaAsync_ConContactosConErrores_LosListaComoIncidencias()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso sinPropio = await _bd.AgregarQsoAsync("N0CALL", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        VistaPreviaEnvio vista = await servicio.PrepararVistaPreviaAsync(ServicioExterno.EQsl);

        // Assert
        vista.Incidencias.Should().ContainSingle(i => i.QsoId == sinPropio.Id);
    }

    [Fact]
    public async Task PrepararVistaPreviaAsync_ConDosIndicativos_CuentaCuantosSeEnviaranConCada()
    {
        // Arrange
        _configuracionLoTW.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EA4ABC", NombreUbicacion = "Casa" });
        _configuracionLoTW.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EC4CLUB", NombreUbicacion = "Club" });
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        await _bd.AgregarQsoAsync("EC4CLUB", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        await _bd.AgregarQsoAsync("EC4CLUB", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        VistaPreviaEnvio vista = await servicio.PrepararVistaPreviaAsync(ServicioExterno.LoTW);

        // Assert
        vista.ParaEnviarPorIndicativo.Should().BeEquivalentTo(new Dictionary<string, int> { ["EA4ABC"] = 1, ["EC4CLUB"] = 2 });
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConEnvioCorrecto_MarcaLosContactosComoEnviados()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.Enviados.Should().Be(2);
        (await _bd.Registros.CountAsync(r => r.Estado == EstadoConfirmacion.Enviado)).Should().Be(2);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConEnvioCorrecto_GuardaLaFechaDeEnvio()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        (await _bd.Registros.SingleAsync()).FechaEnvio.Should().Be(_ahora);
    }

    [Fact]
    public async Task EnviarPendientesAsync_RepetidoDosVeces_NoReenviaNiDuplicaRegistros()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Act
        ResumenEnvio segundo = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        segundo.Enviados.Should().Be(0);
        _servicioExterno.Verify(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()), Times.Once);
        (await _bd.Registros.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConUnContactoNuevoTrasUnEnvio_SoloEnviaElNuevo()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        List<IReadOnlyList<Qso>> lotes = ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);
        Qso nuevo = await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-02T12:00:00Z");

        // Act
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        lotes.Last().Select(q => q.Id).Should().Equal(nuevo.Id);
    }

    [Fact]
    public async Task EnviarPendientesAsync_InterrumpidoAMedias_AlRepetirNoReenviaLoYaEnviado()
    {
        // Arrange
        _ajustes.TamanoLote = 2;
        for (int i = 0; i < 4; i++)
        {
            await _bd.AgregarQsoAsync("EA4ABC", $"K1AA{(char)('A' + i)}", 14.074, ModoOperacion.FT8, $"2025-06-01T12:0{i}:00Z");
        }

        List<Guid> subidos = new();
        int llamadas = 0;
        _servicioExterno
            .Setup(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .Returns<IReadOnlyList<Qso>, ServicioExterno, CancellationToken>((lote, _, _) =>
            {
                llamadas++;
                if (llamadas == 2)
                {
                    throw new InvalidOperationException("proceso interrumpido");
                }

                subidos.AddRange(lote.Select(q => q.Id));
                return Task.FromResult(new ResultadoSubida(true, lote.Count, 0, "ok", ServicioExterno.EQsl));
            });
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        Func<Task> primera = () => servicio.EnviarPendientesAsync(ServicioExterno.EQsl);
        await primera.Should().ThrowAsync<InvalidOperationException>();
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        subidos.Should().HaveCount(4).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task EnviarPendientesAsync_TrasInterrupcion_LiberaElBloqueoDeEnvioEnCurso()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _servicioExterno
            .Setup(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("fallo"));
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.Invoking(s => s.EnviarPendientesAsync(ServicioExterno.EQsl)).Should().ThrowAsync<InvalidOperationException>();

        // Assert
        _control.IntentarIniciarEnvio(ServicioExterno.EQsl).Should().BeTrue();
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConFalloDeConexion_DejaLosContactosSinEnviar()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarFalloTransitorio(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        (resumen.Enviados, resumen.Pendientes).Should().Be((0, 1));
        (await _bd.Registros.CountAsync(r => r.Estado == EstadoConfirmacion.Enviado)).Should().Be(0);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConFalloDeConexion_ReintentaConEsperaExponencial()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarFalloTransitorio(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        _esperas.Should().Equal(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4));
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConFalloDeConexion_ElMensajeIndicaQueSeReintentara()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarFalloTransitorio(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.Mensaje.Should().Contain("reintentar");
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConFalloUnaVezYLuegoExito_EnviaElContacto()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Queue<ResultadoSubida> respuestas = new(new[]
        {
            new ResultadoSubida(false, 0, 0, "sin red", ServicioExterno.EQsl, EsFalloTransitorio: true),
            new ResultadoSubida(true, 1, 0, "ok", ServicioExterno.EQsl)
        });
        _servicioExterno
            .Setup(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => respuestas.Dequeue());
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.Enviados.Should().Be(1);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConCincoFalloSeguidos_PausaLosEnvios()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarFalloTransitorio(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Act
        ResumenEnvio segundo = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        segundo.Pausado.Should().BeTrue();
        _servicioExterno.Verify(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()), Times.Exactly(5));
    }

    [Fact]
    public async Task EnviarPendientesAsync_EstandoPausado_NoLlamaAlServicioExterno()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarFalloTransitorio(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);
        _servicioExterno.Invocations.Clear();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.Pausado.Should().BeTrue();
        _servicioExterno.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EnviarPendientesAsync_TrasLaPausa_VuelveAIntentar()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarFalloTransitorio(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);
        _tiempo.Avanzar(TimeSpan.FromMinutes(_ajustes.PausaMinutos + 1));
        ConfigurarSubidaCorrecta(ServicioExterno.EQsl);

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.Enviados.Should().Be(1);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConContactoConErrorDeDatos_LoRechazaLocalmenteSinEnviarlo()
    {
        // Arrange
        Qso malo = await _bd.AgregarQsoAsync("N0CALL", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso bueno = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        List<IReadOnlyList<Qso>> lotes = ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.Rechazados.Should().Be(1);
        lotes.SelectMany(l => l).Select(q => q.Id).Should().Equal(bueno.Id);
        RegistroConfirmacion registro = await _bd.Registros.SingleAsync(r => r.QsoId == malo.Id);
        registro.Should().Match<RegistroConfirmacion>(r => r.Estado == EstadoConfirmacion.Rechazado && !string.IsNullOrWhiteSpace(r.Motivo));
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConContactoReimportadoDeUnoYaEnviado_NoLoReenvia()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        List<IReadOnlyList<Qso>> lotes = ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.Incidencias.Should().ContainSingle(i => i.Tipo == TipoIncidenciaEnvio.Duplicado);
        lotes.Should().ContainSingle();
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConRechazoDefinitivoDelServicio_MarcaRechazadoConElMotivo()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _servicioExterno
            .Setup(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSubida(false, 0, 0, "Credenciales invalidas", ServicioExterno.EQsl));
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        RegistroConfirmacion registro = await _bd.Registros.SingleAsync();
        registro.Should().Match<RegistroConfirmacion>(r => r.Estado == EstadoConfirmacion.Rechazado && r.Motivo == "Credenciales invalidas");
        _servicioExterno.Verify(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConTodosRechazadosPorElServicio_LosMarcaRechazados()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _servicioExterno
            .Setup(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSubida(true, 0, 1, "0 accepted, 1 rejected", ServicioExterno.EQsl));
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        (resumen.Enviados, resumen.Rechazados).Should().Be((0, 1));
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConProblemaLocalDeFirma_NoCambiaElEstadoNiCuentaComoFalloDelServicio()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _servicioExterno
            .Setup(s => s.SubirQsosDeIndicativoAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.LoTW, "EA4ABC", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSubida(false, 0, 0, "Certificado caducado.", ServicioExterno.LoTW, NoSeEnvioNada: true));
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.LoTW);

        // Assert
        (resumen.Pendientes, resumen.Mensaje!.Contains("Certificado caducado")).Should().Be((1, true));
        (await _bd.Registros.CountAsync()).Should().Be(0);
        _control.ObtenerFallosSeguidos(ServicioExterno.LoTW).Should().Be(0);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConDosIndicativosEnLoTW_EnviaCadaGrupoConSuIndicativo()
    {
        // Arrange
        _configuracionLoTW.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EA4ABC", NombreUbicacion = "Casa" });
        _configuracionLoTW.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EC4CLUB", NombreUbicacion = "Club" });
        Qso deCasa = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso deClub = await _bd.AgregarQsoAsync("EC4CLUB", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        Dictionary<string, List<Guid>> porIndicativo = new(StringComparer.OrdinalIgnoreCase);
        _servicioExterno
            .Setup(s => s.SubirQsosDeIndicativoAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.LoTW, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<IReadOnlyList<Qso>, ServicioExterno, string, CancellationToken>((lote, _, indicativo, _) =>
            {
                porIndicativo[indicativo] = lote.Select(q => q.Id).ToList();
                return Task.FromResult(new ResultadoSubida(true, lote.Count, 0, "ok", ServicioExterno.LoTW));
            });
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.EnviarPendientesAsync(ServicioExterno.LoTW);

        // Assert
        porIndicativo.Should().BeEquivalentTo(new Dictionary<string, List<Guid>>
        {
            ["EA4ABC"] = new() { deCasa.Id },
            ["EC4CLUB"] = new() { deClub.Id }
        });
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConIndicativoSinUbicacionEnLoTW_LoRechazaYEnviaElResto()
    {
        // Arrange
        Qso sinUbicacion = await _bd.AgregarQsoAsync("EC4CLUB", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _servicioExterno
            .Setup(s => s.SubirQsosDeIndicativoAsync(It.IsAny<IReadOnlyList<Qso>>(), ServicioExterno.LoTW, "EA4ABC", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSubida(true, 1, 0, "ok", ServicioExterno.LoTW));
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.LoTW);

        // Assert
        (resumen.Enviados, resumen.Rechazados).Should().Be((1, 1));
        (await _bd.Registros.SingleAsync(r => r.Estado == EstadoConfirmacion.Rechazado)).QsoId.Should().Be(sinUbicacion.Id);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ParaEQsl_NoUsaLaSubidaPorIndicativo()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        _servicioExterno.Verify(
            s => s.SubirQsosDeIndicativoAsync(It.IsAny<IReadOnlyList<Qso>>(), It.IsAny<ServicioExterno>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConEnvioYaEnCurso_NoHaceNada()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _control.IntentarIniciarEnvio(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        resumen.EnCurso.Should().BeTrue();
        _servicioExterno.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EnviarPendientesAsync_ParaQslDePapel_NoLoAdmite()
    {
        // Arrange
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        ResumenEnvio resumen = await servicio.EnviarPendientesAsync(ServicioExterno.QslPapel);

        // Assert
        resumen.Mensaje.Should().Contain("no admite");
    }

    [Fact]
    public async Task EnviarPendientesAsync_ConLotesPequenos_GuardaElEstadoDeCadaLote()
    {
        // Arrange
        _ajustes.TamanoLote = 1;
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");
        List<IReadOnlyList<Qso>> lotes = ConfigurarSubidaCorrecta(ServicioExterno.EQsl);
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.EnviarPendientesAsync(ServicioExterno.EQsl);

        // Assert
        lotes.Should().HaveCount(2);
    }

    [Fact]
    public async Task PrepararVistaPreviaAsync_ConMilContactos_TardaMenosDeSesentaSegundos()
    {
        // Arrange
        List<Qso> qsos = new();
        for (int i = 0; i < 1000; i++)
        {
            string contacto = $"K1{(char)('A' + (i / 676 % 26))}{(char)('A' + (i / 26 % 26))}{(char)('A' + (i % 26))}";
            qsos.Add(ApoyoQso.Crear("EA4ABC", contacto, 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z"));
        }

        _bd.Contexto.Qsos.AddRange(qsos);
        await _bd.Contexto.SaveChangesAsync();
        ServicioEnvioConfirmaciones servicio = CrearServicio();
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        VistaPreviaEnvio vista = await servicio.PrepararVistaPreviaAsync(ServicioExterno.LoTW);
        reloj.Stop();

        // Assert
        (vista.ParaEnviar.Count, reloj.Elapsed < TimeSpan.FromSeconds(60)).Should().Be((1000, true));
    }

    [Fact]
    public void CalcularEspera_ConTope_NuncaLoSupera()
    {
        // Arrange
        _ajustes.EsperaBaseSegundos = 2;
        _ajustes.EsperaMaximaSegundos = 10;
        ServicioEnvioConfirmaciones servicio = CrearServicio();

        // Act
        IEnumerable<double> esperas = Enumerable.Range(1, 5).Select(i => servicio.CalcularEspera(i).TotalSeconds);

        // Assert
        esperas.Should().Equal(2, 4, 8, 10, 10);
    }

    private ServicioEnvioConfirmaciones CrearServicio()
    {
        return new ServicioEnvioConfirmaciones(
            new RepositorioQso(_bd.Contexto),
            new RepositorioConfirmaciones(_bd.Contexto),
            new UnidadDeTrabajo(_bd.Contexto),
            _servicioExterno.Object,
            _configuracionLoTW,
            _ajustes,
            _control,
            _tiempo,
            NullLogger<ServicioEnvioConfirmaciones>.Instance,
            (espera, _) =>
            {
                _esperas.Add(espera);
                return Task.CompletedTask;
            });
    }

    private List<IReadOnlyList<Qso>> ConfigurarSubidaCorrecta(ServicioExterno servicio)
    {
        List<IReadOnlyList<Qso>> lotes = new();
        _servicioExterno.Reset();
        _servicioExterno
            .Setup(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), servicio, It.IsAny<CancellationToken>()))
            .Returns<IReadOnlyList<Qso>, ServicioExterno, CancellationToken>((lote, _, _) =>
            {
                lotes.Add(lote.ToList());
                return Task.FromResult(new ResultadoSubida(true, lote.Count, 0, "ok", servicio));
            });
        return lotes;
    }

    private void ConfigurarFalloTransitorio(ServicioExterno servicio)
    {
        _servicioExterno.Reset();
        _servicioExterno
            .Setup(s => s.SubirQsosAsync(It.IsAny<IReadOnlyList<Qso>>(), servicio, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSubida(false, 0, 0, "Error de conexion: sin red", servicio, EsFalloTransitorio: true));
    }
}
