using System.Globalization;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Evento del panel (envio, acceso denegado, accion de auditoria o acceso de un usuario).</summary>
/// <param name="Momento">Instante UTC.</param>
/// <param name="Tipo">Categoria.</param>
/// <param name="Actor">Usuario o IP implicada.</param>
/// <param name="Detalle">Descripcion corta (nunca secretos).</param>
/// <param name="Correcto">Resultado, cuando aplica.</param>
public sealed record EventoPanelAdmin(DateTimeOffset Momento, string Tipo, string Actor, string Detalle, bool Correcto);

/// <summary>
/// Registro del panel: envios de correo, accesos denegados, acciones del administrador y accesos de los usuarios. Las listas en memoria son solo la
/// vista rapida; cada evento se persiste ademas en <see cref="IAlmacenAuditoriaPanel"/> (log rotado y cifrado, sin tablas) y se recarga al arrancar,
/// de modo que un reinicio o una avalancha de denegaciones no borra la evidencia (M6, revision 2026-11-27).
/// </summary>
public sealed class RegistroPanelAdmin
{
    /// <summary>Capacidad en memoria de cada lista de eventos.</summary>
    public const int Capacidad = 200;

    /// <summary>Capacidad de la lista de accesos recientes.</summary>
    public const int CapacidadAccesos = 500;

    /// <summary>Usuarios cuyo ultimo acceso se recuerda (tope de memoria).</summary>
    public const int MaximoUsuariosConAcceso = 20_000;

    private const string TipoEnvio = "envio";
    private const string TipoDenegado = "denegado";
    private const string TipoAccion = "accion";
    private const string TipoAcceso = "acceso";

    private readonly TimeProvider _reloj;
    private readonly IAlmacenAuditoriaPanel? _almacen;
    private readonly List<EventoPanelAdmin> _envios = new();
    private readonly List<EventoPanelAdmin> _denegados = new();
    private readonly List<EventoPanelAdmin> _acciones = new();
    private readonly List<EventoPanelAdmin> _accesos = new();
    private readonly Dictionary<string, (DateTimeOffset Momento, string Ip)> _ultimosAccesos = new(StringComparer.Ordinal);
    private readonly object _cerrojo = new();

