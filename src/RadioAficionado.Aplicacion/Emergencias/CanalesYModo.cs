using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>
/// Canal de Winlink: deja el mensaje en la cola de salida del buzon de Winlink (<see cref="IEncoladorCorreo"/>) y refleja su estado. Nunca transmite por su
/// cuenta: el envio real por radio o Internet lo hace una sesion de Winlink que el usuario inicia (con sus propias protecciones y avisos).
/// Traduccion de estados: en cola a en curso, enviado a entregado, error a fallido.
/// </summary>
public sealed class CanalWinlink : ICanalDeEnvio
{
    /// <summary>Identificador del canal.</summary>
    public const string IdCanal = "winlink";

    private readonly Func<IEncoladorCorreo?> _encolador;
    private readonly IConfiguracionEmergencias _configuracion;

    /// <summary>Crea el canal.</summary>
    /// <param name="encolador">Proveedor del encolador (nulo si el modulo de Winlink no esta disponible).</param>
    /// <param name="configuracion">Configuracion.</param>
    public CanalWinlink(Func<IEncoladorCorreo?> encolador, IConfiguracionEmergencias configuracion)
    {
        _encolador = encolador ?? throw new ArgumentNullException(nameof(encolador));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <inheritdoc />
    public string Id => IdCanal;

    /// <inheritdoc />
    public TipoCanalEnvio Tipo => TipoCanalEnvio.Automatico;

    /// <inheritdoc />
    public bool EsReal => true;

    /// <inheritdoc />
    public Task<DisponibilidadCanal> ConsultarDisponibilidadAsync(CancellationToken ct = default)
    {
        if (_encolador() is null)
        {
            return Task.FromResult(new DisponibilidadCanal(false, "winlink_no_disponible", "revisar_modulo_winlink"));
        }

        if (_configuracion.Actual.DestinosWinlink.Count == 0)
        {
            return Task.FromResult(new DisponibilidadCanal(false, "sin_destinos", "configurar_destinos_winlink"));
        }

        return Task.FromResult(new DisponibilidadCanal(true));
    }

    /// <inheritdoc />
    public async Task<ResultadoEnvioCanal> EnviarAsync(SolicitudEnvioCanal solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        IEncoladorCorreo? encolador = _encolador();
        if (encolador is null)
        {
            return new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "winlink_no_disponible");
        }

        IReadOnlyList<string> destinos = _configuracion.Actual.DestinosWinlink;
        if (destinos.Count == 0)
        {
            return new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "sin_destinos");
        }

        string asunto = (solicitud.Mensaje.Ejercicio ? "[EJERCICIO] " : string.Empty) + "[EMG] " + solicitud.Mensaje.FormularioCodigo + " #" + solicitud.Mensaje.Numero;
        if (asunto.Length > 80)
        {
            asunto = asunto[..80];
        }

        try
        {
            Guid local = await encolador.EncolarAsync(destinos, asunto, SobreIntercambioEmergencias.Componer(solicitud.Mensaje, solicitud.Texto), "emergencias", ct).ConfigureAwait(false);
            return new ResultadoEnvioCanal(ResultadoEnvio.Aceptado, Referencia: local.ToString("N", CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "no_encolado");
        }
    }

    /// <inheritdoc />
    public async Task<EstadoEntregaCanal> ConfirmarAsync(string referencia, CancellationToken ct = default)
    {
        IEncoladorCorreo? encolador = _encolador();
        if (encolador is null || !Guid.TryParseExact(referencia, "N", out Guid local))
        {
            return EstadoEntregaCanal.Desconocido;
        }

        EstadoEncolado estado = await encolador.ConsultarAsync(local, ct).ConfigureAwait(false);
        if (!estado.Existe)
        {
            return EstadoEntregaCanal.Desconocido;
        }

        return estado.Estado switch
        {
            EstadoMensajeCorreo.Enviado => EstadoEntregaCanal.Entregado,
            EstadoMensajeCorreo.Error => EstadoEntregaCanal.Fallido,
            _ => EstadoEntregaCanal.EnCurso
        };
    }
}

