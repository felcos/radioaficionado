using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Nativo.Rig.Cat;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Equivalencia entre un modelo del CAT nativo y un modelo de Hamlib.
/// </summary>
/// <param name="Nativo">Valor del enumerado del CAT nativo.</param>
/// <param name="Fabricante">Fabricante.</param>
/// <param name="NombreVisible">Nombre para mostrar (el del modelo nativo).</param>
/// <param name="IdHamlib">Identificador en Hamlib 4.6.1 (0 si no hay equivalente).</param>
/// <param name="NombreHamlib">Nombre del modelo en Hamlib 4.6.1 (vacio si no hay equivalente).</param>
/// <param name="Aproximada">True si el nombre no coincide exactamente y la equivalencia es la mas cercana (por ejemplo FT-1200 a FTDX-1200).</param>
public sealed record EquivalenciaModelo(
    ModeloRadio Nativo,
    string Fabricante,
    string NombreVisible,
    int IdHamlib,
    string NombreHamlib,
    bool Aproximada = false)
{
    /// <summary>True si el modelo tiene equivalente en Hamlib.</summary>
    public bool TieneEquivalente => IdHamlib > 0;
}

/// <summary>
/// Tabla de equivalencias de los modelos soportados hoy por el CAT nativo con los modelos de Hamlib 4.6.1.
/// </summary>
/// <remarks>
/// <para>Verificada contra una captura real de <c>rigctl -l</c> (Hamlib 4.6.1): hay un test que comprueba que cada id y nombre existen.</para>
/// <para>Sin equivalente en 4.6.1: IC-7400 y TH-D75. Siguen disponibles mediante el respaldo de control directo.</para>
/// </remarks>
public static class EquivalenciasModeloRadio
{
    private static readonly IReadOnlyList<EquivalenciaModelo> _todas = new List<EquivalenciaModelo>
    {
        // Yaesu
        new(ModeloRadio.YaesuFt991, "Yaesu", "FT-991", 1035, "FT-991"),
        new(ModeloRadio.YaesuFt991A, "Yaesu", "FT-991A", 1035, "FT-991"),
        new(ModeloRadio.YaesuFt891, "Yaesu", "FT-891", 1036, "FT-891"),
        new(ModeloRadio.YaesuFt710, "Yaesu", "FT-710", 1049, "FT-710"),
        new(ModeloRadio.YaesuFtdx10, "Yaesu", "FTDX-10", 1042, "FTDX-10"),
        new(ModeloRadio.YaesuFtdx101, "Yaesu", "FTDX-101", 1040, "FTDX-101D"),
        new(ModeloRadio.YaesuFt450, "Yaesu", "FT-450", 1027, "FT-450"),
        new(ModeloRadio.YaesuFt450D, "Yaesu", "FT-450D", 1046, "FT-450D"),
        new(ModeloRadio.YaesuFt950, "Yaesu", "FT-950", 1028, "FT-950"),
        new(ModeloRadio.YaesuFt1200, "Yaesu", "FT-1200", 1034, "FTDX-1200", Aproximada: true),
        new(ModeloRadio.YaesuFt2000, "Yaesu", "FT-2000", 1029, "FT-2000"),
        new(ModeloRadio.YaesuFt3000, "Yaesu", "FT-3000", 1037, "FTDX-3000", Aproximada: true),
        new(ModeloRadio.YaesuFt5000, "Yaesu", "FT-5000", 1032, "FTDX-5000", Aproximada: true),
        new(ModeloRadio.YaesuFtdx101Mp, "Yaesu", "FTDX-101MP", 1044, "FTDX-101MP"),
        new(ModeloRadio.YaesuFtdx3000, "Yaesu", "FTDX-3000", 1037, "FTDX-3000"),
        new(ModeloRadio.YaesuFtdx5000, "Yaesu", "FTDX-5000", 1032, "FTDX-5000"),

        // Icom
        new(ModeloRadio.IcomIc7300, "Icom", "IC-7300", 3073, "IC-7300"),
        new(ModeloRadio.IcomIc7100, "Icom", "IC-7100", 3070, "IC-7100"),
        new(ModeloRadio.IcomIc705, "Icom", "IC-705", 3085, "IC-705"),
        new(ModeloRadio.IcomIc9700, "Icom", "IC-9700", 3081, "IC-9700"),
        new(ModeloRadio.IcomIc7610, "Icom", "IC-7610", 3078, "IC-7610"),
        new(ModeloRadio.IcomIc7851, "Icom", "IC-7851", 3075, "IC-7850/7851"),
        new(ModeloRadio.IcomIc7400, "Icom", "IC-7400", 0, string.Empty),
        new(ModeloRadio.IcomIc746, "Icom", "IC-746", 3023, "IC-746"),
        new(ModeloRadio.IcomIc746Pro, "Icom", "IC-746PRO", 3046, "IC-746PRO"),
        new(ModeloRadio.IcomIc756Pro3, "Icom", "IC-756PRO3", 3057, "IC-756PROIII"),
        new(ModeloRadio.IcomIc718, "Icom", "IC-718", 3013, "IC-718"),
        new(ModeloRadio.IcomIcR8600, "Icom", "IC-R8600", 3079, "IC-R8600"),

        // Kenwood
        new(ModeloRadio.KenwoodTs890, "Kenwood", "TS-890", 2041, "TS-890S"),
        new(ModeloRadio.KenwoodTs590, "Kenwood", "TS-590", 2031, "TS-590S"),
        new(ModeloRadio.KenwoodTs990, "Kenwood", "TS-990", 2039, "TS-990S"),
        new(ModeloRadio.KenwoodTs480, "Kenwood", "TS-480", 2028, "TS-480"),
        new(ModeloRadio.KenwoodTs2000, "Kenwood", "TS-2000", 2014, "TS-2000"),
        new(ModeloRadio.KenwoodTs570, "Kenwood", "TS-570", 2004, "TS-570D"),
        new(ModeloRadio.KenwoodThD74, "Kenwood", "TH-D74", 2042, "TH-D74"),
        new(ModeloRadio.KenwoodThD75, "Kenwood", "TH-D75", 0, string.Empty),

        // Elecraft
        new(ModeloRadio.ElecraftK3, "Elecraft", "K3", 2029, "K3"),
        new(ModeloRadio.ElecraftKx3, "Elecraft", "KX3", 2045, "KX3"),
        new(ModeloRadio.ElecraftK4, "Elecraft", "K4", 2047, "K4"),
        new(ModeloRadio.ElecraftKx2, "Elecraft", "KX2", 2044, "KX2"),
        new(ModeloRadio.ElecraftK2, "Elecraft", "K2", 2021, "K2"),

        // FlexRadio (el CAT nativo no lo soporta aun: solo existen como equivalencia)
        new(ModeloRadio.Flex6400, "FlexRadio", "Flex-6400", 2036, "6xxx", Aproximada: true),
        new(ModeloRadio.Flex6600, "FlexRadio", "Flex-6600", 2036, "6xxx", Aproximada: true),
        new(ModeloRadio.Flex6700, "FlexRadio", "Flex-6700", 2036, "6xxx", Aproximada: true)
    };

