namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Que puede hacer un controlador de PTT.
/// </summary>
/// <param name="Metodo">Metodo que implementa.</param>
/// <param name="PuedeLeerEstado">True si se puede leer el estado real de la salida (prueba en seco con lectura).</param>
/// <param name="EsLocal">True si activa hardware local (tarjeta o pin): la liberacion debe confirmarse en menos de 100 ms.</param>
/// <param name="Descripcion">Texto corto para el usuario (nombre del dispositivo o de la linea).</param>
public sealed record CapacidadesControladorPtt(MetodoPttPerfil Metodo, bool PuedeLeerEstado, bool EsLocal, string Descripcion);

/// <summary>
/// Controlador de PTT de un metodo concreto. Solo lo llama el coordinador: nadie mas activa una linea de PTT.
/// </summary>
/// <remarks>
/// <para>Las implementaciones aplican la polaridad del perfil y nunca lanzan al soltar si la salida ya esta en reposo: soltar es siempre seguro.</para>
/// <para>El retardo previo, la cola y el limite de tiempo los aplica el coordinador, no el controlador.</para>
/// </remarks>
public interface IControladorPtt : IAsyncDisposable
{
    /// <summary>Capacidades del controlador.</summary>
    CapacidadesControladorPtt Capacidades { get; }

    /// <summary>True si el controlador cree que la salida esta activa.</summary>
    bool EstaActivo { get; }

    /// <summary>Se dispara cuando el dispositivo desaparece (desenchufado) con el PTT posiblemente activo.</summary>
    event EventHandler<string>? DispositivoDesconectado;

    /// <summary>Deja la salida en reposo (polaridad aplicada) sin activarla. Se llama antes de usarla y al arrancar.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task PonerEnReposoAsync(CancellationToken ct = default);

    /// <summary>Activa la salida de PTT.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task ActivarAsync(CancellationToken ct = default);

    /// <summary>Libera la salida de PTT. Es seguro llamarlo con la salida ya liberada.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task LiberarAsync(CancellationToken ct = default);

    /// <summary>Lee el nivel real de la salida si el dispositivo lo permite (null si no se puede leer).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si la salida esta activa (con la polaridad aplicada), o null.</returns>
    Task<bool?> LeerActivoAsync(CancellationToken ct = default);
}

/// <summary>
/// Dispositivo HID abierto (tarjeta con chip de la familia CM108). Abstraccion para poder simularlo en las pruebas.
/// </summary>
public interface IDispositivoHid : IDisposable
{
    /// <summary>True mientras el dispositivo sigue conectado.</summary>
    bool EstaPresente { get; }

    /// <summary>Longitud maxima de un informe de salida (con el byte del identificador de informe).</summary>
    int LongitudInformeSalida { get; }

    /// <summary>Escribe un informe de salida. El primer byte es el identificador de informe (0 si no hay).</summary>
    /// <param name="informe">Informe.</param>
    void Escribir(ReadOnlySpan<byte> informe);
}

/// <summary>
/// Un dispositivo HID detectado en el sistema.
/// </summary>
/// <param name="Ruta">Ruta unica del dispositivo en el sistema (distingue dos tarjetas iguales).</param>
/// <param name="IdFabricante">Identificador USB del fabricante.</param>
/// <param name="IdProducto">Identificador USB del producto.</param>
/// <param name="Nombre">Nombre del producto.</param>
/// <param name="Serie">Numero de serie, si lo tiene.</param>
public sealed record InformacionHid(string Ruta, int IdFabricante, int IdProducto, string Nombre, string? Serie);

/// <summary>
/// Acceso a los dispositivos HID del sistema (HidSharp en la implementacion real; dobles en las pruebas).
/// </summary>
public interface IProveedorHid
{
    /// <summary>Motivo por el que no se pueden enumerar dispositivos HID (null si se puede).</summary>
    string? MotivoNoDisponible { get; }

    /// <summary>Lista los dispositivos HID del sistema.</summary>
    /// <returns>Dispositivos detectados.</returns>
    IReadOnlyList<InformacionHid> Listar();

    /// <summary>Abre un dispositivo.</summary>
    /// <param name="ruta">Ruta devuelta por <see cref="Listar"/>.</param>
    /// <returns>Dispositivo abierto.</returns>
    /// <exception cref="UnauthorizedAccessException">Faltan permisos.</exception>
    /// <exception cref="IOException">El dispositivo esta ocupado o no existe.</exception>
    IDispositivoHid Abrir(string ruta);
}

