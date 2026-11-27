using FluentAssertions;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Canal automatico de prueba cuyo envio espera a que la prueba lo libere o ejecuta una accion antes de contestar.</summary>
public sealed class CanalControlable : ICanalDeEnvio
{
    private readonly TaskCompletionSource _puerta = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _enEnvio = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Si es true, el envio espera a <see cref="Liberar"/>.</summary>
    public bool Bloquea { get; set; }

    /// <summary>Resultado del envio.</summary>
    public ResultadoEnvio Resultado { get; set; } = ResultadoEnvio.Aceptado;

    /// <summary>Accion que se ejecuta dentro del envio (antes de contestar).</summary>
    public Action? AlEnviar { get; set; }

    /// <summary>Estado que devuelve la confirmacion.</summary>
    public EstadoEntregaCanal EstadoConfirmacion { get; set; } = EstadoEntregaCanal.EnCurso;

    /// <summary>Se completa cuando el canal esta dentro de un envio.</summary>
    public Task EnEnvio => _enEnvio.Task;

    /// <inheritdoc />
    public string Id => "winlink";

    /// <inheritdoc />
    public TipoCanalEnvio Tipo => TipoCanalEnvio.Automatico;

    /// <inheritdoc />
    public bool EsReal => true;

    /// <summary>Libera un envio bloqueado.</summary>
    public void Liberar() => _puerta.TrySetResult();

    /// <inheritdoc />
    public Task<DisponibilidadCanal> ConsultarDisponibilidadAsync(CancellationToken ct = default) => Task.FromResult(new DisponibilidadCanal(true));

    /// <inheritdoc />
    public async Task<ResultadoEnvioCanal> EnviarAsync(SolicitudEnvioCanal solicitud, CancellationToken ct = default)
    {
        _enEnvio.TrySetResult();
        AlEnviar?.Invoke();
        if (Bloquea)
        {
            await _puerta.Task.ConfigureAwait(false);
        }

        return Resultado == ResultadoEnvio.Aceptado
            ? new ResultadoEnvioCanal(ResultadoEnvio.Aceptado, Referencia: "ref-" + solicitud.Mensaje.Id)
            : new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "fallo_canal");
    }

    /// <inheritdoc />
    public Task<EstadoEntregaCanal> ConfirmarAsync(string referencia, CancellationToken ct = default) => Task.FromResult(EstadoConfirmacion);
}

/// <summary>
/// Regresiones de la auditoria de codigo 2026-11-26 (M-8): carrera entre las acciones manuales y la pasada de la cola, y tiempo maximo
/// en el estado "enviando".
/// </summary>
[Trait("Category", "Integration")]
public sealed class ColaMensajesCarrerasTests
{
    [Fact]
    public async Task ConfirmarManual_MientrasUnaPasadaEnviaElMensaje_EsperaALaPasadaYNoLaPisaElEntregado()
    {
        // Arrange
        CanalControlable bloqueante = new() { Bloquea = true };
        using EntornoEmergencias e = new(canales: [bloqueante, new CanalPaqueteFichero()]);
        e.Configuracion.Actual.CanalesActivos["winlink"] = true;
        MensajeEmergencia m = await e.CrearPendienteAsync();
        Task<ResultadoPasadaCola> pasada = e.Cola.ProcesarAsync();
        await bloqueante.EnEnvio.WaitAsync(TimeSpan.FromSeconds(10));

        // Act
        Task confirmar = e.Cola.ConfirmarManualAsync(m.Id, "fichero");
        await Task.Delay(150);
        bool confirmoAntesDeTiempo = confirmar.IsCompleted;
        bloqueante.Liberar();
        await pasada;
        await confirmar;

        // Assert
        confirmoAntesDeTiempo.Should().BeFalse("la confirmacion manual espera a que acabe la pasada que ya cargo el mensaje");
        MensajeEmergencia final = (await e.Repositorio.ObtenerMensajeAsync(m.Id))!;
        final.Estado.Should().Be(EstadoMensajeEmergencia.Entregado, "la pasada no debe pisar el Entregado puesto a mano");
        final.ConfirmadoPorOperador.Should().BeTrue();
    }

