using System.Globalization;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Registro de idiomas: unica fuente de la que salen el selector, las culturas soportadas de la localizacion
/// y la restriccion de la ruta con prefijo de cultura. Anadir un idioma es anadir una linea al registro y su
/// fichero de textos.
/// </summary>
public sealed class RegistroIdiomas
{
    private readonly IReadOnlyList<DefinicionIdioma> _todos;

    /// <summary>
    /// Crea un registro. El idioma por defecto debe existir en la lista.
    /// </summary>
    /// <param name="idiomas">Idiomas registrados (sin repetidos).</param>
    /// <param name="codigoPorDefecto">Codigo del idioma por defecto y de respaldo.</param>
    public RegistroIdiomas(IEnumerable<DefinicionIdioma> idiomas, string codigoPorDefecto)
    {
        ArgumentNullException.ThrowIfNull(idiomas);
        if (string.IsNullOrWhiteSpace(codigoPorDefecto))
        {
            throw new ArgumentException("El idioma por defecto es obligatorio.", nameof(codigoPorDefecto));
        }

        List<DefinicionIdioma> lista = idiomas
            .Select(i => i with { Codigo = i.Codigo.Trim().ToLowerInvariant() })
            .ToList();

        if (lista.Select(i => i.Codigo).Distinct(StringComparer.Ordinal).Count() != lista.Count)
        {
            throw new ArgumentException("Hay idiomas repetidos en el registro.", nameof(idiomas));
        }

        string defecto = codigoPorDefecto.Trim().ToLowerInvariant();
        if (lista.All(i => i.Codigo != defecto))
        {
            throw new ArgumentException("El idioma por defecto no esta registrado.", nameof(codigoPorDefecto));
        }

        _todos = lista;
        CodigoPorDefecto = defecto;
    }

    /// <summary>Codigo del idioma por defecto y de respaldo (espanol).</summary>
    public string CodigoPorDefecto { get; }

    /// <summary>Todos los idiomas registrados, visibles o no.</summary>
    public IReadOnlyList<DefinicionIdioma> Todos => _todos;

    /// <summary>Idiomas que aparecen en el selector.</summary>
    public IReadOnlyList<DefinicionIdioma> Visibles => _todos.Where(i => i.Visible).ToList();

    /// <summary>Codigos de todos los idiomas registrados (culturas soportadas de la localizacion).</summary>
    public IReadOnlyList<string> Codigos => _todos.Select(i => i.Codigo).ToList();

    /// <summary>Culturas soportadas, para <c>RequestLocalizationOptions</c>.</summary>
    public IReadOnlyList<CultureInfo> Culturas => _todos.Select(i => CultureInfo.GetCultureInfo(i.Codigo)).ToList();

    /// <summary>
    /// Restriccion de ruta con prefijo de cultura derivada del registro, por ejemplo <c>^(es|en|pt)$</c>.
    /// </summary>
    public string ExpresionRutaCultura => "^(" + string.Join("|", _todos.Select(i => i.Codigo)) + ")$";

    /// <summary>
    /// Indica si el codigo (o su idioma base, por ejemplo <c>en-GB</c>) esta registrado.
    /// </summary>
    /// <param name="codigo">Codigo de cultura.</param>
    /// <returns>true si esta registrado.</returns>
    public bool Soporta(string? codigo)
    {
        return Buscar(codigo) is not null;
    }

    /// <summary>
    /// Obtiene la definicion de un idioma registrado.
    /// </summary>
    /// <param name="codigo">Codigo de cultura (admite regiones: <c>pt-BR</c> devuelve <c>pt</c>).</param>
    /// <returns>La definicion o null.</returns>
    public DefinicionIdioma? Buscar(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        string normalizado = codigo.Trim().ToLowerInvariant();
        int separador = normalizado.IndexOfAny(new[] { '-', '_' });
        string baseIdioma = separador > 0 ? normalizado[..separador] : normalizado;
        return _todos.FirstOrDefault(i => i.Codigo == baseIdioma);
    }

    /// <summary>
    /// Resuelve un codigo pedido: devuelve el idioma registrado o el idioma por defecto (nunca falla).
    /// </summary>
    /// <param name="codigo">Codigo pedido (cookie, parametro o perfil).</param>
    /// <returns>Codigo registrado.</returns>
    public string Resolver(string? codigo)
    {
        return Buscar(codigo)?.Codigo ?? CodigoPorDefecto;
    }

    /// <summary>
    /// Elige el mejor idioma de una cabecera <c>Accept-Language</c> entre los idiomas VISIBLES.
    /// Si ninguno coincide, devuelve el idioma por defecto.
    /// </summary>
    /// <param name="cabecera">Valor de la cabecera (por ejemplo <c>fr;q=0.9, en-GB;q=0.8</c>).</param>
    /// <returns>Codigo del idioma elegido.</returns>
    public string ElegirDeCabecera(string? cabecera)
    {
        if (string.IsNullOrWhiteSpace(cabecera))
        {
            return CodigoPorDefecto;
        }

        List<(string Codigo, double Peso, int Orden)> pedidos = new();
        int orden = 0;
        foreach (string parte in cabecera.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] trozos = parte.Split(';', StringSplitOptions.TrimEntries);
            double peso = 1.0;
            for (int i = 1; i < trozos.Length; i++)
            {
                if (trozos[i].StartsWith("q=", StringComparison.OrdinalIgnoreCase) &&
                    double.TryParse(trozos[i][2..], NumberStyles.Float, CultureInfo.InvariantCulture, out double q))
                {
                    peso = q;
                }
            }

            pedidos.Add((trozos[0], peso, orden++));
        }

        foreach ((string codigo, double peso, int _) in pedidos.OrderByDescending(p => p.Peso).ThenBy(p => p.Orden))
        {
            if (peso <= 0)
            {
                continue;
            }

            DefinicionIdioma? definicion = Buscar(codigo);
            if (definicion is { Visible: true })
            {
                return definicion.Codigo;
            }
        }

        return CodigoPorDefecto;
    }

    /// <summary>
    /// Cadena de respaldo para un idioma: el idioma pedido y, despues, el idioma por defecto.
    /// </summary>
    /// <param name="codigo">Idioma pedido.</param>
    /// <returns>Lista ordenada de codigos sin repetidos.</returns>
    public IReadOnlyList<string> CadenaRespaldo(string? codigo)
    {
        string resuelto = Resolver(codigo);
        return resuelto == CodigoPorDefecto
            ? new[] { CodigoPorDefecto }
            : new[] { resuelto, CodigoPorDefecto };
    }
}
