namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Evento en memoria del panel (envio, acceso denegado o accion de auditoria).</summary>
/// <param name="Momento">Instante UTC.</param>
/// <param name="Tipo">Categoria.</param>
/// <param name="Actor">Usuario o IP implicada.</param>
/// <param name="Detalle">Descripcion corta (nunca secretos).</param>
/// <param name="Correcto">Resultado, cuando aplica.</param>
public sealed record EventoPanelAdmin(DateTimeOffset Momento, string Tipo, string Actor, string Detalle, bool Correcto);

/// <summary>Registro circular en memoria del panel: envios de correo, accesos denegados y acciones del administrador.</summary>
public sealed class RegistroPanelAdmin(TimeProvider reloj)
{
    /// <summary>Capacidad de cada lista.</summary>
    public const int Capacidad = 50;

    private readonly List<EventoPanelAdmin> _envios = new();
    private readonly List<EventoPanelAdmin> _denegados = new();
    private readonly List<EventoPanelAdmin> _acciones = new();
    private readonly object _cerrojo = new();

    /// <summary>Anota un envio de correo.</summary>
    /// <param name="destinatario">Destinatario.</param>
    /// <param name="asunto">Asunto.</param>
    /// <param name="correcto">Si salio bien.</param>
    /// <param name="error">Texto del error, si lo hubo.</param>
    public void AnotarEnvio(string destinatario, string asunto, bool correcto, string? error = null)
        => Anotar(_envios, "envio", Limpiar(destinatario), correcto ? Limpiar(asunto) : Limpiar(asunto) + " - " + Limpiar(error ?? string.Empty), correcto);

    /// <summary>Anota un acceso denegado al panel.</summary>
    /// <param name="ip">IP de origen.</param>
    /// <param name="usuario">Usuario (o vacio si es anonimo).</param>
    /// <param name="ruta">Ruta solicitada.</param>
    public void AnotarDenegado(string ip, string usuario, string ruta)
        => Anotar(_denegados, "denegado", Limpiar(ip), (string.IsNullOrWhiteSpace(usuario) ? "anonimo" : Limpiar(usuario)) + " " + Limpiar(ruta), false);

    /// <summary>Anota una accion del administrador.</summary>
    /// <param name="administrador">Quien la hizo.</param>
    /// <param name="accion">Descripcion.</param>
    public void AnotarAccion(string administrador, string accion)
        => Anotar(_acciones, "accion", Limpiar(administrador), Limpiar(accion), true);

    /// <summary>Envios recientes (el mas nuevo primero).</summary>
    /// <returns>Lista de eventos.</returns>
    public IReadOnlyList<EventoPanelAdmin> Envios() => Copiar(_envios);

    /// <summary>Accesos denegados recientes (el mas nuevo primero).</summary>
    /// <returns>Lista de eventos.</returns>
    public IReadOnlyList<EventoPanelAdmin> Denegados() => Copiar(_denegados);

    /// <summary>Acciones recientes del administrador (la mas nueva primero).</summary>
    /// <returns>Lista de eventos.</returns>
    public IReadOnlyList<EventoPanelAdmin> Acciones() => Copiar(_acciones);

    private void Anotar(List<EventoPanelAdmin> lista, string tipo, string actor, string detalle, bool correcto)
    {
        lock (_cerrojo)
        {
            lista.Insert(0, new EventoPanelAdmin(reloj.GetUtcNow(), tipo, actor, detalle, correcto));
            if (lista.Count > Capacidad)
            {
                lista.RemoveRange(Capacidad, lista.Count - Capacidad);
            }
        }
    }

    private IReadOnlyList<EventoPanelAdmin> Copiar(List<EventoPanelAdmin> lista)
    {
        lock (_cerrojo)
        {
            return lista.ToList();
        }
    }

    private static string Limpiar(string texto)
    {
        string limpio = new(texto.Where(c => !char.IsControl(c)).ToArray());
        return limpio.Length > 200 ? limpio[..200] : limpio;
    }
}
