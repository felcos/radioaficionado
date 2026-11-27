using System.Collections.Concurrent;
using RadioAficionado.Compartido.Contratos;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>
/// Ultimo estado de turno que cada estacion de casa ha comunicado a la web. La web no decide el turno (lo decide la estacion): esta cache
/// solo permite que la API REST del movil conteste con el ultimo estado conocido y espere unos instantes al siguiente tras una orden.
/// </summary>
public sealed class CacheEstadoEstacion
{
    /// <summary>Antiguedad a partir de la cual una consulta pide un estado fresco a la estacion.</summary>
    public static readonly TimeSpan AntiguedadMaxima = TimeSpan.FromSeconds(10);

    private const int MaximoEstaciones = 10_000;
    private readonly ConcurrentDictionary<string, Entrada> _estados = new(StringComparer.Ordinal);
    private readonly TimeProvider _reloj;
    private long _version;

    /// <summary>Crea la cache.</summary>
    /// <param name="reloj">Reloj.</param>
    public CacheEstadoEstacion(TimeProvider reloj)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Espera maxima al siguiente estado tras enviar una orden (ajustable en pruebas).</summary>
    public TimeSpan EsperaMaxima { get; set; } = TimeSpan.FromMilliseconds(2500);

    /// <summary>Guarda el ultimo estado comunicado por la estacion de un propietario.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="estado">Estado.</param>
    public void Guardar(string propietarioId, EstadoEstacionDto estado)
    {
        if (string.IsNullOrWhiteSpace(propietarioId) || estado is null)
        {
            return;
        }

        if (_estados.Count >= MaximoEstaciones && !_estados.ContainsKey(propietarioId))
        {
            // L12 (revision 2026-11-27): se expulsa la entrada mas antigua en vez de descartar la nueva (una estacion que se conecta despues del tope no se quedaba sin estado).
            KeyValuePair<string, Entrada> masAntigua = _estados.MinBy(kv => kv.Value.Fecha);
            if (masAntigua.Key is not null)
            {
                _estados.TryRemove(masAntigua.Key, out _);
            }
        }

        _estados[propietarioId] = new Entrada(estado, _reloj.GetUtcNow(), Interlocked.Increment(ref _version));
    }

    /// <summary>Intervalo minimo entre dos peticiones de estado fresco a la misma estacion de casa (L12, revision 2026-11-27): varios telefonos o un bucle no la inundan de ordenes.</summary>
    public static readonly TimeSpan IntervaloMinimoEntrePeticiones = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _ultimasPeticiones = new(StringComparer.Ordinal);

    /// <summary>Reserva el derecho a pedir un estado fresco a la estacion: solo una peticion por <see cref="IntervaloMinimoEntrePeticiones"/>.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <returns>True si se puede enviar la orden ahora; false si hubo otra hace poco (se contesta con la cache).</returns>
    public bool ReservarPeticionFresca(string propietarioId)
    {
        if (string.IsNullOrWhiteSpace(propietarioId))
        {
            return false;
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        if (_ultimasPeticiones.Count >= MaximoEstaciones && !_ultimasPeticiones.ContainsKey(propietarioId))
        {
            foreach (string vieja in _ultimasPeticiones.Where(kv => ahora - kv.Value >= IntervaloMinimoEntrePeticiones).Select(kv => kv.Key).ToList())
            {
                _ultimasPeticiones.TryRemove(vieja, out _);
            }
        }

        bool reservado = false;
        _ultimasPeticiones.AddOrUpdate(
            propietarioId,
            _ =>
            {
                reservado = true;
                return ahora;
            },
            (_, anterior) =>
            {
                if (ahora - anterior >= IntervaloMinimoEntrePeticiones)
                {
                    reservado = true;
                    return ahora;
                }

                return anterior;
            });
        return reservado;
    }

    /// <summary>Ultimo estado conocido.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <returns>Estado, momento y numero de version, o null si no hay.</returns>
    public (EstadoEstacionDto Estado, DateTimeOffset Fecha, long Version)? Obtener(string propietarioId)
        => !string.IsNullOrWhiteSpace(propietarioId) && _estados.TryGetValue(propietarioId, out Entrada? e) ? (e.Estado, e.Fecha, e.Version) : null;

    /// <summary>Espera a que llegue un estado mas nuevo que la version indicada.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="versionPrevia">Version ya conocida (0 si no habia).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado nuevo o null si no llego en el tiempo maximo.</returns>
    public async Task<EstadoEstacionDto?> EsperarNuevoAsync(string propietarioId, long versionPrevia, CancellationToken ct = default)
    {
        long inicio = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            (EstadoEstacionDto Estado, DateTimeOffset Fecha, long Version)? actual = Obtener(propietarioId);
            if (actual is { } a && a.Version > versionPrevia)
            {
                return a.Estado;
            }

            if (System.Diagnostics.Stopwatch.GetElapsedTime(inicio) >= EsperaMaxima)
            {
                return null;
            }

            await Task.Delay(40, ct).ConfigureAwait(false);
        }
    }

    private sealed record Entrada(EstadoEstacionDto Estado, DateTimeOffset Fecha, long Version);
}
