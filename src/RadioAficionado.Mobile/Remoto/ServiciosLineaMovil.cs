using System.Text.Json;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Infraestructura.ServiciosLinea;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Lista obtenida de un servicio externo, con indicacion de si viene de la copia guardada en el telefono.</summary>
/// <typeparam name="T">Tipo de elemento.</typeparam>
/// <param name="Datos">Elementos.</param>
/// <param name="DeCopia">true si son los ultimos datos guardados porque la fuente no respondio.</param>
/// <param name="ObtenidoUtc">Momento en que se obtuvieron los datos.</param>
/// <param name="Resultado">Resultado de la fuente.</param>
public sealed record ListaExterna<T>(IReadOnlyList<T> Datos, bool DeCopia, DateTime? ObtenidoUtc, ResultadoFuente Resultado);

/// <summary>Resultado de la consulta de un indicativo.</summary>
/// <param name="Estado">Estado de la consulta.</param>
/// <param name="Datos">Datos (sin direccion ni correo) o null.</param>
public sealed record ResultadoConsultaIndicativoMovil(EstadoConsultaMovil Estado, DatosIndicativo? Datos);

/// <summary>Estado de una consulta de indicativo.</summary>
public enum EstadoConsultaMovil
{
    /// <summary>Datos exactos del servicio de la cuenta (QRZ o HamQTH desde la app de casa).</summary>
    Exacto,

    /// <summary>Solo los datos deducidos del prefijo (entidad, continente y zonas), sin conexion o sin servicio.</summary>
    Aproximado,

    /// <summary>El texto no es un indicativo valido.</summary>
    Invalido,

    /// <summary>Ni el servicio ni el prefijo conocen ese indicativo.</summary>
    NoEncontrado
}

/// <summary>Consulta de indicativos para el movil.</summary>
public interface IConsultaIndicativoMovil
{
    /// <summary>Consulta un indicativo: primero el servicio de la cuenta (por el servidor) y, si no esta disponible, el prefijo en local.</summary>
    /// <param name="indicativo">Indicativo escrito.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoConsultaIndicativoMovil> ConsultarAsync(string? indicativo, CancellationToken ct = default);
}

/// <summary>
/// Consulta de indicativos: el servidor (que guarda las credenciales de QRZ o HamQTH y respeta sus limites) responde en
/// <c>api/movil/servicios/indicativo/{base}</c>; el telefono nunca guarda ni envia contrasenas de esos servicios. Sin servidor, sin sesion o
/// sin la funcion en el servidor, se deduce del prefijo en local. La direccion postal y el correo se descartan siempre.
/// </summary>
public sealed class ConsultaIndicativoMovil : IConsultaIndicativoMovil
{
    private readonly IClienteApiMovil _api;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="api">Cliente de la API movil.</param>
    /// <param name="reloj">Reloj.</param>
    public ConsultaIndicativoMovil(IClienteApiMovil api, TimeProvider reloj)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <inheritdoc />
    public async Task<ResultadoConsultaIndicativoMovil> ConsultarAsync(string? indicativo, CancellationToken ct = default)
    {
        (bool valido, string baseCall, _) = ServicioConsultaIndicativos.Normalizar(indicativo);
        if (!valido)
        {
            return new ResultadoConsultaIndicativoMovil(EstadoConsultaMovil.Invalido, null);
        }

        ResultadoApi<DatosIndicativo> r = await _api.GetAsync<DatosIndicativo>("api/movil/servicios/indicativo/" + Uri.EscapeDataString(baseCall), ct).ConfigureAwait(false);
        if (r.Exito && r.Valor is not null)
        {
            return new ResultadoConsultaIndicativoMovil(r.Valor.Aproximado ? EstadoConsultaMovil.Aproximado : EstadoConsultaMovil.Exacto, r.Valor.SinDatosPrivados());
        }

        DatosIndicativo? prefijo = ServicioConsultaIndicativos.DatosDePrefijo(baseCall, _reloj.GetUtcNow());
        return prefijo is null
            ? new ResultadoConsultaIndicativoMovil(EstadoConsultaMovil.NoEncontrado, null)
            : new ResultadoConsultaIndicativoMovil(EstadoConsultaMovil.Aproximado, prefijo);
    }
}

/// <summary>Spots de activaciones (POTA y SOTA) y calendario de concursos para el movil, con copia local para usar sin conexion.</summary>
public interface IServiciosLineaMovil
{
    /// <summary>Spots de POTA y SOTA.</summary>
    /// <param name="forzar">true para ignorar el intervalo minimo entre consultas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Spots, mas recientes primero.</returns>
    Task<ListaExterna<SpotActivacion>> ObtenerSpotsAsync(bool forzar = false, CancellationToken ct = default);

    /// <summary>Calendario de concursos (WA7BNM).</summary>
    /// <param name="forzar">true para ignorar el intervalo minimo entre consultas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Concursos por fecha de inicio.</returns>
    Task<ListaExterna<EntradaCalendarioConcurso>> ObtenerConcursosAsync(bool forzar = false, CancellationToken ct = default);
}

/// <summary>
/// Implementacion que reutiliza los clientes publicos de POTA, SOTA y WA7BNM de la capa de infraestructura (sin cuenta ni credenciales).
/// Respeta un intervalo minimo entre consultas por fuente, guarda la ultima respuesta correcta en el telefono y la ofrece si la fuente falla.
/// </summary>
public sealed class ServiciosLineaMovil : IServiciosLineaMovil
{
    /// <summary>Intervalo minimo entre dos consultas a la misma fuente salvo que el usuario fuerce la actualizacion.</summary>
    public static readonly TimeSpan IntervaloMinimo = TimeSpan.FromSeconds(30);

