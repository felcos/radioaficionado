using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>Estado del reproductor de sesiones.</summary>
public enum EstadoReproduccion
{
    /// <summary>Sin reproducir (al principio o parado).</summary>
    Detenido,

    /// <summary>Entregando eventos.</summary>
    Reproduciendo,

    /// <summary>En pausa.</summary>
    Pausado,

    /// <summary>Llego al final.</summary>
    Terminado
}

/// <summary>
/// Reproduce una sesion con reloj propio (<see cref="ProveedorTiempoSesion"/>): entrega los eventos en el mismo orden y con la misma
/// separacion de tiempo, con velocidades de 0,25 a 16, pausa, salto, marcadores y bucle de un tramo. Nunca modifica la hora del sistema
/// ni toca hardware: solo emite eventos a quien se suscriba.
/// </summary>
/// <remarks>
/// <para>El nucleo es <see cref="AvanzarHasta"/>, determinista y sin hilos (las pruebas lo llaman a mano); el bucle de tiempo real
/// (<see cref="IniciarAsync"/>) solo consulta el reloj cada 10 ms y llama a ese metodo.</para>
/// <para>Si la reproduccion no puede seguir la velocidad pedida (mas de <see cref="MaximoEventosPorTick"/> eventos en un tick) se reduce
/// la velocidad a la mitad y se avisa con <see cref="VelocidadLimitada"/>.</para>
/// </remarks>
public sealed class ReproductorSesion : IAsyncDisposable
{
    /// <summary>Eventos maximos por tick antes de limitar la velocidad.</summary>
    public const int MaximoEventosPorTick = 2000;

    /// <summary>Periodo de consulta del reloj en tiempo real.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(10);

    private readonly object _bloqueo = new();
    private readonly SesionLeida _sesion;
    private readonly ProveedorTiempoSesion _reloj;
    private readonly TimeProvider _relojBase;
    private int _siguiente;
    private double _bucleDesde = -1;
    private double _bucleHasta = -1;
    private EstadoReproduccion _estado = EstadoReproduccion.Detenido;
    private CancellationTokenSource? _cts;
    private Task? _tarea;

    /// <summary>Crea el reproductor.</summary>
    /// <param name="sesion">Sesion leida y validada.</param>
    /// <param name="relojBase">Reloj base para el bucle (falso en pruebas).</param>
    public ReproductorSesion(SesionLeida sesion, TimeProvider? relojBase = null)
    {
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _relojBase = relojBase ?? TimeProvider.System;
        _reloj = new ProveedorTiempoSesion(_relojBase, sesion.Manifiesto.InicioUtc);
        _reloj.Pausar();
    }

    /// <summary>Se dispara por cada evento entregado.</summary>
    public event EventHandler<EventoSesion>? EventoReproducido;

    /// <summary>Se dispara cuando el estado cambia.</summary>
    public event EventHandler<EstadoReproduccion>? EstadoCambiado;

    /// <summary>Se dispara cuando se limita la velocidad por falta de capacidad (lleva la velocidad nueva).</summary>
    public event EventHandler<double>? VelocidadLimitada;

    /// <summary>Estado actual.</summary>
    public EstadoReproduccion Estado
    {
        get
        {
            lock (_bloqueo)
            {
                return _estado;
            }
        }
    }

    /// <summary>Reloj de la reproduccion (hora de sesion; el del sistema no se toca).</summary>
    public ProveedorTiempoSesion Reloj => _reloj;

    /// <summary>Posicion actual en segundos desde el inicio de la sesion.</summary>
    public double PosicionSegundos => Math.Max(0, (_reloj.GetUtcNow() - _sesion.Manifiesto.InicioUtc).TotalSeconds);

    /// <summary>Duracion de la sesion (la del manifiesto o la del ultimo evento).</summary>
    public double DuracionSegundos => Math.Max(_sesion.Manifiesto.DuracionSegundos, _sesion.Eventos.Count > 0 ? _sesion.Eventos[^1].TiempoRelativoSegundos : 0);

