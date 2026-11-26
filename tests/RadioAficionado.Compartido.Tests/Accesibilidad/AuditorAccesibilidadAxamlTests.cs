using FluentAssertions;
using RadioAficionado.Compartido.Accesibilidad;

namespace RadioAficionado.Compartido.Tests.Accesibilidad;

/// <summary>Reglas del auditor de vistas Avalonia.</summary>
public class AuditorAccesibilidadAxamlTests
{
    private static IReadOnlyList<string> Reglas(string axaml) =>
        AuditorAccesibilidadAxaml.Auditar("<UserControl xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" + axaml + "</UserControl>", "p.axaml")
            .Select(h => h.Regla).ToList();

    [Theory]
    [InlineData("<Button Content=\"&#9881;\" />")]
    [InlineData("<Button Command=\"{Binding X}\"><Path Data=\"M0,0\" /></Button>")]
    public void Boton_SoloConIcono_EsErrorAXA01(string axaml)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(axaml);

        // Assert
        reglas.Should().Contain("AXA01");
    }

    [Theory]
    [InlineData("<Button Content=\"Guardar\" />")]
    [InlineData("<Button Content=\"{Binding Textos[Guardar]}\" />")]
    [InlineData("<Button Content=\"X\" AutomationProperties.Name=\"Cerrar\" />")]
    [InlineData("<Button><StackPanel><TextBlock Text=\"Guardar\" /></StackPanel></Button>")]
    [InlineData("<Button><TextBlock Text=\"{Binding Etiqueta}\" /></Button>")]
    public void Boton_ConNombre_Pasa(string axaml)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(axaml);

        // Assert
        reglas.Should().NotContain("AXA01");
    }

    [Theory]
    [InlineData("<TextBox Text=\"{Binding A}\" />")]
    [InlineData("<ComboBox ItemsSource=\"{Binding A}\" />")]
    [InlineData("<NumericUpDown Value=\"1\" />")]
    public void Campo_SinNombre_EsErrorAXA02(string axaml)
    {
        // Act
        IReadOnlyList<string> reglas = Reglas(axaml);

        // Assert
        reglas.Should().Contain("AXA02");
    }

    [Fact]
    public void Campo_ConNombreOLabeledBy_Pasa()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<StackPanel><TextBox AutomationProperties.Name=\"Indicativo\" /><TextBlock x:Name=\"t\" Text=\"Banda\" /><ComboBox AutomationProperties.LabeledBy=\"{Binding #t}\" /></StackPanel>");

        // Assert
        reglas.Should().BeEmpty();
    }

    [Fact]
    public void Campo_SoloConMarcaDeAgua_EsAvisoNoError()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidadAxaml.Auditar("<TextBox xmlns=\"https://github.com/avaloniaui\" Watermark=\"Buscar\" />", "p.axaml");

        // Assert
        hallazgos.Should().ContainSingle().Which.Should().Match<HallazgoAccesibilidad>(h => h.Regla == "AXA07" && h.Gravedad == GravedadAccesibilidad.Aviso);
    }

    [Fact]
    public void Casilla_SinTextoNiNombre_EsErrorAXA03()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<CheckBox IsChecked=\"{Binding A}\" />");

        // Assert
        reglas.Should().Contain("AXA03");
    }

    [Fact]
    public void Imagen_SinNombre_EsErrorAXA04YDecorativaRawPasa()
    {
        // Act
        IReadOnlyList<string> sinNombre = Reglas("<Image Source=\"a.png\" />");
        IReadOnlyList<string> decorativa = Reglas("<Image Source=\"a.png\" AutomationProperties.AccessibilityView=\"Raw\" />");

        // Assert
        sinNombre.Should().Contain("AXA04");
        decorativa.Should().BeEmpty();
    }

    [Fact]
    public void ControlInteractivoNoEnfocable_EsErrorAXA05()
    {
        // Act
        IReadOnlyList<string> reglas = Reglas("<Button Content=\"Ok\" Focusable=\"False\" />");

        // Assert
        reglas.Should().Contain("AXA05");
    }

    [Fact]
    public void XmlMalFormado_EsErrorAXA00()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidadAxaml.Auditar("<Button>", "p.axaml");

        // Assert
        hallazgos.Should().ContainSingle().Which.Regla.Should().Be("AXA00");
    }

    [Fact]
    public void Hallazgo_IndicaLaLinea()
    {
        // Act
        IReadOnlyList<HallazgoAccesibilidad> hallazgos = AuditorAccesibilidadAxaml.Auditar("<StackPanel xmlns=\"https://github.com/avaloniaui\">\n\n<Button />\n</StackPanel>", "p.axaml");

        // Assert
        hallazgos.Should().ContainSingle().Which.Linea.Should().Be(3);
    }
}
