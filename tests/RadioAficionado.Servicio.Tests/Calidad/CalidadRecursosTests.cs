using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Calidad;

/// <summary>i18n de la pantalla de calidad: paridad es/en, claves del script, codigos del servidor y marcadores.</summary>
public sealed class CalidadRecursosTests
{
    private static string Raiz()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    private static string Fuente(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    private static bool EsDeCalidad(string clave) => clave.StartsWith("Cal_", StringComparison.Ordinal) || clave is "Nav_Calidad" or "Titulo_Calidad";

    [Fact]
    public void Recursos_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Act
        HashSet<string> es = Recursos("es").Keys.Where(EsDeCalidad).ToHashSet();
        HashSet<string> en = Recursos("en").Keys.Where(EsDeCalidad).ToHashSet();

        // Assert
        es.Should().HaveCountGreaterThan(200);
        en.Should().BeEquivalentTo(es);
    }

    [Fact]
    public void ClavesCalidad_CoincidenConLasClavesCalDeLosRecursos()
    {
        // Act
        HashSet<string> enRecursos = Recursos("es").Keys.Where(k => k.StartsWith("Cal_", StringComparison.Ordinal)).ToHashSet();

        // Assert
        ClavesCalidad.Todas.Should().BeEquivalentTo(enRecursos);
    }

    [Fact]
    public void Textos_NingunoVacioLosMarcadoresCoincidenYLasFrasesSeTraducen()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> vacios = es.Where(p => EsDeCalidad(p.Key) && string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).ToList();
        List<string> marcadoresDistintos = es.Where(p => EsDeCalidad(p.Key))
            .Where(p => !marcador.Matches(p.Value).Select(m => m.Value).OrderBy(x => x).SequenceEqual(marcador.Matches(en[p.Key]).Select(m => m.Value).OrderBy(x => x)))
            .Select(p => p.Key).ToList();
        List<string> sinTraducir = es.Where(p => EsDeCalidad(p.Key) && p.Value.Split(' ').Length >= 6 && en[p.Key] == p.Value).Select(p => p.Key).ToList();

