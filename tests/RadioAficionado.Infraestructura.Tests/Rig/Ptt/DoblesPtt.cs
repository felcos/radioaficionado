using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Infraestructura.Tests.Rig.Ptt;

/// <summary>Dispositivo HID de prueba: anota los informes escritos y permite simular que se desenchufa.</summary>
public sealed class HidFalso : IDispositivoHid
{
    private readonly object _candado = new();
    private readonly List<byte[]> _informes = new();

    /// <summary>False simula que la tarjeta se desenchufo.</summary>
    public bool Presente { get; set; } = true;

    /// <summary>Longitud maxima del informe de salida.</summary>
    public int Longitud { get; set; } = 5;

    /// <summary>Si no es null, <see cref="Escribir"/> lanza esta excepcion.</summary>
    public Exception? FalloEscritura { get; set; }

    /// <summary>Milisegundos que tarda en escribir (para probar el limite de espera).</summary>
    public int RetardoEscrituraMs { get; set; }

    /// <summary>True una vez cerrado.</summary>
    public bool Cerrado { get; private set; }

    /// <summary>Informes escritos, en orden.</summary>
    public IReadOnlyList<byte[]> Informes
    {
        get
        {
            lock (_candado)
            {
                return _informes.ToList();
            }
        }
    }

    /// <inheritdoc />
    public bool EstaPresente => Presente && !Cerrado;

    /// <inheritdoc />
    public int LongitudInformeSalida => Longitud;

    /// <inheritdoc />
    public void Escribir(ReadOnlySpan<byte> informe)
    {
        if (RetardoEscrituraMs > 0)
        {
            Thread.Sleep(RetardoEscrituraMs);
        }

        if (FalloEscritura is not null)
        {
            throw FalloEscritura;
        }

        if (!Presente)
        {
            throw new IOException("Dispositivo desconectado.");
        }

        lock (_candado)
        {
            _informes.Add(informe.ToArray());
        }
    }

    /// <inheritdoc />
    public void Dispose() => Cerrado = true;
}

/// <summary>Proveedor de HID de prueba: lista dispositivos configurados y devuelve un <see cref="HidFalso"/> por ruta.</summary>
public sealed class ProveedorHidFalso : IProveedorHid
{
    private readonly Dictionary<string, HidFalso> _instancias = new(StringComparer.Ordinal);

    /// <summary>Motivo por el que no se puede enumerar (null si se puede).</summary>
    public string? MotivoNoDisponible { get; set; }

    /// <summary>Dispositivos que devuelve <see cref="Listar"/>.</summary>
    public List<InformacionHid> Dispositivos { get; } = new();

    /// <summary>Fallos al abrir por ruta (por ejemplo permisos u ocupado).</summary>
    public Dictionary<string, Exception> FallosApertura { get; } = new(StringComparer.Ordinal);

    /// <summary>Numero de aperturas realizadas.</summary>
    public int Aperturas { get; private set; }

    /// <summary>Anade una tarjeta compatible (CM108B, 0d8c:0012) y devuelve su ruta.</summary>
    /// <param name="ruta">Ruta del dispositivo.</param>
    /// <param name="nombre">Nombre.</param>
    /// <returns>La ruta.</returns>
    public string AnadirCm108(string ruta, string nombre = "USB Audio Device")
    {
        Dispositivos.Add(new InformacionHid(ruta, 0x0D8C, 0x0012, nombre, null));
        return ruta;
    }

    /// <summary>Instancia abierta (o la que se abriria) de una ruta.</summary>
    /// <param name="ruta">Ruta.</param>
    /// <returns>Dispositivo de prueba.</returns>
    public HidFalso Instancia(string ruta)
    {
        if (!_instancias.TryGetValue(ruta, out HidFalso? hid))
        {
            hid = new HidFalso();
            _instancias[ruta] = hid;
        }

        return hid;
    }

    /// <inheritdoc />
    public IReadOnlyList<InformacionHid> Listar() => Dispositivos.ToList();

    /// <inheritdoc />
    public IDispositivoHid Abrir(string ruta)
    {
        if (FallosApertura.TryGetValue(ruta, out Exception? fallo))
        {
            throw fallo;
        }

        if (!Dispositivos.Any(d => d.Ruta == ruta))
        {
            throw new IOException("El dispositivo no existe.");
        }

        Aperturas++;
        HidFalso hid = Instancia(ruta);
        if (hid.Cerrado)
        {
            // Una reapertura entrega una instancia nueva (como el sistema real).
            hid = new HidFalso { Presente = hid.Presente, Longitud = hid.Longitud };
            _instancias[ruta] = hid;
        }

        return hid;
    }
}

/// <summary>Linea GPIO de prueba.</summary>
public sealed class PuertoGpioFalso : IPuertoGpio
{
    /// <summary>Niveles escritos, en orden (el primero es el nivel inicial).</summary>
    public List<bool> Niveles { get; } = new();

    /// <summary>Si no es null, escribir lanza esta excepcion.</summary>
    public Exception? FalloEscritura { get; set; }

    /// <summary>True una vez cerrada.</summary>
    public bool Cerrado { get; private set; }

    /// <inheritdoc />
    public bool Nivel
    {
        get => Niveles.Count > 0 && Niveles[^1];
        set
        {
            if (FalloEscritura is not null)
            {
                throw FalloEscritura;
            }

            Niveles.Add(value);
        }
    }

    /// <inheritdoc />
    public void Dispose() => Cerrado = true;
}

