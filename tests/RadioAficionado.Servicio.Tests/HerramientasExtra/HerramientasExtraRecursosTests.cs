using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.HerramientasExtra;

/// <summary>
/// i18n de las herramientas extra: paridad es/en, claves del script y de las vistas, codigos de error del servidor, valores de las
/// calculadoras y marcadores de sustitucion.
/// </summary>
public sealed class HerramientasExtraRecursosTests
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

    private static Dictionary<string, string> Recursos(string cultura, string recurso = "RecursoHerramientasExtra")
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"{recurso}.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    private static string Leer(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz() }.Concat(partes).ToArray()));

    private static IEnumerable<string> FuentesDeLaFuncion()
    {
        string src = Path.Combine(Raiz(), "src");
        foreach (string carpeta in new[] { "RadioAficionado.Dominio", "RadioAficionado.Aplicacion", "RadioAficionado.Infraestructura" })
        {
            foreach (string f in Directory.EnumerateFiles(Path.Combine(src, carpeta, "HerramientasExtra"), "*.cs"))
            {
                yield return File.ReadAllText(f);
            }
        }

        yield return File.ReadAllText(Path.Combine(src, "RadioAficionado.Servicio", "Controllers", "HerramientasExtraApiController.cs"));
    }

    private static readonly string[] VistasPropias = { "Calculadoras", "Memorias", "MemoriasImprimir", "HerramientasExternas" };
    private static readonly string[] ScriptsPropios = { "hxComun.js", "calculadoras.js", "memorias.js", "memoriasImprimir.js", "herramientasExternas.js" };

    [Fact]
    public void Recursos_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Act
        HashSet<string> es = Recursos("es").Keys.ToHashSet();
        HashSet<string> en = Recursos("en").Keys.ToHashSet();

        // Assert
        es.Should().HaveCountGreaterThan(300);
        en.Should().BeEquivalentTo(es);
    }

    [Fact]
    public void ClavesHerramientasExtra_CoincidenConLasClavesDeLosRecursos()
    {
        // Act / Assert
        ClavesHerramientasExtra.Todas.Should().BeEquivalentTo(Recursos("es").Keys);
    }

    [Fact]
    public void Textos_NingunoVacioLosMarcadoresCoincidenYLasFrasesSeTraducen()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> vacios = es.Where(p => string.IsNullOrWhiteSpace(p.Value) || string.IsNullOrWhiteSpace(en[p.Key])).Select(p => p.Key).ToList();
        List<string> marcadoresDistintos = es
            .Where(p => !marcador.Matches(p.Value).Select(m => m.Value).OrderBy(x => x).SequenceEqual(marcador.Matches(en[p.Key]).Select(m => m.Value).OrderBy(x => x)))
            .Select(p => p.Key).ToList();
        List<string> sinTraducir = es.Where(p => p.Value.Split(' ').Length >= 6 && en[p.Key] == p.Value).Select(p => p.Key).ToList();

        // Assert
        vacios.Should().BeEmpty();
        marcadoresDistintos.Should().BeEmpty();
        sinTraducir.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_TodasLasClavesLXExistenEnElRecurso()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        List<string> faltan = new();

        // Act
        foreach (string vista in VistasPropias)
        {
            string html = Regex.Replace(Leer("src", "RadioAficionado.Servicio", "Views", "Operacion", vista + ".cshtml"), @"@\*.*?\*@", string.Empty, RegexOptions.Singleline);
            faltan.AddRange(Regex.Matches(html, @"\bLX\[""([^""]+)""").Select(m => m.Groups[1].Value).Where(k => !claves.Contains(k)).Select(k => $"{vista}:{k}"));
        }

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_NoLlevanTextoFijoSinTraducir()
    {
        // Act
        List<string> literales = new();
        foreach (string vista in VistasPropias)
        {
            string html = Leer("src", "RadioAficionado.Servicio", "Views", "Operacion", vista + ".cshtml");
            string sinInject = Regex.Replace(html, @"@inject[^\n]*", string.Empty);
            string sinCodigo = Regex.Replace(Regex.Replace(sinInject, @"@\{.*?\n\}", string.Empty, RegexOptions.Singleline), @"@[\w.]+\[""[^""]*""\](\.Value)?", string.Empty);
            foreach (Match m in Regex.Matches(sinCodigo, @">([^<>@{}]*[A-Za-z][^<>@{}]*)<"))
            {
                string texto = m.Groups[1].Value.Trim();
                if (texto.Length > 0)
                {
                    literales.Add($"{vista}:{texto}");
                }
            }
        }

        // Assert
        literales.Should().BeEmpty("todo texto visible sale de los recursos");
    }

    [Fact]
    public void Scripts_TodasLasClavesEstaticasExistenEnElRecurso()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        List<string> faltan = new();

        // Act
        foreach (string script in ScriptsPropios)
        {
            string js = Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", script);
            foreach (Match m in Regex.Matches(js, @"'(HX_[A-Za-z0-9_]+)'"))
            {
                string clave = m.Groups[1].Value;
                if (!clave.EndsWith('_') && !claves.Contains(clave))
                {
                    faltan.Add($"{script}:{clave}");
                }
            }
        }

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void CodigosDelServidor_TodosTienenTexto()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        Regex codigo = new(@"""((?:Calc_Err|Calc_Aviso|Mem_Err|Sat_Err|Nec_Err)_[A-Za-z0-9]+)""");

        // Act
        List<string> sinTexto = FuentesDeLaFuncion()
            .SelectMany(f => codigo.Matches(f).Select(m => m.Groups[1].Value))
            .Distinct()
            .Where(c => !claves.Contains("HX_" + c))
            .ToList();

        // Assert
        sinTexto.Should().BeEmpty("el JavaScript muestra HX_ + codigo");
    }

    [Fact]
    public void CodigosGenericosDeLaApi_TienenTexto()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();

        // Assert
        claves.Should().Contain(new[] { "HX_error_interno", "HX_no_autorizado", "HX_no_encontrado", "HX_ErrorCarga" });
    }

    [Fact]
    public void Calculadoras_TiposCamposValoresYElementosTienenEtiqueta()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        List<string> faltan = new();

        // Act
        foreach (string tipo in DespachadorCalculos.Tipos)
        {
            RespuestaCalculo r = DespachadorCalculos.Calcular(tipo, DespachadorCalculos.Ejemplos[tipo]);
            AnadirSiFalta(faltan, claves, "HX_T_" + tipo);
            AnadirSiFalta(faltan, claves, "HX_D_" + tipo);
            foreach (string campo in DespachadorCalculos.Ejemplos[tipo].Keys)
            {
                AnadirSiFalta(faltan, claves, "HX_F_" + campo);
            }

            foreach (ValorCalculado v in r.Resultado.Valores)
            {
                AnadirSiFalta(faltan, claves, "HX_V_" + v.Clave);
            }

            foreach (string aviso in r.Resultado.Avisos)
            {
                AnadirSiFalta(faltan, claves, "HX_" + aviso);
            }

            foreach (ElementoYagi e in r.Elementos ?? Array.Empty<ElementoYagi>())
            {
                AnadirSiFalta(faltan, claves, "HX_E_" + e.Nombre);
            }
        }

        foreach (string elemento in new[] { "Reflector", "Excitado", "Director1", "Director2", "Director3", "Director4" })
        {
            AnadirSiFalta(faltan, claves, "HX_E_" + elemento);
        }

        string[] valoresEnFuentes = FuentesDeLaFuncion().SelectMany(f => Regex.Matches(f, @"new ValorCalculado\(""([A-Za-z0-9]+)""").Select(m => m.Groups[1].Value)).Distinct().ToArray();
        foreach (string v in valoresEnFuentes)
        {
            AnadirSiFalta(faltan, claves, "HX_V_" + v);
        }

        // Assert
        faltan.Distinct().Should().BeEmpty();
    }

    [Fact]
    public void Memorias_DuplexTonosFormatosYPerdidasTienenTexto()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        List<string> faltan = new();

        // Act
        foreach (ModoDuplex d in Enum.GetValues<ModoDuplex>())
        {
            AnadirSiFalta(faltan, claves, "HX_Mem_Duplex_" + d);
        }

        foreach (TipoTono t in Enum.GetValues<TipoTono>())
        {
            AnadirSiFalta(faltan, claves, "HX_Mem_Tono_" + t);
        }

        foreach (string campo in new[] { "Grupo", "Id", "FechaCreacion", "Modo", "CodigoDtcs" })
        {
            AnadirSiFalta(faltan, claves, "HX_Mem_Perdida_" + campo);
        }

        foreach (string estado in new[] { "EnCurso", "Terminada", "Error", "Cancelada" })
        {
            AnadirSiFalta(faltan, claves, "HX_Ext_Sat_Estado_" + estado);
        }

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void Scripts_NoLlevanColoresFijosNiTextoDeUsuarioFijo()
    {
        // Act
        List<string> problemas = new();
        foreach (string script in ScriptsPropios)
        {
            string js = Leer("src", "RadioAficionado.Servicio", "wwwroot", "js", script);
            if (Regex.IsMatch(js, @"(?<![&\w#])#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{3,4})(?![0-9a-zA-Z_-])") || Regex.IsMatch(js, @"\b(?:rgba?|hsla?)\("))
            {
                problemas.Add(script + ": color fijo");
            }

            if (!js.TrimStart().StartsWith("'use strict';", StringComparison.Ordinal))
            {
                problemas.Add(script + ": falta 'use strict'");
            }
        }

        string css = Leer("src", "RadioAficionado.Servicio", "wwwroot", "css", "herramientasExtra.css");
        if (Regex.IsMatch(css, @"(?<![&\w#])#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{3,4})(?![0-9a-zA-Z_-])") || Regex.IsMatch(css, @"\b(?:rgba?|hsla?)\("))
        {
            problemas.Add("herramientasExtra.css: color fijo");
        }

        // Assert
        problemas.Should().BeEmpty();
    }

    private static void AnadirSiFalta(List<string> faltan, HashSet<string> claves, string clave)
    {
        if (!claves.Contains(clave))
        {
            faltan.Add(clave);
        }
    }
}
