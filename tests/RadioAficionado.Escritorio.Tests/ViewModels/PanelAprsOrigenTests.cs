using FluentAssertions;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>Origen que muestra el panel de APRS: con la variante de la estacion y la marca de radio (PRP packet-kiss-direwolf).</summary>
public sealed class PanelAprsOrigenTests
{
    private static PaqueteAprs Paquete(int? ssid, FuentePaquete fuente = FuentePaquete.Internet)
    {
        return new PaqueteAprs(new Indicativo("EA4ABC"), "APRS", Array.Empty<string>(), TipoPaqueteAprs.Estado, ">x", DateTime.UtcNow, ssid, fuente);
    }

    [Fact]
    public void FormatearOrigen_ConVariante_LaMuestra()
    {
        // Act / Assert
        PanelAprsViewModel.FormatearOrigen(Paquete(9)).Should().Be("EA4ABC-9");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void FormatearOrigen_SinVarianteOConVarianteCero_NoPoneGuion(int? ssid)
    {
        // Act / Assert
        PanelAprsViewModel.FormatearOrigen(Paquete(ssid)).Should().Be("EA4ABC");
    }

    [Fact]
    public void FormatearOrigen_ConUnPaqueteOidoPorRadio_AnadeLaMarcaRf()
    {
        // Act / Assert
        PanelAprsViewModel.FormatearOrigen(Paquete(9, FuentePaquete.Radio)).Should().Be("EA4ABC-9 [RF]");
    }
}
