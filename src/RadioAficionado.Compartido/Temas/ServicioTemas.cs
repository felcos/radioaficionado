namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Aplica un tema a la interfaz de una aplicacion Avalonia (adaptador de plataforma: Escritorio o Movil).
/// </summary>
public interface IAplicadorTema
{
    /// <summary>Aplica el tema en caliente: sustituye los recursos y la variante base de Fluent.</summary>
    /// <param name="tema">Tema a aplicar.</param>
    void Aplicar(DefinicionTema tema);
}

/// <summary>
/// Consulta las preferencias del sistema operativo (modo oscuro y contraste alto).
/// </summary>
public interface IDetectorPreferenciasSistema
{
    /// <summary>Si el sistema usa el modo oscuro.</summary>
    bool SistemaOscuro { get; }

    /// <summary>Si el sistema pide mas contraste (alto contraste o colores forzados).</summary>
    bool SistemaPideAltoContraste { get; }
}

/// <summary>
/// Persistencia de la preferencia de tema de la aplicacion (en Escritorio y Movil, <c>ConfiguracionGeneral</c>).
/// </summary>
public interface IAlmacenPreferenciaTema
{
    /// <summary>Carga la preferencia guardada.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Preferencia (id de tema o "automatico") y si fue elegida de forma explicita.</returns>
    Task<(string Preferencia, bool ElegidaPorUsuario)> CargarAsync(CancellationToken ct = default);

    /// <summary>Guarda la preferencia.</summary>
    /// <param name="preferencia">Id de tema o "automatico".</param>
    /// <param name="elegidaPorUsuario">Si es una eleccion explicita del usuario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarAsync(string preferencia, bool elegidaPorUsuario, CancellationToken ct = default);
}

/// <summary>
/// Servicio de temas de la interfaz: resuelve el tema inicial, lo cambia en caliente y lo recuerda.
/// </summary>
public interface IServicioTemas
{
    /// <summary>Tema aplicado ahora.</summary>
    DefinicionTema TemaActivo { get; }

    /// <summary>Preferencia guardada (id de tema o "automatico").</summary>
    string Preferencia { get; }

    /// <summary>Temas disponibles, en orden de presentacion.</summary>
    IReadOnlyList<DefinicionTema> Temas { get; }

    /// <summary>Se produce tras aplicar un tema (con el tema nuevo).</summary>
    event EventHandler<DefinicionTema>? TemaCambiado;

    /// <summary>Carga la preferencia guardada y aplica el tema inicial.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task InicializarAsync(CancellationToken ct = default);

    /// <summary>Cambia el tema en caliente y lo guarda.</summary>
    /// <param name="preferencia">Id de tema del catalogo o "automatico".</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    /// <exception cref="ArgumentException">Si la preferencia no existe en el catalogo.</exception>
    Task CambiarTemaAsync(string preferencia, CancellationToken ct = default);

    /// <summary>
    /// Reaplica el tema segun el sistema (llamar cuando cambia el modo oscuro o el contraste del sistema).
    /// </summary>
    void ReevaluarSistema();
}

/// <summary>
/// Reglas de eleccion del tema inicial. Son las mismas que aplica el script de arranque de la web
/// (<c>ra-arranque.js</c>): una eleccion explicita manda; sin eleccion, azul claro salvo que el sistema pida
/// mas contraste; con "automatico", claro u oscuro segun el sistema (y contraste si lo pide).
/// </summary>
public static class ResolutorTemaInicial
{
    /// <summary>
    /// Resuelve la preferencia a un tema concreto del catalogo (nunca devuelve null).
    /// </summary>
    /// <param name="preferencia">Id de tema, "automatico" o vacio.</param>
    /// <param name="elegidaPorUsuario">Si la preferencia es una eleccion explicita.</param>
    /// <param name="sistemaOscuro">Si el sistema usa modo oscuro.</param>
    /// <param name="sistemaAltoContraste">Si el sistema pide mas contraste.</param>
    /// <returns>Tema a aplicar.</returns>
    public static DefinicionTema Resolver(string? preferencia, bool elegidaPorUsuario, bool sistemaOscuro, bool sistemaAltoContraste)
    {
        string pref = preferencia?.Trim() ?? string.Empty;
        bool esAutomatico = string.Equals(pref, CatalogoTemas.IdAutomatico, StringComparison.OrdinalIgnoreCase);

        DefinicionTema? explicito = esAutomatico ? null : CatalogoTemas.ObtenerPorId(pref);
        if (explicito is not null && elegidaPorUsuario)
        {
            return explicito;
        }

        if (sistemaAltoContraste)
        {
            return CatalogoTemas.Resolver(sistemaOscuro ? CatalogoTemas.IdContrasteOscuro : CatalogoTemas.IdContrasteClaro);
        }

        if (esAutomatico)
        {
            return CatalogoTemas.Resolver(sistemaOscuro ? CatalogoTemas.IdOscuro : CatalogoTemas.IdPorDefecto);
        }

        return explicito ?? CatalogoTemas.TemaPorDefecto;
    }
}

