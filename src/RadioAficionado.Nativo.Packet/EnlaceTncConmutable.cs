using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Nativo.Packet;

/// <summary>
/// Enlace unico con el TNC que elige el transporte (KISS por TCP, KISS serie o AGW) segun la configuracion y permite cambiarlo en caliente.
/// El resto de la app (controlador de transmision, APRS por radio) usa esta instancia como <see cref="IEnlaceTnc"/>.
/// </summary>
public sealed class EnlaceTncConmutable : IEnlaceTnc
{
    private readonly ClienteKissTcp _kissTcp;
    private readonly ClienteKissSerie _kissSerie;
    private readonly ClienteAgw _agw;
    private readonly object _cerrojo = new();
    private IEnlaceTnc? _activo;
    private ConfiguracionTnc? _configuracion;

    /// <summary>Crea el enlace conmutable.</summary>
    /// <param name="kissTcp">Cliente KISS por TCP.</param>
    /// <param name="kissSerie">Cliente KISS serie.</param>
    /// <param name="agw">Cliente AGW.</param>
    public EnlaceTncConmutable(ClienteKissTcp kissTcp, ClienteKissSerie kissSerie, ClienteAgw agw)
    {
        _kissTcp = kissTcp ?? throw new ArgumentNullException(nameof(kissTcp));
        _kissSerie = kissSerie ?? throw new ArgumentNullException(nameof(kissSerie));
        _agw = agw ?? throw new ArgumentNullException(nameof(agw));
        foreach (IEnlaceTnc enlace in new IEnlaceTnc[] { _kissTcp, _kissSerie, _agw })
        {
            enlace.EstadoCambiado += estado => AlCambiarEstado(enlace, estado);
            enlace.TramaRecibida += trama => AlRecibirTrama(enlace, trama);
        }
    }

    /// <summary>Cliente AGW (para las acciones propias de AGW: puertos y sesiones conectadas).</summary>
    public ClienteAgw Agw => _agw;

    /// <inheritdoc />
    public EstadoEnlaceTnc Estado => _activo?.Estado ?? EstadoEnlaceTnc.Desconectado;

    /// <inheritdoc />
    public CausaFalloTnc UltimaCausa => _activo?.UltimaCausa ?? CausaFalloTnc.Ninguna;

    /// <inheritdoc />
    public string? UltimoDetalle => _activo?.UltimoDetalle;

    /// <inheritdoc />
    public ConfiguracionTnc? Configuracion => _configuracion;

    /// <inheritdoc />
    public EstadisticasEnlace Estadisticas => _activo?.Estadisticas ?? new EstadisticasEnlace(0, 0, 0, 0, 0, 0);

    /// <inheritdoc />
    public event Action<EstadoEnlaceTnc>? EstadoCambiado;

    /// <inheritdoc />
    public event Action<byte[]>? TramaRecibida;

    /// <inheritdoc />
    public async Task<bool> ConectarAsync(ConfiguracionTnc configuracion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        IEnlaceTnc nuevo = configuracion.Tipo switch
        {
            TipoEnlaceTnc.KissTcp => _kissTcp,
            TipoEnlaceTnc.KissSerie => _kissSerie,
            TipoEnlaceTnc.Agw => _agw,
            _ => throw new ArgumentException("Tipo de enlace desconocido.", nameof(configuracion))
        };

        IEnlaceTnc? anterior;
        lock (_cerrojo)
        {
            anterior = _activo;
            _activo = nuevo;
            _configuracion = configuracion;
        }

        if (anterior is not null && !ReferenceEquals(anterior, nuevo))
        {
            await anterior.DesconectarAsync().ConfigureAwait(false);
        }

        return await nuevo.ConectarAsync(configuracion, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DesconectarAsync()
    {
        IEnlaceTnc? activo = _activo;
        if (activo is not null)
        {
            await activo.DesconectarAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task<bool> EnviarTramaAsync(byte[] trama, CancellationToken ct = default)
    {
        IEnlaceTnc? activo = _activo;
        return activo is null ? Task.FromResult(false) : activo.EnviarTramaAsync(trama, ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _kissTcp.DisposeAsync().ConfigureAwait(false);
        await _kissSerie.DisposeAsync().ConfigureAwait(false);
        await _agw.DisposeAsync().ConfigureAwait(false);
    }

    private void AlCambiarEstado(IEnlaceTnc origen, EstadoEnlaceTnc estado)
    {
        if (ReferenceEquals(origen, _activo))
        {
            EstadoCambiado?.Invoke(estado);
        }
    }

    private void AlRecibirTrama(IEnlaceTnc origen, byte[] trama)
    {
        if (ReferenceEquals(origen, _activo))
        {
            TramaRecibida?.Invoke(trama);
        }
    }
}
