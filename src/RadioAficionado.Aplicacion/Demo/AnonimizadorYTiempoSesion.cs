using System.Text.Json;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Aplicacion.Demo;

/// <summary>Opciones de la anonimizacion de una sesion.</summary>
/// <param name="Indicativo">Indicativo propio a eliminar.</param>
/// <param name="Cuadricula">Cuadricula propia a eliminar (4 o 6 caracteres; se elimina el prefijo de 4).</param>
/// <param name="IncluirAudio">True solo si el usuario acepto el aviso: la senal digital lleva el indicativo codificado.</param>
public sealed record OpcionesAnonimizacion(string Indicativo, string? Cuadricula, bool IncluirAudio);

/// <summary>Anonimiza sesiones: elimina el indicativo y la cuadricula propios de todas las partes de texto.</summary>
/// <remarks>El audio no se puede anonimizar con garantia (el indicativo va codificado en la senal), asi que por defecto se excluye.</remarks>
public static class AnonimizadorSesion
{
    /// <summary>Sustituto del indicativo propio.</summary>
    public const string IndicativoAnonimo = "XX0XXX";

    /// <summary>Sustituto de la cuadricula propia.</summary>
    public const string CuadriculaAnonima = "AA00";

    /// <summary>Sustituye el indicativo (con sus variantes portables) y la cuadricula en un texto, sin distinguir mayusculas.</summary>
    /// <param name="texto">Texto original.</param>
    /// <param name="indicativo">Indicativo propio.</param>
    /// <param name="cuadricula">Cuadricula propia (opcional).</param>
    /// <returns>Texto sin los datos propios.</returns>
    public static string AnonimizarTexto(string texto, string indicativo, string? cuadricula)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(texto))
        {
            return texto;
        }

        string resultado = texto;
        if (!string.IsNullOrWhiteSpace(indicativo))
        {
            string baseIndicativo = indicativo.Trim().Split('/').OrderByDescending(p => p.Length).First();
            resultado = Regex.Replace(resultado, Regex.Escape(baseIndicativo), IndicativoAnonimo, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!string.Equals(baseIndicativo, indicativo.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                resultado = Regex.Replace(resultado, Regex.Escape(indicativo.Trim()), IndicativoAnonimo, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
        }

        if (!string.IsNullOrWhiteSpace(cuadricula) && cuadricula.Trim().Length >= 4)
        {
            string cuatro = cuadricula.Trim()[..4];
            resultado = Regex.Replace(resultado, Regex.Escape(cuatro), CuadriculaAnonima, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        return resultado;
    }

    /// <summary>Anonimiza el manifiesto y los eventos de una sesion leida.</summary>
    /// <param name="sesion">Sesion original (no se modifica).</param>
    /// <param name="opciones">Opciones.</param>
    /// <returns>Manifiesto y eventos nuevos, sin datos propios; sin pista de audio si no se pidio.</returns>
    public static (ManifiestoSesion Manifiesto, IReadOnlyList<EventoSesion> Eventos) Anonimizar(SesionLeida sesion, OpcionesAnonimizacion opciones)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(opciones);

        string json = JsonSerializer.Serialize(sesion.Manifiesto, OpcionesJsonSesion.Opciones);
        ManifiestoSesion manifiesto = JsonSerializer.Deserialize<ManifiestoSesion>(AnonimizarTexto(json, opciones.Indicativo, opciones.Cuadricula), OpcionesJsonSesion.Opciones)
            ?? throw new InvalidOperationException("Manifiesto no serializable.");
        manifiesto.Indicativo = null;
        manifiesto.Cuadricula = null;
        manifiesto.Id = Guid.NewGuid();
        manifiesto.Huellas = new Dictionary<string, string>();
        if (!opciones.IncluirAudio)
        {
            manifiesto.Pistas.RemoveAll(p => p is "audio" or "espectro");
        }

        List<EventoSesion> eventos = new(sesion.Eventos.Count);
        foreach (EventoSesion evento in sesion.Eventos)
        {
            if (!opciones.IncluirAudio && evento.Tipo == "audio")
            {
                continue;
            }

            string linea = JsonSerializer.Serialize(evento, OpcionesJsonSesion.Opciones);
            EventoSesion? limpio = JsonSerializer.Deserialize<EventoSesion>(AnonimizarTexto(linea, opciones.Indicativo, opciones.Cuadricula), OpcionesJsonSesion.Opciones);
            if (limpio is not null)
            {
                eventos.Add(limpio);
            }
        }

        manifiesto.Contadores = eventos.GroupBy(e => e.Tipo).ToDictionary(g => g.Key, g => (long)g.Count());
        return (manifiesto, eventos);
    }
}

/// <summary>
/// Reloj propio de la demo y de la reproduccion: velocidad, pausa y salto. Nunca cambia la hora del sistema; se inyecta como
/// <see cref="TimeProvider"/> en los servicios que alinean periodos o marcan eventos.
/// </summary>
/// <remarks>Los temporizadores creados con <see cref="CreateTimer"/> escalan su espera con la velocidad que haya en ese momento.</remarks>
public sealed class ProveedorTiempoSesion : TimeProvider
{
    /// <summary>Velocidad minima admitida.</summary>
    public const double VelocidadMinima = 0.25;

    /// <summary>Velocidad maxima admitida.</summary>
    public const double VelocidadMaxima = 16.0;

    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private DateTimeOffset _anclaReal;
    private DateTimeOffset _anclaSesion;
    private double _velocidad = 1.0;
    private bool _pausado;

    /// <summary>Crea el reloj de sesion.</summary>
    /// <param name="reloj">Reloj base (el del sistema o uno falso en las pruebas).</param>
    /// <param name="inicioSesion">Instante de sesion con el que arranca (por defecto, la hora actual del reloj base).</param>
    public ProveedorTiempoSesion(TimeProvider? reloj = null, DateTimeOffset? inicioSesion = null)
    {
        _reloj = reloj ?? System;
        _anclaReal = _reloj.GetUtcNow();
        _anclaSesion = inicioSesion ?? _anclaReal;
    }

    /// <summary>Velocidad actual (1 es tiempo real).</summary>
    public double Velocidad
    {
        get
        {
            lock (_bloqueo)
            {
                return _velocidad;
            }
        }
    }

    /// <summary>True si el reloj esta en pausa.</summary>
    public bool EnPausa
    {
        get
        {
            lock (_bloqueo)
            {
                return _pausado;
            }
        }
    }

    /// <summary>Cambia la velocidad (se limita entre 0,25 y 16) sin saltos en la hora de sesion.</summary>
    /// <param name="velocidad">Velocidad pedida.</param>
    /// <returns>Velocidad aplicada.</returns>
    public double FijarVelocidad(double velocidad)
    {
        lock (_bloqueo)
        {
            Rebasar();
            _velocidad = Math.Clamp(double.IsFinite(velocidad) ? velocidad : 1.0, VelocidadMinima, VelocidadMaxima);
            return _velocidad;
        }
    }

    /// <summary>Pausa el reloj.</summary>
    public void Pausar()
    {
        lock (_bloqueo)
        {
            Rebasar();
            _pausado = true;
        }
    }

    /// <summary>Reanuda el reloj.</summary>
    public void Reanudar()
    {
        lock (_bloqueo)
        {
            Rebasar();
            _pausado = false;
        }
    }

    /// <summary>Salta a un instante de sesion.</summary>
    /// <param name="instante">Instante UTC de sesion.</param>
    public void SaltarA(DateTimeOffset instante)
    {
        lock (_bloqueo)
        {
            _anclaReal = _reloj.GetUtcNow();
            _anclaSesion = instante;
        }
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
    {
        lock (_bloqueo)
        {
            if (_pausado)
            {
                return _anclaSesion;
            }

            TimeSpan transcurrido = _reloj.GetUtcNow() - _anclaReal;
            return _anclaSesion + TimeSpan.FromTicks((long)(transcurrido.Ticks * _velocidad));
        }
    }

    /// <inheritdoc />
    public override long GetTimestamp() => _reloj.GetTimestamp();

    /// <inheritdoc />
    public override long TimestampFrequency => _reloj.TimestampFrequency;

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        double v = Velocidad;
        TimeSpan Escalar(TimeSpan t) => t < TimeSpan.Zero || t == Timeout.InfiniteTimeSpan ? t : TimeSpan.FromTicks((long)(t.Ticks / v));
        return _reloj.CreateTimer(callback, state, Escalar(dueTime), Escalar(period));
    }

    private void Rebasar()
    {
        DateTimeOffset ahoraReal = _reloj.GetUtcNow();
        if (!_pausado)
        {
            _anclaSesion += TimeSpan.FromTicks((long)((ahoraReal - _anclaReal).Ticks * _velocidad));
        }

        _anclaReal = ahoraReal;
    }
}
