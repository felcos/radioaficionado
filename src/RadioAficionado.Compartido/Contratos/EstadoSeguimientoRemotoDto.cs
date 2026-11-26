namespace RadioAficionado.Compartido.Contratos;

/// <summary>
/// Estado del seguimiento de un satelite que el Servicio local comunica a la web (solo lectura). Lleva solo azimut, elevacion y
/// estado: NUNCA la ubicacion de la estacion ni ningun dato de configuracion del rotor.
/// </summary>
/// <param name="Estado">inactivo, preparando, siguiendo, pausado, emergencia o finalizado.</param>
/// <param name="Satelite">Nombre del satelite (vacio si no hay seguimiento).</param>
/// <param name="Azimut">Azimut del satelite en grados.</param>
/// <param name="Elevacion">Elevacion del satelite en grados.</param>
/// <param name="SegundosRestantes">Segundos hasta el fin del paso.</param>
/// <param name="SegundosParaInicio">Segundos hasta el inicio del paso.</param>
/// <param name="SoloMostrar">El seguimiento solo muestra (no envia ordenes a radio ni rotor).</param>
/// <param name="Simulacion">El paso es una simulacion.</param>
public sealed record EstadoSeguimientoRemotoDto(
    string Estado,
    string Satelite,
    double Azimut,
    double Elevacion,
    double SegundosRestantes,
    double SegundosParaInicio,
    bool SoloMostrar,
    bool Simulacion);
