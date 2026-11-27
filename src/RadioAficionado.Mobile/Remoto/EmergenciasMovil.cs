using System.Text;
using System.Text.Json;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>
/// Campo de un formulario de emergencia del movil. Envuelve el <see cref="CampoFormulario"/> de la definicion de fabrica del Servicio
/// (misma fuente: <see cref="FormulariosDeFabrica"/>), de modo que identificadores, tipos, obligatoriedad, opciones y limites son EXACTAMENTE
/// los que la estacion de casa valida.
/// </summary>
/// <param name="Definicion">Campo de la definicion compartida.</param>
public sealed record CampoFormularioMovil(CampoFormulario Definicion)
{
    /// <summary>Longitud por defecto de los campos sin limite propio (fecha, hora, numero, indicativo, telefono...).</summary>
    public const int MaximoPorDefecto = 40;

    /// <summary>Identificador estable del campo (tambien clave del valor).</summary>
    public string Id => Definicion.Id;

    /// <summary>Tipo de campo.</summary>
    public TipoCampoFormulario Tipo => Definicion.Tipo;

    /// <summary>true si no puede quedar vacio.</summary>
    public bool Obligatorio => Definicion.Obligatorio;

    /// <summary>true para texto largo.</summary>
    public bool Multilinea => Definicion.Tipo == TipoCampoFormulario.TextoLargo;

    /// <summary>Longitud maxima.</summary>
    public int Maximo => Definicion.LongitudMaxima ?? MaximoPorDefecto;

    /// <summary>Grupo visual (opcional).</summary>
    public string? Grupo => Definicion.Grupo;

    /// <summary>Valores permitidos si es de lista o casilla (null si es texto libre). La casilla admite <c>true</c> y <c>false</c>.</summary>
    public IReadOnlyList<string>? Opciones => Definicion.Tipo switch
    {
        TipoCampoFormulario.Seleccion => Definicion.Opciones.Select(o => o.Valor).ToList(),
        TipoCampoFormulario.Casilla => new[] { "true", "false" },
        _ => null
    };

    /// <summary>Clave de la ayuda de formato del tipo (null si el tipo no necesita ayuda).</summary>
    public string? ClaveSugerencia => Definicion.Tipo switch
    {
        TipoCampoFormulario.Numero => "emerg.hint.numero",
        TipoCampoFormulario.Fecha => "emerg.hint.fecha",
        TipoCampoFormulario.Hora => "emerg.hint.hora",
        TipoCampoFormulario.FechaHora => "emerg.hint.fechahora",
        TipoCampoFormulario.Indicativo => "emerg.hint.indicativo",
        TipoCampoFormulario.Telefono => "emerg.hint.telefono",
        _ => null
    };

    /// <summary>Etiqueta en un idioma (cae al espanol y, si falta, al identificador).</summary>
    /// <param name="idioma">es o en.</param>
    /// <returns>Texto.</returns>
    public string Etiqueta(string idioma) => Traducir(Definicion.Etiqueta, idioma, Definicion.Id);

    /// <summary>Texto de un valor de lista en un idioma.</summary>
    /// <param name="valor">Valor estable.</param>
    /// <param name="idioma">es o en.</param>
    /// <returns>Texto traducido.</returns>
    public string EtiquetaOpcion(string valor, string idioma)
    {
        if (Definicion.Tipo == TipoCampoFormulario.Casilla)
        {
            return TextosMovil.De(valor == "true" ? "emerg.op.si" : "emerg.op.no", idioma) ?? valor;
        }

        OpcionCampo? opcion = Definicion.Opciones.FirstOrDefault(o => string.Equals(o.Valor, valor, StringComparison.Ordinal));
        return opcion is null ? valor : Traducir(opcion.Etiqueta, idioma, valor);
    }

