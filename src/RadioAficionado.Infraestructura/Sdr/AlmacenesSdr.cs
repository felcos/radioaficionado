using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>Opciones JSON compartidas por los almacenes del SDR (enumeraciones como texto).</summary>
internal static class JsonSdr
{
    /// <summary>Opciones JSON compartidas por los almacenes SDR (camelCase, indentado, enumeraciones como texto).</summary>
    public static readonly JsonSerializerOptions Opciones = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
}

/// <summary>
/// Memorias de frecuencias del SDR en un JSON local (<c>memorias-sdr.json</c>) con importacion y exportacion en JSON y en CSV
/// (<c>nombre;frecuencia_hz;modo;ancho_hz;grupo;notas</c>) para llevarlas a otros programas.
/// </summary>
public sealed class AlmacenMemoriasSdr
{
    private readonly string _ruta;
    private readonly object _bloqueo = new();
    private List<MemoriaSdr> _memorias = new();

    /// <summary>Crea el almacen y carga el archivo si existe.</summary>
    /// <param name="ruta">Ruta del JSON.</param>
    public AlmacenMemoriasSdr(string ruta)
    {
        _ruta = ruta;
        if (File.Exists(ruta))
        {
            try
            {
                _memorias = JsonSerializer.Deserialize<List<MemoriaSdr>>(File.ReadAllText(ruta), JsonSdr.Opciones) ?? new List<MemoriaSdr>();
            }
            catch (JsonException)
            {
                _memorias = new List<MemoriaSdr>();
            }
        }
    }

    /// <summary>Memorias actuales.</summary>
    /// <returns>Lista ordenada por frecuencia.</returns>
    public IReadOnlyList<MemoriaSdr> Listar()
    {
        lock (_bloqueo)
        {
            return _memorias.OrderBy(m => m.FrecuenciaHz).ToList();
        }
    }

    /// <summary>Guarda (o reemplaza por nombre) una memoria.</summary>
    /// <param name="memoria">Memoria.</param>
    public void Guardar(MemoriaSdr memoria)
    {
        ArgumentNullException.ThrowIfNull(memoria);
        if (string.IsNullOrWhiteSpace(memoria.Nombre) || memoria.FrecuenciaHz <= 0)
        {
            throw new ArgumentException("La memoria necesita nombre y frecuencia mayor que 0.", nameof(memoria));
        }

        lock (_bloqueo)
        {
            _memorias.RemoveAll(m => string.Equals(m.Nombre, memoria.Nombre, StringComparison.OrdinalIgnoreCase));
            _memorias.Add(memoria);
            Persistir();
        }
    }

    /// <summary>Elimina una memoria por nombre.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>True si existia.</returns>
    public bool Eliminar(string nombre)
    {
        lock (_bloqueo)
        {
            bool quitada = _memorias.RemoveAll(m => string.Equals(m.Nombre, nombre, StringComparison.OrdinalIgnoreCase)) > 0;
            if (quitada)
            {
                Persistir();
            }

            return quitada;
        }
    }

    /// <summary>Exporta las memorias a JSON.</summary>
    /// <returns>Texto JSON.</returns>
    public string ExportarJson() => JsonSerializer.Serialize(Listar(), JsonSdr.Opciones);

    /// <summary>Exporta las memorias a CSV con punto y coma.</summary>
    /// <returns>Texto CSV con cabecera.</returns>
    public string ExportarCsv()
    {
        StringBuilder sb = new();
        sb.AppendLine("nombre;frecuencia_hz;modo;ancho_hz;grupo;notas");
        foreach (MemoriaSdr m in Listar())
        {
            sb.Append(Escapar(m.Nombre)).Append(';')
                .Append(m.FrecuenciaHz.ToString("0.###", CultureInfo.InvariantCulture)).Append(';')
                .Append(m.Modo).Append(';')
                .Append(m.AnchoFiltroHz.ToString("0.###", CultureInfo.InvariantCulture)).Append(';')
                .Append(Escapar(m.Grupo)).Append(';')
                .AppendLine(Escapar(m.Notas));
        }

        return sb.ToString();
    }