    /// <summary>Crea el registro y recarga la auditoria persistida.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="almacen">Persistencia (null: solo memoria).</param>
    public RegistroPanelAdmin(TimeProvider reloj, IAlmacenAuditoriaPanel? almacen = null)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _almacen = almacen;
        if (_almacen is not null)
        {
            foreach (EventoPanelAdmin evento in _almacen.Leer())
            {
                Insertar(evento);
            }
        }
    }

    /// <summary>Ruta del fichero de auditoria persistente (vacia si solo hay memoria).</summary>
    public string RutaAuditoria => _almacen?.RutaFichero ?? string.Empty;

    /// <summary>Anota un envio de correo.</summary>
    /// <param name="destinatario">Destinatario.</param>
    /// <param name="asunto">Asunto.</param>
    /// <param name="correcto">Si salio bien.</param>
    /// <param name="error">Texto del error, si lo hubo.</param>
    public void AnotarEnvio(string destinatario, string asunto, bool correcto, string? error = null)
        => Anotar(TipoEnvio, Limpiar(destinatario), correcto ? Limpiar(asunto) : Limpiar(asunto) + " - " + Limpiar(error ?? string.Empty), correcto);

    /// <summary>Anota un acceso denegado al panel.</summary>
    /// <param name="ip">IP de origen.</param>
    /// <param name="usuario">Usuario (o vacio si es anonimo).</param>
    /// <param name="ruta">Ruta solicitada.</param>
    public void AnotarDenegado(string ip, string usuario, string ruta)
        => Anotar(TipoDenegado, Limpiar(ip), (string.IsNullOrWhiteSpace(usuario) ? "anonimo" : Limpiar(usuario)) + " " + Limpiar(ruta), false);

    /// <summary>Anota una accion del administrador.</summary>
    /// <param name="administrador">Quien la hizo.</param>
    /// <param name="accion">Descripcion.</param>
    public void AnotarAccion(string administrador, string accion)
        => Anotar(TipoAccion, Limpiar(administrador), Limpiar(accion), true);

    /// <summary>Anota un inicio de sesion correcto (alimenta "ultimos accesos").</summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <param name="indicativo">Indicativo del usuario.</param>
    /// <param name="ip">IP de origen.</param>
    public void AnotarAcceso(string usuarioId, string indicativo, string ip)
        => Anotar(TipoAcceso, Limpiar(usuarioId), Limpiar(indicativo) + " " + Limpiar(ip).Replace(' ', '_'), true);

    /// <summary>Envios recientes (el mas nuevo primero).</summary>
    /// <returns>Lista de eventos.</returns>
    public IReadOnlyList<EventoPanelAdmin> Envios() => Copiar(_envios);

    /// <summary>Accesos denegados recientes (el mas nuevo primero).</summary>
    /// <returns>Lista de eventos.</returns>
    public IReadOnlyList<EventoPanelAdmin> Denegados() => Copiar(_denegados);

    /// <summary>Acciones recientes del administrador (la mas nueva primero).</summary>
    /// <returns>Lista de eventos.</returns>
    public IReadOnlyList<EventoPanelAdmin> Acciones() => Copiar(_acciones);

    /// <summary>Inicios de sesion recientes (el mas nuevo primero). El actor es el identificador del usuario y el detalle "indicativo ip".</summary>
    /// <returns>Lista de eventos.</returns>
    public IReadOnlyList<EventoPanelAdmin> Accesos() => Copiar(_accesos);

    /// <summary>Ultimo acceso conocido de un usuario.</summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <returns>Instante e IP, o null si no consta ninguno.</returns>
    public (DateTimeOffset Momento, string Ip)? UltimoAcceso(string usuarioId)
    {
        lock (_cerrojo)
        {
            return _ultimosAccesos.TryGetValue(usuarioId, out (DateTimeOffset Momento, string Ip) dato) ? dato : null;
        }
    }

    private void Anotar(string tipo, string actor, string detalle, bool correcto)
    {
        EventoPanelAdmin evento = new(_reloj.GetUtcNow(), tipo, actor, detalle, correcto);
        lock (_cerrojo)
        {
            Insertar(evento);
        }

        _almacen?.Anadir(evento);
    }

    /// <summary>Mete el evento en su lista (bajo el cerrojo) respetando la capacidad. Los eventos llegan de mas antiguo a mas nuevo.</summary>
    private void Insertar(EventoPanelAdmin evento)
    {
        switch (evento.Tipo)
        {
            case TipoEnvio:
                Acotar(_envios, evento, Capacidad);
                break;
            case TipoDenegado:
                Acotar(_denegados, evento, Capacidad);
                break;
            case TipoAccion:
                Acotar(_acciones, evento, Capacidad);
                break;
            case TipoAcceso:
                Acotar(_accesos, evento, CapacidadAccesos);
                RecordarUltimoAcceso(evento);
                break;
            default:
                break;
        }
    }

    private static void Acotar(List<EventoPanelAdmin> lista, EventoPanelAdmin evento, int capacidad)
    {
        lista.Insert(0, evento);
        if (lista.Count > capacidad)
        {
            lista.RemoveRange(capacidad, lista.Count - capacidad);
        }
    }

    private void RecordarUltimoAcceso(EventoPanelAdmin evento)
    {
        if (_ultimosAccesos.Count >= MaximoUsuariosConAcceso && !_ultimosAccesos.ContainsKey(evento.Actor))
        {
            return;
        }

        int espacio = evento.Detalle.LastIndexOf(' ');
        string ip = espacio >= 0 ? evento.Detalle[(espacio + 1)..] : string.Empty;
        _ultimosAccesos[evento.Actor] = (evento.Momento, ip);
    }

    private IReadOnlyList<EventoPanelAdmin> Copiar(List<EventoPanelAdmin> lista)
    {
        lock (_cerrojo)
        {
            return lista.ToList();
        }
    }

    /// <summary>Quita controles, caracteres de formato (bidireccionales, de ancho cero), separadores de linea y de parrafo, y acota a 200 caracteres.</summary>
    private static string Limpiar(string texto)
    {
        string limpio = new(texto.Where(c => !char.IsControl(c)
            && CharUnicodeInfo.GetUnicodeCategory(c) is not (UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            .ToArray());
        return limpio.Length > 200 ? limpio[..200] : limpio;
    }
}