    internal static string Traducir(IReadOnlyDictionary<string, string> textos, string idioma, string alternativa)
    {
        if (textos.TryGetValue(idioma, out string? t) && !string.IsNullOrWhiteSpace(t))
        {
            return t;
        }

        return textos.TryGetValue("es", out string? es) && !string.IsNullOrWhiteSpace(es) ? es : alternativa;
    }
}

/// <summary>Formulario de emergencia del movil: envuelve la <see cref="DefinicionFormulario"/> de fabrica del Servicio.</summary>
/// <param name="Definicion">Definicion compartida.</param>
public sealed record FormularioEmergenciaMovil(DefinicionFormulario Definicion)
{
    /// <summary>Codigo estable (el mismo que en el Servicio local).</summary>
    public string Codigo => Definicion.Codigo;

    /// <summary>Campos, en el orden de la definicion.</summary>
    public IReadOnlyList<CampoFormularioMovil> Campos { get; } = Definicion.Campos.Select(c => new CampoFormularioMovil(c)).ToList();

    /// <summary>Titulo en un idioma.</summary>
    /// <param name="idioma">es o en.</param>
    /// <returns>Texto.</returns>
    public string Titulo(string idioma) => CampoFormularioMovil.Traducir(Definicion.Titulo, idioma, Definicion.Codigo);

    /// <summary>Descripcion en un idioma.</summary>
    /// <param name="idioma">es o en.</param>
    /// <returns>Texto.</returns>
    public string Descripcion(string idioma) => CampoFormularioMovil.Traducir(Definicion.Descripcion, idioma, string.Empty);
}

/// <summary>
/// Catalogo de formularios de emergencia del movil (inmutable). NO tiene definiciones propias: se deriva de <see cref="FormulariosDeFabrica"/>
/// (la misma fuente que usa el Servicio), asi el movil nunca se desalinea de lo que la estacion de casa acepta.
/// </summary>
public static class FormulariosEmergenciaMovil
{
    /// <summary>Codigos de fabrica que ofrece el movil (ICS-309 lo genera el Servicio a partir de una red; no se escribe a mano).</summary>
    public static readonly IReadOnlyList<string> CodigosOfrecidos = new[] { "ICS-213", "CHECKIN", "BIENESTAR", "DANOS", "ICS-213RR", "ICS-214", "ICS-205", "RADIOGRAMA" };

    /// <summary>Formularios disponibles.</summary>
    public static IReadOnlyList<FormularioEmergenciaMovil> Todos { get; } = Construir();

    private static IReadOnlyList<FormularioEmergenciaMovil> Construir()
    {
        IReadOnlyList<DefinicionFormulario> fabrica = FormulariosDeFabrica.Crear();
        return CodigosOfrecidos
            .Select(codigo => fabrica.First(d => string.Equals(d.Codigo, codigo, StringComparison.Ordinal)))
            .Select(d => new FormularioEmergenciaMovil(d))
            .ToList();
    }

    /// <summary>Busca un formulario por su codigo.</summary>
    /// <param name="codigo">Codigo.</param>
    /// <returns>Formulario o null.</returns>
    public static FormularioEmergenciaMovil? Buscar(string? codigo)
        => Todos.FirstOrDefault(f => string.Equals(f.Codigo, codigo, StringComparison.Ordinal));

    /// <summary>Quita caracteres de control (salvo saltos de linea en campos largos), recorta y limita la longitud. Nunca interpreta el texto.</summary>
    /// <param name="texto">Texto escrito.</param>
    /// <param name="maximo">Longitud maxima.</param>
    /// <param name="multilinea">true si se admiten saltos de linea.</param>
    /// <returns>Texto saneado.</returns>
    public static string Sanear(string? texto, int maximo, bool multilinea)
    {
        StringBuilder sb = new();
        foreach (char c in texto ?? string.Empty)
        {
            if (!char.IsControl(c) || (multilinea && c == '\n'))
            {
                sb.Append(c);
            }
        }

        string limpio = sb.ToString().Trim();
        return limpio.Length > maximo ? limpio[..maximo] : limpio;
    }

