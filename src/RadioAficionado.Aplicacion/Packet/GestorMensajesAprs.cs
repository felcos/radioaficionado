using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Packet;

/// <summary>Resultado de enviar o reintentar un mensaje APRS.</summary>
/// <param name="Mensaje">Mensaje (null si no se pudo crear).</param>
/// <param name="Error">Codigo del error de validacion (<c>destinatario_invalido</c>, <c>texto_vacio</c>), o null.</param>
/// <param name="Transmision">Resultado de la primera transmision.</param>
public sealed record ResultadoEnvioMensaje(MensajeAprsSaliente? Mensaje, string? Error, ResultadoTransmision? Transmision);

/// <summary>
/// Gestor de mensajes APRS con confirmacion: numera los mensajes, espera la confirmacion, reintenta con espera creciente y deja el estado
/// visible (enviando, confirmado, sin confirmar, rechazado). Confirma los mensajes que llegan para el usuario y avisa.
/// </summary>
/// <remarks>
/// <para>Una transmision denegada (por ejemplo, la transmision esta desactivada) NO cuenta como intento: el mensaje queda "no transmitido" con el
/// motivo y puede reintentarse a mano; si la denegacion es temporal (reserva de otra funcion, PTT ocupado, limite por minuto) se aplaza sin gastar intento.</para>
/// <para>Los mensajes llegan por radio y por Internet: una confirmacion de cualquier fuente cierra el mensaje.</para>
/// </remarks>
public sealed class GestorMensajesAprs
{
    private readonly IEmisorAprs _emisor;
    private readonly IAlmacenMensajesAprs _almacen;
    private readonly Func<ConfiguracionPacket> _configuracion;
    private readonly Func<IdentificadorAprs?> _propio;
    private readonly TimeProvider _reloj;
    private readonly ILogger<GestorMensajesAprs>? _logger;
    private readonly object _cerrojo = new();
    private readonly SemaphoreSlim _cerrojoProceso = new(1, 1);
    private ContenidoMensajesAprs _contenido;

    /// <summary>Crea el gestor.</summary>
    /// <param name="emisor">Emisor de informacion APRS por radio.</param>
    /// <param name="almacen">Almacen de la bandeja.</param>
    /// <param name="configuracion">Configuracion vigente (reintentos).</param>
    /// <param name="propio">Identificador propio (indicativo con variante), o null si falta el indicativo.</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    /// <param name="logger">Registro opcional.</param>
    public GestorMensajesAprs(
        IEmisorAprs emisor,
        IAlmacenMensajesAprs almacen,
        Func<ConfiguracionPacket> configuracion,
        Func<IdentificadorAprs?> propio,
        TimeProvider? reloj = null,
        ILogger<GestorMensajesAprs>? logger = null)
    {
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _propio = propio ?? throw new ArgumentNullException(nameof(propio));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _contenido = _almacen.Cargar();
    }

    /// <summary>Se dispara cuando un mensaje saliente cambia de estado o se crea.</summary>
    public event Action<MensajeAprsSaliente>? MensajeSalienteCambiado;

    /// <summary>Se dispara cuando llega un mensaje dirigido al usuario (o un boletin).</summary>
    public event Action<MensajeAprsEntrante>? MensajeRecibido;

    /// <summary>Mensajes salientes, del mas reciente al mas antiguo.</summary>
    /// <returns>Lista.</returns>
    public IReadOnlyList<MensajeAprsSaliente> Salientes()
    {
        lock (_cerrojo)
        {
            return _contenido.Salientes.OrderByDescending(m => m.CreadoUtc).Select(Copiar).ToList().AsReadOnly();
        }
    }

    /// <summary>Mensajes entrantes, del mas reciente al mas antiguo.</summary>
    /// <returns>Lista.</returns>
    public IReadOnlyList<MensajeAprsEntrante> Entrantes()
    {
        lock (_cerrojo)
        {
            return _contenido.Entrantes.OrderByDescending(m => m.FechaUtc).ToList().AsReadOnly();
        }
    }

    /// <summary>Numero de mensajes entrantes dirigidos al usuario sin leer.</summary>
    /// <returns>Cantidad.</returns>
    public int SinLeer()
    {
        lock (_cerrojo)
        {
            return _contenido.Entrantes.Count(m => !m.Leido && !m.EsBoletin);
        }
    }

    /// <summary>Marca como leidos todos los mensajes entrantes.</summary>
    public void MarcarLeidos()
    {
        lock (_cerrojo)
        {
            foreach (MensajeAprsEntrante m in _contenido.Entrantes)
            {
                m.Leido = true;
            }

            GuardarLocked();
        }
    }

