namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Perfil de un radio: todo lo necesario para conectarlo (modelo, puerto, comunicacion, PTT, split, transverter).
/// Un usuario puede tener varios perfiles y un unico perfil activo a la vez.
/// </summary>
/// <remarks>
/// <para>Es un registro inmutable: para cambiar algo se usa <c>with</c>.</para>
/// <para>Nunca contiene credenciales. Las rutas locales (puerto) se retiran al exportarlo.</para>
/// </remarks>
public sealed record PerfilRadio
{
    /// <summary>Identificador unico del perfil.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Nombre del perfil, unico por usuario (por ejemplo "HF - FT-891").</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Fabricante del radio.</summary>
    public string Fabricante { get; init; } = string.Empty;

    /// <summary>Nombre del modelo.</summary>
    public string NombreModelo { get; init; } = string.Empty;

    /// <summary>Identificador del modelo en el motor Hamlib (0 si solo se usa el respaldo nativo).</summary>
    public int IdModeloHamlib { get; init; }

    /// <summary>Nombre del valor equivalente del CAT nativo (respaldo), por ejemplo "YaesuFt891" o "Automatico".</summary>
    public string? ModeloNativo { get; init; }

    /// <summary>Tipo de conexion.</summary>
    public TipoConexionPerfil TipoConexion { get; init; } = TipoConexionPerfil.Hamlib;

    /// <summary>Puerto serie ("COM3", "/dev/ttyUSB0") o, en radios de red, "host:puerto".</summary>
    public string Puerto { get; init; } = string.Empty;

    /// <summary>Velocidad en baudios.</summary>
    public int Baudios { get; init; } = 38400;

    /// <summary>Bits de datos (7 u 8).</summary>
    public int BitsDeDatos { get; init; } = 8;

    /// <summary>Paridad.</summary>
    public ParidadSerie Paridad { get; init; } = ParidadSerie.Ninguna;

    /// <summary>Bits de parada (1 o 2).</summary>
    public int BitsDeParada { get; init; } = 1;

    /// <summary>Control de flujo.</summary>
    public ControlFlujoSerie ControlFlujo { get; init; } = ControlFlujoSerie.Ninguno;

    /// <summary>Estado de la linea DTR al abrir el puerto.</summary>
    public EstadoLineaSerie EstadoDtr { get; init; } = EstadoLineaSerie.SinCambio;

    /// <summary>Estado de la linea RTS al abrir el puerto.</summary>
    public EstadoLineaSerie EstadoRts { get; init; } = EstadoLineaSerie.SinCambio;

    /// <summary>Direccion CI-V de los Icom (0 a 255). Null usa la del modelo.</summary>
    public int? DireccionCiv { get; init; }

    /// <summary>Metodo de PTT.</summary>
    public MetodoPttPerfil MetodoPtt { get; init; } = MetodoPttPerfil.Cat;

    /// <summary>Puerto propio para el PTT por DTR o RTS. Vacio usa el mismo puerto de control.</summary>
    public string? PuertoPtt { get; init; }

    /// <summary>
    /// Ajustes de PTT (dispositivo, pin, polaridad, retardo, cola, limite, vigilancia). Un perfil guardado antes de existir este bloque
    /// se lee con los valores por defecto.
    /// </summary>
    public ConfiguracionPtt Ptt { get; init; } = ConfiguracionPtt.PorDefecto;

    /// <summary>Modo split.</summary>
    public ModoSplit Split { get; init; } = ModoSplit.Ninguno;

    /// <summary>Desplazamiento en Hz que aplica el split simulado a la frecuencia de transmision.</summary>
    public int DesplazamientoSplitSimuladoHz { get; init; }

    /// <summary>
    /// Desplazamiento de transverter en Hz: la frecuencia mostrada es la de la banda de operacion y
    /// la enviada al radio es la de FI (mostrada menos este desplazamiento).
    /// </summary>
    public long DesplazamientoTransverterHz { get; init; }

    /// <summary>Intervalo entre lecturas de estado, en milisegundos.</summary>
    public int IntervaloPollingMs { get; init; } = 250;

    /// <summary>Potencia maxima del radio en vatios (para convertir el nivel de potencia).</summary>
    public double PotenciaMaximaVatios { get; init; } = 100.0;

    /// <summary>Host de un rigctld externo (solo en <see cref="TipoConexionPerfil.RigctldExterno"/>).</summary>
    public string HostRigctld { get; init; } = "localhost";

    /// <summary>Puerto TCP de un rigctld externo.</summary>
    public int PuertoRigctld { get; init; } = 4532;

    /// <summary>Estado de aprobacion.</summary>
    public EstadoAprobacionPerfil Estado { get; init; } = EstadoAprobacionPerfil.Aprobado;

    /// <summary>Origen del perfil.</summary>
    public OrigenPerfil Origen { get; init; } = OrigenPerfil.Local;

    /// <summary>Fecha de creacion.</summary>
    public DateTimeOffset FechaCreacion { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Fecha de la ultima modificacion.</summary>
    public DateTimeOffset FechaModificacion { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>True si el perfil se puede activar (esta aprobado).</summary>
    public bool EsActivable => Estado == EstadoAprobacionPerfil.Aprobado;

    /// <summary>Texto corto para mostrar el radio del perfil.</summary>
    public string DescripcionModelo => string.IsNullOrWhiteSpace(NombreModelo) ? Fabricante : $"{Fabricante} {NombreModelo}".Trim();
}