    /// <summary>
    /// Valida y sanea los valores de un formulario con las MISMAS reglas que la estacion de casa (<see cref="ValidadorMensajeEmergencia"/>, modo completo):
    /// obligatorios, formato de fecha, hora, numero, indicativo, telefono y casilla, rango y opciones de lista.
    /// </summary>
    /// <param name="formulario">Formulario.</param>
    /// <param name="valores">Valores por identificador de campo.</param>
    /// <param name="saneados">Valores saneados (solo campos conocidos y no vacios).</param>
    /// <returns>Errores con el codigo estable del servidor (<c>obligatorio</c>, <c>formato_fecha</c>...); vacia si es valido.</returns>
    public static IReadOnlyList<ErrorCampoMensaje> ValidarDetallado(FormularioEmergenciaMovil formulario, IReadOnlyDictionary<string, string> valores, out Dictionary<string, string> saneados)
    {
        ArgumentNullException.ThrowIfNull(formulario);
        ArgumentNullException.ThrowIfNull(valores);
        saneados = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (CampoFormularioMovil campo in formulario.Campos)
        {
            valores.TryGetValue(campo.Id, out string? crudo);
            string valor = Sanear(crudo, campo.Maximo, campo.Multilinea);
            if (valor.Length > 0)
            {
                saneados[campo.Id] = valor;
            }
        }

        return ValidadorMensajeEmergencia.Validar(formulario.Definicion, saneados, completo: true);
    }

    /// <summary>Valida y sanea los valores de un formulario (ver <see cref="ValidarDetallado"/>).</summary>
    /// <param name="formulario">Formulario.</param>
    /// <param name="valores">Valores por identificador de campo.</param>
    /// <param name="saneados">Valores saneados (solo campos conocidos y no vacios).</param>
    /// <returns>Identificadores de los campos con error.</returns>
    public static IReadOnlyList<string> Validar(FormularioEmergenciaMovil formulario, IReadOnlyDictionary<string, string> valores, out Dictionary<string, string> saneados)
    {
        IReadOnlyList<ErrorCampoMensaje> errores = ValidarDetallado(formulario, valores, out saneados);
        return errores.Select(e => e.CampoId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();
    }
}

/// <summary>Estado de un mensaje en la cola del movil.</summary>
public enum EstadoMensajeCola
{
    /// <summary>Guardado en el telefono, esperando conexion o turno de envio.</summary>
    Pendiente,

    /// <summary>Recibido por el servidor.</summary>
    Enviado,

    /// <summary>Se agotaron los reintentos o el servidor lo rechazo: hay que revisarlo.</summary>
    Fallido,

