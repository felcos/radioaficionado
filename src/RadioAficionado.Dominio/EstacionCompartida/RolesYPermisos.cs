using RadioAficionado.Compartido.Contratos;

namespace RadioAficionado.Dominio.Estaciones;

/// <summary>Rol de una persona respecto a una estacion compartida.</summary>
public enum RolEstacion
{
    /// <summary>Dueno de la estacion. No es una fila de miembros: se deriva de <c>estaciones_compartidas.propietario_id</c>.</summary>
    Propietario = 0,

    /// <summary>Cambia frecuencia y modo y transmite dentro de su licencia; no gestiona miembros, perfiles ni configuracion.</summary>
    Operador = 1,

    /// <summary>Opera solo dentro de los limites fijados en su invitacion.</summary>
    Invitado = 2,

    /// <summary>Ve estado, espectro y decodificaciones y, si se le concede, escucha; nunca envia ordenes.</summary>
    SoloEscucha = 3,

    /// <summary>Permisos y limites de una plantilla propia del propietario.</summary>
    Personalizado = 4
}

/// <summary>Permiso concreto sobre la estacion.</summary>
public enum PermisoEstacion
{
    /// <summary>Ver el estado de la radio.</summary>
    VerEstado = 0,

    /// <summary>Escuchar el audio de la radio.</summary>
    EscucharAudio = 1,

    /// <summary>Ver el espectro de la radio.</summary>
    VerEspectro = 2,

    /// <summary>Ver las decodificaciones.</summary>
    VerDecodificaciones = 3,

    /// <summary>Cambiar frecuencia, banda, VFO y split.</summary>
    CambiarFrecuencia = 4,

    /// <summary>Cambiar el modo.</summary>
    CambiarModo = 5,

    /// <summary>Pedir turno y transmitir (PTT y potencia).</summary>
    Transmitir = 6,

    /// <summary>Enviar audio a la radio (solo el titular del turno).</summary>
    EnviarAudio = 7,

    /// <summary>Escuchar el receptor SDR compartido (propiedad de este PRP: lo consume el SDR avanzado).</summary>
    EscucharSdr = 8
}

/// <summary>Estado de un miembro.</summary>
public enum EstadoMiembro
{
    /// <summary>Esperando la aprobacion local del propietario (modo estricto).</summary>
    Pendiente = 0,

    /// <summary>Puede operar segun su rol.</summary>
    Activo = 1,

    /// <summary>Suspendido (por el propietario o por licencia caducada): no transmite.</summary>
    Suspendido = 2,

    /// <summary>Revocado: sin acceso.</summary>
    Revocado = 3,

    /// <summary>Su acceso caduco.</summary>
    Caducado = 4
}

/// <summary>Clase de orden que un tercero puede intentar sobre la estacion (se deriva del tipo de comando).</summary>
public enum ClaseOrdenEstacion
{
    /// <summary>Consultar el estado.</summary>
    Estado,

    /// <summary>Frecuencia, banda, VFO o split.</summary>
    Frecuencia,

    /// <summary>Modo.</summary>
    Modo,

    /// <summary>Potencia de salida.</summary>
    Potencia,

    /// <summary>PTT.</summary>
    Ptt,

    /// <summary>Pedir, liberar o ceder el turno, y latido.</summary>
    Turno,

    /// <summary>Todo lo demas (conexion, perfiles, configuracion, aprobaciones): solo el propietario.</summary>
    SoloPropietario
}

/// <summary>Matriz de roles, permisos y ordenes.</summary>
public static class MatrizPermisos
{
    private static readonly PermisoEstacion[] _solo = [PermisoEstacion.VerEstado, PermisoEstacion.VerEspectro, PermisoEstacion.VerDecodificaciones, PermisoEstacion.EscucharAudio, PermisoEstacion.EscucharSdr];

    private static readonly PermisoEstacion[] _invitado =
    [
        PermisoEstacion.VerEstado, PermisoEstacion.VerEspectro, PermisoEstacion.VerDecodificaciones, PermisoEstacion.EscucharAudio,
        PermisoEstacion.EscucharSdr, PermisoEstacion.CambiarFrecuencia, PermisoEstacion.CambiarModo, PermisoEstacion.Transmitir
    ];

