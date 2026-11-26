namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Catalogo de radios (de al menos 300 modelos) obtenido del motor de control.
/// </summary>
public interface ICatalogoRadios
{
    /// <summary>
    /// Devuelve el catalogo: del motor si esta disponible, si no la ultima copia valida y, si no hay, los modelos del respaldo nativo.
    /// </summary>
    /// <param name="forzarActualizacion">True para volver a pedirlo al motor aunque haya una copia.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El catalogo con su procedencia.</returns>
    Task<CatalogoRadios> ObtenerAsync(bool forzarActualizacion = false, CancellationToken ct = default);

    /// <summary>
    /// Devuelve las capacidades de un modelo (null si el motor no esta disponible o el modelo no existe).
    /// </summary>
    /// <param name="idHamlib">Identificador del modelo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Capacidades o null.</returns>
    Task<CapacidadesModelo?> ObtenerCapacidadesAsync(int idHamlib, CancellationToken ct = default);
}

/// <summary>
/// Persistencia de los perfiles de radio y del perfil activo.
/// </summary>
public interface IRepositorioPerfilesRadio
{
    /// <summary>Lista todos los perfiles.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Perfiles guardados.</returns>
    Task<IReadOnlyList<PerfilRadio>> ListarAsync(CancellationToken ct = default);

    /// <summary>Obtiene un perfil por identificador.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El perfil o null.</returns>
    Task<PerfilRadio?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Guarda (crea o reemplaza) un perfil.</summary>
    /// <param name="perfil">Perfil a guardar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task GuardarAsync(PerfilRadio perfil, CancellationToken ct = default);

    /// <summary>Elimina un perfil.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> EliminarAsync(Guid id, CancellationToken ct = default);

    /// <summary>Obtiene el identificador del perfil activo (null si no hay).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Identificador o null.</returns>
    Task<Guid?> ObtenerActivoAsync(CancellationToken ct = default);

    /// <summary>Establece el perfil activo (null para ninguno).</summary>
    /// <param name="id">Identificador o null.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task EstablecerActivoAsync(Guid? id, CancellationToken ct = default);
}

/// <summary>
/// Estado del motor de control (proceso rigctld gestionado).
/// </summary>
public enum EstadoMotorRig
{
    /// <summary>Parado.</summary>
    Detenido = 0,

    /// <summary>Arrancando.</summary>
    Arrancando = 1,

    /// <summary>En marcha y aceptando conexiones.</summary>
    Funcionando = 2,

    /// <summary>Cayo y se esta reiniciando (con espera creciente).</summary>
    Reiniciando = 3,

    /// <summary>Fallo demasiadas veces seguidas: se dejo de reiniciar ("motor no disponible").</summary>
    NoDisponible = 4
}

/// <summary>
/// Resultado de arrancar el motor.
/// </summary>
/// <param name="Exito">True si el motor acepta conexiones.</param>
/// <param name="Puerto">Puerto TCP local en el que escucha (0 si no arranco).</param>
/// <param name="Motivo">Motivo del fallo (vacio si hubo exito).</param>
public sealed record ResultadoArranqueMotor(bool Exito, int Puerto, string Motivo)
{
    /// <summary>Crea un resultado correcto.</summary>
    /// <param name="puerto">Puerto TCP local.</param>
    /// <returns>Resultado correcto.</returns>
    public static ResultadoArranqueMotor Correcto(int puerto) => new(true, puerto, string.Empty);

    /// <summary>Crea un resultado fallido.</summary>
    /// <param name="motivo">Motivo.</param>
    /// <returns>Resultado fallido.</returns>
    public static ResultadoArranqueMotor Fallido(string motivo) => new(false, 0, motivo);
}

/// <summary>
/// Gestor del proceso del motor de control: lo arranca (solo en loopback), lo vigila, lo reinicia
/// con espera creciente, corta el bucle de reinicios y lo detiene limpiamente.
/// </summary>
public interface IGestorMotorRig : IAsyncDisposable
{
    /// <summary>Estado actual del motor.</summary>
    EstadoMotorRig Estado { get; }

    /// <summary>Puerto TCP local del motor en marcha (null si esta parado).</summary>
    int? PuertoTcp { get; }

    /// <summary>Ultimo motivo de fallo, para mostrarlo al usuario.</summary>
    string? UltimoError { get; }

    /// <summary>Se dispara cada vez que cambia el estado del motor.</summary>
    event EventHandler<EstadoMotorRig>? EstadoCambiado;

    /// <summary>Se dispara cuando el motor se reinicio solo (el puerto puede haber cambiado): hay que reconectar el cliente.</summary>
    event EventHandler<int>? MotorReiniciado;

    /// <summary>Arranca el motor para un perfil (detiene antes el anterior si lo hay).</summary>
    /// <param name="perfil">Perfil a conectar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado del arranque.</returns>
    Task<ResultadoArranqueMotor> IniciarAsync(PerfilRadio perfil, CancellationToken ct = default);

    /// <summary>Detiene el motor y libera el puerto.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task DetenerAsync(CancellationToken ct = default);
}

/// <summary>
/// Un puerto de comunicaciones detectado en la maquina.
/// </summary>
/// <param name="Nombre">Nombre del puerto (COM3, /dev/ttyUSB0).</param>
/// <param name="Descripcion">Descripcion del dispositivo (por ejemplo "Silicon Labs CP210x"), vacia si no se conoce.</param>
/// <param name="Fabricante">Fabricante del dispositivo, vacio si no se conoce.</param>
/// <param name="IdUsb">Identificador USB (VID:PID), vacio si no se conoce.</param>
public sealed record PuertoDisponible(string Nombre, string Descripcion, string Fabricante, string IdUsb)
{
    /// <summary>Texto para listas: nombre y, si se conoce, el dispositivo.</summary>
    public string Etiqueta => string.IsNullOrWhiteSpace(Descripcion) ? Nombre : $"{Nombre} - {Descripcion}";
}

/// <summary>
/// Enumera los puertos serie de la maquina con el nombre del dispositivo cuando el sistema lo conoce.
/// </summary>
public interface IEnumeradorPuertos
{
    /// <summary>Lista los puertos disponibles.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Puertos ordenados por nombre.</returns>
    Task<IReadOnlyList<PuertoDisponible>> ListarAsync(CancellationToken ct = default);
}

/// <summary>
/// Comprueba si un puerto serie esta libre (para no abrirlo dos veces).
/// </summary>
public interface IComprobadorPuertoSerie
{
    /// <summary>Comprueba si el puerto se puede abrir.</summary>
    /// <param name="puerto">Nombre del puerto.</param>
    /// <returns>Null si esta libre, o el motivo por el que no se puede usar.</returns>
    string? ComprobarLibre(string puerto);
}
