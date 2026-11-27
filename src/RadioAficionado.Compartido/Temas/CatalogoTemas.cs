namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Catalogo unico de los temas base. Es la fuente de verdad de todos los colores de la interfaz:
/// de aqui se genera, en tiempo de ejecucion, la hoja de estilo web (<c>ExportadorTemaCss</c>) y, en
/// la Fase 4, los diccionarios de recursos de Avalonia. Los valores son propios (calculados y
/// validados con <see cref="CalculadorContraste"/>); de Primer (MIT) solo se toma la estructura
/// de nombres por funcion y la logica de pares texto/fondo.
/// </summary>
public static class CatalogoTemas
{
    /// <summary>Identificador del tema por defecto.</summary>
    public const string IdPorDefecto = "azul-claro";

    /// <summary>Valor de preferencia que sigue la preferencia clara u oscura del sistema.</summary>
    public const string IdAutomatico = "automatico";

    /// <summary>Tema de contraste claro que se aplica con <c>prefers-contrast: more</c> o colores forzados.</summary>
    public const string IdContrasteClaro = "contraste-claro";

    /// <summary>Tema de contraste oscuro que se aplica con <c>prefers-contrast: more</c> o colores forzados.</summary>
    public const string IdContrasteOscuro = "contraste-oscuro";

    /// <summary>Tema oscuro al que resuelve "automatico" cuando el sistema es oscuro.</summary>
    public const string IdOscuro = "oscuro";

    private const string FiltroNinguno = "none";
    private const string FiltroOscuro = "invert(1) hue-rotate(180deg) brightness(0.95) contrast(0.9)";
    private const string FiltroOscuroSuave = "invert(1) hue-rotate(180deg) brightness(0.82) contrast(0.85)";
    private const string FiltroCalido = "sepia(0.25) brightness(0.96)";
    private const string FiltroNocturno = "invert(1) hue-rotate(180deg) brightness(0.6) contrast(0.9) sepia(1) saturate(4) hue-rotate(-50deg)";

    /// <summary>Tema de sala nocturna: solo tonos rojos tenues para conservar la vision nocturna.</summary>
    public const string IdSalaNocturna = "sala-nocturna";

    /// <summary>Tema de proyector: texto grande y brillo alto para demostraciones en clubes.</summary>
    public const string IdProyector = "proyector";

    /// <summary>Tema de marca ETER: marino y dorado (solo datos; no cambia el tema por defecto).</summary>
    public const string IdEter = "eter";

    /// <summary>
    /// Filtros de teselas permitidos por nombre (constantes del codigo; un tema importado solo elige uno por nombre, nunca aporta CSS).
    /// </summary>
    public static IReadOnlyDictionary<string, string> FiltrosPermitidos { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ninguno"] = FiltroNinguno,
        ["oscuro"] = FiltroOscuro,
        ["oscuro-suave"] = FiltroOscuroSuave,
        ["calido"] = FiltroCalido,
        ["nocturno"] = FiltroNocturno
    };

    private static readonly string[] _waterfallClasico = ["#000000", "#00007f", "#00ffff", "#ffff00", "#ff0000"];

    private static readonly IReadOnlyList<DefinicionTema> _todos = Construir();

    /// <summary>Todos los temas base, en el orden en que se muestran (el primero es el de por defecto).</summary>
    public static IReadOnlyList<DefinicionTema> Todos => _todos;

    /// <summary>Tema de partida: azul claro.</summary>
    public static DefinicionTema TemaPorDefecto => _todos[0];

    /// <summary>
    /// Busca un tema por su identificador.
    /// </summary>
    /// <param name="id">Identificador (sin distinguir mayusculas).</param>
    /// <returns>El tema, o null si no existe.</returns>
    public static DefinicionTema? ObtenerPorId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        foreach (DefinicionTema tema in _todos)
        {
            if (string.Equals(tema.Id, id.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return tema;
            }
        }

        // Temas importados por el usuario (registro en memoria; nunca sustituyen a uno del catalogo).
        return RegistroTemasPropios.Buscar(id.Trim());
    }

    /// <summary>
    /// Indica si el identificador corresponde a un tema del catalogo o a la opcion "automatico".
    /// </summary>
    /// <param name="id">Identificador a comprobar.</param>
    /// <returns>true si es valido.</returns>
    public static bool EsPreferenciaValida(string? id)
    {
        return string.Equals(id?.Trim(), IdAutomatico, StringComparison.OrdinalIgnoreCase) || ObtenerPorId(id) is not null;
    }