    /// <summary>
    /// Crea un mensaje saliente con su numero de seguimiento y lo transmite por primera vez.
    /// </summary>
    /// <param name="destinatario">Destinatario (indicativo con variante o nombre libre).</param>
    /// <param name="texto">Texto (se recorta a 67 caracteres).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con el mensaje y el resultado de la primera transmision.</returns>
    public async Task<ResultadoEnvioMensaje> EnviarAsync(string destinatario, string texto, CancellationToken ct = default)
    {
        if (!IdentificadorAprs.TryParse(destinatario, out IdentificadorAprs? id) || id.Repetido)
        {
            return new ResultadoEnvioMensaje(null, "destinatario_invalido", null);
        }

        string limpio = ConstructorPaquetesAprs.LimpiarTexto(texto);
        if (limpio.Length == 0)
        {
            return new ResultadoEnvioMensaje(null, "texto_vacio", null);
        }

        if (limpio.Length > ConstructorPaquetesAprs.MaximoTextoMensaje)
        {
            limpio = limpio[..ConstructorPaquetesAprs.MaximoTextoMensaje];
        }

        MensajeAprsSaliente mensaje;
        lock (_cerrojo)
        {
            _contenido.UltimoNumero = _contenido.UltimoNumero >= 99999 ? 1 : _contenido.UltimoNumero + 1;
            mensaje = new MensajeAprsSaliente
            {
                Numero = _contenido.UltimoNumero.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Destinatario = id.Texto,
                Texto = limpio,
                CreadoUtc = _reloj.GetUtcNow().UtcDateTime,
                Estado = EstadoMensajeAprs.Enviando
            };
            _contenido.Salientes.Add(mensaje);
            Recortar();
            GuardarLocked();
        }

        ResultadoTransmision resultado = await TransmitirIntentoAsync(mensaje, esReintento: false, ct).ConfigureAwait(false);
        return new ResultadoEnvioMensaje(Copiar(mensaje), null, resultado);
    }

    /// <summary>
    /// Reintenta a mano un mensaje que quedo sin confirmar o sin transmitir: empieza de nuevo con todos sus intentos.
    /// </summary>
    /// <param name="id">Identificador del mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado, o null si el mensaje no existe.</returns>
    public async Task<ResultadoEnvioMensaje?> ReintentarAsync(string id, CancellationToken ct = default)
    {
        MensajeAprsSaliente? mensaje;
        lock (_cerrojo)
        {
            mensaje = _contenido.Salientes.FirstOrDefault(m => m.Id == id);
            if (mensaje is null)
            {
                return null;
            }

            mensaje.Intentos = 0;
            mensaje.Estado = EstadoMensajeAprs.Enviando;
            mensaje.Detalle = null;
            GuardarLocked();
        }

        ResultadoTransmision resultado = await TransmitirIntentoAsync(mensaje, esReintento: false, ct).ConfigureAwait(false);
        return new ResultadoEnvioMensaje(Copiar(mensaje), null, resultado);
    }

    /// <summary>Cancela un mensaje que esta enviandose.</summary>
    /// <param name="id">Identificador del mensaje.</param>
    /// <returns>True si existia y estaba enviandose.</returns>
    public bool Cancelar(string id)
    {
        MensajeAprsSaliente? mensaje;
        lock (_cerrojo)
        {
            mensaje = _contenido.Salientes.FirstOrDefault(m => m.Id == id);
            if (mensaje is null || mensaje.Estado != EstadoMensajeAprs.Enviando)
            {
                return false;
            }

            mensaje.Estado = EstadoMensajeAprs.Cancelado;
            mensaje.ProximoIntentoUtc = null;
            GuardarLocked();
        }

        Avisar(mensaje);
        return true;
    }

    /// <summary>
    /// Procesa un paquete recibido de cualquier fuente: asocia confirmaciones y rechazos a los mensajes enviados y, si es un mensaje
    /// para el usuario, lo guarda, avisa y envia la confirmacion.
    /// </summary>
    /// <param name="paquete">Paquete recibido.</param>
    /// <param name="mensaje">Mensaje interpretado del paquete.</param>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task ProcesarRecibidoAsync(PaqueteAprs paquete, MensajeAprsInterpretado mensaje, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        ArgumentNullException.ThrowIfNull(mensaje);
        IdentificadorAprs? propio = _propio();
        string origen = paquete.Ssid is null or 0 ? paquete.Origen.Valor : paquete.Origen.Valor + "-" + paquete.Ssid.Value;

        if (mensaje.Tipo == TipoMensajeAprs.Boletin)
        {
            GuardarEntrante(origen, mensaje, paquete.Fuente, esBoletin: true);
            return;
        }

