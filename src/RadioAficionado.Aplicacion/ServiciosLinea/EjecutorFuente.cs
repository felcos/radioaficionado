using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>
/// Ejecuta una llamada a una fuente aplicando siempre las mismas guardas: puerta de salida, circuito, ritmo y tope diario,
/// tiempo maximo, registro de estado y respeto de los avisos de limite. Nunca lanza por fallos de red.
/// </summary>
public sealed class EjecutorFuente
{
    /// <summary>Tiempo maximo de una llamada (los clientes ya tienen el suyo; este es el techo).</summary>
    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(15);

    private readonly IPuertaDeSalida _puerta;
    private readonly InterruptorDeCircuito _circuito;
    private readonly LimitadorDeRitmo _limitador;
    private readonly IEstadoFuentes _estado;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el ejecutor.</summary>
    /// <param name="puerta">Puerta de salida.</param>
    /// <param name="circuito">Circuito.</param>
    /// <param name="limitador">Limitador.</param>
    /// <param name="estado">Estado.</param>
    /// <param name="reloj">Reloj.</param>
    public EjecutorFuente(IPuertaDeSalida puerta, InterruptorDeCircuito circuito, LimitadorDeRitmo limitador, IEstadoFuentes estado, TimeProvider reloj)
    {
        _puerta = puerta ?? throw new ArgumentNullException(nameof(puerta));
        _circuito = circuito ?? throw new ArgumentNullException(nameof(circuito));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Ejecuta la accion con las guardas.</summary>
    /// <typeparam name="T">Tipo de dato.</typeparam>
    /// <param name="fuente">Fuente.</param>
    /// <param name="accion">Llamada al cliente.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Respuesta (NoDisponible si no se llego a salir).</returns>
    public async Task<RespuestaFuente<T>> EjecutarAsync<T>(FuenteServicioLinea fuente, Func<CancellationToken, Task<RespuestaFuente<T>>> accion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(accion);
        if (!_puerta.Permitida(fuente, out string motivo))
        {
            return RespuestaFuente<T>.Sin(ResultadoFuente.NoDisponible, motivo);
        }

        if (!_circuito.Permitido(fuente))
        {
            return RespuestaFuente<T>.Sin(ResultadoFuente.NoDisponible, _circuito.Estado(fuente).FormatoBloqueado ? "formato_no_reconocido" : "fuente_pausada");
        }

        ResultadoLimite paso = await _limitador.AdquirirAsync(fuente, TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
        if (paso.Decision != DecisionLimite.Permitido)
        {
            return RespuestaFuente<T>.Sin(ResultadoFuente.Limitado, paso.Decision == DecisionLimite.TopeDiario ? "tope_diario" : "ritmo", paso.Espera);
        }

        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(EsperaMaxima);
        RespuestaFuente<T> r;
        try
        {
            r = await accion(limite.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            r = RespuestaFuente<T>.Sin(ResultadoFuente.SinRespuesta, "tiempo_agotado");
        }
        catch (HttpRequestException)
        {
            r = RespuestaFuente<T>.Sin(ResultadoFuente.SinRespuesta, "sin_conexion");
        }

        DateTimeOffset t = _reloj.GetUtcNow();
        if (r.FechaServidor is not null)
        {
            _estado.RegistrarFechaServidor(fuente, r.FechaServidor.Value, t);
        }

        switch (r.Resultado)
        {
            case ResultadoFuente.Ok:
            case ResultadoFuente.NoEncontrado:
                _circuito.RegistrarExito(fuente);
                _estado.RegistrarExito(fuente, t);
                break;
            case ResultadoFuente.Limitado:
                _limitador.RegistrarEspera(fuente, r.EsperaSugerida ?? TimeSpan.FromMinutes(1));
                _estado.RegistrarError(fuente, t, r.Mensaje ?? "limite_del_servicio");
                break;
            case ResultadoFuente.FormatoNoReconocido:
                _circuito.MarcarFormatoNoReconocido(fuente);
                _estado.MarcarFormatoNoReconocido(fuente, true);
                _estado.RegistrarError(fuente, t, r.Mensaje ?? "formato_no_reconocido");
                break;
            case ResultadoFuente.NoDisponible:
                break;
            default:
                _circuito.RegistrarFallo(fuente);
                _estado.RegistrarError(fuente, t, r.Mensaje ?? "sin_respuesta");
                break;
        }

        return r;
    }
}
