namespace RadioAficionado.Dominio.Interoperabilidad;

/// <summary>
/// Campos ADIF de un contacto que la aplicacion no interpreta (por ejemplo SUBMODE, STATE, APP_xxx de otros programas). Se
/// conservan tal cual al importar y se reexportan sin cambios, para no perder datos al pasar el log por esta aplicacion.
/// </summary>
public sealed class CamposAdifQso
{
    /// <summary>Longitud maxima del JSON de campos (proteccion frente a ficheros hostiles).</summary>
    public const int LongitudMaximaJson = 8192;

    /// <summary>Contacto al que pertenecen (clave primaria y clave foranea).</summary>
    public Guid QsoId { get; private set; }

    /// <summary>Campos como objeto JSON (nombre del campo ADIF en mayusculas y su valor).</summary>
    public string CamposJson { get; private set; } = "{}";

    private CamposAdifQso()
    {
    }

    /// <summary>Crea el registro.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="camposJson">Objeto JSON con los campos.</param>
    public static CamposAdifQso Crear(Guid qsoId, string camposJson)
    {
        if (qsoId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del contacto no puede estar vacio.", nameof(qsoId));
        }

        if (string.IsNullOrWhiteSpace(camposJson) || camposJson.Length > LongitudMaximaJson)
        {
            throw new ArgumentException("Los campos adicionales estan vacios o son demasiado largos.", nameof(camposJson));
        }

        return new CamposAdifQso { QsoId = qsoId, CamposJson = camposJson };
    }

    /// <summary>Sustituye los campos.</summary>
    /// <param name="camposJson">Objeto JSON con los campos.</param>
    public void Actualizar(string camposJson)
    {
        if (string.IsNullOrWhiteSpace(camposJson) || camposJson.Length > LongitudMaximaJson)
        {
            throw new ArgumentException("Los campos adicionales estan vacios o son demasiado largos.", nameof(camposJson));
        }

        CamposJson = camposJson;
    }
}

/// <summary>Repositorio de los campos ADIF no interpretados de cada contacto.</summary>
public interface IRepositorioCamposAdif
{
    /// <summary>Obtiene los campos de un contacto (null si no tiene).</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<CamposAdifQso?> ObtenerAsync(Guid qsoId, CancellationToken ct);

    /// <summary>Obtiene los campos de varios contactos.</summary>
    /// <param name="qsoIds">Contactos.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<IReadOnlyDictionary<Guid, string>> ObtenerVariosAsync(IReadOnlyCollection<Guid> qsoIds, CancellationToken ct);

    /// <summary>Anade o sustituye los campos de un contacto.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="camposJson">Objeto JSON con los campos.</param>
    /// <param name="ct">Cancelacion.</param>
    Task GuardarAsync(Guid qsoId, string camposJson, CancellationToken ct);
}