/// <summary>Proveedor de GPIO de prueba.</summary>
public sealed class ProveedorGpioFalso : IProveedorGpio
{
    /// <summary>Motivo de no disponibilidad (null si esta disponible).</summary>
    public string? Motivo { get; set; }

    /// <summary>Chips que devuelve.</summary>
    public List<string> Chips { get; } = new() { "gpiochip0" };

    /// <summary>Fallo al abrir (por ejemplo permisos).</summary>
    public Exception? FalloApertura { get; set; }

    /// <summary>Lineas abiertas: chip, linea y puerto.</summary>
    public List<(string Chip, int Linea, bool NivelInicial, PuertoGpioFalso Puerto)> Abiertas { get; } = new();

    /// <inheritdoc />
    public string? MotivoNoDisponible => Motivo;

    /// <inheritdoc />
    public IReadOnlyList<string> ListarChips() => Chips.ToList();

    /// <inheritdoc />
    public IPuertoGpio Abrir(string chip, int linea, bool nivelInicial)
    {
        if (FalloApertura is not null)
        {
            throw FalloApertura;
        }

        PuertoGpioFalso puerto = new();
        puerto.Niveles.Add(nivelInicial);
        Abiertas.Add((chip, linea, nivelInicial, puerto));
        return puerto;
    }
}

/// <summary>Reloj cuyos temporizadores no se disparan solos (el tiempo solo avanza si la prueba lo ordena).</summary>
public sealed class RelojInertePtt : TimeProvider
{
    private long _ticks;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Avanza el reloj.</summary>
    /// <param name="tiempo">Tiempo a avanzar.</param>
    public void Avanzar(TimeSpan tiempo) => Interlocked.Add(ref _ticks, tiempo.Ticks);

    /// <inheritdoc />
    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero).AddTicks(Interlocked.Read(ref _ticks));

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new TemporizadorInerte();

    private sealed class TemporizadorInerte : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Controlador de PTT de prueba: anota las llamadas y permite inyectar fallos y latencia.</summary>
public sealed class ControladorPttFalso : IControladorPtt
{
    private readonly object _candado = new();
    private readonly List<string> _llamadas = new();

    /// <summary>Metodo que simula.</summary>
    public MetodoPttPerfil Metodo { get; set; } = MetodoPttPerfil.TarjetaCm108;

    /// <summary>Fallos por nombre de llamada ("REPOSO", "ACTIVAR", "LIBERAR").</summary>
    public Dictionary<string, Exception> Fallos { get; } = new();

    /// <summary>Valor que devuelve la lectura de la salida (null: no se puede leer).</summary>
    public bool? Lectura { get; set; }

    /// <summary>True una vez liberado el controlador.</summary>
    public bool Liberado { get; private set; }

    /// <summary>Llamadas recibidas, en orden.</summary>
    public IReadOnlyList<string> Llamadas
    {
        get
        {
            lock (_candado)
            {
                return _llamadas.ToList();
            }
        }
    }

    /// <inheritdoc />
    public CapacidadesControladorPtt Capacidades => new(Metodo, Lectura.HasValue, true, "falso");

    /// <inheritdoc />
    public bool EstaActivo { get; private set; }

    /// <inheritdoc />
    public event EventHandler<string>? DispositivoDesconectado;

    /// <summary>Simula que el dispositivo se desenchufa.</summary>
    /// <param name="detalle">Detalle.</param>
    public void SimularDesconexion(string detalle = "falso") => DispositivoDesconectado?.Invoke(this, detalle);

    private void Anotar(string llamada, string clave)
    {
        lock (_candado)
        {
            _llamadas.Add(llamada);
        }

        if (Fallos.TryGetValue(clave, out Exception? fallo))
        {
            throw fallo;
        }
    }

    /// <inheritdoc />
    public Task PonerEnReposoAsync(CancellationToken ct = default)
    {
        Anotar("REPOSO", "REPOSO");
        EstaActivo = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ActivarAsync(CancellationToken ct = default)
    {
        Anotar("ACTIVAR", "ACTIVAR");
        EstaActivo = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task LiberarAsync(CancellationToken ct = default)
    {
        Anotar("LIBERAR", "LIBERAR");
        EstaActivo = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool?> LeerActivoAsync(CancellationToken ct = default)
    {
        Anotar("LEER", "LEER");
        return Task.FromResult(Lectura.HasValue ? (bool?)EstaActivo : null);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Liberado = true;
        lock (_candado)
        {
            _llamadas.Add("DISPOSE");
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>Fabrica de controladores de prueba: entrega los controladores que la prueba prepare.</summary>
public sealed class FabricaControladoresPttFalsa : IFabricaControladoresPtt
{
    /// <summary>Controladores creados, en orden.</summary>
    public List<ControladorPttFalso> Creados { get; } = new();

    /// <summary>Gancho para preparar cada controlador nuevo.</summary>
    public Action<ControladorPttFalso>? Preparar { get; set; }

    /// <summary>Si es true, devuelve null (metodo no disponible).</summary>
    public bool NoDisponible { get; set; }

    /// <inheritdoc />
    public IControladorPtt? CrearHardwarePropio(PerfilRadio perfil)
    {
        if (NoDisponible || perfil.MetodoPtt is not (MetodoPttPerfil.TarjetaCm108 or MetodoPttPerfil.PinGpio))
        {
            return null;
        }

        ControladorPttFalso controlador = new() { Metodo = perfil.MetodoPtt };
        Preparar?.Invoke(controlador);
        Creados.Add(controlador);
        return controlador;
    }
}
