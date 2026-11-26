using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace RadioAficionado.Servicio.Remoto;

/// <summary>Un par WebRTC de audio entre la estacion y una persona.</summary>
public interface IParWebRtc : IAsyncDisposable
{
    /// <summary>True si la conexion esta establecida.</summary>
    bool Conectado { get; }

    /// <summary>Se produjo una respuesta SDP para el navegador.</summary>
    event Action<string>? RespuestaSdpGenerada;

    /// <summary>Se produjo un candidato ICE local para el navegador.</summary>
    event Action<CandidatoIceLocal>? CandidatoIceGenerado;

    /// <summary>Procesa la oferta SDP del navegador.</summary>
    /// <param name="sdp">Oferta.</param>
    /// <returns>Respuesta SDP o null si fallo.</returns>
    Task<string?> ProcesarOfertaAsync(string sdp);

    /// <summary>Procesa un candidato ICE del navegador.</summary>
    /// <param name="candidato">Candidato.</param>
    /// <param name="sdpMid">Linea de medios.</param>
    /// <param name="indiceLinea">Indice de linea.</param>
    /// <returns>Tarea.</returns>
    Task ProcesarCandidatoIceAsync(string candidato, string? sdpMid, int? indiceLinea);

    /// <summary>Envia audio de la radio a esta persona.</summary>
    /// <param name="muestras">Muestras PCM de 16 bits.</param>
    /// <param name="tasaMuestreo">Tasa de muestreo.</param>
    void EnviarAudioPcm(short[] muestras, int tasaMuestreo);
}

/// <summary>Fabrica de pares WebRTC (la real usa SIPSorcery; las pruebas usan un doble).</summary>
public interface IFabricaParesWebRtc
{
    /// <summary>Crea un par nuevo.</summary>
    /// <returns>Par.</returns>
    IParWebRtc Crear();
}

/// <summary>Par WebRTC real sobre <see cref="AdaptadorWebRtcAudio"/> (SIPSorcery, audio G.711 mu-law).</summary>
public sealed class ParWebRtcSipSorcery : IParWebRtc
{
    private readonly AdaptadorWebRtcAudio _adaptador;

    /// <summary>Crea el par.</summary>
    /// <param name="logger">Registro tecnico.</param>
    public ParWebRtcSipSorcery(ILogger logger)
    {
        _adaptador = new AdaptadorWebRtcAudio(logger);
        _adaptador.RespuestaSdpGenerada += (_, sdp) => RespuestaSdpGenerada?.Invoke(sdp);
        _adaptador.CandidatoIceGenerado += (_, c) => CandidatoIceGenerado?.Invoke(c);
    }

    /// <inheritdoc />
    public bool Conectado => _adaptador.Conectado;

    /// <inheritdoc />
    public event Action<string>? RespuestaSdpGenerada;

    /// <inheritdoc />
    public event Action<CandidatoIceLocal>? CandidatoIceGenerado;

    /// <inheritdoc />
    public Task<string?> ProcesarOfertaAsync(string sdp) => _adaptador.ProcesarOfertaAsync(sdp);

    /// <inheritdoc />
    public Task ProcesarCandidatoIceAsync(string candidato, string? sdpMid, int? indiceLinea) => _adaptador.ProcesarCandidatoIceAsync(candidato, sdpMid, indiceLinea);

    /// <inheritdoc />
    public void EnviarAudioPcm(short[] muestras, int tasaMuestreo) => _adaptador.EnviarAudioPcm(muestras, tasaMuestreo);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _adaptador.DetenerAsync().ConfigureAwait(false);
        _adaptador.Dispose();
    }
}

/// <summary>Fabrica real de pares con SIPSorcery.</summary>
public sealed class FabricaParesSipSorcery : IFabricaParesWebRtc
{
    private readonly ILogger _logger;

    /// <summary>Crea la fabrica.</summary>
    /// <param name="logger">Registro tecnico.</param>
    public FabricaParesSipSorcery(ILogger<FabricaParesSipSorcery> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public IParWebRtc Crear() => new ParWebRtcSipSorcery(_logger);
}

/// <summary>Resultado de abrir un par WebRTC.</summary>
/// <param name="Exito">True si se creo.</param>
/// <param name="CodigoHttp">Codigo del contrato de errores (200, 429 al superar el tope de oyentes, 503 sin soporte).</param>
/// <param name="Codigo">Codigo estable del motivo.</param>
/// <param name="RespuestaSdp">Respuesta SDP si se creo.</param>
public sealed record ResultadoPar(bool Exito, int CodigoHttp, string Codigo, string? RespuestaSdp);

/// <summary>
/// Gestor UNICO de pares WebRTC de la estacion: un par por oyente (no solo uno para el propietario), topado por el maximo de oyentes de audio
/// de la estacion compartida. Es el dueno de este gestor el PRP de estacion compartida; el SDR avanzado lo usa para el audio de sus invitados.
/// </summary>
/// <remarks>
/// <para>El propietario no cuenta para el tope. El intento n+1 recibe un rechazo explicado (429) y puede seguir viendo estado y decodificaciones.</para>
/// <para>Solo el titular del turno con permiso <c>EnviarAudio</c> puede enviar audio A la radio (<see cref="PermitirAudioEntrante"/>).</para>
/// <para>Medicion de ancho de banda: G.711 mu-law a 8 kHz son 64 kbit/s por oyente; el valor por defecto de oyentes (3) es conservador para
/// una subida domestica y se recalcula con <see cref="MaximoPorSubida"/>. No se midio con una conexion real (ver PENDIENTES.md).</para>
/// </remarks>
public sealed class GestorParesWebRtc : IAsyncDisposable
{
    /// <summary>Tasa del codec de respaldo (G.711 mu-law a 8 kHz) en kbit/s.</summary>
    public const int KbitsPorOyente = 64;

