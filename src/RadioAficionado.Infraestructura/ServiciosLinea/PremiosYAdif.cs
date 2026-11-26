using System.Reflection;
using System.Text.Json;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Infraestructura.Adif;

namespace RadioAficionado.Infraestructura.ServiciosLinea;

/// <summary>
/// Motor de premios que recarga las definiciones cuando cambia el fichero local (reglas como datos: se actualizan sin cambiar el programa).
/// Si no hay fichero local usa el recurso incrustado. Todas las definiciones de fabrica estan marcadas como no verificadas.
/// </summary>
public sealed class MotorPremiosRecargable : IMotorPremios
{
    private const string NombreRecurso = "RadioAficionado.Infraestructura.ServiciosLinea.premios.json";
    private readonly string _rutaLocal;
    private readonly CatalogoIota _catalogoIota;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private MotorPremios? _motor;
    private DateTime _marca = DateTime.MinValue;
    private DateTime _marcaIota = DateTime.MinValue;

    /// <summary>Crea el motor.</summary>
    /// <param name="rutaLocal">Ruta del fichero local de definiciones (opcional en disco).</param>
    /// <param name="catalogoIota">Catalogo de islas.</param>
    /// <param name="reloj">Reloj.</param>
    public MotorPremiosRecargable(string rutaLocal, CatalogoIota catalogoIota, TimeProvider reloj)
    {
        _rutaLocal = rutaLocal ?? throw new ArgumentNullException(nameof(rutaLocal));
        _catalogoIota = catalogoIota ?? throw new ArgumentNullException(nameof(catalogoIota));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <inheritdoc />
    public IReadOnlyList<DefinicionPremio> Definiciones => Actual().Definiciones;

    /// <summary>Lee las definiciones de fabrica incrustadas.</summary>
    /// <returns>Definiciones.</returns>
    public static IReadOnlyList<DefinicionPremio> LeerIncrustadas()
    {
        using Stream? s = Assembly.GetExecutingAssembly().GetManifestResourceStream(NombreRecurso);
        if (s is null)
        {
            return [];
        }

        using StreamReader r = new(s);
        return CargadorDefinicionesPremio.Parsear(r.ReadToEnd());
    }

    /// <inheritdoc />
    public IReadOnlyList<ProgresoPremio> Calcular(IReadOnlyList<ContactoPremio> contactos, IReadOnlySet<Guid> confirmados, int? anio = null) => Actual().Calcular(contactos, confirmados, anio);

    /// <inheritdoc />
    public ProgresoPremio? Calcular(string id, IReadOnlyList<ContactoPremio> contactos, IReadOnlySet<Guid> confirmados, int? anio = null) => Actual().Calcular(id, contactos, confirmados, anio);

    private MotorPremios Actual()
    {
        DateTime marca = File.Exists(_rutaLocal) ? File.GetLastWriteTimeUtc(_rutaLocal) : DateTime.MinValue;
        DateTime marcaIota = _catalogoIota.MarcaDeActualizacion();
        lock (_bloqueo)
        {
            if (_motor is null || marca != _marca || marcaIota != _marcaIota)
            {
                IReadOnlyList<DefinicionPremio> defs = marca != DateTime.MinValue ? CargadorDefinicionesPremio.Parsear(File.ReadAllText(_rutaLocal)) : [];
                if (defs.Count == 0)
                {
                    defs = LeerIncrustadas();
                }

                _motor = new MotorPremios(defs, _reloj, _catalogoIota.Referencias());
                _marca = marca;
                _marcaIota = marcaIota;
            }

            return _motor;
        }
    }
}

/// <summary>
/// Catalogo de islas IOTA desde un fichero local actualizable (<c>iota.json</c>, objeto referencia a nombre). No se incluye ninguna lista de fabrica:
/// la disponibilidad y licencia de los datos oficiales son desconocidas (ver PENDIENTES.md). Sin catalogo no hay total ni faltantes.
/// </summary>
public sealed class CatalogoIota
{
    private readonly string _ruta;
    private readonly object _bloqueo = new();
    private DateTime _marca = DateTime.MinValue;
    private Dictionary<string, string> _islas = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Crea el catalogo.</summary>
    /// <param name="ruta">Ruta del fichero iota.json.</param>
    public CatalogoIota(string ruta)
    {
        _ruta = ruta ?? throw new ArgumentNullException(nameof(ruta));
    }

