using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Memoria en proceso de lo que ya se envió a la Web: una huella por pareja (contacto, servicio). Se pierde al reiniciar, y
/// entonces se reenvía todo una vez (la Web es idempotente por el índice único (QsoId, Servicio)).
/// </summary>
/// <remarks>Registro DI: Singleton.</remarks>
public sealed class EstadoSincronizacionConfirmaciones
{
    private readonly ConcurrentDictionary<(Guid QsoId, ServicioExterno Servicio), string> _huellas = new();

    /// <summary>Fecha UTC del último ciclo que terminó sin errores de red, o null.</summary>
    public DateTimeOffset? UltimaSincronizacion { get; private set; }

    /// <summary>Fecha UTC del último intento (con o sin éxito), o null. La automatización lo usa para respetar el intervalo.</summary>
    public DateTimeOffset? UltimoIntento { get; private set; }

    /// <summary>Resultado del último ciclo, o null si no hubo ninguno.</summary>
    public ResultadoSincronizacionConfirmaciones? UltimoResultado { get; private set; }

    /// <summary>Número de estados recordados como ya enviados.</summary>
    public int Recordados => _huellas.Count;

    /// <summary>Indica si la huella guardada coincide con la dada.</summary>
    /// <param name="clave">Pareja contacto-servicio.</param>
    /// <param name="huella">Huella actual.</param>
    /// <returns>True si ya se envió exactamente ese estado.</returns>
    public bool YaEnviado((Guid QsoId, ServicioExterno Servicio) clave, string huella)
    {
        return _huellas.TryGetValue(clave, out string? guardada) && guardada == huella;
    }

    /// <summary>Indica si alguna vez se envió algo de esa pareja.</summary>
    /// <param name="clave">Pareja contacto-servicio.</param>
    /// <returns>True si hay huella.</returns>
    public bool TieneHuella((Guid QsoId, ServicioExterno Servicio) clave) => _huellas.ContainsKey(clave);

    /// <summary>Recuerda un estado como enviado.</summary>
    /// <param name="clave">Pareja contacto-servicio.</param>
    /// <param name="huella">Huella enviada.</param>
    public void Recordar((Guid QsoId, ServicioExterno Servicio) clave, string huella) => _huellas[clave] = huella;

    /// <summary>Olvida todo lo enviado (fuerza un reenvío completo).</summary>
    public void Olvidar() => _huellas.Clear();

    /// <summary>Anota el resultado de un ciclo.</summary>
    /// <param name="resultado">Resultado.</param>
    /// <param name="fecha">Fecha UTC.</param>
    /// <param name="completo">True si no hubo fallo de red.</param>
    public void Anotar(ResultadoSincronizacionConfirmaciones resultado, DateTimeOffset fecha, bool completo)
    {
        UltimoResultado = resultado;
        UltimoIntento = fecha;
        if (completo)
        {
            UltimaSincronizacion = fecha;
        }
    }
}

/// <summary>
/// Envía a la Web los estados de confirmación nuevos o cambiados (Fase 7 del PRP). Opcional y desactivado por defecto.
/// </summary>
/// <remarks>
/// <para>Solo viaja el estado (contacto, servicio, estado, fechas, motivo). Los contactos que la Web aún no tiene se reintentan en el
/// siguiente ciclo. Un fallo de red nunca lanza: queda en el resultado y los pendientes se conservan.</para>
/// </remarks>
public sealed class SincronizadorConfirmaciones : ISincronizadorConfirmaciones
{
    private readonly IRepositorioConfirmaciones _repositorio;
    private readonly IPuertaConfirmacionesWeb _puerta;
    private readonly IServicioConfiguracion _configuracion;
    private readonly EstadoSincronizacionConfirmaciones _estado;
    private readonly TimeProvider _tiempo;
    private readonly ILogger<SincronizadorConfirmaciones> _logger;
    private readonly RadioAficionado.Dominio.Demo.IServicioModoDemo? _demo;

    /// <summary>
    /// Crea el sincronizador.
    /// </summary>
    /// <param name="repositorio">Repositorio local de estados.</param>
    /// <param name="puerta">Salida hacia la Web.</param>
    /// <param name="configuracion">Configuración guardada (para saber si está activada).</param>
    /// <param name="estado">Memoria de lo ya enviado.</param>
    /// <param name="tiempo">Proveedor de tiempo.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="demo">Modo demo (opcional): en demo no sale nada hacia la Web.</param>
    public SincronizadorConfirmaciones(
        IRepositorioConfirmaciones repositorio,
        IPuertaConfirmacionesWeb puerta,
        IServicioConfiguracion configuracion,
        EstadoSincronizacionConfirmaciones estado,
        TimeProvider tiempo,
        ILogger<SincronizadorConfirmaciones> logger,
        RadioAficionado.Dominio.Demo.IServicioModoDemo? demo = null)
    {
        ArgumentNullException.ThrowIfNull(repositorio);
        ArgumentNullException.ThrowIfNull(puerta);
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(estado);
        ArgumentNullException.ThrowIfNull(tiempo);
        ArgumentNullException.ThrowIfNull(logger);

        _repositorio = repositorio;
        _puerta = puerta;
        _configuracion = configuracion;
        _estado = estado;
        _tiempo = tiempo;
        _logger = logger;
        _demo = demo;
    }

