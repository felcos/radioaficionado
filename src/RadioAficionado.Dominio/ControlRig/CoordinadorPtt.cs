using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Resultado de pedir o soltar el PTT.
/// </summary>
public enum ResultadoPtt
{
    /// <summary>Hecho: el cliente tiene (o ya no tiene) el PTT.</summary>
    Hecho = 0,

    /// <summary>El cliente ya era el titular (la orden se repitio; no se amplia el limite de tiempo).</summary>
    YaEsTitular = 1,

    /// <summary>Otro cliente mantiene el PTT (contrato de errores: 409).</summary>
    OcupadoPorOtro = 2,

    /// <summary>No hay radio conectado (contrato de errores: 503).</summary>
    SinRadio = 3,

    /// <summary>La orden llego al radio pero fallo.</summary>
    Error = 4,

    /// <summary>El modo bloqueo esta activo o la comprobacion de arranque fallo (contrato de errores: 423).</summary>
    Bloqueado = 5
}

/// <summary>
/// Por que se libero el PTT.
/// </summary>
public enum MotivoLiberacionPtt
{
    /// <summary>Lo pidio el titular.</summary>
    Solicitada = 0,

    /// <summary>Se supero el limite maximo de transmision continua (180 s).</summary>
    LimiteDeTiempo = 1,

    /// <summary>El cliente que lo mantenia se desconecto.</summary>
    TitularDesconectado = 2,

    /// <summary>El cliente remoto dejo de enviar latidos (conexion perdida).</summary>
    SinLatido = 3,

    /// <summary>Se perdio el tunel con la web, de modo que ningun cliente remoto puede seguir transmitiendo.</summary>
    ConexionPerdida = 4,

    /// <summary>Lo libero el propietario o un cambio de perfil, de radio o un cierre.</summary>
    Forzada = 5,

    /// <summary>Se desconecto el radio.</summary>
    RadioDesconectado = 6,

    /// <summary>Fallo al activar o durante la transmision.</summary>
    Error = 7,

    /// <summary>El sistema entro en suspension o reposo.</summary>
    Suspension = 8,

    /// <summary>Se activo el modo bloqueo de PTT.</summary>
    Bloqueo = 9,

    /// <summary>Se cierra la aplicacion.</summary>
    CierreAplicacion = 10,

    /// <summary>El dispositivo de PTT se desconecto.</summary>
    DispositivoDesconectado = 11,

    /// <summary>La radio transmitia sin que la aplicacion lo pidiera (PTT pegado).</summary>
    PttPegado = 12,

    /// <summary>Liberacion de seguridad al arrancar.</summary>
    Arranque = 13
}

/// <summary>
/// Respuesta a pedir o soltar el PTT.
/// </summary>
/// <param name="Resultado">Resultado.</param>
/// <param name="Titular">Titular actual del PTT despues de la operacion (null si nadie lo tiene).</param>
/// <param name="Motivo">Texto explicativo para el usuario (vacio si todo fue bien).</param>
public sealed record RespuestaPtt(ResultadoPtt Resultado, string? Titular, string Motivo)
{
    /// <summary>True si la orden se cumplio (se concedio, ya era titular o se solto).</summary>
    public bool Exito => Resultado is ResultadoPtt.Hecho or ResultadoPtt.YaEsTitular;

    /// <summary>Codigo del contrato de errores (200, 409, 423, 503 o 500).</summary>
    public int CodigoHttp => Resultado switch
    {
        ResultadoPtt.Hecho or ResultadoPtt.YaEsTitular => 200,
        ResultadoPtt.OcupadoPorOtro => 409,
        ResultadoPtt.SinRadio => 503,
        ResultadoPtt.Bloqueado => 423,
        _ => 500
    };
}

/// <summary>
/// Aviso de que el PTT se solto.
/// </summary>
/// <param name="Cliente">Cliente que lo mantenia.</param>
/// <param name="Motivo">Motivo.</param>
/// <param name="Duracion">Tiempo que estuvo transmitiendo.</param>
public sealed record LiberacionPtt(string Cliente, MotivoLiberacionPtt Motivo, TimeSpan Duracion);

/// <summary>
/// Aviso de que el PTT se concedio de verdad (el radio acepto la orden de transmitir).
/// </summary>
/// <param name="Cliente">Cliente que pasa a ser titular.</param>
public sealed record ConcesionPtt(string Cliente);

/// <summary>
/// Arbitro y vigilante de PTT: un unico titular a la vez, limite maximo de transmision continua (180 s) y liberacion
/// automatica cuando el titular se desconecta o deja de dar senales de vida.
/// </summary>
/// <remarks>
/// <para>La interfaz vive en Dominio; la implementacion, en el Servicio (dueno del hardware). Todo PTT (Escritorio, relay con la web
/// y el movil, y el proxy del radio compartido) entra por aqui, de modo que nadie puede saltarse el limite.</para>
/// <para>Convencion de identificadores de cliente: <c>local:</c> (pantalla del PC de casa o Escritorio), <c>web:</c> y <c>movil:</c>
/// (remotos, siempre a traves del relay), <c>proxy:</c> (aplicacion local por el radio compartido) e <c>interno</c> (servicios del propio Servicio).</para>
/// <para>El PRP <c>prp-ptt-gpio-cm108</c> lo extiende con proveedores de PTT; el PRP <c>prp-estacion-compartida-roles</c> con varios usuarios.</para>
/// </remarks>
public interface ICoordinadorPtt
{
    /// <summary>Limite maximo de transmision continua (el del perfil activo, entre 10 y 180 s).</summary>
    TimeSpan LimiteTransmision { get; }