    private const string ClaveSpots = "servicios-spots";
    private const string ClaveConcursos = "servicios-concursos";
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly IReadOnlyList<IFuenteSpotsActivaciones> _fuentesSpots;
    private readonly IClienteCalendarioConcursos _calendario;
    private readonly IAlmacenLocal _almacen;
    private readonly TimeProvider _reloj;
    private DateTime _ultimaSpots = DateTime.MinValue;
    private DateTime _ultimaConcursos = DateTime.MinValue;

    /// <summary>Crea el servicio con las fuentes indicadas.</summary>
    /// <param name="fuentesSpots">Fuentes de spots.</param>
    /// <param name="calendario">Fuente del calendario.</param>
    /// <param name="almacen">Almacen local para la copia.</param>
    /// <param name="reloj">Reloj.</param>
    public ServiciosLineaMovil(IEnumerable<IFuenteSpotsActivaciones> fuentesSpots, IClienteCalendarioConcursos calendario, IAlmacenLocal almacen, TimeProvider reloj)
    {
        _fuentesSpots = (fuentesSpots ?? throw new ArgumentNullException(nameof(fuentesSpots))).ToList();
        _calendario = calendario ?? throw new ArgumentNullException(nameof(calendario));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Crea el servicio con los clientes reales (cada uno con su propio cliente HTTP).</summary>
    /// <param name="almacen">Almacen local.</param>
    /// <param name="reloj">Reloj.</param>
    /// <returns>Servicio.</returns>
    public static ServiciosLineaMovil CrearReal(IAlmacenLocal almacen, TimeProvider reloj)
        => new(
            new IFuenteSpotsActivaciones[] { new ClientePotaSpots(new HttpClient()), new ClienteSotaSpots(new HttpClient()) },
            new ClienteCalendarioWa7bnm(new HttpClient(), reloj),
            almacen,
            reloj);

    /// <inheritdoc />
    public async Task<ListaExterna<SpotActivacion>> ObtenerSpotsAsync(bool forzar = false, CancellationToken ct = default)
    {
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        CopiaLista<SpotActivacion>? copia = LeerCopia<SpotActivacion>(ClaveSpots);
        if (!forzar && copia is not null && ahora - _ultimaSpots < IntervaloMinimo)
        {
            return new ListaExterna<SpotActivacion>(copia.Datos, false, copia.ObtenidoUtc, ResultadoFuente.Ok);
        }

        List<SpotActivacion> todos = new();
        ResultadoFuente peor = ResultadoFuente.Ok;
        int correctas = 0;
        foreach (IFuenteSpotsActivaciones fuente in _fuentesSpots)
        {
            RespuestaFuente<IReadOnlyList<SpotActivacion>> r = await fuente.ObtenerAsync(ct).ConfigureAwait(false);
            if (r.Resultado == ResultadoFuente.Ok && r.Datos is not null)
            {
                todos.AddRange(r.Datos);
                correctas++;
            }
            else
            {
                peor = r.Resultado;
            }
        }

        _ultimaSpots = ahora;
        if (correctas == 0)
        {
            return copia is null
                ? new ListaExterna<SpotActivacion>(Array.Empty<SpotActivacion>(), false, null, peor)
                : new ListaExterna<SpotActivacion>(copia.Datos, true, copia.ObtenidoUtc, peor);
        }

        List<SpotActivacion> ordenados = todos.OrderByDescending(s => s.Hora).Take(ServicioSpotsUnificados.Maximo).ToList();
        GuardarCopia(ClaveSpots, ordenados, ahora);
        return new ListaExterna<SpotActivacion>(ordenados, false, ahora, correctas == _fuentesSpots.Count ? ResultadoFuente.Ok : peor);
    }

    /// <inheritdoc />
    public async Task<ListaExterna<EntradaCalendarioConcurso>> ObtenerConcursosAsync(bool forzar = false, CancellationToken ct = default)
    {
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        CopiaLista<EntradaCalendarioConcurso>? copia = LeerCopia<EntradaCalendarioConcurso>(ClaveConcursos);
        if (!forzar && copia is not null && ahora - _ultimaConcursos < IntervaloMinimo)
        {
            return new ListaExterna<EntradaCalendarioConcurso>(copia.Datos, false, copia.ObtenidoUtc, ResultadoFuente.Ok);
        }

        RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> r = await _calendario.ObtenerAsync(ct).ConfigureAwait(false);
        _ultimaConcursos = ahora;
        if (r.Resultado == ResultadoFuente.Ok && r.Datos is not null)
        {
            List<EntradaCalendarioConcurso> ordenados = r.Datos.OrderBy(c => c.InicioUtc).ToList();
            GuardarCopia(ClaveConcursos, ordenados, ahora);
            return new ListaExterna<EntradaCalendarioConcurso>(ordenados, false, ahora, ResultadoFuente.Ok);
        }

        return copia is null
            ? new ListaExterna<EntradaCalendarioConcurso>(Array.Empty<EntradaCalendarioConcurso>(), false, null, r.Resultado)
            : new ListaExterna<EntradaCalendarioConcurso>(copia.Datos, true, copia.ObtenidoUtc, r.Resultado);
    }

    private CopiaLista<T>? LeerCopia<T>(string clave)
    {
        string? texto = _almacen.Leer(clave);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        try
        {
            CopiaLista<T>? copia = JsonSerializer.Deserialize<CopiaLista<T>>(texto, _json);
            return copia?.Datos is null ? null : copia;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void GuardarCopia<T>(string clave, List<T> datos, DateTime ahora)
        => _almacen.Guardar(clave, JsonSerializer.Serialize(new CopiaLista<T>(datos, ahora), _json));

    private sealed record CopiaLista<T>(List<T> Datos, DateTime ObtenidoUtc);
}
