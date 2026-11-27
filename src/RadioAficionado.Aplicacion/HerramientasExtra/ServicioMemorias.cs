using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Aplicacion.HerramientasExtra;

/// <summary>Resultado de importar un fichero de memorias.</summary>
/// <param name="Formato">Formato usado.</param>
/// <param name="Importadas">Memorias nuevas guardadas.</param>
/// <param name="Fusionadas">Memorias existentes actualizadas.</param>
/// <param name="Omitidas">Filas duplicadas no importadas.</param>
/// <param name="Rechazadas">Filas rechazadas con su motivo.</param>
/// <param name="ColumnasIgnoradas">Columnas del fichero sin equivalente.</param>
/// <param name="FueraDeBandas">Memorias validas fuera de las bandas de radioaficion (importadas con aviso).</param>
/// <param name="Duplicadas">Duplicados detectados (la politica decide que se hizo con ellos).</param>
public sealed record ResultadoImportacionMemorias(FormatoMemorias Formato, int Importadas, int Fusionadas, int Omitidas,
    IReadOnlyList<FilaRechazada> Rechazadas, IReadOnlyList<string> ColumnasIgnoradas, int FueraDeBandas, int Duplicadas);

/// <summary>Exportacion lista para descargar.</summary>
/// <param name="Contenido">Texto del fichero.</param>
/// <param name="Formato">Formato.</param>
/// <param name="Cantidad">Memorias exportadas.</param>
/// <param name="Avisos">Campos que el formato no puede guardar.</param>
public sealed record ExportacionMemorias(string Contenido, FormatoMemorias Formato, int Cantidad, IReadOnlyList<AvisoExportacion> Avisos);

/// <summary>Se lanza cuando ya hay una importacion en curso (HTTP 409).</summary>
public sealed class ImportacionEnCursoException : InvalidOperationException
{
    /// <summary>Crea la excepcion.</summary>
    public ImportacionEnCursoException()
        : base("Importacion en curso")
    {
    }
}

/// <summary>Se lanza cuando un fichero supera el tamano maximo (HTTP 413).</summary>
public sealed class FicheroDemasiadoGrandeException : InvalidOperationException
{
    /// <summary>Crea la excepcion.</summary>
    public FicheroDemasiadoGrandeException()
        : base("Fichero demasiado grande")
    {
    }
}

/// <summary>Estado compartido entre peticiones: evita importaciones simultaneas y recuerda lo ultimo borrado para deshacer.</summary>
public sealed class EstadoLibretaMemorias
{
    private readonly object _bloqueo = new();
    private readonly Stack<MemoriaRadio> _papelera = new();

    /// <summary>Semaforo de importacion (una a la vez).</summary>
    public SemaphoreSlim Importacion { get; } = new(1, 1);

    /// <summary>Guarda una memoria borrada para poder deshacer durante la sesion (maximo 50).</summary>
    /// <param name="memoria">Memoria borrada.</param>
    public void Apilar(MemoriaRadio memoria)
    {
        lock (_bloqueo)
        {
            _papelera.Push(memoria);
            if (_papelera.Count > 50)
            {
                MemoriaRadio[] copia = _papelera.Reverse().Skip(1).ToArray();
                _papelera.Clear();
                foreach (MemoriaRadio m in copia)
                {
                    _papelera.Push(m);
                }
            }
        }
    }

    /// <summary>Saca la ultima memoria borrada.</summary>
    /// <returns>La memoria o null si no hay nada que deshacer.</returns>
    public MemoriaRadio? Desapilar()
    {
        lock (_bloqueo)
        {
            return _papelera.Count > 0 ? _papelera.Pop() : null;
        }
    }

    /// <summary>Cuantas memorias hay en la papelera.</summary>
    public int Pendientes
    {
        get
        {
            lock (_bloqueo)
            {
                return _papelera.Count;
            }
        }
    }
}

