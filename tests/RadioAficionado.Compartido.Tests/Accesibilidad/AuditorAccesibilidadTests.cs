using FluentAssertions;
using RadioAficionado.Compartido.Accesibilidad;

namespace RadioAficionado.Compartido.Tests.Accesibilidad;

/// <summary>Reglas del auditor estatico de accesibilidad: cada regla detecta el defecto y deja pasar el marcado correcto.</summary>
public class AuditorAccesibilidadTests
{
    private static IReadOnlyList<string> Reglas(string html) =>
        AuditorAccesibilidad.AuditarVista(html, "prueba.cshtml").Select(h => h.Regla).ToList();

    [Fact]
    public void Imagen_SinAlt_EsErrorAX01()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<img src=\"a.png\">");

        // Assert
        reglas.Should().Contain("AX01");
    }

    [Fact]
    public void Imagen_ConAltVacioDecorativo_Pasa()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<img src=\"a.png\" alt=\"\">");

        // Assert
        reglas.Should().BeEmpty();
    }

    [Theory]
    [InlineData("<button>&#9776;</button>")]
    [InlineData("<button><span class=\"icono\">&times;</span></button>")]
    [InlineData("<button></button>")]
    public void Boton_SoloConSimbolos_EsErrorAX02(string html)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(html);

        // Assert
        reglas.Should().Contain("AX02");
    }

    [Theory]
    [InlineData("<button>Guardar</button>")]
    [InlineData("<button aria-label=\"Cerrar\">&times;</button>")]
    [InlineData("<button title=\"Cerrar\">&times;</button>")]
    [InlineData("<button>@L[\"Clave\"]</button>")]
    [InlineData("<button><img src=\"a.png\" alt=\"Cerrar\"></button>")]
    public void Boton_ConNombre_Pasa(string html)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(html);

        // Assert
        reglas.Should().NotContain("AX02");
    }

    [Fact]
    public void Enlace_SinTextoNiEtiqueta_EsErrorAX03()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<a href=\"/x\"><i class=\"bi\"></i></a>");

        // Assert
        reglas.Should().Contain("AX03");
    }

    [Theory]
    [InlineData("<input type=\"text\" id=\"a\">")]
    [InlineData("<select id=\"a\"><option>1</option></select>")]
    [InlineData("<textarea></textarea>")]
    [InlineData("<input type=\"number\" id=\"a\"><label>Otra</label>")]
    public void Control_SinEtiqueta_EsErrorAX04(string html)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(html);

        // Assert
        reglas.Should().Contain("AX04");
    }

    [Theory]
    [InlineData("<label for=\"a\">Nombre</label><input type=\"text\" id=\"a\">")]
    [InlineData("<input type=\"text\" aria-label=\"Nombre\">")]
    [InlineData("<label>Nombre <input type=\"text\"></label>")]
    [InlineData("<input type=\"text\" aria-labelledby=\"t\"><span id=\"t\">Nombre</span>")]
    [InlineData("<input type=\"hidden\" name=\"x\">")]
    [InlineData("<input type=\"file\" id=\"f\" hidden>")]
    [InlineData("<input type=\"submit\" value=\"Enviar\">")]
    [InlineData("<input type=\"checkbox\" id=\"c\" /><label for=\"c\">Activar</label>")]
    public void Control_ConEtiqueta_Pasa(string html)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(html);

        // Assert
        reglas.Should().NotContain("AX04");
    }

    [Fact]
    public void Control_SoloConPlaceholder_EsAvisoNoError()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidad.AuditarVista("<input type=\"text\" placeholder=\"Buscar\">", "p.cshtml");

        // Assert
        hallazgos.Should().ContainSingle().Which.Should().Match<HallazgoAccesibilidad>(h => h.Regla == "AX18" && h.Gravedad == GravedadAccesibilidad.Aviso);
    }

    [Fact]
    public void TabindexPositivo_EsErrorAX05()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<div tabindex=\"3\">x</div>");

        // Assert
        reglas.Should().Contain("AX05");
    }

    [Fact]
    public void DivConOnclickSinRolNiTabindex_EsErrorAX06()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<div onclick=\"x()\">Pulsa</div>");

        // Assert
        reglas.Should().Contain("AX06");
    }

    [Fact]
    public void RolBotonSinTabindex_EsErrorAX14()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<span role=\"button\">x</span>");

        // Assert
        reglas.Should().Contain("AX14");
    }

    [Fact]
    public void TablaSinCabecera_EsErrorAX07()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<table><tr><td>a</td></tr></table>");

        // Assert
        reglas.Should().Contain("AX07");
    }

    [Fact]
    public void TablaConCabeceraOLayoutExplicito_Pasa()
    {
        // Act
        IReadOnlyList<string> conTh = Reglas("<table><thead><tr><th scope=\"col\">A</th></tr></thead><tbody><tr><td>1</td></tr></tbody></table>");
        IReadOnlyList<string> layout = Reglas("<table role=\"presentation\"><tr><td>1</td></tr></table>");

        // Assert
        conTh.Should().BeEmpty();
        layout.Should().BeEmpty();
    }

    [Fact]
    public void TablaRellenaPorScript_SinNombre_EsErrorYConNombreEsAviso()
    {
        // Act
        IReadOnlyList<string> sinNombre = Reglas("<table><tbody id=\"x\"></tbody></table>");
        IReadOnlyList<string> conNombre = Reglas("<table aria-label=\"Estado\"><tbody id=\"x\"></tbody></table>");

        // Assert
        sinNombre.Should().Contain("AX07");
        conNombre.Should().Equal("AX19");
    }

    [Fact]
    public void Lienzo_SinEquivalente_EsErrorAX08()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<canvas id=\"g\"></canvas>");

        // Assert
        reglas.Should().Contain("AX08");
    }

    [Theory]
    [InlineData("<canvas id=\"g\" role=\"img\" aria-label=\"Grafico de bandas\"></canvas>")]
    [InlineData("<canvas id=\"g\">Tabla alternativa con los datos</canvas>")]
    public void Lienzo_ConEquivalente_Pasa(string html)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(html);

        // Assert
        reglas.Should().BeEmpty();
    }

    [Fact]
    public void IframeSinTitle_EsErrorAX09()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<iframe src=\"/x\"></iframe>");

        // Assert
        reglas.Should().Contain("AX09");
    }

    [Fact]
    public void ZoomBloqueado_EsErrorAX13()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<meta name=\"viewport\" content=\"width=device-width, user-scalable=no\">");

        // Assert
        reglas.Should().Contain("AX13");
    }

    [Fact]
    public void ControlEnfocableConAriaHidden_EsErrorAX15()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<button aria-hidden=\"true\">Ok</button>");

        // Assert
        reglas.Should().Contain("AX15");
    }

    [Fact]
    public void IconoDecorativoConAriaHidden_NoSeAudita()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<span aria-hidden=\"true\" onclick=\"x()\"></span>");

        // Assert
        reglas.Should().BeEmpty();
    }

    [Fact]
    public void DisenoComun_SinMainNiSalto_EsErrorAX11YAX12()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<html lang=\"es\"><body>@RenderBody()</body></html>");

        // Assert
        reglas.Should().Contain(new[] { "AX11", "AX12" });
    }

    [Fact]
    public void DisenoComun_ConMainYSalto_Pasa()
    {
        // Arrange
        const string Diseno = "<html lang=\"es\"><body><a href=\"#c\">Saltar</a><nav aria-label=\"Principal\"></nav><main id=\"c\">@RenderBody()</main></body></html>";

        // Act
        IReadOnlyList<string> reglas = Reglas(Diseno);

        // Assert
        reglas.Should().BeEmpty();
    }

    [Fact]
    public void HtmlSinLang_EsErrorAX10()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<html><body></body></html>");

        // Assert
        reglas.Should().Contain("AX10");
    }

    [Fact]
    public void ComentariosYScripts_NoGeneranFalsosPositivos()
    {
        // Arrange
        const string Html = "@* <button></button> *@\n<!-- <img src=\"a\"> -->\n<script>const h = '<button></button><input type=\"text\">';</script>";

        // Act
        IReadOnlyList<string> reglas = Reglas(Html);

        // Assert
        reglas.Should().BeEmpty();
    }

    [Fact]
    public void Hallazgo_IndicaLaLineaCorrecta()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidad.AuditarVista("<div>\n\n<button></button>\n</div>", "p.cshtml");

        // Assert
        hallazgos.Should().ContainSingle().Which.Linea.Should().Be(3);
    }

    [Fact]
    public void Css_EliminarOutlineSinSustituto_EsErrorCSS01()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidad.AuditarEstilos(".campo:focus { outline: none; }", "p.css");

        // Assert
        hallazgos.Should().ContainSingle().Which.Regla.Should().Be("CSS01");
    }

    [Theory]
    [InlineData(".campo:focus { outline: none; box-shadow: 0 0 0 2px var(--tema-foco); }")]
    [InlineData(".campo { outline: none; }\n.campo:focus-visible { outline: 2px solid var(--tema-foco); }")]
    [InlineData("main[tabindex=\"-1\"]:focus { outline: none; }")]
    public void Css_OutlineConSustituto_Pasa(string css)
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidad.AuditarEstilos(css, "p.css");

        // Assert
        hallazgos.Should().BeEmpty();
    }

    [Fact]
    public void Css_ObjetivoTactilPequeno_EsAvisoCSS02()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidad.AuditarEstilos(".btn-mini { height: 16px; }\nbutton.cerrar { min-width: 12px; }", "p.css");

        // Assert
        hallazgos.Should().OnlyContain(h => h.Regla == "CSS02" && h.Gravedad == GravedadAccesibilidad.Aviso);
        hallazgos.Should().HaveCount(2);
    }

    [Fact]
    public void Css_TextoFijoMuyPequeno_EsAvisoCSS03()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidad.AuditarEstilos(".nota { font-size: 9px; }", "p.css");

        // Assert
        hallazgos.Should().ContainSingle().Which.Regla.Should().Be("CSS03");
    }
}
