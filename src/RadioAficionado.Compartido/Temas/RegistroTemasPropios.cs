namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Registro en memoria de los temas propios importados por el usuario. Los temas propios nunca sustituyen a los del
/// catalogo base (<see cref="CatalogoTemas.Todos"/>): el catalogo los consulta solo cuando el identificador no es de un tema base.
/// Es seguro entre hilos; <see cref="Version"/> cambia con cada alta o baja (para ETag y cache).
/// </summary>
public static class RegistroTemasPropios
{
    /// <summary>Prefijo obligatorio del identificador de un tema propio.</summary>
    public const string Prefijo = "propio-";

    /// <summary>Numero maximo de temas propios simultaneos.</summary>
    public const int MaximoTemas = 12;

    private static readonly object _cerrojo = new();
    private static Dictionary<string, DefinicionTema> _temas = new(StringComparer.OrdinalIgnoreCase);
    private static int _version;

    /// <summary>Contador que cambia con cada modificacion del registro.</summary>
    public static int Version => Volatile.Read(ref _version);

    /// <summary>Temas propios registrados, por orden de identificador.</summary>
    public static IReadOnlyList<DefinicionTema> Todos
    {
        get
        {
            lock (_cerrojo)
            {
                return _temas.Values.OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            }
        }
    }

    /// <summary>
    /// Busca un tema propio por identificador.
    /// </summary>
    /// <param name="id">Identificador (con prefijo).</param>
    /// <returns>El tema o null.</returns>
    public static DefinicionTema? Buscar(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || !id.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        lock (_cerrojo)
        {
            return _temas.TryGetValue(id.Trim(), out DefinicionTema? tema) ? tema : null;
        }
    }

    /// <summary>
    /// Registra o sustituye un tema propio. El tema debe llevar el prefijo y estar marcado como propio.
    /// </summary>
    /// <param name="tema">Tema ya validado (ver <see cref="ArchivoTemaPropio"/>).</param>
    /// <returns>false si el registro esta lleno o el tema no es un tema propio valido.</returns>
    public static bool Registrar(DefinicionTema tema)
    {
        ArgumentNullException.ThrowIfNull(tema);
        if (!tema.Propio || !tema.Id.StartsWith(Prefijo, StringComparison.Ordinal))
        {
            return false;
        }

        lock (_cerrojo)
        {
            if (!_temas.ContainsKey(tema.Id) && _temas.Count >= MaximoTemas)
            {
                return false;
            }

            Dictionary<string, DefinicionTema> copia = new(_temas, StringComparer.OrdinalIgnoreCase) { [tema.Id] = tema };
            _temas = copia;
            Interlocked.Increment(ref _version);
            return true;
        }
    }

    /// <summary>
    /// Quita un tema propio del registro.
    /// </summary>
    /// <param name="id">Identificador.</param>
    /// <returns>true si existia.</returns>
    public static bool Quitar(string id)
    {
        lock (_cerrojo)
        {
            if (!_temas.ContainsKey(id))
            {
                return false;
            }

            Dictionary<string, DefinicionTema> copia = new(_temas, StringComparer.OrdinalIgnoreCase);
            copia.Remove(id);
            _temas = copia;
            Interlocked.Increment(ref _version);
            return true;
        }
    }

    /// <summary>Vacia el registro (para pruebas y para recargar desde disco).</summary>
    public static void Vaciar()
    {
        lock (_cerrojo)
        {
            _temas = new Dictionary<string, DefinicionTema>(StringComparer.OrdinalIgnoreCase);
            Interlocked.Increment(ref _version);
        }
    }
}