    /// <summary>Marca de modificacion del fichero (para recargar los premios).</summary>
    /// <returns>Fecha de modificacion o minima si no existe.</returns>
    public DateTime MarcaDeActualizacion() => File.Exists(_ruta) ? File.GetLastWriteTimeUtc(_ruta) : DateTime.MinValue;

    /// <summary>Referencias conocidas.</summary>
    /// <returns>Referencias validas en mayusculas.</returns>
    public IReadOnlyCollection<string> Referencias()
    {
        Recargar();
        lock (_bloqueo)
        {
            return _islas.Keys.Select(k => k.ToUpperInvariant()).ToList();
        }
    }

    /// <summary>Nombre de una isla si se conoce.</summary>
    /// <param name="referencia">Referencia IOTA.</param>
    /// <returns>Nombre o nulo.</returns>
    public string? Nombre(string referencia)
    {
        Recargar();
        lock (_bloqueo)
        {
            return _islas.TryGetValue(referencia, out string? n) ? n : null;
        }
    }

    private void Recargar()
    {
        DateTime marca = MarcaDeActualizacion();
        lock (_bloqueo)
        {
            if (marca == _marca)
            {
                return;
            }

            _marca = marca;
            _islas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (marca == DateTime.MinValue)
            {
                return;
            }

            try
            {
                Dictionary<string, string>? d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_ruta));
                foreach ((string k, string v) in d ?? [])
                {
                    if (ValidadorReferenciasPremio.Validar(TipoReferenciaPremio.Iota, k).Valida)
                    {
                        _islas[k.Trim().ToUpperInvariant()] = v;
                    }
                }
            }
            catch (JsonException)
            {
                // fichero ilegible: sin catalogo
            }
        }
    }
}

/// <summary>Resultado de importar referencias de premio desde ADIF.</summary>
/// <param name="Guardadas">Referencias guardadas.</param>
/// <param name="Rechazadas">Referencias que no cumplen el formato (con motivo).</param>
/// <param name="SinContacto">Registros ADIF sin contacto coincidente.</param>
public sealed record ResultadoImportacionReferencias(int Guardadas, IReadOnlyList<(string Campo, string Valor, string Motivo)> Rechazadas, int SinContacto);

/// <summary>Lectura y escritura de las referencias de premio en ADIF (IOTA, CQZ, POTA_REF y SOTA_REF).</summary>
public static class AdifReferenciasPremio
{
    /// <summary>Campo ADIF de cada tipo.</summary>
    /// <param name="tipo">Tipo.</param>
    /// <returns>Nombre del campo.</returns>
    public static string Campo(TipoReferenciaPremio tipo) => tipo switch
    {
        TipoReferenciaPremio.Iota => "IOTA",
        TipoReferenciaPremio.ZonaCq => "CQZ",
        TipoReferenciaPremio.Pota => "POTA_REF",
        TipoReferenciaPremio.Sota => "SOTA_REF",
        _ => string.Empty
    };

    /// <summary>Extrae las referencias de un registro (POTA_REF puede traer una lista separada por comas: se toma la primera valida).</summary>
    /// <param name="registro">Registro ADIF.</param>
    /// <returns>Validas y rechazadas con su motivo.</returns>
    public static (IReadOnlyList<(TipoReferenciaPremio Tipo, string Valor)> Validas, IReadOnlyList<(string Campo, string Valor, string Motivo)> Rechazadas) Extraer(RegistroAdif registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        List<(TipoReferenciaPremio, string)> validas = [];
        List<(string, string, string)> rechazadas = [];
        foreach (TipoReferenciaPremio tipo in Enum.GetValues<TipoReferenciaPremio>())
        {
            string campo = Campo(tipo);
            string? bruto = registro[campo];
            if (string.IsNullOrWhiteSpace(bruto))
            {
                continue;
            }

            bool alguna = false;
            string? primerMotivo = null;
            foreach (string candidato in bruto.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                ResultadoValidacionReferencia r = ValidadorReferenciasPremio.Validar(tipo, candidato);
                if (r.Valida)
                {
                    validas.Add((tipo, r.Normalizado));
                    alguna = true;
                    break;
                }

                primerMotivo ??= r.Motivo;
            }

            if (!alguna)
            {
                rechazadas.Add((campo, bruto, primerMotivo ?? "formato"));
            }
        }

        return (validas, rechazadas);
    }

