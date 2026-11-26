using System.Text.RegularExpressions;
using FluentAssertions;

namespace RadioAficionado.Infraestructura.Tests.Rig.Ptt;

/// <summary>
/// Invariantes del PRP ptt-gpio-cm108 vigilados por prueba: el hardware de PTT solo vive en Nativo.Rig (Dominio sin HID ni GPIO,
/// la Web sin acceso a hardware) y los paquetes nuevos tienen version fija.
/// </summary>
public sealed class InvariantesHardwarePttTests
{
    private static string Raiz()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static string Csproj(string proyecto) => File.ReadAllText(Path.Combine(Raiz(), "src", proyecto, proyecto + ".csproj"));

    [Theory]
    [InlineData("RadioAficionado.Dominio")]
    [InlineData("RadioAficionado.Aplicacion")]
    [InlineData("RadioAficionado.Infraestructura")]
    [InlineData("RadioAficionado.Compartido")]
    [InlineData("RadioAficionado.Web")]
    public void HidSharpYSystemDeviceGpio_NoSeReferencianFueraDeNativoRig(string proyecto)
    {
        // Act
        string contenido = Csproj(proyecto);

        // Assert
        contenido.Should().NotContain("HidSharp");
        contenido.Should().NotContain("System.Device.Gpio");
    }

    [Fact]
    public void NativoRig_ReferenciaHidSharpYSystemDeviceGpioConVersionFija()
    {
        // Act
        string contenido = Csproj("RadioAficionado.Nativo.Rig");

        // Assert
        Regex.IsMatch(contenido, @"<PackageReference Include=""HidSharp"" Version=""\d+\.\d+\.\d+""").Should().BeTrue();
        Regex.IsMatch(contenido, @"<PackageReference Include=""System\.Device\.Gpio"" Version=""\d+\.\d+\.\d+""").Should().BeTrue();
    }

    [Fact]
    public void ElCodigoDeDominio_NoUsaLasBibliotecasDeHidNiDeGpio()
    {
        // Arrange
        string[] fuentes = Directory.GetFiles(Path.Combine(Raiz(), "src", "RadioAficionado.Dominio"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToArray();

        // Assert
        fuentes.Should().NotBeEmpty();
        foreach (string fuente in fuentes)
        {
            string texto = File.ReadAllText(fuente);
            texto.Should().NotContain("using HidSharp", fuente);
            texto.Should().NotContain("using System.Device.Gpio", fuente);
        }
    }

    [Fact]
    public void ElSistemaNoUsaLaInterfazObsoletaDeSysfsFueraDelProveedorDeRespaldo()
    {
        // Arrange: /sys/class/gpio solo debe aparecer en el proveedor de respaldo.
        string[] fuentes = Directory.GetFiles(Path.Combine(Raiz(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Where(f => !f.EndsWith("ProveedoresHardwarePtt.cs", StringComparison.Ordinal))
            .ToArray();

        // Assert
        foreach (string fuente in fuentes)
        {
            File.ReadAllText(fuente).Should().NotContain("/sys/class/gpio", fuente);
        }
    }
}