    /// <summary>Cancelado por el usuario.</summary>
    Cancelado
}

/// <summary>Mensaje de emergencia guardado en el telefono.</summary>
/// <param name="Id">Identificador unico (el servidor lo usa para no duplicar el mensaje si se reenvia).</param>
/// <param name="Formulario">Codigo del formulario.</param>
/// <param name="Campos">Valores saneados.</param>
/// <param name="CreadoUtc">Momento de creacion en el telefono (UTC).</param>
/// <param name="Estado">Estado.</param>
/// <param name="Intentos">Intentos fallidos con respuesta del servidor.</param>
/// <param name="EnviadoUtc">Momento de la entrega.</param>
/// <param name="Error">Codigo del ultimo error.</param>
public sealed record MensajeEmergenciaMovil(
    Guid Id,
    string Formulario,
    Dictionary<string, string> Campos,
    DateTime CreadoUtc,
    EstadoMensajeCola Estado,
    int Intentos,
    DateTime? EnviadoUtc,
    string? Error);

/// <summary>Cuerpo que se envia al servidor por cada mensaje.</summary>
/// <param name="Id">Identificador unico.</param>
/// <param name="Formulario">Formulario.</param>
/// <param name="Campos">Valores.</param>
/// <param name="CreadoUtc">Creacion en el telefono.</param>
/// <param name="Origen">Siempre "movil".</param>
public sealed record EnvioMensajeEmergenciaDto(Guid Id, string Formulario, IReadOnlyDictionary<string, string> Campos, DateTime CreadoUtc, string Origen);

/// <summary>Resumen de una pasada por la cola.</summary>
/// <param name="Enviados">Mensajes entregados en esta pasada.</param>
/// <param name="Pendientes">Pendientes tras la pasada.</param>
/// <param name="Fallidos">Marcados como fallidos en esta pasada.</param>
/// <param name="Detenida">Estado que detuvo la pasada (sin red, sin sesion...), o null si se recorrio entera.</param>
public sealed record ResultadoColaEmergencia(int Enviados, int Pendientes, int Fallidos, EstadoApi? Detenida);

/// <summary>
/// Cola de mensajes de emergencia en el telefono: se guardan en el almacen local ANTES de enviarse, se reintentan al recuperar la
/// conexion, un mensaje se envia una sola vez (por su identificador) y los borradores se autoguardan. Funciona sin conexion ni sesion.
/// </summary>
public sealed class ColaEmergenciasMovil
{
    /// <summary>Intentos con respuesta del servidor antes de marcar el mensaje como fallido.</summary>
    public const int MaximoIntentos = 5;

    /// <summary>Mensajes que se conservan (se descartan antes los enviados y cancelados mas antiguos).</summary>
    public const int MaximoGuardados = 200;

    private const string ClaveCola = "cola-emergencias";
    private const string ClaveBorrador = "borrador-emergencia";
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly IAlmacenLocal _almacen;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _candado = new(1, 1);
    // M9 (auditoria 2026-11-27): protege la lista (Encolar, Cancelar, Reintentar, la fusion de InicializarAsync y la pasada de envio mutan _mensajes
    // desde hilos distintos). Es distinto de _candado, que serializa las pasadas de red y no debe tomarse en las mutaciones cortas.
    private readonly object _datos = new();
    private readonly ProtectorDatosMovil? _protector;
    private bool _escrituraBloqueada;
    private List<MensajeEmergenciaMovil> _mensajes;
    private bool _cargaPendiente;

    /// <summary>Se produce al cambiar la cola.</summary>
    public event Action? Cambiado;

    /// <summary>
    /// true si el fichero de la cola esta cifrado y no se ha podido abrir (clave del almacen seguro ausente o distinta). H5 (auditoria 2026-11-27):
    /// el fichero se conserva intacto (copia en <c>cola-emergencias.ilegible</c>), no se sobrescribe y los mensajes nuevos viven solo en memoria
    /// hasta recuperar la clave. La interfaz debe avisar al usuario.
    /// </summary>
    public bool DatosIlegibles => _escrituraBloqueada;

    /// <summary>Crea la cola y carga lo guardado (cola vacia si el archivo falta o esta danado).</summary>
    /// <param name="almacen">Almacen local.</param>
    /// <param name="reloj">Reloj.</param>
    public ColaEmergenciasMovil(IAlmacenLocal almacen, TimeProvider reloj)
        : this(almacen, reloj, null)
    {
    }

    /// <summary>
    /// Crea la cola con cifrado en reposo. Hasta que se llama a <see cref="InicializarAsync"/> la clave no esta disponible: lo que se
    /// encole antes se conserva en memoria y se escribe (ya cifrado) al inicializar; lo cifrado en disco se lee en ese momento.
    /// </summary>
    /// <param name="almacen">Almacen local.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="protector">Protector de datos (null = sin cifrado).</param>
    public ColaEmergenciasMovil(IAlmacenLocal almacen, TimeProvider reloj, ProtectorDatosMovil? protector)
    {
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _protector = protector;
        _mensajes = Cargar();
    }

