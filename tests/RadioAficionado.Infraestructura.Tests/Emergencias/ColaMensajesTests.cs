using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Cola de mensajes: reenvio solo por canales automaticos disponibles, estados, reintentos con espera creciente, pausa del canal y canales manuales.</summary>
[Trait("Category", "Integration")]
public sealed class ColaMensajesTests : IDisposable
{
    private readonly EntornoEmergencias _e = new();

    public void Dispose() => _e.Dispose();

    private async Task<EstadoMensajeEmergencia> EstadoDeAsync(Guid id) => (await _e.Repositorio.ObtenerMensajeAsync(id))!.Estado;

    [Fact]
    public async Task SinCanalDisponible_ElMensajeQuedaPendienteYNoSePierde()
    {
        // Arrange
        _e.Canal.Disponible = false;
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        ResultadoPasadaCola r = await _e.Cola.ProcesarAsync();

        // Assert
        r.Enviados.Should().Be(0);
        (await EstadoDeAsync(m.Id)).Should().Be(EstadoMensajeEmergencia.Pendiente);
        _e.Canal.Enviados.Should().BeEmpty();
    }

    [Fact]
    public async Task CuandoApareceUnCanal_UnaSolaPasadaEnviaYLaConfirmacionDelCanalLoPasaAEntregado()
    {
        // Arrange
        _e.Canal.Disponible = false;
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        await _e.Cola.ProcesarAsync();
        _e.Canal.Disponible = true;

        // Act
        ResultadoPasadaCola enviar = await _e.Cola.ProcesarAsync();
        EstadoMensajeEmergencia trasEnviar = await EstadoDeAsync(m.Id);
        ResultadoPasadaCola sinConfirmar = await _e.Cola.ProcesarAsync();
        EstadoMensajeEmergencia sigueEnviando = await EstadoDeAsync(m.Id);
        _e.Canal.MarcarTodo(EstadoEntregaCanal.Entregado);
        ResultadoPasadaCola confirmar = await _e.Cola.ProcesarAsync();

        // Assert
        enviar.Enviados.Should().Be(1);
        trasEnviar.Should().Be(EstadoMensajeEmergencia.Enviando, "aceptado no es entregado");
        sinConfirmar.Entregados.Should().Be(0);
        sigueEnviando.Should().Be(EstadoMensajeEmergencia.Enviando);
        confirmar.Entregados.Should().Be(1);
        MensajeEmergencia final = (await _e.Repositorio.ObtenerMensajeAsync(m.Id))!;
        final.Estado.Should().Be(EstadoMensajeEmergencia.Entregado);
        final.ConfirmadoPorOperador.Should().BeFalse();
    }

    [Fact]
    public async Task UnMensajeEntregadoOEnviando_NoSeVuelveAEnviarPorElMismoCanal()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        await _e.Cola.ProcesarAsync();
        _e.Canal.MarcarTodo(EstadoEntregaCanal.Entregado);
        await _e.Cola.ProcesarAsync();

        // Act
        await _e.Cola.ProcesarAsync();
        await _e.Cola.ProcesarAsync();

