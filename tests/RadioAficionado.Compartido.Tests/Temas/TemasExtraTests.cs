using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Compartido.Temas;
using Xunit;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests de los temas especiales (sala nocturna y proyector), de la biblioteca de componentes web y del informe de contraste (Fases 5, 7 y 8).
/// </summary>
public sealed class TemasExtraTests
{
    private static IEnumerable<string> ColoresDeTokens(DefinicionTema tema) => NombresToken.Todos.Select(t => tema.Tokens[t]);

    [Fact]
    public void SalaNocturna_Tokens_SoloTonosRojosSinBlancosNiAzules()
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(CatalogoTemas.IdSalaNocturna)!;

        // Act
        List<string> infractores = ColoresDeTokens(tema)
            .Concat(tema.Datos.Series)
            .Concat(tema.Datos.Waterfall)
            .Where(c =>
            {
                (int r, int g, int b) = CalculadorContraste.ObtenerComponentes(c);
                return !(r >= g && g >= b);
            })
            .ToList();

        // Assert
        infractores.Should().BeEmpty("la sala nocturna usa solo tonos rojos (rojo >= verde >= azul)");
    }

    [Fact]
    public void SalaNocturna_Tokens_NingunColorEsBlancoPuro()
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(CatalogoTemas.IdSalaNocturna)!;

        // Act
        bool hayBlancoPuro = ColoresDeTokens(tema).Any(c => c.Equals("#ffffff", StringComparison.OrdinalIgnoreCase));

        // Assert
        hayBlancoPuro.Should().BeFalse();
    }

    [Fact]
    public void SalaNocturna_Tokens_NingunTokenSuperaLaLuminanciaDeUnRojoTenue()
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(CatalogoTemas.IdSalaNocturna)!;

        // Act
        double maxima = ColoresDeTokens(tema).Max(CalculadorContraste.LuminanciaRelativa);

        // Assert
        maxima.Should().BeLessThan(0.5, "un rojo tenue conserva la vision nocturna");
    }

    [Fact]
    public void Proyector_Tema_AumentaElTextoUnVeinticincoPorCiento()
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(CatalogoTemas.IdProyector)!;

        // Assert
        tema.EscalaTexto.Should().Be(1.25);
    }

    [Fact]
    public void ExportadorTemaCss_Proyector_IncluyeTamanoDeTextoYLosDemasNo()
    {
        // Arrange
        string hoja = ExportadorTemaCss.HojaDelCatalogo;
        string bloqueProyector = Regex.Match(hoja, @":root\[data-tema=""proyector""\] \{[^}]*\}").Value;
        string bloqueOscuro = Regex.Match(hoja, @":root\[data-tema=""oscuro""\] \{[^}]*\}").Value;

        // Assert
        bloqueProyector.Should().Contain("font-size: 125%;");
        bloqueOscuro.Should().NotContain("font-size");
    }

    [Fact]
    public void InformeContraste_Generar_TodosLosParesDeTodosLosTemasCumplen()
    {
        // Act
        string informe = InformeContraste.Generar(CatalogoTemas.Todos);

        // Assert
        informe.Should().NotContain("NO CUMPLE");
        informe.Should().Contain("sala-nocturna").And.Contain("proyector").And.Contain("contraste-oscuro");
    }

    [Fact]
    public void InformeContraste_Generar_GuardaElInformeEnLaCarpetaDeSalida()
    {
        // Arrange
        string ruta = Path.Combine(AppContext.BaseDirectory, "informe-contraste-temas.md");

        // Act
        File.WriteAllText(ruta, InformeContraste.Generar(CatalogoTemas.Todos));

        // Assert
        new FileInfo(ruta).Length.Should().BeGreaterThan(1000);
    }

    [Fact]
    public void Componentes_HojaDeEstilo_NoLlevaColoresFijos()
    {
        // Arrange
        string sinComentarios = Regex.Replace(RecursosTemas.Componentes, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        // Assert
        Regex.IsMatch(sinComentarios, @"#[0-9a-fA-F]{3,8}\b").Should().BeFalse("los componentes solo usan tokens");
        Regex.IsMatch(sinComentarios, @"\brgba?\(", RegexOptions.IgnoreCase).Should().BeFalse();
    }

    [Fact]
    public void Componentes_HojaDeEstilo_DefineLosTresEstados()
    {
        // Assert
        RecursosTemas.Componentes.Should().Contain(".ra-estado-vacio").And.Contain(".ra-estado-carga").And.Contain(".ra-estado-error");
    }

    [Fact]
    public void Componentes_HojaDelCatalogo_IncluyeLosComponentes()
    {
        // Assert
        ExportadorTemaCss.HojaDelCatalogo.Should().Contain(".ra-estado {");
    }

    [Fact]
    public void ScriptTemas_Resultado_IncluyeComponentesYNoDejaMarcadoresSinRellenar()
    {
        // Act
        string script = RecursosTemas.ScriptTemas;

        // Assert
        script.Should().Contain("const RaEstados").And.Contain("const RaVistaPrevia").And.Contain("const RaSimulador").And.Contain("const RaProgramacion");
        script.Should().NotContain("{{SIMULADOR_SVG}}");
    }

    [Fact]
    public void ScriptTemas_Simulador_LlevaLosFiltrosDeLasTresSimulaciones()
    {
        // Act
        string script = RecursosTemas.ScriptTemas;

        // Assert
        script.Should().Contain("ra-sim-protanopia").And.Contain("ra-sim-deuteranopia").And.Contain("ra-sim-tritanopia");
    }

    [Fact]
    public void Componentes_Script_UsaTextContentYNuncaInsertaTextosDeLaLlamadaConInnerHtml()
    {
        // Arrange
        string fuente = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src",
            "RadioAficionado.Compartido", "Temas", "Recursos", "ra-componentes.js"));

        // Assert: la unica asignacion a innerHTML es la de los filtros SVG generados por el servidor
        Regex.Matches(fuente, @"innerHTML\s*=").Count.Should().Be(1);
        fuente.Should().Contain("contenedor.innerHTML = '{{SIMULADOR_SVG}}'");
    }

    [Fact]
    public void JsonSeguro_FiltrosPermitidos_NoContienenPuntoYComaNiLlaves()
    {
        // Assert
        CatalogoTemas.FiltrosPermitidos.Values.Should().OnlyContain(v => !v.Contains(';') && !v.Contains('{') && !v.Contains('}') && !v.Contains("url("));
    }

    [Fact]
    public void JsonDeTema_Exportar_CadaCatalogoSerializaAJsonValido()
    {
        // Act
        List<JsonNode?> nodos = CatalogoTemas.Todos.Select(t => JsonNode.Parse(ArchivoTemaPropio.Exportar(t))).ToList();

        // Assert
        nodos.Should().OnlyContain(n => n != null && n["formato"]!.GetValue<string>() == "ra-tema");
    }
}