/// <summary>
/// Una linea GPIO abierta como salida (abstraccion de libgpiod o de sysfs; dobles en las pruebas).
/// </summary>
public interface IPuertoGpio : IDisposable
{
    /// <summary>Nivel actual de la linea (true = alto).</summary>
    bool Nivel { get; set; }
}

/// <summary>
/// Acceso a los pines GPIO de la placa.
/// </summary>
public interface IProveedorGpio
{
    /// <summary>Motivo por el que no esta disponible (null si lo esta). Por ejemplo, "no es Linux" o "sin chips GPIO".</summary>
    string? MotivoNoDisponible { get; }

    /// <summary>Lista los chips GPIO del sistema (por ejemplo <c>gpiochip0</c>).</summary>
    /// <returns>Nombres de los chips.</returns>
    IReadOnlyList<string> ListarChips();

    /// <summary>Abre una linea como salida con un nivel inicial.</summary>
    /// <param name="chip">Chip (por ejemplo <c>gpiochip0</c>).</param>
    /// <param name="linea">Numero de linea.</param>
    /// <param name="nivelInicial">Nivel inicial (el de reposo con la polaridad aplicada).</param>
    /// <returns>Linea abierta.</returns>
    /// <exception cref="UnauthorizedAccessException">Faltan permisos.</exception>
    IPuertoGpio Abrir(string chip, int linea, bool nivelInicial);
}

/// <summary>
/// Crea el controlador de PTT que corresponde al perfil.
/// </summary>
public interface IFabricaControladoresPtt
{
    /// <summary>
    /// Crea el controlador de un metodo con hardware propio de la aplicacion (tarjeta o pin). Para el resto de metodos devuelve null:
    /// los resuelve el control del radio.
    /// </summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>Controlador o null.</returns>
    IControladorPtt? CrearHardwarePropio(PerfilRadio perfil);
}

/// <summary>
/// Categoria de un dispositivo de PTT detectado.
/// </summary>
public enum EstadoDispositivoPtt
{
    /// <summary>Compatible conocido y accesible.</summary>
    Compatible = 0,

    /// <summary>Detectado y accesible pero no esta en la lista de tarjetas verificadas ("no verificada").</summary>
    NoVerificado = 1,

    /// <summary>Detectado pero no se puede abrir (permisos u ocupado); ver <see cref="DispositivoPtt.Motivo"/>.</summary>
    Inaccesible = 2
}

/// <summary>
/// Un dispositivo candidato a dar el PTT (tarjeta de sonido con salidas digitales).
/// </summary>
/// <param name="Ruta">Ruta del dispositivo (distingue dos tarjetas iguales).</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="IdFabricante">Identificador USB del fabricante.</param>
/// <param name="IdProducto">Identificador USB del producto.</param>
/// <param name="Chip">Familia de chip reconocida (por ejemplo "CM108"), vacio si no se reconoce.</param>
/// <param name="PinesDisponibles">Numero de salidas digitales del chip (0 si no se conoce).</param>
/// <param name="Estado">Estado del dispositivo.</param>
/// <param name="Motivo">Codigo del motivo si es inaccesible (<c>sin_permisos</c>, <c>ocupado</c>, <c>no_existe</c>); la interfaz lo traduce con la accion recomendada. Vacio si es accesible.</param>
public sealed record DispositivoPtt(
    string Ruta,
    string Nombre,
    int IdFabricante,
    int IdProducto,
    string Chip,
    int PinesDisponibles,
    EstadoDispositivoPtt Estado,
    string Motivo);

/// <summary>
/// Lista de dispositivos de PTT del sistema.
/// </summary>
/// <param name="Dispositivos">Dispositivos compatibles, no verificados e inaccesibles.</param>
/// <param name="MotivoNoDisponible">Codigo del motivo por el que no se puede enumerar (null si se puede).</param>
/// <param name="GuiaPermisos">Codigo de la guia de permisos de este sistema (<c>linux_hid</c>, <c>macos_hid</c>, <c>windows_hid</c>; vacio si no hace falta). La interfaz la traduce con el comando exacto.</param>
public sealed record ListaDispositivosPtt(IReadOnlyList<DispositivoPtt> Dispositivos, string? MotivoNoDisponible, string GuiaPermisos);

/// <summary>
/// Catalogo de dispositivos de PTT: detecta las tarjetas compatibles y las que no se pueden abrir.
/// </summary>
public interface ICatalogoDispositivosPtt
{
    /// <summary>Detecta los dispositivos (se refresca en cada llamada, sin reiniciar).</summary>
    /// <param name="incluirNoVerificados">True para incluir tambien los HID que no estan en la lista de tarjetas conocidas (marcados como no verificados).</param>
    /// <returns>Lista de dispositivos.</returns>
    ListaDispositivosPtt Detectar(bool incluirNoVerificados = false);

