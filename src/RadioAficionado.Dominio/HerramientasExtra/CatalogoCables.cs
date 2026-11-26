using System.Globalization;
using System.Text.Json;

namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Punto de la tabla de atenuacion de un cable.</summary>
/// <param name="FrecuenciaMhz">Frecuencia en MHz.</param>
/// <param name="AtenuacionDb100m">Atenuacion adaptada en dB por 100 m.</param>
public sealed record PuntoAtenuacion(double FrecuenciaMhz, double AtenuacionDb100m);

/// <summary>Tipo de cable con su tabla de atenuacion, factor de velocidad e impedancia.</summary>
/// <param name="Id">Identificador estable (<c>RG-213</c>).</param>
/// <param name="Nombre">Nombre visible.</param>
/// <param name="ImpedanciaOhm">Impedancia caracteristica nominal.</param>
/// <param name="FactorVelocidad">Factor de velocidad (0-1).</param>
/// <param name="Puntos">Tabla de atenuacion ordenada por frecuencia.</param>
/// <param name="Fuente">Fuente anotada de los datos.</param>
/// <param name="EsPersonalizado">True si lo anadio el usuario con su fichero.</param>
public sealed record TipoCable(string Id, string Nombre, double ImpedanciaOhm, double FactorVelocidad,
    IReadOnlyList<PuntoAtenuacion> Puntos, string Fuente, bool EsPersonalizado);

/// <summary>Resultado de interpolar la atenuacion de un cable.</summary>
/// <param name="AtenuacionDb100m">Atenuacion en dB por 100 m.</param>
/// <param name="EsExtrapolacion">True si la frecuencia sale del rango de la tabla.</param>
public sealed record AtenuacionCable(double AtenuacionDb100m, bool EsExtrapolacion);

/// <summary>
/// Catalogo de cables con valores de catalogo aproximados (dB por 100 pies del Handbook, convertidos a dB por 100 m). Los datos son
/// orientativos y editables: <see cref="ConPersonalizados"/> fusiona un JSON del usuario. La interpolacion es log-log y fuera del
/// rango se extrapola con la ley de raiz de la frecuencia, marcando el resultado como estimacion.
/// </summary>
public sealed class CatalogoCables
{
    private const string FuenteHandbook = "Valores de catalogo aproximados (tablas tipo ARRL Handbook, dB/100 ft convertidos a dB/100 m); sin verificar contra la hoja del fabricante";

    private readonly Dictionary<string, TipoCable> _cables;

    private CatalogoCables(Dictionary<string, TipoCable> cables)
    {
        _cables = cables;
    }

    /// <summary>Todos los cables del catalogo.</summary>
    public IReadOnlyCollection<TipoCable> Cables => _cables.Values;

    /// <summary>Catalogo incluido de serie.</summary>
    public static CatalogoCables PorDefecto { get; } = new(Incluidos());

    /// <summary>Busca un cable por su identificador (sin distinguir mayusculas).</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>El cable o null.</returns>
    public TipoCable? Buscar(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return _cables.TryGetValue(id.Trim(), out TipoCable? cable) ? cable : null;
    }

    /// <summary>
    /// Devuelve un catalogo nuevo con los cables del JSON del usuario anadidos (o sustituyendo a los de serie con el mismo id).
    /// Un JSON ilegible se ignora por completo y se devuelve este mismo catalogo; un cable invalido se descarta y se informa.
    /// </summary>
    /// <param name="json">Matriz JSON: <c>[{"id","nombre","impedanciaOhm","factorVelocidad","fuente","puntos":[{"mhz","dbPor100m"}]}]</c>.</param>
    /// <param name="errores">Codigos de los motivos por los que se descartaron cables.</param>
    /// <returns>El catalogo fusionado.</returns>
    public CatalogoCables ConPersonalizados(string json, out IReadOnlyList<string> errores)
    {
        List<string> lista = new();
        errores = lista;
        if (string.IsNullOrWhiteSpace(json))
        {
            return this;
        }

        Dictionary<string, TipoCable> copia = new(_cables, StringComparer.OrdinalIgnoreCase);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                lista.Add("Calc_Err_CablesFormato");
                return this;
            }

