using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Estado compartido (singleton) del envío a cada servicio: impide dos envíos simultáneos al mismo servicio
/// y aplica el disyuntor (circuit breaker): tras N fallos transitorios seguidos se pausan los envíos un tiempo (Art. 19).
/// </summary>
public sealed class ControlEnviosConfirmaciones
{
    private readonly TimeProvider _tiempo;
    private readonly object _candado = new();
    private readonly HashSet<ServicioExterno> _enCurso = new();
    private readonly Dictionary<ServicioExterno, int> _fallosSeguidos = new();
    private readonly Dictionary<ServicioExterno, DateTimeOffset> _abiertoHasta = new();

    /// <summary>
    /// Crea el control de envíos.
    /// </summary>
    /// <param name="tiempo">Proveedor de hora; null usa el reloj del sistema.</param>
    public ControlEnviosConfirmaciones(TimeProvider? tiempo = null)
    {
        _tiempo = tiempo ?? TimeProvider.System;
    }

    /// <summary>
    /// Intenta reservar el envío de un servicio.
    /// </summary>
    /// <param name="servicio">Servicio.</param>
    /// <returns>False si ya hay un envío en curso para ese servicio.</returns>
    public bool IntentarIniciarEnvio(ServicioExterno servicio)
    {
        lock (_candado)
        {
            return _enCurso.Add(servicio);
        }
    }

    /// <summary>
    /// Libera la reserva del envío de un servicio.
    /// </summary>
    /// <param name="servicio">Servicio.</param>
    public void FinalizarEnvio(ServicioExterno servicio)
    {
        lock (_candado)
        {
            _enCurso.Remove(servicio);
        }
    }

    /// <summary>
    /// Indica si hay un envío en curso para el servicio (no lo inicia ni lo bloquea).
    /// </summary>
    /// <param name="servicio">Servicio consultado.</param>
    /// <returns>True si hay un envío en curso.</returns>
    public bool EstaEnCurso(ServicioExterno servicio)
    {
        lock (_candado)
        {
            return _enCurso.Contains(servicio);
        }
    }

    /// <summary>
    /// Indica si el disyuntor de un servicio está abierto (envíos pausados) y hasta cuándo.
    /// </summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="hasta">Instante en que termina la pausa, si está abierto.</param>
    /// <returns>True si los envíos están pausados.</returns>
    public bool EstaPausado(ServicioExterno servicio, out DateTimeOffset hasta)
    {
        lock (_candado)
        {
            if (_abiertoHasta.TryGetValue(servicio, out DateTimeOffset limite) && limite > _tiempo.GetUtcNow())
            {
                hasta = limite;
                return true;
            }

            hasta = default;
            return false;
        }
    }

    /// <summary>
    /// Registra un envío correcto: cierra el disyuntor y reinicia el contador de fallos.
    /// </summary>
    /// <param name="servicio">Servicio.</param>
    public void RegistrarExito(ServicioExterno servicio)
    {
        lock (_candado)
        {
            _fallosSeguidos.Remove(servicio);
            _abiertoHasta.Remove(servicio);
        }
    }

    /// <summary>
    /// Registra un fallo transitorio. Si alcanza el umbral abre el disyuntor durante la pausa indicada.
    /// Tras una pausa, un único fallo más lo vuelve a abrir (medio abierto).
    /// </summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="fallosParaPausar">Fallos seguidos que abren el disyuntor.</param>
    /// <param name="pausa">Duración de la pausa.</param>
    /// <returns>True si el disyuntor queda abierto tras este fallo.</returns>
    public bool RegistrarFallo(ServicioExterno servicio, int fallosParaPausar, TimeSpan pausa)
    {
        lock (_candado)
        {
            int fallos = _fallosSeguidos.GetValueOrDefault(servicio) + 1;
            _fallosSeguidos[servicio] = fallos;

            if (fallos >= Math.Max(1, fallosParaPausar))
            {
                _abiertoHasta[servicio] = _tiempo.GetUtcNow().Add(pausa);
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Fallos seguidos acumulados de un servicio.
    /// </summary>
    /// <param name="servicio">Servicio.</param>
    /// <returns>Número de fallos seguidos.</returns>
    public int ObtenerFallosSeguidos(ServicioExterno servicio)
    {
        lock (_candado)
        {
            return _fallosSeguidos.GetValueOrDefault(servicio);
        }
    }
}
