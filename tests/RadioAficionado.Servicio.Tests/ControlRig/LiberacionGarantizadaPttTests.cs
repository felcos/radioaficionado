using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Regresiones de la auditoria 2026-11-26 (CR-1, H-1, H-2): la orden de soltar el PTT nunca se pierde. Ningun hardware real:
/// radio simulado.
/// </summary>
public sealed class LiberacionGarantizadaPttTests
{
    /// <summary>Radio simulado: activar espera a que se cancele (orden en vuelo) y soltar falla mientras <see cref="FallaSoltar"/>.</summary>
    private sealed class RadioEnVuelo
    {
        public bool FallaSoltar;
        public bool ActivarEnVuelo = true;
        public int OrdenesSoltar;
        public int OrdenesActivar;
        public Mock<IControlRig> Mock { get; } = new();

        public RadioEnVuelo()
        {
            Mock.Setup(r => r.EstaConectado).Returns(true);
            Mock.Setup(r => r.CambiarPttAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .Returns(async (bool activar, CancellationToken ct) =>
                {
                    if (activar)
                    {
                        Interlocked.Increment(ref OrdenesActivar);
                        if (ActivarEnVuelo)
                        {
                            await Task.Delay(Timeout.Infinite, ct);
                        }

                        return;
                    }

                    Interlocked.Increment(ref OrdenesSoltar);
                    if (FallaSoltar)
                    {
                        throw new IOException("el radio no responde");
                    }
                });
        }
    }

    private static CoordinadorPtt Crear(TiempoFalsoPtt reloj, IControlRig radio)
    {
        CoordinadorPtt coordinador = new(reloj);
        coordinador.Vincular(radio);
        return coordinador;
    }

    // ------------------------------------------------------------------ CR-1

    [Fact]
    public async Task ActivarAsync_ElLlamanteCancelaConLaOrdenEnVuelo_EnviaLaLiberacionSinElTokenDelLlamante()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        RadioEnVuelo radio = new();
        using CoordinadorPtt coordinador = Crear(reloj, radio.Mock.Object);
        using CancellationTokenSource llamante = new();

        // Act
        Task<RespuestaPtt> tarea = coordinador.ActivarAsync("web:a", false, llamante.Token);
        await Task.Delay(50);
        llamante.Cancel();
        Func<Task> accion = () => tarea;

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
        radio.OrdenesSoltar.Should().BeGreaterThan(0);
        coordinador.Titular.Should().BeNull();
        coordinador.LiberacionPendiente.Should().BeFalse();
    }

    [Fact]
    public async Task ActivarAsync_CancelaEnVueloYLaLiberacionFalla_FijaTitularYElVigilanteLaReintenta()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        RadioEnVuelo radio = new() { FallaSoltar = true };
        using CoordinadorPtt coordinador = Crear(reloj, radio.Mock.Object);
        using CancellationTokenSource llamante = new();
        Task<RespuestaPtt> tarea = coordinador.ActivarAsync("web:a", false, llamante.Token);
        await Task.Delay(50);
        llamante.Cancel();
        try
        {
            await tarea;
        }
        catch (OperationCanceledException)
        {
            // Esperado: el llamante cancelo.
        }

        coordinador.Titular.Should().Be("web:a");
        coordinador.LiberacionPendiente.Should().BeTrue();

