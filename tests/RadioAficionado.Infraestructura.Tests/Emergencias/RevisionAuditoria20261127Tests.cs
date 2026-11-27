using FluentAssertions;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Canal que se queda esperando dentro del envio hasta que la prueba lo libera (simula un envio por red lento).</summary>
public sealed class CanalBloqueante : ICanalDeEnvio
{
    private readonly TaskCompletionSource _liberar = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _enEnvio = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    public string Id => "bloqueante";

    /// <inheritdoc />
    public TipoCanalEnvio Tipo => TipoCanalEnvio.Automatico;

    /// <inheritdoc />
    public bool EsReal => true;

    /// <summary>Se completa cuando el canal ya esta dentro del envio.</summary>
    public Task EnEnvio => _enEnvio.Task;

    /// <summary>Deja terminar el envio.</summary>
    public void Liberar() => _liberar.TrySetResult();

    /// <inheritdoc />
    public Task<DisponibilidadCanal> ConsultarDisponibilidadAsync(CancellationToken ct = default) => Task.FromResult(new DisponibilidadCanal(true));

    /// <inheritdoc />
    public async Task<ResultadoEnvioCanal> EnviarAsync(SolicitudEnvioCanal solicitud, CancellationToken ct = default)
    {
        _enEnvio.TrySetResult();
        await _liberar.Task.ConfigureAwait(false);
        return new ResultadoEnvioCanal(ResultadoEnvio.Aceptado, Referencia: "bloqueante-1");
    }

    /// <inheritdoc />
    public Task<EstadoEntregaCanal> ConfirmarAsync(string referencia, CancellationToken ct = default) => Task.FromResult(EstadoEntregaCanal.EnCurso);
}

/// <summary>Regresion de la revision 2026-11-27: M7 (accion manual con tope de espera) y M8 (limite de PIN por origen sin vaciar la cuota global).</summary>
[Trait("Category", "Integration")]
public sealed class RevisionAuditoria20261127Tests : IDisposable
{
    private readonly EntornoEmergencias _e = new();

    public void Dispose() => _e.Dispose();

    [Fact]
    public async Task ReintentarAsync_ConLaPasadaEnCursoPorRed_FallaConColaOcupadaSinBloquearseEternamente()
    {
        // Arrange
        MensajeEmergencia pendiente = await _e.CrearPendienteAsync();
        CanalBloqueante canal = new();
        ColaMensajes cola = new(_e.Repositorio, _e.Formularios, [canal], _e.Configuracion, _e.Reloj)
        {
            EsperaMaximaAccionManual = TimeSpan.FromMilliseconds(150)
        };

        // La cola solo usa canales presentes en el orden automatico y activos en la configuracion.
        _e.Configuracion.Actual.OrdenCanalesAutomaticos = new List<string> { canal.Id };
        _e.Configuracion.Actual.CanalesActivos[canal.Id] = true;

        // Un mensaje de ejercicio no sale por un canal real hasta que el operador lo confirma de forma expresa.
        if (pendiente.Ejercicio)
        {
            await cola.ConfirmarEnvioRealDeEjercicioAsync(pendiente.Id, canal.Id);
        }

        Task<ResultadoPasadaCola> pasada = cola.ProcesarAsync();

        // Si la pasada termina sin llegar al canal, el test falla con el resumen en vez de quedarse esperando para siempre.
        Task primero = await Task.WhenAny(canal.EnEnvio, pasada).WaitAsync(TimeSpan.FromSeconds(15));
        if (primero == pasada)
        {
            ResultadoPasadaCola resumen = await pasada;
            throw new InvalidOperationException("La pasada termino sin enviar por el canal bloqueante: " + resumen);
        }

        // Act
        Func<Task> accion = () => cola.ReintentarAsync(Guid.NewGuid());
        ErrorEmergenciasException error = (await accion.Should().ThrowAsync<ErrorEmergenciasException>()).Which;
        canal.Liberar();
        await pasada;

        // Assert
        error.Codigo.Should().Be("cola_ocupada");
    }

    private GestorPinDispositivos Gestor() => new(_e.Repositorio, _e.Configuracion, _e.Reloj, iteraciones: 2000);

    [Fact]
    public async Task Pin_UnSoloOrigenQueInsiste_SeBloqueaPorOrigenSinGastarLaCuotaGlobal()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        (_, string pin) = await gestor.CrearAsync("Tablet");
        ResultadoAccesoPin ultimo = new(EstadoAccesoPin.Invalido, null, 0);

