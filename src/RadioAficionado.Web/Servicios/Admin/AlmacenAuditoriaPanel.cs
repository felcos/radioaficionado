using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using RadioAficionado.Compartido.Seguridad;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Persistencia de la auditoria del panel de administracion (sin tablas nuevas: fichero rotado y cifrado).</summary>
public interface IAlmacenAuditoriaPanel
{
    /// <summary>Ruta del fichero activo (para mostrarla en el panel).</summary>
    string RutaFichero { get; }

    /// <summary>Anade un evento al final del fichero. Nunca lanza: si el disco falla se registra un aviso y la auditoria sigue en memoria.</summary>
    /// <param name="evento">Evento a guardar.</param>
    void Anadir(EventoPanelAdmin evento);

    /// <summary>Lee los eventos guardados, del mas antiguo al mas nuevo (todos los ficheros rotados).</summary>
    /// <returns>Eventos legibles; las lineas dañadas o cifradas con otra clave se omiten.</returns>
    IReadOnlyList<EventoPanelAdmin> Leer();
}

/// <summary>
/// Auditoria del panel en un log append-only (<c>auditoria-panel.log</c>) rotado por tamaño: cada linea es el JSON del evento cifrado con Data
/// Protection (contiene IP e indicativos). Se conservan <see cref="FicherosRotados"/> ficheros de hasta <see cref="TamanoMaximoBytes"/>. Los ficheros
/// nacen con permisos privados (0600 / ACL) y nunca contienen contrasenas ni tokens: el texto que llega ya viene saneado por el registro.
/// </summary>
public sealed class AlmacenAuditoriaPanel : IAlmacenAuditoriaPanel
{
    /// <summary>Nombre del fichero activo.</summary>
    public const string NombreFichero = "auditoria-panel.log";

    /// <summary>Tamano maximo del fichero activo antes de rotar.</summary>
    public const long TamanoMaximoBytes = 1024 * 1024;

    /// <summary>Numero de ficheros anteriores que se conservan (<c>.1</c> a <c>.N</c>).</summary>
    public const int FicherosRotados = 5;

    private const string Proposito = "RadioAficionado.Web.Admin.AuditoriaPanel.v1";

    private readonly IDataProtector? _protector;
    private readonly ILogger<AlmacenAuditoriaPanel> _logger;
    private readonly object _cerrojo = new();
    private bool _avisado;

    /// <summary>Crea el almacen en la carpeta de ajustes del panel.</summary>
    /// <param name="proveedor">Data Protection.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="entorno">Entorno de alojamiento.</param>
    /// <param name="logger">Registro.</param>
    public AlmacenAuditoriaPanel(IDataProtectionProvider proveedor, IConfiguration configuracion, IWebHostEnvironment entorno, ILogger<AlmacenAuditoriaPanel> logger)
        : this(proveedor, Path.Combine(AlmacenAjustesCorreo.ResolverCarpeta(configuracion, entorno), NombreFichero), logger)
    {
    }

    /// <summary>Crea el almacen en una ruta concreta (pruebas).</summary>
    /// <param name="proveedor">Data Protection (null para guardar en claro).</param>
    /// <param name="rutaFichero">Ruta del fichero activo.</param>
    /// <param name="logger">Registro.</param>
    public AlmacenAuditoriaPanel(IDataProtectionProvider? proveedor, string rutaFichero, ILogger<AlmacenAuditoriaPanel> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rutaFichero);
        _protector = proveedor?.CreateProtector(Proposito);
        _logger = logger;
        RutaFichero = Path.GetFullPath(rutaFichero);
    }

    /// <inheritdoc />
    public string RutaFichero { get; }

    /// <inheritdoc />
    public void Anadir(EventoPanelAdmin evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        lock (_cerrojo)
        {
            try
            {
                string json = JsonSerializer.Serialize(evento);
                string linea = _protector is null ? json : "p1:" + _protector.Protect(json);
                if (!File.Exists(RutaFichero))
                {
                    ArchivoSecreto.Escribir(RutaFichero, []);
                }
                else if (new FileInfo(RutaFichero).Length >= TamanoMaximoBytes)
                {
                    Rotar();
                    ArchivoSecreto.Escribir(RutaFichero, []);
                }

                File.AppendAllText(RutaFichero, linea + "\n", new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
            {
                if (!_avisado)
                {
                    _avisado = true;
                    _logger.LogError(ex, "No se pudo guardar la auditoria del panel en {Fichero}; sigue solo en memoria y en el registro de la aplicacion.", NombreFichero);
                }
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<EventoPanelAdmin> Leer()
    {
        List<EventoPanelAdmin> eventos = new();
        lock (_cerrojo)
        {
            for (int i = FicherosRotados; i >= 0; i--)
            {
                string ruta = i == 0 ? RutaFichero : RutaFichero + "." + i;
                if (!File.Exists(ruta))
                {
                    continue;
                }

                try
                {
                    foreach (string linea in File.ReadLines(ruta))
                    {
                        EventoPanelAdmin? evento = Interpretar(linea);
                        if (evento is not null)
                        {
                            eventos.Add(evento);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(ex, "No se pudo leer el fichero de auditoria {Fichero}.", Path.GetFileName(ruta));
                }
            }
        }

        return eventos;
    }

    private EventoPanelAdmin? Interpretar(string linea)
    {
        if (string.IsNullOrWhiteSpace(linea))
        {
            return null;
        }

        try
        {
            string json = linea;
            if (linea.StartsWith("p1:", StringComparison.Ordinal))
            {
                if (_protector is null)
                {
                    return null;
                }

                json = _protector.Unprotect(linea[3..]);
            }

            return JsonSerializer.Deserialize<EventoPanelAdmin>(json);
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or JsonException)
        {
            return null;
        }
    }

    private void Rotar()
    {
        string ultimo = RutaFichero + "." + FicherosRotados;
        if (File.Exists(ultimo))
        {
            File.Delete(ultimo);
        }

        for (int i = FicherosRotados - 1; i >= 1; i--)
        {
            string origen = RutaFichero + "." + i;
            if (File.Exists(origen))
            {
                File.Move(origen, RutaFichero + "." + (i + 1), overwrite: true);
            }
        }

        File.Move(RutaFichero, RutaFichero + ".1", overwrite: true);
    }
}