    /// <summary>Todas las equivalencias (incluidas las de modelos sin protocolo nativo).</summary>
    public static IReadOnlyList<EquivalenciaModelo> Todas => _todas;

    /// <summary>
    /// Los modelos que el CAT nativo soporta de verdad hoy (los que tienen protocolo): son los 41 del respaldo.
    /// </summary>
    public static IReadOnlyList<EquivalenciaModelo> SoportadosPorElRespaldo =>
        _todas.Where(e => FabricaProtocoloCat.Crear(e.Nativo) is not null).ToList();

    /// <summary>
    /// Busca la equivalencia de un modelo nativo.
    /// </summary>
    /// <param name="nativo">Modelo del CAT nativo.</param>
    /// <returns>La equivalencia o null (por ejemplo para Automatico).</returns>
    public static EquivalenciaModelo? ObtenerPorNativo(ModeloRadio nativo)
    {
        return _todas.FirstOrDefault(e => e.Nativo == nativo);
    }

    /// <summary>
    /// Busca la primera equivalencia con protocolo nativo para un id de Hamlib.
    /// </summary>
    /// <param name="idHamlib">Identificador de Hamlib.</param>
    /// <returns>La equivalencia o null.</returns>
    public static EquivalenciaModelo? ObtenerPorIdHamlib(int idHamlib)
    {
        if (idHamlib <= 0)
        {
            return null;
        }

        return SoportadosPorElRespaldo.FirstOrDefault(e => e.IdHamlib == idHamlib);
    }

    /// <summary>
    /// Los 41 modelos del respaldo como entradas del catalogo (para cuando no hay motor ni copia).
    /// </summary>
    /// <returns>Lista de modelos con su equivalente nativo.</returns>
    public static IReadOnlyList<ModeloCatalogo> ModelosDelRespaldo()
    {
        return SoportadosPorElRespaldo
            .Select(e => new ModeloCatalogo(
                e.IdHamlib,
                e.Fabricante,
                e.NombreVisible,
                EstabilidadModelo.Desconocida,
                string.Empty,
                string.Empty,
                e.Nativo.ToString()))
            .ToList();
    }
}