    /// <summary>True si el modo bloqueo impide transmitir a todos los clientes.</summary>
    bool Bloqueado { get; }

    /// <summary>Estado de la comprobacion de seguridad al arrancar.</summary>
    EstadoArranquePtt EstadoArranque { get; }

    /// <summary>Se dispara con los avisos para el usuario (limite proximo, dispositivo desconectado, PTT pegado, arranque, bloqueo).</summary>
    event EventHandler<AvisoPtt>? AvisoEmitido;

    /// <summary>Cliente que mantiene el PTT (null si nadie transmite).</summary>
    string? Titular { get; }

    /// <summary>True si hay un titular transmitiendo.</summary>
    bool Transmitiendo { get; }

    /// <summary>Se dispara cada vez que el PTT se libera (por el titular o por el vigilante).</summary>
    event EventHandler<LiberacionPtt>? PttLiberado;

    /// <summary>
    /// Se dispara solo cuando el PTT se concede de verdad (resultado <see cref="ResultadoPtt.Hecho"/>: la orden llego al radio), nunca con
    /// <c>OcupadoPorOtro</c>, <c>SinRadio</c>, <c>Bloqueado</c>, <c>Error</c> ni <c>YaEsTitular</c>. La estacion compartida lo usa para empezar
    /// a contar la cuota de transmision de un tercero. Implementacion por defecto vacia para no romper a otros implementadores.
    /// </summary>
    event EventHandler<ConcesionPtt>? PttConcedido
    {
        add { }
        remove { }
    }

    /// <summary>
    /// Vincula el coordinador con el control del radio activo (null cuando no hay radio). Si habia un titular, se descarta.
    /// </summary>
    /// <param name="control">Control del radio por debajo del coordinador (sin el decorador de PTT).</param>
    void Vincular(IControlRig? control);

    /// <summary>
    /// Pide el PTT para un cliente. Solo uno puede mantenerlo: el segundo recibe <see cref="ResultadoPtt.OcupadoPorOtro"/>.
    /// </summary>
    /// <param name="clienteId">Identificador del cliente.</param>
    /// <param name="exigirLatido">True para clientes remotos: el PTT se libera si dejan de llamar a <see cref="RegistrarLatido"/> durante 2 s.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<RespuestaPtt> ActivarAsync(string clienteId, bool exigirLatido = false, CancellationToken ct = default);

    /// <summary>
    /// Suelta el PTT. Si nadie lo tiene, envia igualmente la orden de soltar (siempre es seguro).
    /// </summary>
    /// <param name="clienteId">Identificador del cliente.</param>
    /// <param name="forzar">True para soltarlo aunque lo mantenga otro cliente (propietario, limite de la web, cambio de perfil).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<RespuestaPtt> LiberarAsync(string clienteId, bool forzar = false, CancellationToken ct = default);

    /// <summary>Registra una senal de vida del titular remoto.</summary>
    /// <param name="clienteId">Identificador del cliente.</param>
    void RegistrarLatido(string clienteId);

    /// <summary>Avisa de que un cliente se desconecto: si mantenia el PTT, se libera.</summary>
    /// <param name="clienteId">Identificador del cliente.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task ClienteDesconectadoAsync(string clienteId, CancellationToken ct = default);

    /// <summary>
    /// Aplica los ajustes de PTT del perfil activo: limite, retardo previo, cola, metodo (para el registro) y vigilancia de PTT pegado.
    /// </summary>
    /// <param name="configuracion">Ajustes del perfil.</param>
    /// <param name="metodo">Metodo de PTT del perfil.</param>
    void Configurar(ConfiguracionPtt configuracion, MetodoPttPerfil metodo);

    /// <summary>Activa o desactiva el modo bloqueo. Al activarlo se libera el PTT activo y se rechazan las peticiones de transmitir.</summary>
    /// <param name="bloqueado">True para bloquear.</param>
    /// <param name="origen">Quien lo cambia (para el registro).</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task EstablecerBloqueoAsync(bool bloqueado, string origen, CancellationToken ct = default);

    /// <summary>
    /// Libera el PTT sea quien sea el titular, con un motivo (suspension del sistema, cierre de la aplicacion...). Si nadie transmite,
    /// envia igualmente la orden de soltar.
    /// </summary>
    /// <param name="motivo">Motivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task LiberarTodoAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default);

    /// <summary>Avisa de que el dispositivo de PTT se desconecto: se da el PTT por liberado y se avisa.</summary>
    /// <param name="detalle">Descripcion tecnica.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task DispositivoDesconectadoAsync(string detalle, CancellationToken ct = default);

    /// <summary>Anota el resultado de la liberacion de seguridad al arrancar. Si fallo, no se transmite hasta <see cref="ConfirmarArranque"/>.</summary>
    /// <param name="correcto">True si todo quedo liberado.</param>
    /// <param name="detalle">Detalle del fallo.</param>
    void RegistrarArranque(bool correcto, string detalle);

    /// <summary>El usuario confirma que quiere transmitir aunque la liberacion al arrancar fallara.</summary>
    void ConfirmarArranque();

    /// <summary>Libera el PTT si lo mantiene un cliente remoto (<c>web:</c> o <c>movil:</c>), por ejemplo al caerse el tunel con la web.</summary>
    /// <param name="motivo">Motivo de la liberacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task LiberarRemotosAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default);
}
