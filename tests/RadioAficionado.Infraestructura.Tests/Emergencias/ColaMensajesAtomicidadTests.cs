using System.Reflection;
using FluentAssertions;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Repositorio que reenvia al real y hace fallar N veces el metodo indicado (simula base de datos bloqueada).</summary>
public class RepositorioQueFalla : DispatchProxy
{
    /// <summary>Repositorio real.</summary>
    public IRepositorioEmergencias Destino { get; set; } = null!;

    /// <summary>Fallos pendientes por nombre de metodo.</summary>
    public Dictionary<string, int> Fallos { get; } = new();

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (Fallos.TryGetValue(targetMethod!.Name, out int pendientes) && pendientes > 0)
        {
            Fallos[targetMethod.Name] = pendientes - 1;
            throw new IOException("Base de datos bloqueada (simulado).");
        }

        try
        {
            return targetMethod.Invoke(Destino, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }
}

/// <summary>Regresiones de la revision de codigo 2026-11-26 (H-4): un mensaje aceptado por un canal real nunca se reenvia por un fallo de escritura.</summary>
[Trait("Category", "Integration")]
public sealed class ColaMensajesAtomicidadTests : IDisposable
{
    private readonly EntornoEmergencias _e = new();

    public void Dispose() => _e.Dispose();

    private (ColaMensajes Cola, RepositorioQueFalla Proxy) CrearColaConProxy()
    {
        IRepositorioEmergencias proxy = DispatchProxy.Create<IRepositorioEmergencias, RepositorioQueFalla>();
        RepositorioQueFalla control = (RepositorioQueFalla)proxy;
        control.Destino = _e.Repositorio;
        return (new ColaMensajes(proxy, _e.Formularios, [_e.Canal], _e.Configuracion, _e.Reloj), control);
    }

    private async Task<MensajeEmergencia> LeerAsync(Guid id) => (await _e.Repositorio.ObtenerMensajeAsync(id))!;

    [Fact]
    public async Task ActualizarMensajeFallaTrasAceptar_ElMensajeNoSeReenviaYSeCompletaElRegistro()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        (ColaMensajes cola, RepositorioQueFalla proxy) = CrearColaConProxy();
        proxy.Fallos[nameof(IRepositorioEmergencias.ActualizarMensajeAsync)] = 3;

        // Act
        ResultadoPasadaCola primera = await cola.ProcesarAsync();
        MensajeEmergencia trasFallo = await LeerAsync(m.Id);
        await cola.ProcesarAsync();
        await cola.ProcesarAsync();

        // Assert
        primera.Enviados.Should().Be(1);
        trasFallo.Estado.Should().Be(EstadoMensajeEmergencia.Pendiente, "la escritura fallo, pero el canal ya lo tiene");
        _e.Canal.Enviados.Should().ContainSingle("no debe reenviarse un mensaje que el canal ya acepto");
        (await LeerAsync(m.Id)).Estado.Should().Be(EstadoMensajeEmergencia.Enviando);
    }

    [Fact]
    public async Task RegistrarEntregaFallaTrasAceptar_ElMensajeNoSeReenviaYTerminaConSuEntregaAceptada()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        (ColaMensajes cola, RepositorioQueFalla proxy) = CrearColaConProxy();
        proxy.Fallos[nameof(IRepositorioEmergencias.RegistrarEntregaAsync)] = 3;

        // Act
        await cola.ProcesarAsync();
        await cola.ProcesarAsync();
        await cola.ProcesarAsync();

        // Assert
        _e.Canal.Enviados.Should().ContainSingle();
        (await LeerAsync(m.Id)).Estado.Should().Be(EstadoMensajeEmergencia.Enviando);
        (await _e.Repositorio.ListarEntregasAsync(m.Id)).Count(x => x.Estado == EntregaMensaje.EstadoAceptada).Should().Be(1);
    }

    [Fact]
    public async Task TrasUnReinicio_ConLaEntregaAceptadaYElMensajePendiente_SeRepararSinReenviar()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        (ColaMensajes cola1, RepositorioQueFalla proxy) = CrearColaConProxy();
        proxy.Fallos[nameof(IRepositorioEmergencias.ActualizarMensajeAsync)] = 3;
        await cola1.ProcesarAsync();
        ColaMensajes colaNueva = new(_e.Repositorio, _e.Formularios, [_e.Canal], _e.Configuracion, _e.Reloj);

        // Act
        await colaNueva.ProcesarAsync();
        await colaNueva.ProcesarAsync();

        // Assert
        _e.Canal.Enviados.Should().ContainSingle("la cola nueva no tiene memoria, pero la entrega Aceptada esta en la base de datos");
        (await LeerAsync(m.Id)).Estado.Should().Be(EstadoMensajeEmergencia.Enviando);
    }

    [Fact]
    public async Task MensajeEnviandoSinEntregaAceptada_NoVuelveAPendienteYPasaAFallidoParaElOperador()
    {
        // Arrange
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        MensajeEmergencia enCurso = await LeerAsync(m.Id);
        enCurso.Estado = EstadoMensajeEmergencia.Enviando;
        await _e.Repositorio.ActualizarMensajeAsync(enCurso, false);

        // Act
        ResultadoPasadaCola r = await _e.Cola.ProcesarAsync();
        await _e.Cola.ProcesarAsync();

        // Assert
        r.Fallos.Should().Be(1);
        (await LeerAsync(m.Id)).Estado.Should().Be(EstadoMensajeEmergencia.Fallido);
        _e.Canal.Enviados.Should().BeEmpty("referencia_perdida no debe provocar un reenvio automatico");
    }
}