    /// <summary>Velocidad actual.</summary>
    public double Velocidad => _reloj.Velocidad;

    /// <summary>Marcadores de la sesion (segundos, texto).</summary>
    public IReadOnlyList<(double Segundos, string Texto)> Marcadores =>
        _sesion.Eventos.Where(e => e.Tipo == UtilidadesSesion.TipoMarcador).Select(e => (e.TiempoRelativoSegundos, e.Texto("texto") ?? string.Empty)).ToList();

    /// <summary>Empieza o reanuda la reproduccion en tiempo real.</summary>
    /// <returns>Tarea del bucle (se completa al terminar o al detener).</returns>
    public Task IniciarAsync()
    {
        lock (_bloqueo)
        {
            if (_estado == EstadoReproduccion.Reproduciendo && _tarea is not null)
            {
                return _tarea;
            }

            _reloj.Reanudar();
            CambiarEstado(EstadoReproduccion.Reproduciendo);
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            _tarea = Task.Run(() => BucleAsync(ct), ct);
            return _tarea;
        }
    }

    /// <summary>Pausa la reproduccion.</summary>
    public void Pausar()
    {
        lock (_bloqueo)
        {
            if (_estado != EstadoReproduccion.Reproduciendo)
            {
                return;
            }

            _reloj.Pausar();
            CambiarEstado(EstadoReproduccion.Pausado);
        }
    }

    /// <summary>Reanuda tras una pausa.</summary>
    public void Reanudar()
    {
        lock (_bloqueo)
        {
            if (_estado != EstadoReproduccion.Pausado)
            {
                return;
            }

            _reloj.Reanudar();
            CambiarEstado(EstadoReproduccion.Reproduciendo);
        }
    }

    /// <summary>Cambia la velocidad (0,25 a 16).</summary>
    /// <param name="velocidad">Velocidad pedida.</param>
    /// <returns>Velocidad aplicada.</returns>
    public double FijarVelocidad(double velocidad) => _reloj.FijarVelocidad(velocidad);

    /// <summary>Define un tramo en bucle (se repite al llegar al final del tramo). Con <c>hasta &lt;= desde</c> se quita el bucle.</summary>
    /// <param name="desdeSegundos">Inicio del tramo.</param>
    /// <param name="hastaSegundos">Fin del tramo.</param>
    public void FijarBucle(double desdeSegundos, double hastaSegundos)
    {
        lock (_bloqueo)
        {
            if (hastaSegundos <= desdeSegundos)
            {
                _bucleDesde = -1;
                _bucleHasta = -1;
                return;
            }

            _bucleDesde = Math.Max(0, desdeSegundos);
            _bucleHasta = Math.Min(DuracionSegundos, hastaSegundos);
        }
    }

    /// <summary>Salta a una posicion. Para mantener coherente el estado mostrado se vuelve a entregar el ultimo estado del radio anterior a ella.</summary>
    /// <param name="segundos">Posicion de destino.</param>
    public void SaltarA(double segundos)
    {
        List<EventoSesion> reentrega = new();
        lock (_bloqueo)
        {
            double destino = Math.Clamp(segundos, 0, DuracionSegundos);
            _reloj.SaltarA(_sesion.Manifiesto.InicioUtc.AddSeconds(destino));
            _siguiente = _sesion.Eventos.Count;
            for (int i = 0; i < _sesion.Eventos.Count; i++)
            {
                if (_sesion.Eventos[i].TiempoRelativoSegundos > destino)
                {
                    _siguiente = i;
                    break;
                }
            }

            EventoSesion? ultimoEstado = _sesion.Eventos.Take(_siguiente).LastOrDefault(e => e.Tipo == UtilidadesSesion.TipoEstadoRig);
            if (ultimoEstado is not null)
            {
                reentrega.Add(ultimoEstado);
            }

            if (_estado == EstadoReproduccion.Terminado && destino < DuracionSegundos)
            {
                CambiarEstado(EstadoReproduccion.Pausado);
                _reloj.Pausar();
            }
        }

        foreach (EventoSesion e in reentrega)
        {
            EventoReproducido?.Invoke(this, e);
        }
    }

