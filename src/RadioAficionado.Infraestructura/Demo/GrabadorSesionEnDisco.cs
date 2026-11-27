using System.Globalization;
using System.Text;
using System.Text.Json;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>Motivo por el que termino una grabacion.</summary>
public enum MotivoFinGrabacion
{
    /// <summary>El usuario pulso Parar.</summary>
    Usuario,

    /// <summary>El disco libre quedo por debajo del minimo o se lleno.</summary>
    DiscoInsuficiente
}

/// <summary>
/// Graba una sesion de forma incremental en una carpeta de trabajo (un evento por linea, con volcado inmediato, y audio en segmentos de
/// 60 s) y la empaqueta en un <c>.rasesion</c> al parar. Si la aplicacion se cierra de golpe queda la carpeta de trabajo, que
/// <see cref="RepositorioSesionesEnDisco"/> sabe recuperar hasta el ultimo evento valido.
/// </summary>
/// <remarks>
/// <para>Sin perdida de eventos: el orden se asigna al registrar (no al leer) y cada linea se vuelca antes de volver.</para>
/// <para>Disco: si el espacio libre baja del minimo (o la escritura falla por disco lleno) la grabacion se detiene y la sesion se cierra
/// integra; se avisa por <see cref="GrabacionDetenida"/>.</para>
/// </remarks>
public sealed class GrabadorSesionEnDisco : IGrabadorSesion
{
    /// <summary>Segundos de audio por segmento.</summary>
    public const int SegundosPorSegmento = 60;

    /// <summary>Tasa de muestreo del audio grabado.</summary>
    public const int TasaAudioHz = 12000;

    /// <summary>Sufijo de las carpetas de trabajo (grabaciones sin cerrar).</summary>
    public const string SufijoTrabajo = ".trabajo";

    private readonly object _bloqueo = new();
    private readonly string _carpetaRaiz;
    private readonly TimeProvider _reloj;
    private readonly Func<string, long> _espacioLibre;
    private readonly long _espacioMinimoBytes;
    private readonly string _versionAplicacion;
    private string? _carpetaTrabajo;
    private ManifiestoSesion? _manifiesto;
    private StreamWriter? _eventos;
    private FileStream? _audio;
    private long _muestrasEnSegmento;
    private DateTimeOffset _inicio;
    private long _orden;
    private long _eventosDesdeComprobacion;
    private readonly Dictionary<string, long> _contadores = new(StringComparer.Ordinal);
    private bool _hayAudio;
    private DateTimeOffset? _ultimoInicioSegmento;

    /// <summary>Crea el grabador.</summary>
    /// <param name="carpetaRaiz">Carpeta de las sesiones del usuario.</param>
    /// <param name="reloj">Reloj (el de sesion en demo y reproduccion).</param>
    /// <param name="versionAplicacion">Version de la aplicacion para el manifiesto.</param>
    /// <param name="espacioMinimoBytes">Espacio libre minimo para seguir grabando.</param>
    /// <param name="espacioLibre">Funcion que da el espacio libre de una ruta (inyectable en pruebas).</param>
    public GrabadorSesionEnDisco(string carpetaRaiz, TimeProvider? reloj = null, string versionAplicacion = "1.0", long espacioMinimoBytes = 100L * 1024 * 1024, Func<string, long>? espacioLibre = null)
    {
        if (string.IsNullOrWhiteSpace(carpetaRaiz))
        {
            throw new ArgumentException("La carpeta de sesiones es obligatoria.", nameof(carpetaRaiz));
        }

        _carpetaRaiz = Path.GetFullPath(carpetaRaiz);
        _reloj = reloj ?? TimeProvider.System;
        _versionAplicacion = versionAplicacion;
        _espacioMinimoBytes = espacioMinimoBytes;
        _espacioLibre = espacioLibre ?? EspacioLibreDelSistema;
    }

