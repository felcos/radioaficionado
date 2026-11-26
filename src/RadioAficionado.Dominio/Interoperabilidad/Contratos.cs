using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Interoperabilidad;

/// <summary>Resuelve la entidad, zonas y continente de un indicativo.</summary>
public interface IResolutorEntidades
{
    /// <summary>Fecha o version de la tabla de prefijos en uso (null para el catalogo interno).</summary>
    string? VersionTabla { get; }

    /// <summary>Resuelve el indicativo.</summary>
    /// <param name="indicativo">Indicativo con o sin modificadores (por ejemplo EA8/DL1ABC).</param>
    ResultadoEntidad Resolver(string indicativo);
}

/// <summary>Indice en memoria del logbook para calcular necesidades sin recorrerlo entero.</summary>
public interface IIndiceLogbook
{
    /// <summary>Numero de contactos indexados.</summary>
    int TotalContactos { get; }

    /// <summary>Hay datos de confirmacion (si no, solo se distingue "trabajado").</summary>
    bool ConfirmacionesDisponibles { get; }

    /// <summary>Se produce tras cualquier cambio del indice.</summary>
    event EventHandler? Cambiado;

    /// <summary>Reconstruye el indice completo.</summary>
    /// <param name="qsos">Contactos del logbook.</param>
    /// <param name="confirmados">Identificadores de contactos con confirmacion real.</param>
    /// <param name="confirmacionesDisponibles">Si el repositorio de confirmaciones devolvio datos.</param>
    void Reconstruir(IEnumerable<Qso> qsos, IReadOnlySet<Guid> confirmados, bool confirmacionesDisponibles);

    /// <summary>Anade o actualiza un contacto.</summary>
    /// <param name="qso">Contacto.</param>
    /// <param name="confirmado">Tiene confirmacion real.</param>
    void Registrar(Qso qso, bool confirmado);

    /// <summary>Quita un contacto.</summary>
    /// <param name="qsoId">Identificador del contacto.</param>
    void Eliminar(Guid qsoId);

    /// <summary>Entidad trabajada.</summary>
    /// <param name="claveEntidad">Clave de la entidad (vease <see cref="ExtensionesEntidad.Clave"/>).</param>
    bool EntidadTrabajada(string claveEntidad);

    /// <summary>Entidad trabajada en la banda.</summary>
    /// <param name="claveEntidad">Clave de la entidad (vease <see cref="ExtensionesEntidad.Clave"/>).</param>
    /// <param name="banda">Banda.</param>
    bool EntidadTrabajadaEnBanda(string claveEntidad, BandaRadio banda);

    /// <summary>Entidad trabajada en el modo.</summary>
    /// <param name="claveEntidad">Clave de la entidad (vease <see cref="ExtensionesEntidad.Clave"/>).</param>
    /// <param name="modo">Modo.</param>
    bool EntidadTrabajadaEnModo(string claveEntidad, ModoOperacion modo);

    /// <summary>Zona CQ trabajada.</summary>
    /// <param name="zona">Zona CQ.</param>
    bool ZonaCqTrabajada(int zona);

    /// <summary>Cuadricula de 4 caracteres trabajada.</summary>
    /// <param name="cuadricula4">Cuadricula.</param>
    bool CuadriculaTrabajada(string cuadricula4);

    /// <summary>Cuadricula de 4 caracteres trabajada en la banda.</summary>
    /// <param name="cuadricula4">Cuadricula.</param>
    /// <param name="banda">Banda.</param>
    bool CuadriculaTrabajadaEnBanda(string cuadricula4, BandaRadio banda);

    /// <summary>Continente trabajado.</summary>
    /// <param name="continente">Continente.</param>
    bool ContinenteTrabajado(string continente);

    /// <summary>Indicativo trabajado; banda y modo nulos significan "en cualquiera".</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="banda">Banda o null.</param>
    /// <param name="modo">Modo o null.</param>
    bool IndicativoTrabajado(string indicativo, BandaRadio? banda, ModoOperacion? modo);

    /// <summary>Indicativo con confirmacion real; banda y modo nulos significan "en cualquiera".</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="banda">Banda o null.</param>
    /// <param name="modo">Modo o null.</param>
    bool IndicativoConfirmado(string indicativo, BandaRadio? banda, ModoOperacion? modo);
}

/// <summary>Calcula las necesidades de un indicativo contra el logbook.</summary>
public interface IEvaluadorNecesidades
{
    /// <summary>Evalua un indicativo.</summary>
    /// <param name="indicativo">Indicativo de la estacion.</param>
    /// <param name="cuadricula">Cuadricula si se conoce.</param>
    /// <param name="banda">Banda actual si se conoce.</param>
    /// <param name="modo">Modo actual si se conoce.</param>
    NecesidadIndicativo Evaluar(string indicativo, string? cuadricula, BandaRadio? banda, ModoOperacion? modo);
}

/// <summary>Detecta contactos duplicados por indicativo, banda, modo y hora con tolerancia.</summary>
public interface IDetectorDuplicados
{
    /// <summary>Comprueba si ya existe un contacto equivalente en el logbook.</summary>
    /// <param name="indicativo">Indicativo contactado.</param>
    /// <param name="inicio">Hora de inicio (UTC).</param>
    /// <param name="banda">Banda, si se conoce.</param>
    /// <param name="modo">Modo.</param>
    /// <param name="tolerancia">Tolerancia de hora.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<bool> EsDuplicadoAsync(string indicativo, DateTimeOffset inicio, BandaRadio? banda, ModoOperacion modo, TimeSpan tolerancia, CancellationToken ct);
}

/// <summary>Datos de un contacto guardado.</summary>
/// <param name="Qso">Contacto guardado.</param>
/// <param name="Origen">Origen del contacto: "local" (operacion propia), "udp", "n1mm" o "adif". Evita devolver a una aplicacion su propio contacto como eco.</param>
public sealed record QsoGuardadoArgs(Qso Qso, string Origen);

/// <summary>Publica los contactos guardados para que otros componentes (UDP, Wavelog, N1MM, roster) reaccionen.</summary>
public interface IPublicadorQsoGuardado
{
    /// <summary>Se produce al guardar un contacto nuevo.</summary>
    event EventHandler<QsoGuardadoArgs>? QsoGuardado;

    /// <summary>Se produce al eliminar un contacto.</summary>
    event EventHandler<Guid>? QsoEliminado;

    /// <summary>Notifica un contacto guardado.</summary>
    /// <param name="qso">Contacto guardado.</param>
    /// <param name="origen">Origen del contacto.</param>
    void NotificarGuardado(Qso qso, string origen = "local");

    /// <summary>Notifica un contacto eliminado.</summary>
    /// <param name="qsoId">Identificador del contacto eliminado.</param>
    void NotificarEliminado(Guid qsoId);
}

/// <summary>Extensiones de <see cref="EntidadDxcc"/> para el indice del logbook.</summary>
public static class ExtensionesEntidad
{
    /// <summary>
    /// Clave estable de una entidad: el prefijo principal (con "*" si esta eliminada). Se usa en lugar del numero porque
    /// el catalogo interno repite algunos numeros (verificado: Suecia y Suiza comparten el 284) y una tabla de prefijos
    /// cargada por el usuario puede traer entidades sin numero.
    /// </summary>
    /// <param name="entidad">Entidad.</param>
    public static string Clave(this EntidadDxcc entidad)
    {
        ArgumentNullException.ThrowIfNull(entidad);
        return entidad.Eliminada ? entidad.Prefijo + "*" : entidad.Prefijo;
    }
}
