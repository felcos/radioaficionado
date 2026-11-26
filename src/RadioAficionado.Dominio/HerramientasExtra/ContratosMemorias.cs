namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Formato de fichero de memorias.</summary>
public enum FormatoMemorias
{
    /// <summary>Se detecta por la cabecera.</summary>
    Auto,

    /// <summary>Hoja de calculo CSV generica de CHIRP.</summary>
    Chirp,

    /// <summary>Formato propio completo (ida y vuelta sin perdida).</summary>
    Propio,
}

/// <summary>Politica ante memorias duplicadas al importar.</summary>
public enum PoliticaDuplicados
{
    /// <summary>No importa la fila duplicada.</summary>
    Omitir,

    /// <summary>Actualiza la memoria existente con los datos de la fila.</summary>
    Fusionar,

    /// <summary>Importa igualmente, creando un duplicado.</summary>
    ImportarTodo,
}

/// <summary>Fila que no se pudo importar.</summary>
/// <param name="Linea">Numero de linea del fichero (la cabecera es la 1).</param>
/// <param name="Codigo">Codigo traducible del motivo (<c>Mem_Err_*</c>).</param>
/// <param name="Campo">Campo culpable, si se conoce.</param>
public sealed record FilaRechazada(int Linea, string Codigo, string? Campo);

/// <summary>Resultado de leer un fichero de memorias.</summary>
/// <param name="Formato">Formato detectado o usado.</param>
/// <param name="Memorias">Memorias validas, en el orden del fichero.</param>
/// <param name="Rechazadas">Filas rechazadas con su motivo.</param>
/// <param name="ColumnasIgnoradas">Columnas de la cabecera sin equivalente.</param>
/// <param name="FueraDeBandas">Cuantas memorias validas quedan fuera de las bandas de radioaficion (se importan con aviso).</param>
public sealed record ResultadoLectura(FormatoMemorias Formato, IReadOnlyList<MemoriaRadio> Memorias, IReadOnlyList<FilaRechazada> Rechazadas,
    IReadOnlyList<string> ColumnasIgnoradas, int FueraDeBandas)
{
    /// <summary>Resultado vacio de un fichero ilegible.</summary>
    /// <param name="codigo">Codigo del motivo.</param>
    /// <returns>Resultado con una sola fila rechazada (la 0).</returns>
    public static ResultadoLectura Ilegible(string codigo)
    {
        return new ResultadoLectura(FormatoMemorias.Auto, Array.Empty<MemoriaRadio>(), new[] { new FilaRechazada(0, codigo, null) },
            Array.Empty<string>(), 0);
    }
}

/// <summary>Campo de una memoria que el formato de destino no puede guardar.</summary>
/// <param name="Campo">Nombre del campo (<c>Grupo</c>, <c>Id</c>, ...).</param>
/// <param name="Afectadas">Memorias afectadas.</param>
public sealed record AvisoExportacion(string Campo, int Afectadas);

/// <summary>Lector de un formato de fichero de memorias; nunca lanza por un fichero mal formado.</summary>
public interface ILectorMemorias
{
    /// <summary>Formato que entiende este lector.</summary>
    FormatoMemorias Formato { get; }

    /// <summary>Indica si el contenido parece de este formato (por su cabecera).</summary>
    /// <param name="contenido">Texto del fichero.</param>
    /// <returns>True si lo reconoce.</returns>
    bool Reconoce(string contenido);

    /// <summary>Lee y valida cada fila.</summary>
    /// <param name="contenido">Texto del fichero.</param>
    /// <returns>Memorias validas, filas rechazadas y columnas ignoradas.</returns>
    ResultadoLectura Leer(string contenido);
}

/// <summary>Escritor de un formato de fichero de memorias.</summary>
public interface IEscritorMemorias
{
    /// <summary>Formato que escribe.</summary>
    FormatoMemorias Formato { get; }

    /// <summary>Indica que campos de las memorias no tienen equivalente en este formato.</summary>
    /// <param name="memorias">Memorias a exportar.</param>
    /// <returns>Avisos; vacio si no se pierde nada.</returns>
    IReadOnlyList<AvisoExportacion> AvisosDePerdida(IReadOnlyList<MemoriaRadio> memorias);

    /// <summary>Genera el texto del fichero.</summary>
    /// <param name="memorias">Memorias a exportar.</param>
    /// <returns>Contenido del fichero.</returns>
    string Escribir(IReadOnlyList<MemoriaRadio> memorias);
}

/// <summary>Repositorio de la libreta de memorias.</summary>
public interface IRepositorioMemorias
{
    /// <summary>Lista las memorias, opcionalmente de un grupo, ordenadas por grupo y orden.</summary>
    /// <param name="grupo">Grupo o null para todos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Las memorias.</returns>
    Task<IReadOnlyList<MemoriaRadio>> ListarAsync(string? grupo, CancellationToken ct);

    /// <summary>Obtiene una memoria.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La memoria o null.</returns>
    Task<MemoriaRadio?> ObtenerAsync(Guid id, CancellationToken ct);

    /// <summary>Anade memorias.</summary>
    /// <param name="memorias">Memorias.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarAsync(IReadOnlyList<MemoriaRadio> memorias, CancellationToken ct);

    /// <summary>Actualiza una memoria existente.</summary>
    /// <param name="memoria">Memoria con los nuevos valores.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> ActualizarAsync(MemoriaRadio memoria, CancellationToken ct);

    /// <summary>Elimina una memoria.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> EliminarAsync(Guid id, CancellationToken ct);

    /// <summary>Cuenta las memorias.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Total.</returns>
    Task<int> ContarAsync(CancellationToken ct);
}