    /// <summary>
    /// Indica si el identificador es un tema concreto (base o propio): excluye "automatico" y el vacio.
    /// </summary>
    /// <param name="id">Identificador a comprobar.</param>
    /// <returns>true si existe como tema.</returns>
    public static bool EsTemaConcreto(string? id)
    {
        return ObtenerPorId(id) is not null;
    }

    /// <summary>
    /// Resuelve un identificador guardado a un tema existente. Si ya no existe (version nueva o antigua)
    /// devuelve azul claro. "automatico" no es un tema: lo resuelve el navegador (ver <c>ra-temas.js</c>);
    /// aqui devuelve azul claro como valor seguro de servidor.
    /// </summary>
    /// <param name="id">Identificador guardado.</param>
    /// <returns>Tema existente (nunca null).</returns>
    public static DefinicionTema Resolver(string? id)
    {
        return ObtenerPorId(id) ?? TemaPorDefecto;
    }

    private static IReadOnlyList<DefinicionTema> Construir()
    {
        return new List<DefinicionTema>
        {
            AzulClaro(), Oscuro(), SuaveOscuro(), SuaveCalido(),
            ContrasteClaro(), ContrasteOscuro(), DaltonismoClaro(), DaltonismoOscuro(),
            SalaNocturna(), Proyector(), Eter()
        };
    }

    private static Dictionary<string, string> Tokens(
        string fondo, string fondoElevado, string fondoHundido, string fondoHover,
        string texto, string textoTenue, string bordeSuave, string borde,
        string acento, string acentoHover, string sobreAcento, string foco,
        string[] correcto, string[] error, string[] aviso, string[] info)
    {
        return new Dictionary<string, string>
        {
            [NombresToken.Fondo] = fondo,
            [NombresToken.FondoElevado] = fondoElevado,
            [NombresToken.FondoHundido] = fondoHundido,
            [NombresToken.FondoHover] = fondoHover,
            [NombresToken.Texto] = texto,
            [NombresToken.TextoTenue] = textoTenue,
            [NombresToken.BordeSuave] = bordeSuave,
            [NombresToken.Borde] = borde,
            [NombresToken.Acento] = acento,
            [NombresToken.AcentoHover] = acentoHover,
            [NombresToken.SobreAcento] = sobreAcento,
            [NombresToken.Foco] = foco,
            [NombresToken.Correcto] = correcto[0],
            [NombresToken.CorrectoFondo] = correcto[1],
            [NombresToken.CorrectoTexto] = correcto[2],
            [NombresToken.SobreCorrecto] = correcto[3],
            [NombresToken.Error] = error[0],
            [NombresToken.ErrorFondo] = error[1],
            [NombresToken.ErrorTexto] = error[2],
            [NombresToken.SobreError] = error[3],
            [NombresToken.Aviso] = aviso[0],
            [NombresToken.AvisoFondo] = aviso[1],
            [NombresToken.AvisoTexto] = aviso[2],
            [NombresToken.SobreAviso] = aviso[3],
            [NombresToken.Info] = info[0],
            [NombresToken.InfoFondo] = info[1],
            [NombresToken.InfoTexto] = info[2],
            [NombresToken.SobreInfo] = info[3]
        };
    }

    private static DefinicionTema AzulClaro()
    {
        return new DefinicionTema(
            "azul-claro", "Tema_AzulClaro", "Azul claro",
            "Tema de partida: fondos claros azulados y texto azul marino. Cómodo con buena luz.",
            EsquemaColor.Claro, false, false, false, 1,
            Tokens("#f2f6fb", "#ffffff", "#e4ecf7", "#d6e3f3",
                "#13203a", "#46566f", "#c5d3e6", "#6a7e99",
                "#0a58ca", "#084298", "#ffffff", "#0a58ca",
                ["#106b2a", "#dff3e4", "#0b4a1d", "#ffffff"],
                ["#b3261e", "#fbe3e1", "#7a1812", "#ffffff"],
                ["#8a5300", "#fdf0d3", "#5e3900", "#ffffff"],
                ["#006a85", "#d9f0f7", "#00455a", "#ffffff"]),
            new PaletaDatos(
                ["#a77300", "#418bb4", "#00946c", "#867f23", "#0072b2", "#d55e00", "#b36a92", "#7f7f7f"],
                ["#f4f7fb", "#b9d3f2", "#4f8fe0", "#7b3fb5", "#3a0a2a"],
                FiltroNinguno));
    }

