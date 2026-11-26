using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests de la validación previa de contactos antes del envío.
/// </summary>
public class ValidadorContactosEnvioTests
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _tolerancia = TimeSpan.FromMinutes(10);

    [Fact]
    public void Validar_ConContactoCorrecto_LoDejaPasar()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { qso }, ServicioExterno.LoTW);

        // Assert
        resultado.Validos.Should().ContainSingle();
    }

    [Fact]
    public void Validar_ConIndicativoPropioPorDefecto_LoRechazaPorDatosFaltantes()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("N0CALL", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { qso }, ServicioExterno.EQsl);

        // Assert
        resultado.Incidencias.Should().ContainSingle(i => i.Tipo == TipoIncidenciaEnvio.DatosFaltantes);
    }

    [Fact]
    public void Validar_ConFechaFutura_LoRechazaPorFechaImposible()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        DateTimeOffset ahoraAnterior = new(2025, 6, 1, 6, 0, 0, TimeSpan.Zero);

        // Act
        ResultadoValidacionEnvio resultado = ValidadorContactosEnvio.Validar(
            new[] { qso }, Array.Empty<Qso>(), ServicioExterno.EQsl, ConfiguracionConUbicacion(), ahoraAnterior, _tolerancia);

        // Assert
        resultado.Incidencias.Should().ContainSingle(i => i.Tipo == TipoIncidenciaEnvio.FechaImposible);
    }

    [Fact]
    public void Validar_ConFechaAnteriorA1945_LoRechazaPorFechaImposible()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "1930-01-01T00:00:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { qso }, ServicioExterno.EQsl);

        // Assert
        resultado.Incidencias.Should().ContainSingle(i => i.Tipo == TipoIncidenciaEnvio.FechaImposible);
    }

    [Fact]
    public void Validar_ConFrecuenciaFueraDeBandas_LoRechazaPorBandaDesconocida()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 13.500, ModoOperacion.FT8, "2025-06-01T12:00:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { qso }, ServicioExterno.EQsl);

        // Assert
        resultado.Incidencias.Should().ContainSingle(i => i.Tipo == TipoIncidenciaEnvio.BandaDesconocida);
    }

    [Fact]
    public void Validar_ParaLoTWSinUbicacionDelIndicativo_LoRechazaPorSinUbicacion()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EC4CLUB", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ConfiguracionLoTW configuracion = new() { IndicativoPropio = "EA4ABC", NombreUbicacionTqsl = "Casa" };

        // Act
        ResultadoValidacionEnvio resultado = ValidadorContactosEnvio.Validar(
            new[] { qso }, Array.Empty<Qso>(), ServicioExterno.LoTW, configuracion, _ahora, _tolerancia);

        // Assert
        resultado.Incidencias.Should().ContainSingle(i => i.Tipo == TipoIncidenciaEnvio.SinUbicacion);
    }

    [Fact]
    public void Validar_ParaEQslSinUbicacion_NoLaExige()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EC4CLUB", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");

        // Act
        ResultadoValidacionEnvio resultado = ValidadorContactosEnvio.Validar(
            new[] { qso }, Array.Empty<Qso>(), ServicioExterno.EQsl, new ConfiguracionLoTW(), _ahora, _tolerancia);

        // Assert
        resultado.Validos.Should().ContainSingle();
    }

    [Fact]
    public void Validar_ConDosContactosPendientesRepetidos_RechazaElSegundoComoDuplicado()
    {
        // Arrange
        Qso primero = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso segundo = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { primero, segundo }, ServicioExterno.EQsl);

        // Assert
        resultado.Incidencias.Should().ContainSingle(i => i.QsoId == segundo.Id && i.Tipo == TipoIncidenciaEnvio.Duplicado);
    }

    [Fact]
    public void Validar_ConDosContactosPendientesRepetidos_ConservaElPrimero()
    {
        // Arrange
        Qso primero = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso segundo = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:05:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { segundo, primero }, ServicioExterno.EQsl);

        // Assert
        resultado.Validos.Should().ContainSingle(q => q.Id == primero.Id);
    }

    [Fact]
    public void Validar_ConContactoRepetidoDeUnoYaEnviado_LoRechazaComoDuplicado()
    {
        // Arrange
        Qso enviado = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso reimportado = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");

        // Act
        ResultadoValidacionEnvio resultado = ValidadorContactosEnvio.Validar(
            new[] { reimportado }, new[] { enviado }, ServicioExterno.EQsl, ConfiguracionConUbicacion(), _ahora, _tolerancia);

        // Assert
        resultado.Incidencias.Should().ContainSingle(i => i.Tipo == TipoIncidenciaEnvio.Duplicado);
    }

    [Fact]
    public void Validar_ConHorasSeparadasMasQueLaTolerancia_NoLosConsideraDuplicados()
    {
        // Arrange
        Qso primero = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso segundo = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:30:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { primero, segundo }, ServicioExterno.EQsl);

        // Assert
        resultado.Validos.Should().HaveCount(2);
    }

    [Fact]
    public void Validar_ConLaMismaEstacionEnOtraBanda_NoLosConsideraDuplicados()
    {
        // Arrange
        Qso a = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso b = ApoyoQso.Crear("EA4ABC", "W1AW", 7.074, ModoOperacion.FT8, "2025-06-01T12:02:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { a, b }, ServicioExterno.EQsl);

        // Assert
        resultado.Validos.Should().HaveCount(2);
    }

    [Fact]
    public void Validar_ConLaMismaEstacionEnOtroModo_NoLosConsideraDuplicados()
    {
        // Arrange
        Qso a = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso b = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.CW, "2025-06-01T12:02:00Z");

        // Act
        ResultadoValidacionEnvio resultado = Validar(new[] { a, b }, ServicioExterno.EQsl);

        // Assert
        resultado.Validos.Should().HaveCount(2);
    }

    [Fact]
    public void Validar_ConMilContactos_TardaMenosDeSesentaSegundos()
    {
        // Arrange
        List<Qso> qsos = new();
        for (int i = 0; i < 1000; i++)
        {
            string contacto = $"K1{(char)('A' + (i / 676 % 26))}{(char)('A' + (i / 26 % 26))}{(char)('A' + (i % 26))}";
            qsos.Add(ApoyoQso.Crear("EA4ABC", contacto, 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z"));
        }

        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResultadoValidacionEnvio resultado = Validar(qsos, ServicioExterno.LoTW);
        reloj.Stop();

        // Assert
        (resultado.Validos.Count, reloj.Elapsed < TimeSpan.FromSeconds(60)).Should().Be((1000, true));
    }

    private static ConfiguracionLoTW ConfiguracionConUbicacion()
    {
        return new ConfiguracionLoTW { IndicativoPropio = "EA4ABC", NombreUbicacionTqsl = "Casa" };
    }

    private static ResultadoValidacionEnvio Validar(IReadOnlyList<Qso> pendientes, ServicioExterno servicio)
    {
        return ValidadorContactosEnvio.Validar(
            pendientes, Array.Empty<Qso>(), servicio, ConfiguracionConUbicacion(), _ahora, _tolerancia);
    }
}
