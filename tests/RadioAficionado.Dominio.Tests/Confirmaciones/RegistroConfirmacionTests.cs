using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.Tests.Confirmaciones;

/// <summary>
/// Tests de las transiciones validadas de <see cref="RegistroConfirmacion"/>.
/// </summary>
public class RegistroConfirmacionTests
{
    private static readonly DateTimeOffset _fecha = new(2025, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Crear_ConDatosValidos_QuedaSinEnviar()
    {
        // Act
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);

        // Assert
        registro.Estado.Should().Be(EstadoConfirmacion.SinEnviar);
    }

    [Fact]
    public void Crear_ConQsoVacio_LanzaExcepcion()
    {
        // Arrange
        Action accion = () => RegistroConfirmacion.Crear(Guid.Empty, ServicioExterno.LoTW);

        // Act / Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Crear_ConServicioInexistente_LanzaExcepcion()
    {
        // Arrange
        Action accion = () => RegistroConfirmacion.Crear(Guid.NewGuid(), (ServicioExterno)99);

        // Act / Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void MarcarEnviado_DesdeSinEnviar_GuardaLaFechaDeEnvio()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);

        // Act
        registro.MarcarEnviado(_fecha);

        // Assert
        registro.FechaEnvio.Should().Be(_fecha);
    }

    [Fact]
    public void MarcarEnviado_DesdeSinEnviar_PasaAEnviado()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);

        // Act
        registro.MarcarEnviado(_fecha);

        // Assert
        registro.Estado.Should().Be(EstadoConfirmacion.Enviado);
    }

    [Fact]
    public void MarcarEnviado_DesdeEnviado_LanzaExcepcion()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarEnviado(_fecha);

        // Act
        Action accion = () => registro.MarcarEnviado(_fecha);

        // Assert
        accion.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void MarcarEnviado_DesdeRechazado_LimpiaElMotivo()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarRechazado("sin cuadricula");

        // Act
        registro.MarcarEnviado(_fecha);

        // Assert
        registro.Motivo.Should().BeNull();
    }

    [Fact]
    public void MarcarConfirmado_DesdeEnviado_GuardaLaFechaDeConfirmacion()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarEnviado(_fecha);

        // Act
        registro.MarcarConfirmado(_fecha.AddDays(2));

        // Assert
        registro.FechaConfirmacion.Should().Be(_fecha.AddDays(2));
    }

    [Fact]
    public void MarcarConfirmado_DesdeSinEnviar_PasaAConfirmado()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);

        // Act
        registro.MarcarConfirmado(_fecha);

        // Assert
        registro.Estado.Should().Be(EstadoConfirmacion.Confirmado);
    }

    [Fact]
    public void MarcarConfirmado_DesdeConfirmado_LanzaExcepcion()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarConfirmado(_fecha);

        // Act
        Action accion = () => registro.MarcarConfirmado(_fecha);

        // Assert
        accion.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void MarcarRechazado_ConMotivo_GuardaElMotivo()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.EQsl);

        // Act
        registro.MarcarRechazado("  Falta la cuadricula  ");

        // Assert
        registro.Motivo.Should().Be("Falta la cuadricula");
    }

    [Fact]
    public void MarcarRechazado_ConMotivoVacio_LanzaExcepcion()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.EQsl);

        // Act
        Action accion = () => registro.MarcarRechazado("   ");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void MarcarRechazado_ConMotivoLargo_LoTrunca()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.EQsl);

        // Act
        registro.MarcarRechazado(new string('x', 900));

        // Assert
        registro.Motivo!.Length.Should().Be(RegistroConfirmacion.LongitudMaximaMotivo);
    }

    [Fact]
    public void MarcarRechazado_DesdeConfirmado_LanzaExcepcion()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarConfirmado(_fecha);

        // Act
        Action accion = () => registro.MarcarRechazado("motivo");

        // Assert
        accion.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Reintentar_DesdeRechazado_VuelveASinEnviar()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarRechazado("motivo");

        // Act
        registro.Reintentar();

        // Assert
        registro.Estado.Should().Be(EstadoConfirmacion.SinEnviar);
    }

    [Fact]
    public void Reintentar_DesdeEnviado_LanzaExcepcion()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarEnviado(_fecha);

        // Act
        Action accion = () => registro.Reintentar();

        // Assert
        accion.Should().Throw<InvalidOperationException>();
    }
}
