namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Tipo de separacion (duplex) de una memoria.</summary>
public enum ModoDuplex
{
    /// <summary>Simplex: transmite y recibe en la misma frecuencia.</summary>
    Ninguno,

    /// <summary>Transmite por encima de la frecuencia de recepcion.</summary>
    Mas,

    /// <summary>Transmite por debajo de la frecuencia de recepcion.</summary>
    Menos,

    /// <summary>La separacion guardada es la frecuencia de transmision completa.</summary>
    Split,
}

/// <summary>Tipo de tono de una memoria.</summary>
public enum TipoTono
{
    /// <summary>Sin tono.</summary>
    Ninguno,

    /// <summary>CTCSS solo en transmision (tono de repetidor).</summary>
    Tono,

    /// <summary>CTCSS en transmision y squelch por tono en recepcion.</summary>
    TSQL,

    /// <summary>DTCS (codigo digital).</summary>
    DTCS,

    /// <summary>Tonos distintos en transmision y recepcion.</summary>
    Cruzado,
}

/// <summary>
/// Memoria de radio (canal, repetidor o frecuencia favorita). Se guarda en la libreta propia; las memorias no se envian a la radio con
/// controladores: solo se importan y exportan como fichero (PRP herramientas-extra).
/// </summary>
public class MemoriaRadio
{
    /// <summary>Nombre del grupo por defecto.</summary>
    public const string GrupoPorDefecto = "General";

    /// <summary>Longitud maxima del nombre.</summary>
    public const int LongitudMaximaNombre = 32;

    /// <summary>Longitud maxima del grupo.</summary>
    public const int LongitudMaximaGrupo = 64;

    /// <summary>Longitud maxima de las notas.</summary>
    public const int LongitudMaximaNotas = 500;

    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre del grupo.</summary>
    public string Grupo { get; set; } = GrupoPorDefecto;

    /// <summary>Etiqueta de la memoria.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Frecuencia de recepcion en hercios.</summary>
    public long FrecuenciaHz { get; set; }

    /// <summary>Tipo de separacion.</summary>
    public ModoDuplex Duplex { get; set; } = ModoDuplex.Ninguno;

    /// <summary>Separacion en hercios o, con <see cref="ModoDuplex.Split"/>, frecuencia de transmision.</summary>
    public long? SeparacionHz { get; set; }

    /// <summary>Modo (FM, USB, LSB, CW, AM, ...), en mayusculas.</summary>
    public string Modo { get; set; } = "FM";

    /// <summary>Tipo de tono.</summary>
    public TipoTono TipoTono { get; set; } = TipoTono.Ninguno;

    /// <summary>Tono de recepcion en decimas de hercio (885 = 88,5 Hz).</summary>
    public int? TonoRxHz10 { get; set; }

    /// <summary>Tono de transmision en decimas de hercio.</summary>
    public int? TonoTxHz10 { get; set; }

    /// <summary>Codigo DTCS.</summary>
    public int? CodigoDtcs { get; set; }

    /// <summary>Potencia en vatios.</summary>
    public double? PotenciaVatios { get; set; }

    /// <summary>Posicion dentro del grupo.</summary>
    public int Orden { get; set; }

    /// <summary>Comentario libre.</summary>
    public string? Notas { get; set; }

    /// <summary>Fecha de creacion.</summary>
    public DateTimeOffset FechaCreacion { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Frecuencia de transmision calculada a partir de la separacion.</summary>
    /// <returns>Frecuencia de transmision en hercios.</returns>
    public long FrecuenciaTransmisionHz()
    {
        return Duplex switch
        {
            ModoDuplex.Mas => FrecuenciaHz + (SeparacionHz ?? 0),
            ModoDuplex.Menos => FrecuenciaHz - (SeparacionHz ?? 0),
            ModoDuplex.Split => SeparacionHz ?? FrecuenciaHz,
            _ => FrecuenciaHz,
        };
    }

    /// <summary>Clave de duplicado: misma frecuencia, modo, separacion y tonos.</summary>
    /// <returns>Texto que identifica la configuracion de radio de la memoria.</returns>
    public string ClaveDuplicado()
    {
        return string.Join('|', FrecuenciaHz, Modo, Duplex, SeparacionHz, TipoTono, TonoRxHz10, TonoTxHz10, CodigoDtcs);
    }

    /// <summary>Crea una copia independiente.</summary>
    /// <returns>Copia con el mismo identificador.</returns>
    public MemoriaRadio Clonar()
    {
        return (MemoriaRadio)MemberwiseClone();
    }
}

/// <summary>Error de validacion de una memoria.</summary>
/// <param name="Campo">Campo culpable.</param>
/// <param name="Codigo">Codigo traducible (<c>Mem_Err_*</c>).</param>
public sealed record ErrorMemoria(string Campo, string Codigo);

/// <summary>Reglas de validacion y normalizacion de memorias; compartidas por la libreta, los lectores y la API.</summary>
public static class ValidadorMemoria
{
    private const long FrecuenciaMaximaHz = 100_000_000_000;

