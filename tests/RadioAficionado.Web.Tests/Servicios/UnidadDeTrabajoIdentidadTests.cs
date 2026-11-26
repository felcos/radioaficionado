using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Data;

namespace RadioAficionado.Web.Tests.Servicios;

/// <summary>
/// Una unica puerta de confirmacion para las escrituras de foro y claves de acceso (PRP saneamiento-tecnico, Fase 6).
/// </summary>
public sealed class UnidadDeTrabajoIdentidadTests
{
    private static ContextoIdentidadRadioAficionado CrearContexto()
    {
        DbContextOptions<ContextoIdentidadRadioAficionado> opciones = new DbContextOptionsBuilder<ContextoIdentidadRadioAficionado>()
            .UseInMemoryDatabase("uow_" + Guid.NewGuid().ToString("N"))
            .Options;
        return new ContextoIdentidadRadioAficionado(opciones);
    }

    private static HiloForo NuevoHilo() => new()
    {
        Id = Guid.NewGuid(),
        Titulo = "Hilo de prueba",
        Contenido = "Contenido",
        AutorId = "u1",
        FechaCreacion = DateTime.UtcNow,
        FechaUltimaRespuesta = DateTime.UtcNow
    };

    [Fact]
    public async Task GuardarCambios_ConUnHiloPendiente_LoPersiste()
    {
        // Arrange
        await using ContextoIdentidadRadioAficionado contexto = CrearContexto();
        UnidadDeTrabajoIdentidad unidad = new(contexto);
        contexto.HilosForo.Add(NuevoHilo());

        // Act
        int escritas = await unidad.GuardarCambiosAsync();

        // Assert
        escritas.Should().Be(1);
        (await contexto.HilosForo.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task EjecutarEnTransaccion_SinTransaccionesEnElProveedor_EjecutaYDevuelveElResultado()
    {
        // Arrange
        await using ContextoIdentidadRadioAficionado contexto = CrearContexto();
        UnidadDeTrabajoIdentidad unidad = new(contexto);

        // Act
        int resultado = await unidad.EjecutarEnTransaccionAsync(async ct =>
        {
            contexto.HilosForo.Add(NuevoHilo());
            return await unidad.GuardarCambiosAsync(ct);
        });

        // Assert
        resultado.Should().Be(1);
    }

    [Fact]
    public async Task EjecutarEnTransaccion_SiLaOperacionFalla_PropagaLaExcepcion()
    {
        // Arrange
        await using ContextoIdentidadRadioAficionado contexto = CrearContexto();
        UnidadDeTrabajoIdentidad unidad = new(contexto);

        // Act
        Func<Task> accion = () => unidad.EjecutarEnTransaccionAsync<int>(_ => throw new InvalidOperationException("fallo intermedio"));

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>().WithMessage("fallo intermedio");
    }

    [Fact]
    public void Constructor_ConContextoNulo_LanzaExcepcion()
    {
        // Arrange & Act
        Action accion = () => new UnidadDeTrabajoIdentidad(null!);

        // Assert
        accion.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void CodigoDeLaWeb_SoloConfirmaEscriturasPorLaUnidadDeTrabajo()
    {
        // Arrange
        DirectoryInfo? carpeta = new(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "RadioAficionado.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        carpeta.Should().NotBeNull();
        string web = Path.Combine(carpeta!.FullName, "src", "RadioAficionado.Web");

        // Act: cualquier SaveChanges fuera de la unidad de trabajo (Migrations y obj excluidos)
        List<string> fuera = Directory.GetFiles(web, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}")
                     && !f.EndsWith("UnidadDeTrabajoIdentidad.cs", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("SaveChanges", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(web, f))
            .ToList();

        // Assert
        fuera.Should().BeEmpty("las escrituras de identidad se confirman por IUnidadDeTrabajoIdentidad");
    }
}