    /// <summary>Se dispara cuando la grabacion se detiene sola (disco insuficiente); lleva la ruta del <c>.rasesion</c> integro.</summary>
    public event EventHandler<(MotivoFinGrabacion Motivo, string Ruta)>? GrabacionDetenida;

    /// <inheritdoc />
    public bool Grabando
    {
        get
        {
            lock (_bloqueo)
            {
                return _eventos is not null;
            }
        }
    }

    /// <inheritdoc />
    public Guid? SesionActual
    {
        get
        {
            lock (_bloqueo)
            {
                return _manifiesto?.Id;
            }
        }
    }

    /// <inheritdoc />
    public long Eventos
    {
        get
        {
            lock (_bloqueo)
            {
                return _orden;
            }
        }
    }

    /// <summary>Ruta de la carpeta de trabajo de la grabacion en curso.</summary>
    public string? CarpetaTrabajo
    {
        get
        {
            lock (_bloqueo)
            {
                return _carpetaTrabajo;
            }
        }
    }

    /// <inheritdoc />
    public Task<Guid> IniciarAsync(ManifiestoSesion manifiestoInicial, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(manifiestoInicial);
        lock (_bloqueo)
        {
            if (_eventos is not null)
            {
                throw new InvalidOperationException("Ya hay una grabacion en curso.");
            }

            if (_espacioLibre(_carpetaRaiz) < _espacioMinimoBytes)
            {
                throw new IOException("Espacio insuficiente para grabar.");
            }

            Directory.CreateDirectory(_carpetaRaiz);
            _manifiesto = manifiestoInicial;
            _manifiesto.VersionEsquema = ManifiestoSesion.VersionActual;
            _manifiesto.VersionAplicacion = _versionAplicacion;
            _manifiesto.Id = _manifiesto.Id == Guid.Empty ? Guid.NewGuid() : _manifiesto.Id;
            _inicio = _reloj.GetUtcNow();
            _manifiesto.InicioUtc = _inicio;
            _carpetaTrabajo = Path.Combine(_carpetaRaiz, _manifiesto.Id.ToString("N") + SufijoTrabajo);
            Directory.CreateDirectory(Path.Combine(_carpetaTrabajo, "audio"));
            File.WriteAllText(Path.Combine(_carpetaTrabajo, PartesSesion.Manifiesto), JsonSerializer.Serialize(_manifiesto, OpcionesJsonSesion.OpcionesLegibles), new UTF8Encoding(false));
            _eventos = new StreamWriter(new FileStream(Path.Combine(_carpetaTrabajo, PartesSesion.Eventos), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
            {
                AutoFlush = true
            };
            _orden = 0;
            _eventosDesdeComprobacion = 0;
            _contadores.Clear();
            _hayAudio = false;
            _ultimoInicioSegmento = null;
            return Task.FromResult(_manifiesto.Id);
        }
    }

    /// <inheritdoc />
    public void Registrar(string tipo, object? datos)
    {
        bool detener = false;
        lock (_bloqueo)
        {
            if (_eventos is null)
            {
                return;
            }

            DateTimeOffset ahora = _reloj.GetUtcNow();
            EventoSesion evento = EventoSesion.Crear(tipo, Math.Round((ahora - _inicio).TotalSeconds, 3), ahora, datos);
            detener = !EscribirEvento(evento);
        }

        if (detener)
        {
            DetenerPorDisco();
        }
    }

    /// <summary>Registra un evento ya construido conservando su tiempo relativo (volcado del buffer circular).</summary>
    /// <param name="evento">Evento con su tiempo relativo original; se le reasigna el orden.</param>
    internal void RegistrarConTiempo(EventoSesion evento)
    {
        lock (_bloqueo)
        {
            if (_eventos is null)
            {
                return;
            }

            EscribirEvento(evento);
        }
    }

    /// <inheritdoc />
    public void RegistrarAudio(ReadOnlyMemory<short> muestras)
    {
        bool detener = false;
        lock (_bloqueo)
        {
            if (_eventos is null || _carpetaTrabajo is null)
            {
                return;
            }

            try
            {
                ReadOnlySpan<short> restante = muestras.Span;
                while (!restante.IsEmpty)
                {
                    if (_audio is null || _muestrasEnSegmento >= (long)SegundosPorSegmento * TasaAudioHz)
                    {
                        if (_espacioLibre(_carpetaRaiz) < _espacioMinimoBytes)
                        {
                            detener = true;
                            break;
                        }

                        AbrirSegmento();
                    }

                    long libres = ((long)SegundosPorSegmento * TasaAudioHz) - _muestrasEnSegmento;
                    int cuantas = (int)Math.Min(libres, restante.Length);
                    byte[] bytes = new byte[cuantas * 2];
                    for (int i = 0; i < cuantas; i++)
                    {
                        short m = restante[i];
                        bytes[i * 2] = (byte)(m & 0xFF);
                        bytes[(i * 2) + 1] = (byte)((m >> 8) & 0xFF);
                    }

                    _audio!.Write(bytes, 0, bytes.Length);
                    _audio.Flush();
                    _muestrasEnSegmento += cuantas;
                    restante = restante[cuantas..];
                }
            }
            catch (IOException)
            {
                detener = true;
            }
        }

        if (detener)
        {
            DetenerPorDisco();
        }
    }

    /// <inheritdoc />
    public async Task<string> DetenerAsync(CancellationToken ct = default)
    {
        string carpeta;
        ManifiestoSesion manifiesto;
        lock (_bloqueo)
        {
            if (_eventos is null || _carpetaTrabajo is null || _manifiesto is null)
            {
                throw new InvalidOperationException("No hay ninguna grabacion en curso.");
            }

            _eventos.Dispose();
            _eventos = null;
            _audio?.Dispose();
            _audio = null;
            carpeta = _carpetaTrabajo;
            manifiesto = _manifiesto;
            manifiesto.DuracionSegundos = Math.Round((_reloj.GetUtcNow() - _inicio).TotalSeconds, 3);
            manifiesto.Contadores = new Dictionary<string, long>(_contadores);
            manifiesto.Pistas = new List<string> { "eventos" };
            if (_hayAudio)
            {
                manifiesto.Pistas.Add("audio");
            }
        }

        string ruta = await CerrarAsync(carpeta, manifiesto, ct).ConfigureAwait(false);
        lock (_bloqueo)
        {
            _carpetaTrabajo = null;
            _manifiesto = null;
        }

        return ruta;
    }

    /// <summary>Cierra una carpeta de trabajo: calcula huellas, escribe el manifiesto final y empaqueta (usado tambien por la recuperacion).</summary>
    /// <param name="carpeta">Carpeta de trabajo.</param>
    /// <param name="manifiesto">Manifiesto final (sin huellas).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ruta del <c>.rasesion</c>.</returns>
    internal static async Task<string> CerrarAsync(string carpeta, ManifiestoSesion manifiesto, CancellationToken ct)
    {
        ContenidoCarpetaSesion contenido = new(carpeta);
        Dictionary<string, string> huellas = new(StringComparer.Ordinal);
        foreach (EntradaContenido entrada in contenido.Entradas.Where(e => e.Ruta != PartesSesion.Manifiesto))
        {
            await using Stream flujo = contenido.Abrir(entrada.Ruta);
            using System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create();
            byte[] hash = await sha.ComputeHashAsync(flujo, ct).ConfigureAwait(false);
            huellas[entrada.Ruta] = Convert.ToHexString(hash).ToLowerInvariant();
        }

        manifiesto.Huellas = huellas;
        await File.WriteAllTextAsync(Path.Combine(carpeta, PartesSesion.Manifiesto), JsonSerializer.Serialize(manifiesto, OpcionesJsonSesion.OpcionesLegibles), new UTF8Encoding(false), ct).ConfigureAwait(false);

        string raiz = Path.GetDirectoryName(carpeta)!;
        string nombre = manifiesto.InicioUtc.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) + "_" + manifiesto.Id.ToString("N")[..8] + EmpaquetadorRasesion.Extension;
        string destino = Path.Combine(raiz, nombre);
        await EmpaquetadorRasesion.EmpaquetarAsync(carpeta, destino, ct).ConfigureAwait(false);
        Directory.Delete(carpeta, recursive: true);
        return destino;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Grabando)
        {
            try
            {
                await DetenerAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Al liberar no se propaga: la carpeta de trabajo queda para recuperar.
            }
        }
    }

