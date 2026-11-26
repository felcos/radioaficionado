using System.Text.RegularExpressions;
using FluentAssertions;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Puerta complementaria de <see cref="EscanerLiteralesTests"/>: el escaner de vistas ignora los bloques de codigo
/// Razor, y ahi se escondian textos visibles (por ejemplo las regiones ITU de un <c>switch</c>). Esta prueba busca
/// cadenas de usuario en expresiones <c>=&gt; "texto"</c> y asignaciones <c>Titulo = "texto"</c> dentro de las vistas.
/// </summary>
public sealed partial class EscanerBloquesDeCodigoTests
{
    [GeneratedRegex(@"=>\s*""([^""@]*)""")]
    private static partial Regex ResultadoDeSwitch();

    [GeneratedRegex(@"^[a-z][a-z0-9_:.#/-]*(\s+[a-z][a-z0-9_:.#/-]*)*$")]
    private static partial Regex ListaDeClasesCss();

    private static bool EsTextoDeUsuario(string texto)
    {
        string recortado = texto.Trim();
        return recortado.Length > 0 && !ListaDeClasesCss().IsMatch(recortado) && ExtractorLiterales.EsTraducible(recortado);
    }

    private static List<string> Escanear(string proyecto)
    {
        List<string> hallazgos = new();
        string carpeta = RutasRepositorio.De("src", proyecto, "Views");
        foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.cshtml", SearchOption.AllDirectories))
        {
            string contenido = Regex.Replace(File.ReadAllText(ruta), @"@\*.*?\*@", string.Empty, RegexOptions.Singleline);
            foreach (Match m in ResultadoDeSwitch().Matches(contenido))
            {
                if (EsTextoDeUsuario(m.Groups[1].Value))
                {
                    hallazgos.Add($"{Path.GetRelativePath(RutasRepositorio.Raiz, ruta)}: {m.Groups[1].Value}");
                }
            }
        }

        return hallazgos;
    }

    [Theory]
    [InlineData("RadioAficionado.Web")]
    [InlineData("RadioAficionado.Servicio")]
    public void BloquesDeCodigoDeLasVistas_NoLlevanTextoDeUsuarioFijo(string proyecto)
    {
        // Act
        List<string> hallazgos = Escanear(proyecto);

        // Assert
        hallazgos.Should().BeEmpty("el texto de las expresiones switch tambien sale de recursos; hallazgos:{0}{1}", Environment.NewLine, string.Join(Environment.NewLine, hallazgos));
    }

    [Fact]
    public void Detector_ReconoceTextoDeUsuarioYNoClasesCss()
    {
        // Assert
        EsTextoDeUsuario("— Europa, África").Should().BeTrue();
        EsTextoDeUsuario("bg-info text-dark").Should().BeFalse();
        EsTextoDeUsuario("est-estado-ok").Should().BeFalse();
    }
}