    /// <summary>Salta al siguiente marcador posterior a la posicion actual.</summary>
    /// <returns>True si habia un marcador al que saltar.</returns>
    public bool SaltarAlSiguienteMarcador()
    {
        double actual = PosicionSegundos;
        foreach ((double segundos, string _) in Marcadores)
        {
            if (segundos > actual + 0.001)
            {
                SaltarA(segundos);
                return true;
            }
        }

        return false;
    }

    /// <summary>Avanza al siguiente periodo de 15 s.</summary>
    public void AvanzarPeriodo() => SaltarA((Math.Floor(PosicionSegundos / 15.0) + 1) * 15.0);

    /// <summary>Entrega todos los eventos cuyo tiempo es menor o igual que la posicion dada y que aun no se entregaron.</summary>
    /// <param name="segundos">Posicion en segundos desde el inicio.</param>
    /// <returns>Numero de eventos entregados.</returns>
    public int AvanzarHasta(double segundos)
    {
        List<EventoSesion> pendientes = new();
        lock (_bloqueo)
        {
            while (_siguiente < _sesion.Eventos.Count && _sesion.Eventos[_siguiente].TiempoRelativoSegundos <= segundos)
            {
                pendientes.Add(_sesion.Eventos[_siguiente]);
                _siguiente++;
            }
        }

        foreach (EventoSesion e in pendientes)
        {
            EventoReproducido?.Invoke(this, e);
        }

        return pendientes.Count;
    }

    /// <summary>Detiene la reproduccion y vuelve al principio.</summary>
    /// <returns>Tarea.</returns>
    public async Task DetenerAsync()
    {
        CancellationTokenSource? cts;
        Task? tarea;
        lock (_bloqueo)
        {
            cts = _cts;
            tarea = _tarea;
            _cts = null;
            _tarea = null;
            _reloj.Pausar();
            _reloj.SaltarA(_sesion.Manifiesto.InicioUtc);
            _siguiente = 0;
            CambiarEstado(EstadoReproduccion.Detenido);
        }

        if (cts is not null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
            try
            {
                if (tarea is not null)
                {
                    await tarea.ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Esperado al detener.
            }

            cts.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await DetenerAsync().ConfigureAwait(false);

    private async Task BucleAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(Tick, _relojBase, ct).ConfigureAwait(false);
            double posicion;
            bool pausado;
            double desde;
            double hasta;
            lock (_bloqueo)
            {
                pausado = _estado != EstadoReproduccion.Reproduciendo;
                posicion = PosicionSegundos;
                desde = _bucleDesde;
                hasta = _bucleHasta;
            }

            if (pausado)
            {
                continue;
            }

            if (hasta > desde && desde >= 0 && posicion >= hasta)
            {
                SaltarA(desde);
                continue;
            }

            int entregados = AvanzarHasta(posicion);
            if (entregados > MaximoEventosPorTick && _reloj.Velocidad > ProveedorTiempoSesion.VelocidadMinima)
            {
                double nueva = _reloj.FijarVelocidad(_reloj.Velocidad / 2);
                VelocidadLimitada?.Invoke(this, nueva);
            }

            if (posicion >= DuracionSegundos)
            {
                lock (_bloqueo)
                {
                    _reloj.Pausar();
                    CambiarEstado(EstadoReproduccion.Terminado);
                }

                return;
            }
        }
    }

    private void CambiarEstado(EstadoReproduccion nuevo)
    {
        _estado = nuevo;
        EstadoCambiado?.Invoke(this, nuevo);
    }
}
