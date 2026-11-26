using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.Tests.Confirmaciones;

/// <summary>
/// Tests de la copia de estado remota de <see cref="RegistroConfirmacion"/> (la Web refleja lo que decide la app de casa).
/// </summary>
public class FotoRemotaConfirmacionTests
{
    private static readonly DateTimeOffset _fecha = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CrearDesdeFotoRemota_ConfirmadoConFecha_CopiaElEstado()
    {
        // Act
        RegistroConfirmacion r = RegistroConfirmacion.CrearDesdeFotoRemota(
            Guid.NewGuid(), ServicioExterno.LoTW, EstadoConfirmacion.Confirmado, _fecha, _fecha.AddDays(2), null);

        // Assert
        (r.Estado, r.FechaEnvio, r.FechaConfirmacion).Should().Be((EstadoConfirmacion.Confirmado, _fecha, _fecha.AddDays(2)));
    }

    [Theory]
    [InlineData(EstadoConfirmacion.Enviado)]
    [InlineData(EstadoConfirmacion.Confirmado)]
    [InlineData(EstadoConfirmacion.Rechazado)]
    public void CrearDesdeFotoRemota_SinElDatoObligatorioDelEstado_LanzaArgumentException(EstadoConfirmacion estado)
    {
        // Act
        Action accion = () => RegistroConfirmacion.CrearDesdeFotoRemota(Guid.NewGuid(), ServicioExterno.EQsl, estado, null, null, null);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CrearDesdeFotoRemota_ConEstadoInexistente_LanzaArgumentException()
    {
        // Act
        Action accion = () => RegistroConfirmacion.CrearDesdeFotoRemota(Guid.NewGuid(), ServicioExterno.LoTW, (EstadoConfirmacion)99, null, null, null);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AplicarFotoRemota_ConLosMismosDatos_DevuelveFalse()
    {
        // Arrange
        RegistroConfirmacion r = RegistroConfirmacion.CrearDesdeFotoRemota(Guid.NewGuid(), ServicioExterno.LoTW, EstadoConfirmacion.Enviado, _fecha, null, null);

        // Act
        bool cambio = r.AplicarFotoRemota(EstadoConfirmacion.Enviado, _fecha, null, null);

        // Assert
        cambio.Should().BeFalse();
    }

    [Fact]
    public void AplicarFotoRemota_DeEnviadoARechazado_ActualizaYLimpiaLaFechaDeConfirmacion()
    {
        // Arrange
        RegistroConfirmacion r = RegistroConfirmacion.CrearDesdeFotoRemota(Guid.NewGuid(), ServicioExterno.LoTW, EstadoConfirmacion.Enviado, _fecha, null, null);

        // Act
        bool cambio = r.AplicarFotoRemota(EstadoConfirmacion.Rechazado, _fecha, null, "  Certificado caducado ");

        // Assert
        (cambio, r.Estado, r.Motivo).Should().Be((true, EstadoConfirmacion.Rechazado, "Certificado caducado"));
    }

    [Fact]
    public void AplicarFotoRemota_ConMotivoLargo_LoTrunca()
    {
        // Arrange
        RegistroConfirmacion r = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.ClubLog);

        // Act
        r.AplicarFotoRemota(EstadoConfirmacion.Rechazado, null, null, new string('x', RegistroConfirmacion.LongitudMaximaMotivo + 50));

        // Assert
        r.Motivo!.Length.Should().Be(RegistroConfirmacion.LongitudMaximaMotivo);
    }

    [Fact]
    public void AplicarFotoRemota_DeRechazadoAEnviado_QuitaElMotivo()
    {
        // Arrange
        RegistroConfirmacion r = RegistroConfirmacion.CrearDesdeFotoRemota(Guid.NewGuid(), ServicioExterno.LoTW, EstadoConfirmacion.Rechazado, null, null, "Error");

        // Act
        r.AplicarFotoRemota(EstadoConfirmacion.Enviado, _fecha, null, "ignorado");

        // Assert
        r.Motivo.Should().BeNull();
    }

    [Fact]
    public void RegistroConfirmacionRemoto_AlSerializar_UsaNombresDeEstadoYServicioComoTexto()
    {
        // Arrange
        RegistroConfirmacionRemoto foto = new(Guid.NewGuid(), ServicioExterno.QslPapel, EstadoConfirmacion.Confirmado, null, _fecha, null);

        // Act
        string json = JsonSerializer.Serialize(foto, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // Assert
        json.Should().Contain("\"servicio\":\"QslPapel\"").And.Contain("\"estado\":\"Confirmado\"");
    }
}