/// <summary>
/// Casos de uso de la libreta de memorias: crear, editar, borrar con deshacer, agrupar, buscar, ordenar, importar (con politica de
/// duplicados y filas rechazadas) y exportar. No habla con la radio: solo ficheros y base de datos local.
/// </summary>
public sealed class ServicioMemorias
{
    /// <summary>Tamano maximo de un fichero importado (5 MB).</summary>
    public const int TamanoMaximoBytes = 5 * 1024 * 1024;

    private readonly IRepositorioMemorias _repositorio;
    private readonly IReadOnlyList<ILectorMemorias> _lectores;
    private readonly IReadOnlyList<IEscritorMemorias> _escritores;
    private readonly EstadoLibretaMemorias _estado;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="lectores">Lectores de formatos.</param>
    /// <param name="escritores">Escritores de formatos.</param>
    /// <param name="estado">Estado compartido (papelera y semaforo).</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    public ServicioMemorias(IRepositorioMemorias repositorio, IEnumerable<ILectorMemorias> lectores, IEnumerable<IEscritorMemorias> escritores, EstadoLibretaMemorias estado, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _lectores = (lectores ?? throw new ArgumentNullException(nameof(lectores))).ToList();
        _escritores = (escritores ?? throw new ArgumentNullException(nameof(escritores))).ToList();
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
    }

    /// <summary>Estado compartido (papelera).</summary>
    public EstadoLibretaMemorias Estado => _estado;

    /// <summary>Lista las memorias, con busqueda opcional por nombre, notas, grupo o frecuencia.</summary>
    /// <param name="grupo">Grupo o null.</param>
    /// <param name="busqueda">Texto buscado o null.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Las memorias que coinciden.</returns>
    public async Task<IReadOnlyList<MemoriaRadio>> ListarAsync(string? grupo, string? busqueda, CancellationToken ct)
    {
        IReadOnlyList<MemoriaRadio> todas = await _repositorio.ListarAsync(grupo, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(busqueda))
        {
            return todas;
        }

        return todas.Where(m => Coincide(m, busqueda.Trim())).ToList().AsReadOnly();
    }

    /// <summary>Lista los nombres de grupo con su numero de memorias.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Grupos ordenados por nombre.</returns>
    public async Task<IReadOnlyList<(string Grupo, int Cantidad)>> ListarGruposAsync(CancellationToken ct)
    {
        IReadOnlyList<MemoriaRadio> todas = await _repositorio.ListarAsync(null, ct).ConfigureAwait(false);
        return todas.GroupBy(m => m.Grupo).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Count())).ToList().AsReadOnly();
    }

    /// <summary>Crea una memoria validandola; se coloca al final de su grupo.</summary>
    /// <param name="memoria">Memoria.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El error de validacion o null si se creo.</returns>
    public async Task<ErrorMemoria?> CrearAsync(MemoriaRadio memoria, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(memoria);
        ValidadorMemoria.Normalizar(memoria);
        ErrorMemoria? error = ValidadorMemoria.Validar(memoria);
        if (error is not null)
        {
            return error;
        }

        IReadOnlyList<MemoriaRadio> delGrupo = await _repositorio.ListarAsync(memoria.Grupo, ct).ConfigureAwait(false);
        memoria.Id = Guid.NewGuid();
        memoria.Orden = delGrupo.Count == 0 ? 0 : delGrupo.Max(m => m.Orden) + 1;
        memoria.FechaCreacion = _reloj.GetUtcNow();
        await _repositorio.AgregarAsync(new[] { memoria }, ct).ConfigureAwait(false);
        return null;
    }

    /// <summary>Edita una memoria existente conservando su identificador, orden y fecha de creacion.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="cambios">Nuevos valores.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>(encontrada, error de validacion).</returns>
    public async Task<(bool Encontrada, ErrorMemoria? Error)> EditarAsync(Guid id, MemoriaRadio cambios, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cambios);
        MemoriaRadio? actual = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (actual is null)
        {
            return (false, null);
        }

        ValidadorMemoria.Normalizar(cambios);
        ErrorMemoria? error = ValidadorMemoria.Validar(cambios);
        if (error is not null)
        {
            return (true, error);
        }

        cambios.Id = actual.Id;
        cambios.FechaCreacion = actual.FechaCreacion;
        if (!string.Equals(cambios.Grupo, actual.Grupo, StringComparison.Ordinal))
        {
            IReadOnlyList<MemoriaRadio> destino = await _repositorio.ListarAsync(cambios.Grupo, ct).ConfigureAwait(false);
            cambios.Orden = destino.Count == 0 ? 0 : destino.Max(m => m.Orden) + 1;
        }
        else
        {
            cambios.Orden = actual.Orden;
        }

        await _repositorio.ActualizarAsync(cambios, ct).ConfigureAwait(false);
        return (true, null);
    }

    /// <summary>Borra una memoria y la guarda en la papelera de la sesion para poder deshacer.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si existia.</returns>
    public async Task<bool> BorrarAsync(Guid id, CancellationToken ct)
    {
        MemoriaRadio? actual = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (actual is null)
        {
            return false;
        }

        bool borrada = await _repositorio.EliminarAsync(id, ct).ConfigureAwait(false);
        if (borrada)
        {
            _estado.Apilar(actual);
        }

        return borrada;
    }

    /// <summary>Recupera la ultima memoria borrada en esta sesion.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La memoria restaurada o null si no habia nada que deshacer.</returns>
    public async Task<MemoriaRadio?> DeshacerBorradoAsync(CancellationToken ct)
    {
        MemoriaRadio? m = _estado.Desapilar();
        if (m is null)
        {
            return null;
        }

        await _repositorio.AgregarAsync(new[] { m }, ct).ConfigureAwait(false);
        return m;
    }

    /// <summary>Ordena un grupo por nombre o por frecuencia y renumera su orden.</summary>
    /// <param name="grupo">Grupo.</param>
    /// <param name="criterio"><c>nombre</c> o <c>frecuencia</c>.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>False si el criterio no existe.</returns>
    public async Task<bool> OrdenarGrupoAsync(string grupo, string criterio, CancellationToken ct)
    {
        IReadOnlyList<MemoriaRadio> lista = await _repositorio.ListarAsync(grupo, ct).ConfigureAwait(false);
        IEnumerable<MemoriaRadio> ordenadas;
        switch ((criterio ?? string.Empty).ToLowerInvariant())
        {
            case "nombre":
                ordenadas = lista.OrderBy(m => m.Nombre, StringComparer.OrdinalIgnoreCase);
                break;
            case "frecuencia":
                ordenadas = lista.OrderBy(m => m.FrecuenciaHz);
                break;
            default:
                return false;
        }

        int orden = 0;
        foreach (MemoriaRadio m in ordenadas.ToList())
        {
            MemoriaRadio copia = m.Clonar();
            copia.Orden = orden++;
            await _repositorio.ActualizarAsync(copia, ct).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Mueve una memoria a otra posicion de su grupo y renumera.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="posicion">Nueva posicion (0 es la primera).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si existia.</returns>
    public async Task<bool> MoverAsync(Guid id, int posicion, CancellationToken ct)
    {
        MemoriaRadio? m = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return false;
        }

        List<MemoriaRadio> lista = (await _repositorio.ListarAsync(m.Grupo, ct).ConfigureAwait(false)).ToList();
        int actual = lista.FindIndex(x => x.Id == id);
        lista.RemoveAt(actual);
        lista.Insert(Math.Clamp(posicion, 0, lista.Count), m);
        for (int i = 0; i < lista.Count; i++)
        {
            MemoriaRadio copia = lista[i].Clonar();
            copia.Orden = i;
            await _repositorio.ActualizarAsync(copia, ct).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Lee un fichero sin guardar nada: formato, filas validas, rechazadas, columnas ignoradas y duplicados.</summary>
    /// <param name="contenido">Texto del fichero.</param>
    /// <param name="formato">Formato o <see cref="FormatoMemorias.Auto"/>.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lectura y numero de duplicados contra la libreta actual.</returns>
    public async Task<(ResultadoLectura Lectura, int Duplicadas)> PrevisualizarAsync(string contenido, FormatoMemorias formato, CancellationToken ct)
    {
        ResultadoLectura lectura = Leer(contenido, formato);
        IReadOnlyList<MemoriaRadio> actuales = await _repositorio.ListarAsync(null, ct).ConfigureAwait(false);
        HashSet<string> claves = actuales.Select(m => m.ClaveDuplicado()).ToHashSet(StringComparer.Ordinal);
        int duplicadas = lectura.Memorias.Count(m => claves.Contains(m.ClaveDuplicado()));
        return (lectura, duplicadas);
    }

    /// <summary>Importa un fichero: las filas validas se guardan, las invalidas se informan y los duplicados siguen la politica elegida.</summary>
    /// <param name="contenido">Texto del fichero.</param>
    /// <param name="formato">Formato o <see cref="FormatoMemorias.Auto"/>.</param>
    /// <param name="grupo">Grupo de destino (null: el del fichero o <c>General</c> si el formato no tiene grupos).</param>
    /// <param name="politica">Que hacer con los duplicados.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen de la importacion.</returns>
    /// <exception cref="ImportacionEnCursoException">Ya hay otra importacion en curso.</exception>
    /// <exception cref="FicheroDemasiadoGrandeException">El fichero supera los 5 MB.</exception>
    public async Task<ResultadoImportacionMemorias> ImportarAsync(string contenido, FormatoMemorias formato, string? grupo, PoliticaDuplicados politica, CancellationToken ct)
    {
        if (!await _estado.Importacion.WaitAsync(0, ct).ConfigureAwait(false))
        {
            throw new ImportacionEnCursoException();
        }

        try
        {
            ResultadoLectura lectura = Leer(contenido, formato);
            IReadOnlyList<MemoriaRadio> actuales = await _repositorio.ListarAsync(null, ct).ConfigureAwait(false);
            Dictionary<string, MemoriaRadio> porClave = new(StringComparer.Ordinal);
            foreach (MemoriaRadio a in actuales)
            {
                porClave.TryAdd(a.ClaveDuplicado(), a);
            }

            Dictionary<string, int> siguienteOrden = actuales.GroupBy(m => m.Grupo).ToDictionary(g => g.Key, g => g.Max(m => m.Orden) + 1, StringComparer.Ordinal);
            List<MemoriaRadio> nuevas = new();
            int fusionadas = 0;
            int omitidas = 0;
            int duplicadas = 0;
            foreach (MemoriaRadio m in lectura.Memorias)
            {
                if (!string.IsNullOrWhiteSpace(grupo))
                {
                    m.Grupo = grupo.Trim();
                }

                string clave = m.ClaveDuplicado();
                if (porClave.TryGetValue(clave, out MemoriaRadio? existente))
                {
                    duplicadas++;
                    if (politica == PoliticaDuplicados.Omitir)
                    {
                        omitidas++;
                        continue;
                    }

                    if (politica == PoliticaDuplicados.Fusionar)
                    {
                        MemoriaRadio fusion = m.Clonar();
                        fusion.Id = existente.Id;
                        fusion.Grupo = existente.Grupo;
                        fusion.Orden = existente.Orden;
                        fusion.FechaCreacion = existente.FechaCreacion;
                        await _repositorio.ActualizarAsync(fusion, ct).ConfigureAwait(false);
                        fusionadas++;
                        continue;
                    }
                }

                // Id nuevo salvo que el formato propio traiga uno que no exista ya (una reimportacion no debe chocar con la clave primaria).
                if (m.Id == Guid.Empty || actuales.Any(a => a.Id == m.Id) || nuevas.Any(n => n.Id == m.Id))
                {
                    m.Id = Guid.NewGuid();
                }

                siguienteOrden.TryGetValue(m.Grupo, out int orden);
                m.Orden = orden;
                siguienteOrden[m.Grupo] = orden + 1;
                nuevas.Add(m);
                porClave.TryAdd(clave, m);
            }

            await _repositorio.AgregarAsync(nuevas, ct).ConfigureAwait(false);
            return new ResultadoImportacionMemorias(lectura.Formato, nuevas.Count, fusionadas, omitidas, lectura.Rechazadas, lectura.ColumnasIgnoradas,
                lectura.FueraDeBandas, duplicadas);
        }
        finally
        {
            _estado.Importacion.Release();
        }
    }

    /// <summary>Avisos de perdida antes de exportar en un formato (para mostrarlos antes de descargar).</summary>
    /// <param name="formato">Formato de destino.</param>
    /// <param name="grupo">Grupo o null para todos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Campos sin equivalente.</returns>
    public async Task<IReadOnlyList<AvisoExportacion>> AvisosExportacionAsync(FormatoMemorias formato, string? grupo, CancellationToken ct)
    {
        IEscritorMemorias escritor = Escritor(formato);
        IReadOnlyList<MemoriaRadio> lista = await _repositorio.ListarAsync(grupo, ct).ConfigureAwait(false);
        return escritor.AvisosDePerdida(lista);
    }

    /// <summary>Exporta las memorias en el formato elegido.</summary>
    /// <param name="formato">Formato (no puede ser Auto).</param>
    /// <param name="grupo">Grupo o null para todos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Contenido del fichero y avisos de perdida.</returns>
    public async Task<ExportacionMemorias> ExportarAsync(FormatoMemorias formato, string? grupo, CancellationToken ct)
    {
        IEscritorMemorias escritor = Escritor(formato);
        IReadOnlyList<MemoriaRadio> lista = await _repositorio.ListarAsync(grupo, ct).ConfigureAwait(false);
        return new ExportacionMemorias(escritor.Escribir(lista), escritor.Formato, lista.Count, escritor.AvisosDePerdida(lista));
    }

    private IEscritorMemorias Escritor(FormatoMemorias formato)
    {
        FormatoMemorias f = formato == FormatoMemorias.Auto ? FormatoMemorias.Propio : formato;
        IEscritorMemorias? e = _escritores.FirstOrDefault(x => x.Formato == f);
        return e ?? throw new ArgumentOutOfRangeException(nameof(formato));
    }

    private ResultadoLectura Leer(string contenido, FormatoMemorias formato)
    {
        if (string.IsNullOrWhiteSpace(contenido))
        {
            return ResultadoLectura.Ilegible("Mem_Err_FicheroVacio");
        }

        if (Encoding.UTF8.GetByteCount(contenido) > TamanoMaximoBytes)
        {
            throw new FicheroDemasiadoGrandeException();
        }

        ILectorMemorias? lector = formato == FormatoMemorias.Auto
            ? _lectores.FirstOrDefault(l => l.Reconoce(contenido))
            : _lectores.FirstOrDefault(l => l.Formato == formato);
        return lector is null ? ResultadoLectura.Ilegible("Mem_Err_CabeceraDesconocida") : lector.Leer(contenido);
    }

    private static bool Coincide(MemoriaRadio m, string texto)
    {
        if (m.Nombre.Contains(texto, StringComparison.OrdinalIgnoreCase)
            || m.Grupo.Contains(texto, StringComparison.OrdinalIgnoreCase)
            || (m.Notas?.Contains(texto, StringComparison.OrdinalIgnoreCase) ?? false)
            || m.Modo.Contains(texto, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string mhz = (m.FrecuenciaHz / 1_000_000.0).ToString("0.######", CultureInfo.InvariantCulture);
        string normal = texto.Replace(',', '.');
        return mhz.StartsWith(normal, StringComparison.Ordinal) || mhz.Contains(normal, StringComparison.Ordinal);
    }
}