        if (propio is null || !string.Equals(mensaje.Destinatario.Texto, propio.Texto, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (mensaje.Tipo is TipoMensajeAprs.Confirmacion or TipoMensajeAprs.Rechazo)
        {
            MensajeAprsSaliente? afectado;
            lock (_cerrojo)
            {
                afectado = _contenido.Salientes.FirstOrDefault(m =>
                    m.Estado == EstadoMensajeAprs.Enviando
                    && string.Equals(m.Numero, mensaje.NumeroConfirmado, StringComparison.Ordinal)
                    && string.Equals(m.Destinatario, origen, StringComparison.OrdinalIgnoreCase));
                if (afectado is null)
                {
                    // La confirmacion puede llegar tras agotar los intentos: se acepta igualmente si aun consta como sin confirmar.
                    afectado = _contenido.Salientes.FirstOrDefault(m =>
                        m.Estado == EstadoMensajeAprs.SinConfirmar
                        && string.Equals(m.Numero, mensaje.NumeroConfirmado, StringComparison.Ordinal)
                        && string.Equals(m.Destinatario, origen, StringComparison.OrdinalIgnoreCase));
                }

                if (afectado is not null)
                {
                    afectado.Estado = mensaje.Tipo == TipoMensajeAprs.Confirmacion ? EstadoMensajeAprs.Confirmado : EstadoMensajeAprs.Rechazado;
                    afectado.ProximoIntentoUtc = null;
                    GuardarLocked();
                }
            }

            if (afectado is not null)
            {
                Avisar(afectado);
            }

            return;
        }

        bool nuevo = GuardarEntrante(origen, mensaje, paquete.Fuente, esBoletin: false);
        if (mensaje.Numero is not null)
        {
            // Se confirma siempre, tambien las repeticiones: si el remitente repite es porque no oyo la confirmacion anterior.
            string informacion = ConstructorPaquetesAprs.Confirmacion(new IdentificadorAprs(paquete.Origen.Valor, paquete.Ssid ?? 0), mensaje.Numero);
            ResultadoTransmision resultado = await _emisor.EnviarAsync(informacion, OrigenTransmision.Mensaje, "confirmacion de mensaje " + mensaje.Numero, ct: ct).ConfigureAwait(false);
            if (!resultado.Transmitida)
            {
                _logger?.LogInformation("No se pudo confirmar el mensaje recibido: {Motivo}", resultado.Motivo);
            }
        }

        _ = nuevo;
    }

    /// <summary>
    /// Procesa los vencimientos: reintenta los mensajes cuyo plazo llego y marca "sin confirmar" los que agotaron los intentos.
    /// Lo llama una tarea de fondo cada pocos segundos.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Numero de mensajes tocados.</returns>
    public async Task<int> ProcesarVencimientosAsync(CancellationToken ct = default)
    {
        await _cerrojoProceso.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
            int maximo = Math.Max(1, _configuracion().Mensajes.MaximoIntentos);
            List<MensajeAprsSaliente> vencidos;
            List<MensajeAprsSaliente> agotados = new();
            lock (_cerrojo)
            {
                vencidos = _contenido.Salientes
                    .Where(m => m.Estado == EstadoMensajeAprs.Enviando && m.ProximoIntentoUtc is { } p && p <= ahora)
                    .ToList();
                foreach (MensajeAprsSaliente m in vencidos.Where(m => m.Intentos >= maximo).ToList())
                {
                    m.Estado = EstadoMensajeAprs.SinConfirmar;
                    m.ProximoIntentoUtc = null;
                    agotados.Add(m);
                    vencidos.Remove(m);
                }

                if (agotados.Count > 0)
                {
                    GuardarLocked();
                }
            }

            foreach (MensajeAprsSaliente m in agotados)
            {
                Avisar(m);
            }

            foreach (MensajeAprsSaliente m in vencidos)
            {
                await TransmitirIntentoAsync(m, esReintento: true, ct).ConfigureAwait(false);
            }

            return agotados.Count + vencidos.Count;
        }
        finally
        {
            _cerrojoProceso.Release();
        }
    }