    /// <summary>Importa referencias de un texto ADIF y las asocia a los contactos coincidentes (indicativo, fecha y hora al minuto).</summary>
    /// <param name="adif">Texto ADIF.</param>
    /// <param name="contactos">Contactos del logbook.</param>
    /// <param name="repositorio">Destino.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    public static async Task<ResultadoImportacionReferencias> ImportarAsync(string adif, IReadOnlyList<Qso> contactos, IRepositorioReferenciasPremio repositorio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contactos);
        ArgumentNullException.ThrowIfNull(repositorio);
        ResultadoParserAdif parseo = ParserAdif.Parsear(adif ?? string.Empty);
        Dictionary<string, Qso> indice = new(StringComparer.Ordinal);
        foreach (Qso q in contactos)
        {
            indice[Clave(q.IndicativoContacto.Valor, q.FechaHoraInicio.UtcDateTime.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture), q.FechaHoraInicio.UtcDateTime.ToString("HHmm", System.Globalization.CultureInfo.InvariantCulture))] = q;
        }

        int guardadas = 0;
        int sinContacto = 0;
        List<(string, string, string)> rechazadas = [];
        foreach (RegistroAdif reg in parseo.Registros)
        {
            (IReadOnlyList<(TipoReferenciaPremio Tipo, string Valor)> validas, IReadOnlyList<(string Campo, string Valor, string Motivo)> malas) = Extraer(reg);
            rechazadas.AddRange(malas);
            if (validas.Count == 0)
            {
                continue;
            }

            string hora = (reg.HoraInicio ?? string.Empty).PadRight(4, '0')[..4];
            if (reg.Indicativo is null || reg.FechaQso is null || !indice.TryGetValue(Clave(reg.Indicativo, reg.FechaQso, hora), out Qso? qso))
            {
                sinContacto++;
                continue;
            }

            foreach ((TipoReferenciaPremio tipo, string valor) in validas)
            {
                if (await repositorio.GuardarAsync(ReferenciaPremioQso.Crear(qso.Id, tipo, valor, OrigenReferenciaPremio.Adif), ct).ConfigureAwait(false))
                {
                    guardadas++;
                }
            }
        }

        return new ResultadoImportacionReferencias(guardadas, rechazadas, sinContacto);
    }

    /// <summary>Genera un ADIF de los contactos con las referencias de premio en sus campos estandar.</summary>
    /// <param name="contactos">Contactos.</param>
    /// <param name="referencias">Referencias.</param>
    /// <returns>Texto ADIF.</returns>
    public static string Exportar(IEnumerable<Qso> contactos, IEnumerable<ReferenciaPremioQso> referencias)
    {
        ArgumentNullException.ThrowIfNull(contactos);
        ArgumentNullException.ThrowIfNull(referencias);
        ILookup<Guid, ReferenciaPremioQso> porQso = referencias.ToLookup(r => r.QsoId);
        List<RegistroAdif> registros = [];
        foreach (Qso q in contactos)
        {
            RegistroAdif reg = ConvertidorAdifQso.ConvertirAAdif(q);
            foreach (ReferenciaPremioQso r in porQso[q.Id])
            {
                reg[Campo(r.Tipo)] = r.Valor;
            }

            registros.Add(reg);
        }

        return GeneradorAdif.Generar(registros);
    }

    private static string Clave(string indicativo, string fecha, string hora) => indicativo.Trim().ToUpperInvariant() + "|" + fecha + "|" + hora;
}