    /// <summary>Busca un dispositivo por ruta.</summary>
    /// <param name="ruta">Ruta.</param>
    /// <returns>Dispositivo o null.</returns>
    DispositivoPtt? Buscar(string ruta);
}

/// <summary>
/// Disponibilidad de un metodo de PTT en este sistema.
/// </summary>
/// <param name="Metodo">Metodo.</param>
/// <param name="Disponible">True si se puede usar.</param>
/// <param name="Motivo">Motivo si no esta disponible (vacio si lo esta).</param>
public sealed record DisponibilidadMetodoPtt(MetodoPttPerfil Metodo, bool Disponible, string Motivo);

/// <summary>
/// Una transmision registrada.
/// </summary>
/// <param name="Inicio">Hora de inicio (UTC).</param>
/// <param name="DuracionMs">Duracion en milisegundos.</param>
/// <param name="Metodo">Metodo de PTT usado.</param>
/// <param name="Origen">Quien la pidio (etiqueta sin identificadores: local, web, movil, proxy, interno).</param>
/// <param name="Causa">Causa de la liberacion.</param>
public sealed record RegistroTransmision(DateTimeOffset Inicio, long DuracionMs, MetodoPttPerfil Metodo, string Origen, MotivoLiberacionPtt Causa);

/// <summary>
/// Historial local de transmisiones (ultimas 500 visibles).
/// </summary>
public interface IRegistroTransmisiones
{
    /// <summary>Anade una transmision al historial. Nunca lanza.</summary>
    /// <param name="registro">Transmision.</param>
    void Registrar(RegistroTransmision registro);

    /// <summary>Devuelve las ultimas transmisiones, de la mas reciente a la mas antigua.</summary>
    /// <param name="maximo">Numero maximo (500 como mucho).</param>
    /// <returns>Transmisiones.</returns>
    IReadOnlyList<RegistroTransmision> Ultimas(int maximo = 500);

    /// <summary>Exporta el historial como JSON Lines o CSV sin datos de acceso.</summary>
    /// <returns>Texto CSV con cabecera.</returns>
    string ExportarCsv();
}

/// <summary>
/// Persistencia del interruptor de bloqueo de PTT (conserva su estado al reiniciar).
/// </summary>
public interface IAlmacenBloqueoPtt
{
    /// <summary>Lee el estado guardado (false si no hay).</summary>
    /// <returns>True si estaba bloqueado.</returns>
    bool Cargar();

    /// <summary>Guarda el estado. Nunca lanza.</summary>
    /// <param name="bloqueado">Estado.</param>
    /// <param name="origen">Quien lo cambio.</param>
    void Guardar(bool bloqueado, string origen);
}

/// <summary>
/// Estado de la comprobacion de seguridad al arrancar.
/// </summary>
public enum EstadoArranquePtt
{
    /// <summary>Todo liberado: se aceptan ordenes de transmitir.</summary>
    Listo = 0,

    /// <summary>La liberacion al arrancar fallo: no se transmite hasta que el usuario lo confirme.</summary>
    Fallido = 1
}

/// <summary>
/// Tipos de aviso del coordinador de PTT al usuario.
/// </summary>
public enum TipoAvisoPtt
{
    /// <summary>La transmision llego al 60 % del limite.</summary>
    LimiteProximo = 0,

    /// <summary>El dispositivo de PTT desaparecio.</summary>
    DispositivoDesconectado = 1,

    /// <summary>La radio transmitia sin que la aplicacion lo hubiera pedido y se forzo la liberacion.</summary>
    PttPegado = 2,

    /// <summary>La liberacion al arrancar fallo.</summary>
    ArranqueFallido = 3,

    /// <summary>Se activo o desactivo el modo bloqueo.</summary>
    Bloqueo = 4,

    /// <summary>La orden de soltar el PTT no se pudo confirmar: el radio puede seguir transmitiendo y se reintenta hasta confirmarlo.</summary>
    LiberacionPendiente = 5
}

/// <summary>
/// Aviso del coordinador de PTT.
/// </summary>
/// <param name="Tipo">Tipo de aviso.</param>
/// <param name="Cliente">Cliente afectado (vacio si no aplica).</param>
/// <param name="Restante">Tiempo que queda hasta el limite (solo en <see cref="TipoAvisoPtt.LimiteProximo"/>).</param>
/// <param name="Detalle">Texto tecnico para el registro (no se muestra al usuario sin traducir).</param>
public sealed record AvisoPtt(TipoAvisoPtt Tipo, string Cliente, TimeSpan? Restante, string Detalle);