    /// <inheritdoc />
    public async Task<ResultadoSincronizacionConfirmaciones> SincronizarAsync(bool forzar, CancellationToken ct)
    {
        if (_demo?.EsSimulado == true)
        {
            return Terminar(new ResultadoSincronizacionConfirmaciones(true, 0, 0, 0, "Modo demo: no se envia nada a la Web."), true);
        }

        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        if (!completa.Confirmaciones.SincronizacionWeb.Activada)
        {
            return Terminar(new ResultadoSincronizacionConfirmaciones(true, 0, 0, 0, "Sincronización con la Web desactivada."), true);
        }

        if (!await _puerta.EstaConfiguradaAsync(ct).ConfigureAwait(false))
        {
            return Terminar(new ResultadoSincronizacionConfirmaciones(true, 0, 0, 0, "Falta la dirección de la Web o la clave de API."), true);
        }

        if (forzar)
        {
            _estado.Olvidar();
        }

        IReadOnlyList<RegistroConfirmacion> todos = await _repositorio.ObtenerTodosAsync(ct).ConfigureAwait(false);
        List<Candidato> candidatos = new();
        foreach (RegistroConfirmacion r in todos)
        {
            (Guid, ServicioExterno) clave = (r.QsoId, r.Servicio);
            string huella = CalcularHuella(r);
            bool novedad = r.Estado != EstadoConfirmacion.SinEnviar || _estado.TieneHuella(clave);
            if (novedad && !_estado.YaEnviado(clave, huella))
            {
                candidatos.Add(new Candidato(
                    new RegistroConfirmacionRemoto(r.QsoId, r.Servicio, r.Estado, r.FechaEnvio, r.FechaConfirmacion, r.Motivo),
                    clave,
                    huella));
            }
        }

        int enviados = 0;
        int aplicados = 0;
        int pendientes = 0;
        bool fallo = false;
        string mensaje = candidatos.Count == 0 ? "Sin novedades que enviar a la Web." : "Sincronización con la Web completada.";

        for (int inicio = 0; inicio < candidatos.Count; inicio += SincronizacionWebConfirmaciones.TamanoMaximoLote)
        {
            ct.ThrowIfCancellationRequested();
            int tamano = Math.Min(SincronizacionWebConfirmaciones.TamanoMaximoLote, candidatos.Count - inicio);
            List<Candidato> lote = candidatos.GetRange(inicio, tamano);

            try
            {
                RespuestaConfirmacionesWeb respuesta = await _puerta
                    .EnviarAsync(lote.Select(l => l.Foto).ToList(), ct)
                    .ConfigureAwait(false);
                HashSet<Guid> sinContacto = respuesta.SinContacto.ToHashSet();
                enviados += lote.Count;
                aplicados += respuesta.Aplicados;

                foreach (Candidato c in lote)
                {
                    if (sinContacto.Contains(c.Foto.QsoId))
                    {
                        pendientes++;
                    }
                    else
                    {
                        _estado.Recordar(c.Clave, c.Huella);
                    }
                }

                if (respuesta.Errores.Count > 0)
                {
                    _logger.LogWarning("La Web rechazó {Cantidad} estados de confirmación por datos no válidos.", respuesta.Errores.Count);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                // Sin la clave ni la dirección en el mensaje (Art. 6): solo el tipo de fallo.
                _logger.LogWarning("No se pudo sincronizar el estado de confirmaciones con la Web ({Tipo}).", ex.GetType().Name);
                pendientes += candidatos.Count - inicio;
                fallo = true;
                mensaje = "No se pudo contactar con la Web; los estados pendientes se reintentarán.";
                break;
            }
        }

        if (!fallo && pendientes > 0)
        {
            mensaje = "Algunos contactos aún no están en la Web; se reintentarán cuando se sincronice el logbook.";
        }

        return Terminar(new ResultadoSincronizacionConfirmaciones(false, enviados, aplicados, pendientes, mensaje), !fallo);
    }

    private ResultadoSincronizacionConfirmaciones Terminar(ResultadoSincronizacionConfirmaciones resultado, bool completo)
    {
        _estado.Anotar(resultado, _tiempo.GetUtcNow(), completo);
        return resultado;
    }

    private static string CalcularHuella(RegistroConfirmacion r)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{r.Estado}|{r.FechaEnvio:O}|{r.FechaConfirmacion:O}|{r.Motivo}");
    }

    private sealed record Candidato(RegistroConfirmacionRemoto Foto, (Guid, ServicioExterno) Clave, string Huella);
}
