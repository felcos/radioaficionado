using System.Collections.Concurrent;

namespace RadioAficionado.Web.Servicios;

/// <summary>Grupo de difusion de una estacion compartida (cada uno exige un permiso distinto).</summary>
public enum GrupoEstacion
{
    /// <summary>Estado de la radio (permiso VerEstado).</summary>
    Estado,

    /// <summary>Espectro (permiso VerEspectro).</summary>
    Espectro,

    /// <summary>Decodificaciones (permiso VerDecodificaciones).</summary>
    Decodificaciones,

    /// <summary>Audio (permiso EscucharAudio).</summary>
    Audio
}

/// <summary>Conexion de un miembro a la estacion de un propietario.</summary>
/// <param name="ConexionId">Conexion SignalR.</param>
/// <param name="PropietarioId">Propietario de la estacion.</param>
/// <param name="UsuarioId">Persona.</param>
public sealed record ConexionMiembro(string ConexionId, string PropietarioId, string UsuarioId);

/// <summary>
/// Registro singleton de las conexiones de miembros a estaciones compartidas y de a que conexion hay que devolver la respuesta de cada comando.
/// Los hubs reparten estado, espectro, decodificaciones y avisos por GRUPO de estacion y permiso (no por <c>Clients.User</c>), y solo a las
/// conexiones que pasaron la comprobacion de membresia activa.
/// </summary>
public sealed class RegistroEstacionesConectadas
{
    /// <summary>Marca de un comando que no tiene destinatario (ordenes internas de la web a la estacion).</summary>
    public const string SinDestino = "";

    private const int MaximoComandosPendientes = 20_000;

    private readonly ConcurrentDictionary<string, ConexionMiembro> _conexiones = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, (string ConexionId, DateTimeOffset Fecha)> _comandos = new();

    /// <summary>Nombre del grupo de SignalR de una estacion y un permiso.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="grupo">Grupo.</param>
    /// <returns>Nombre del grupo.</returns>
    public static string NombreGrupo(string propietarioId, GrupoEstacion grupo) => $"estacion:{propietarioId}:{grupo.ToString().ToLowerInvariant()}";

    /// <summary>Registra la conexion de un miembro.</summary>
    /// <param name="conexionId">Conexion.</param>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="usuarioId">Persona.</param>
    public void Registrar(string conexionId, string propietarioId, string usuarioId)
        => _conexiones[conexionId] = new ConexionMiembro(conexionId, propietarioId, usuarioId);

    /// <summary>Quita una conexion.</summary>
    /// <param name="conexionId">Conexion.</param>
    /// <returns>La conexion quitada (null si no estaba).</returns>
    public ConexionMiembro? Quitar(string conexionId) => _conexiones.TryRemove(conexionId, out ConexionMiembro? c) ? c : null;

    /// <summary>Conexion registrada (null si no es de ningun miembro).</summary>
    /// <param name="conexionId">Conexion.</param>
    /// <returns>Conexion o null.</returns>
    public ConexionMiembro? Obtener(string conexionId) => _conexiones.TryGetValue(conexionId, out ConexionMiembro? c) ? c : null;

    /// <summary>Conexiones de una persona en la estacion de un propietario.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>Conexiones.</returns>
    public IReadOnlyList<string> ConexionesDe(string propietarioId, string usuarioId)
        => _conexiones.Values.Where(c => c.PropietarioId == propietarioId && c.UsuarioId == usuarioId).Select(c => c.ConexionId).ToList();

    /// <summary>Todas las conexiones de miembros de la estacion de un propietario.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <returns>Conexiones.</returns>
    public IReadOnlyList<ConexionMiembro> ConexionesDeEstacion(string propietarioId)
        => _conexiones.Values.Where(c => c.PropietarioId == propietarioId).ToList();

    /// <summary>True si la conexion pertenece a un miembro de la estacion de ese propietario.</summary>
    /// <param name="conexionId">Conexion.</param>
    /// <param name="propietarioId">Propietario.</param>
    /// <returns>True si es de esa estacion.</returns>
    public bool EsDe(string conexionId, string propietarioId) => _conexiones.TryGetValue(conexionId, out ConexionMiembro? c) && c.PropietarioId == propietarioId;

    /// <summary>Anota a que conexion hay que entregar la respuesta de un comando.</summary>
    /// <param name="comandoId">Comando.</param>
    /// <param name="conexionId">Conexion destinataria (<see cref="SinDestino"/> para descartar la respuesta).</param>
    /// <param name="ahora">Instante actual.</param>
    public void RegistrarComando(Guid comandoId, string conexionId, DateTimeOffset ahora)
    {
        if (_comandos.Count >= MaximoComandosPendientes)
        {
            DateTimeOffset limite = ahora.AddMinutes(-2);
            foreach (KeyValuePair<Guid, (string ConexionId, DateTimeOffset Fecha)> par in _comandos.Where(c => c.Value.Fecha < limite).ToList())
            {
                _comandos.TryRemove(par.Key, out _);
            }
        }

        _comandos[comandoId] = (conexionId, ahora);
    }

    /// <summary>Toma (y olvida) la conexion a la que va la respuesta de un comando.</summary>
    /// <param name="comandoId">Comando.</param>
    /// <param name="conexionId">Conexion destinataria (puede ser vacia: descartar).</param>
    /// <returns>True si el comando era de un tercero o interno.</returns>
    public bool TomarComando(Guid comandoId, out string conexionId)
    {
        if (_comandos.TryRemove(comandoId, out (string ConexionId, DateTimeOffset Fecha) c))
        {
            conexionId = c.ConexionId;
            return true;
        }

        conexionId = string.Empty;
        return false;
    }
}