    /// <summary>Normaliza los campos de texto (recorta, modo en mayusculas, grupo por defecto) sin validar.</summary>
    /// <param name="m">Memoria a normalizar (se modifica).</param>
    public static void Normalizar(MemoriaRadio m)
    {
        ArgumentNullException.ThrowIfNull(m);
        m.Nombre = (m.Nombre ?? string.Empty).Trim();
        m.Grupo = string.IsNullOrWhiteSpace(m.Grupo) ? MemoriaRadio.GrupoPorDefecto : m.Grupo.Trim();
        m.Modo = string.IsNullOrWhiteSpace(m.Modo) ? "FM" : m.Modo.Trim().ToUpperInvariant();
        m.Notas = string.IsNullOrWhiteSpace(m.Notas) ? null : m.Notas.Trim();
    }

    /// <summary>Valida una memoria ya normalizada.</summary>
    /// <param name="m">Memoria.</param>
    /// <returns>El primer error o null si es valida.</returns>
    public static ErrorMemoria? Validar(MemoriaRadio m)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (m.FrecuenciaHz <= 0 || m.FrecuenciaHz > FrecuenciaMaximaHz)
        {
            return new ErrorMemoria("frecuenciaHz", "Mem_Err_Frecuencia");
        }

        if (m.Nombre.Length > MemoriaRadio.LongitudMaximaNombre)
        {
            return new ErrorMemoria("nombre", "Mem_Err_NombreLargo");
        }

        if (m.Grupo.Length > MemoriaRadio.LongitudMaximaGrupo)
        {
            return new ErrorMemoria("grupo", "Mem_Err_GrupoLargo");
        }

        if (m.Modo.Length is 0 or > 12 || !m.Modo.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '+' or '/'))
        {
            return new ErrorMemoria("modo", "Mem_Err_Modo");
        }

        if (m.Notas is not null && m.Notas.Length > MemoriaRadio.LongitudMaximaNotas)
        {
            return new ErrorMemoria("notas", "Mem_Err_NotasLargas");
        }

        if (m.Duplex == ModoDuplex.Split && (m.SeparacionHz is null or <= 0 || m.SeparacionHz > FrecuenciaMaximaHz))
        {
            return new ErrorMemoria("separacionHz", "Mem_Err_SplitSinFrecuencia");
        }

        if (m.Duplex is ModoDuplex.Mas or ModoDuplex.Menos)
        {
            if (m.SeparacionHz is < 0 or > 1_000_000_000)
            {
                return new ErrorMemoria("separacionHz", "Mem_Err_Separacion");
            }

            if (m.Duplex == ModoDuplex.Menos && m.FrecuenciaHz - (m.SeparacionHz ?? 0) <= 0)
            {
                return new ErrorMemoria("separacionHz", "Mem_Err_Separacion");
            }
        }

        if (!TonoValido(m.TonoRxHz10) || !TonoValido(m.TonoTxHz10))
        {
            return new ErrorMemoria("tono", "Mem_Err_Tono");
        }

        if (m.CodigoDtcs is not null && !DtcsValido(m.CodigoDtcs.Value))
        {
            return new ErrorMemoria("codigoDtcs", "Mem_Err_Dtcs");
        }

        if (m.PotenciaVatios is not null && (!double.IsFinite(m.PotenciaVatios.Value) || m.PotenciaVatios <= 0 || m.PotenciaVatios > 1500))
        {
            return new ErrorMemoria("potenciaVatios", "Mem_Err_Potencia");
        }

        return null;
    }

    private static bool TonoValido(int? tono) => tono is null or (>= 500 and <= 3000);

    private static bool DtcsValido(int codigo)
    {
        if (codigo is < 0 or > 777)
        {
            return false;
        }

        // Es un numero en octal: ningun digito puede ser 8 o 9.
        return codigo.ToString(System.Globalization.CultureInfo.InvariantCulture).All(c => c <= '7');
    }
}

/// <summary>Clasifica una frecuencia como perteneciente o no a las bandas de radioaficion (rangos amplios de las tres regiones ITU).</summary>
public static class ClasificadorBandasAficion
{
    private static readonly (long Desde, long Hasta)[] Bandas =
    {
        (135_700, 137_800), (472_000, 479_000), (1_800_000, 2_000_000), (3_500_000, 4_000_000), (5_351_500, 5_366_500),
        (7_000_000, 7_300_000), (10_100_000, 10_150_000), (14_000_000, 14_350_000), (18_068_000, 18_168_000),
        (21_000_000, 21_450_000), (24_890_000, 24_990_000), (28_000_000, 29_700_000), (50_000_000, 54_000_000),
        (70_000_000, 70_500_000), (144_000_000, 148_000_000), (222_000_000, 225_000_000), (420_000_000, 450_000_000),
        (902_000_000, 928_000_000), (1_240_000_000, 1_300_000_000), (2_300_000_000, 2_450_000_000),
        (3_300_000_000, 3_500_000_000), (5_650_000_000, 5_925_000_000), (10_000_000_000, 10_500_000_000),
    };

    /// <summary>Indica si la frecuencia cae dentro de alguna banda de radioaficion.</summary>
    /// <param name="frecuenciaHz">Frecuencia en hercios.</param>
    /// <returns>True si es de radioaficion.</returns>
    public static bool EsRadioaficion(long frecuenciaHz)
    {
        foreach ((long desde, long hasta) in Bandas)
        {
            if (frecuenciaHz >= desde && frecuenciaHz <= hasta)
            {
                return true;
            }
        }

        return false;
    }
}
