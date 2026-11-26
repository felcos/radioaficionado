using System.Text.Json;
using System.Text.RegularExpressions;
using RadioAficionado.Compartido.Comandos;

namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Resultado de intentar asignar un atajo.
/// </summary>
public enum EstadoAsignacion
{
    /// <summary>Asignado.</summary>
    Asignado = 0,

    /// <summary>El comando no existe en el catalogo.</summary>
    ComandoDesconocido = 1,

    /// <summary>El atajo no es valido o esta reservado (ver <see cref="ResultadoAsignacion.Motivo"/>).</summary>
    Invalido = 2,

    /// <summary>El atajo choca con otros comandos y no se guardo: hay que confirmar la sustitucion.</summary>
    Conflicto = 3,

    /// <summary>El esquema activo es el de fabrica y no se puede modificar: crea uno propio.</summary>
    EsquemaDeFabrica = 4
}

/// <summary>
/// Resultado de una asignacion.
/// </summary>
/// <param name="Estado">Estado.</param>
/// <param name="Normalizado">Atajo en forma normal (si es valido).</param>
/// <param name="ComandosEnConflicto">Comandos con los que choca (si hay conflicto) o a los que se les quito el atajo (si se sustituyo).</param>
/// <param name="Motivo">Motivo del rechazo si el atajo es invalido.</param>
public sealed record ResultadoAsignacion(EstadoAsignacion Estado, string? Normalizado, IReadOnlyList<string> ComandosEnConflicto, MotivoAtajoInvalido Motivo = MotivoAtajoInvalido.Ninguno);

/// <summary>
/// Un conflicto entre dos comandos.
/// </summary>
/// <param name="IdA">Primer comando.</param>
/// <param name="IdB">Segundo comando.</param>
/// <param name="Atajo">Atajo en choque.</param>
/// <param name="EsPrefijo">True si uno es el primer acorde de la secuencia del otro (por ejemplo <c>g</c> frente a <c>g o</c>).</param>
public sealed record ConflictoAtajo(string IdA, string IdB, string Atajo, bool EsPrefijo);

/// <summary>
/// Configuracion de atajos serializable: el esquema activo y las asignaciones de cada esquema propio (identificador de comando a atajo; null
/// significa "sin atajo"). El esquema de fabrica <see cref="GestorAtajos.EsquemaDefecto"/> no se guarda: es el catalogo.
/// </summary>
/// <param name="Version">Version del formato.</param>
/// <param name="Activo">Nombre del esquema activo.</param>
/// <param name="Esquemas">Esquemas propios.</param>
public sealed record ConfiguracionAtajos(int Version, string Activo, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> Esquemas);

/// <summary>
/// Resultado de importar atajos.
/// </summary>
/// <param name="Esquemas">Esquemas incorporados.</param>
/// <param name="AtajosIgnorados">Atajos descartados por invalidos, reservados o de comandos desconocidos.</param>
/// <param name="Conflictos">Conflictos dentro de los esquemas importados (se avisa; el usuario decide).</param>
/// <param name="Error">Motivo si el fichero entero se rechazo (null si se importo).</param>
public sealed record ResultadoImportacionAtajos(IReadOnlyList<string> Esquemas, int AtajosIgnorados, IReadOnlyList<string> Conflictos, string? Error);

/// <summary>
/// Gestion de atajos de teclado reasignables sobre el <see cref="CatalogoComandos"/> (PRP de plataforma y accesibilidad, Fase 5): esquemas
/// (el de fabrica y los propios, por ejemplo uno para concursos), deteccion de conflictos (mismo atajo o prefijo), atajos reservados,
/// restaurar valores de fabrica y exportar o importar. Un conflicto nunca se guarda sin aviso: <see cref="Asignar"/> lo devuelve y solo sustituye
/// cuando quien llama lo confirma. Es puro: no toca disco ni teclado.
/// </summary>
public sealed class GestorAtajos
{
    /// <summary>Nombre del esquema de fabrica (inmutable).</summary>
    public const string EsquemaDefecto = "defecto";

    /// <summary>Version actual del formato de exportacion.</summary>
    public const int VersionFormato = 1;

    /// <summary>Maximo de esquemas propios.</summary>
    public const int MaximoEsquemas = 20;

    /// <summary>Tamano maximo de un fichero de importacion (64 KB).</summary>
    public const int TamanoMaximoImportacion = 65536;

    private static readonly Regex _nombreValido = new(@"^[\p{L}\p{N}][\p{L}\p{N} _-]{0,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, Dictionary<string, string?>> _esquemas = new(StringComparer.Ordinal);

    /// <summary>Crea un gestor solo con el esquema de fabrica activo.</summary>
    public GestorAtajos()
    {
        Activo = EsquemaDefecto;
    }

    /// <summary>Nombre del esquema activo.</summary>
    public string Activo { get; private set; }

    /// <summary>Nombres de todos los esquemas: primero el de fabrica y luego los propios por orden alfabetico.</summary>
    public IReadOnlyList<string> Esquemas => new[] { EsquemaDefecto }.Concat(_esquemas.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)).ToList();