    private sealed record Par(string Actor, string Conexion, IParWebRtc Instancia, bool EsPropietario);

    private readonly IFabricaParesWebRtc _fabrica;
    private readonly Func<int> _maximoOyentes;
    private readonly Func<string, bool> _puedeEnviarAudio;
    private readonly ILogger? _logger;
    private readonly object _bloqueo = new();
    private readonly Dictionary<string, Par> _pares = new(StringComparer.Ordinal);

    /// <summary>Se produjo una respuesta SDP para una persona (actor, conexion, sdp).</summary>
    public event Action<string, string, string>? RespuestaSdpGenerada;

    /// <summary>Se produjo un candidato ICE para una persona (actor, conexion, candidato).</summary>
    public event Action<string, string, CandidatoIceLocal>? CandidatoIceGenerado;

    /// <summary>Crea el gestor.</summary>
    /// <param name="fabrica">Fabrica de pares.</param>
    /// <param name="maximoOyentes">Tope de oyentes de audio de la estacion (de la politica).</param>
    /// <param name="puedeEnviarAudio">Dice si una persona puede enviar audio a la radio (titular del turno con permiso).</param>
    /// <param name="logger">Registro tecnico.</param>
    public GestorParesWebRtc(IFabricaParesWebRtc fabrica, Func<int> maximoOyentes, Func<string, bool>? puedeEnviarAudio = null, ILogger? logger = null)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _maximoOyentes = maximoOyentes ?? throw new ArgumentNullException(nameof(maximoOyentes));
        _puedeEnviarAudio = puedeEnviarAudio ?? (_ => false);
        _logger = logger;
    }

    /// <summary>Oyentes invitados conectados (el propietario no cuenta).</summary>
    public int Oyentes
    {
        get
        {
            lock (_bloqueo)
            {
                return _pares.Values.Count(p => !p.EsPropietario);
            }
        }
    }

    /// <summary>Tope de oyentes que admite una subida (en kbit/s): subida entre 64, minimo 1 y sin pasar del tope configurado.</summary>
    /// <param name="subidaKbps">Subida de la conexion en kbit/s.</param>
    /// <param name="topeConfigurado">Tope configurado por el propietario.</param>
    /// <returns>Oyentes admitidos.</returns>
    public static int MaximoPorSubida(int subidaKbps, int topeConfigurado) => Math.Max(1, Math.Min(topeConfigurado, subidaKbps / KbitsPorOyente));

    /// <summary>Abre un par para una persona a partir de su oferta SDP.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="conexionId">Conexion del navegador (una persona puede tener varias).</param>
    /// <param name="ofertaSdp">Oferta SDP.</param>
    /// <param name="esPropietario">True si es el propietario (no cuenta para el tope).</param>
    /// <returns>Resultado; 429 si se supera el tope de oyentes.</returns>
    public async Task<ResultadoPar> AbrirAsync(string actorId, string conexionId, string ofertaSdp, bool esPropietario)
    {
        if (string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(conexionId) || string.IsNullOrWhiteSpace(ofertaSdp) || ofertaSdp.Length > 64 * 1024)
        {
            return new ResultadoPar(false, 400, "peticion_invalida", null);
        }

        string clave = actorId + "|" + conexionId;
        IParWebRtc par;
        Par? anterior = null;
        lock (_bloqueo)
        {
            if (_pares.TryGetValue(clave, out Par? existente))
            {
                anterior = existente;
                _pares.Remove(clave);
            }

            if (!esPropietario && _pares.Values.Count(p => !p.EsPropietario) >= _maximoOyentes())
            {
                if (anterior is not null)
                {
                    _pares[clave] = anterior;
                    anterior = null;
                }

                return new ResultadoPar(false, 429, "oyentes_maximos", null);
            }

            par = _fabrica.Crear();
            _pares[clave] = new Par(actorId, conexionId, par, esPropietario);
        }

        if (anterior is not null)
        {
            await anterior.Instancia.DisposeAsync().ConfigureAwait(false);
        }

        par.RespuestaSdpGenerada += sdp => RespuestaSdpGenerada?.Invoke(actorId, conexionId, sdp);
        par.CandidatoIceGenerado += c => CandidatoIceGenerado?.Invoke(actorId, conexionId, c);
        string? respuesta = await par.ProcesarOfertaAsync(ofertaSdp).ConfigureAwait(false);
        if (respuesta is null)
        {
            await CerrarAsync(actorId, conexionId).ConfigureAwait(false);
            return new ResultadoPar(false, 503, "webrtc_no_disponible", null);
        }

        return new ResultadoPar(true, 200, "ok", respuesta);
    }