    private static DefinicionTema Oscuro()
    {
        return new DefinicionTema(
            "oscuro", "Tema_Oscuro", "Oscuro",
            "Oscuro neutro de uso general. Reduce el brillo en ambientes con poca luz.",
            EsquemaColor.Oscuro, false, false, false, 1,
            Tokens("#121418", "#1b1f26", "#0c0e11", "#272c35",
                "#e6e9ee", "#a0a8b4", "#2f353f", "#6e7785",
                "#6cb0ff", "#98c9ff", "#0a1a30", "#6cb0ff",
                ["#4cc36b", "#12301c", "#9be6ae", "#06210f"],
                ["#ff7b72", "#3d1614", "#ffb4ae", "#2d0907"],
                ["#e3b341", "#3a2c08", "#f2d182", "#2a1e02"],
                ["#56d4e8", "#0d3340", "#9aeaf6", "#032028"]),
            new PaletaDatos(
                ["#e69f00", "#56b4e9", "#009e73", "#f0e442", "#0072b2", "#d55e00", "#cc79a7", "#888888"],
                _waterfallClasico,
                FiltroOscuro));
    }

    private static DefinicionTema SuaveOscuro()
    {
        return new DefinicionTema(
            "suave-oscuro", "Tema_SuaveOscuro", "Suave oscuro",
            "Oscuro atenuado para los ojos: sin negros ni blancos puros y colores contenidos. Para sesiones largas de noche.",
            EsquemaColor.Oscuro, false, true, false, 1,
            Tokens("#262b33", "#2e343d", "#21252c", "#3a414c",
                "#c4cad3", "#9aa3af", "#3f4651", "#7a8493",
                "#7fb0e6", "#9cc4ef", "#16212f", "#7fb0e6",
                ["#7fc28f", "#2a3d30", "#b4dfbf", "#13241a"],
                ["#e59089", "#47302f", "#f0bab6", "#2a1514"],
                ["#d6b25e", "#45392a", "#e6cd96", "#2a2010"],
                ["#79c3d0", "#27403f", "#aadde5", "#10282a"]),
            new PaletaDatos(
                ["#e69f00", "#56b4e9", "#009e73", "#f0e442", "#2a88be", "#d55e00", "#cc79a7", "#888888"],
                ["#0b0e14", "#1c2a6b", "#2f7fa8", "#c9b458", "#d06a4a"],
                FiltroOscuroSuave));
    }

    private static DefinicionTema SuaveCalido()
    {
        return new DefinicionTema(
            "suave-calido", "Tema_SuaveCalido", "Suave cálido",
            "Claro cálido de bajo brillo, tono papel: sin blancos puros. Para ambientes luminosos sin deslumbrar.",
            EsquemaColor.Claro, false, true, false, 1,
            Tokens("#ece3d2", "#f4ecdd", "#e2d8c4", "#d9cdb6",
                "#3a3226", "#5b5140", "#cdbfa5", "#7d6f58",
                "#1f5f8b", "#174a6d", "#f4ecdd", "#1f5f8b",
                ["#2e6b3a", "#d6e4cf", "#244f2d", "#f4ecdd"],
                ["#9c3a2e", "#ecd2c8", "#722a21", "#f4ecdd"],
                ["#80560f", "#eadcb4", "#5c3e08", "#f4ecdd"],
                ["#2a6672", "#cfdfdd", "#1f4b54", "#f4ecdd"]),
            new PaletaDatos(
                ["#9c6c00", "#397a9e", "#00825e", "#7d7720", "#0072b2", "#bc5200", "#9d5d80", "#777777"],
                ["#efe6d6", "#c8d8e8", "#6fa0c8", "#8a4f8f", "#3a1f2e"],
                FiltroCalido));
    }