    /// <summary>
    /// Atajo efectivo de un comando en el esquema activo.
    /// </summary>
    /// <param name="idComando">Identificador del comando.</param>
    /// <returns>El atajo en forma normal o null si no tiene.</returns>
    public string? AtajoDe(string idComando)
    {
        return AtajoDe(Activo, idComando);
    }

    /// <summary>
    /// Atajos efectivos de todos los comandos del esquema activo.
    /// </summary>
    /// <returns>Pares comando y atajo (null si no tiene).</returns>
    public IReadOnlyDictionary<string, string?> Efectivos()
    {
        return CatalogoComandos.Todos.ToDictionary(c => c.Id, c => AtajoDe(Activo, c.Id), StringComparer.Ordinal);
    }

    /// <summary>
    /// Busca el comando que dispara un atajo en un ambito.
    /// </summary>
    /// <param name="atajo">Atajo en forma normal.</param>
    /// <param name="ambito">Ambito de la pantalla actual.</param>
    /// <returns>El comando o null.</returns>
    public ComandoInterfaz? ComandoPara(string atajo, AmbitoComando ambito)
    {
        ArgumentNullException.ThrowIfNull(atajo);
        return CatalogoComandos.Disponibles(ambito).FirstOrDefault(c => string.Equals(AtajoDe(Activo, c.Id), atajo, StringComparison.Ordinal));
    }

    /// <summary>
    /// Asigna (o quita, con null) el atajo de un comando en el esquema activo.
    /// </summary>
    /// <param name="idComando">Comando.</param>
    /// <param name="atajo">Atajo nuevo; null o vacio para dejarlo sin atajo.</param>
    /// <param name="sustituir">True si el usuario confirmo quitar el atajo a los comandos en conflicto.</param>
    /// <returns>El resultado; si hay conflicto y no se confirmo, no se cambia nada.</returns>
    public ResultadoAsignacion Asignar(string idComando, string? atajo, bool sustituir = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idComando);

        ComandoInterfaz? comando = CatalogoComandos.ObtenerPorId(idComando);
        if (comando is null)
        {
            return new ResultadoAsignacion(EstadoAsignacion.ComandoDesconocido, null, Array.Empty<string>());
        }

        if (Activo == EsquemaDefecto)
        {
            return new ResultadoAsignacion(EstadoAsignacion.EsquemaDeFabrica, null, Array.Empty<string>());
        }

        Dictionary<string, string?> esquema = _esquemas[Activo];
        if (string.IsNullOrWhiteSpace(atajo))
        {
            esquema[idComando] = null;
            return new ResultadoAsignacion(EstadoAsignacion.Asignado, null, Array.Empty<string>());
        }

        MotivoAtajoInvalido motivo = NormalizadorAtajo.Validar(atajo, out string? normalizado);
        if (normalizado is null)
        {
            return new ResultadoAsignacion(EstadoAsignacion.Invalido, null, Array.Empty<string>(), motivo);
        }

        List<string> enConflicto = CatalogoComandos.Todos
            .Where(otro => otro.Id != idComando && AmbitosSeSolapan(comando.Ambito, otro.Ambito))
            .Where(otro => AtajoDe(Activo, otro.Id) is { } existente && ChocanAtajos(normalizado, existente, out _))
            .Select(otro => otro.Id)
            .ToList();

        if (enConflicto.Count > 0 && !sustituir)
        {
            return new ResultadoAsignacion(EstadoAsignacion.Conflicto, normalizado, enConflicto);
        }

        foreach (string id in enConflicto)
        {
            esquema[id] = null;
        }

