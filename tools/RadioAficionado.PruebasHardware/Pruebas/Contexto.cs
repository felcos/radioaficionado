using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Entorno;
using RadioAficionado.PruebasHardware.Medicion;
using RadioAficionado.PruebasHardware.Modelo;

namespace RadioAficionado.PruebasHardware.Pruebas;

/// <summary>Un dispositivo o el motivo por el que no esta disponible (nunca una excepcion: sin hardware no se falla).</summary>
/// <typeparam name="T">Tipo de dispositivo.</typeparam>
/// <param name="Dispositivo">El dispositivo (null si no esta).</param>
/// <param name="Motivo">Motivo por el que no esta.</param>
public sealed record Disponibilidad<T>(T? Dispositivo, string? Motivo) where T : class
{
    /// <summary>True si el dispositivo esta disponible.</summary>
    public bool Disponible => Dispositivo is not null;

    /// <summary>Crea una disponibilidad positiva.</summary>
    /// <param name="dispositivo">Dispositivo.</param>
    /// <returns>La disponibilidad.</returns>
    public static Disponibilidad<T> Si(T dispositivo) => new(dispositivo, null);

    /// <summary>Crea una disponibilidad negativa.</summary>
    /// <param name="motivo">Motivo.</param>
    /// <returns>La disponibilidad.</returns>
    public static Disponibilidad<T> No(string motivo) => new(null, motivo);
}

/// <summary>Metodos de salida de PTT que sabe probar la herramienta.</summary>
public enum MetodoSalida
{
    /// <summary>Orden CAT.</summary>
    Cat = 0,

    /// <summary>Linea DTR.</summary>
    Dtr = 1,

    /// <summary>Linea RTS.</summary>
    Rts = 2,

    /// <summary>Tarjeta con chip CM108.</summary>
    Cm108 = 3,

    /// <summary>Pin de placa.</summary>
    Gpio = 4
}

/// <summary>Tipos de fallo que la herramienta pide provocar.</summary>
public enum TipoFallo
{
    /// <summary>Desenchufar el cable USB de la radio.</summary>
    CableUsb = 0,

    /// <summary>Apagar la radio.</summary>
    RadioApagada = 1,

    /// <summary>Matar el proceso del motor de la radio.</summary>
    MotorMuerto = 2,

    /// <summary>Ocupar el puerto con otro programa.</summary>
    PuertoOcupado = 3,

    /// <summary>Desenchufar el receptor SDR.</summary>
    ReceptorDesconectado = 4,

    /// <summary>Modo avion o corte de red del movil.</summary>
    RedMovil = 5,

    /// <summary>Bloquear la pantalla del movil.</summary>
    BloqueoPantalla = 6,

    /// <summary>Enviar la app movil a segundo plano.</summary>
    SegundoPlano = 7,

    /// <summary>Caida de la conexion de casa.</summary>
    CaidaCasa = 8
}

/// <summary>Un TNC KISS (simulado, propio o real por TCP).</summary>
public interface ITncKiss
{
    /// <summary>True si es un TNC real (no se le envia nada: solo se escucha).</summary>
    bool EsReal { get; }

    /// <summary>Envia una trama y la lee de vuelta (solo bucle simulado o propio; null si no hay respuesta).</summary>
    /// <param name="trama">Trama de datos (sin marco KISS).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Trama de vuelta o null.</returns>
    Task<byte[]?> BucleAsync(byte[] trama, CancellationToken ct);

    /// <summary>Escucha un tiempo sin transmitir y devuelve un error o null si la conexion estuvo abierta.</summary>
    /// <param name="duracion">Duracion virtual.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Mensaje de error o null.</returns>
    Task<string?> EscucharAsync(TimeSpan duracion, IReloj reloj, CancellationToken ct);
}

/// <summary>Acceso a los dispositivos (radio, PTT, SDR, TNC), reales o simulados.</summary>
public interface IProveedorDispositivos
{
    /// <summary>Radio por CAT (misma instancia en todas las llamadas).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Radio o motivo por el que no esta.</returns>
    Task<Disponibilidad<IControlRig>> ObtenerRigAsync(CancellationToken ct);

    /// <summary>Vuelve a conectar con la radio tras un fallo.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si se conecto.</returns>
    Task<bool> ReconectarRigAsync(CancellationToken ct);

