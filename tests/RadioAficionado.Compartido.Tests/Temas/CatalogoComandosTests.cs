using FluentAssertions;
using RadioAficionado.Compartido.Comandos;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests del catalogo de comandos y atajos por defecto.
/// </summary>
public class CatalogoComandosTests
{
    [Fact]
    public void Todos_Catalogo_IdentificadoresUnicos()
    {
        // Assert
        CatalogoComandos.Todos.Select(c => c.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Todos_Catalogo_AtajosUnicosEntreLosQueTienen()
    {
        // Act
        IEnumerable<string> atajos = CatalogoComandos.Todos.Where(c => c.Atajo is not null).Select(c => c.Atajo!);

        // Assert
        atajos.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Todos_Catalogo_ConservaLosAtajosQueYaExistenEnOperacion()
    {
        // Act
        string[] atajos = CatalogoComandos.Todos.Where(c => c.Ambito == AmbitoComando.Operacion).Select(c => c.Atajo!).ToArray();

        // Assert
        atajos.Should().Contain(new[] { "F1", "F2", "F3", "F4", "F5", "F6", "Escape" });
    }

    [Fact]
    public void Disponibles_AmbitoGlobal_NoIncluyeComandosDeOperacion()
    {
        // Act
        IReadOnlyList<ComandoInterfaz> comandos = CatalogoComandos.Disponibles(AmbitoComando.Global);

        // Assert
        comandos.Should().OnlyContain(c => c.Ambito == AmbitoComando.Global);
    }

    [Fact]
    public void Disponibles_AmbitoOperacion_IncluyeGlobalesYDeOperacion()
    {
        // Act
        IReadOnlyList<ComandoInterfaz> comandos = CatalogoComandos.Disponibles(AmbitoComando.Operacion);

        // Assert
        comandos.Should().Contain(c => c.Id == "parar-tx");
        comandos.Should().Contain(c => c.Id == "ir-logbook");
    }

    [Fact]
    public void Todos_Catalogo_TieneAyudaDeAtajosYPaleta()
    {
        // Assert
        CatalogoComandos.ObtenerPorId("ayuda-atajos")!.Atajo.Should().Be("?");
        CatalogoComandos.ObtenerPorId("paleta-comandos")!.Atajo.Should().Be("Ctrl+K");
    }

    [Fact]
    public void ObtenerPorId_Inexistente_DevuelveNull()
    {
        // Assert
        CatalogoComandos.ObtenerPorId("no-existe").Should().BeNull();
    }
}
