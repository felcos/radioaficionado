using System.Globalization;
using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>Reglas de diseno, i18n y accesibilidad de las pantallas de la pestana "Mas" y de los textos nuevos.</summary>
public sealed partial class VistasMasTests
{
    private static readonly string[] Vistas =
    {
        "MasMobile.axaml", "PanelEstacionMobile.axaml", "PanelEmergenciasMobile.axaml", "PanelServiciosLineaMobile.axaml", "ConsultaRapidaMobile.axaml",
        "AjustesMobile.axaml", "VentanaPrincipalMobile.axaml"
    };

    private static string Mobile()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
        {
            d = d.Parent;
        }

        return Path.Combine(d!.FullName, "src", "RadioAficionado.Mobile");
    }

    private static string Vista(string nombre) => File.ReadAllText(Path.Combine(Mobile(), "Vistas", nombre));

    [GeneratedRegex(@"<TextBlock[^>]*?\sText=""([^""{][^""]*)""")]
    private static partial Regex TextoFijo();

    [GeneratedRegex(@"<(?:Button|ToggleButton|ComboBox|TextBox|Slider)(?![\w.])[^>]*?>", RegexOptions.Singleline)]
    private static partial Regex ControlTactil();

    [GeneratedRegex(@"<(?:Button|ToggleButton)(?![\w.])[^>]*?>", RegexOptions.Singleline)]
    private static partial Regex Boton();

    [GeneratedRegex(@"Textos\[([\w\.\-]+)\]")]
    private static partial Regex ClaveEnVista();

    [GeneratedRegex(@"Textos(?:\[""([\w\.\-]+)""\]|\.Formato\(""([\w\.\-]+)"")")]
    private static partial Regex ClaveEnCodigo();

    [Fact]
    public void VistasMas_NoLlevanTextoVisibleFijoNiColoresFijos()
    {
        // Act
        List<string> infracciones = new();
        foreach (string nombre in Vistas)
        {
            string xaml = Vista(nombre);
            foreach (Match m in TextoFijo().Matches(xaml))
            {
                string v = m.Groups[1].Value;
                if (!Regex.IsMatch(v, @"^(&#x[0-9A-Fa-f]+;\s*)+$"))
                {
                    infracciones.Add($"{nombre}: {v}");
                }
            }

            foreach (Match m in Regex.Matches(xaml, @"(?<![&\w])#[0-9A-Fa-f]{3,8}\b|\b(?:Background|Foreground|BorderBrush)=""(?!\{|Transparent"")[A-Za-z]+"""))
            {
                infracciones.Add($"{nombre}: {m.Value}");
            }
        }

        // Assert
        infracciones.Should().BeEmpty();
    }

    [Fact]
    public void VistasMas_ControlesTactilesMidenAlMenos44()
    {
        // Act
        List<string> pequenos = new();
        foreach (string nombre in Vistas)
        {
            foreach (Match m in ControlTactil().Matches(Vista(nombre)))
            {
                Match altura = Regex.Match(m.Value, @"MinHeight=""([^""]+)""");
                bool ok = altura.Success && (altura.Groups[1].Value.StartsWith('{') || double.Parse(altura.Groups[1].Value, CultureInfo.InvariantCulture) >= 44);
                if (!ok)
                {
                    pequenos.Add($"{nombre}: {m.Value[..Math.Min(90, m.Value.Length)]}");
                }
            }
        }

        // Assert
        pequenos.Should().BeEmpty();
    }

    [Fact]
    public void VistasMas_BotonesYCamposTienenNombreParaElLectorDePantalla()
    {
        // Act
        List<string> sinNombre = new();
        foreach (string nombre in Vistas)
        {
            foreach (Match m in Boton().Matches(Vista(nombre)))
            {
                bool traducido = Regex.IsMatch(m.Value, @"\sContent=""\{Binding Textos\[") && !Regex.IsMatch(m.Value, @"\sContent=""[^{]");
                if (!m.Value.Contains("AutomationProperties.Name", StringComparison.Ordinal) && !traducido)
                {
                    sinNombre.Add($"{nombre}: {m.Value[..Math.Min(90, m.Value.Length)]}");
                }
            }

            foreach (Match m in Regex.Matches(Vista(nombre), @"<(?:TextBox|ComboBox)(?![\w.])[^>]*?>", RegexOptions.Singleline))
            {
                if (!m.Value.Contains("AutomationProperties.Name", StringComparison.Ordinal))
                {
                    sinNombre.Add($"{nombre}: {m.Value[..Math.Min(90, m.Value.Length)]}");
                }
            }
        }

        // Assert
        sinNombre.Should().BeEmpty();
    }

    [Fact]
    public void VistasMas_ElEstadoDeErrorYExitoLlevaIconoNoSoloColor()
    {
        // Act
        List<string> sinIcono = new();
        foreach (string nombre in Vistas.Where(v => v != "AjustesMobile.axaml" && v != "VentanaPrincipalMobile.axaml" && v != "MasMobile.axaml"))
        {
            foreach (Match m in Regex.Matches(Vista(nombre), @"<TextBlock[^>]*Foreground=""\{DynamicResource Tema(?:ErrorTexto|CorrectoTexto)\}""[^>]*>", RegexOptions.Singleline))
            {
                if (!m.Value.Contains("StringFormat='&#x", StringComparison.Ordinal))
                {
                    sinIcono.Add($"{nombre}: {m.Value[..Math.Min(90, m.Value.Length)]}");
                }
            }
        }

        // Assert
        sinIcono.Should().BeEmpty("el estado no depende solo del color");
    }

    [Fact]
    public void VistasMas_TodasLasClavesUsadasExistenEnEspanolEIngles()
    {
        // Act
        List<string> faltan = new();
        foreach (string nombre in Vistas)
        {
            foreach (string clave in ClaveEnVista().Matches(Vista(nombre)).Select(m => m.Groups[1].Value).Distinct())
            {
                if (string.IsNullOrWhiteSpace(TextosMovil.De(clave, "es")) || string.IsNullOrWhiteSpace(TextosMovil.De(clave, "en")))
                {
                    faltan.Add($"{nombre}: {clave}");
                }
            }
        }

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void CodigoDeLosViewModelsNuevos_UsaSoloClavesQueExisten()
    {
        // Arrange
        string[] archivos =
        {
            "PanelEstacionMobileViewModel.cs", "PanelEmergenciasMobileViewModel.cs", "PanelServiciosLineaMobileViewModel.cs", "ConsultaRapidaMobileViewModel.cs", "MasMobileViewModel.cs"
        };

        // Act
        List<string> faltan = new();
        foreach (string archivo in archivos)
        {
            string texto = File.ReadAllText(Path.Combine(Mobile(), "ViewModels", archivo));
            foreach (Match m in ClaveEnCodigo().Matches(texto))
            {
                string clave = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (TextosMovil.De(clave, "es") is null || TextosMovil.De(clave, "en") is null)
                {
                    faltan.Add($"{archivo}: {clave}");
                }
            }
        }

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void ClavesDinamicas_RolesYEstadosDeMiembroTienenTexto()
    {
        // Assert
        foreach (string rol in new[] { "propietario", "operador", "invitado", "soloescucha", "personalizado" })
        {
            TextosMovil.De("estacion.rol." + rol, "es").Should().NotBeNull(rol);
            TextosMovil.De("estacion.rol." + rol, "en").Should().NotBeNull(rol);
        }

        foreach (string estado in new[] { "pendiente", "activo", "suspendido", "revocado", "caducado" })
        {
            TextosMovil.De("estacion.miembro." + estado, "es").Should().NotBeNull(estado);
            TextosMovil.De("estacion.miembro." + estado, "en").Should().NotBeNull(estado);
        }

        foreach (EstadoMensajeCola estado in Enum.GetValues<EstadoMensajeCola>())
        {
            TextosMovil.De("emerg.estado." + estado.ToString().ToLowerInvariant(), "en").Should().NotBeNull(estado.ToString());
        }
    }

    [Fact]
    public void TextosMovil_ParidadEsEn_TodasLasClavesTienenAmbosIdiomasYLosMismosMarcadores()
    {
        // Act
        List<string> problemas = new();
        foreach (string clave in TextosMovil.Claves)
        {
            string? es = TextosMovil.De(clave, "es");
            string? en = TextosMovil.De(clave, "en");
            if (string.IsNullOrWhiteSpace(es) || string.IsNullOrWhiteSpace(en))
            {
                problemas.Add($"{clave}: texto vacio");
                continue;
            }

            string[] marcadoresEs = Regex.Matches(es, @"\{\d+\}").Select(m => m.Value).OrderBy(x => x).ToArray();
            string[] marcadoresEn = Regex.Matches(en, @"\{\d+\}").Select(m => m.Value).OrderBy(x => x).ToArray();
            if (!marcadoresEs.SequenceEqual(marcadoresEn))
            {
                problemas.Add($"{clave}: marcadores distintos");
            }
        }

        // Assert
        problemas.Should().BeEmpty();
    }

    [Fact]
    public void Codigo_DeLasPantallasNuevas_NoUsaVarNiRegistraSecretos()
    {
        // Act
        List<string> infracciones = new();
        string[] archivos = { "ApiMovil.cs", "EstacionMovil.cs", "EmergenciasMovil.cs", "ServiciosLineaMovil.cs", "TextosMasMovil.cs" };
        IEnumerable<string> rutas = archivos.Select(a => Path.Combine(Mobile(), "Remoto", a))
            .Concat(Directory.EnumerateFiles(Path.Combine(Mobile(), "ViewModels"), "*.cs"));
        foreach (string ruta in rutas)
        {
            string texto = File.ReadAllText(ruta);
            if (Regex.IsMatch(texto, @"(?<![\w.])var\s+\w+\s*="))
            {
                infracciones.Add(Path.GetFileName(ruta) + ": var");
            }

            if (Regex.IsMatch(texto, @"_logger\.Log\w+\([^;]*(?i:contrasena|password|token|credencial|ticket)"))
            {
                infracciones.Add(Path.GetFileName(ruta) + ": log con secretos");
            }
        }

        // Assert
        infracciones.Should().BeEmpty();
    }

    [Fact]
    public void Ventana_TieneLaPestanaMasConsuNavegacionYElZoomDeAccesibilidad()
    {
        // Act
        string xaml = Vista("VentanaPrincipalMobile.axaml");

        // Assert
        xaml.Should().Contain("NavegarAMasCommand").And.Contain("vistas:MasMobile").And.Contain("LayoutTransformControl").And.Contain("EscalaInterfaz");
        Regex.Matches(xaml, @"<TabItem>").Count.Should().Be(8);
    }
}