    private static DefinicionTema ContrasteClaro()
    {
        return new DefinicionTema(
            "contraste-claro", "Tema_ContrasteClaro", "Contraste claro",
            "Alto contraste sobre fondo blanco (AAA, 7:1). Para baja visión o mucha luz.",
            EsquemaColor.Claro, true, false, false, 1,
            Tokens("#ffffff", "#ffffff", "#f0f0f0", "#e0e0e0",
                "#000000", "#3d3d3d", "#8c8c8c", "#4d4d4d",
                "#0033cc", "#001f80", "#ffffff", "#0033cc",
                ["#005a1e", "#e3f5e8", "#00300f", "#ffffff"],
                ["#a30000", "#fde6e6", "#5c0000", "#ffffff"],
                ["#6b3d00", "#fff1d0", "#3d2200", "#ffffff"],
                ["#00506b", "#dff4fa", "#002c3b", "#ffffff"]),
            new PaletaDatos(
                ["#b27b00", "#418bb4", "#00946c", "#8f8826", "#0072b2", "#d55e00", "#b36a92", "#888888"],
                ["#ffffff", "#a6c8ff", "#0033cc", "#6a00a8", "#000000"],
                FiltroNinguno));
    }

    private static DefinicionTema ContrasteOscuro()
    {
        return new DefinicionTema(
            "contraste-oscuro", "Tema_ContrasteOscuro", "Contraste oscuro",
            "Alto contraste sobre fondo negro (AAA, 7:1). Para baja visión o sensibilidad a la luz.",
            EsquemaColor.Oscuro, true, false, false, 1,
            Tokens("#000000", "#0a0a0a", "#000000", "#262626",
                "#ffffff", "#d0d0d0", "#7a7a7a", "#bfbfbf",
                "#7ab8ff", "#a9d1ff", "#000000", "#ffd60a",
                ["#5df08a", "#00260d", "#b8ffcb", "#000000"],
                ["#ff8f8f", "#330000", "#ffcccc", "#000000"],
                ["#ffd24d", "#332600", "#ffeaa8", "#000000"],
                ["#66e3ff", "#00262e", "#b3f1ff", "#000000"]),
            new PaletaDatos(
                ["#e69f00", "#56b4e9", "#009e73", "#f0e442", "#0072b2", "#d55e00", "#cc79a7", "#888888"],
                _waterfallClasico,
                FiltroOscuro));
    }

    private static DefinicionTema DaltonismoClaro()
    {
        return new DefinicionTema(
            "daltonismo-claro", "Tema_DaltonismoClaro", "Daltonismo claro",
            "Claro sin depender de rojo y verde: correcto en azul marino y error en naranja, con iconos y texto.",
            EsquemaColor.Claro, false, false, true, 1,
            Tokens("#f7f7f5", "#ffffff", "#ebebe7", "#dededa",
                "#1a1a1a", "#4d4d4d", "#cfcfca", "#76766f",
                "#0b4fa8", "#083a7c", "#ffffff", "#0b4fa8",
                ["#06123a", "#dbe4f7", "#06123a", "#ffffff"],
                ["#b84b00", "#fde4d0", "#7a2f00", "#ffffff"],
                ["#6e5a00", "#f6ecb8", "#4a3c00", "#ffffff"],
                ["#5b3a8c", "#e8def6", "#3d2563", "#ffffff"]),
            new PaletaDatos(
                ["#a77300", "#418bb4", "#00946c", "#867f23", "#0072b2", "#d55e00", "#b36a92", "#7f7f7f"],
                ["#ffea46", "#c4b56c", "#8a8678", "#575d6d", "#1c3a6e", "#00224e"],
                FiltroNinguno));
    }

