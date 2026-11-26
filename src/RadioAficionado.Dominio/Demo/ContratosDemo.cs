using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Demo;

/// <summary>
/// Conmutador unico del modo demo. Mientras esta activo no existe camino al hardware real, al libro real ni a servicios externos.
/// </summary>
public interface IServicioModoDemo
{
    /// <summary>Modo actual de la aplicacion.</summary>
    ModoAplicacion Modo { get; }

    /// <summary>True si la aplicacion esta en demo o en reproduccion (todo es simulado).</summary>
    bool EsSimulado { get; }

    /// <summary>Escenario activo (nulo fuera de la demo).</summary>
    EscenarioDemo? Escenario { get; }

    /// <summary>True si el usuario activo la demostracion a distancia (estado hacia la Web marcado como simulado).</summary>
    bool DemostracionRemotaActiva { get; }

    /// <summary>Se dispara al cambiar el modo.</summary>
    event EventHandler<ModoAplicacion>? ModoCambiado;

    /// <summary>Se dispara por cada decodificacion simulada (la consume el hub de decodificaciones).</summary>
    event EventHandler<MensajeDecodificado>? DecodificacionGenerada;
}

/// <summary>Tipo de salida al mundo real que el modo demo cierra.</summary>
public enum TipoSalidaMundoReal
{
    /// <summary>Conexion de red hacia un servicio externo.</summary>
    ServicioExterno,

    /// <summary>Servidor o emisor hacia programas de la red local.</summary>
    ProgramaLocal,

    /// <summary>Hardware real (radio, SDR, rotor, PTT, TNC, audio).</summary>
    Hardware,

    /// <summary>Relay hacia la Web publica propia.</summary>
    WebPropia,

    /// <summary>Persistencia real de contactos.</summary>
    LibroReal
}

/// <summary>Una salida del mundo real inventariada.</summary>
/// <param name="Tipo">Clase de C# (nombre sin espacio de nombres) que abre la salida.</param>
/// <param name="Clase">Clase de salida.</param>
/// <param name="Descripcion">Descripcion corta.</param>
/// <param name="CierreEnDemo">Como se cierra en demo (<c>conmutador</c>, <c>no_se_registra</c>, <c>servicio_lo_respeta</c>, <c>pausa</c>).</param>
public sealed record SalidaMundoReal(string Tipo, TipoSalidaMundoReal Clase, string Descripcion, string CierreEnDemo);

/// <summary>Participante que debe pausarse al entrar en demo o reproduccion (seguimiento de satelite, SDR real, etc.).</summary>
public interface IParticipanteModoDemo
{
    /// <summary>Nombre para los avisos.</summary>
    string Nombre { get; }

    /// <summary>Se llama antes de activar la simulacion: debe detener o pausar lo real.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task AlEntrarEnSimulacionAsync(CancellationToken ct);

    /// <summary>Se llama al salir: NO debe reanudar solo lo real, solo liberar lo simulado.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task AlSalirDeSimulacionAsync(CancellationToken ct);
}

/// <summary>Genera audio de un periodo con las senales del escenario (implementado en Nativo.ModosDigitales).</summary>
public interface IGeneradorSenalSintetica
{
    /// <summary>Indica si se puede generar audio del modo (falta la biblioteca o el codificador externo si no).</summary>
    /// <param name="modo">Modo digital.</param>
    /// <returns>Disponibilidad con motivo.</returns>
    EstadoDisponibilidad Disponibilidad(ModoOperacion modo);

    /// <summary>Genera el audio de un periodo de 15 s a 12 000 Hz con ruido calibrado.</summary>
    /// <param name="modo">Modo digital.</param>
    /// <param name="periodo">Periodo con las senales.</param>
    /// <param name="semilla">Semilla del ruido y de las fases.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Muestras PCM de 16 bits o nulo si no hay generador.</returns>
    Task<short[]?> GenerarPeriodoAsync(ModoOperacion modo, PeriodoDemo periodo, long semilla, CancellationToken ct = default);
}

/// <summary>Grabador de sesiones: escribe de forma incremental y empaqueta al cerrar.</summary>
public interface IGrabadorSesion : IAsyncDisposable
{
    /// <summary>True si hay una grabacion en curso.</summary>
    bool Grabando { get; }

    /// <summary>Identificador de la sesion en curso.</summary>
    Guid? SesionActual { get; }

    /// <summary>Numero de eventos registrados en la sesion en curso.</summary>
    long Eventos { get; }

    /// <summary>Inicia una grabacion.</summary>
    /// <param name="manifiestoInicial">Datos iniciales (nombre, origen, escenario, semilla).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificador de la sesion.</returns>
    Task<Guid> IniciarAsync(ManifiestoSesion manifiestoInicial, CancellationToken ct = default);

    /// <summary>Registra un evento (se le asigna el orden y el tiempo relativo).</summary>
    /// <param name="tipo">Tipo del evento.</param>
    /// <param name="datos">Datos.</param>
    void Registrar(string tipo, object? datos);

    /// <summary>Registra audio PCM de 16 bits a 12 000 Hz.</summary>
    /// <param name="muestras">Muestras.</param>
    void RegistrarAudio(ReadOnlyMemory<short> muestras);

    /// <summary>Cierra la grabacion y empaqueta la sesion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ruta del archivo <c>.rasesion</c>.</returns>
    Task<string> DetenerAsync(CancellationToken ct = default);
}

/// <summary>Biblioteca de sesiones del usuario en disco.</summary>
public interface IRepositorioSesiones
{
    /// <summary>Carpeta raiz de las sesiones.</summary>
    string Carpeta { get; }

    /// <summary>Lista las sesiones (cerradas y sin cerrar).</summary>
    /// <param name="busqueda">Texto a buscar en nombre, etiquetas, indicativo o fecha (opcional).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes.</returns>
    Task<IReadOnlyList<ResumenSesion>> ListarAsync(string? busqueda, CancellationToken ct = default);

    /// <summary>Borra una sesion (el llamador ya confirmo con el usuario).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> BorrarAsync(Guid id, CancellationToken ct = default);
}
