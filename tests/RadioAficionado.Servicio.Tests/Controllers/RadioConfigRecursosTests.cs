using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Pruebas de la pantalla de radio (Fase 5): paridad de textos es/en, uso correcto de las claves en el JavaScript,
/// reglas de seguridad y estilo de los ficheros web y sincronia de las copias compartidas entre la app de casa y la Web.
/// </summary>
public sealed class RadioConfigRecursosTests
{
    private static string Raiz()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    private static string Leer(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz() }.Concat(partes).ToArray()));

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);
    }

    private static readonly string[] _jsDeLaPantalla =
    {
        "src/RadioAficionado.Servicio/wwwroot/js/radioConfigUi.js",
        "src/RadioAficionado.Servicio/wwwroot/js/radioLocal.js",
        "src/RadioAficionado.Web/wwwroot/js/controlRadio.js"
    };

    [Fact]
    public void RecursosDeRadio_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Act
        HashSet<string> es = Recursos("es").Keys.Where(k => k.StartsWith("Rig_") || k is "Nav_Radio" or "Titulo_Radio").ToHashSet();
        HashSet<string> en = Recursos("en").Keys.Where(k => k.StartsWith("Rig_") || k is "Nav_Radio" or "Titulo_Radio").ToHashSet();

        // Assert
        es.Should().NotBeEmpty();
        en.Should().BeEquivalentTo(es);
    }

    [Fact]
    public void ClavesRig_CoincideConLasClavesRigDeLosRecursos()
    {
        // Act: los recursos pueden tener otras claves Rig_ anteriores (pantalla de operacion); todas las de la lista deben existir en ambos idiomas.
        HashSet<string> es = Recursos("es").Keys.ToHashSet();
        HashSet<string> en = Recursos("en").Keys.ToHashSet();

        // Assert
        ClavesRig.Todas.Should().OnlyHaveUniqueItems();
        ClavesRig.Todas.Should().BeSubsetOf(es);
        ClavesRig.Todas.Should().BeSubsetOf(en);
        ClavesRig.Todas.Count.Should().BeGreaterThan(150);
    }

    [Fact]
    public void RecursosDeRadio_NingunTextoEstaVacioNiSinTraducir()
    {
        // Act
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        foreach (string clave in ClavesRig.Todas)
        {
            es[clave].Should().NotBeNullOrWhiteSpace(clave);
            en[clave].Should().NotBeNullOrWhiteSpace(clave);
        }

        // Los textos con marcadores {0}, {1} deben tener los mismos marcadores en los dos idiomas.
        foreach (string clave in ClavesRig.Todas)
        {
            Regex.Matches(es[clave], @"\{\d+\}").Select(m => m.Value).OrderBy(x => x)
                .Should().Equal(Regex.Matches(en[clave], @"\{\d+\}").Select(m => m.Value).OrderBy(x => x), $"marcadores de {clave}");
        }
    }

    [Fact]
    public void ElJavaScript_SoloUsaClavesQueExistenEnLosRecursos()
    {
        // Arrange
        HashSet<string> existentes = Recursos("es").Keys.ToHashSet();
        Regex literal = new(@"['""](Rig_[A-Za-z0-9_]+)['""]");
        string[] prefijosDinamicos =
        {
            "Rig_Estado_", "Rig_MotorEstado_", "Rig_Catalogo_", "Rig_Paridad_", "Rig_Flujo_", "Rig_Linea_", "Rig_Ptt_", "Rig_Split_",
            "Rig_Estab_", "Rig_Perfil_Origen_", "Rig_Conexion_", "Rig_Aud_Columna_", "Rig_Ptt_Col_", "Rig_Ptt_Causa_", "Rig_Ptt_Estado_"
        };

        // Act
        List<string> faltan = new();
        foreach (string ruta in _jsDeLaPantalla)
        {
            foreach (Match m in literal.Matches(Leer(ruta.Split('/'))))
            {
                string clave = m.Groups[1].Value;
                bool esPrefijo = prefijosDinamicos.Contains(clave);
                if (!esPrefijo && !existentes.Contains(clave))
                {
                    faltan.Add($"{ruta}: {clave}");
                }
            }
        }

        // Assert
        faltan.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Rig_Estado_", new[] { "Desconectado", "Conectando", "Conectado", "Error" })]
    [InlineData("Rig_MotorEstado_", new[] { "Detenido", "Arrancando", "Funcionando", "Reiniciando", "NoDisponible" })]
    [InlineData("Rig_Catalogo_", new[] { "Motor", "CopiaLocal", "Respaldo" })]
    [InlineData("Rig_Paridad_", new[] { "Ninguna", "Impar", "Par", "Marca", "Espacio" })]
    [InlineData("Rig_Flujo_", new[] { "Ninguno", "Hardware", "Software" })]
    [InlineData("Rig_Linea_", new[] { "SinCambio", "Alta", "Baja" })]
    [InlineData("Rig_Ptt_", new[] { "Cat", "Dtr", "Rts", "Vox", "TarjetaCm108", "PinGpio" })]
    [InlineData("Rig_Ptt_Col_", new[] { "Inicio", "Duracion", "Metodo", "Origen", "Causa" })]
    [InlineData("Rig_Ptt_Estado_", new[] { "Compatible", "NoVerificado", "Inaccesible", "Libre", "Transmitiendo" })]
    [InlineData("Rig_Split_", new[] { "Ninguno", "Radio", "Simulado" })]
    [InlineData("Rig_Estab_", new[] { "Estable", "Beta", "Alfa", "SinProbar", "Desconocida" })]
    [InlineData("Rig_Perfil_Origen_", new[] { "Local", "Remoto", "Importado", "Migrado" })]
    [InlineData("Rig_Conexion_", new[] { "Hamlib", "CatNativo", "RigctldExterno" })]
    [InlineData("Rig_Aud_Columna_", new[] { "Hora", "Usuario", "Accion", "Resultado", "Detalle" })]
    public void LasClavesDinamicas_ExistenParaTodosLosValoresDelDominio(string prefijo, string[] valores)
    {
        // Arrange
        HashSet<string> existentes = Recursos("es").Keys.ToHashSet();

        // Assert
        foreach (string valor in valores)
        {
            existentes.Should().Contain(prefijo + valor);
        }
    }

    [Fact]
    public void LasCausasDeLiberacionDelPtt_TienenTextoEnLosDosIdiomasYLasConoceElJavaScript()
    {
        // Arrange
        HashSet<string> es = Recursos("es").Keys.ToHashSet();
        HashSet<string> en = Recursos("en").Keys.ToHashSet();
        string ui = Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", "radioConfigUi.js");

        // Assert
        foreach (string causa in Enum.GetNames<RadioAficionado.Dominio.ControlRig.MotivoLiberacionPtt>())
        {
            es.Should().Contain("Rig_Ptt_Causa_" + causa);
            en.Should().Contain("Rig_Ptt_Causa_" + causa);
            ui.Should().Contain($"'{causa}'");
        }
    }

    [Fact]
    public void LosTiposDeAvisoDelPtt_TienenTextoEnLosDosIdiomasYLosConoceElJavaScript()
    {
        // Arrange
        HashSet<string> es = Recursos("es").Keys.ToHashSet();
        string ui = Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", "radioConfigUi.js");

        // Assert
        foreach (string tipo in Enum.GetNames<RadioAficionado.Dominio.ControlRig.TipoAvisoPtt>())
        {
            ui.Should().Contain(tipo + ":");
        }

        es.Should().Contain("Rig_Ptt_Aviso_Limite");
    }

    [Fact]
    public void LosValoresDeLosEnumeradosDelDominio_CoincidenConLosQueUsaElJavaScript()
    {
        // Arrange
        string ui = Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", "radioConfigUi.js");

        // Assert
        foreach (string nombre in Enum.GetNames<RadioAficionado.Dominio.ControlRig.ParidadSerie>())
        {
            ui.Should().Contain($"'{nombre}'");
        }

        foreach (string nombre in Enum.GetNames<RadioAficionado.Dominio.ControlRig.ControlFlujoSerie>())
        {
            ui.Should().Contain($"'{nombre}'");
        }

        foreach (string nombre in Enum.GetNames<RadioAficionado.Dominio.ControlRig.MetodoPttPerfil>())
        {
            ui.Should().Contain($"'{nombre}'");
        }

        foreach (string nombre in Enum.GetNames<RadioAficionado.Dominio.ControlRig.ModoSplit>())
        {
            ui.Should().Contain($"'{nombre}'");
        }

        foreach (string nombre in Enum.GetNames<RadioAficionado.Dominio.ControlRig.EstadoLineaSerie>())
        {
            ui.Should().Contain($"'{nombre}'");
        }
    }

    [Fact]
    public void LosBaudiosDeLaPantalla_SonLosDeLaListaBlancaDelValidador()
    {
        // Arrange
        string ui = Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", "radioConfigUi.js");
        Match m = Regex.Match(ui, @"const BAUDIOS = \[(.*?)\];");

        // Act
        int[] enPantalla = m.Groups[1].Value.Split(',').Select(x => int.Parse(x.Trim())).ToArray();

        // Assert
        enPantalla.Should().BeEquivalentTo(RadioAficionado.Aplicacion.ControlRig.ValidadorPerfilRadio.BaudiosPermitidos);
    }

    // ---------------------------------------------------------------- Web: textos y transporte

    [Fact]
    public void RadioTextosDeLaWeb_TienenLasMismasClavesQueLosRecursosEnLosDosIdiomas()
    {
        // Arrange
        string js = Leer("src", "RadioAficionado.Web", "wwwroot", "js", "radioTextos.js");
        int corteEn = js.IndexOf("\"en\": {", StringComparison.Ordinal);
        Regex clave = new("\"(Rig_[A-Za-z0-9_]+)\":");

        // Act
        HashSet<string> es = clave.Matches(js[..corteEn]).Select(m => m.Groups[1].Value).ToHashSet();
        HashSet<string> en = clave.Matches(js[corteEn..]).Select(m => m.Groups[1].Value).ToHashSet();

        // Assert
        es.Should().BeEquivalentTo(ClavesRig.Todas);
        en.Should().BeEquivalentTo(ClavesRig.Todas);
    }

    [Fact]
    public void ElTransporteRemoto_UsaLosValoresNumericosRealesDeTipoComandoRig()
    {
        // Arrange
        string js = Leer("src", "RadioAficionado.Web", "wwwroot", "js", "controlRadio.js");

        // Assert: cada "Nombre: N" del mapa TIPOS coincide con el enumerado.
        MatchCollection pares = Regex.Matches(js.Substring(js.IndexOf("const TIPOS", StringComparison.Ordinal), 500), @"([A-Za-z]+): (\d+)");
        pares.Should().NotBeEmpty();
        foreach (Match par in pares)
        {
            ((int)Enum.Parse<TipoComandoRig>(par.Groups[1].Value)).Should().Be(int.Parse(par.Groups[2].Value), par.Groups[1].Value);
        }
    }

    [Fact]
    public void ElControlRemotoActual_UsaLosValoresNumericosRealesYLaFormaRealDelComando()
    {
        // Arrange
        string js = Leer("src", "RadioAficionado.Web", "wwwroot", "js", "controlRemoto.js");
        int inicio = js.IndexOf("const tipoMap", StringComparison.Ordinal);

        // Assert
        foreach (Match par in Regex.Matches(js.Substring(inicio, 600), @"'([A-Za-z]+)': (\d+)"))
        {
            ((int)Enum.Parse<TipoComandoRig>(par.Groups[1].Value)).Should().Be(int.Parse(par.Groups[2].Value), par.Groups[1].Value);
        }

        js.Should().Contain("fechaCreacion", "la forma real de ComandoRemotoRig");
        js.Should().Contain("payload: (payload === null || payload === undefined) ? {} : { valor: String(payload) }");
        js.Should().Contain("LatidoPtt");
    }

    [Fact]
    public void ElOrdenDeTipoComandoRig_NoSeRenumera()
    {
        // Assert: los 10 originales conservan su valor y los nuevos se anaden al final.
        ((int)TipoComandoRig.CambiarFrecuencia).Should().Be(0);
        ((int)TipoComandoRig.CambiarSplit).Should().Be(9);
        ((int)TipoComandoRig.ListarCatalogo).Should().Be(10);
        ((int)TipoComandoRig.ProponerPerfil).Should().Be(21);
        Enum.GetNames<TipoComandoRig>().Should().NotContain(n => n.Contains("Aprobar", StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------- seguridad y estilo de los ficheros web

    [Fact]
    public void ElJavaScriptDeLaPantalla_NoUsaInnerHtmlNiEvalNiDocumentWrite()
    {
        foreach (string ruta in _jsDeLaPantalla)
        {
            string js = Leer(ruta.Split('/'));
            js.Should().NotContain("innerHTML", ruta);
            js.Should().NotContain("outerHTML", ruta);
            js.Should().NotContain("insertAdjacentHTML", ruta);
            js.Should().NotContain("eval(", ruta);
            js.Should().NotContain("document.write", ruta);
            js.Should().NotContain("new Function", ruta);
            js.Should().StartWith("'use strict';", ruta);
        }
    }

    [Fact]
    public void ElJavaScriptDeLaPantalla_NoUsaVarNiColoresFijos()
    {
        foreach (string ruta in _jsDeLaPantalla.Append("src/RadioAficionado.Servicio/wwwroot/css/radioConfig.css"))
        {
            string contenido = Leer(ruta.Split('/'));
            Regex.IsMatch(contenido, @"(?<![A-Za-z0-9_&])#[0-9a-fA-F]{3,8}\b(?![A-Za-z0-9_-])").Should().BeFalse($"{ruta} no debe llevar colores hexadecimales fijos");
            Regex.IsMatch(contenido, @"\b(rgb|rgba|hsl|hsla)\(").Should().BeFalse($"{ruta} no debe llevar colores rgb/hsl fijos");
            Regex.IsMatch(contenido, @"(?m)^\s*var\s+\w+").Should().BeFalse($"{ruta} usa const o let, nunca var");
        }
    }

    [Fact]
    public void LasCopiasCompartidasEntreLaAppDeCasaYLaWeb_SonIdenticas()
    {
        Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", "radioConfigUi.js")
            .Should().Be(Leer("src", "RadioAficionado.Web", "wwwroot", "js", "radioConfigUi.js"));
        Leer("src", "RadioAficionado.Servicio", "wwwroot", "css", "radioConfig.css")
            .Should().Be(Leer("src", "RadioAficionado.Web", "wwwroot", "css", "radioConfig.css"));
    }

    [Fact]
    public void ElEstadoNuncaVaSoloPorColor_ElCssYElJsLlevanIconosYTexto()
    {
        string ui = Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", "radioConfigUi.js");
        ui.Should().Contain("ICONOS");
        ui.Should().Contain("'⏳ '", "el perfil pendiente lleva icono ademas de texto");
        ui.Should().Contain("aria-live");
        ui.Should().Contain("aria-invalid");
        Leer("src", "RadioAficionado.Servicio", "wwwroot", "css", "radioConfig.css").Should().Contain("prefers-reduced-motion");
    }
}