/// <summary>
/// Implementacion del servicio de temas independiente de Avalonia: la plataforma aporta el aplicador,
/// el detector del sistema y el almacen de preferencias.
/// </summary>
public sealed class ServicioTemas : IServicioTemas
{
    private readonly IAplicadorTema _aplicador;
    private readonly IDetectorPreferenciasSistema _detector;
    private readonly IAlmacenPreferenciaTema _almacen;
    private string _preferencia = CatalogoTemas.IdPorDefecto;
    private bool _elegidaPorUsuario;
    private DefinicionTema _temaActivo = CatalogoTemas.TemaPorDefecto;

    /// <summary>
    /// Crea el servicio.
    /// </summary>
    /// <param name="aplicador">Adaptador que pinta el tema.</param>
    /// <param name="detector">Detector de preferencias del sistema.</param>
    /// <param name="almacen">Almacen de la preferencia.</param>
    public ServicioTemas(IAplicadorTema aplicador, IDetectorPreferenciasSistema detector, IAlmacenPreferenciaTema almacen)
    {
        _aplicador = aplicador ?? throw new ArgumentNullException(nameof(aplicador));
        _detector = detector ?? throw new ArgumentNullException(nameof(detector));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
    }

    /// <inheritdoc />
    public DefinicionTema TemaActivo => _temaActivo;

    /// <inheritdoc />
    public string Preferencia => _preferencia;

    /// <inheritdoc />
    public IReadOnlyList<DefinicionTema> Temas => CatalogoTemas.Todos;

    /// <inheritdoc />
    public event EventHandler<DefinicionTema>? TemaCambiado;

    /// <inheritdoc />
    public async Task InicializarAsync(CancellationToken ct = default)
    {
        string preferencia = CatalogoTemas.IdPorDefecto;
        bool elegida = false;
        try
        {
            (string Preferencia, bool ElegidaPorUsuario) guardada = await _almacen.CargarAsync(ct);
            preferencia = guardada.Preferencia;
            elegida = guardada.ElegidaPorUsuario;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Degradacion elegante (Art. 19): sin preferencia legible se arranca con el tema por defecto.
        }

        _preferencia = CatalogoTemas.EsPreferenciaValida(preferencia) ? preferencia.Trim().ToLowerInvariant() : CatalogoTemas.IdPorDefecto;
        _elegidaPorUsuario = elegida;
        AplicarResuelto();
    }

    /// <inheritdoc />
    public async Task CambiarTemaAsync(string preferencia, CancellationToken ct = default)
    {
        if (!CatalogoTemas.EsPreferenciaValida(preferencia))
        {
            throw new ArgumentException($"Tema desconocido: '{preferencia}'.", nameof(preferencia));
        }

        _preferencia = preferencia.Trim().ToLowerInvariant();
        _elegidaPorUsuario = true;
        AplicarResuelto();
        await _almacen.GuardarAsync(_preferencia, true, ct);
    }

    /// <inheritdoc />
    public void ReevaluarSistema()
    {
        AplicarResuelto();
    }

    private void AplicarResuelto()
    {
        DefinicionTema tema = ResolutorTemaInicial.Resolver(
            _preferencia, _elegidaPorUsuario, _detector.SistemaOscuro, _detector.SistemaPideAltoContraste);
        _temaActivo = tema;
        _aplicador.Aplicar(tema);
        TemaCambiado?.Invoke(this, tema);
    }
}