    /// <summary>Importa memorias desde JSON o CSV (se detecta por el primer caracter). Las lineas invalidas se cuentan y se saltan.</summary>
    /// <param name="texto">Contenido.</param>
    /// <param name="reemplazar">True para sustituir todo; false para anadir o actualizar por nombre.</param>
    /// <returns>Memorias importadas y lineas rechazadas.</returns>
    public (int Importadas, int Rechazadas) Importar(string texto, bool reemplazar = false)
    {
        ArgumentNullException.ThrowIfNull(texto);
        List<MemoriaSdr> nuevas = new();
        int rechazadas = 0;
        string recorte = texto.TrimStart();
        if (recorte.StartsWith('[') || recorte.StartsWith('{'))
        {
            try
            {
                nuevas = JsonSerializer.Deserialize<List<MemoriaSdr>>(recorte, JsonSdr.Opciones) ?? new List<MemoriaSdr>();
            }
            catch (JsonException)
            {
                return (0, 1);
            }
        }
        else
        {
            foreach (string linea in texto.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')))
            {
                if (linea.StartsWith("nombre;", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(linea))
                {
                    continue;
                }

                string[] c = linea.Split(';');
                if (c.Length < 3
                    || !double.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double f) || f <= 0
                    || !Enum.TryParse(c[2], true, out ModoDemodulacion modo) || !Enum.IsDefined(modo))
                {
                    rechazadas++;
                    continue;
                }

                double ancho = c.Length > 3 && double.TryParse(c[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double a) ? a : 0;
                nuevas.Add(new MemoriaSdr(Desescapar(c[0]), f, modo, ancho, c.Length > 4 ? NuloSiVacio(Desescapar(c[4])) : null, c.Length > 5 ? NuloSiVacio(Desescapar(c[5])) : null));
            }
        }

        nuevas = nuevas.Where(m => !string.IsNullOrWhiteSpace(m.Nombre) && m.FrecuenciaHz > 0).ToList();
        lock (_bloqueo)
        {
            if (reemplazar)
            {
                _memorias.Clear();
            }

            foreach (MemoriaSdr m in nuevas)
            {
                _memorias.RemoveAll(x => string.Equals(x.Nombre, m.Nombre, StringComparison.OrdinalIgnoreCase));
                _memorias.Add(m);
            }

            Persistir();
        }

        return (nuevas.Count, rechazadas);
    }

    private void Persistir()
    {
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        string temporal = _ruta + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(_memorias, JsonSdr.Opciones), new UTF8Encoding(false));
        File.Move(temporal, _ruta, true);
    }

    private static string Escapar(string? s) => (s ?? string.Empty).Replace(";", ",", StringComparison.Ordinal).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    private static string Desescapar(string s) => s.Trim();

    private static string? NuloSiVacio(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
}

/// <summary>Perfiles de SDR (fuente, correcciones y receptores virtuales) en <c>sdr-perfiles.json</c>.</summary>
public sealed class RepositorioPerfilesSdr
{
    private readonly string _ruta;
    private readonly object _bloqueo = new();
    private Dictionary<string, PerfilSdr> _perfiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Crea el repositorio y carga el archivo si existe.</summary>
    /// <param name="ruta">Ruta del JSON.</param>
    public RepositorioPerfilesSdr(string ruta)
    {
        _ruta = ruta;
        if (File.Exists(ruta))
        {
            try
            {
                List<PerfilSdr>? lista = JsonSerializer.Deserialize<List<PerfilSdr>>(File.ReadAllText(ruta), JsonSdr.Opciones);
                _perfiles = (lista ?? new List<PerfilSdr>()).ToDictionary(p => p.Nombre, StringComparer.OrdinalIgnoreCase);
            }
            catch (JsonException)
            {
                _perfiles = new Dictionary<string, PerfilSdr>(StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>Perfiles guardados.</summary>
    /// <returns>Lista ordenada por nombre.</returns>
    public IReadOnlyList<PerfilSdr> Listar()
    {
        lock (_bloqueo)
        {
            return _perfiles.Values.OrderBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// <summary>Busca un perfil por nombre.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Perfil o null.</returns>
    public PerfilSdr? Obtener(string nombre)
    {
        lock (_bloqueo)
        {
            return _perfiles.GetValueOrDefault(nombre);
        }
    }

    /// <summary>Guarda o reemplaza un perfil.</summary>
    /// <param name="perfil">Perfil.</param>
    public void Guardar(PerfilSdr perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        if (string.IsNullOrWhiteSpace(perfil.Nombre))
        {
            throw new ArgumentException("El perfil necesita nombre.", nameof(perfil));
        }

        lock (_bloqueo)
        {
            _perfiles[perfil.Nombre] = perfil;
            Persistir();
        }
    }

    /// <summary>Elimina un perfil.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>True si existia.</returns>
    public bool Eliminar(string nombre)
    {
        lock (_bloqueo)
        {
            bool quitado = _perfiles.Remove(nombre);
            if (quitado)
            {
                Persistir();
            }

            return quitado;
        }
    }

    private void Persistir()
    {
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        string temporal = _ruta + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(_perfiles.Values.ToList(), JsonSdr.Opciones), new UTF8Encoding(false));
        File.Move(temporal, _ruta, true);
    }
}

/// <summary>
/// Decorador de una fuente IQ que aplica la correccion de desvio (ppm) y el desplazamiento de conversores: el centro que se informa
/// es la frecuencia REAL y los cambios de frecuencia se traducen a la que hay que pedir al hardware.
/// </summary>
public sealed class FuenteIqConCorreccion : IFuenteIq
{
    private readonly IFuenteIq _interna;
    private CorreccionFrecuenciaSdr _correccion;

    /// <inheritdoc />
    public string Nombre => _interna.Nombre;

    /// <inheritdoc />
    public EstadoFuenteIq Estado => _interna.Estado;

    /// <inheritdoc />
    public string? UltimoMotivo => _interna.UltimoMotivo;

    /// <inheritdoc />
    public double TasaHz => _interna.TasaHz;

    /// <inheritdoc />
    public double FrecuenciaCentralHz => _correccion.ARealDesdeHardware(_interna.FrecuenciaCentralHz);

    /// <inheritdoc />
    public bool AdmiteCambiarFrecuencia => _interna.AdmiteCambiarFrecuencia;

    /// <summary>Fuente real que se esta corrigiendo.</summary>
    public IFuenteIq Interna => _interna;

    /// <summary>Correccion aplicada.</summary>
    public CorreccionFrecuenciaSdr Correccion
    {
        get => _correccion;
        set => _correccion = value ?? new CorreccionFrecuenciaSdr();
    }

    /// <inheritdoc />
    public event Action<BloqueIq>? BloqueRecibido;

    /// <inheritdoc />
    public event Action<CambioEstadoFuenteIq>? EstadoCambiado;

    /// <summary>Crea el decorador.</summary>
    /// <param name="interna">Fuente real.</param>
    /// <param name="correccion">Correccion inicial.</param>
    public FuenteIqConCorreccion(IFuenteIq interna, CorreccionFrecuenciaSdr? correccion = null)
    {
        _interna = interna ?? throw new ArgumentNullException(nameof(interna));
        _correccion = correccion ?? new CorreccionFrecuenciaSdr();
        _interna.BloqueRecibido += b => BloqueRecibido?.Invoke(b with { FrecuenciaCentralHz = _correccion.ARealDesdeHardware(b.FrecuenciaCentralHz) });
        _interna.EstadoCambiado += c => EstadoCambiado?.Invoke(c);
    }

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct = default) => _interna.IniciarAsync(ct);

    /// <inheritdoc />
    public Task DetenerAsync(CancellationToken ct = default) => _interna.DetenerAsync(ct);

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default)
        => _interna.CambiarFrecuenciaAsync(_correccion.AHardwareDesdeReal(frecuenciaHz), ct);

    /// <inheritdoc />
    public Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default) => _interna.CambiarGananciaAsync(gananciaDb, ct);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _interna.DisposeAsync();
}
