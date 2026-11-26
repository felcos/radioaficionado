using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Estado en memoria de la automatización de confirmaciones: últimas ejecuciones, avisos y fallos de descarga.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> que el bucle automático sepa cuándo toca enviar o descargar y que la interfaz muestre los avisos.</para>
/// <para><b>Registro DI:</b> Singleton en <c>AgregarCapaDeInfraestructura()</c>. Es seguro entre hilos.</para>
/// </remarks>
public sealed class EstadoAutomatizacionConfirmaciones
{
    /// <summary>Número máximo de avisos que se conservan.</summary>
    public const int MaximoAvisos = 50;

    private readonly object _candado = new();
    private readonly List<AvisoAutomatizacion> _avisos = new();
    private readonly Dictionary<ServicioExterno, DateTimeOffset> _ultimoEnvio = new();
    private readonly Dictionary<ServicioExterno, DateTimeOffset> _ultimaDescarga = new();
    private readonly Dictionary<ServicioExterno, int> _fallosDescarga = new();
    private readonly Dictionary<ServicioExterno, DateTimeOffset> _descargaPausadaHasta = new();
    private readonly Dictionary<ServicioExterno, int> _conteoVisto = new();
    private readonly Dictionary<ServicioExterno, DateTimeOffset> _ultimaComprobacion = new();
    private readonly HashSet<string> _avisosUnicosEmitidos = new(StringComparer.Ordinal);
    private int _sinLeer;
    private string? _huellaAplicada;

    /// <summary>Huella de la última configuración aplicada a los clientes (evita reaplicarla en cada operación).</summary>
    public string? HuellaAplicada
    {
        get
        {
            lock (_candado)
            {
                return _huellaAplicada;
            }
        }
        set
        {
            lock (_candado)
            {
                _huellaAplicada = value;
            }
        }
    }

    /// <summary>
    /// Añade un aviso (el más nuevo queda primero) y recorta la lista al máximo.
    /// </summary>
    /// <param name="aviso">Aviso a añadir.</param>
    public void AgregarAviso(AvisoAutomatizacion aviso)
    {
        ArgumentNullException.ThrowIfNull(aviso);

        lock (_candado)
        {
            _avisos.Insert(0, aviso);
            if (_avisos.Count > MaximoAvisos)
            {
                _avisos.RemoveRange(MaximoAvisos, _avisos.Count - MaximoAvisos);
            }

            _sinLeer = Math.Min(_sinLeer + 1, MaximoAvisos);
        }
    }

