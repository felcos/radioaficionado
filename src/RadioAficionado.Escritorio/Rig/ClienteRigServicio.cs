using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.Rig;

namespace RadioAficionado.Escritorio.Rig;

/// <summary>
/// Gestion de perfiles y activacion de radio a traves del Servicio (lo que necesita el panel de radio ademas de <see cref="IControlRig"/>).
/// </summary>
public interface IClientePerfilesRig
{
    /// <summary>True si el Servicio trabaja con el control directo (respaldo) en lugar de Hamlib.</summary>
    bool ModoRespaldo { get; }

    /// <summary>El Servicio informa de que el radio se conecto o desconecto (con su detalle).</summary>
    event Action<bool, string>? RadioCambiado;

    /// <summary>Se asegura de que el Servicio esta disponible (lo inicia si hace falta) y abre la conexion con su hub.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task ConectarServicioAsync(CancellationToken ct = default);

    /// <summary>Lista los perfiles de radio del Servicio.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Perfiles.</returns>
    Task<IReadOnlyList<PerfilRadio>> ListarPerfilesAsync(CancellationToken ct = default);

    /// <summary>Activa un perfil: el Servicio cierra la conexion anterior y abre la nueva.</summary>
    /// <param name="id">Perfil.</param>
    /// <param name="confirmado">True si el usuario confirmo (necesario si el radio esta transmitiendo).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la activacion.</returns>
    Task<ResultadoActivacionServicioDto> ActivarPerfilAsync(Guid id, bool confirmado = false, CancellationToken ct = default);

    /// <summary>Estado del control de radio del Servicio.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado.</returns>
    Task<EstadoControlRigServicioDto> ObtenerEstadoControlAsync(CancellationToken ct = default);
}

/// <summary>
/// <see cref="IControlRig"/> de Escritorio: no toca el hardware, habla con el Servicio local por SignalR (<c>/hubs/rig</c>).
/// El Servicio es el unico dueno del radio; Escritorio es un cliente mas.
/// </summary>
/// <remarks>
/// <para>PTT: lo arbitra el Servicio. Si otro cliente (web, movil u otra pantalla) lo mantiene, la orden falla con
/// <see cref="InvalidOperationException"/> y el motivo explicado.</para>
/// <para>Potencia, split, VFO B y DTR/RTS no se exponen en el hub del Servicio: lanzan <see cref="NotSupportedException"/> con un mensaje claro
/// (el split y las lineas de PTT se configuran en el perfil, en la pantalla de radio del Servicio).</para>
/// <para><see cref="ConectarAsync"/> abre la conexion con el Servicio (y lo inicia si no esta en marcha); el radio se conecta activando
/// un perfil con <see cref="ActivarPerfilAsync"/>. <see cref="DesconectarAsync"/> desconecta el radio, no el hub.</para>
/// </remarks>
public sealed class ClienteRigServicio : IControlRig, IClientePerfilesRig
{
    private readonly IConexionHubRig _hub;
    private readonly ILocalizadorServicioLocal? _localizador;
    private readonly ILogger<ClienteRigServicio>? _logger;
    private bool _rigConectado;
    private bool _modoRespaldo;
    private string? _modelo;
    private bool _liberado;

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado;

    /// <inheritdoc />
    public event Action<bool, string>? RadioCambiado;

    /// <summary>Crea el cliente.</summary>
    /// <param name="hub">Conexion con el hub del Servicio.</param>
    /// <param name="localizador">Localizador del Servicio (null: no intenta iniciarlo).</param>
    /// <param name="logger">Registro (opcional).</param>
    public ClienteRigServicio(IConexionHubRig hub, ILocalizadorServicioLocal? localizador = null, ILogger<ClienteRigServicio>? logger = null)
    {
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _localizador = localizador;
        _logger = logger;
        _hub.EstadoRecibido += AlRecibirEstado;
        _hub.RadioCambiado += AlCambiarElRadio;
        _hub.HubCambiado += AlCambiarElHub;
    }

    /// <inheritdoc />
    public bool EstaConectado => _hub.Conectada && _rigConectado;

    /// <inheritdoc />
    public bool ModoRespaldo => _modoRespaldo;

    /// <inheritdoc />
    public string? ModeloRadio => _modelo;

    // ================================================================
    // CONEXION
    // ================================================================