/// <summary>Puente con los mensajes APRS por radio (lo implementa el Servicio sobre la bandeja de mensajes de packet; toda transmision pasa por el controlador de transmision y el coordinador de PTT).</summary>
public interface IPuenteAprsEmergencias
{
    /// <summary>Disponibilidad actual (enlace con el TNC y transmision activada con el aviso legal aceptado).</summary>
    /// <returns>Disponibilidad con causa y accion.</returns>
    DisponibilidadCanal Disponibilidad();

    /// <summary>Envia un mensaje APRS corto.</summary>
    /// <param name="destinatario">Destinatario (indicativo con variante).</param>
    /// <param name="texto">Texto (se recorta a 67 caracteres).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificador del mensaje APRS o el codigo del error.</returns>
    Task<(string? Id, string? Error)> EnviarAsync(string destinatario, string texto, CancellationToken ct = default);

    /// <summary>Estado de entrega (acuse) de un mensaje APRS enviado.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>Estado.</returns>
    EstadoEntregaCanal Estado(string id);
}

/// <summary>
/// Canal de APRS por radio: envia un resumen corto (maximo 67 caracteres: numero, formulario y una frase) al destinatario configurado. Los formularios con datos
/// personales (bienestar) solo envian el numero y el formulario. La entrega se confirma cuando el destinatario devuelve el acuse. Esta desactivado por defecto y
/// no transmite nada por si mismo: la transmision la autoriza y registra el controlador de transmision de packet.
/// </summary>
public sealed class CanalAprs : ICanalDeEnvio
{
    /// <summary>Identificador del canal.</summary>
    public const string IdCanal = "aprs";

    /// <summary>Maximo de caracteres de un mensaje APRS.</summary>
    public const int MaximoCaracteres = 67;

    private static readonly string[] _camposResumen = ["asunto", "mensaje", "texto", "lugar", "descripcion", "tipo_recurso", "actividades"];
    private readonly Func<IPuenteAprsEmergencias?> _puente;
    private readonly IConfiguracionEmergencias _configuracion;

    /// <summary>Crea el canal.</summary>
    /// <param name="puente">Proveedor del puente (nulo si packet no esta disponible).</param>
    /// <param name="configuracion">Configuracion.</param>
    public CanalAprs(Func<IPuenteAprsEmergencias?> puente, IConfiguracionEmergencias configuracion)
    {
        _puente = puente ?? throw new ArgumentNullException(nameof(puente));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <inheritdoc />
    public string Id => IdCanal;

    /// <inheritdoc />
    public TipoCanalEnvio Tipo => TipoCanalEnvio.Automatico;

    /// <inheritdoc />
    public bool EsReal => true;

    /// <inheritdoc />
    public Task<DisponibilidadCanal> ConsultarDisponibilidadAsync(CancellationToken ct = default)
    {
        IPuenteAprsEmergencias? puente = _puente();
        if (puente is null)
        {
            return Task.FromResult(new DisponibilidadCanal(false, "packet_no_disponible", "revisar_modulo_packet"));
        }

        if (string.IsNullOrWhiteSpace(_configuracion.Actual.DestinoAprs))
        {
            return Task.FromResult(new DisponibilidadCanal(false, "sin_destino_aprs", "configurar_destino_aprs"));
        }

        return Task.FromResult(puente.Disponibilidad());
    }

    /// <inheritdoc />
    public async Task<ResultadoEnvioCanal> EnviarAsync(SolicitudEnvioCanal solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        IPuenteAprsEmergencias? puente = _puente();
        if (puente is null)
        {
            return new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "packet_no_disponible");
        }

        string destino = _configuracion.Actual.DestinoAprs.Trim();
        if (destino.Length == 0)
        {
            return new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "sin_destino_aprs");
        }