    /// <summary>
    /// Añade un aviso solo la primera vez que se emite su clave (evita repetir "servicio sin configurar" en cada ciclo).
    /// </summary>
    /// <param name="clave">Clave de unicidad.</param>
    /// <param name="aviso">Aviso a añadir.</param>
    /// <returns>True si se añadió.</returns>
    public bool AgregarAvisoUnico(string clave, AvisoAutomatizacion aviso)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);

        lock (_candado)
        {
            if (!_avisosUnicosEmitidos.Add(clave))
            {
                return false;
            }
        }

        AgregarAviso(aviso);
        return true;
    }

    /// <summary>
    /// Olvida las claves de avisos únicos de un servicio para que puedan volver a emitirse (por ejemplo tras reconfigurarlo).
    /// </summary>
    /// <param name="servicio">Servicio cuyas claves se olvidan.</param>
    public void ReiniciarAvisosUnicos(ServicioExterno servicio)
    {
        lock (_candado)
        {
            _avisosUnicosEmitidos.RemoveWhere(c => c.StartsWith(servicio + ":", StringComparison.Ordinal));
        }
    }

    /// <summary>Obtiene una copia de los avisos (los más nuevos primero).</summary>
    /// <returns>Avisos.</returns>
    public IReadOnlyList<AvisoAutomatizacion> ObtenerAvisos()
    {
        lock (_candado)
        {
            return _avisos.ToList().AsReadOnly();
        }
    }

    /// <summary>Número de avisos sin leer.</summary>
    public int AvisosSinLeer
    {
        get
        {
            lock (_candado)
            {
                return _sinLeer;
            }
        }
    }

    /// <summary>Marca todos los avisos como leídos.</summary>
    public void MarcarAvisosLeidos()
    {
        lock (_candado)
        {
            _sinLeer = 0;
        }
    }

    /// <summary>Fecha del último envío automático a un servicio, o null si nunca.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <returns>Fecha o null.</returns>
    public DateTimeOffset? ObtenerUltimoEnvio(ServicioExterno servicio)
    {
        lock (_candado)
        {
            return _ultimoEnvio.TryGetValue(servicio, out DateTimeOffset f) ? f : null;
        }
    }

    /// <summary>Registra el momento del último envío automático.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="fecha">Fecha del envío.</param>
    public void RegistrarEnvio(ServicioExterno servicio, DateTimeOffset fecha)
    {
        lock (_candado)
        {
            _ultimoEnvio[servicio] = fecha;
        }
    }

    /// <summary>Fecha de la última descarga automática de un servicio, o null si nunca.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <returns>Fecha o null.</returns>
    public DateTimeOffset? ObtenerUltimaDescarga(ServicioExterno servicio)
    {
        lock (_candado)
        {
            return _ultimaDescarga.TryGetValue(servicio, out DateTimeOffset f) ? f : null;
        }
    }

    /// <summary>Registra el momento de la última descarga automática.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="fecha">Fecha de la descarga.</param>
    public void RegistrarDescarga(ServicioExterno servicio, DateTimeOffset fecha)
    {
        lock (_candado)
        {
            _ultimaDescarga[servicio] = fecha;
        }
    }

    /// <summary>Último número de contactos visto por la comprobación "al guardar", o null si aún no se miró.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <returns>Conteo o null.</returns>
    public int? ObtenerConteoVisto(ServicioExterno servicio)
    {
        lock (_candado)
        {
            return _conteoVisto.TryGetValue(servicio, out int c) ? c : null;
        }
    }

    /// <summary>Guarda el número de contactos visto.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="conteo">Número de contactos.</param>
    public void RegistrarConteoVisto(ServicioExterno servicio, int conteo)
    {
        lock (_candado)
        {
            _conteoVisto[servicio] = conteo;
        }
    }

    /// <summary>Fecha de la última comprobación completa de pendientes (modo "al guardar"), o null.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <returns>Fecha o null.</returns>
    public DateTimeOffset? ObtenerUltimaComprobacion(ServicioExterno servicio)
    {
        lock (_candado)
        {
            return _ultimaComprobacion.TryGetValue(servicio, out DateTimeOffset f) ? f : null;
        }
    }

    /// <summary>Registra la comprobación completa de pendientes.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="fecha">Fecha.</param>
    public void RegistrarComprobacion(ServicioExterno servicio, DateTimeOffset fecha)
    {
        lock (_candado)
        {
            _ultimaComprobacion[servicio] = fecha;
        }
    }

    /// <summary>Indica si las descargas automáticas de un servicio están en pausa por fallos repetidos.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="ahora">Instante actual.</param>
    /// <returns>True si está en pausa.</returns>
    public bool DescargaPausada(ServicioExterno servicio, DateTimeOffset ahora)
    {
        lock (_candado)
        {
            return _descargaPausadaHasta.TryGetValue(servicio, out DateTimeOffset hasta) && hasta > ahora;
        }
    }

    /// <summary>Registra un fallo de descarga; devuelve true si con él se abre la pausa.</summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="ahora">Instante actual.</param>
    /// <param name="fallosParaPausar">Fallos seguidos que abren la pausa.</param>
    /// <param name="pausa">Duración de la pausa.</param>
    /// <returns>True si se abrió la pausa.</returns>
    public bool RegistrarFalloDescarga(ServicioExterno servicio, DateTimeOffset ahora, int fallosParaPausar, TimeSpan pausa)
    {
        lock (_candado)
        {
            int fallos = _fallosDescarga.GetValueOrDefault(servicio) + 1;
            _fallosDescarga[servicio] = fallos;
            if (fallos >= Math.Max(1, fallosParaPausar))
            {
                _descargaPausadaHasta[servicio] = ahora.Add(pausa);
                _fallosDescarga[servicio] = 0;
                return true;
            }

            return false;
        }
    }

    /// <summary>Registra una descarga correcta: reinicia el contador de fallos y la pausa.</summary>
    /// <param name="servicio">Servicio.</param>
    public void RegistrarExitoDescarga(ServicioExterno servicio)
    {
        lock (_candado)
        {
            _fallosDescarga.Remove(servicio);
            _descargaPausadaHasta.Remove(servicio);
        }
    }
}
