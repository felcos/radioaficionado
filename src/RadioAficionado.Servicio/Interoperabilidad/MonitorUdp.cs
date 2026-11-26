using System.Text;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>Una linea del monitor de UDP.</summary>
/// <param name="Numero">Numero correlativo.</param>
/// <param name="Hora">Hora UTC.</param>
/// <param name="Direccion">"in" (entrante), "out" (saliente) o "info" (suceso del propio monitor).</param>
/// <param name="Tipo">Tipo de mensaje o clasificacion (por ejemplo "Decode" o "malformado").</param>
/// <param name="Remoto">Origen o destino remoto.</param>
/// <param name="Bytes">Tamano del datagrama.</param>
/// <param name="Resumen">Resumen legible del contenido.</param>
/// <param name="Datos">Bytes originales (solo para grabar; no se exponen por la API).</param>
public sealed record EntradaMonitorUdp(long Numero, DateTimeOffset Hora, string Direccion, string Tipo, string Remoto, int Bytes, string Resumen, byte[]? Datos);

/// <summary>Contadores del trafico UDP.</summary>
/// <param name="Recibidos">Datagramas recibidos por el socket.</param>
/// <param name="Procesados">Datagramas validos procesados.</param>
/// <param name="Emitidos">Datagramas emitidos.</param>
/// <param name="DescartadosTamano">Descartados por tamano.</param>
/// <param name="DescartadosFrecuencia">Descartados por superar el limite de frecuencia.</param>
/// <param name="DescartadosMalformados">Descartados por formato invalido.</param>
/// <param name="TiposDesconocidos">Ignorados por tipo desconocido.</param>
/// <param name="OrdenesRechazadas">Ordenes de transmitir rechazadas por origen no autorizado.</param>
public sealed record EstadisticasUdp(
    long Recibidos,
    long Procesados,
    long Emitidos,
    long DescartadosTamano,
    long DescartadosFrecuencia,
    long DescartadosMalformados,
    long TiposDesconocidos,
    long OrdenesRechazadas);

/// <summary>Estado de un componente de red con su causa y la accion recomendada.</summary>
/// <param name="Componente">Nombre del componente ("emisor", "receptor", "n1mm", "wavelog").</param>
/// <param name="Estado">"correcto", "aviso", "error" o "desactivado".</param>
/// <param name="Causa">Explicacion de la situacion.</param>
/// <param name="Accion">Que hacer al respecto (puede estar vacia).</param>
public sealed record DiagnosticoUdp(string Componente, string Estado, string Causa, string Accion);

/// <summary>Una aplicacion conectada por UDP (WSJT-X, JTDX, MSHV, GridTracker...).</summary>
/// <param name="Id">Identificador que anuncia la aplicacion.</param>
/// <param name="Remoto">Direccion remota.</param>
/// <param name="Version">Version anunciada.</param>
/// <param name="Esquema">Esquema negociado.</param>
/// <param name="UltimoLatido">Ultimo mensaje recibido.</param>
/// <param name="FrecuenciaDialHz">Ultima frecuencia de dial conocida.</param>
/// <param name="Modo">Ultimo modo conocido.</param>
/// <param name="IndicativoPropio">Indicativo que usa esa aplicacion.</param>
/// <param name="LocalizadorPropio">Cuadricula que usa esa aplicacion.</param>
/// <param name="Transmitiendo">Esta transmitiendo.</param>
public sealed record ClienteUdp(
    string Id,
    string Remoto,
    string Version,
    uint Esquema,
    DateTimeOffset UltimoLatido,
    long FrecuenciaDialHz,
    string Modo,
    string IndicativoPropio,
    string LocalizadorPropio,
    bool Transmitiendo);

/// <summary>
/// Monitor y diagnostico del trafico UDP: ultimos mensajes entrantes y salientes, contadores, estado de cada componente y
/// aplicaciones conectadas. Es seguro entre hilos y acotado en memoria (500 lineas).
/// </summary>
public sealed class MonitorUdp
{
    /// <summary>Capacidad del anillo de mensajes.</summary>
    public const int Capacidad = 500;

    private readonly object _candado = new();
    private readonly Queue<EntradaMonitorUdp> _entradas = new();
    private readonly Dictionary<string, DiagnosticoUdp> _diagnosticos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ClienteUdp> _clientes = new(StringComparer.Ordinal);
    private readonly TimeProvider _reloj;
    private long _numero;
    private long _recibidos;
    private long _procesados;
    private long _emitidos;
    private long _tamano;
    private long _frecuencia;
    private long _malformados;
    private long _desconocidos;
    private long _rechazadas;

