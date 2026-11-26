using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Valida la tabla de equivalencias de los 41 modelos del CAT nativo contra la captura real de Hamlib 4.6.1.
/// </summary>
public sealed class EquivalenciasModeloRadioTests
{
    private static readonly IReadOnlyList<ModeloCatalogo> _catalogo = ParserCatalogoHamlib.Parsear(CapturasHamlib.ListadoModelos).Modelos;

    [Fact]
    public void Todas_CadaModeloNativoExceptoAutomatico_TieneUnaEntrada()
    {
        // Arrange
        IEnumerable<ModeloRadio> esperados = Enum.GetValues<ModeloRadio>().Where(m => m != ModeloRadio.Automatico);

        // Act
        IEnumerable<ModeloRadio> presentes = EquivalenciasModeloRadio.Todas.Select(e => e.Nativo);

        // Assert
        presentes.Should().BeEquivalentTo(esperados);
    }

    [Fact]
    public void SoportadosPorElRespaldo_SonLos41ModelosConProtocolo()
    {
        // Assert
        EquivalenciasModeloRadio.SoportadosPorElRespaldo.Should().HaveCount(41);
    }

    [Fact]
    public void Todas_CadaEquivalenciaConIdExisteEnLaCapturaConElMismoNombre()
    {
        // Arrange
        IEnumerable<EquivalenciaModelo> conId = EquivalenciasModeloRadio.Todas.Where(e => e.TieneEquivalente);

        // Act & Assert
        foreach (EquivalenciaModelo equivalencia in conId)
        {
            ModeloCatalogo? modelo = _catalogo.SingleOrDefault(m => m.IdHamlib == equivalencia.IdHamlib);
            modelo.Should().NotBeNull($"el id {equivalencia.IdHamlib} de {equivalencia.Nativo} debe estar en Hamlib 4.6.1");
            modelo!.Nombre.Should().Be(equivalencia.NombreHamlib, $"el nombre de {equivalencia.Nativo}");
            modelo.Fabricante.Should().StartWith(equivalencia.Fabricante);
        }
    }

    [Fact]
    public void Todas_SinEquivalenteEnHamlib_SoloIc7400YThD75()
    {
        // Act
        List<ModeloRadio> sinEquivalente = EquivalenciasModeloRadio.Todas.Where(e => !e.TieneEquivalente).Select(e => e.Nativo).ToList();

        // Assert
        sinEquivalente.Should().BeEquivalentTo(new[] { ModeloRadio.IcomIc7400, ModeloRadio.KenwoodThD75 });
    }

    [Fact]
    public void Todas_Ic7400YThD75_NoExistenRealmenteEnLaCaptura()
    {
        // Assert
        _catalogo.Should().NotContain(m => m.Nombre == "IC-7400");
        _catalogo.Should().NotContain(m => m.Nombre == "TH-D75");
    }

    [Fact]
    public void ModelosDelRespaldo_Son41ConSuModeloNativo()
    {
        // Act
        IReadOnlyList<ModeloCatalogo> respaldo = EquivalenciasModeloRadio.ModelosDelRespaldo();

        // Assert
        respaldo.Should().HaveCount(41);
        respaldo.Should().OnlyContain(m => !string.IsNullOrWhiteSpace(m.ModeloNativo));
    }

    [Fact]
    public void ModelosDelRespaldo_IncluyeLosModelosSinEquivalenteConIdCero()
    {
        // Act
        IReadOnlyList<ModeloCatalogo> respaldo = EquivalenciasModeloRadio.ModelosDelRespaldo();

        // Assert
        respaldo.Where(m => m.IdHamlib == 0).Select(m => m.Nombre).Should().BeEquivalentTo("IC-7400", "TH-D75");
    }

    [Fact]
    public void ObtenerPorNativo_Automatico_DevuelveNull()
    {
        // Act & Assert
        EquivalenciasModeloRadio.ObtenerPorNativo(ModeloRadio.Automatico).Should().BeNull();
    }

    [Fact]
    public void ObtenerPorIdHamlib_Ft891_DevuelveElModeloNativo()
    {
        // Act
        EquivalenciaModelo? equivalencia = EquivalenciasModeloRadio.ObtenerPorIdHamlib(1036);

        // Assert
        equivalencia.Should().NotBeNull();
        equivalencia!.Nativo.Should().Be(ModeloRadio.YaesuFt891);
    }

    [Fact]
    public void ObtenerPorIdHamlib_IdInexistenteOCero_DevuelveNull()
    {
        // Act & Assert
        EquivalenciasModeloRadio.ObtenerPorIdHamlib(0).Should().BeNull();
        EquivalenciasModeloRadio.ObtenerPorIdHamlib(999_999).Should().BeNull();
    }

    [Fact]
    public void Todas_LasAproximadas_EstanMarcadas()
    {
        // Act
        List<ModeloRadio> aproximadas = EquivalenciasModeloRadio.Todas.Where(e => e.Aproximada).Select(e => e.Nativo).ToList();

        // Assert
        aproximadas.Should().Contain(new[] { ModeloRadio.YaesuFt1200, ModeloRadio.YaesuFt3000, ModeloRadio.YaesuFt5000 });
    }
}