        (string? id, string? error) = await puente.EnviarAsync(destino, Resumen(solicitud.Mensaje), ct).ConfigureAwait(false);
        return id is null
            ? new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: error ?? "fallo_aprs")
            : new ResultadoEnvioCanal(ResultadoEnvio.Aceptado, Referencia: id);
    }

    /// <inheritdoc />
    public Task<EstadoEntregaCanal> ConfirmarAsync(string referencia, CancellationToken ct = default)
    {
        IPuenteAprsEmergencias? puente = _puente();
        return Task.FromResult(puente is null || string.IsNullOrWhiteSpace(referencia) ? EstadoEntregaCanal.Desconocido : puente.Estado(referencia));
    }

    /// <summary>Resumen de un mensaje para APRS (maximo 67 caracteres, sin datos personales en formularios de bienestar).</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <returns>Texto.</returns>
    public static string Resumen(MensajeEmergencia mensaje)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        string cabecera = (mensaje.Ejercicio ? "EJERCICIO " : string.Empty) + "EMG #" + mensaje.Numero + " " + mensaje.FormularioCodigo;
        string frase = string.Empty;
        if (!string.Equals(mensaje.FormularioCodigo, "BIENESTAR", StringComparison.Ordinal))
        {
            foreach (string clave in _camposResumen)
            {
                if (mensaje.Campos.TryGetValue(clave, out string? valor) && !string.IsNullOrWhiteSpace(valor))
                {
                    frase = valor.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    break;
                }
            }
        }

        string completo = frase.Length > 0 ? cabecera + ": " + frase : cabecera;
        return completo.Length > MaximoCaracteres ? completo[..MaximoCaracteres] : completo;
    }
}

/// <summary>Estado de los modos del modulo.</summary>
/// <param name="Emergencia">Modo emergencia activo.</param>
/// <param name="Ejercicio">Modo ejercicio activo.</param>
/// <param name="AvisoAceptado">Aviso de uso aceptado.</param>
/// <param name="TareasSuspendidas">Tareas secundarias suspendidas ahora.</param>
/// <param name="TemaModoEmergencia">Tema de interfaz del modo emergencia.</param>
/// <param name="MantenerPantallaEncendida">Si se pide mantener la pantalla encendida.</param>
public sealed record EstadoModos(bool Emergencia, bool Ejercicio, bool AvisoAceptado, IReadOnlyList<string> TareasSuspendidas, string TemaModoEmergencia, bool MantenerPantallaEncendida);

/// <summary>
/// Modo emergencia (pantalla simplificada, alto contraste, tareas secundarias suspendidas: DX cluster, PSK Reporter, sincronizacion con la web, IA y propagacion;
/// nunca la cola, el autoguardado ni los canales) y modo ejercicio (todo lo que se crea queda marcado y no sale por un canal real sin confirmacion expresa).
/// </summary>
public sealed class ServicioModoEmergencia
{
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly IControlTareasSecundarias? _tareas;
    private readonly ILogger<ServicioModoEmergencia>? _logger;
    private readonly SemaphoreSlim _cambio = new(1, 1);
    private IReadOnlyList<string> _suspendidas = Array.Empty<string>();

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="tareas">Control de tareas secundarias (opcional).</param>
    /// <param name="logger">Registro.</param>
    public ServicioModoEmergencia(IConfiguracionEmergencias configuracion, IControlTareasSecundarias? tareas = null, ILogger<ServicioModoEmergencia>? logger = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _tareas = tareas;
        _logger = logger;
    }

    /// <summary>Estado actual.</summary>
    public EstadoModos Estado
    {
        get
        {
            ConfiguracionEmergencias c = _configuracion.Actual;
            return new EstadoModos(c.ModoEmergenciaActivo, c.ModoEjercicioActivo, c.AvisoAceptado, _suspendidas, c.TemaModoEmergencia, c.MantenerPantallaEncendida);
        }
    }

    /// <summary>Registra que el usuario acepto el aviso de uso y legal.</summary>
    /// <returns>Tarea.</returns>
    public Task AceptarAvisoAsync()
    {
        ConfiguracionEmergencias copia = _configuracion.Copiar();
        copia.AvisoAceptado = true;
        _configuracion.Guardar(copia);
        return Task.CompletedTask;
    }

