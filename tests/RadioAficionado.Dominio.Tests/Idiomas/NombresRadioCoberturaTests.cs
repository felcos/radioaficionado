using FluentAssertions;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Tests.Idiomas;

/// <summary>Cada entidad DXCC y cada banda del dominio tiene nombre en espanol e ingles (PRP i18n-web, Fase 6).</summary>
public sealed class NombresRadioCoberturaTests
{
    [Fact]
    public void CadaEntidadDelCatalogo_TieneNombreEnIngles()
    {
        // Arrange
        NombresRadio.DatosIdioma en = NombresRadio.Datos("en")!;
        NombresRadio.DatosIdioma es = NombresRadio.Datos("es")!;

        // Act
        List<string> sinIngles = CatalogoDxcc.ObtenerTodas().Select(e => e.Nombre).Distinct().Where(n => !en.Entidades.ContainsKey(n)).ToList();
        List<string> sinEspanol = CatalogoDxcc.ObtenerTodas().Select(e => e.Nombre).Distinct().Where(n => !es.Entidades.ContainsKey(n)).ToList();

        // Assert
        sinIngles.Should().BeEmpty();
        sinEspanol.Should().BeEmpty();
    }

    [Fact]
    public void CadaBandaDelDominio_TieneNombreEnEspanolEIngles()
    {
        // Act
        List<string> faltan = Enum.GetValues<BandaRadio>()
            .Select(b => b.ToString())
            .Where(b => NombresRadio.Banda(b, "en") == b || NombresRadio.Banda(b, "es") == b)
            .ToList();

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void CadaCategoriaDeBanda_TieneNombreEnEspanolEIngles()
    {
        // Act
        List<string> faltan = Enum.GetValues<CategoriaBanda>()
            .Select(c => c.ToString())
            .Where(c => !NombresRadio.Datos("en")!.CategoriasBanda.ContainsKey(c) || !NombresRadio.Datos("es")!.CategoriasBanda.ContainsKey(c))
            .ToList();

        // Assert
        faltan.Should().BeEmpty();
    }
}
