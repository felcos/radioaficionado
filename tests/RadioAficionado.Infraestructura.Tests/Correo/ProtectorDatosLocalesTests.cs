using System.Text;
using FluentAssertions;
using RadioAficionado.Infraestructura.Seguridad;

namespace RadioAficionado.Infraestructura.Tests.Correo;

public sealed class ProtectorDatosLocalesTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-protector-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    [Fact]
    public void ProtegerYDesproteger_MismoProposito_DevuelveLosDatos()
    {
        // Arrange
        using ProtectorDatosLocales protector = new(_carpeta);
        byte[] datos = Encoding.UTF8.GetBytes("hola mundo");

        // Act
        byte[] sobre = protector.Proteger("modulo.a", datos);
        byte[]? claro = protector.Desproteger("modulo.a", sobre);

        // Assert
        claro.Should().Equal(datos);
        sobre.Should().NotEqual(datos);
    }

    [Fact]
    public void Desproteger_OtroProposito_DevuelveNulo()
    {
        // Arrange
        using ProtectorDatosLocales protector = new(_carpeta);
        byte[] sobre = protector.Proteger("modulo.a", [1, 2, 3]);

        // Act
        byte[]? claro = protector.Desproteger("modulo.b", sobre);

        // Assert
        claro.Should().BeNull();
    }

    [Fact]
    public void Desproteger_SobreAlterado_DevuelveNulo()
    {
        // Arrange
        using ProtectorDatosLocales protector = new(_carpeta);
        byte[] sobre = protector.Proteger("modulo.a", [1, 2, 3, 4, 5]);
        sobre[^1] ^= 0xFF;

        // Act
        byte[]? claro = protector.Desproteger("modulo.a", sobre);

        // Assert
        claro.Should().BeNull();
    }

    [Fact]
    public void Proteger_DosVecesLoMismo_ProduceSobresDistintos()
    {
        // Arrange
        using ProtectorDatosLocales protector = new(_carpeta);

        // Act
        byte[] a = protector.Proteger("p", [9, 9, 9]);
        byte[] b = protector.Proteger("p", [9, 9, 9]);

        // Assert
        a.Should().NotEqual(b);
    }

    [Fact]
    public void ExportarEImportarClave_EnOtroEquipo_PermiteLeerLoCifrado()
    {
        // Arrange
        byte[] sobre;
        byte[] copia;
        using (ProtectorDatosLocales origen = new(_carpeta))
        {
            sobre = origen.Proteger("p", Encoding.UTF8.GetBytes("secreto"));
            copia = origen.ExportarClave("frase-de-paso-larga");
        }

        // Act
        using ProtectorDatosLocales destino = new(Path.Combine(_carpeta, "otro-equipo"));
        bool importada = destino.ImportarClave(copia, "frase-de-paso-larga");
        byte[]? claro = destino.Desproteger("p", sobre);

        // Assert
        importada.Should().BeTrue();
        claro.Should().Equal(Encoding.UTF8.GetBytes("secreto"));
    }

    [Fact]
    public void ImportarClave_ConFraseIncorrecta_NoCambiaLaClave()
    {
        // Arrange
        using ProtectorDatosLocales protector = new(_carpeta);
        byte[] sobre = protector.Proteger("p", [1, 2, 3]);
        byte[] copia = protector.ExportarClave("frase-correcta-1");

        // Act
        bool importada = protector.ImportarClave(copia, "frase-incorrecta");

        // Assert
        importada.Should().BeFalse();
        protector.Desproteger("p", sobre).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void ExportarClave_ConFraseCorta_Lanza()
    {
        // Arrange
        using ProtectorDatosLocales protector = new(_carpeta);

        // Act
        Action accion = () => protector.ExportarClave("corta");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Proteger_ConFicheroDeClaveIlegible_NoCreaClaveNuevaYLanza()
    {
        // Arrange
        using (ProtectorDatosLocales primero = new(_carpeta))
        {
            primero.Proteger("p", [1]);
        }

        File.WriteAllBytes(Path.Combine(_carpeta, "clave-local.bin"), [1, 2, 3, 4]);
        using ProtectorDatosLocales segundo = new(_carpeta);

        // Act
        Action accion = () => segundo.Proteger("p", [1]);

        // Assert
        accion.Should().Throw<InvalidOperationException>();
    }
}