    /// <summary>true si la cola se ha creado con un protector de datos (hay que llamar a <see cref="InicializarAsync"/>).</summary>
    public bool UsaProtector => _protector is not null;

    /// <summary>true si la cola y el borrador se guardan cifrados (protector con clave).</summary>
    public bool Cifrada => _protector is { Activo: true };

    /// <summary>
    /// Obtiene la clave de cifrado del almacen seguro, lee la cola cifrada, la fusiona con lo encolado entretanto y la vuelve a guardar
    /// cifrada (esto tambien migra una cola antigua en claro). Sin protector no hace nada. Es idempotente.
    /// </summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task InicializarAsync(CancellationToken ct = default)
    {
        if (_protector is null)
        {
            return;
        }

        bool eraInicializado = _protector.Inicializado;
        // H5: si ya hay una cola cifrada en disco, el protector NO debe generar una clave nueva si el almacen no devuelve la anterior.
        await _protector.InicializarAsync(() => ProtectorDatosMovil.EstaProtegido(_almacen.Leer(ClaveCola)), ct).ConfigureAwait(false);
        if (eraInicializado && !_cargaPendiente)
        {
            return;
        }

        List<MensajeEmergenciaMovil> leidos = Cargar();
        lock (_datos)
        {
            _cargaPendiente = false;
            HashSet<Guid> conocidos = leidos.Select(m => m.Id).ToHashSet();
            List<MensajeEmergenciaMovil> fusion = new(leidos);
            fusion.AddRange(_mensajes.Where(m => !conocidos.Contains(m.Id)));
            _mensajes = fusion;
            Guardar();
        }
    }

    /// <summary>Mensajes, del mas reciente al mas antiguo.</summary>
    public IReadOnlyList<MensajeEmergenciaMovil> Mensajes
    {
        get
        {
            lock (_datos)
            {
                return _mensajes.OrderByDescending(m => m.CreadoUtc).ToList();
            }
        }
    }

    /// <summary>Mensajes pendientes de enviar.</summary>
    public int Pendientes
    {
        get
        {
            lock (_datos)
            {
                return _mensajes.Count(m => m.Estado == EstadoMensajeCola.Pendiente);
            }
        }
    }

    private List<MensajeEmergenciaMovil> Cargar()
    {
        string? texto = _almacen.Leer(ClaveCola);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new List<MensajeEmergenciaMovil>();
        }

        if (_protector is not null && ProtectorDatosMovil.EstaProtegido(texto))
        {
            if (!_protector.Inicializado)
            {
                _cargaPendiente = true;
                return new List<MensajeEmergenciaMovil>();
            }

            string protegido = texto;
            texto = _protector.Desproteger(protegido);
            if (string.IsNullOrWhiteSpace(texto))
            {
                // H5: no se da por vacia una cola que existe pero no se puede abrir. Se guarda una copia y se bloquea la escritura sobre ella.
                _almacen.Guardar(ClaveCola + ".ilegible", protegido);
                _escrituraBloqueada = true;
                return new List<MensajeEmergenciaMovil>();
            }

            _escrituraBloqueada = false;
        }

        try
        {
            List<MensajeEmergenciaMovil>? lista = JsonSerializer.Deserialize<List<MensajeEmergenciaMovil>>(texto, _json);
            return lista?.Where(m => m is not null && m.Campos is not null && FormulariosEmergenciaMovil.Buscar(m.Formulario) is not null).ToList() ?? new List<MensajeEmergenciaMovil>();
        }
        catch (JsonException)
        {
            return new List<MensajeEmergenciaMovil>();
        }
    }

