using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>Historial de las ultimas 100 consultas (indicativo, fuente y fecha). Se puede borrar.</summary>
public sealed class HistorialConsultas
{
    /// <summary>Maximo de consultas conservadas.</summary>
    public const int Maximo = 100;

    private readonly object _bloqueo = new();
    private readonly List<ConsultaHistorial> _items = [];

    /// <summary>Anota una consulta.</summary>
    /// <param name="consulta">Consulta.</param>
    public void Anotar(ConsultaHistorial consulta)
    {
        lock (_bloqueo)
        {
            _items.Insert(0, consulta);
            if (_items.Count > Maximo)
            {
                _items.RemoveRange(Maximo, _items.Count - Maximo);
            }
        }
    }

    /// <summary>Lista las consultas, la mas reciente primero.</summary>
    /// <returns>Consultas.</returns>
    public IReadOnlyList<ConsultaHistorial> Listar()
    {
        lock (_bloqueo)
        {
            return _items.ToList();
        }
    }

    /// <summary>Borra el historial.</summary>
    public void Borrar()
    {
        lock (_bloqueo)
        {
            _items.Clear();
        }
    }
}

/// <summary>Fuente que mantiene una sesion que se puede cerrar al borrar credenciales.</summary>
public interface IFuenteConSesion
{
    /// <summary>Olvida la clave de sesion en memoria.</summary>
    void CerrarSesion();
}

/// <summary>
/// Consulta de indicativos: cache, cadena de servicios por orden, limites, circuito y, como ultimo recurso, datos del prefijo.
/// </summary>
public sealed partial class ServicioConsultaIndicativos : IConsultaIndicativos
{
    /// <summary>Tiempo maximo de espera a un servicio antes de pasar al siguiente.</summary>
    public static readonly TimeSpan EsperaMaximaServicio = TimeSpan.FromSeconds(5);

