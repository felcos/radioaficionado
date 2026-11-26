using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.Tests.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>Panel de espectro (suscripcion, bajo consumo, toque para sintonizar) y de decodificaciones (filtros, exportacion).</summary>
public sealed class PanelesEspectroYDecodificacionesTests
{
    private static (PanelWaterfallMobileViewModel Panel, RelayFalso Relay, ServicioAjustesMovil Ajustes, ServicioConsumoDatos Consumo) CrearEspectro()
    {
        RelayFalso relay = new();
        ServicioAjustesMovil ajustes = new(new AlmacenLocalEnMemoria());
        ServicioConsumoDatos consumo = new(ajustes, new RelojManual());
        PanelWaterfallMobileViewModel panel = new(relay, new TextosMovil(), ajustes, consumo, new HiloUiInmediato());
        return (panel, relay, ajustes, consumo);
    }

    private static LineaEspectroRemotaDto Linea(int bins = 1000, long minimo = 14_000_000, double resolucion = 100)
        => new(new byte[bins], resolucion, minimo);

    // ------------------------------------------------------------------ Espectro

    [Fact]
    public async Task Espectro_AbrirLaPestana_PideElEspectroYSalirDejaDePedirlo()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, _, _) = CrearEspectro();

        // Act
        await panel.ActivarAsync();
        await panel.DesactivarAsync();

        // Assert
        relay.SuscripcionesEspectro.Select(s => s.Activa).Should().Equal(true, false);
    }

    [Fact]
    public async Task Espectro_ModoNormal_PideLaTasaDeLosAjustes()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, ServicioAjustesMovil ajustes, _) = CrearEspectro();
        ajustes.Actuales.LineasPorSegundo = 8;

        // Act
        await panel.ActivarAsync();

        // Assert
        relay.SuscripcionesEspectro.Last().Tasa.Should().Be(8);
    }

    [Fact]
    public async Task Espectro_BajoConsumo_BajaLaTasaYSeGuardaEnLosAjustes()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, ServicioAjustesMovil ajustes, _) = CrearEspectro();
        await panel.ActivarAsync();

        // Act
        panel.BajoConsumo = true;

        // Assert
        relay.SuscripcionesEspectro.Last().Should().Be((true, 1));
        ajustes.Actuales.BajoConsumo.Should().BeTrue();
        new SuscripcionEspectro(true, 1).EsBajoConsumo.Should().BeTrue();
    }

    [Fact]
    public async Task Espectro_SegundoPlano_DejaDeRecibirYAlVolverSeReanuda()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, _, _) = CrearEspectro();
        await panel.ActivarAsync();

        // Act
        await panel.AlPasarASegundoPlanoAsync();
        int lineas = 0;
        panel.LineaParaDibujar += _ => lineas++;
        relay.EmitirLinea(Linea());
        bool pausado = panel.Pausado;
        await panel.AlVolverAPrimerPlanoAsync();

        // Assert
        lineas.Should().Be(0);
        pausado.Should().BeTrue();
        relay.SuscripcionesEspectro.Select(s => s.Activa).Should().Equal(true, false, true);
    }

    [Fact]
    public async Task Espectro_PestanaCerrada_NoDibujaLineas()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, _, _) = CrearEspectro();
        int lineas = 0;
        panel.LineaParaDibujar += _ => lineas++;

        // Act
        relay.EmitirLinea(Linea());

        // Assert
        lineas.Should().Be(0);
    }

    [Fact]
    public async Task Espectro_PestanaAbierta_DibujaLasLineasYMarcaQueHayEspectro()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, ServicioAjustesMovil ajustes, _) = CrearEspectro();
        ajustes.Actuales.LineasPorSegundo = 10;
        await panel.ActivarAsync();
        int lineas = 0;
        panel.LineaParaDibujar += _ => lineas++;

        // Act
        relay.EmitirLinea(Linea());

        // Assert
        lineas.Should().Be(1);
        panel.HayEspectro.Should().BeTrue();
    }

    [Theory]
    [InlineData(0.0, 14_000_000L)]
    [InlineData(1.0, 14_099_900L)]
    [InlineData(0.5, 14_050_000L)]
    public async Task Espectro_TocarElEspectro_SintoniaLaFrecuenciaRedondeadaAlPaso(double fraccion, long esperadoMinimo)
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, ServicioAjustesMovil ajustes, _) = CrearEspectro();
        ajustes.Actuales.LineasPorSegundo = 10;
        ajustes.Actuales.PasoHz = 1000;
        await panel.ActivarAsync();
        relay.EmitirLinea(Linea());

        // Act
        await panel.SintonizarEnFraccionAsync(fraccion);

        // Assert
        long enviada = long.Parse(relay.Comandos.Single(c => c.Tipo == TipoComandoRig.CambiarFrecuencia).Payload!["valor"], System.Globalization.CultureInfo.InvariantCulture);
        enviada.Should().Be(AnalizadorFrecuencia.Redondear(esperadoMinimo, 1000));
        (enviada % 1000).Should().Be(0);
    }

    [Fact]
    public async Task Espectro_TocarSinEspectro_NoEnviaNada()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, RelayFalso relay, _, _) = CrearEspectro();

        // Act
        RespuestaRemotoRig? respuesta = await panel.SintonizarEnFraccionAsync(0.5);

        // Assert
        respuesta.Should().BeNull();
        relay.Comandos.Should().BeEmpty();
    }

    [Fact]
    public void Espectro_ElContadorDeDatosMuestraLoRecibidoEnLaSesion()
    {
        // Arrange
        (PanelWaterfallMobileViewModel panel, _, _, ServicioConsumoDatos consumo) = CrearEspectro();

        // Act
        consumo.SumarRecibidos(2048);

        // Assert
        panel.DatosTexto.Should().Contain("2.0 KB");
    }

    // ------------------------------------------------------------------ Decodificaciones

    private static (PanelDecodificacionesMobileViewModel Panel, RelayFalso Relay, AlmacenLocalEnMemoria Almacen) CrearDecod()
    {
        RelayFalso relay = new();
        AlmacenLocalEnMemoria almacen = new();
        PanelDecodificacionesMobileViewModel panel = new(relay, new TextosMovil(), new ServicioAjustesMovil(almacen), almacen, new HiloUiInmediato());
        return (panel, relay, almacen);
    }

    private static MensajeDecodificadoRemotoDto Msg(string texto, string? emisor, string modo = "FT8")
        => new(new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc), 1200, -8, 0.2, modo, texto, emisor, null, null, null, "texto");

    [Fact]
    public void Decodificaciones_LlegaUna_AparecenConHoraModoFrecuenciaYTexto()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();

        // Act
        relay.EmitirMensaje(Msg("CQ EA4ABC IN80", "EA4ABC"));

        // Assert
        FilaDecodificacion fila = panel.Visibles.Should().ContainSingle().Subject;
        fila.Modo.Should().Be("FT8");
        fila.FrecuenciaHz.Should().Be(14_074_000);
        fila.Banda.Should().Be("20 m");
        fila.Texto.Should().Be("CQ EA4ABC IN80");
        fila.Linea.Should().Contain("12:00:00").And.Contain("FT8");
        panel.Vacio.Should().BeFalse();
    }

    [Fact]
    public void Decodificaciones_MasRecientesPrimero()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();

        // Act
        relay.EmitirMensaje(Msg("PRIMERO", "EA4AAA"));
        relay.EmitirMensaje(Msg("SEGUNDO", "EA4BBB"));

        // Assert
        panel.Visibles[0].Texto.Should().Be("SEGUNDO");
    }

    [Fact]
    public void Decodificaciones_FiltroPorIndicativo_SoloLasQueLoContienen()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();
        relay.EmitirMensaje(Msg("CQ EA4ABC IN80", "EA4ABC"));
        relay.EmitirMensaje(Msg("CQ DL1XYZ JO40", "DL1XYZ"));

        // Act
        panel.IndicativoFiltro = "dl1";

        // Assert
        panel.Visibles.Should().ContainSingle().Which.Indicativo.Should().Be("DL1XYZ");
    }

    [Fact]
    public void Decodificaciones_FiltrosCombinados_DebenCumplirseTodos()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();
        relay.EmitirMensaje(Msg("CQ EA4ABC IN80", "EA4ABC", "FT8"));
        relay.EmitirMensaje(Msg("EA4ABC DL1XYZ -10", "DL1XYZ", "FT8"));
        relay.EmitirMensaje(Msg("CQ EA4XYZ IN80", "EA4XYZ", "FT4"));

        // Act
        panel.SoloCq = true;
        panel.ModoFiltro = "FT8";
        panel.BandaFiltro = "20 m";

        // Assert
        panel.Visibles.Should().ContainSingle().Which.Indicativo.Should().Be("EA4ABC");
    }

    [Fact]
    public void Decodificaciones_FiltroSinResultados_DiferenciaVacioDeSinCoincidencias()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();
        relay.EmitirMensaje(Msg("CQ EA4ABC IN80", "EA4ABC"));

        // Act
        panel.IndicativoFiltro = "ZZZ";

        // Assert
        panel.Visibles.Should().BeEmpty();
        panel.Vacio.Should().BeFalse();
        panel.VacioPorFiltro.Should().BeTrue();
    }

    [Fact]
    public void Decodificaciones_SinMensajes_EstadoVacio()
    {
        // Act
        (PanelDecodificacionesMobileViewModel panel, _, _) = CrearDecod();

        // Assert
        panel.Vacio.Should().BeTrue();
    }

    [Fact]
    public void Decodificaciones_LimpiarFiltros_VuelveAMostrarTodas()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();
        relay.EmitirMensaje(Msg("CQ EA4ABC IN80", "EA4ABC"));
        relay.EmitirMensaje(Msg("EA4ABC DL1XYZ -10", "DL1XYZ"));
        panel.SoloCq = true;

        // Act
        panel.LimpiarFiltros();

        // Assert
        panel.Visibles.Should().HaveCount(2);
    }

    [Fact]
    public void Decodificaciones_Exportar_GeneraTextoSoloConLasVisibles()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, AlmacenLocalEnMemoria almacen) = CrearDecod();
        relay.EmitirMensaje(Msg("CQ EA4ABC IN80", "EA4ABC"));
        relay.EmitirMensaje(Msg("EA4ABC DL1XYZ -10", "DL1XYZ"));
        panel.SoloCq = true;

        // Act
        panel.Exportar();

        // Assert
        panel.TextoExportado.Should().Contain("CQ EA4ABC IN80").And.NotContain("DL1XYZ -10");
        almacen.Contenido.Should().ContainKey("decodificaciones-export");
        panel.Mensaje.Should().Contain("1");
    }

    [Fact]
    public async Task Decodificaciones_TocarUna_SintoniaSuFrecuencia()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();
        relay.EmitirMensaje(Msg("CQ EA4ABC IN80", "EA4ABC"));

        // Act
        await panel.SintonizarAsync(panel.Visibles[0]);

        // Assert
        relay.Comandos.Should().ContainSingle(c => c.Tipo == TipoComandoRig.CambiarFrecuencia).Which.Payload!["valor"].Should().Be("14074000");
    }

    [Fact]
    public void Decodificaciones_Ficha_ApuntaALaWebDelPropioServidor()
    {
        // Arrange
        FilaDecodificacion fila = new(DateTime.UtcNow, "FT8", 14_074_000, "20 m", "CQ EA4ABC", "EA4ABC", -5, 1000);

        // Act
        Uri? ficha = PanelDecodificacionesMobileViewModel.FichaUrl(new Uri("https://ham.ejemplo.test"), fila);

        // Assert
        ficha!.ToString().Should().Be("https://ham.ejemplo.test/Operadores/Perfil?indicativo=EA4ABC");
        PanelDecodificacionesMobileViewModel.FichaUrl(new Uri("https://ham.ejemplo.test"), fila with { Indicativo = null }).Should().BeNull();
    }

    [Fact]
    public async Task Decodificaciones_SegundoPlano_DejaDeRecibir()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();
        await panel.ActivarAsync();

        // Act
        await panel.AlPasarASegundoPlanoAsync();
        await panel.AlVolverAPrimerPlanoAsync();

        // Assert
        relay.SuscripcionesDecodificaciones.Should().Equal(true, false, true);
    }

    [Fact]
    public void Decodificaciones_MaximoDe500_ConservaLasUltimas()
    {
        // Arrange
        (PanelDecodificacionesMobileViewModel panel, RelayFalso relay, _) = CrearDecod();

        // Act
        for (int i = 0; i < 520; i++)
        {
            relay.EmitirMensaje(Msg("CQ N" + i, "N" + i));
        }

        // Assert
        panel.Visibles.Should().HaveCount(500);
        panel.Visibles[0].Texto.Should().Be("CQ N519");
    }
}
