using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Infraestructura.Packet;

/// <summary>
/// Registro de tramas: memoria reciente para el monitor en vivo y fichero de texto rotativo (tamano y numero de ficheros configurables)
/// exportable. Una linea por trama: <c>2026-11-25T10:20:30.1230000Z RX ORIGEN&gt;DESTINO,RUTA:contenido</c>; las transmitidas llevan
/// <c> | quien y por que</c> (auditoria). El mismo formato lo lee <c>ReproductorTramas</c>.
/// </summary>
public sealed class GrabadorTramas : IRegistroTramas
{
    private const int MaximoEnMemoria = 1000;
    private readonly string _carpeta;
    private readonly Func<ConfiguracionRegistroTramas> _configuracion;
    private readonly ILogger<GrabadorTramas>? _logger;
    private readonly LinkedList<RegistroTrama> _memoria = new();
    private readonly object _cerrojo = new();

    /// <summary>Crea el grabador.</summary>
    /// <param name="carpeta">Carpeta local del registro.</param>
    /// <param name="configuracion">Configuracion vigente del registro.</param>
    /// <param name="logger">Registro opcional.</param>
    public GrabadorTramas(string carpeta, Func<ConfiguracionRegistroTramas> configuracion, ILogger<GrabadorTramas>? logger = null)
    {
        _carpeta = string.IsNullOrWhiteSpace(carpeta) ? throw new ArgumentException("Falta la carpeta.", nameof(carpeta)) : carpeta;
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _logger = logger;
    }

    /// <inheritdoc />
    public event Action<RegistroTrama>? Registrada;

    /// <summary>Ruta del fichero activo.</summary>
    public string RutaActiva => Path.Combine(_carpeta, "tramas.log");

    /// <inheritdoc />
    public void Registrar(RegistroTrama registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ConfiguracionRegistroTramas c = _configuracion();
        lock (_cerrojo)
        {
            _memoria.AddFirst(registro);
            while (_memoria.Count > MaximoEnMemoria)
            {
                _memoria.RemoveLast();
            }

            if (c.Habilitado)
            {
                EscribirLinea(c, Formatear(registro));
            }
        }

        try
        {
            Registrada?.Invoke(registro);
        }
        catch (Exception excepcion)
        {
            _logger?.LogError(excepcion, "Error en un suscriptor de Registrada");
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RegistroTrama> Recientes(int maximo)
    {
        lock (_cerrojo)
        {
            return _memoria.Take(Math.Clamp(maximo, 1, MaximoEnMemoria)).ToList().AsReadOnly();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Ficheros()
    {
        List<string> rutas = new();
        if (File.Exists(RutaActiva))
        {
            rutas.Add(RutaActiva);
        }

        for (int i = 1; i < 100; i++)
        {
            string ruta = Path.Combine(_carpeta, $"tramas.{i}.log");
            if (!File.Exists(ruta))
            {
                break;
            }

            rutas.Add(ruta);
        }

        return rutas.AsReadOnly();
    }

    /// <summary>Formatea una trama como linea del registro.</summary>
    /// <param name="r">Trama.</param>
    /// <returns>Linea sin salto final.</returns>
    public static string Formatear(RegistroTrama r)
    {
        string texto = Limpiar(r.Texto);
        string linea = r.FechaUtc.ToString("O", CultureInfo.InvariantCulture) + (r.Sentido == SentidoTrama.Recibida ? " RX " : " TX ") + texto;
        if (!string.IsNullOrWhiteSpace(r.Detalle))
        {
            linea += " | " + Limpiar(r.Detalle);
        }

        return linea;
    }

    private void EscribirLinea(ConfiguracionRegistroTramas c, string linea)
    {
        try
        {
            Directory.CreateDirectory(_carpeta);
            long maximoBytes = Math.Max(1, c.TamanoMaximoMb) * 1024L * 1024L;
            FileInfo activo = new(RutaActiva);
            if (activo.Exists && activo.Length >= maximoBytes)
            {
                Rotar(Math.Max(1, c.Ficheros));
            }

            File.AppendAllText(RutaActiva, linea + Environment.NewLine, new UTF8Encoding(false));
        }
        catch (Exception excepcion) when (excepcion is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning("No se pudo escribir el registro de tramas: {Tipo}", excepcion.GetType().Name);
        }
    }

    private void Rotar(int ficheros)
    {
        // Se conservan "ficheros" ficheros en total: el activo y ficheros-1 antiguos.
        string ultimo = Path.Combine(_carpeta, $"tramas.{ficheros - 1}.log");
        if (ficheros - 1 >= 1 && File.Exists(ultimo))
        {
            File.Delete(ultimo);
        }

        for (int i = ficheros - 2; i >= 1; i--)
        {
            string origen = Path.Combine(_carpeta, $"tramas.{i}.log");
            if (File.Exists(origen))
            {
                File.Move(origen, Path.Combine(_carpeta, $"tramas.{i + 1}.log"), overwrite: true);
            }
        }

        if (ficheros >= 2)
        {
            File.Move(RutaActiva, Path.Combine(_carpeta, "tramas.1.log"), overwrite: true);
        }
        else
        {
            File.Delete(RutaActiva);
        }

        // Si habia mas ficheros antiguos de los permitidos (se redujo el ajuste), se eliminan.
        for (int i = ficheros; i < 100; i++)
        {
            string sobrante = Path.Combine(_carpeta, $"tramas.{i}.log");
            if (!File.Exists(sobrante))
            {
                break;
            }

            File.Delete(sobrante);
        }
    }

    private static string Limpiar(string texto)
    {
        StringBuilder sb = new(texto.Length);
        foreach (char c in texto)
        {
            sb.Append(char.IsControl(c) ? '?' : c);
        }

        return sb.ToString();
    }
}

/// <summary>Almacen JSON de la bandeja de mensajes APRS con escritura atomica (fichero temporal y reemplazo).</summary>
public sealed class AlmacenMensajesAprsJson : IAlmacenMensajesAprs
{
    private static readonly JsonSerializerOptions _opciones = new() { WriteIndented = true };
    private readonly string _ruta;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el almacen.</summary>
    /// <param name="ruta">Ruta de <c>mensajes-aprs.json</c>.</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    public AlmacenMensajesAprsJson(string ruta, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("Falta la ruta.", nameof(ruta)) : ruta;
    }

    /// <inheritdoc />
    public ContenidoMensajesAprs Cargar()
    {
        try
        {
            if (!File.Exists(_ruta))
            {
                return new ContenidoMensajesAprs();
            }

            string json = File.ReadAllText(_ruta, Encoding.UTF8);
            return JsonSerializer.Deserialize<ContenidoMensajesAprs>(json, _opciones) ?? new ContenidoMensajesAprs();
        }
        catch (Exception excepcion) when (excepcion is IOException or JsonException or UnauthorizedAccessException)
        {
            // Fichero danado: se conserva una copia y se empieza vacio (no se pierde nada en silencio).
            try
            {
                if (File.Exists(_ruta))
                {
                    File.Move(_ruta, _ruta + ".danado-" + _reloj.GetUtcNow().UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture), overwrite: true);
                }
            }
            catch (IOException)
            {
                // Sin importancia.
            }

            return new ContenidoMensajesAprs();
        }
    }

    /// <inheritdoc />
    public void Guardar(ContenidoMensajesAprs contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        string? carpeta = Path.GetDirectoryName(_ruta);
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        string temporal = _ruta + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(contenido, _opciones), new UTF8Encoding(false));
        File.Move(temporal, _ruta, overwrite: true);
    }
}
