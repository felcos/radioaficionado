using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests de la rampa de colores del waterfall (paleta de datos del tema).
/// </summary>
public class InterpoladorPaletaTests
{
    [Fact]
    public void Generar_DosParadas_PrimerColorIgualaALaPrimeraParada()
    {
        // Act
        IReadOnlyList<(byte R, byte G, byte B)> rampa = InterpoladorPaleta.Generar(["#000000", "#ff8040"], 256);

        // Assert
        rampa[0].Should().Be(((byte)0, (byte)0, (byte)0));
    }

    [Fact]
    public void Generar_DosParadas_UltimoColorIgualaALaUltimaParada()
    {
        // Act
        IReadOnlyList<(byte R, byte G, byte B)> rampa = InterpoladorPaleta.Generar(["#000000", "#ff8040"], 256);

        // Assert
        rampa[255].Should().Be(((byte)255, (byte)128, (byte)64));
    }

    [Fact]
    public void Generar_DosParadas_DevuelveElNumeroPedidoDeEntradas()
    {
        // Act
        IReadOnlyList<(byte R, byte G, byte B)> rampa = InterpoladorPaleta.Generar(["#000000", "#ffffff"], 256);

        // Assert
        rampa.Should().HaveCount(256);
    }

    [Fact]
    public void Generar_NegroABlanco_EsMonotonaCreciente()
    {
        // Act
        IReadOnlyList<(byte R, byte G, byte B)> rampa = InterpoladorPaleta.Generar(["#000000", "#ffffff"], 256);

        // Assert
        rampa.Zip(rampa.Skip(1), (a, b) => b.R >= a.R).Should().OnlyContain(c => c);
    }

    [Fact]
    public void Generar_TresParadas_LaDelMedioApareceEnElCentro()
    {
        // Act
        IReadOnlyList<(byte R, byte G, byte B)> rampa = InterpoladorPaleta.Generar(["#000000", "#ff0000", "#0000ff"], 3);

        // Assert
        rampa[1].Should().Be(((byte)255, (byte)0, (byte)0));
    }

    [Fact]
    public void Generar_CadaTemaDelCatalogo_GeneraRampaCompleta()
    {
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            // Act
            IReadOnlyList<(byte R, byte G, byte B)> rampa = InterpoladorPaleta.Generar(tema.Datos.Waterfall, 256);

            // Assert
            rampa.Should().HaveCount(256, $"el tema {tema.Id} debe tener rampa de waterfall");
        }
    }

    [Fact]
    public void Generar_UnaSolaParada_Lanza()
    {
        // Act
        Action accion = () => InterpoladorPaleta.Generar(["#000000"], 256);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Generar_ParadaInvalida_Lanza()
    {
        // Act
        Action accion = () => InterpoladorPaleta.Generar(["#000000", "rojo"], 256);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Generar_MenosDeDosEntradas_Lanza()
    {
        // Act
        Action accion = () => InterpoladorPaleta.Generar(["#000000", "#ffffff"], 1);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }
}
