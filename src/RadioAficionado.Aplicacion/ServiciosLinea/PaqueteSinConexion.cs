using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>Un parque o cumbre conocido para uso sin cobertura.</summary>
/// <param name="Programa">POTA o SOTA.</param>
/// <param name="Referencia">Referencia.</param>
/// <param name="Nombre">Nombre si se conoce.</param>
/// <param name="Localizador">Cuadricula si se conoce.</param>
public sealed record LugarActivacion(OrigenSpot Programa, string Referencia, string? Nombre, string? Localizador);

/// <summary>Paquete de datos para salidas de campo sin conexion.</summary>
/// <param name="GeneradoEn">Fecha de preparacion.</param>
/// <param name="CaducaEn">Fecha de caducidad (se avisa y se ofrece actualizar).</param>
/// <param name="Calendario">Concursos de los proximos 90 dias.</param>
/// <param name="Indicativos">Datos recientes de indicativos (sin direccion ni correo salvo activacion).</param>
/// <param name="Lugares">Parques y cumbres vistos en spots y los propios del usuario.</param>
public sealed record PaqueteSinConexion(DateTimeOffset GeneradoEn, DateTimeOffset CaducaEn, IReadOnlyList<EntradaCalendarioConcurso> Calendario, IReadOnlyList<DatosIndicativo> Indicativos, IReadOnlyList<LugarActivacion> Lugares);

/// <summary>Estado del paquete.</summary>
/// <param name="Paquete">Paquete (nulo si no hay).</param>
/// <param name="Caducado">true si ha caducado.</param>
public sealed record EstadoPaqueteSinConexion(PaqueteSinConexion? Paquete, bool Caducado);

/// <summary>Prepara y lee el paquete sin conexion (todo sale de datos ya obtenidos: preparar no hace ninguna peticion externa).</summary>
public sealed class ServicioPaqueteSinConexion
{
    /// <summary>Dias de vigencia del paquete.</summary>
    public const int DiasDeVigencia = 7;

    private readonly ServicioCalendarioConcursos _calendario;
    private readonly ICacheIndicativos _cache;
    private readonly ServicioSpotsUnificados _spots;
    private readonly IRepositorioReferenciasPremio _referencias;
    private readonly ICopiaLocal<PaqueteSinConexion> _copia;
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="calendario">Calendario.</param>
    /// <param name="cache">Cache de indicativos.</param>
    /// <param name="spots">Spots.</param>
    /// <param name="referencias">Referencias del usuario.</param>
    /// <param name="copia">Almacen del paquete.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioPaqueteSinConexion(ServicioCalendarioConcursos calendario, ICacheIndicativos cache, ServicioSpotsUnificados spots, IRepositorioReferenciasPremio referencias, ICopiaLocal<PaqueteSinConexion> copia, IConfiguracionServiciosLinea configuracion, TimeProvider reloj)
    {
        _calendario = calendario ?? throw new ArgumentNullException(nameof(calendario));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _spots = spots ?? throw new ArgumentNullException(nameof(spots));
        _referencias = referencias ?? throw new ArgumentNullException(nameof(referencias));
        _copia = copia ?? throw new ArgumentNullException(nameof(copia));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Prepara el paquete con lo que hay ahora y lo guarda con su fecha.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Paquete preparado.</returns>
    public async Task<PaqueteSinConexion> PrepararAsync(CancellationToken ct = default)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        await _calendario.CargarAsync(ct).ConfigureAwait(false);
        IReadOnlyList<EntradaCalendarioConcurso> calendario = _calendario.Listar(new FiltroCalendario(90));
        IReadOnlyList<EntradaCacheIndicativo> cache = await _cache.ListarVigentesAsync(ahora, 500, ct).ConfigureAwait(false);
        bool conservar = _configuracion.Actual.GuardarDireccionQsl;
        List<DatosIndicativo> indicativos = cache.Where(c => c.Datos is not null).Select(c => conservar ? c.Datos! : c.Datos!.SinDatosPrivados()).ToList();

        Dictionary<string, LugarActivacion> lugares = new(StringComparer.OrdinalIgnoreCase);
        foreach (SpotUnificado s in _spots.Listar().Where(x => !string.IsNullOrWhiteSpace(x.Referencia)))
        {
            OrigenSpot prog = s.Origenes.Contains(OrigenSpot.Sota) ? OrigenSpot.Sota : OrigenSpot.Pota;
            lugares[prog + "|" + s.Referencia] = new LugarActivacion(prog, s.Referencia!, s.Nombre, s.Localizador);
        }

        foreach (ReferenciaPremioQso r in await _referencias.ListarAsync(ct).ConfigureAwait(false))
        {
            if (r.Tipo is TipoReferenciaPremio.Pota or TipoReferenciaPremio.Sota)
            {
                OrigenSpot prog = r.Tipo == TipoReferenciaPremio.Pota ? OrigenSpot.Pota : OrigenSpot.Sota;
                lugares.TryAdd(prog + "|" + r.Valor, new LugarActivacion(prog, r.Valor, null, null));
            }
        }

        PaqueteSinConexion paquete = new(ahora, ahora.AddDays(DiasDeVigencia), calendario, indicativos, lugares.Values.OrderBy(l => l.Referencia, StringComparer.Ordinal).ToList());
        await _copia.GuardarAsync(paquete, ahora, ct).ConfigureAwait(false);
        return paquete;
    }

    /// <summary>Lee el paquete guardado e indica si ha caducado.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    public async Task<EstadoPaqueteSinConexion> ObtenerAsync(CancellationToken ct = default)
    {
        (PaqueteSinConexion Datos, DateTimeOffset GuardadoEn)? c = await _copia.CargarAsync(ct).ConfigureAwait(false);
        return c is null ? new EstadoPaqueteSinConexion(null, false) : new EstadoPaqueteSinConexion(c.Value.Datos, c.Value.Datos.CaducaEn <= _reloj.GetUtcNow());
    }
}