        // Assert
        vacios.Should().BeEmpty();
        marcadoresDistintos.Should().BeEmpty();
        sinTraducir.Should().BeEmpty();
    }

    [Fact]
    public void Script_TodasLasClavesQueUsaExistenEnLosRecursos()
    {
        // Arrange
        string js = Fuente("wwwroot", "js", "calidad.js");
        HashSet<string> usadas = Regex.Matches(js, "['\"](Cal_[A-Za-z0-9_]+)['\"]").Select(m => m.Groups[1].Value).Where(c => !c.EndsWith('_')).ToHashSet();

        // Act
        List<string> faltan = usadas.Where(c => !ClavesCalidad.Todas.Contains(c)).ToList();

        // Assert
        usadas.Should().HaveCountGreaterThan(50);
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void Script_LasFamiliasDeCodigosQueTraduceDinamicamenteTienenTodosSusMiembros()
    {
        // Arrange
        string[] esperadas =
        {
            "Cal_Estado_medido", "Cal_Estado_no_disponible", "Cal_Estado_solo_simbolos", "Cal_Estado_sin_referencia",
            "Cal_Fuente_propio", "Cal_Fuente_externo", "Cal_Ref_historial", "Cal_Ref_viva", "Cal_Ref_sintetica",
            "Cal_Capacidad_MensajesCompletos", "Cal_Capacidad_SoloSimbolos", "Cal_Capacidad_NoDisponible",
            "Cal_Motor_Propio", "Cal_Motor_ExternoWsjtx", "Cal_Motor_Ambos",
            "Cal_Veredicto_mejora", "Cal_Veredicto_empeora", "Cal_Veredicto_igual", "Cal_Veredicto_sin_dato",
            "Cal_Fase_preparacion", "Cal_Fase_seleccion", "Cal_Fase_real", "Cal_Fase_sintetico", "Cal_Fase_informe",
            "Cal_Medicion_inactiva", "Cal_Medicion_en_curso", "Cal_Medicion_terminada", "Cal_Medicion_cancelada", "Cal_Medicion_error",
            "Cal_Perfil_Ahorro", "Cal_Perfil_Normal", "Cal_Perfil_Maxima",
            "Cal_Omitido_sin_wav", "Cal_Omitido_wav_truncado", "Cal_Omitido_tasa_no_esperada", "Cal_Omitido_duracion_no_esperada", "Cal_Omitido_formato_no_valido"
        };

        // Act & Assert
        esperadas.Where(c => !ClavesCalidad.Todas.Contains(c)).Should().BeEmpty();
    }

    [Fact]
    public void CodigosDeErrorDelServidor_TodosTienenTextoTraducido()
    {
        // Arrange
        string codigo = Fuente("Controllers", "CalidadApiController.cs") + Fuente("Calidad", "ServicioCalidad.cs");
        HashSet<string> codigos = Regex.Matches(codigo, @"Error\(\d{3}, ""([a-z_]+)""\)").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(codigo, @"error = ""([a-z_]+)""").Select(m => m.Groups[1].Value))
            .Concat(Regex.Matches(codigo, @"(?:mensaje|codigoMensaje) = ""([a-z_]+)""").Select(m => m.Groups[1].Value))
            .ToHashSet();

        // Act
        List<string> sinTexto = codigos.Where(c => !ClavesCalidad.Todas.Contains("Cal_Err_" + c)).ToList();

        // Assert
        codigos.Should().HaveCountGreaterThan(15);
        sinTexto.Should().BeEmpty();
    }

    [Fact]
    public void MotivosYAvisosDelBanco_TienenTextoTraducido()
    {
        // Arrange
        string[] motivos =
        {
            "biblioteca_nativa_ausente", "decodifica_solo_simbolos", "sin_historial_de_recepcion", "sin_decodificador_propio", "wsjtx_no_instalado",
            "motor_externo_no_configurado", "modo_no_soportado_por_el_motor_externo", "ft8code_no_encontrado", "sin_codificador_para_el_modo",
            "sin_generador", "sin_servidor_de_hora", "sin_comprobador", "ruta_vacia", "ruta_de_red_no_permitida", "ruta_no_absoluta", "nombre_de_fichero_no_valido", "no_existe"
        };
        string[] avisos =
        {
            "carpeta_no_encontrada", "motor_externo_fallo", "motor_externo_fallos", "decodificador_propio_fallo", "sin_decodificador_propio",
            "propio_solo_simbolos", "propio_no_disponible", "motor_externo_no_disponible", "modo_no_soportado_por_el_motor_externo", "tasa_no_esperada"
        };

        // Act & Assert
        motivos.Where(m => !ClavesCalidad.Todas.Contains("Cal_Motivo_" + m)).Should().BeEmpty();
        avisos.Where(a => !ClavesCalidad.Todas.Contains("Cal_Aviso_" + a)).Should().BeEmpty();
    }

    [Fact]
    public void Vista_NoUsaColoresFijosSoloTokensDelTema()
    {
        // Arrange
        string css = Fuente("wwwroot", "css", "calidad.css");
        string vista = Fuente("Views", "Operacion", "Calidad.cshtml");

        // Assert
        Regex.IsMatch(css, @"#[0-9a-fA-F]{3,8}\b").Should().BeFalse("los colores salen de los tokens --tema-*");
        Regex.IsMatch(css, @"\b(rgb|hsl)a?\(").Should().BeFalse();
        Regex.IsMatch(vista, @"style\s*=\s*""[^""]*color").Should().BeFalse();
        css.Should().Contain("--tema-dato-1");
    }

    [Fact]
    public void Vista_NoCargaRecursosExternos()
    {
        // Arrange
        string vista = Fuente("Views", "Operacion", "Calidad.cshtml") + Fuente("wwwroot", "js", "calidad.js") + Fuente("wwwroot", "css", "calidad.css");

        // Assert
        Regex.IsMatch(vista.Replace("http://www.w3.org/2000/svg", string.Empty, StringComparison.Ordinal), @"https?://").Should().BeFalse("assets locales, sin CDN (Art. 4); solo el espacio de nombres SVG");
    }
}