        // Act: el radio vuelve a responder y pasa un tick del vigilante.
        radio.FallaSoltar = false;
        bool liberado = await coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeTrue();
        coordinador.Titular.Should().BeNull();
        coordinador.LiberacionPendiente.Should().BeFalse();
    }

    [Fact]
    public async Task ActivarAsync_CancelaEnVueloYLaLiberacionFalla_ElLimiteDe180sTambienVigila()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        RadioEnVuelo radio = new() { FallaSoltar = true };
        using CoordinadorPtt coordinador = Crear(reloj, radio.Mock.Object);
        using CancellationTokenSource llamante = new();
        Task<RespuestaPtt> tarea = coordinador.ActivarAsync("web:a", false, llamante.Token);
        await Task.Delay(50);
        llamante.Cancel();
        try
        {
            await tarea;
        }
        catch (OperationCanceledException)
        {
            // Esperado.
        }

        // Act: sigue fallando pasados 181 s y despues se recupera.
        reloj.Avanzar(TimeSpan.FromSeconds(181));
        bool primero = await coordinador.VigilarAsync();
        radio.FallaSoltar = false;
        bool segundo = await coordinador.VigilarAsync();

        // Assert
        primero.Should().BeFalse();
        segundo.Should().BeTrue();
        coordinador.Transmitiendo.Should().BeFalse();
    }

    // ------------------------------------------------------------------ H-1

    [Fact]
    public async Task LiberarAsync_LaOrdenFalla_ConservaElTitularYQuedaPendiente()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        RadioEnVuelo radio = new() { ActivarEnVuelo = false };
        using CoordinadorPtt coordinador = Crear(reloj, radio.Mock.Object);
        await coordinador.ActivarAsync("web:a");
        radio.FallaSoltar = true;

        // Act
        RespuestaPtt respuesta = await coordinador.LiberarAsync("web:a");

        // Assert
        respuesta.Resultado.Should().Be(ResultadoPtt.Error);
        coordinador.Titular.Should().Be("web:a");
        coordinador.LiberacionPendiente.Should().BeTrue();
    }

    [Fact]
    public async Task ActivarAsync_ConLiberacionPendienteSinConfirmar_NoConcedeUnPttNuevo()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        RadioEnVuelo radio = new() { ActivarEnVuelo = false };
        using CoordinadorPtt coordinador = Crear(reloj, radio.Mock.Object);
        await coordinador.ActivarAsync("web:a");
        radio.FallaSoltar = true;
        await coordinador.LiberarAsync("web:a");
        int activaciones = radio.OrdenesActivar;

        // Act
        RespuestaPtt otro = await coordinador.ActivarAsync("movil:b");

        // Assert
        otro.Resultado.Should().Be(ResultadoPtt.Error);
        radio.OrdenesActivar.Should().Be(activaciones);
    }

    [Fact]
    public async Task Vigilar_LaLiberacionFallaDosVecesYLuegoAcepta_SeConfirmaYSeAvisa()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        RadioEnVuelo radio = new() { ActivarEnVuelo = false };
        using CoordinadorPtt coordinador = Crear(reloj, radio.Mock.Object);
        List<LiberacionPtt> liberaciones = new();
        coordinador.PttLiberado += (_, l) => liberaciones.Add(l);
        await coordinador.ActivarAsync("web:a");
        radio.FallaSoltar = true;
        await coordinador.LiberarAsync("web:a");
        liberaciones.Should().BeEmpty();

        // Act
        radio.FallaSoltar = false;
        bool liberado = await coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeTrue();
        coordinador.Titular.Should().BeNull();
        liberaciones.Should().ContainSingle(l => l.Motivo == MotivoLiberacionPtt.Solicitada);
    }

    [Fact]
    public async Task ActivarAsync_TrasConfirmarseLaLiberacionPendiente_ConcedeElNuevoPtt()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        RadioEnVuelo radio = new() { ActivarEnVuelo = false };
        using CoordinadorPtt coordinador = Crear(reloj, radio.Mock.Object);
        await coordinador.ActivarAsync("web:a");
        radio.FallaSoltar = true;
        await coordinador.LiberarAsync("web:a");
        radio.FallaSoltar = false;

        // Act
        RespuestaPtt otro = await coordinador.ActivarAsync("movil:b");

        // Assert
        otro.Resultado.Should().Be(ResultadoPtt.Hecho);
        coordinador.Titular.Should().Be("movil:b");
    }

    // ------------------------------------------------------------------ cierre del puerto (ServicioConexionRig)

    [Fact]
    public async Task CerrarConexion_LaLiberacionFallaAlPrincipio_ReintentaAntesDeCerrarElPuerto()
    {
        // Arrange
        TiempoFalsoPtt reloj = new();
        using CoordinadorPtt coordinador = new(reloj);
        await using EntornoConexionRig entorno = new(coordinador);
        entorno.Servicio.PausaReintentoLiberacionAlCerrar = TimeSpan.Zero;
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        ControlRigFalso radio = entorno.Fabrica.Creados[0].Control;
        RespuestaPtt activado = await coordinador.ActivarAsync("interno");
        activado.Exito.Should().BeTrue();

        // Los dos primeros intentos de soltar fallan (primera LiberarAsync); el tercero acepta.
        int soltar = 0;
        radio.Fallos["PTTOFF"] = new IOException("sin respuesta");
        radio.Registro = llamada =>
        {
            if (llamada == "PTT 0" && Interlocked.Increment(ref soltar) >= 3)
            {
                radio.Fallos.Remove("PTTOFF");
            }
        };

        // Act
        await entorno.Servicio.DesconectarAsync();

        // Assert
        radio.Llamadas.Count(l => l == "PTT 0").Should().BeGreaterThanOrEqualTo(3);
        radio.Estado.Transmitiendo.Should().BeFalse();
        radio.Liberado.Should().BeTrue();
    }

    // ------------------------------------------------------------------ H-2

    private static ServicioOperacionDigital CrearServicioDigital()
    {
        Mock<IAudioPipeline> audio = new();
        Mock<IServicioWaterfall> waterfall = new();
        ServicioEstadoOperacion estado = new(audio.Object, waterfall.Object, NullLogger<ServicioEstadoOperacion>.Instance);
        return new ServicioOperacionDigital(estado, NullLogger<ServicioOperacionDigital>.Instance);
    }

    [Fact]
    public async Task EjecutarTransmision_ElAudioLanza_SueltaElPttEnElFinally()
    {
        // Arrange
        ServicioOperacionDigital servicio = CrearServicioDigital();
        ControlRigFalso radio = new() { Conectado = true };
        using CancellationTokenSource corte = new();

        // Act
        Func<Task> accion = () => servicio.EjecutarTransmisionConPttAsync(
            radio, _ => throw new IOException("dispositivo de audio perdido"), corte, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<IOException>();
        radio.Llamadas.Should().Equal("PTT 1", "PTT 0");
        radio.Estado.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task EjecutarTransmision_ElTokenDelLlamanteEstaCancelado_SueltaIgualElPtt()
    {
        // Arrange
        ServicioOperacionDigital servicio = CrearServicioDigital();
        ControlRigFalso radio = new() { Conectado = true, RetardoPttMs = 0 };
        using CancellationTokenSource corte = new();
        using CancellationTokenSource llamante = new();
        llamante.Cancel();
        radio.Fallos["PTT"] = new OperationCanceledException(llamante.Token);

        // Act
        Func<Task> accion = () => servicio.EjecutarTransmisionConPttAsync(radio, _ => Task.CompletedTask, corte, llamante.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
        radio.Llamadas.Should().Contain("PTT 0");
        radio.Estado.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task DetenerTxAsync_ConAudioEnCurso_CortaElAudioYSueltaElPtt()
    {
        // Arrange
        ServicioOperacionDigital servicio = CrearServicioDigital();
        ControlRigFalso radio = new() { Conectado = true };
        using CancellationTokenSource corte = new();
        bool audioCortado = false;
        Task transmision = servicio.EjecutarTransmisionConPttAsync(
            radio,
            async token =>
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                catch (OperationCanceledException)
                {
                    audioCortado = true;
                    throw;
                }
            },
            corte,
            CancellationToken.None);
        await Task.Delay(50);

        // Act
        await servicio.DetenerTxAsync();
        Func<Task> accion = () => transmision;

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
        audioCortado.Should().BeTrue();
        radio.Llamadas.Last().Should().Be("PTT 0");
        radio.Estado.Transmitiendo.Should().BeFalse();
    }
}