    /// <summary>Se produce al registrar un mensaje.</summary>
    public event EventHandler<EntradaMonitorUdp>? EntradaRegistrada;

    /// <summary>Se produce al cambiar el diagnostico de un componente.</summary>
    public event EventHandler<DiagnosticoUdp>? DiagnosticoCambiado;

    /// <summary>Crea el monitor.</summary>
    /// <param name="reloj">Reloj.</param>
    public MonitorUdp(TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Registra un mensaje entrante, saliente o informativo.</summary>
    /// <param name="direccion">"in", "out" o "info".</param>
    /// <param name="tipo">Tipo o clasificacion.</param>
    /// <param name="remoto">Origen o destino.</param>
    /// <param name="bytes">Tamano del datagrama.</param>
    /// <param name="resumen">Resumen legible.</param>
    /// <param name="datos">Bytes originales, si se quieren poder grabar.</param>
    public EntradaMonitorUdp Registrar(string direccion, string tipo, string remoto, int bytes, string resumen, byte[]? datos = null)
    {
        string resumenAcotado = resumen.Length > 160 ? resumen[..160] : resumen;
        EntradaMonitorUdp entrada;
        lock (_candado)
        {
            entrada = new EntradaMonitorUdp(++_numero, _reloj.GetUtcNow(), direccion, tipo, remoto, bytes, LimpiarControl(resumenAcotado), datos);
            _entradas.Enqueue(entrada);
            while (_entradas.Count > Capacidad)
            {
                _entradas.Dequeue();
            }

            if (direccion == "out")
            {
                _emitidos++;
            }
        }

        EntradaRegistrada?.Invoke(this, entrada);
        return entrada;
    }

    /// <summary>Cuenta un datagrama recibido.</summary>
    public void ContarRecibido() => Interlocked.Increment(ref _recibidos);

    /// <summary>Cuenta un datagrama procesado.</summary>
    public void ContarProcesado() => Interlocked.Increment(ref _procesados);

    /// <summary>Cuenta un descarte por tamano.</summary>
    public void ContarDescarteTamano() => Interlocked.Increment(ref _tamano);

    /// <summary>Cuenta un descarte por frecuencia.</summary>
    public void ContarDescarteFrecuencia() => Interlocked.Increment(ref _frecuencia);

    /// <summary>Cuenta un descarte por formato.</summary>
    public void ContarDescarteMalformado() => Interlocked.Increment(ref _malformados);

    /// <summary>Cuenta un tipo desconocido ignorado.</summary>
    public void ContarTipoDesconocido() => Interlocked.Increment(ref _desconocidos);

    /// <summary>Cuenta una orden de transmitir rechazada.</summary>
    public void ContarOrdenRechazada() => Interlocked.Increment(ref _rechazadas);

    /// <summary>Contadores actuales.</summary>
    public EstadisticasUdp Estadisticas()
    {
        lock (_candado)
        {
            return new EstadisticasUdp(
                Interlocked.Read(ref _recibidos),
                Interlocked.Read(ref _procesados),
                _emitidos,
                Interlocked.Read(ref _tamano),
                Interlocked.Read(ref _frecuencia),
                Interlocked.Read(ref _malformados),
                Interlocked.Read(ref _desconocidos),
                Interlocked.Read(ref _rechazadas));
        }
    }

    /// <summary>Ultimas lineas, de la mas antigua a la mas reciente.</summary>
    /// <param name="maximo">Maximo de lineas.</param>
    public IReadOnlyList<EntradaMonitorUdp> Obtener(int maximo = Capacidad)
    {
        lock (_candado)
        {
            IEnumerable<EntradaMonitorUdp> lista = _entradas;
            int omitir = Math.Max(0, _entradas.Count - Math.Clamp(maximo, 1, Capacidad));
            return lista.Skip(omitir).ToList();
        }
    }

    /// <summary>Fija el diagnostico de un componente.</summary>
    /// <param name="componente">Componente.</param>
    /// <param name="estado">"correcto", "aviso", "error" o "desactivado".</param>
    /// <param name="causa">Causa.</param>
    /// <param name="accion">Accion recomendada.</param>
    public void FijarDiagnostico(string componente, string estado, string causa, string accion = "")
    {
        DiagnosticoUdp nuevo = new(componente, estado, causa, accion);
        bool cambio;
        lock (_candado)
        {
            cambio = !_diagnosticos.TryGetValue(componente, out DiagnosticoUdp? previo) || previo != nuevo;
            _diagnosticos[componente] = nuevo;
        }

        if (cambio)
        {
            DiagnosticoCambiado?.Invoke(this, nuevo);
        }
    }

    /// <summary>Diagnosticos actuales de todos los componentes.</summary>
    public IReadOnlyList<DiagnosticoUdp> ObtenerDiagnosticos()
    {
        lock (_candado)
        {
            return _diagnosticos.Values.OrderBy(d => d.Componente, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>Anade o actualiza una aplicacion conectada.</summary>
    /// <param name="cliente">Datos de la aplicacion.</param>
    public void ActualizarCliente(ClienteUdp cliente)
    {
        lock (_candado)
        {
            _clientes[cliente.Id] = cliente;
            if (_clientes.Count > 64)
            {
                string masAntiguo = _clientes.OrderBy(p => p.Value.UltimoLatido).First().Key;
                _clientes.Remove(masAntiguo);
            }
        }
    }

    /// <summary>Quita una aplicacion conectada (mensaje Close).</summary>
    /// <param name="id">Identificador.</param>
    public void QuitarCliente(string id)
    {
        lock (_candado)
        {
            _clientes.Remove(id);
        }
    }

    /// <summary>Busca una aplicacion conectada.</summary>
    /// <param name="id">Identificador.</param>
    public ClienteUdp? ObtenerCliente(string id)
    {
        lock (_candado)
        {
            return _clientes.GetValueOrDefault(id);
        }
    }

    /// <summary>Aplicaciones conectadas.</summary>
    public IReadOnlyList<ClienteUdp> ObtenerClientes()
    {
        lock (_candado)
        {
            return _clientes.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>Texto copiable con las ultimas lineas del monitor.</summary>
    /// <param name="maximo">Maximo de lineas.</param>
    public string ComoTexto(int maximo = 200)
    {
        StringBuilder sb = new();
        foreach (EntradaMonitorUdp e in Obtener(maximo))
        {
            sb.Append(e.Hora.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)).Append(' ')
                .Append(e.Direccion.PadRight(4)).Append(' ')
                .Append(e.Tipo.PadRight(14)).Append(' ')
                .Append(e.Remoto).Append(' ')
                .Append(e.Bytes).Append(" B ")
                .AppendLine(e.Resumen);
        }

        return sb.ToString();
    }

    /// <summary>Vacia las lineas y los contadores.</summary>
    public void Limpiar()
    {
        lock (_candado)
        {
            _entradas.Clear();
            _emitidos = 0;
        }

        Interlocked.Exchange(ref _recibidos, 0);
        Interlocked.Exchange(ref _procesados, 0);
        Interlocked.Exchange(ref _tamano, 0);
        Interlocked.Exchange(ref _frecuencia, 0);
        Interlocked.Exchange(ref _malformados, 0);
        Interlocked.Exchange(ref _desconocidos, 0);
        Interlocked.Exchange(ref _rechazadas, 0);
    }

    private static string LimpiarControl(string texto)
    {
        StringBuilder sb = new(texto.Length);
        foreach (char c in texto)
        {
            sb.Append(char.IsControl(c) ? ' ' : c);
        }

        return sb.ToString();
    }
}

/// <summary>Limitador de frecuencia por ventana de un segundo (descarta los datagramas que superan el limite).</summary>
public sealed class LimitadorFrecuencia
{
    private readonly TimeProvider _reloj;
    private readonly object _candado = new();
    private long _segundoActual = long.MinValue;
    private int _contador;

    /// <summary>Crea el limitador.</summary>
    /// <param name="reloj">Reloj.</param>
    public LimitadorFrecuencia(TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Decide si se admite un datagrama mas en el segundo actual.</summary>
    /// <param name="maximoPorSegundo">Limite (minimo 1).</param>
    public bool Permitir(int maximoPorSegundo)
    {
        long segundo = _reloj.GetUtcNow().ToUnixTimeSeconds();
        lock (_candado)
        {
            if (segundo != _segundoActual)
            {
                _segundoActual = segundo;
                _contador = 0;
            }

            if (_contador >= Math.Max(1, maximoPorSegundo))
            {
                return false;
            }

            _contador++;
            return true;
        }
    }
}

/// <summary>
/// Marca de modo demo (PRP modo-demo-grabacion, que la activara). Con la demo activa el emisor UDP no emite contactos ni
/// decodificaciones simulados hacia otras aplicaciones salvo permiso expreso, y lo que emite lleva la marca "-DEMO".
/// </summary>
public sealed class RegistroModoDemo
{
    private volatile bool _activo;

    /// <summary>Indica si el modo demo esta activo.</summary>
    public bool Activo => _activo;

    /// <summary>Activa o desactiva el modo demo.</summary>
    /// <param name="activo">Nuevo estado.</param>
    public void Establecer(bool activo)
    {
        _activo = activo;
    }
}