    /// <summary>Entrega un candidato ICE de una persona a su par.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="conexionId">Conexion.</param>
    /// <param name="candidato">Candidato.</param>
    /// <param name="sdpMid">Linea de medios.</param>
    /// <param name="indiceLinea">Indice de linea.</param>
    /// <returns>True si la persona tiene un par abierto.</returns>
    public async Task<bool> ProcesarCandidatoAsync(string actorId, string conexionId, string candidato, string? sdpMid, int? indiceLinea)
    {
        Par? par;
        lock (_bloqueo)
        {
            _pares.TryGetValue(actorId + "|" + conexionId, out par);
        }

        if (par is null || candidato.Length > 4096)
        {
            return false;
        }

        await par.Instancia.ProcesarCandidatoIceAsync(candidato, sdpMid, indiceLinea).ConfigureAwait(false);
        return true;
    }

    /// <summary>Cierra un par concreto.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="conexionId">Conexion.</param>
    /// <returns>Tarea.</returns>
    public async Task CerrarAsync(string actorId, string conexionId)
    {
        Par? par;
        lock (_bloqueo)
        {
            _pares.Remove(actorId + "|" + conexionId, out par);
        }

        if (par is not null)
        {
            await par.Instancia.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Cierra todos los pares de una persona (revocacion, suspension, expulsion).</summary>
    /// <param name="actorId">Persona.</param>
    /// <returns>Numero de pares cerrados.</returns>
    public async Task<int> CerrarDePersonaAsync(string actorId)
    {
        List<Par> cerrar;
        lock (_bloqueo)
        {
            cerrar = _pares.Values.Where(p => p.Actor == actorId).ToList();
            foreach (Par p in cerrar)
            {
                _pares.Remove(p.Actor + "|" + p.Conexion);
            }
        }

        foreach (Par p in cerrar)
        {
            await p.Instancia.DisposeAsync().ConfigureAwait(false);
        }

        return cerrar.Count;
    }

    /// <summary>Cierra los pares de todos los invitados (corte general, perdida del enlace): el del propietario se conserva.</summary>
    /// <returns>Numero de pares cerrados.</returns>
    public async Task<int> CerrarInvitadosAsync()
    {
        List<Par> cerrar;
        lock (_bloqueo)
        {
            cerrar = _pares.Values.Where(p => !p.EsPropietario).ToList();
            foreach (Par p in cerrar)
            {
                _pares.Remove(p.Actor + "|" + p.Conexion);
            }
        }

        foreach (Par p in cerrar)
        {
            await p.Instancia.DisposeAsync().ConfigureAwait(false);
        }

        return cerrar.Count;
    }

    /// <summary>Personas invitadas con algun par abierto.</summary>
    /// <returns>Identificadores distintos.</returns>
    public IReadOnlyList<string> ActoresInvitados()
    {
        lock (_bloqueo)
        {
            return _pares.Values.Where(p => !p.EsPropietario).Select(p => p.Actor).Distinct(StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>Envia el audio de la radio a todos los pares conectados.</summary>
    /// <param name="muestras">Muestras PCM de 16 bits.</param>
    /// <param name="tasaMuestreo">Tasa de muestreo.</param>
    public void DifundirAudio(short[] muestras, int tasaMuestreo)
    {
        Par[] pares;
        lock (_bloqueo)
        {
            pares = _pares.Values.ToArray();
        }

        foreach (Par p in pares)
        {
            try
            {
                if (p.Instancia.Conectado)
                {
                    p.Instancia.EnviarAudioPcm(muestras, tasaMuestreo);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
            {
                _logger?.LogDebug(ex, "No se pudo enviar audio a un par WebRTC");
            }
        }
    }

    /// <summary>True si el audio que llega de esa persona se puede pasar a la radio (solo el titular del turno con permiso de enviar audio).</summary>
    /// <param name="actorId">Persona.</param>
    /// <returns>True si se acepta.</returns>
    public bool PermitirAudioEntrante(string actorId) => !string.IsNullOrWhiteSpace(actorId) && _puedeEnviarAudio(actorId);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        List<Par> todos;
        lock (_bloqueo)
        {
            todos = _pares.Values.ToList();
            _pares.Clear();
        }

        foreach (Par p in todos)
        {
            await p.Instancia.DisposeAsync().ConfigureAwait(false);
        }
    }
}
