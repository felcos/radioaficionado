using FluentAssertions;
using RadioAficionado.Web.Servicios.Admin;

namespace RadioAficionado.Web.Tests.Admin;

/// <summary>Exportacion CSV de usuarios del panel: solo datos de gestion y a salvo de la inyeccion de formulas.</summary>
public sealed class GeneradorCsvUsuariosTests
{
    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "'=HYPERLINK")]
    [InlineData("+34600", "'+34600")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    public void Campo_EmpiezaPorCaracterDeFormula_LoNeutraliza(string valor, string comienzo)
    {
        // Act
        string campo = GeneradorCsvUsuarios.Campo(valor).TrimStart('"');

        // Assert
        campo.Should().StartWith(comienzo);
    }

    [Fact]
    public void Campo_ConComasComillasOSaltos_SeEntrecomillaYDuplicaLasComillas()
    {
        // Act
        string campo = GeneradorCsvUsuarios.Campo("Perez, \"Pepe\"\nEA1");

        // Assert
        campo.Should().Be("\"Perez, \"\"Pepe\"\"\nEA1\"");
    }

    [Fact]
    public void Generar_UnaFila_LlevaCabeceraYNingunDatoSecreto()
    {
        // Arrange
        FilaCsvUsuario fila = new("id-1", "EA1AAA", "ea1aaa", "a@b.test", true, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), false, new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero), "10.0.0.1");

        // Act
        string csv = GeneradorCsvUsuarios.Generar([fila]);

        // Assert
        string[] lineas = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas.Should().HaveCount(2);
        lineas[0].Should().Be("id,indicativo,nombre_usuario,correo,correo_verificado,fecha_registro_utc,bloqueado,ultimo_acceso_utc,ultima_ip");
        lineas[1].Should().Be("id-1,EA1AAA,ea1aaa,a@b.test,si,2026-01-02 03:04:05,no,2026-11-27 10:00:00,10.0.0.1");
        csv.ToLowerInvariant().Should().NotContain("hash").And.NotContain("stamp").And.NotContain("token");
    }

    [Fact]
    public void Generar_SinAcceso_DejaVaciaLaColumna()
    {
        // Arrange
        FilaCsvUsuario fila = new("id-2", "EA2BBB", "ea2bbb", null, false, DateTime.UtcNow, true, null, null);

        // Act
        string csv = GeneradorCsvUsuarios.Generar([fila]);

        // Assert
        csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[1].Should().EndWith(",si,,");
    }
}