    /// <inheritdoc />
    public async Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default)
    {
        // host y puerto se ignoran: los datos del radio viven en el perfil del Servicio.
        await ConectarServicioAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ConectarServicioAsync(CancellationToken ct = default)
    {
        if (_localizador is not null)
        {
            ResultadoLocalizacionServicio localizacion = await _localizador.AsegurarAsync(ct).ConfigureAwait(false);
            if (!localizacion.Disponible)
            {
                throw new InvalidOperationException(localizacion.Mensaje);
            }
        }

        if (!_hub.Conectada)
        {
            try
            {
                await _hub.IniciarAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new InvalidOperationException(TextosRig.Instancia.Formatear("Rig_Error_Servicio", ex.Message), ex);
            }
        }

        await RefrescarControlAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DesconectarAsync(CancellationToken ct = default)
    {
        if (_hub.Conectada)
        {
            await _hub.InvocarAsync("DesconectarRig", Array.Empty<object?>(), ct).ConfigureAwait(false);
        }

        _rigConectado = false;
        _modoRespaldo = false;
        _modelo = null;
    }

    // ================================================================
    // PERFILES
    // ================================================================

    /// <inheritdoc />
    public async Task<IReadOnlyList<PerfilRadio>> ListarPerfilesAsync(CancellationToken ct = default)
    {
        IReadOnlyList<PerfilRadio>? perfiles = await _hub.InvocarAsync<IReadOnlyList<PerfilRadio>>("ListarPerfiles", Array.Empty<object?>(), ct)
            .ConfigureAwait(false);
        return perfiles ?? Array.Empty<PerfilRadio>();
    }

    /// <inheritdoc />
    public async Task<ResultadoActivacionServicioDto> ActivarPerfilAsync(Guid id, bool confirmado = false, CancellationToken ct = default)
    {
        ResultadoActivacionServicioDto resultado = await _hub
            .InvocarAsync<ResultadoActivacionServicioDto>("ActivarPerfil", new object?[] { id, confirmado }, ct).ConfigureAwait(false);

        _rigConectado = resultado.Exito;
        _modoRespaldo = resultado.Exito && resultado.ModoRespaldo;
        if (resultado.Exito)
        {
            await ActualizarModeloAsync(id, ct).ConfigureAwait(false);
        }

        return resultado;
    }

    /// <inheritdoc />
    public Task<EstadoControlRigServicioDto> ObtenerEstadoControlAsync(CancellationToken ct = default)
    {
        return _hub.InvocarAsync<EstadoControlRigServicioDto>("ObtenerEstadoControlRig", Array.Empty<object?>(), ct);
    }

    private async Task RefrescarControlAsync(CancellationToken ct)
    {
        EstadoControlRigServicioDto estado = await ObtenerEstadoControlAsync(ct).ConfigureAwait(false);
        _rigConectado = estado.Conectado;
        _modoRespaldo = estado.Conectado && estado.ModoRespaldo;
        if (estado.Conectado && estado.PerfilActivoId.HasValue)
        {
            await ActualizarModeloAsync(estado.PerfilActivoId.Value, ct).ConfigureAwait(false);
        }
        else if (!estado.Conectado)
        {
            _modelo = null;
        }
    }

    private async Task ActualizarModeloAsync(Guid perfilId, CancellationToken ct)
    {
        try
        {
            IReadOnlyList<PerfilRadio> perfiles = await ListarPerfilesAsync(ct).ConfigureAwait(false);
            PerfilRadio? activo = perfiles.FirstOrDefault(p => p.Id == perfilId);
            _modelo = activo is null ? null : activo.DescripcionModelo;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogDebug(ex, "No se pudo leer el nombre del perfil activo.");
        }
    }

    // ================================================================
    // ORDENES AL RADIO
    // ================================================================

    /// <inheritdoc />
    public async Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        EstadoRigServicioDto dto = await _hub.InvocarAsync<EstadoRigServicioDto>("ObtenerEstado", Array.Empty<object?>(), ct).ConfigureAwait(false);
        return ConvertirEstado(dto);
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        return _hub.InvocarAsync("CambiarFrecuencia", new object?[] { frecuencia.Hz }, ct);
    }

    /// <inheritdoc />
    public Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default)
    {
        // El hub del Servicio reconoce los nombres de ModoOperacion (SSB, CW, FT8...).
        return _hub.InvocarAsync("CambiarModo", new object?[] { modo.ToString() }, ct);
    }

    /// <inheritdoc />
    public Task CambiarPttAsync(bool activar, CancellationToken ct = default)
    {
        // El Servicio arbitra el PTT: si lo tiene otro cliente, responde con el motivo y aqui se convierte en InvalidOperationException.
        return _hub.InvocarAsync("CambiarPtt", new object?[] { activar }, ct);
    }

    /// <inheritdoc />
    public Task CambiarVfoAsync(char vfo, CancellationToken ct = default)
    {
        // El hub alterna A/B: solo se pide si el VFO deseado es distinto del actual (lo decide el llamante con el ultimo estado).
        return _hub.InvocarAsync("CambiarVfo", Array.Empty<object?>(), ct);
    }

    /// <inheritdoc />
    public Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default) =>
        throw new NotSupportedException("El Servicio no permite cambiar la potencia desde Escritorio todavia.");

    /// <inheritdoc />
    public Task ActivarSplitAsync(bool activar, CancellationToken ct = default) =>
        throw new NotSupportedException("El split se configura en el perfil, en la pantalla de radio del Servicio.");

    /// <inheritdoc />
    public Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default) =>
        throw new NotSupportedException("El Servicio no expone la frecuencia del VFO B; use el split del perfil.");

    /// <inheritdoc />
    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default) =>
        throw new NotSupportedException("El metodo de PTT (DTR) se elige en el perfil; use CambiarPttAsync.");

    /// <inheritdoc />
    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default) =>
        throw new NotSupportedException("El metodo de PTT (RTS) se elige en el perfil; use CambiarPttAsync.");

    // ================================================================
    // EVENTOS Y CONVERSION
    // ================================================================

    private void AlRecibirEstado(EstadoRigServicioDto dto)
    {
        try
        {
            EstadoCambiado?.Invoke(this, ConvertirEstado(dto));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Un suscriptor de EstadoCambiado fallo.");
        }
    }

    private void AlCambiarElRadio(bool conectado, string detalle)
    {
        _rigConectado = conectado;
        if (!conectado)
        {
            _modoRespaldo = false;
            _modelo = null;
        }

        try
        {
            RadioCambiado?.Invoke(conectado, detalle);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Un suscriptor de RadioCambiado fallo.");
        }
    }

    private void AlCambiarElHub(bool establecida)
    {
        if (!establecida)
        {
            return;
        }

        // Al recuperarse la conexion se vuelve a leer si el radio sigue conectado.
        _ = RefrescarSinFallarAsync();
    }

    private async Task RefrescarSinFallarAsync()
    {
        try
        {
            await RefrescarControlAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "No se pudo refrescar el estado del control tras reconectar.");
        }
    }

    /// <summary>
    /// Convierte el estado del hub al estado del dominio.
    /// </summary>
    /// <param name="dto">Estado recibido.</param>
    /// <returns>Estado del dominio.</returns>
    public EstadoRig ConvertirEstado(EstadoRigServicioDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        (ModoOperacion modo, SubModoOperacion? subModo) = ConvertirModo(dto.Modo);
        return new EstadoRig
        {
            Frecuencia = Frecuencia.DesdeHz(dto.FrecuenciaHz),
            Modo = modo,
            SubModo = subModo,
            NivelSenal = dto.NivelSenal,
            PotenciaVatios = dto.PotenciaVatios,
            Transmitiendo = dto.Transmitiendo,
            VfoActivo = dto.VfoActivo,
            SplitActivo = dto.SplitActivo,
            Swr = dto.Swr,
            Alc = dto.Alc
        };
    }

    /// <summary>
    /// Interpreta el texto de modo del Servicio (nombre de submodo como USB/LSB/PSK31 o de modo como FT8/CW).
    /// </summary>
    /// <param name="texto">Texto recibido.</param>
    /// <returns>Modo y submodo.</returns>
    public static (ModoOperacion Modo, SubModoOperacion? SubModo) ConvertirModo(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return (ModoOperacion.SSB, SubModoOperacion.USB);
        }

        string limpio = texto.Trim();
        if (char.IsDigit(limpio[0]))
        {
            return (ModoOperacion.SSB, SubModoOperacion.USB);
        }

        if (Enum.TryParse(limpio, true, out SubModoOperacion sub) && Enum.IsDefined(sub))
        {
            MapeadorModos.ResultadoModo mapeado = MapeadorModos.DesdeRigctld(limpio);
            return (mapeado.Modo, mapeado.SubModo ?? sub);
        }

        if (Enum.TryParse(limpio, true, out ModoOperacion modo) && Enum.IsDefined(modo))
        {
            return (modo, null);
        }

        MapeadorModos.ResultadoModo resultado = MapeadorModos.DesdeRigctld(limpio);
        return (resultado.Modo, resultado.SubModo);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        _hub.EstadoRecibido -= AlRecibirEstado;
        _hub.RadioCambiado -= AlCambiarElRadio;
        _hub.HubCambiado -= AlCambiarElHub;
        await _hub.DisposeAsync().ConfigureAwait(false);
    }
}