    private static DefinicionTema DaltonismoOscuro()
    {
        return new DefinicionTema(
            "daltonismo-oscuro", "Tema_DaltonismoOscuro", "Daltonismo oscuro",
            "Oscuro sin depender de rojo y verde: correcto en celeste claro y error en naranja, con iconos y texto.",
            EsquemaColor.Oscuro, false, false, true, 1,
            Tokens("#101216", "#1a1d23", "#0b0c0f", "#262a32",
                "#e8e8e6", "#a3a6ad", "#2f333b", "#70757f",
                "#7db4ff", "#a5ccff", "#0a1a33", "#7db4ff",
                ["#e0f9ff", "#10323d", "#e0f9ff", "#06232b"],
                ["#e8590c", "#3a1b0a", "#ffb27a", "#1a0a00"],
                ["#e6d34a", "#38330a", "#f2e68f", "#1f1c00"],
                ["#c9a2ff", "#2c1f45", "#dfc8ff", "#1a0f2e"]),
            new PaletaDatos(
                ["#e69f00", "#56b4e9", "#009e73", "#f0e442", "#0072b2", "#d55e00", "#cc79a7", "#888888"],
                ["#00224e", "#123570", "#3b496c", "#575d6d", "#8a8678", "#c4b56c", "#ffea46"],
                FiltroOscuro));
    }
    private static DefinicionTema SalaNocturna()
    {
        // Solo tonos rojos (sin blancos ni azules): los estados se distinguen por icono y texto, no por tono.
        return new DefinicionTema(
            "sala-nocturna", "Tema_SalaNocturna", "Sala nocturna",
            "Solo tonos rojos tenues para conservar la visión nocturna en la estación o en campo. Sin blancos ni azules.",
            EsquemaColor.Oscuro, false, false, false, 1,
            Tokens("#140000", "#1f0505", "#0d0000", "#2e0a0a",
                "#ff7a66", "#d0604f", "#4a1410", "#b0463a",
                "#ff5c47", "#ff8570", "#1a0000", "#ff9c8a",
                ["#ff9684", "#2c0f0b", "#ffa090", "#1a0000"],
                ["#ff6552", "#3a0805", "#ff8f80", "#1a0000"],
                ["#e8856f", "#331009", "#f0a090", "#1a0000"],
                ["#d96f5e", "#2a0d0a", "#ec9585", "#1a0000"]),
            new PaletaDatos(
                ["#ff8a7a", "#e0604f", "#ffb3a6", "#c24a3b", "#ff6f5c", "#a63a2e", "#ffc9bf", "#d98070"],
                ["#000000", "#2a0000", "#6a0f08", "#b52a1c", "#ff6a55"],
                FiltroNocturno));
    }

    private static DefinicionTema Proyector()
    {
        return new DefinicionTema(
            "proyector", "Tema_Proyector", "Proyector",
            "Claro de brillo alto con texto un 25 % más grande, para demostraciones en clubes y pantallas lejanas.",
            EsquemaColor.Claro, false, false, false, 1,
            Tokens("#ffffff", "#ffffff", "#eef1f6", "#e1e7f0",
                "#0b1220", "#3a475c", "#c2cad6", "#5a6a82",
                "#0842a0", "#062f73", "#ffffff", "#0842a0",
                ["#0f6a2a", "#dff3e4", "#0a4a1c", "#ffffff"],
                ["#b3261e", "#fbe3e1", "#7a1812", "#ffffff"],
                ["#8a5300", "#fdf0d3", "#5e3900", "#ffffff"],
                ["#006a85", "#d9f0f7", "#00455a", "#ffffff"]),
            new PaletaDatos(
                ["#a77300", "#418bb4", "#00946c", "#867f23", "#0072b2", "#d55e00", "#b36a92", "#7f7f7f"],
                ["#ffffff", "#b9d3f2", "#4f8fe0", "#7b3fb5", "#2a0a20"],
                FiltroNinguno),
            1.25);
    }

    private static DefinicionTema Eter()
    {
        // Identidad de marca: fondo marino, texto crema y acento dorado. Estados tomados del oscuro neutro (contrastes validados por los tests).
        return new DefinicionTema(
            IdEter, "Tema_Eter", "Éter",
            "Identidad de marca: azul marino, dorado y crema. Oscuro cálido con acento dorado.",
            EsquemaColor.Oscuro, false, false, false, 1,
            Tokens(ColoresMarca.Marino, ColoresMarca.MarinoElevado, "#091626", "#203a5e",
                ColoresMarca.Crema, ColoresMarca.CremaTenue, ColoresMarca.BordeMarino, "#7f93ad",
                ColoresMarca.Dorado, ColoresMarca.DoradoClaro, ColoresMarca.Marino, ColoresMarca.DoradoClaro,
                ["#4cc36b", "#12301c", "#9be6ae", "#06210f"],
                ["#ff7b72", "#3d1614", "#ffb4ae", "#2d0907"],
                ["#e3b341", "#3a2c08", "#f2d182", "#2a1e02"],
                ["#56d4e8", "#0d3340", "#9aeaf6", "#032028"]),
            new PaletaDatos(
                ["#e3a92b", "#56b4e9", "#009e73", "#f5e6c4", "#6c8ed6", "#d55e00", "#cc79a7", "#9aa5b5"],
                ["#091626", "#1c3d6e", "#3f86c4", "#e3a92b", "#f5e6c4"],
                FiltroOscuro));
    }
}