    private void Guardar()
    {
        if (_mensajes.Count > MaximoGuardados)
        {
            List<MensajeEmergenciaMovil> sobrantes = _mensajes
                .Where(m => m.Estado is EstadoMensajeCola.Enviado or EstadoMensajeCola.Cancelado)
                .OrderBy(m => m.CreadoUtc)
                .Take(_mensajes.Count - MaximoGuardados)
                .ToList();
            foreach (MensajeEmergenciaMovil m in sobrantes)
            {
                _mensajes.Remove(m);
            }
        }

        // Con protector sin inicializar no se escribe (se perderia lo cifrado que aun no se ha leido): se escribe al inicializar.
        if (!_escrituraBloqueada && (_protector is null || _protector.Inicializado))
        {
            string json = JsonSerializer.Serialize(_mensajes, _json);
            _almacen.Guardar(ClaveCola, _protector is null ? json : _protector.Proteger(json));
        }

        Cambiado?.Invoke();
    }

    /// <summary>Guarda un mensaje en la cola (ya validado y saneado) y lo deja pendiente de envio.</summary>
    /// <param name="formulario">Codigo del formulario.</param>
    /// <param name="camposSaneados">Valores saneados.</param>
    /// <returns>Mensaje guardado.</returns>
    public MensajeEmergenciaMovil Encolar(string formulario, IReadOnlyDictionary<string, string> camposSaneados)
    {
        if (FormulariosEmergenciaMovil.Buscar(formulario) is null)
        {
            throw new ArgumentException("Formulario desconocido.", nameof(formulario));
        }

        MensajeEmergenciaMovil mensaje = new(Guid.NewGuid(), formulario, new Dictionary<string, string>(camposSaneados, StringComparer.Ordinal),
            _reloj.GetUtcNow().UtcDateTime, EstadoMensajeCola.Pendiente, 0, null, null);
        lock (_datos)
        {
            _mensajes.Add(mensaje);
            Guardar();
        }

        return mensaje;
    }

    /// <summary>Cancela un mensaje que aun no se ha enviado.</summary>
    /// <param name="id">Mensaje.</param>
    /// <returns>true si se cancelo.</returns>
    public bool Cancelar(Guid id)
    {
        lock (_datos)
        {
            int indice = _mensajes.FindIndex(m => m.Id == id && m.Estado is EstadoMensajeCola.Pendiente or EstadoMensajeCola.Fallido);
            if (indice < 0)
            {
                return false;
            }

            _mensajes[indice] = _mensajes[indice] with { Estado = EstadoMensajeCola.Cancelado };
            Guardar();
            return true;
        }
    }

    /// <summary>Devuelve un mensaje fallido a pendiente con los intentos a cero.</summary>
    /// <param name="id">Mensaje.</param>
    /// <returns>true si se reabrio.</returns>
    public bool Reintentar(Guid id)
    {
        lock (_datos)
        {
            int indice = _mensajes.FindIndex(m => m.Id == id && m.Estado == EstadoMensajeCola.Fallido);
            if (indice < 0)
            {
                return false;
            }

            _mensajes[indice] = _mensajes[indice] with { Estado = EstadoMensajeCola.Pendiente, Intentos = 0, Error = null };
            Guardar();
            return true;
        }
    }

