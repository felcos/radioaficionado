using System.Net;
using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Protocolo;

namespace RadioAficionado.Servicio.Tests.Interoperabilidad;

/// <summary>Reparto de los mensajes UDP: decodificaciones al roster, contactos al logbook y ordenes con efecto real y comprobacion de origen.</summary>
public sealed class ProcesadorMensajesUdpTests
{
    private static readonly IPEndPoint _local = new(IPAddress.Loopback, 50000);
    private static readonly IPEndPoint _remoto = new(IPAddress.Parse("192.168.1.50"), 50000);

    private static MensajeDecode Decode(string texto, bool offAir = false)
    {
        uint ahora = (uint)Math.Max(1000, DateTime.UtcNow.TimeOfDay.TotalMilliseconds - 1000);
        return new MensajeDecode("WSJT-X", true, ahora, -10, 0.2, 1500, "~", texto, false, offAir);
    }

    [Fact]
    public async Task Receptor_Decodificacion_AparecEnElRosterConBandaYModoDelEstado()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarStatus(new MensajeStatus("WSJT-X", 14_074_000, "FT8", "", "", "FT8", false, false, false, 1500, 1500, "EA4TST", "IN80", "", false, "", false, 0, 0, 15, "Default"), 3), _local, FuenteDatagrama.Receptor, default);
        EstacionRoster? recibida = null;
        banco.Procesador.DecodificacionRecibida += (_, e) => recibida = e;

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarDecode(Decode("CQ DX DL1ABC JO31"), 3), _local, FuenteDatagrama.Receptor, default);

        // Assert
        banco.Roster.Total.Should().Be(1);
        recibida.Should().NotBeNull();
        recibida!.Indicativo.Should().Be("DL1ABC");
        recibida.Banda.Should().Be(RadioAficionado.Dominio.ObjetosDeValor.BandaRadio.Banda20m);
        recibida.Modo.Should().Be(RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion.FT8);
        recibida.Cq.Modificador.Should().Be(ModificadorCq.Dx);
        recibida.Udp.Should().NotBeNull();
        banco.Monitor.ObtenerClientes().Should().ContainSingle(c => c.IndicativoPropio == "EA4TST");
    }

    [Fact]
    public async Task Receptor_DecodificacionOffAirOSinIndicativo_NoEntraEnElRoster()
    {
        // Arrange
        BancoInterop banco = new();

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarDecode(Decode("CQ DL1ABC JO31", offAir: true), 3), _local, FuenteDatagrama.Receptor, default);
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarDecode(Decode("TEXTO SIN INDICATIVO"), 3), _local, FuenteDatagrama.Receptor, default);

        // Assert
        banco.Roster.Total.Should().Be(0);
    }

    [Fact]
    public async Task Receptor_Clear_VaciaElRosterYAvisa()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarDecode(Decode("CQ DL1ABC JO31"), 3), _local, FuenteDatagrama.Receptor, default);
        string? motivo = null;
        banco.Procesador.LimpiezaSolicitada += (_, m) => motivo = m;

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarClear(new MensajeClear("WSJT-X"), 3), _local, FuenteDatagrama.Receptor, default);

        // Assert
        banco.Roster.Total.Should().Be(0);
        motivo.Should().Contain("Clear");
    }

    [Fact]
    public async Task Receptor_ContactoRegistrado_SeGuardaConLaToleranciaConfigurada()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.ToleranciaDuplicadoMin = 7);
        MensajeQsoLogged qso = new("WSJT-X", DateTime.UtcNow.AddMinutes(-1), "DL1ABC", "JO31", 14_074_000, "FT8", "-10", "-12", "5", "hola", "Hans", DateTime.UtcNow.AddMinutes(-2), "EA4TST", "EA4TST", "IN80");

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarQsoLogged(qso, 3), _local, FuenteDatagrama.Receptor, default);

        // Assert
        banco.Importador.Verify(i => i.ImportarContactoAsync(
            It.Is<ContactoEntrante>(c => c.Indicativo == "DL1ABC" && c.Origen == "udp" && c.FrecuenciaHz == 14_074_000 && c.Modo == "FT8" && c.Localizador == "JO31" && c.PotenciaVatios == 5.0),
            TimeSpan.FromMinutes(7),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Receptor_ContactoRegistradoConGuardadoDesactivado_NoSeGuarda()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.GuardarContactosRecibidos = false);
        MensajeQsoLogged qso = new("WSJT-X", DateTime.UtcNow.AddMinutes(-1), "DL1ABC", "JO31", 14_074_000, "FT8", "-10", "-12", "5", "", "", DateTime.UtcNow.AddMinutes(-2), "EA4TST", "EA4TST", "IN80");

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarQsoLogged(qso, 3), _local, FuenteDatagrama.Receptor, default);

        // Assert
        banco.Importador.Verify(i => i.ImportarContactoAsync(It.IsAny<ContactoEntrante>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Receptor_ContactoEnAdif_SeImportaConElPerfilDeWsjtx()
    {
        // Arrange
        BancoInterop banco = new();

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarAdif("WSJT-X", "<adif_ver:5>3.1.4<eoh><call:6>DL1ABC<eor>", 3), _local, FuenteDatagrama.Receptor, default);

        // Assert
        banco.Importador.Verify(i => i.ImportarAdifAsync(It.Is<string>(a => a.Contains("DL1ABC")), "udp", "wsjtx", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Orden_HaltTx_DetieneLaTransmision()
    {
        // Arrange
        BancoInterop banco = new();

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarHaltTx(new MensajeHaltTx("GridTracker", false), 3), _local, FuenteDatagrama.Emisor, default);

        // Assert
        banco.Operacion.Verify(o => o.DetenerTxAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Orden_HighlightCallsign_ResaltaEnElRosterYClearAllLoQuita()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarDecode(Decode("CQ DL1ABC JO31"), 3), _local, FuenteDatagrama.Receptor, default);
        ColorQt color = new(true, 255, 0, 0);

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarHighlightCallsign(new MensajeHighlightCallsign("JTAlert", "DL1ABC", color, color, false), 3), _local, FuenteDatagrama.Emisor, default);
        bool resaltada = banco.Roster.ObtenerEstaciones().Single().Resaltada;
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarHighlightCallsign(new MensajeHighlightCallsign("JTAlert", "CLEARALL!", ColorQt.Invalido, ColorQt.Invalido, false), 3), _local, FuenteDatagrama.Emisor, default);

        // Assert
        resaltada.Should().BeTrue();
        banco.Roster.ObtenerEstaciones().Single().Resaltada.Should().BeFalse();
    }

    [Fact]
    public async Task Orden_ClearDeUnaAplicacion_VaciaRosterYVentanaDeDecodificaciones()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarDecode(Decode("CQ DL1ABC JO31"), 3), _local, FuenteDatagrama.Receptor, default);
        string? ventana = null;
        banco.Procesador.LimpiezaSolicitada += (_, m) => ventana = m;

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarClear(new MensajeClear("GridTracker", 2), 3), _local, FuenteDatagrama.Emisor, default);

        // Assert
        banco.Roster.Total.Should().Be(0);
        ventana.Should().NotBeNull();
        banco.Monitor.Obtener().Should().Contain(e => e.Tipo == "orden" && e.Resumen.Contains("Clear"));
    }

    [Fact]
    public async Task Orden_Replay_SolicitaReemitirLasDecodificaciones()
    {
        // Arrange
        BancoInterop banco = new();
        int solicitudes = 0;
        banco.Procesador.ReplaySolicitado += (_, _) => solicitudes++;

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarReplay(new MensajeReplay("GridTracker"), 3), _local, FuenteDatagrama.Emisor, default);

        // Assert
        solicitudes.Should().Be(1);
    }

    [Fact]
    public async Task Orden_ReplyDesdeElPropioEquipo_PreparaLaRespuestaALaEstacion()
    {
        // Arrange
        BancoInterop banco = new();
        MensajeReply reply = new("WSJT-X", 3_600_000, -12, 0.2, 1500, "~", "CQ DL1ABC JO31", false, 0);

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarReply(reply, 3), _local, FuenteDatagrama.Emisor, default);

        // Assert
        banco.Operacion.Verify(o => o.SeleccionarEstacionAsync("DL1ABC", "JO31", -12, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Orden_ReplyDesdeUnOrigenNoAutorizado_NoTransmiteYSeRegistraElRechazo()
    {
        // Arrange
        BancoInterop banco = new();
        MensajeReply reply = new("WSJT-X", 3_600_000, -12, 0.2, 1500, "~", "CQ DL1ABC JO31", false, 0);

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarReply(reply, 3), _remoto, FuenteDatagrama.Emisor, default);

        // Assert
        banco.Operacion.Verify(o => o.SeleccionarEstacionAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        banco.Monitor.Estadisticas().OrdenesRechazadas.Should().Be(1);
        banco.Monitor.Obtener().Should().Contain(e => e.Tipo == "rechazo");
    }

    [Fact]
    public async Task Orden_ReplyDesdeLaRedConPermisoExpreso_SeAtiende()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.PermitirOrdenesTransmisionDesdeRed = true);
        MensajeReply reply = new("WSJT-X", 3_600_000, -12, 0.2, 1500, "~", "CQ DL1ABC JO31", false, 0);

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarReply(reply, 3), _remoto, FuenteDatagrama.Emisor, default);

        // Assert
        banco.Operacion.Verify(o => o.SeleccionarEstacionAsync("DL1ABC", "JO31", -12, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Orden_FreeTextConEnvio_RequiereOrigenAutorizado()
    {
        // Arrange
        BancoInterop banco = new();

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarFreeText(new MensajeFreeText("X", "73", true), 3), _remoto, FuenteDatagrama.Emisor, default);
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarFreeText(new MensajeFreeText("X", "73", true), 3), _local, FuenteDatagrama.Emisor, default);

        // Assert
        banco.Operacion.Verify(o => o.SeleccionarMensajeTxAsync(5, "73", It.IsAny<CancellationToken>()), Times.Once);
        banco.Monitor.Estadisticas().OrdenesRechazadas.Should().Be(1);
    }

    [Fact]
    public async Task Orden_ConLasOrdenesLocalesDesactivadas_NiSiquieraElPropioEquipoTransmite()
    {
        // Arrange
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.PermitirOrdenesTransmisionLocales = false);
        MensajeReply reply = new("WSJT-X", 3_600_000, -12, 0.2, 1500, "~", "CQ DL1ABC JO31", false, 0);

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarReply(reply, 3), _local, FuenteDatagrama.Emisor, default);

        // Assert
        banco.Operacion.Verify(o => o.SeleccionarEstacionAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Entrada_MalformadosYDesconocidos_SeDescartanSeCuentanYElServicioSigue()
    {
        // Arrange
        BancoInterop banco = new();
        byte[] desconocido = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("X"), 3);
        desconocido[11] = 77;

        // Act
        await banco.Procesador.ProcesarAsync(new byte[] { 1, 2, 3 }, _local, FuenteDatagrama.Receptor, default);
        await banco.Procesador.ProcesarAsync(desconocido, _local, FuenteDatagrama.Receptor, default);
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarDecode(Decode("CQ DL1ABC JO31"), 3), _local, FuenteDatagrama.Receptor, default);

        // Assert
        EstadisticasUdp e = banco.Monitor.Estadisticas();
        e.DescartadosMalformados.Should().Be(1);
        e.TiposDesconocidos.Should().Be(1);
        banco.Roster.Total.Should().Be(1);
    }

    [Fact]
    public void Admitir_DatagramaMayorQueElLimite_SeDescartaYSeCuenta()
    {
        // Arrange
        BancoInterop banco = new();

        // Act
        bool admitido = banco.Procesador.Admitir(new byte[3000], 2048, 100, new LimitadorFrecuencia(), _local);

        // Assert
        admitido.Should().BeFalse();
        banco.Monitor.Estadisticas().DescartadosTamano.Should().Be(1);
    }

    [Fact]
    public void Admitir_MasDatagramasPorSegundoQueElLimite_SeDescartanLosSobrantes()
    {
        // Arrange
        BancoInterop banco = new();
        LimitadorFrecuencia limitador = new();
        int admitidos = 0;

        // Act
        for (int i = 0; i < 250; i++)
        {
            if (banco.Procesador.Admitir(new byte[20], 2048, 100, limitador, _local))
            {
                admitidos++;
            }
        }

        // Assert
        admitidos.Should().BeLessThanOrEqualTo(101);
        banco.Monitor.Estadisticas().DescartadosFrecuencia.Should().BeGreaterThan(100);
    }

    [Fact]
    public async Task Entrada_200DatagramasHostilesMezcladosConValidos_ElTraficoValidoSigueFuncionando()
    {
        // Arrange
        BancoInterop banco = new();
        Random azar = new(77);
        byte[] valido = EscritorMensajeWsjtx.SerializarDecode(Decode("CQ DL1ABC JO31"), 3);

        // Act
        for (int i = 0; i < 200; i++)
        {
            byte[] basura = new byte[azar.Next(0, 1500)];
            azar.NextBytes(basura);
            await banco.Procesador.ProcesarAsync(basura, _local, FuenteDatagrama.Receptor, default);
        }

        await banco.Procesador.ProcesarAsync(valido, _local, FuenteDatagrama.Receptor, default);

        // Assert
        banco.Roster.Total.Should().Be(1);
        banco.Monitor.Estadisticas().DescartadosMalformados.Should().BeGreaterThan(150);
    }

    [Fact]
    public void EsOrigenAutorizado_LoopbackYRed_SegunLosAjustes()
    {
        // Arrange
        BancoInterop banco = new();

        // Act / Assert
        banco.Procesador.EsOrigenAutorizado(_local).Should().BeTrue();
        banco.Procesador.EsOrigenAutorizado(_remoto).Should().BeFalse();
    }

    [Fact]
    public async Task Reproduccion_ContactosDeUnaGrabacion_NuncaSeGuardanEnElLogbook()
    {
        // Arrange
        BancoInterop banco = new();
        MensajeQsoLogged qso = new("WSJT-X", DateTime.UtcNow.AddMinutes(-1), "DL1ABC", "JO31", 14_074_000, "FT8", "-10", "-12", "5", "", "", DateTime.UtcNow.AddMinutes(-2), "EA4TST", "EA4TST", "IN80");

        // Act
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarQsoLogged(qso, 3), _local, FuenteDatagrama.Reproduccion, default);
        await banco.Procesador.ProcesarAsync(EscritorMensajeWsjtx.SerializarAdif("WSJT-X", "<eoh><call:6>DL1ABC<eor>", 3), _local, FuenteDatagrama.Reproduccion, default);

        // Assert
        banco.Importador.Verify(i => i.ImportarContactoAsync(It.IsAny<ContactoEntrante>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
        banco.Importador.Verify(i => i.ImportarAdifAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