            foreach (JsonElement e in doc.RootElement.EnumerateArray())
            {
                TipoCable? cable = LeerCable(e);
                if (cable is null)
                {
                    lista.Add("Calc_Err_CableInvalido");
                    continue;
                }

                copia[cable.Id] = cable;
            }
        }
        catch (JsonException)
        {
            lista.Add("Calc_Err_CablesFormato");
            return this;
        }

        return new CatalogoCables(copia);
    }

    /// <summary>Interpola la atenuacion de un cable a una frecuencia.</summary>
    /// <param name="cable">Cable.</param>
    /// <param name="frecuenciaMhz">Frecuencia en MHz (mayor que 0).</param>
    /// <returns>Atenuacion en dB por 100 m y si es extrapolacion.</returns>
    public static AtenuacionCable Interpolar(TipoCable cable, double frecuenciaMhz)
    {
        ArgumentNullException.ThrowIfNull(cable);
        if (!ConstantesCalculo.EsPositivo(frecuenciaMhz))
        {
            throw new ArgumentOutOfRangeException(nameof(frecuenciaMhz));
        }

        IReadOnlyList<PuntoAtenuacion> p = cable.Puntos;
        PuntoAtenuacion primero = p[0];
        PuntoAtenuacion ultimo = p[p.Count - 1];
        if (frecuenciaMhz < primero.FrecuenciaMhz)
        {
            return new AtenuacionCable(primero.AtenuacionDb100m * Math.Sqrt(frecuenciaMhz / primero.FrecuenciaMhz), true);
        }

        if (frecuenciaMhz > ultimo.FrecuenciaMhz)
        {
            return new AtenuacionCable(ultimo.AtenuacionDb100m * Math.Sqrt(frecuenciaMhz / ultimo.FrecuenciaMhz), true);
        }

        for (int i = 0; i < p.Count - 1; i++)
        {
            PuntoAtenuacion a = p[i];
            PuntoAtenuacion b = p[i + 1];
            if (frecuenciaMhz >= a.FrecuenciaMhz && frecuenciaMhz <= b.FrecuenciaMhz)
            {
                double t = (Math.Log(frecuenciaMhz) - Math.Log(a.FrecuenciaMhz)) / (Math.Log(b.FrecuenciaMhz) - Math.Log(a.FrecuenciaMhz));
                double l = Math.Log(a.AtenuacionDb100m) + (t * (Math.Log(b.AtenuacionDb100m) - Math.Log(a.AtenuacionDb100m)));
                return new AtenuacionCable(Math.Exp(l), false);
            }
        }

        return new AtenuacionCable(ultimo.AtenuacionDb100m, false);
    }

    /// <summary>Lee un numero con coma o punto decimal usando cultura invariante.</summary>
    /// <param name="texto">Texto.</param>
    /// <param name="valor">Valor leido.</param>
    /// <returns>True si se pudo leer.</returns>
    public static bool TryLeerNumero(string texto, out double valor)
    {
        valor = 0;
        return !string.IsNullOrWhiteSpace(texto)
            && double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
    }

    private static TipoCable? LeerCable(JsonElement e)
    {
        try
        {
            string id = e.GetProperty("id").GetString() ?? string.Empty;
            string nombre = e.TryGetProperty("nombre", out JsonElement n) ? n.GetString() ?? id : id;
            double z = e.GetProperty("impedanciaOhm").GetDouble();
            double vf = e.GetProperty("factorVelocidad").GetDouble();
            string fuente = e.TryGetProperty("fuente", out JsonElement f) ? f.GetString() ?? string.Empty : string.Empty;
            List<PuntoAtenuacion> puntos = new();
            foreach (JsonElement pe in e.GetProperty("puntos").EnumerateArray())
            {
                puntos.Add(new PuntoAtenuacion(pe.GetProperty("mhz").GetDouble(), pe.GetProperty("dbPor100m").GetDouble()));
            }

            puntos.Sort((x, y) => x.FrecuenciaMhz.CompareTo(y.FrecuenciaMhz));
            bool valido = !string.IsNullOrWhiteSpace(id) && z > 0 && vf > 0 && vf <= 1 && puntos.Count >= 2
                && puntos.TrueForAll(x => ConstantesCalculo.EsPositivo(x.FrecuenciaMhz) && ConstantesCalculo.EsPositivo(x.AtenuacionDb100m));
            return valido ? new TipoCable(id.Trim(), nombre, z, vf, puntos, fuente, true) : null;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static Dictionary<string, TipoCable> Incluidos()
    {
        Dictionary<string, TipoCable> d = new(StringComparer.OrdinalIgnoreCase);
        Anadir(d, "RG-58", "RG-58", 50, 0.66, new[] { (1.0, 0.4), (10.0, 1.4), (50.0, 3.3), (100.0, 4.9), (200.0, 7.3), (400.0, 11.2), (700.0, 16.9), (1000.0, 21.5) });
        Anadir(d, "RG-8X", "RG-8X", 50, 0.78, new[] { (1.0, 0.5), (10.0, 1.0), (50.0, 2.5), (100.0, 3.7), (200.0, 5.4), (400.0, 8.0), (700.0, 11.1), (1000.0, 14.0) });
        Anadir(d, "RG-213", "RG-213 / RG-8", 50, 0.66, new[] { (1.0, 0.2), (10.0, 0.6), (50.0, 1.3), (100.0, 1.9), (200.0, 2.8), (400.0, 4.5), (700.0, 6.5), (1000.0, 8.5) });
        Anadir(d, "LMR-400", "LMR-400", 50, 0.85, new[] { (1.0, 0.1), (10.0, 0.38), (50.0, 0.9), (150.0, 1.5), (450.0, 2.7), (900.0, 3.9) });
        Anadir(d, "ESCALERA-450", "Linea abierta de 450 ohm", 450, 0.91, new[] { (1.0, 0.03), (10.0, 0.1), (30.0, 0.2), (100.0, 0.4), (150.0, 0.5) });
        return d;
    }

    private static void Anadir(Dictionary<string, TipoCable> d, string id, string nombre, double z, double vf, (double Mhz, double Db100Pies)[] filas)
    {
        List<PuntoAtenuacion> puntos = new();
        foreach ((double mhz, double db) in filas)
        {
            puntos.Add(new PuntoAtenuacion(mhz, db / ConstantesCalculo.MetrosPorPie));
        }

        d[id] = new TipoCable(id, nombre, z, vf, puntos, FuenteHandbook, false);
    }
}