    private async Task<ResultadoTransmision> TransmitirIntentoAsync(MensajeAprsSaliente mensaje, bool esReintento, CancellationToken ct)
    {
        string informacion = ConstructorPaquetesAprs.Mensaje(
            IdentificadorAprs.TryParse(mensaje.Destinatario, out IdentificadorAprs? d) ? d : new IdentificadorAprs(mensaje.Destinatario),
            mensaje.Texto,
            mensaje.Numero);

        ResultadoTransmision resultado = await _emisor.EnviarAsync(
            informacion,
            OrigenTransmision.Mensaje,
            (esReintento ? "reintento" : "envio") + " de mensaje " + mensaje.Numero + " a " + mensaje.Destinatario,
            ct: ct).ConfigureAwait(false);

        ConfiguracionMensajesAprs c = _configuracion().Mensajes;
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        lock (_cerrojo)
        {
            if (mensaje.Estado is EstadoMensajeAprs.Confirmado or EstadoMensajeAprs.Rechazado or EstadoMensajeAprs.Cancelado)
            {
                // Se confirmo o cancelo mientras se transmitia: no se toca.
                GuardarLocked();
                return resultado;
            }

            if (resultado.Transmitida)
            {
                mensaje.Intentos++;
                mensaje.UltimoIntentoUtc = ahora;
                mensaje.Detalle = null;
                mensaje.Estado = EstadoMensajeAprs.Enviando;
                double espera = Math.Min(c.EsperaInicialSegundos * Math.Pow(2, mensaje.Intentos - 1), c.EsperaMaximaSegundos);
                mensaje.ProximoIntentoUtc = ahora + TimeSpan.FromSeconds(espera);
            }
            else if (resultado.Motivo is MotivoDenegacionTransmision.Reservada or MotivoDenegacionTransmision.PttOcupado or MotivoDenegacionTransmision.LimiteDeTasa or MotivoDenegacionTransmision.SinEnlace && esReintento)
            {
                // Denegacion temporal: se aplaza sin gastar el intento.
                mensaje.Detalle = resultado.Detalle;
                mensaje.ProximoIntentoUtc = ahora + TimeSpan.FromSeconds(15);
            }
            else
            {
                mensaje.Estado = EstadoMensajeAprs.NoTransmitido;
                mensaje.Detalle = resultado.Detalle ?? resultado.Motivo.ToString();
                mensaje.ProximoIntentoUtc = null;
            }

            GuardarLocked();
        }

        Avisar(mensaje);
        return resultado;
    }

    private bool GuardarEntrante(string origen, MensajeAprsInterpretado mensaje, FuentePaquete fuente, bool esBoletin)
    {
        MensajeAprsEntrante? nuevo = null;
        lock (_cerrojo)
        {
            DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
            bool repetido = _contenido.Entrantes.Any(m =>
                string.Equals(m.Origen, origen, StringComparison.OrdinalIgnoreCase)
                && m.Texto == mensaje.Texto
                && (mensaje.Numero is null ? esBoletin : m.Numero == mensaje.Numero)
                && ahora - m.FechaUtc < (esBoletin ? TimeSpan.FromMinutes(30) : TimeSpan.FromHours(24)));
            if (repetido)
            {
                return false;
            }

            nuevo = new MensajeAprsEntrante
            {
                FechaUtc = ahora,
                Origen = origen,
                Texto = mensaje.Texto,
                Numero = mensaje.Numero,
                Fuente = fuente,
                EsBoletin = esBoletin
            };
            _contenido.Entrantes.Add(nuevo);
            Recortar();
            GuardarLocked();
        }

        try
        {
            MensajeRecibido?.Invoke(nuevo);
        }
        catch (Exception excepcion)
        {
            _logger?.LogError(excepcion, "Error en un suscriptor de MensajeRecibido");
        }

        return true;
    }

    private void Recortar()
    {
        int maximo = Math.Max(10, _configuracion().Mensajes.MaximoMensajesGuardados);
        while (_contenido.Salientes.Count > maximo)
        {
            MensajeAprsSaliente? viejo = _contenido.Salientes.Where(m => m.Estado != EstadoMensajeAprs.Enviando).OrderBy(m => m.CreadoUtc).FirstOrDefault();
            if (viejo is null)
            {
                break;
            }

            _contenido.Salientes.Remove(viejo);
        }

        while (_contenido.Entrantes.Count > maximo)
        {
            _contenido.Entrantes.RemoveAt(0);
        }
    }

    private void GuardarLocked()
    {
        try
        {
            _almacen.Guardar(_contenido);
        }
        catch (Exception excepcion) when (excepcion is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning("No se pudo guardar la bandeja de mensajes APRS: {Tipo}", excepcion.GetType().Name);
        }
    }

    private void Avisar(MensajeAprsSaliente mensaje)
    {
        try
        {
            MensajeSalienteCambiado?.Invoke(Copiar(mensaje));
        }
        catch (Exception excepcion)
        {
            _logger?.LogError(excepcion, "Error en un suscriptor de MensajeSalienteCambiado");
        }
    }

    private static MensajeAprsSaliente Copiar(MensajeAprsSaliente m)
    {
        return new MensajeAprsSaliente
        {
            Id = m.Id,
            Numero = m.Numero,
            Destinatario = m.Destinatario,
            Texto = m.Texto,
            Estado = m.Estado,
            Intentos = m.Intentos,
            CreadoUtc = m.CreadoUtc,
            UltimoIntentoUtc = m.UltimoIntentoUtc,
            ProximoIntentoUtc = m.ProximoIntentoUtc,
            Detalle = m.Detalle
        };
    }
}
