using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Tests.Rig.Dobles;

/// <summary>
/// Control de radio de prueba: anota las ordenes recibidas y permite inyectar fallos. No usa hardware ni red.
/// </summary>
public sealed class ControlRigFalso : IControlRig, IDiagnosticoCat
{
    private readonly object _candado = new();
    private readonly List<string> _llamadas = new();

    /// <summary>Si es true, <see cref="EstaConectado"/> devuelve true.</summary>
    public bool Conectado { get; set; }

    /// <summary>Estado que devuelve <see cref="ObtenerEstadoAsync"/> (se actualiza con las ordenes de frecuencia y PTT).</summary>
    public EstadoRig Estado { get; set; } = new()
    {
        Frecuencia = Frecuencia.DesdeHz(14_074_000),
        Modo = ModoOperacion.SSB,
        SubModo = SubModoOperacion.USB,
        VfoActivo = 'A'
    };

    /// <summary>Fallos a inyectar por nombre de orden ("PTT", "FREQ", "ESTADO", "CONECTAR", "SPLIT"...).</summary>
    public Dictionary<string, Exception> Fallos { get; } = new();

    /// <summary>Si es mayor que cero, <c>PTT</c> espera ese tiempo antes de terminar (para pruebas de limite).</summary>
    public int RetardoPttMs { get; set; }

    /// <summary>Si es mayor que cero, <c>ObtenerEstadoAsync</c> espera ese tiempo (respetando la cancelacion).</summary>
    public int RetardoEstadoMs { get; set; }

    /// <summary>Funcion a la que se avisa de cada orden (para comprobar el orden entre varios dobles).</summary>
    public Action<string>? Registro { get; set; }

    /// <summary>True una vez que se llamo a <see cref="DisposeAsync"/>.</summary>
    public bool Liberado { get; private set; }

    /// <summary>Ordenes recibidas, en orden.</summary>
    public IReadOnlyList<string> Llamadas
    {
        get
        {
            lock (_candado)
            {
                return _llamadas.ToList();
            }
        }
    }

    /// <inheritdoc />
    public bool EstaConectado => Conectado;

    /// <inheritdoc />
    public string? ModeloRadio { get; set; } = "Falso";

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado;

    /// <inheritdoc />
    public event EventHandler<IntercambioCat>? IntercambioRealizado;

    /// <summary>Dispara el evento de cambio de estado.</summary>
    /// <param name="estado">Estado a publicar.</param>
    public void EmitirEstado(EstadoRig estado) => EstadoCambiado?.Invoke(this, estado);

    /// <summary>Dispara un intercambio de diagnostico.</summary>
    /// <param name="orden">Orden.</param>
    /// <param name="respuesta">Respuesta.</param>
    public void EmitirIntercambio(string orden, string respuesta) =>
        IntercambioRealizado?.Invoke(this, new IntercambioCat(DateTimeOffset.UtcNow, "falso", orden, respuesta, false));

    private void Anotar(string llamada)
    {
        lock (_candado)
        {
            _llamadas.Add(llamada);
        }

        Registro?.Invoke(llamada);
    }

    private void Fallar(string clave)
    {
        if (Fallos.TryGetValue(clave, out Exception? excepcion))
        {
            throw excepcion;
        }
    }

    /// <inheritdoc />
    public Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default)
    {
        Anotar($"CONECTAR {host}:{puerto}");
        Fallar("CONECTAR");
        Conectado = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DesconectarAsync(CancellationToken ct = default)
    {
        Anotar("DESCONECTAR");
        Conectado = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        Anotar("ESTADO");
        Fallar("ESTADO");
        if (RetardoEstadoMs > 0)
        {
            await Task.Delay(RetardoEstadoMs, ct).ConfigureAwait(false);
        }

        return Estado;
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        Anotar($"FREQ {frecuencia.Hz}");
        Fallar("FREQ");
        Estado = ClonarEstado(frecuencia: frecuencia);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default)
    {
        Anotar($"MODO {modo}");
        Fallar("MODO");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default)
    {
        Anotar($"POTENCIA {vatios}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task CambiarPttAsync(bool activar, CancellationToken ct = default)
    {
        Anotar($"PTT {(activar ? 1 : 0)}");
        if (RetardoPttMs > 0)
        {
            await Task.Delay(RetardoPttMs, ct).ConfigureAwait(false);
        }

        Fallar(activar ? "PTT" : "PTTOFF");
        Estado = ClonarEstado(transmitiendo: activar);
    }

    /// <inheritdoc />
    public Task CambiarVfoAsync(char vfo, CancellationToken ct = default)
    {
        Anotar($"VFO {vfo}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ActivarSplitAsync(bool activar, CancellationToken ct = default)
    {
        Anotar($"SPLIT {(activar ? 1 : 0)}");
        Fallar("SPLIT");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        Anotar($"VFOB {frecuencia.Hz}");
        Fallar("VFOB");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default)
    {
        Anotar($"PTTDTR {(activar ? 1 : 0)}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default)
    {
        Anotar($"PTTRTS {(activar ? 1 : 0)}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Liberado = true;
        Conectado = false;
        Anotar("DISPOSE");
        return ValueTask.CompletedTask;
    }

    private EstadoRig ClonarEstado(Frecuencia? frecuencia = null, bool? transmitiendo = null)
    {
        return new EstadoRig
        {
            Frecuencia = frecuencia ?? Estado.Frecuencia,
            Modo = Estado.Modo,
            SubModo = Estado.SubModo,
            NivelSenal = Estado.NivelSenal,
            PotenciaVatios = Estado.PotenciaVatios,
            Transmitiendo = transmitiendo ?? Estado.Transmitiendo,
            AnchoDeBandaHz = Estado.AnchoDeBandaHz,
            VfoActivo = Estado.VfoActivo,
            SplitActivo = Estado.SplitActivo,
            FrecuenciaVfoB = Estado.FrecuenciaVfoB,
            Swr = Estado.Swr,
            Alc = Estado.Alc
        };
    }
}