    /// <summary>Crea un coordinador de PTT para un metodo.</summary>
    /// <param name="metodo">Metodo de PTT.</param>
    /// <param name="limite">Limite de transmision (null = 180 s).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Coordinador o motivo.</returns>
    Task<Disponibilidad<ICoordinadorPtt>> ObtenerCoordinadorAsync(MetodoSalida metodo, TimeSpan? limite, CancellationToken ct);

    /// <summary>Receptor SDR.</summary>
    /// <param name="opciones">Opciones de la ejecucion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Receptor (sin conectar) o motivo.</returns>
    Task<Disponibilidad<IReceptorSdr>> ObtenerSdrAsync(OpcionesEjecucion opciones, CancellationToken ct);

    /// <summary>TNC KISS.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>TNC o motivo.</returns>
    Task<Disponibilidad<ITncKiss>> ObtenerTncAsync(CancellationToken ct);
}

/// <summary>Provoca fallos: pide al usuario que los provoque (real) o los simula.</summary>
public interface IInyectorFallos
{
    /// <summary>Provoca el fallo.</summary>
    /// <param name="tipo">Fallo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ProvocarAsync(TipoFallo tipo, CancellationToken ct);

    /// <summary>Deshace el fallo.</summary>
    /// <param name="tipo">Fallo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task RestaurarAsync(TipoFallo tipo, CancellationToken ct);
}

/// <summary>Comprueba si la web local o publica responde (solo <c>/health</c>; no envia credenciales ni datos).</summary>
public interface IComprobadorWeb
{
    /// <summary>Comprueba la web.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Null si responde, o el motivo por el que no.</returns>
    Task<string?> ComprobarAsync(CancellationToken ct);
}

/// <summary>Comprobador de la web por HTTP: GET a <c>/health</c> de la direccion indicada (variable <c>RA_HW_WEB_URL</c>).</summary>
public sealed class ComprobadorWebHttp : IComprobadorWeb
{
    /// <summary>Variable con la direccion de la web (por ejemplo http://localhost:5200).</summary>
    public const string VariableUrl = "RA_HW_WEB_URL";

    private readonly string? _url;

    /// <summary>Crea el comprobador.</summary>
    /// <param name="url">Direccion de la web; si es null no se puede comprobar.</param>
    public ComprobadorWebHttp(string? url)
    {
        _url = url;
    }

    /// <inheritdoc />
    public async Task<string?> ComprobarAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_url) || !Uri.TryCreate(_url.TrimEnd('/') + "/health", UriKind.Absolute, out Uri? destino)
            || (destino.Scheme != Uri.UriSchemeHttp && destino.Scheme != Uri.UriSchemeHttps))
        {
            return "sin_url";
        }

        try
        {
            using HttpClient cliente = new() { Timeout = TimeSpan.FromSeconds(5) };
            using HttpResponseMessage respuesta = await cliente.GetAsync(destino, ct).ConfigureAwait(false);
            return respuesta.IsSuccessStatusCode ? null : $"http_{(int)respuesta.StatusCode}";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return "tiempo_agotado";
        }
        catch (HttpRequestException)
        {
            return "no_responde";
        }
    }
}

/// <summary>Comprobador simulado de la web.</summary>
public sealed class ComprobadorWebSimulado : IComprobadorWeb
{
    private readonly bool _disponible;

    /// <summary>Crea el comprobador.</summary>
    /// <param name="disponible">True si la web simulada responde.</param>
    public ComprobadorWebSimulado(bool disponible = true)
    {
        _disponible = disponible;
    }

    /// <inheritdoc />
    public Task<string?> ComprobarAsync(CancellationToken ct) => Task.FromResult<string?>(_disponible ? null : "no_responde");
}

/// <summary>Opciones de una ejecucion.</summary>
public sealed record OpcionesEjecucion
{
    /// <summary>Numero de muestras de las mediciones de latencia (minimo 50 para ser concluyente).</summary>
    public int Muestras { get; init; } = MedidorLatencia.MuestrasMinimas;

    /// <summary>Frecuencia de la emisora de referencia en Hz (HW-SDR-04).</summary>
    public double? ReferenciaHz { get; init; }

    /// <summary>Tasa de muestreo del SDR en Hz.</summary>
    public double TasaSdrHz { get; init; } = 2_400_000;

