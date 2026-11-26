using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del control compartido de envíos: bloqueo de envíos simultáneos y disyuntor.
/// </summary>
public class ControlEnviosConfirmacionesTests
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _pausa = TimeSpan.FromMinutes(15);

    [Fact]
    public void IntentarIniciarEnvio_ConEnvioEnCurso_DevuelveFalso()
    {
        // Arrange
        ControlEnviosConfirmaciones control = new(new TiempoFalso(_ahora));
        control.IntentarIniciarEnvio(ServicioExterno.LoTW);

        // Act
        bool segundo = control.IntentarIniciarEnvio(ServicioExterno.LoTW);

        // Assert
        segundo.Should().BeFalse();
    }

    [Fact]
    public void IntentarIniciarEnvio_ConOtroServicio_LoPermite()
    {
        // Arrange
        ControlEnviosConfirmaciones control = new(new TiempoFalso(_ahora));
        control.IntentarIniciarEnvio(ServicioExterno.LoTW);

        // Act
        bool otro = control.IntentarIniciarEnvio(ServicioExterno.EQsl);

        // Assert
        otro.Should().BeTrue();
    }

    [Fact]
    public void FinalizarEnvio_TrasIniciar_PermiteUnoNuevo()
    {
        // Arrange
        ControlEnviosConfirmaciones control = new(new TiempoFalso(_ahora));
        control.IntentarIniciarEnvio(ServicioExterno.LoTW);
        control.FinalizarEnvio(ServicioExterno.LoTW);

        // Act
        bool nuevo = control.IntentarIniciarEnvio(ServicioExterno.LoTW);

        // Assert
        nuevo.Should().BeTrue();
    }

    [Fact]
    public void RegistrarFallo_ConCuatroFallos_NoAbreElDisyuntor()
    {
        // Arrange
        ControlEnviosConfirmaciones control = new(new TiempoFalso(_ahora));
        for (int i = 0; i < 4; i++)
        {
            control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);
        }

        // Act
        bool pausado = control.EstaPausado(ServicioExterno.LoTW, out DateTimeOffset _);

        // Assert
        pausado.Should().BeFalse();
    }

    [Fact]
    public void RegistrarFallo_ConCincoFallosSeguidos_AbreElDisyuntor()
    {
        // Arrange
        ControlEnviosConfirmaciones control = new(new TiempoFalso(_ahora));
        bool abierto = false;
        for (int i = 0; i < 5; i++)
        {
            abierto = control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);
        }

        // Act
        bool pausado = control.EstaPausado(ServicioExterno.LoTW, out DateTimeOffset hasta);

        // Assert
        (abierto, pausado, hasta).Should().Be((true, true, _ahora + _pausa));
    }

    [Fact]
    public void RegistrarExito_TrasFallos_ReiniciaElContador()
    {
        // Arrange
        ControlEnviosConfirmaciones control = new(new TiempoFalso(_ahora));
        for (int i = 0; i < 4; i++)
        {
            control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);
        }

        control.RegistrarExito(ServicioExterno.LoTW);

        // Act
        bool abierto = control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);

        // Assert
        abierto.Should().BeFalse();
    }

    [Fact]
    public void EstaPausado_TrasLaPausa_DevuelveFalso()
    {
        // Arrange
        TiempoFalso tiempo = new(_ahora);
        ControlEnviosConfirmaciones control = new(tiempo);
        for (int i = 0; i < 5; i++)
        {
            control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);
        }

        tiempo.Avanzar(_pausa + TimeSpan.FromSeconds(1));

        // Act
        bool pausado = control.EstaPausado(ServicioExterno.LoTW, out DateTimeOffset _);

        // Assert
        pausado.Should().BeFalse();
    }

    [Fact]
    public void RegistrarFallo_TrasLaPausaConUnSoloFallo_VuelveAAbrirElDisyuntor()
    {
        // Arrange
        TiempoFalso tiempo = new(_ahora);
        ControlEnviosConfirmaciones control = new(tiempo);
        for (int i = 0; i < 5; i++)
        {
            control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);
        }

        tiempo.Avanzar(_pausa + TimeSpan.FromSeconds(1));

        // Act
        bool abierto = control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);

        // Assert
        abierto.Should().BeTrue();
    }

    [Fact]
    public void RegistrarFallo_EnUnServicio_NoAfectaAOtro()
    {
        // Arrange
        ControlEnviosConfirmaciones control = new(new TiempoFalso(_ahora));
        for (int i = 0; i < 5; i++)
        {
            control.RegistrarFallo(ServicioExterno.LoTW, 5, _pausa);
        }

        // Act
        bool pausadoOtro = control.EstaPausado(ServicioExterno.EQsl, out DateTimeOffset _);

        // Assert
        pausadoOtro.Should().BeFalse();
    }
}
