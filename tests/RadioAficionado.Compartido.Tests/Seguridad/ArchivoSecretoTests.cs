using FluentAssertions;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Compartido.Seguridad;

namespace RadioAficionado.Compartido.Tests.Seguridad;

/// <summary>M8 y M6 de la auditoria 2026-11-26: secretos en reposo con permisos restrictivos y lecturas sensibles con permiso mayor que lectura.</summary>
public sealed class ArchivoSecretoTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-secreto-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, recursive: true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    [Fact]
    public void Escribir_FicheroNuevo_ContieneLosBytesYEsPrivado()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "sub", "clave.bin");
        byte[] contenido = [1, 2, 3, 4];

        // Act
        ArchivoSecreto.Escribir(ruta, contenido);

        // Assert
        File.ReadAllBytes(ruta).Should().Equal(contenido);
        ArchivoSecreto.EsPrivado(ruta).Should().BeTrue();
    }

    [Fact]
    public void Escribir_FicheroPrivadoEnWindows_ConservaAccesoParaSystemYAdministradores()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string ruta = Path.Combine(_carpeta, "acl.bin");

        // Act
        ArchivoSecreto.Escribir(ruta, [9]);
        System.Security.AccessControl.FileSecurity seguridad = new FileInfo(ruta).GetAccessControl();
        List<System.Security.Principal.SecurityIdentifier> identidades = seguridad
            .GetAccessRules(true, false, typeof(System.Security.Principal.SecurityIdentifier))
            .Cast<System.Security.AccessControl.FileSystemAccessRule>()
            .Select(r => (System.Security.Principal.SecurityIdentifier)r.IdentityReference)
            .ToList();

        // Assert
        identidades.Should().Contain(i => i.IsWellKnown(System.Security.Principal.WellKnownSidType.LocalSystemSid));
        identidades.Should().Contain(i => i.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid));
        ArchivoSecreto.EsPrivado(ruta).Should().BeTrue();
    }

    [Fact]
    public void Escribir_FicheroExistente_LoSustituyeSinDejarTemporales()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "token");
        ArchivoSecreto.EscribirTexto(ruta, "viejo");

        // Act
        ArchivoSecreto.EscribirTexto(ruta, "nuevo");

        // Assert
        File.ReadAllText(ruta).Should().Be("nuevo");
        Directory.GetFiles(_carpeta, "*.tmp").Should().BeEmpty();
        ArchivoSecreto.EsPrivado(ruta).Should().BeTrue();
    }

    [Fact]
    public void Restringir_FicheroCreadoConPermisosNormales_LoEndurece()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string ruta = Path.Combine(_carpeta, "heredado.clave");
        File.WriteAllBytes(ruta, [9]);

        // Act
        bool resultado = ArchivoSecreto.Restringir(ruta);

        // Assert
        resultado.Should().BeTrue();
        ArchivoSecreto.EsPrivado(ruta).Should().BeTrue();
    }

    [Fact]
    public void Restringir_FicheroInexistente_DevuelveFalse()
    {
        // Act
        bool resultado = ArchivoSecreto.Restringir(Path.Combine(_carpeta, "no-existe"));

        // Assert
        resultado.Should().BeFalse();
    }

    [Fact]
    public void Escribir_RutaVacia_Lanza()
    {
        // Act
        Action accion = () => ArchivoSecreto.Escribir(" ", [1]);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("/api/correo/mensajes/1")]
    [InlineData("/api/correo/estado")]
    [InlineData("/api/emergencias/mensajes")]
    [InlineData("/api/estacion-compartida/miembros")]
    [InlineData("/api/servicios-linea/qrz")]
    [InlineData("/api/confirmaciones")]
    [InlineData("/api/demo/estado")]
    public void Requerido_LecturaDeRutaSensible_ExigeMasQueLectura(string ruta)
    {
        // Act
        string permiso = PoliticaPermisosApi.Requerido("GET", ruta);

        // Assert
        permiso.Should().NotBe(PermisosLocales.Lectura);
    }
}
