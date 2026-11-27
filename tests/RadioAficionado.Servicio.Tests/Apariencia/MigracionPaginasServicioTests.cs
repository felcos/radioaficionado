using System.Text.RegularExpressions;
using FluentAssertions;

namespace RadioAficionado.Servicio.Tests.Apariencia;

/// <summary>
/// Tests de la migracion pagina a pagina al sistema de diseno ETER del Servicio local: hojas por pagina sin colores
/// fijos ni radios sueltos, vistas sin estilos en linea con color, sin manejadores on*= y con scripts bajo CSP con nonce,
/// y uso de las clases comunes (graficos, mapas, leyendas y estados).
/// </summary>
public sealed class MigracionPaginasServicioTests
{
    private static string RaizServicio()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return Path.Combine(directorio.FullName, "src", "RadioAficionado.Servicio");
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static IEnumerable<string> Hojas() =>
        Directory.GetFiles(Path.Combine(RaizServicio(), "wwwroot", "css"), "*.css");

    private static IEnumerable<string> Vistas() =>
        Directory.GetFiles(Path.Combine(RaizServicio(), "Views"), "*.cshtml", SearchOption.AllDirectories);

    [Fact]
    public void HojasPorPagina_Estilos_NoUsanColoresFijos()
    {
        // Arrange
        Regex color = new(@"#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(", RegexOptions.CultureInvariant);

        // Act
        List<string> infractoras = Hojas().Where(h => color.IsMatch(File.ReadAllText(h))).Select(Path.GetFileName).ToList()!;

        // Assert
        infractoras.Should().BeEmpty();
    }

    [Fact]
    public void HojasPorPagina_Radios_UsanLaEscalaDeTokens()
    {
        // Arrange
        Regex radioSuelto = new(@"border-radius:\s*[1-9][0-9]*(px|rem)", RegexOptions.CultureInvariant);

        // Act
        List<string> infractoras = Hojas()
            .Where(h => Path.GetFileName(h) != "marca.css" && radioSuelto.IsMatch(File.ReadAllText(h)))
            .Select(Path.GetFileName).ToList()!;

        // Assert
        infractoras.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_Atributos_NoUsanManejadoresOnEnLinea()
    {
        // Arrange
        Regex manejador = new(@"<[a-zA-Z][^>]*\son[a-z]+\s*=\s*[""']", RegexOptions.CultureInvariant);

        // Act
        List<string> infractoras = Vistas().Where(v => manejador.IsMatch(File.ReadAllText(v))).Select(Path.GetFileName).ToList()!;

        // Assert
        infractoras.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_Scripts_SonExternosDeDatosOLlevanNonce()
    {
        // Arrange
        Regex script = new(@"<script\b[^>]*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        // Act
        List<string> infractoras = [];
        foreach (string vista in Vistas())
        {
            foreach (Match m in script.Matches(File.ReadAllText(vista)))
            {
                string etiqueta = m.Value;
                bool valido = etiqueta.Contains("src=", StringComparison.OrdinalIgnoreCase)
                    || etiqueta.Contains("nonce", StringComparison.OrdinalIgnoreCase)
                    || etiqueta.Contains("application/json", StringComparison.OrdinalIgnoreCase);
                if (!valido)
                {
                    infractoras.Add($"{Path.GetFileName(vista)}: {etiqueta}");
                }
            }
        }

        // Assert
        infractoras.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_EstilosEnLinea_NoLlevanColoresFijos()
    {
        // Arrange
        Regex estilo = new(@"style=""[^""]*(#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\()", RegexOptions.CultureInvariant);

        // Act
        List<string> infractoras = Vistas().Where(v => estilo.IsMatch(File.ReadAllText(v))).Select(Path.GetFileName).ToList()!;

        // Assert
        infractoras.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_EstilosEnLinea_SoloQuedanLosDinamicosDeVisibilidadYRelleno()
    {
        // Arrange
        Regex estilo = new(@"style=""([^""]*)""", RegexOptions.CultureInvariant);
        Regex permitido = new(@"^\s*(display:\s*none;?|width:\s*0%;?)\s*$", RegexOptions.CultureInvariant);

        // Act
        List<string> infractoras = [];
        foreach (string vista in Vistas().Where(v => !v.Contains($"{Path.DirectorySeparatorChar}Sdr", StringComparison.Ordinal)
                     && !Path.GetFileName(v).StartsWith("Sdr", StringComparison.Ordinal)
                     && !Path.GetFileName(v).StartsWith("_SdrTextos", StringComparison.Ordinal)))
        {
            foreach (Match m in estilo.Matches(File.ReadAllText(vista)))
            {
                if (!permitido.IsMatch(m.Groups[1].Value) && !m.Groups[1].Value.Contains('@', StringComparison.Ordinal))
                {
                    infractoras.Add($"{Path.GetFileName(vista)}: {m.Value}");
                }
            }
        }

        // Assert
        infractoras.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Operacion/Propagacion.cshtml", "ra-grafico")]
    [InlineData("Paneles/_Propagacion.cshtml", "ra-grafico")]
    [InlineData("Operacion/MapaQsos.cshtml", "ra-mapa")]
    [InlineData("Paneles/_Dxcc.cshtml", "ra-mapa")]
    [InlineData("Operacion/Espectro.cshtml", "ra-dato-")]
    public void Vistas_Graficos_UsanLasClasesComunes(string vista, string clase)
    {
        // Arrange
        string contenido = File.ReadAllText(Path.Combine(RaizServicio(), "Views", vista));

        // Assert
        contenido.Should().Contain(clase);
    }

    [Fact]
    public void HojaDiseno_Utilidades_DefinenLasClasesQueUsanLasVistas()
    {
        // Arrange
        string css = File.ReadAllText(Path.Combine(RaizServicio(), "wwwroot", "css", "diseno.css"));
        string[] clases = [".ra-campo-auto", ".ra-ancho-auto", ".ra-ancho-20", ".ra-mapa", ".ra-mapa--alto", ".ra-grafico--250",
            ".ra-dato-8", ".ra-subtitulo-seccion", ".espectro-col-40", "prefers-contrast: more", "pointer: coarse"];

        // Assert
        clases.Should().OnlyContain(c => css.Contains(c, StringComparison.Ordinal));
    }

    [Fact]
    public void Vistas_ClasesUtilidad_ExistenEnLaHojaDeDiseno()
    {
        // Arrange
        string css = File.ReadAllText(Path.Combine(RaizServicio(), "wwwroot", "css", "diseno.css"));
        Regex uso = new(@"\b(ra-ancho-[a-z0-9]+|ra-mt-[0-9]+|ra-campo-auto|ra-mapa(?:--[a-z0-9]+)?|ra-grafico--[0-9]+|ra-dato-[0-9]|espectro-col-[0-9]+)\b", RegexOptions.CultureInvariant);

        // Act
        HashSet<string> usadas = Vistas().SelectMany(v => uso.Matches(File.ReadAllText(v)).Select(m => m.Value)).ToHashSet();

        // Assert
        usadas.Should().NotBeEmpty();
        usadas.Should().OnlyContain(c => css.Contains("." + c, StringComparison.Ordinal));
    }
}