        // Assert
        _e.Canal.Enviados.Count(id => id == m.Id).Should().Be(1, "un identificador, un envio");
    }

    [Fact]
    public async Task Fallo_DejaElMensajePendienteYReintentaConEsperaCreciente()
    {
        // Arrange
        _e.Canal.Falla = true;
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        await _e.Cola.ProcesarAsync();
        IReadOnlyList<EntregaMensaje> tras1 = await _e.Repositorio.ListarEntregasAsync(m.Id);
        await _e.Cola.ProcesarAsync();
        IReadOnlyList<EntregaMensaje> sinEspera = await _e.Repositorio.ListarEntregasAsync(m.Id);
        _e.Reloj.Avanzar(TimeSpan.FromSeconds(6));
        await _e.Cola.ProcesarAsync();
        IReadOnlyList<EntregaMensaje> tras2 = await _e.Repositorio.ListarEntregasAsync(m.Id);
        _e.Reloj.Avanzar(TimeSpan.FromSeconds(6));
        await _e.Cola.ProcesarAsync();
        IReadOnlyList<EntregaMensaje> sinEspera2 = await _e.Repositorio.ListarEntregasAsync(m.Id);
        _e.Reloj.Avanzar(TimeSpan.FromSeconds(5));
        await _e.Cola.ProcesarAsync();
        IReadOnlyList<EntregaMensaje> tras3 = await _e.Repositorio.ListarEntregasAsync(m.Id);

        // Assert
        tras1.Should().ContainSingle(x => x.Estado == EntregaMensaje.EstadoFallo && x.Intentos == 1);
        sinEspera.Count.Should().Be(1, "no reintenta antes de la espera (5 s)");
        tras2.Count(x => x.Estado == EntregaMensaje.EstadoFallo).Should().Be(2);
        sinEspera2.Count(x => x.Estado == EntregaMensaje.EstadoFallo).Should().Be(2, "la segunda espera es de 10 s");
        tras3.Count(x => x.Estado == EntregaMensaje.EstadoFallo).Should().Be(3);
        (await EstadoDeAsync(m.Id)).Should().Be(EstadoMensajeEmergencia.Pendiente);
    }

    [Fact]
    public async Task CincoFallosSeguidos_PausanElCanalYAvisan_YReanudarLoDevuelveAlServicio()
    {
        // Arrange
        _e.Canal.Falla = true;
        List<AvisoCola> avisos = [];
        _e.Cola.Aviso += avisos.Add;
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        for (int i = 0; i < 5; i++)
        {
            await _e.Cola.ProcesarAsync();
            _e.Reloj.Avanzar(TimeSpan.FromSeconds(400));
        }

        IReadOnlyList<EstadoCanalCola> pausado = await _e.Cola.EstadoCanalesAsync();
        _e.Canal.Falla = false;
        await _e.Cola.ProcesarAsync();
        int enviadosMientrasPausado = _e.Canal.Enviados.Count;
        _e.Cola.ReanudarCanal("winlink");
        await _e.Cola.ProcesarAsync();

        // Assert
        avisos.Should().Contain(a => a.Tipo == "canal" && a.Codigo == "canal_pausado" && a.Canal == "winlink");
        pausado.Single().Pausado.Should().BeTrue();
        pausado.Single().Causa.Should().Be("canal_pausado");
        enviadosMientrasPausado.Should().Be(0);
        _e.Canal.Enviados.Should().ContainSingle(id => id == m.Id);
    }

    [Fact]
    public async Task AgotarElMaximoDeReintentos_PasaAFallidoYReintentarLoDevuelveALaCola()
    {
        // Arrange
        ConfiguracionEmergencias config = _e.Configuracion.Copiar();
        config.MaximoReintentos = 3;
        config.FallosParaPausar = 50;
        config.CanalesActivos["winlink"] = true;
        _e.Configuracion.Guardar(config);
        _e.Canal.Falla = true;
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        for (int i = 0; i < 3; i++)
        {
            await _e.Cola.ProcesarAsync();
            _e.Reloj.Avanzar(TimeSpan.FromSeconds(400));
        }

        EstadoMensajeEmergencia trasTope = await EstadoDeAsync(m.Id);
        _e.Canal.Falla = false;
        await _e.Cola.ReintentarAsync(m.Id);
        await _e.Cola.ProcesarAsync();

        // Assert
        trasTope.Should().Be(EstadoMensajeEmergencia.Fallido);
        (await EstadoDeAsync(m.Id)).Should().Be(EstadoMensajeEmergencia.Enviando);
    }

    [Fact]
    public async Task UnMensajeCancelado_NoSeEnvia()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        await _e.Mensajes.CancelarAsync(m.Id);

        // Act
        await _e.Cola.ProcesarAsync();

        // Assert
        _e.Canal.Enviados.Should().BeEmpty();
        (await EstadoDeAsync(m.Id)).Should().Be(EstadoMensajeEmergencia.Cancelado);
    }

    [Fact]
    public async Task UnCanalDesactivadoEnLosAjustes_NoSeUsa()
    {
        // Arrange
        _e.Configuracion.Actual.CanalesActivos["winlink"] = false;
        await _e.CrearPendienteAsync();

        // Act
        ResultadoPasadaCola r = await _e.Cola.ProcesarAsync();

        // Assert
        r.Enviados.Should().Be(0);
        _e.Canal.Enviados.Should().BeEmpty();
    }

    [Fact]
    public async Task EntregaFallidaInformadaPorElCanal_VuelveAPendienteParaReintentar()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        await _e.Cola.ProcesarAsync();
        _e.Canal.MarcarTodo(EstadoEntregaCanal.Fallido);

        // Act
        ResultadoPasadaCola r = await _e.Cola.ProcesarAsync();

        // Assert
        r.Fallos.Should().Be(1);
        (await EstadoDeAsync(m.Id)).Should().Be(EstadoMensajeEmergencia.Pendiente);
    }

    [Fact]
    public async Task MensajeDeEjercicio_PorUnCanalReal_NoSaleSinConfirmacionExpresa()
    {
        // Arrange
        ConfiguracionEmergencias config = _e.Configuracion.Copiar();
        config.ModoEjercicioActivo = true;
        config.CanalesActivos["winlink"] = true;
        _e.Configuracion.Guardar(config);
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        await _e.Cola.ProcesarAsync();
        int antes = _e.Canal.Enviados.Count;
        await _e.Cola.ConfirmarEnvioRealDeEjercicioAsync(m.Id, "winlink");
        await _e.Cola.ProcesarAsync();

        // Assert
        m.Ejercicio.Should().BeTrue();
        antes.Should().Be(0);
        _e.Canal.Enviados.Should().ContainSingle();
    }

    [Fact]
    public async Task ConfirmarEnvioRealDeEjercicio_ConUnMensajeReal_SeRechaza()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        Func<Task> confirmar = () => _e.Cola.ConfirmarEnvioRealDeEjercicioAsync(m.Id, "winlink");

        // Assert
        (await confirmar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("confirmacion_innecesaria");
    }

    [Fact]
    public async Task CanalesManuales_NuncaSeUsanSolos_YLaEntregaLaConfirmaElOperador()
    {
        // Arrange
        using EntornoEmergencias e = new(canales: [new CanalPaqueteFichero(), new CanalImpresion(), new CanalLecturaVoz()]);
        MensajeEmergencia m = await e.CrearPendienteAsync();
        e.Configuracion.Actual.OrdenCanalesAutomaticos.Add("fichero");

        // Act
        ResultadoPasadaCola pasada = await e.Cola.ProcesarAsync();
        SalidaManual salida = await e.Cola.PrepararSalidaManualAsync(m.Id, "fichero", "es");
        EstadoMensajeEmergencia trasPreparar = (await e.Repositorio.ObtenerMensajeAsync(m.Id))!.Estado;
        await e.Cola.ConfirmarManualAsync(m.Id, "fichero");
        MensajeEmergencia final = (await e.Repositorio.ObtenerMensajeAsync(m.Id))!;

        // Assert
        pasada.Enviados.Should().Be(0);
        salida.TipoContenido.Should().Be("application/json");
        salida.NombreFichero.Should().EndWith(".json");
        trasPreparar.Should().Be(EstadoMensajeEmergencia.Pendiente, "preparar la salida no es entregar");
        final.Estado.Should().Be(EstadoMensajeEmergencia.Entregado);
        final.ConfirmadoPorOperador.Should().BeTrue();
        (await e.Repositorio.ListarEntregasAsync(m.Id)).Should().Contain(x => x.Estado == EntregaMensaje.EstadoPreparada).And.Contain(x => x.Estado == EntregaMensaje.EstadoConfirmada);
    }

    [Fact]
    public async Task ConfirmarManual_ConUnCanalAutomatico_SeRechaza()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        Func<Task> confirmar = () => _e.Cola.ConfirmarManualAsync(m.Id, "winlink");

        // Assert
        (await confirmar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("canal_no_manual");
    }

    [Fact]
    public async Task SalidasManuales_FicheroImpresionYVoz_ProducenFormatosAbiertosConLaMarcaDeEjercicio()
    {
        // Arrange
        using EntornoEmergencias e = new(canales: [new CanalPaqueteFichero(), new CanalImpresion(), new CanalLecturaVoz()]);
        ConfiguracionEmergencias config = e.Configuracion.Copiar();
        config.ModoEjercicioActivo = true;
        e.Configuracion.Guardar(config);
        MensajeEmergencia m = await e.CrearPendienteAsync("<script>alert(1)</script>");

        // Act
        SalidaManual fichero = await e.Cola.PrepararSalidaManualAsync(m.Id, "fichero", "es");
        SalidaManual impresion = await e.Cola.PrepararSalidaManualAsync(m.Id, "impresion", "es");
        SalidaManual voz = await e.Cola.PrepararSalidaManualAsync(m.Id, "voz", "es");
        string html = System.Text.Encoding.UTF8.GetString(impresion.Contenido);
        string textoVoz = System.Text.Encoding.UTF8.GetString(voz.Contenido);

        // Assert
        System.Text.Encoding.UTF8.GetString(fichero.Contenido).Should().Contain("\"ejercicio\": true").And.Contain("ra-emergencias");
        html.Should().Contain("EJERCICIO - NO ES UNA EMERGENCIA REAL").And.NotContain("<script>alert").And.Contain("&lt;script&gt;");
        impresion.TipoContenido.Should().Be("text/html");
        textoVoz.Should().Contain("EJERCICIO").And.Contain("palabras").And.Contain("UTC");
    }

    [Fact]
    public async Task EstadoCanales_LosManualesSiempreDisponiblesYLosAutomaticosConSuCausa()
    {
        // Arrange
        _e.Canal.Disponible = false;

        // Act
        IReadOnlyList<EstadoCanalCola> estados = await _e.Cola.EstadoCanalesAsync();

        // Assert
        EstadoCanalCola winlink = estados.Single(c => c.Id == "winlink");
        winlink.Disponible.Should().BeFalse();
        winlink.Causa.Should().Be("sin_pasarela");
        winlink.Accion.Should().Be("configurar");
    }

    [Fact]
    public async Task CanalConExcepcion_NoRompeLaPasadaYElMensajeSigueDisponible()
    {
        // Arrange
        Moq.Mock<ICanalDeEnvio> roto = new();
        roto.SetupGet(c => c.Id).Returns("winlink");
        roto.SetupGet(c => c.Tipo).Returns(TipoCanalEnvio.Automatico);
        roto.SetupGet(c => c.EsReal).Returns(true);
        roto.Setup(c => c.ConsultarDisponibilidadAsync(Moq.It.IsAny<CancellationToken>())).ReturnsAsync(new DisponibilidadCanal(true));
        roto.Setup(c => c.EnviarAsync(Moq.It.IsAny<SolicitudEnvioCanal>(), Moq.It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        using EntornoEmergencias e = new(canales: [roto.Object]);
        e.Configuracion.Actual.CanalesActivos["winlink"] = true;
        MensajeEmergencia m = await e.CrearPendienteAsync();

        // Act
        ResultadoPasadaCola r = await e.Cola.ProcesarAsync();

        // Assert
        r.Fallos.Should().Be(1);
        (await e.Repositorio.ObtenerMensajeAsync(m.Id))!.Estado.Should().Be(EstadoMensajeEmergencia.Pendiente);
        (await e.Repositorio.ListarEntregasAsync(m.Id)).Single().Motivo.Should().Be("excepcion_canal");
    }
}
