using FluentAssertions;
using RadioAficionado.Compartido.Accesibilidad;

namespace RadioAficionado.Compartido.Tests.Accesibilidad;

/// <summary>Limitacion de frecuencia y resumen de los anuncios para lector de pantalla.</summary>
public class LimitadorAnunciosTests
{
    [Fact]
    public void Solicitar_PrimerAnuncio_SeEmite()
    {
        // Arrange
        LimitadorAnuncios limitador = new();

        // Act
        DecisionAnuncio decision = limitador.Solicitar("decodificaciones", "CQ DX", 0);

        // Assert
        decision.Should().Be(new DecisionAnuncio(AccionAnuncio.Emitir, "CQ DX"));
    }

    [Fact]
    public void Solicitar_MismaClaveDentroDelIntervalo_SeRetiene()
    {
        // Arrange
        LimitadorAnuncios limitador = new(intervaloMinimoMs: 1500);
        limitador.Solicitar("decodificaciones", "uno", 0);

        // Act
        DecisionAnuncio decision = limitador.Solicitar("decodificaciones", "dos", 500);

        // Assert
        decision.Accion.Should().Be(AccionAnuncio.Retener);
        limitador.Pendientes.Should().Be(1);
    }

    [Fact]
    public void Solicitar_UrgenteDentroDelIntervalo_SeEmiteSiempre()
    {
        // Arrange
        LimitadorAnuncios limitador = new();
        limitador.Solicitar("tx", "uno", 0);

        // Act
        DecisionAnuncio decision = limitador.Solicitar("tx", "ERROR", 10, urgente: true);

        // Assert
        decision.Should().Be(new DecisionAnuncio(AccionAnuncio.Emitir, "ERROR"));
    }

    [Fact]
    public void Solicitar_MasDelMaximoPorVentana_RetieneElExceso()
    {
        // Arrange
        LimitadorAnuncios limitador = new(intervaloMinimoMs: 0, maximoPorVentana: 3, ventanaMs: 10000);

        // Act
        List<AccionAnuncio> acciones = Enumerable.Range(0, 6)
            .Select(i => limitador.Solicitar("k" + i, "t" + i, i * 100).Accion)
            .ToList();

        // Assert
        acciones.Take(3).Should().OnlyContain(a => a == AccionAnuncio.Emitir);
        acciones.Skip(3).Should().OnlyContain(a => a == AccionAnuncio.Retener);
    }

    [Fact]
    public void Vaciar_ConVariosRetenidos_EmiteUnResumen()
    {
        // Arrange
        LimitadorAnuncios limitador = new(intervaloMinimoMs: 1500);
        limitador.Solicitar("d", "a", 0);
        limitador.Solicitar("d", "b", 100);
        limitador.Solicitar("d", "c", 200);
        limitador.Solicitar("d", "d", 300);

        // Act
        DecisionAnuncio? decision = limitador.Vaciar(2000, n => $"{n} novedades mas");

        // Assert
        decision.Should().NotBeNull();
        decision!.Value.Texto.Should().Be("3 novedades mas");
        limitador.Pendientes.Should().Be(0);
    }

    [Fact]
    public void Vaciar_ConUnSoloRetenido_EmiteEseTexto()
    {
        // Arrange
        LimitadorAnuncios limitador = new(intervaloMinimoMs: 1500);
        limitador.Solicitar("d", "a", 0);
        limitador.Solicitar("d", "ultimo", 100);

        // Act
        DecisionAnuncio? decision = limitador.Vaciar(2000, n => "resumen");

        // Assert
        decision!.Value.Texto.Should().Be("ultimo");
    }

    [Fact]
    public void Vaciar_SinHuecoEnLaVentana_NoEmite()
    {
        // Arrange
        LimitadorAnuncios limitador = new(intervaloMinimoMs: 0, maximoPorVentana: 2, ventanaMs: 10000);
        limitador.Solicitar("a", "1", 0);
        limitador.Solicitar("b", "2", 10);
        limitador.Solicitar("c", "3", 20);

        // Act
        DecisionAnuncio? decision = limitador.Vaciar(500, n => "resumen");

        // Assert
        decision.Should().BeNull();
        limitador.Pendientes.Should().Be(1);
    }

    [Fact]
    public void Vaciar_TrasLaVentana_YaPuedeEmitir()
    {
        // Arrange
        LimitadorAnuncios limitador = new(intervaloMinimoMs: 0, maximoPorVentana: 2, ventanaMs: 10000);
        limitador.Solicitar("a", "1", 0);
        limitador.Solicitar("b", "2", 10);
        limitador.Solicitar("c", "3", 20);

        // Act
        DecisionAnuncio? decision = limitador.Vaciar(10050, n => "resumen");

        // Assert
        decision!.Value.Texto.Should().Be("3");
    }

    [Fact]
    public void Solicitar_ConPendientes_RetieneParaMantenerElOrden()
    {
        // Arrange
        LimitadorAnuncios limitador = new(intervaloMinimoMs: 1500);
        limitador.Solicitar("a", "1", 0);
        limitador.Solicitar("a", "2", 10);

        // Act
        DecisionAnuncio decision = limitador.Solicitar("otra", "3", 20);

        // Assert
        decision.Accion.Should().Be(AccionAnuncio.Retener);
    }

    [Theory]
    [InlineData(-1, 3, 1000)]
    [InlineData(0, 0, 1000)]
    [InlineData(0, 3, 0)]
    public void Constructor_ConParametrosInvalidos_Lanza(int intervalo, int maximo, int ventana)
    {
        // Act
        Action accion = () => _ = new LimitadorAnuncios(intervalo, maximo, ventana);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }
}