    private static readonly HashSet<string> _modificadores = new(StringComparer.Ordinal) { "P", "M", "A", "B", "QRP", "QRPP", "LH", "MM", "AM", "T", "R" };

    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly IReadOnlyList<IFuenteIndicativos> _fuentes;
    private readonly ICacheIndicativos _cache;
    private readonly LimitadorDeRitmo _limitador;
    private readonly InterruptorDeCircuito _circuito;
    private readonly IEstadoFuentes _estado;
    private readonly IPuertaDeSalida _puerta;
    private readonly TimeProvider _reloj;
    private readonly HistorialConsultas _historial;
    private readonly ConcurrentDictionary<FuenteServicioLinea, bool> _credencialesRechazadas = new();

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="fuentes">Clientes de QRZ y HamQTH.</param>
    /// <param name="cache">Cache.</param>
    /// <param name="limitador">Limitador de ritmo.</param>
    /// <param name="circuito">Interruptor de circuito.</param>
    /// <param name="estado">Estado de fuentes.</param>
    /// <param name="puerta">Puerta de salida.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="historial">Historial.</param>
    public ServicioConsultaIndicativos(
        IConfiguracionServiciosLinea configuracion,
        IEnumerable<IFuenteIndicativos> fuentes,
        ICacheIndicativos cache,
        LimitadorDeRitmo limitador,
        InterruptorDeCircuito circuito,
        IEstadoFuentes estado,
        IPuertaDeSalida puerta,
        TimeProvider reloj,
        HistorialConsultas historial)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _fuentes = (fuentes ?? throw new ArgumentNullException(nameof(fuentes))).ToList();
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _circuito = circuito ?? throw new ArgumentNullException(nameof(circuito));
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _puerta = puerta ?? throw new ArgumentNullException(nameof(puerta));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _historial = historial ?? throw new ArgumentNullException(nameof(historial));
    }

    [GeneratedRegex("^[A-Z0-9]{1,6}(/[A-Z0-9]{1,6}){0,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronValido();

    [GeneratedRegex("\\d[A-Z]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronCompleto();

    /// <summary>Normaliza el indicativo escrito y obtiene el indicativo base.</summary>
    /// <param name="texto">Texto del usuario.</param>
    /// <returns>Valido, indicativo base y si llevaba sufijo, prefijo de visita o modificador.</returns>
    public static (bool Valido, string Base, bool ConSufijo) Normalizar(string? texto)
    {
        string c = (texto ?? string.Empty).Trim().ToUpperInvariant();
        if (c.Length < 3 || c.Length > 20 || !PatronValido().IsMatch(c))
        {
            return (false, c, false);
        }

        string[] partes = c.Split('/');
        if (partes.Length == 1)
        {
            return (PatronCompleto().IsMatch(c) || c.Any(char.IsDigit), c, false);
        }

        string? baseCall = partes.Where(p => p.Length >= 3 && PatronCompleto().IsMatch(p) && !_modificadores.Contains(p)).OrderBy(p => p.Length).LastOrDefault();
        return baseCall is null ? (false, c, true) : (true, baseCall, true);
    }

    /// <summary>Datos que se deducen del prefijo (entidad, continente y zonas), marcados como aproximados.</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="ahora">Hora.</param>
    /// <returns>Datos o nulo si el prefijo no se conoce.</returns>
    public static DatosIndicativo? DatosDePrefijo(string indicativo, DateTimeOffset ahora)
    {
        try
        {
            EntidadDxcc? e = CatalogoDxcc.ObtenerPorIndicativo(new Indicativo(indicativo));
            return e is null ? null : new DatosIndicativo(indicativo, null, null, e.Nombre, null, e.ZonaCq, e.ZonaItu, null, null, null, e.Continente, "Prefijo", ahora, true);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Quita el bloqueo por credenciales rechazadas (al guardar credenciales nuevas o probar).</summary>
    /// <param name="fuente">Fuente.</param>
    public void LimpiarBloqueoCredenciales(FuenteServicioLinea fuente)
    {
        _credencialesRechazadas.TryRemove(fuente, out _);
    }

    /// <inheritdoc />
    public async Task<ResultadoConsultaIndicativo> ConsultarAsync(string indicativo, bool ignorarCache = false, CancellationToken ct = default)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        (bool valido, string baseCall, bool conSufijo) = Normalizar(indicativo);
        if (!valido)
        {
            return new ResultadoConsultaIndicativo(EstadoConsultaIndicativo.Invalido, null, string.Empty, false, MotivoDegradacion.Ninguno, ["indicativo_invalido"], null, baseCall);
        }

        List<string> avisos = [];
        if (conSufijo)
        {
            avisos.Add("indicativo_con_sufijo");
        }

        AjustesServiciosLinea cfg = _configuracion.Actual;
        List<FuenteServicioLinea> cadena = cfg.CadenaIndicativos.Count == 0 ? [FuenteServicioLinea.Qrz, FuenteServicioLinea.HamQth] : cfg.CadenaIndicativos;
        HashSet<FuenteServicioLinea> negativas = [];

        // Etapa 1: cache (sin ninguna peticion externa)
        if (!ignorarCache)
        {
            foreach (FuenteServicioLinea f in cadena)
            {
                EntradaCacheIndicativo? e = await _cache.ObtenerAsync(baseCall, f, ct).ConfigureAwait(false);
                if (e is null || e.CaducaEn <= ahora)
                {
                    continue;
                }

                if (e.EsNegativo)
                {
                    negativas.Add(f);
                    continue;
                }

                if (e.Datos is not null)
                {
                    _historial.Anotar(new ConsultaHistorial(baseCall, CatalogoFuentes.Nombre(f), ahora));
                    return new ResultadoConsultaIndicativo(EstadoConsultaIndicativo.Encontrado, Filtrar(e.Datos, cfg), "Cache/" + CatalogoFuentes.Nombre(f), true, MotivoDegradacion.Ninguno, avisos, null, baseCall);
                }
            }
        }

        // Etapa 2: cadena de servicios
        MotivoDegradacion motivo = MotivoDegradacion.SinServicios;
        DateTimeOffset? reinicio = null;
        int alcanzadas = 0;
        int respondieronNoExiste = negativas.Count;
        foreach (FuenteServicioLinea f in cadena)
        {
            IFuenteIndicativos? cliente = _fuentes.FirstOrDefault(x => x.Fuente == f);
            if (cliente is null || negativas.Contains(f))
            {
                continue;
            }

            if (!_puerta.Permitida(f, out string porQue))
            {
                motivo = Peor(motivo, porQue == "servicio_no_activado" ? MotivoDegradacion.SinServicios : MotivoDegradacion.SinConexion);
                continue;
            }

            if (_credencialesRechazadas.ContainsKey(f))
            {
                motivo = Peor(motivo, MotivoDegradacion.CredencialesRechazadas);
                continue;
            }

            if (!_circuito.Permitido(f))
            {
                motivo = Peor(motivo, _circuito.Estado(f).FormatoBloqueado ? MotivoDegradacion.FormatoNoReconocido : MotivoDegradacion.SinConexion);
                continue;
            }

            ResultadoLimite paso = await _limitador.AdquirirAsync(f, TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
            if (paso.Decision != DecisionLimite.Permitido)
            {
                motivo = Peor(motivo, MotivoDegradacion.LimiteAlcanzado);
                alcanzadas++;
                reinicio = paso.ReinicioEn ?? reinicio;
                continue;
            }

            RespuestaFuente<DatosIndicativo> r = await ConsultarConTiempoAsync(cliente, baseCall, ct).ConfigureAwait(false);
            DateTimeOffset t = _reloj.GetUtcNow();
            if (r.FechaServidor is not null)
            {
                _estado.RegistrarFechaServidor(f, r.FechaServidor.Value, t);
            }

            switch (r.Resultado)
            {
                case ResultadoFuente.Ok when r.Datos is not null:
                    _circuito.RegistrarExito(f);
                    _estado.RegistrarExito(f, t);
                    DatosIndicativo guardado = Filtrar(r.Datos with { Fuente = CatalogoFuentes.Nombre(f), ObtenidoEn = t, Aproximado = false }, cfg);
                    if (!cfg.ModoEstrictoCache)
                    {
                        await _cache.GuardarAsync(new EntradaCacheIndicativo(baseCall, f, guardado, false, t, t.AddDays(cfg.CaducidadDatosDias)), ct).ConfigureAwait(false);
                    }

                    _historial.Anotar(new ConsultaHistorial(baseCall, CatalogoFuentes.Nombre(f), t));
                    return new ResultadoConsultaIndicativo(EstadoConsultaIndicativo.Encontrado, guardado, CatalogoFuentes.Nombre(f), false, MotivoDegradacion.Ninguno, avisos, null, baseCall);

                case ResultadoFuente.NoEncontrado:
                    _circuito.RegistrarExito(f);
                    _estado.RegistrarExito(f, t);
                    respondieronNoExiste++;
                    if (!cfg.ModoEstrictoCache)
                    {
                        await _cache.GuardarAsync(new EntradaCacheIndicativo(baseCall, f, null, true, t, t.AddDays(cfg.CaducidadNegativoDias)), ct).ConfigureAwait(false);
                    }

                    break;

                case ResultadoFuente.CredencialesRechazadas:
                    _credencialesRechazadas[f] = true;
                    _estado.RegistrarError(f, t, r.Mensaje ?? "credenciales_rechazadas");
                    motivo = Peor(motivo, MotivoDegradacion.CredencialesRechazadas);
                    break;

                case ResultadoFuente.Limitado:
                    _limitador.RegistrarEspera(f, r.EsperaSugerida ?? TimeSpan.FromMinutes(1));
                    _estado.RegistrarError(f, t, r.Mensaje ?? "limite_del_servicio");
                    motivo = Peor(motivo, MotivoDegradacion.LimiteAlcanzado);
                    break;

                case ResultadoFuente.FormatoNoReconocido:
                    _circuito.MarcarFormatoNoReconocido(f);
                    _estado.MarcarFormatoNoReconocido(f, true);
                    _estado.RegistrarError(f, t, r.Mensaje ?? "formato_no_reconocido");
                    motivo = Peor(motivo, MotivoDegradacion.FormatoNoReconocido);
                    break;

                case ResultadoFuente.NoDisponible:
                    break;

                default:
                    _circuito.RegistrarFallo(f);
                    _estado.RegistrarError(f, t, r.Mensaje ?? "sin_respuesta");
                    motivo = Peor(motivo, MotivoDegradacion.SinConexion);
                    break;
            }
        }

        if (motivo == MotivoDegradacion.SinServicios && respondieronNoExiste > 0)
        {
            motivo = MotivoDegradacion.NoEncontradoEnServicios;
        }
        else if (motivo == MotivoDegradacion.SinServicios && alcanzadas > 0)
        {
            motivo = MotivoDegradacion.LimiteAlcanzado;
        }

        // Etapa 3: datos del prefijo
        DatosIndicativo? prefijo = DatosDePrefijo(baseCall, ahora);
        _historial.Anotar(new ConsultaHistorial(baseCall, prefijo is null ? "-" : "Prefijo", ahora));
        if (prefijo is null)
        {
            return new ResultadoConsultaIndicativo(EstadoConsultaIndicativo.NoEncontrado, null, string.Empty, false, motivo, avisos, reinicio, baseCall);
        }

        avisos.Add("datos_aproximados");
        return new ResultadoConsultaIndicativo(EstadoConsultaIndicativo.Aproximado, prefijo, "Prefijo", false, motivo, avisos, reinicio, baseCall);
    }

    private static MotivoDegradacion Peor(MotivoDegradacion actual, MotivoDegradacion nuevo)
    {
        static int Peso(MotivoDegradacion m) => m switch
        {
            MotivoDegradacion.CredencialesRechazadas => 6,
            MotivoDegradacion.LimiteAlcanzado => 5,
            MotivoDegradacion.FormatoNoReconocido => 4,
            MotivoDegradacion.SinConexion => 3,
            MotivoDegradacion.NoEncontradoEnServicios => 2,
            MotivoDegradacion.SinServicios => 1,
            _ => 0
        };

        return Peso(nuevo) > Peso(actual) ? nuevo : actual;
    }

    private static DatosIndicativo Filtrar(DatosIndicativo datos, AjustesServiciosLinea cfg) => cfg.GuardarDireccionQsl ? datos : datos.SinDatosPrivados();

    private async Task<RespuestaFuente<DatosIndicativo>> ConsultarConTiempoAsync(IFuenteIndicativos cliente, string indicativo, CancellationToken ct)
    {
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(EsperaMaximaServicio);
        try
        {
            return await cliente.ConsultarAsync(indicativo, limite.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return RespuestaFuente<DatosIndicativo>.Sin(ResultadoFuente.SinRespuesta, "tiempo_agotado");
        }
        catch (HttpRequestException)
        {
            return RespuestaFuente<DatosIndicativo>.Sin(ResultadoFuente.SinRespuesta, "sin_conexion");
        }
    }
}

/// <summary>Campos del contacto que el autocompletado puede rellenar.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="Localidad">Localidad.</param>
/// <param name="Pais">Pais.</param>
/// <param name="Cuadricula">Cuadricula.</param>
/// <param name="ZonaCq">Zona CQ.</param>
/// <param name="ZonaItu">Zona ITU.</param>
/// <param name="Isla">Isla.</param>
/// <param name="Estado">Estado o provincia.</param>
/// <param name="GestorQsl">Gestor de QSL.</param>
public sealed record CamposContacto(string? Nombre, string? Localidad, string? Pais, string? Cuadricula, string? ZonaCq, string? ZonaItu, string? Isla, string? Estado, string? GestorQsl);

/// <summary>Un campo que se puede rellenar.</summary>
/// <param name="Campo">Nombre del campo.</param>
/// <param name="Valor">Valor propuesto.</param>
public sealed record CambioPropuesto(string Campo, string Valor);

/// <summary>Un campo escrito por el usuario que difiere del dato consultado (nunca se cambia sin aceptacion).</summary>
/// <param name="Campo">Nombre del campo.</param>
/// <param name="ValorUsuario">Valor del usuario.</param>
/// <param name="ValorConsultado">Valor del servicio.</param>
public sealed record DiferenciaCampo(string Campo, string ValorUsuario, string ValorConsultado);

/// <summary>Propuesta de autocompletado.</summary>
/// <param name="Rellenables">Campos vacios que se pueden rellenar.</param>
/// <param name="Diferencias">Campos escritos que difieren.</param>
public sealed record PropuestaAutocompletado(IReadOnlyList<CambioPropuesto> Rellenables, IReadOnlyList<DiferenciaCampo> Diferencias);

/// <summary>Autocompletado al anotar un contacto: solo rellena campos vacios y con aceptacion del usuario.</summary>
public static class AutocompletadoContacto
{
    /// <summary>Campos admitidos.</summary>
    public static readonly IReadOnlyList<string> Campos = ["nombre", "localidad", "pais", "cuadricula", "zonaCq", "zonaItu", "isla", "estado", "gestorQsl"];

    /// <summary>Calcula que se puede rellenar y que difiere.</summary>
    /// <param name="actuales">Valores actuales del contacto.</param>
    /// <param name="datos">Datos consultados.</param>
    /// <returns>Propuesta.</returns>
    public static PropuestaAutocompletado Proponer(CamposContacto actuales, DatosIndicativo datos)
    {
        ArgumentNullException.ThrowIfNull(actuales);
        ArgumentNullException.ThrowIfNull(datos);
        List<CambioPropuesto> rellenar = [];
        List<DiferenciaCampo> dif = [];
        Evaluar("nombre", actuales.Nombre, datos.Nombre, rellenar, dif);
        Evaluar("localidad", actuales.Localidad, datos.Localidad, rellenar, dif);
        Evaluar("pais", actuales.Pais, datos.Pais, rellenar, dif);
        Evaluar("cuadricula", actuales.Cuadricula, datos.Cuadricula, rellenar, dif);
        Evaluar("zonaCq", actuales.ZonaCq, datos.ZonaCq?.ToString(System.Globalization.CultureInfo.InvariantCulture), rellenar, dif);
        Evaluar("zonaItu", actuales.ZonaItu, datos.ZonaItu?.ToString(System.Globalization.CultureInfo.InvariantCulture), rellenar, dif);
        Evaluar("isla", actuales.Isla, datos.Isla, rellenar, dif);
        Evaluar("estado", actuales.Estado, datos.Estado, rellenar, dif);
        Evaluar("gestorQsl", actuales.GestorQsl, datos.GestorQsl, rellenar, dif);
        return new PropuestaAutocompletado(rellenar, dif);
    }

    /// <summary>Aplica los campos aceptados: solo los que estaban vacios.</summary>
    /// <param name="actuales">Valores actuales.</param>
    /// <param name="propuesta">Propuesta calculada.</param>
    /// <param name="aceptados">Campos aceptados (nulo = todos los rellenables).</param>
    /// <returns>Valores resultantes (los escritos por el usuario no cambian nunca).</returns>
    public static CamposContacto Aplicar(CamposContacto actuales, PropuestaAutocompletado propuesta, IReadOnlyCollection<string>? aceptados = null)
    {
        ArgumentNullException.ThrowIfNull(actuales);
        ArgumentNullException.ThrowIfNull(propuesta);
        Dictionary<string, string> v = propuesta.Rellenables
            .Where(c => aceptados is null || aceptados.Contains(c.Campo, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(c => c.Campo, c => c.Valor, StringComparer.OrdinalIgnoreCase);
        return new CamposContacto(
            Rel(actuales.Nombre, v, "nombre"),
            Rel(actuales.Localidad, v, "localidad"),
            Rel(actuales.Pais, v, "pais"),
            Rel(actuales.Cuadricula, v, "cuadricula"),
            Rel(actuales.ZonaCq, v, "zonaCq"),
            Rel(actuales.ZonaItu, v, "zonaItu"),
            Rel(actuales.Isla, v, "isla"),
            Rel(actuales.Estado, v, "estado"),
            Rel(actuales.GestorQsl, v, "gestorQsl"));
    }

    private static string? Rel(string? actual, Dictionary<string, string> v, string campo) =>
        string.IsNullOrWhiteSpace(actual) && v.TryGetValue(campo, out string? nuevo) ? nuevo : actual;

    private static void Evaluar(string campo, string? actual, string? consultado, List<CambioPropuesto> rellenar, List<DiferenciaCampo> dif)
    {
        if (string.IsNullOrWhiteSpace(consultado))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(actual))
        {
            rellenar.Add(new CambioPropuesto(campo, consultado.Trim()));
        }
        else if (!string.Equals(actual.Trim(), consultado.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            dif.Add(new DiferenciaCampo(campo, actual.Trim(), consultado.Trim()));
        }
    }
}

/// <summary>Gestiona las credenciales de las fuentes: guardado cifrado, borrado con su cache y reinicio de sesiones.</summary>
public sealed class GestorCredencialesServiciosLinea
{
    /// <summary>Nombre del secreto de contrasena.</summary>
    public const string NombrePassword = "password";

    /// <summary>Nombre del secreto de la direccion del webhook.</summary>
    public const string NombreUrlWebhook = "url";

    /// <summary>Cuenta fija del webhook en el almacen.</summary>
    public const string CuentaWebhook = "webhook";

    private readonly IAlmacenCredenciales _almacen;
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly ICacheIndicativos _cache;
    private readonly IEnumerable<IFuenteIndicativos> _fuentes;
    private readonly ServicioConsultaIndicativos _consulta;
    private readonly InterruptorDeCircuito _circuito;

    /// <summary>Crea el gestor.</summary>
    /// <param name="almacen">Almacen cifrado.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="cache">Cache de indicativos.</param>
    /// <param name="fuentes">Clientes de indicativos.</param>
    /// <param name="consulta">Servicio de consulta.</param>
    /// <param name="circuito">Circuito.</param>
    public GestorCredencialesServiciosLinea(IAlmacenCredenciales almacen, IConfiguracionServiciosLinea configuracion, ICacheIndicativos cache, IEnumerable<IFuenteIndicativos> fuentes, ServicioConsultaIndicativos consulta, InterruptorDeCircuito circuito)
    {
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _fuentes = fuentes ?? throw new ArgumentNullException(nameof(fuentes));
        _consulta = consulta ?? throw new ArgumentNullException(nameof(consulta));
        _circuito = circuito ?? throw new ArgumentNullException(nameof(circuito));
    }

    /// <summary>Guarda las credenciales cifradas (el usuario va a la configuracion, la contrasena nunca).</summary>
    /// <param name="fuente">Fuente (Qrz, HamQth o Webhook).</param>
    /// <param name="cuenta">Usuario (ignorado para el webhook).</param>
    /// <param name="secreto">Contrasena, o direccion del webhook.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si se guardo.</returns>
    public async Task<bool> GuardarAsync(FuenteServicioLinea fuente, string? cuenta, string? secreto, CancellationToken ct = default)
    {
        ServicioExterno? servicio = CatalogoFuentes.ServicioDeCredenciales(fuente);
        if (servicio is null || string.IsNullOrWhiteSpace(secreto))
        {
            return false;
        }

        if (fuente == FuenteServicioLinea.Webhook)
        {
            await _almacen.GuardarAsync(servicio.Value, CuentaWebhook, NombreUrlWebhook, secreto.Trim(), ct).ConfigureAwait(false);
            return true;
        }

        if (string.IsNullOrWhiteSpace(cuenta))
        {
            return false;
        }

        await _almacen.GuardarAsync(servicio.Value, cuenta.Trim().ToUpperInvariant(), NombrePassword, secreto, ct).ConfigureAwait(false);
        AjustesServiciosLinea nueva = _configuracion.Actual.Clonar();
        if (fuente == FuenteServicioLinea.Qrz)
        {
            nueva.UsuarioQrz = cuenta.Trim().ToUpperInvariant();
        }
        else
        {
            nueva.UsuarioHamQth = cuenta.Trim().ToUpperInvariant();
        }

        await _configuracion.GuardarAsync(nueva, ct).ConfigureAwait(false);
        _consulta.LimpiarBloqueoCredenciales(fuente);
        _circuito.Reiniciar(fuente);
        CerrarSesion(fuente);
        return true;
    }

    /// <summary>Borra las credenciales de una fuente Y los datos en cache de esa fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas de cache borradas.</returns>
    public async Task<int> BorrarAsync(FuenteServicioLinea fuente, CancellationToken ct = default)
    {
        ServicioExterno? servicio = CatalogoFuentes.ServicioDeCredenciales(fuente);
        if (servicio is null)
        {
            return 0;
        }

        AjustesServiciosLinea cfg = _configuracion.Actual;
        if (fuente == FuenteServicioLinea.Webhook)
        {
            await _almacen.EliminarAsync(servicio.Value, CuentaWebhook, NombreUrlWebhook, ct).ConfigureAwait(false);
            return 0;
        }

        string cuenta = fuente == FuenteServicioLinea.Qrz ? cfg.UsuarioQrz : cfg.UsuarioHamQth;
        if (!string.IsNullOrWhiteSpace(cuenta))
        {
            await _almacen.EliminarAsync(servicio.Value, cuenta, NombrePassword, ct).ConfigureAwait(false);
        }

        CerrarSesion(fuente);
        return await _cache.BorrarPorFuenteAsync(fuente, ct).ConfigureAwait(false);
    }

    /// <summary>Indica si hay credenciales guardadas (nunca devuelve el valor).</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si existen.</returns>
    public async Task<bool> TieneAsync(FuenteServicioLinea fuente, CancellationToken ct = default)
    {
        ServicioExterno? servicio = CatalogoFuentes.ServicioDeCredenciales(fuente);
        if (servicio is null)
        {
            return false;
        }

        AjustesServiciosLinea cfg = _configuracion.Actual;
        if (fuente == FuenteServicioLinea.Webhook)
        {
            return !string.IsNullOrWhiteSpace(await _almacen.ObtenerAsync(servicio.Value, CuentaWebhook, NombreUrlWebhook, ct).ConfigureAwait(false));
        }

        string cuenta = fuente == FuenteServicioLinea.Qrz ? cfg.UsuarioQrz : cfg.UsuarioHamQth;
        return !string.IsNullOrWhiteSpace(cuenta) && !string.IsNullOrWhiteSpace(await _almacen.ObtenerAsync(servicio.Value, cuenta, NombrePassword, ct).ConfigureAwait(false));
    }

    private void CerrarSesion(FuenteServicioLinea fuente)
    {
        foreach (IFuenteIndicativos f in _fuentes.Where(x => x.Fuente == fuente))
        {
            (f as IFuenteConSesion)?.CerrarSesion();
        }
    }
}