    /// <summary>
    /// Envia los pendientes en orden de creacion. Sin red, sin sesion, sin funcion en el servidor o con limite de uso la pasada se detiene
    /// y los mensajes siguen pendientes (sin gastar intentos). Un 409 se toma como "ya recibido". Solo hay una pasada a la vez.
    /// </summary>
    /// <param name="api">Cliente de la API movil.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen.</returns>
    public async Task<ResultadoColaEmergencia> ProcesarAsync(IClienteApiMovil api, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(api);
        if (!await _candado.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return new ResultadoColaEmergencia(0, Pendientes, 0, null);
        }

        int enviados = 0;
        int fallidos = 0;
        EstadoApi? detenida = null;
        try
        {
            List<MensajeEmergenciaMovil> aEnviar;
            lock (_datos)
            {
                aEnviar = _mensajes.Where(m => m.Estado == EstadoMensajeCola.Pendiente).OrderBy(m => m.CreadoUtc).ToList();
            }

            foreach (MensajeEmergenciaMovil original in aEnviar)
            {
                EnvioMensajeEmergenciaDto cuerpo = new(original.Id, original.Formulario, original.Campos, original.CreadoUtc, "movil");
                ResultadoApi<object> r = await api.PostAsync<object>("api/movil/emergencias/mensajes", cuerpo, ct).ConfigureAwait(false);
                lock (_datos)
                {
                    int indice = _mensajes.FindIndex(m => m.Id == original.Id);
                    if (indice < 0 || _mensajes[indice].Estado != EstadoMensajeCola.Pendiente)
                    {
                        continue;
                    }

                    if (r.Estado is EstadoApi.Ok or EstadoApi.Conflicto)
                    {
                        _mensajes[indice] = _mensajes[indice] with { Estado = EstadoMensajeCola.Enviado, EnviadoUtc = _reloj.GetUtcNow().UtcDateTime, Error = null };
                        enviados++;
                        continue;
                    }

                    if (r.Estado is EstadoApi.Red or EstadoApi.SinSesion or EstadoApi.NoDisponible or EstadoApi.Limitado)
                    {
                        detenida = r.Estado;
                        break;
                    }

                    int intentos = _mensajes[indice].Intentos + 1;
                    bool agotado = intentos >= MaximoIntentos || r.Estado == EstadoApi.SinPermiso;
                    _mensajes[indice] = _mensajes[indice] with { Intentos = intentos, Estado = agotado ? EstadoMensajeCola.Fallido : EstadoMensajeCola.Pendiente, Error = r.Codigo ?? r.Estado.ToString() };
                    if (agotado)
                    {
                        fallidos++;
                    }
                }
            }

            if (enviados > 0 || fallidos > 0 || detenida is null)
            {
                lock (_datos)
                {
                    Guardar();
                }
            }
        }
        finally
        {
            _candado.Release();
        }

        return new ResultadoColaEmergencia(enviados, Pendientes, fallidos, detenida);
    }

    /// <summary>Guarda el borrador del formulario que se esta rellenando (autoguardado).</summary>
    /// <param name="formulario">Codigo del formulario.</param>
    /// <param name="valores">Valores escritos.</param>
    public void GuardarBorrador(string formulario, IReadOnlyDictionary<string, string> valores)
    {
        if (_protector is { Inicializado: false })
        {
            return;
        }

        string json = JsonSerializer.Serialize(new BorradorEmergenciaMovil(formulario, valores.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal)), _json);
        _almacen.Guardar(ClaveBorrador, _protector is null ? json : _protector.Proteger(json));
    }

    /// <summary>Lee el borrador guardado de un formulario.</summary>
    /// <param name="formulario">Codigo del formulario.</param>
    /// <returns>Valores o un diccionario vacio si no hay borrador de ese formulario.</returns>
    public IReadOnlyDictionary<string, string> LeerBorrador(string formulario)
    {
        string? texto = _almacen.Leer(ClaveBorrador);
        if (!string.IsNullOrWhiteSpace(texto) && ProtectorDatosMovil.EstaProtegido(texto))
        {
            texto = _protector?.Desproteger(texto);
        }

        if (string.IsNullOrWhiteSpace(texto))
        {
            return new Dictionary<string, string>();
        }

        try
        {
            BorradorEmergenciaMovil? b = JsonSerializer.Deserialize<BorradorEmergenciaMovil>(texto, _json);
            return b is not null && b.Formulario == formulario && b.Valores is not null ? b.Valores : new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }

    /// <summary>Borra el borrador (tras encolar el mensaje).</summary>
    public void BorrarBorrador() => _almacen.Guardar(ClaveBorrador, string.Empty);

    private sealed record BorradorEmergenciaMovil(string Formulario, Dictionary<string, string> Valores);
}