    /// <summary>Activa el modo emergencia (exige el aviso aceptado) y suspende las tareas secundarias si esta configurado.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado resultante.</returns>
    public async Task<EstadoModos> ActivarEmergenciaAsync(CancellationToken ct = default)
    {
        await _cambio.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_configuracion.Actual.AvisoAceptado)
            {
                throw new ErrorEmergenciasException("aviso_no_aceptado", "Antes de usar el modo emergencia hay que aceptar el aviso de uso.");
            }

            ConfiguracionEmergencias copia = _configuracion.Copiar();
            copia.ModoEmergenciaActivo = true;
            _configuracion.Guardar(copia);
            if (copia.SuspenderTareasSecundarias && _tareas is not null && _suspendidas.Count == 0)
            {
                try
                {
                    _suspendidas = await _tareas.SuspenderAsync(ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger?.LogWarning("No se pudieron suspender las tareas secundarias ({Tipo}); el modo emergencia sigue activo.", ex.GetType().Name);
                }
            }

            return Estado;
        }
        finally
        {
            _cambio.Release();
        }
    }

    /// <summary>Desactiva el modo emergencia y restaura las tareas suspendidas.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado resultante.</returns>
    public async Task<EstadoModos> DesactivarEmergenciaAsync(CancellationToken ct = default)
    {
        await _cambio.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ConfiguracionEmergencias copia = _configuracion.Copiar();
            copia.ModoEmergenciaActivo = false;
            _configuracion.Guardar(copia);
            if (_tareas is not null && _suspendidas.Count > 0)
            {
                try
                {
                    await _tareas.RestaurarAsync(ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger?.LogWarning("No se pudieron restaurar las tareas secundarias ({Tipo}).", ex.GetType().Name);
                }

                _suspendidas = Array.Empty<string>();
            }

            return Estado;
        }
        finally
        {
            _cambio.Release();
        }
    }

    /// <summary>Activa o desactiva el modo ejercicio.</summary>
    /// <param name="activo">Valor.</param>
    /// <returns>Estado resultante.</returns>
    public Task<EstadoModos> EstablecerEjercicioAsync(bool activo)
    {
        ConfiguracionEmergencias copia = _configuracion.Copiar();
        copia.ModoEjercicioActivo = activo;
        _configuracion.Guardar(copia);
        return Task.FromResult(Estado);
    }
}

/// <summary>Aviso de retencion: un incidente cerrado hace mas dias de los configurados.</summary>
/// <param name="Incidente">Incidente.</param>
/// <param name="Cierre">Fecha del cierre.</param>
/// <param name="Dias">Dias transcurridos.</param>
/// <param name="Ejercicio">Si es de ejercicio.</param>
public sealed record AvisoRetencion(string Incidente, DateTimeOffset Cierre, int Dias, bool Ejercicio);