    /// <summary>Duracion de la captura del SDR en segundos virtuales.</summary>
    public double DuracionCapturaSegundos { get; init; } = 10;

    /// <summary>Carpeta donde guardar la captura si se activa la grabacion opcional (null = no grabar).</summary>
    public string? CarpetaGrabacion { get; init; }

    /// <summary>Captura grabada que se reproduce en lugar de usar un receptor.</summary>
    public string? ReproducirCaptura { get; init; }

    /// <summary>Fabricante del adaptador serie o de audio (opcional, para la ficha de compatibilidad).</summary>
    public string? FabricanteAdaptador { get; init; }

    /// <summary>Duracion de la prueba larga en horas.</summary>
    public double HorasLarga { get; init; } = 8;
}

/// <summary>Todo lo que necesita una prueba para ejecutarse.</summary>
public sealed class ContextoPruebas
{
    /// <summary>True si todo se ejecuta contra dispositivos simulados.</summary>
    public bool Simulado { get; init; }

    /// <summary>True para omitir todas las pruebas que transmiten.</summary>
    public bool SoloLectura { get; init; }

    /// <summary>True si el usuario dio la orden explicita de transmitir.</summary>
    public bool OrdenTransmitir { get; init; }

    /// <summary>Entrada y salida con el usuario.</summary>
    public required IInteractor Interactor { get; init; }

    /// <summary>Traductor de mensajes.</summary>
    public required Traductor Traductor { get; init; }

    /// <summary>Reloj.</summary>
    public required IReloj Reloj { get; init; }

    /// <summary>Acceso a dispositivos.</summary>
    public required IProveedorDispositivos Dispositivos { get; init; }

    /// <summary>Inyector de fallos.</summary>
    public required IInyectorFallos Fallos { get; init; }

    /// <summary>Comprobador de la web (para las pruebas extremo a extremo).</summary>
    public IComprobadorWeb Web { get; init; } = new ComprobadorWebSimulado(false);

    /// <summary>Verificador del entorno.</summary>
    public required IVerificadorEntorno VerificadorEntorno { get; init; }

    /// <summary>Lector de variables de entorno.</summary>
    public Func<string, string?> LeerEntorno { get; init; } = nombre => Environment.GetEnvironmentVariable(nombre);

    /// <summary>Historial de mediciones para detectar regresiones (opcional).</summary>
    public HistorialMedidas? Historial { get; init; }

    /// <summary>Opciones.</summary>
    public OpcionesEjecucion Opciones { get; init; } = new();

    /// <summary>Version de la herramienta y de los componentes.</summary>
    public string VersionApp { get; init; } = InfoSistema.VersionApp();

    /// <summary>Sistema operativo y arquitectura.</summary>
    public string Sistema { get; init; } = InfoSistema.Sistema();

    /// <summary>Fuente de la fecha (se puede fijar en las pruebas).</summary>
    public Func<DateTimeOffset> AhoraUtc { get; init; } = () => DateTimeOffset.UtcNow;

    /// <summary>Traduce una clave.</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="argumentos">Argumentos de formato.</param>
    /// <returns>Texto en el idioma del usuario.</returns>
    public string T(string clave, params object[] argumentos) => Traductor.T(clave, argumentos);
}

/// <summary>Informacion de version y sistema que va a cada resultado.</summary>
public static class InfoSistema
{
    /// <summary>Version de la herramienta (tres numeros: una version de cuatro se confundiria con una direccion IP).</summary>
    /// <returns>Texto de version.</returns>
    public static string VersionApp()
    {
        Version? v = typeof(InfoSistema).Assembly.GetName().Version;
        return v is null ? "ra-pruebas 0.0.0" : $"ra-pruebas {v.Major}.{v.Minor}.{v.Build}";
    }

    /// <summary>Sistema operativo y arquitectura.</summary>
    /// <returns>Texto del sistema.</returns>
    public static string Sistema()
        => $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()} / {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}";

    /// <summary>Familia del sistema operativo.</summary>
    /// <returns>windows, linux o macos.</returns>
    public static string Familia()
    {
        if (OperatingSystem.IsWindows())
        {
            return "windows";
        }

        return OperatingSystem.IsMacOS() ? "macos" : "linux";
    }
}