    private bool EscribirEvento(EventoSesion evento)
    {
        try
        {
            _orden++;
            evento.Orden = _orden;
            _eventos!.WriteLine(JsonSerializer.Serialize(evento, OpcionesJsonSesion.Opciones));
            _contadores[evento.Tipo] = _contadores.GetValueOrDefault(evento.Tipo) + 1;
            _eventosDesdeComprobacion++;
            if (_eventosDesdeComprobacion >= 100)
            {
                _eventosDesdeComprobacion = 0;
                if (_espacioLibre(_carpetaRaiz) < _espacioMinimoBytes)
                {
                    return false;
                }
            }

            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private void AbrirSegmento()
    {
        _audio?.Dispose();

        // El audio es continuo: si el segmento anterior se lleno, el siguiente empieza 60 s despues aunque el reloj no haya avanzado
        // (evita que dos segmentos colisionen en el nombre y se pierdan muestras).
        DateTimeOffset ahora = _reloj.GetUtcNow();
        DateTimeOffset inicioSegmento = _ultimoInicioSegmento is { } previo && ahora < previo.AddSeconds(SegundosPorSegmento) ? previo.AddSeconds(SegundosPorSegmento) : ahora;
        _ultimoInicioSegmento = inicioSegmento;
        string nombre = "audio/" + inicioSegmento.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) + ".pcm";
        string ruta = Path.Combine(_carpetaTrabajo!, nombre);
        _audio = new FileStream(ruta, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        _muestrasEnSegmento = 0;
        _hayAudio = true;
        EscribirEvento(EventoSesion.Crear("audio", Math.Round((inicioSegmento - _inicio).TotalSeconds, 3), inicioSegmento, new { archivo = nombre, tasaHz = TasaAudioHz }));
    }

    private void DetenerPorDisco()
    {
        string ruta;
        try
        {
            // Bloqueo sincrono inevitable: se llama desde la ruta de escritura sincrona (EscribirEvento/audio), cuya interfaz
            // no es asincrona. DetenerAsync usa ConfigureAwait(false) y no depende de un contexto de sincronizacion.
            ruta = DetenerAsync().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            return;
        }

        GrabacionDetenida?.Invoke(this, (MotivoFinGrabacion.DiscoInsuficiente, ruta));
    }

    private static long EspacioLibreDelSistema(string ruta)
    {
        try
        {
            string? raiz = Path.GetPathRoot(Path.GetFullPath(ruta));
            return string.IsNullOrWhiteSpace(raiz) ? long.MaxValue : new DriveInfo(raiz).AvailableFreeSpace;
        }
        catch (Exception)
        {
            return long.MaxValue;
        }
    }
}

/// <summary>
/// Buffer circular de los ultimos segundos de sesion (eventos y audio) para "guardar el ultimo minuto con un clic" y para la
/// grabacion automatica alrededor de cada contacto.
/// </summary>
public sealed class BufferCircularSesion
{
    private readonly object _bloqueo = new();
    private readonly TimeProvider _reloj;
    private readonly TimeSpan _ventana;
    private readonly DateTimeOffset _inicio;
    private readonly LinkedList<(DateTimeOffset Utc, string Tipo, object? Datos)> _eventos = new();
    private readonly LinkedList<(DateTimeOffset Utc, short[] Muestras)> _audio = new();

    /// <summary>Crea el buffer.</summary>
    /// <param name="ventana">Duracion que se conserva (por defecto, 60 s).</param>
    /// <param name="reloj">Reloj.</param>
    public BufferCircularSesion(TimeSpan? ventana = null, TimeProvider? reloj = null)
    {
        _ventana = ventana ?? TimeSpan.FromSeconds(60);
        _reloj = reloj ?? TimeProvider.System;
        _inicio = _reloj.GetUtcNow();
    }

    /// <summary>Anota un evento.</summary>
    /// <param name="tipo">Tipo.</param>
    /// <param name="datos">Datos.</param>
    public void Registrar(string tipo, object? datos)
    {
        lock (_bloqueo)
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            _eventos.AddLast((ahora, tipo, datos));
            Recortar(ahora);
        }
    }

    /// <summary>Anota audio.</summary>
    /// <param name="muestras">Muestras PCM a 12 000 Hz.</param>
    public void RegistrarAudio(ReadOnlyMemory<short> muestras)
    {
        lock (_bloqueo)
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            _audio.AddLast((ahora, muestras.ToArray()));
            Recortar(ahora);
        }
    }