        esquema[idComando] = normalizado;
        return new ResultadoAsignacion(EstadoAsignacion.Asignado, normalizado, enConflicto);
    }

    /// <summary>
    /// Conflictos del esquema activo (dos comandos con el mismo atajo, o uno que es prefijo del otro).
    /// </summary>
    /// <returns>Lista de conflictos, vacia si no hay.</returns>
    public IReadOnlyList<ConflictoAtajo> Conflictos()
    {
        return ConflictosDe(Activo);
    }

    /// <summary>
    /// Vuelve el esquema activo a los valores de fabrica (si es uno propio, borra sus cambios; el de fabrica no cambia).
    /// </summary>
    public void RestaurarPorDefecto()
    {
        if (Activo != EsquemaDefecto)
        {
            _esquemas[Activo].Clear();
        }
    }

    /// <summary>
    /// Crea un esquema propio como copia del activo y lo activa.
    /// </summary>
    /// <param name="nombre">Nombre nuevo (1 a 40 letras, numeros, espacios, guion o guion bajo).</param>
    /// <returns>True si se creo; false si el nombre no es valido, ya existe o se alcanzo el maximo.</returns>
    public bool CrearEsquema(string nombre)
    {
        if (!NombreEsValido(nombre) || _esquemas.Count >= MaximoEsquemas || Esquemas.Contains(nombre.Trim(), StringComparer.CurrentCultureIgnoreCase))
        {
            return false;
        }

        string limpio = nombre.Trim();
        Dictionary<string, string?> copia = new(StringComparer.Ordinal);
        foreach (ComandoInterfaz comando in CatalogoComandos.Todos)
        {
            copia[comando.Id] = AtajoDe(Activo, comando.Id);
        }

        _esquemas[limpio] = copia;
        Activo = limpio;
        return true;
    }

    /// <summary>
    /// Activa un esquema.
    /// </summary>
    /// <param name="nombre">Nombre del esquema.</param>
    /// <returns>True si existe.</returns>
    public bool Activar(string nombre)
    {
        if (nombre == EsquemaDefecto || _esquemas.ContainsKey(nombre))
        {
            Activo = nombre;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Elimina un esquema propio. Si era el activo se vuelve al de fabrica.
    /// </summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>True si se elimino (el de fabrica no se puede eliminar).</returns>
    public bool Eliminar(string nombre)
    {
        if (!_esquemas.Remove(nombre))
        {
            return false;
        }

        if (Activo == nombre)
        {
            Activo = EsquemaDefecto;
        }

        return true;
    }

    /// <summary>
    /// Instantanea serializable del estado.
    /// </summary>
    /// <returns>La configuracion de atajos.</returns>
    public ConfiguracionAtajos Instantanea()
    {
        Dictionary<string, IReadOnlyDictionary<string, string?>> copia = _esquemas.ToDictionary(
            p => p.Key,
            p => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>(p.Value, StringComparer.Ordinal),
            StringComparer.Ordinal);
        return new ConfiguracionAtajos(VersionFormato, Activo, copia);
    }

    /// <summary>
    /// Exporta el estado como JSON (para guardarlo o compartirlo).
    /// </summary>
    /// <returns>Texto JSON.</returns>
    public string Exportar()
    {
        return JsonSerializer.Serialize(Instantanea(), _json);
    }

    /// <summary>
    /// Importa esquemas desde JSON y los anade al estado (sin borrar los existentes; si un nombre ya existe se sustituye). Es tolerante: ignora
    /// comandos desconocidos y atajos invalidos o reservados (los cuenta) y avisa de los conflictos. Un fichero corrupto o demasiado grande se
    /// rechaza entero sin cambiar nada.
    /// </summary>
    /// <param name="json">Contenido del fichero.</param>
    /// <returns>El resultado de la importacion.</returns>
    public ResultadoImportacionAtajos Importar(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > TamanoMaximoImportacion)
        {
            return new ResultadoImportacionAtajos(Array.Empty<string>(), 0, Array.Empty<string>(), "tamano");
        }

        ConfiguracionAtajos? entrada;
        try
        {
            entrada = JsonSerializer.Deserialize<ConfiguracionAtajos>(json, _json);
        }
        catch (JsonException)
        {
            return new ResultadoImportacionAtajos(Array.Empty<string>(), 0, Array.Empty<string>(), "formato");
        }

        if (entrada is null || entrada.Esquemas is null)
        {
            return new ResultadoImportacionAtajos(Array.Empty<string>(), 0, Array.Empty<string>(), "formato");
        }

        if (entrada.Version > VersionFormato)
        {
            return new ResultadoImportacionAtajos(Array.Empty<string>(), 0, Array.Empty<string>(), "version");
        }

        int ignorados = 0;
        List<string> incorporados = new();
        List<string> conflictos = new();
        Dictionary<string, Dictionary<string, string?>> nuevos = new(StringComparer.Ordinal);

        foreach (KeyValuePair<string, IReadOnlyDictionary<string, string?>> par in entrada.Esquemas)
        {
            string nombre = par.Key.Trim();
            if (!NombreEsValido(nombre) || nombre.Equals(EsquemaDefecto, StringComparison.CurrentCultureIgnoreCase) || par.Value is null)
            {
                ignorados += par.Value?.Count ?? 0;
                continue;
            }

            Dictionary<string, string?> limpio = new(StringComparer.Ordinal);
            foreach (ComandoInterfaz comando in CatalogoComandos.Todos)
            {
                limpio[comando.Id] = NormalizadorAtajo.Normalizar(comando.Atajo);
            }

            foreach (KeyValuePair<string, string?> asignacion in par.Value)
            {
                if (CatalogoComandos.ObtenerPorId(asignacion.Key) is null)
                {
                    ignorados++;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(asignacion.Value))
                {
                    limpio[asignacion.Key] = null;
                    continue;
                }

                if (NormalizadorAtajo.Validar(asignacion.Value, out string? normalizado) != MotivoAtajoInvalido.Ninguno)
                {
                    ignorados++;
                    continue;
                }

                limpio[asignacion.Key] = normalizado;
            }

            nuevos[nombre] = limpio;
            incorporados.Add(nombre);
            foreach (ConflictoAtajo c in ConflictosDe(limpio))
            {
                conflictos.Add($"{nombre}: {c.IdA} / {c.IdB} ({c.Atajo})");
            }
        }

        int hueco = MaximoEsquemas - _esquemas.Keys.Count(k => !nuevos.ContainsKey(k));
        foreach (KeyValuePair<string, Dictionary<string, string?>> nuevo in nuevos.Take(Math.Max(hueco, 0)))
        {
            _esquemas[nuevo.Key] = nuevo.Value;
        }

        if (!string.IsNullOrWhiteSpace(entrada.Activo))
        {
            Activar(entrada.Activo.Trim());
        }

        return new ResultadoImportacionAtajos(incorporados.Where(n => _esquemas.ContainsKey(n)).ToList(), ignorados, conflictos, null);
    }

    /// <summary>
    /// Carga el estado desde una instantanea (por ejemplo la guardada en las preferencias), validando como la importacion.
    /// </summary>
    /// <param name="configuracion">Configuracion guardada.</param>
    /// <returns>Gestor con ese estado.</returns>
    public static GestorAtajos Desde(ConfiguracionAtajos? configuracion)
    {
        GestorAtajos gestor = new();
        if (configuracion is not null)
        {
            gestor.Importar(JsonSerializer.Serialize(configuracion, _json));
        }

        return gestor;
    }

    /// <summary>
    /// Indica si un nombre de esquema es valido.
    /// </summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>True si es valido.</returns>
    public static bool NombreEsValido(string? nombre)
    {
        return !string.IsNullOrWhiteSpace(nombre) && _nombreValido.IsMatch(nombre.Trim());
    }

    private string? AtajoDe(string esquema, string idComando)
    {
        if (esquema != EsquemaDefecto && _esquemas.TryGetValue(esquema, out Dictionary<string, string?>? propio) && propio.TryGetValue(idComando, out string? valor))
        {
            return valor;
        }

        return NormalizadorAtajo.Normalizar(CatalogoComandos.ObtenerPorId(idComando)?.Atajo);
    }

    private IReadOnlyList<ConflictoAtajo> ConflictosDe(string esquema)
    {
        Dictionary<string, string?> efectivos = CatalogoComandos.Todos.ToDictionary(c => c.Id, c => AtajoDe(esquema, c.Id), StringComparer.Ordinal);
        return ConflictosDe(efectivos);
    }

    private static IReadOnlyList<ConflictoAtajo> ConflictosDe(Dictionary<string, string?> efectivos)
    {
        List<ConflictoAtajo> conflictos = new();
        IReadOnlyList<ComandoInterfaz> comandos = CatalogoComandos.Todos;
        for (int i = 0; i < comandos.Count; i++)
        {
            for (int j = i + 1; j < comandos.Count; j++)
            {
                if (!AmbitosSeSolapan(comandos[i].Ambito, comandos[j].Ambito))
                {
                    continue;
                }

                string? a = efectivos.GetValueOrDefault(comandos[i].Id);
                string? b = efectivos.GetValueOrDefault(comandos[j].Id);
                if (a is not null && b is not null && ChocanAtajos(a, b, out bool prefijo))
                {
                    conflictos.Add(new ConflictoAtajo(comandos[i].Id, comandos[j].Id, a, prefijo));
                }
            }
        }

        return conflictos;
    }

    private static bool AmbitosSeSolapan(AmbitoComando a, AmbitoComando b)
    {
        return a == AmbitoComando.Global || b == AmbitoComando.Global || a == b;
    }

    private static bool ChocanAtajos(string a, string b, out bool esPrefijo)
    {
        esPrefijo = false;
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }

        IReadOnlyList<string> acordesA = NormalizadorAtajo.Acordes(a);
        IReadOnlyList<string> acordesB = NormalizadorAtajo.Acordes(b);
        if (acordesA.Count == acordesB.Count)
        {
            return false;
        }

        IReadOnlyList<string> corto = acordesA.Count < acordesB.Count ? acordesA : acordesB;
        IReadOnlyList<string> largo = ReferenceEquals(corto, acordesA) ? acordesB : acordesA;
        esPrefijo = string.Equals(corto[0], largo[0], StringComparison.Ordinal);
        return esPrefijo;
    }
}