    [Fact]
    public async Task Reintentar_MientrasUnaPasadaProcesa_EsperaALaPasada()
    {
        // Arrange
        CanalControlable bloqueante = new() { Bloquea = true };
        using EntornoEmergencias e = new(canales: [bloqueante]);
        e.Configuracion.Actual.CanalesActivos["winlink"] = true;
        MensajeEmergencia pendiente = await e.CrearPendienteAsync();
        MensajeEmergencia fallido = await e.CrearPendienteAsync();
        fallido.Estado = EstadoMensajeEmergencia.Fallido;
        await e.Repositorio.ActualizarMensajeAsync(fallido, false);
        Task<ResultadoPasadaCola> pasada = e.Cola.ProcesarAsync();
        await bloqueante.EnEnvio.WaitAsync(TimeSpan.FromSeconds(10));

        // Act
        Task reintento = e.Cola.ReintentarAsync(fallido.Id);
        await Task.Delay(150);
        bool reintentoAntesDeTiempo = reintento.IsCompleted;
        bloqueante.Liberar();
        await pasada;
        await reintento;

        // Assert
        reintentoAntesDeTiempo.Should().BeFalse();
        (await e.Repositorio.ObtenerMensajeAsync(fallido.Id))!.Estado.Should().Be(EstadoMensajeEmergencia.Pendiente);
        (await e.Repositorio.ObtenerMensajeAsync(pendiente.Id))!.Estado.Should().Be(EstadoMensajeEmergencia.Enviando);
    }

    [Fact]
    public async Task ReanudarCanal_DuranteUnaPasadaQueFalla_ElFalloAnteriorNoVuelveAPausarElCanal()
    {
        // Arrange
        CanalControlable canal = new() { Resultado = ResultadoEnvio.Fallo };
        using EntornoEmergencias e = new(canales: [canal]);
        e.Configuracion.Actual.CanalesActivos["winlink"] = true;
        e.Configuracion.Actual.FallosParaPausar = 1;
        canal.AlEnviar = () => e.Cola.ReanudarCanal("winlink");
        await e.CrearPendienteAsync();

        // Act
        ResultadoPasadaCola r = await e.Cola.ProcesarAsync();
        IReadOnlyList<EstadoCanalCola> estados = await e.Cola.EstadoCanalesAsync();

        // Assert
        r.Fallos.Should().Be(1);
        r.CanalesPausados.Should().BeEmpty("el operador reanudo el canal despues de empezar la pasada");
        estados.Single().Pausado.Should().BeFalse();
    }

    [Fact]
    public async Task Enviando_SinConfirmarPasadoElTiempoMaximo_PasaAFallidoConAvisoYSinReenviar()
    {
        // Arrange
        CanalControlable canal = new() { EstadoConfirmacion = EstadoEntregaCanal.EnCurso };
        using EntornoEmergencias e = new(canales: [canal]);
        e.Configuracion.Actual.CanalesActivos["winlink"] = true;
        e.Configuracion.Actual.TiempoMaximoEnviandoSegundos = 120;
        List<AvisoCola> avisos = [];
        e.Cola.Aviso += avisos.Add;
        MensajeEmergencia m = await e.CrearPendienteAsync();
        await e.Cola.ProcesarAsync();

        // Act
        e.Reloj.Avanzar(TimeSpan.FromSeconds(100));
        ResultadoPasadaCola antes = await e.Cola.ProcesarAsync();
        EstadoMensajeEmergencia estadoAntes = (await e.Repositorio.ObtenerMensajeAsync(m.Id))!.Estado;
        e.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        ResultadoPasadaCola despues = await e.Cola.ProcesarAsync();

        // Assert
        antes.Fallos.Should().Be(0);
        estadoAntes.Should().Be(EstadoMensajeEmergencia.Enviando);
        despues.Fallos.Should().Be(1);
        (await e.Repositorio.ObtenerMensajeAsync(m.Id))!.Estado.Should().Be(EstadoMensajeEmergencia.Fallido);
        (await e.Repositorio.ListarEntregasAsync(m.Id)).Should().Contain(x => x.Estado == EntregaMensaje.EstadoFallo && x.Motivo == "enviando_caducado");
        avisos.Should().Contain(a => a.Codigo == "fallido" && a.MensajeId == m.Id);
    }

    [Fact]
    public async Task Enviando_ElCanalLoConfirmaAntesDelTiempoMaximo_PasaAEntregadoNormalmente()
    {
        // Arrange
        CanalControlable canal = new() { EstadoConfirmacion = EstadoEntregaCanal.EnCurso };
        using EntornoEmergencias e = new(canales: [canal]);
        e.Configuracion.Actual.CanalesActivos["winlink"] = true;
        MensajeEmergencia m = await e.CrearPendienteAsync();
        await e.Cola.ProcesarAsync();
        e.Reloj.Avanzar(TimeSpan.FromMinutes(10));
        canal.EstadoConfirmacion = EstadoEntregaCanal.Entregado;

        // Act
        ResultadoPasadaCola r = await e.Cola.ProcesarAsync();

        // Assert
        r.Entregados.Should().Be(1);
        (await e.Repositorio.ObtenerMensajeAsync(m.Id))!.Estado.Should().Be(EstadoMensajeEmergencia.Entregado);
    }
}