    /// <summary>Numero de eventos en el buffer.</summary>
    public int Eventos
    {
        get
        {
            lock (_bloqueo)
            {
                return _eventos.Count;
            }
        }
    }

    /// <summary>Vuelca el contenido actual a una sesion nueva ya empaquetada.</summary>
    /// <param name="carpetaRaiz">Carpeta de sesiones.</param>
    /// <param name="manifiesto">Datos de la sesion (nombre, origen, escenario...).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ruta del <c>.rasesion</c>.</returns>
    public async Task<string> GuardarAsync(string carpetaRaiz, ManifiestoSesion manifiesto, CancellationToken ct = default)
    {
        (DateTimeOffset Utc, string Tipo, object? Datos)[] eventos;
        (DateTimeOffset Utc, short[] Muestras)[] audio;
        lock (_bloqueo)
        {
            eventos = _eventos.ToArray();
            audio = _audio.ToArray();
        }

        DateTimeOffset primero = eventos.Length > 0 ? eventos[0].Utc : (audio.Length > 0 ? audio[0].Utc : _reloj.GetUtcNow());
        TimeProvider relojFijo = new RelojDeVolcado(primero);
        await using GrabadorSesionEnDisco grabador = new(carpetaRaiz, relojFijo);
        await grabador.IniciarAsync(manifiesto, ct).ConfigureAwait(false);
        foreach ((DateTimeOffset utc, string tipo, object? datos) in eventos)
        {
            grabador.RegistrarConTiempo(EventoSesion.Crear(tipo, Math.Round((utc - primero).TotalSeconds, 3), utc, datos));
        }

        foreach ((DateTimeOffset utc, short[] muestras) in audio)
        {
            ((RelojDeVolcado)relojFijo).Fijar(utc);
            grabador.RegistrarAudio(muestras);
        }

        ((RelojDeVolcado)relojFijo).Fijar(eventos.Length > 0 ? eventos[^1].Utc : primero);
        return await grabador.DetenerAsync(ct).ConfigureAwait(false);
    }

    private void Recortar(DateTimeOffset ahora)
    {
        while (_eventos.First is not null && ahora - _eventos.First.Value.Utc > _ventana)
        {
            _eventos.RemoveFirst();
        }

        while (_audio.First is not null && ahora - _audio.First.Value.Utc > _ventana)
        {
            _audio.RemoveFirst();
        }
    }

    private sealed class RelojDeVolcado : TimeProvider
    {
        private DateTimeOffset _ahora;

        /// <summary>Crea el reloj de volcado fijado en el instante inicial indicado.</summary>
        public RelojDeVolcado(DateTimeOffset inicio) => _ahora = inicio;

        /// <summary>Fija el instante que devolvera el reloj a partir de ahora.</summary>
        public void Fijar(DateTimeOffset ahora) => _ahora = ahora;

        public override DateTimeOffset GetUtcNow() => _ahora;
    }
}