        // Act: mas intentos que el tope por origen (y que el global) desde la misma IP.
        for (int i = 0; i < GestorPinDispositivos.IntentosGlobalesPorMinuto + 10; i++)
        {
            ultimo = await gestor.ValidarAsync("999999", "10.9.9.9");
        }

        ResultadoAccesoPin legitimo = await gestor.ValidarAsync(pin, "10.0.2.1");

        // Assert
        ultimo.Estado.Should().Be(EstadoAccesoPin.Bloqueado);
        legitimo.Estado.Should().Be(EstadoAccesoPin.Correcto, "un solo atacante ya no agota la cuota de todos los dispositivos");
    }

    [Fact]
    public async Task Pin_TopeDeIntentosPorOrigen_EsMenorQueElGlobal()
    {
        // Assert
        await Task.CompletedTask;
        GestorPinDispositivos.IntentosPorOrigenPorMinuto.Should().BeLessThan(GestorPinDispositivos.IntentosGlobalesPorMinuto);
    }

    [Fact]
    public async Task Token_MismaSubred_ConservaLaSesionAunqueCambieLaIp()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        (DispositivoAutorizado d, _) = await gestor.CrearAsync("Tablet");
        string token = await gestor.EmitirTokenAsync(d.Id, default, "192.168.1.50");

        // Act
        Guid? mismaSubred = await gestor.ValidarTokenAsync(token, default, "192.168.1.99");

        // Assert
        mismaSubred.Should().Be(d.Id);
    }

    [Theory]
    [InlineData("192.168.1.5", "192.168.1.200", true)]
    [InlineData("192.168.1.5", "192.168.2.5", false)]
    [InlineData("2001:db8:1:2::10", "2001:db8:1:2:aaaa::1", true)]
    [InlineData("2001:db8:1:2::10", "2001:db8:1:3::10", false)]
    [InlineData("192.168.1.5", "2001:db8::1", false)]
    [InlineData("::ffff:10.0.0.5", "10.0.0.77", true)]
    [InlineData("no-es-ip", "otra", false)]
    public void MismaSubred_Casos_DevuelveLoEsperado(string a, string b, bool esperado)
    {
        // Act
        bool resultado = GestorPinDispositivos.MismaSubred(a, b);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public async Task Pin_OrigenesDesconocidosAgotanSuCuota_PeroUnOrigenAutorizadoConservaLaReserva()
    {
        // Arrange: el dispositivo ya entro una vez desde 10.0.5.5 (origen autorizado).
        GestorPinDispositivos gestor = Gestor();
        (_, string pin) = await gestor.CrearAsync("Tablet");
        (await gestor.ValidarAsync(pin, "10.0.5.5")).Estado.Should().Be(EstadoAccesoPin.Correcto);
        _e.Reloj.Avanzar(TimeSpan.FromMinutes(2));

        // Act: un atacante distribuido gasta la cuota de los desconocidos.
        for (int i = 0; i < GestorPinDispositivos.IntentosGlobalesPorMinuto; i++)
        {
            await gestor.ValidarAsync("999999", "10.7.0." + i + "." + i);
        }

        ResultadoAccesoPin desconocido = await gestor.ValidarAsync(pin, "10.0.9.9");
        ResultadoAccesoPin autorizado = await gestor.ValidarAsync(pin, "10.0.5.5");

        // Assert
        desconocido.Estado.Should().Be(EstadoAccesoPin.Bloqueado);
        autorizado.Estado.Should().Be(EstadoAccesoPin.Correcto, "la cuota reservada permite entrar a un origen ya conocido");
    }

    [Fact]
    public async Task Pin_ReincidenciaDelMismoOrigen_DuplicaLaEsperaDelBloqueo()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        ResultadoAccesoPin primero = new(EstadoAccesoPin.Invalido, null, 0);
        for (int i = 0; i < 5; i++)
        {
            primero = await gestor.ValidarAsync("999999", "10.4.4.4");
        }

        _e.Reloj.Avanzar(TimeSpan.FromMinutes(6));
        ResultadoAccesoPin segundo = new(EstadoAccesoPin.Invalido, null, 0);
        for (int i = 0; i < 5; i++)
        {
            segundo = await gestor.ValidarAsync("999999", "10.4.4.4");
        }

        // Assert
        primero.Estado.Should().Be(EstadoAccesoPin.Bloqueado);
        segundo.Estado.Should().Be(EstadoAccesoPin.Bloqueado);
        segundo.EsperarSegundos.Should().BeGreaterThan(primero.EsperarSegundos, "el segundo bloqueo del mismo origen es mas largo");
    }
}
