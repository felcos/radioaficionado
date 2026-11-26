using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del informe CSV de pendientes por servicio.
/// </summary>
public sealed class ExportadorPendientesConfirmacionesTests
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Generar_SinContactos_DevuelveSoloLaCabecera()
    {
        // Act
        string csv = ExportadorPendientesConfirmaciones.Generar(new List<Qso>(), new List<RegistroConfirmacion>());

        // Assert
        csv.Should().Be(ExportadorPendientesConfirmaciones.Cabecera + "\r\n");
    }

    [Fact]
    public void Generar_ContactoSinRegistro_AparecePorEnviarEnLosCuatroMedios()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");

        // Act
        string csv = ExportadorPendientesConfirmaciones.Generar(new List<Qso> { qso }, new List<RegistroConfirmacion>());

        // Assert
        string[] lineas = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas.Skip(1).Select(l => l.Split(',')[0]).Should().Equal("LoTW", "EQsl", "ClubLog", "QslPapel");
        lineas[1].Should().Be("LoTW,PorEnviar,W1AW,2025-06-01 12:00,20m,FT8,EA4ABC,,");
    }

    [Fact]
    public void Generar_EnviadoSinConfirmar_AparecePeroConfirmadoNo()
    {
        // Arrange
        Qso enviado = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso confirmado = ApoyoQso.Crear("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        RegistroConfirmacion r1 = RegistroConfirmacion.Crear(enviado.Id, ServicioExterno.LoTW);
        r1.MarcarEnviado(_ahora);
        RegistroConfirmacion r2 = RegistroConfirmacion.Crear(confirmado.Id, ServicioExterno.LoTW);
        r2.MarcarEnviado(_ahora);
        r2.MarcarConfirmado(_ahora);

        // Act
        string csv = ExportadorPendientesConfirmaciones.Generar(new List<Qso> { enviado, confirmado }, new List<RegistroConfirmacion> { r1, r2 });

        // Assert
        csv.Should().Contain("LoTW,EnviadoSinConfirmar,W1AW");
        csv.Should().NotContain("LoTW,PorEnviar,DL1ABC");
        csv.Should().NotContain("LoTW,EnviadoSinConfirmar,DL1ABC");
    }

    [Fact]
    public void Generar_EnviadoAClubLog_NoSeListaComoPendienteDeConfirmar()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(qso.Id, ServicioExterno.ClubLog);
        registro.MarcarEnviado(_ahora);

        // Act
        string csv = ExportadorPendientesConfirmaciones.Generar(new List<Qso> { qso }, new List<RegistroConfirmacion> { registro });

        // Assert
        csv.Should().NotContain("ClubLog,");
    }

    [Fact]
    public void Generar_Rechazado_IncluyeElMotivoYLaFechaDeEnvio()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(qso.Id, ServicioExterno.EQsl);
        registro.MarcarEnviado(_ahora);
        registro.MarcarRechazado("Fecha imposible, revisa el contacto");

        // Act
        string csv = ExportadorPendientesConfirmaciones.Generar(new List<Qso> { qso }, new List<RegistroConfirmacion> { registro });

        // Assert
        csv.Should().Contain("EQsl,Rechazado,W1AW,2025-06-01 12:00,20m,FT8,EA4ABC,2025-07-01 12:00,\"Fecha imposible, revisa el contacto\"");
    }

    [Theory]
    [InlineData("=SUMA(A1)", "'=SUMA(A1)")]
    [InlineData("+34600", "'+34600")]
    [InlineData("-1", "'-1")]
    [InlineData("@usuario", "'@usuario")]
    [InlineData("normal", "normal")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("di \"hola\"", "\"di \"\"hola\"\"\"")]
    public void Escapar_NeutralizaFormulasYEntrecomillaSeparadores(string entrada, string esperado)
    {
        // Act
        string resultado = ExportadorPendientesConfirmaciones.Escapar(entrada);

        // Assert
        resultado.Should().Be(esperado);
    }
}