/// <summary>
/// Retencion y purga. Pasado el plazo configurado solo se AVISA y se ofrece exportar y purgar: nada se borra solo. La purga exige que el usuario confirme el
/// recuento que vio, nunca borra mensajes pendientes o en envio ni sesiones abiertas, y el ejercicio se purga por separado de los datos reales.
/// </summary>
public sealed class ServicioRetencion
{
    private readonly IRepositorioEmergencias _repositorio;
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioRetencion(IRepositorioEmergencias repositorio, IConfiguracionEmergencias configuracion, TimeProvider? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Incidentes cerrados cuyo plazo de retencion vencio.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Avisos (puede estar vacia).</returns>
    public async Task<IReadOnlyList<AvisoRetencion>> ObtenerAvisosAsync(CancellationToken ct = default)
    {
        int plazo = Math.Max(1, _configuracion.Actual.RetencionDias);
        DateTimeOffset ahora = _reloj.GetUtcNow();
        List<AvisoRetencion> avisos = new();
        foreach ((string incidente, DateTimeOffset cierre, bool ejercicio) in await _repositorio.ListarIncidentesCerradosAsync(ct).ConfigureAwait(false))
        {
            int dias = (int)(ahora - cierre).TotalDays;
            if (dias >= plazo)
            {
                avisos.Add(new AvisoRetencion(incidente, cierre, dias, ejercicio));
            }
        }

        return avisos;
    }

    /// <summary>Cuenta lo que se borraria con un criterio (sin borrar nada).</summary>
    /// <param name="criterio">Criterio.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Recuento.</returns>
    public Task<RecuentoPurga> ContarAsync(CriterioPurga criterio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(criterio);
        return _repositorio.ContarPurgaAsync(criterio, ct);
    }

    /// <summary>Purga lo que cumple el criterio, solo si el usuario confirma el recuento que le mostro la pantalla.</summary>
    /// <param name="criterio">Criterio.</param>
    /// <param name="totalConfirmado">Total de elementos que el usuario vio y confirmo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Recuento de lo borrado.</returns>
    public async Task<RecuentoPurga> PurgarAsync(CriterioPurga criterio, int totalConfirmado, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(criterio);
        RecuentoPurga actual = await _repositorio.ContarPurgaAsync(criterio, ct).ConfigureAwait(false);
        if (actual.Total != totalConfirmado)
        {
            throw new ErrorEmergenciasException("recuento_distinto", "El recuento cambio desde que se mostro: revise y confirme de nuevo.", actual.Total.ToString(CultureInfo.InvariantCulture));
        }

        return actual.Total == 0 ? actual : await _repositorio.PurgarAsync(criterio, ct).ConfigureAwait(false);
    }
}

/// <summary>Lee el buzon de Winlink buscando mensajes de emergencia entrantes (los que traen el bloque de datos) y los guarda sin duplicar.</summary>
public sealed class RecepcionDesdeCorreo
{
    private readonly Func<IRepositorioCorreo?> _correo;
    private readonly ServicioMensajesEmergencia _mensajes;
    private readonly HashSet<Guid> _procesados = new();
    private readonly object _cerrojo = new();

    /// <summary>Crea la recepcion.</summary>
    /// <param name="correo">Proveedor del repositorio de correo (nulo si Winlink no esta disponible).</param>
    /// <param name="mensajes">Servicio de mensajes.</param>
    public RecepcionDesdeCorreo(Func<IRepositorioCorreo?> correo, ServicioMensajesEmergencia mensajes)
    {
        _correo = correo ?? throw new ArgumentNullException(nameof(correo));
        _mensajes = mensajes ?? throw new ArgumentNullException(nameof(mensajes));
    }

    /// <summary>Revisa los ultimos correos de la entrada y guarda los mensajes de emergencia nuevos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de mensajes nuevos guardados.</returns>
    public async Task<int> ProcesarEntradaAsync(CancellationToken ct = default)
    {
        IRepositorioCorreo? correo = _correo();
        if (correo is null)
        {
            return 0;
        }

        int nuevos = 0;
        foreach (ResumenMensajeCorreo resumen in await correo.ListarAsync(CarpetaCorreo.Entrada, 0, 50, ct).ConfigureAwait(false))
        {
            lock (_cerrojo)
            {
                if (!_procesados.Add(resumen.Id))
                {
                    continue;
                }
            }

            MensajeCorreo? completo = await correo.ObtenerAsync(resumen.Id, ct).ConfigureAwait(false);
            if (completo is null || !SobreIntercambioEmergencias.TryLeer(completo.Cuerpo, out MensajeEmergencia? entrante) || entrante is null)
            {
                continue;
            }

            try
            {
                if (await _mensajes.RecibirAsync(entrante, CanalWinlink.IdCanal, ct).ConfigureAwait(false))
                {
                    nuevos++;
                }
            }
            catch (ErrorEmergenciasException)
            {
                // Un mensaje con campos invalidos o de un formulario que no tenemos no frena al resto.
            }
        }

        return nuevos;
    }
}