    private static readonly PermisoEstacion[] _operador =
    [
        PermisoEstacion.VerEstado, PermisoEstacion.VerEspectro, PermisoEstacion.VerDecodificaciones, PermisoEstacion.EscucharAudio,
        PermisoEstacion.EscucharSdr, PermisoEstacion.CambiarFrecuencia, PermisoEstacion.CambiarModo, PermisoEstacion.Transmitir,
        PermisoEstacion.EnviarAudio
    ];

    /// <summary>Permisos base de un rol (el propietario los tiene todos; Personalizado, ninguno hasta aplicar una plantilla).</summary>
    /// <param name="rol">Rol.</param>
    /// <returns>Conjunto de permisos.</returns>
    public static IReadOnlySet<PermisoEstacion> PermisosBase(RolEstacion rol)
    {
        return rol switch
        {
            RolEstacion.Propietario => new HashSet<PermisoEstacion>(Enum.GetValues<PermisoEstacion>()),
            RolEstacion.Operador => new HashSet<PermisoEstacion>(_operador),
            RolEstacion.Invitado => new HashSet<PermisoEstacion>(_invitado),
            RolEstacion.SoloEscucha => new HashSet<PermisoEstacion>(_solo),
            _ => new HashSet<PermisoEstacion>()
        };
    }

    /// <summary>True si el rol puede, por defecto, transmitir (para decidir la aprobacion local).</summary>
    /// <param name="permisos">Permisos efectivos.</param>
    /// <returns>True si incluye algun permiso que gobierna la radio.</returns>
    public static bool PuedeOperarLaRadio(IReadOnlySet<PermisoEstacion> permisos)
    {
        ArgumentNullException.ThrowIfNull(permisos);
        return permisos.Contains(PermisoEstacion.Transmitir) || permisos.Contains(PermisoEstacion.CambiarFrecuencia)
            || permisos.Contains(PermisoEstacion.CambiarModo) || permisos.Contains(PermisoEstacion.EnviarAudio);
    }

    /// <summary>Clasifica un tipo de comando del relay (lista cerrada: lo desconocido es solo del propietario).</summary>
    /// <param name="tipo">Tipo de comando.</param>
    /// <returns>Clase de orden.</returns>
    public static ClaseOrdenEstacion Clasificar(TipoComandoRig tipo)
    {
        return tipo switch
        {
            TipoComandoRig.ObtenerEstado or TipoComandoRig.ObtenerEstadoEstacion => ClaseOrdenEstacion.Estado,
            TipoComandoRig.CambiarFrecuencia or TipoComandoRig.CambiarBanda => ClaseOrdenEstacion.Frecuencia,
            TipoComandoRig.CambiarModo => ClaseOrdenEstacion.Modo,
            TipoComandoRig.CambiarPotencia => ClaseOrdenEstacion.Potencia,
            TipoComandoRig.CambiarPtt => ClaseOrdenEstacion.Ptt,
            TipoComandoRig.PedirTurno or TipoComandoRig.LiberarTurno or TipoComandoRig.CederTurno
                or TipoComandoRig.LatidoPtt or TipoComandoRig.ClienteDesconectado => ClaseOrdenEstacion.Turno,
            // VFO, split, estado del control de radio, perfiles, conexion, politica y corte: solo el propietario (lista cerrada).
            _ => ClaseOrdenEstacion.SoloPropietario
        };
    }

    /// <summary>Permiso necesario para una clase de orden (null si nadie salvo el propietario puede darla).</summary>
    /// <param name="clase">Clase de orden.</param>
    /// <returns>Permiso necesario o null.</returns>
    public static PermisoEstacion? PermisoNecesario(ClaseOrdenEstacion clase)
    {
        return clase switch
        {
            ClaseOrdenEstacion.Estado => PermisoEstacion.VerEstado,
            ClaseOrdenEstacion.Frecuencia => PermisoEstacion.CambiarFrecuencia,
            ClaseOrdenEstacion.Modo => PermisoEstacion.CambiarModo,
            ClaseOrdenEstacion.Potencia => PermisoEstacion.Transmitir,
            ClaseOrdenEstacion.Ptt => PermisoEstacion.Transmitir,
            ClaseOrdenEstacion.Turno => PermisoEstacion.Transmitir,
            _ => null
        };
    }
}
