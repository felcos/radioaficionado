using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Tests de que el DXCC de la API local cuenta como confirmados solo los contactos con confirmación real.
/// </summary>
public sealed class DxccApiControllerConfirmacionesTests
{
    private static readonly DateTimeOffset _fecha = DateTimeOffset.UtcNow.AddDays(-3);

    [Fact]
    public async Task ObtenerEntidadesDxcc_ConContactoSoloEnviado_NoLoCuentaComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso("W1AW");
        RegistroConfirmacion enviado = RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW);
        enviado.MarcarEnviado(_fecha);

        // Act
        int confirmados = await ObtenerConfirmadosAsync(qso, enviado);

        // Assert
        confirmados.Should().Be(0);
    }

    [Fact]
    public async Task ObtenerEntidadesDxcc_ConContactoConfirmadoEnLoTW_LoCuentaComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso("W1AW");
        RegistroConfirmacion confirmado = RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW);
        confirmado.MarcarConfirmado(_fecha);

        // Act
        int confirmados = await ObtenerConfirmadosAsync(qso, confirmado);

        // Assert
        confirmados.Should().Be(1);
    }

    [Fact]
    public async Task ObtenerEntidadesDxcc_ConContactoSincronizadoPeroSinConfirmacion_NoLoCuentaComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso("W1AW");
        qso.MarcarComoSincronizado();

        // Act
        int confirmados = await ObtenerConfirmadosAsync(qso);

        // Assert
        confirmados.Should().Be(0);
    }

    [Fact]
    public async Task ObtenerEntidadesDxcc_SinServicioDeConfirmacionesYContactoSincronizado_NoLoCuentaComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso("W1AW");
        qso.MarcarComoSincronizado();
        Mock<IRepositorioQso> repositorioQso = new();
        repositorioQso.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { qso });
        DxccApiController controlador = new(repositorioQso.Object);

        // Act
        IActionResult resultado = await controlador.ObtenerEntidadesDxcc();

        // Assert
        object valor = resultado.Should().BeOfType<OkObjectResult>().Subject.Value!;
        ((int)valor.GetType().GetProperty("confirmados")!.GetValue(valor)!).Should().Be(0);
    }

    private static async Task<int> ObtenerConfirmadosAsync(Qso qso, params RegistroConfirmacion[] registros)
    {
        Mock<IRepositorioQso> repositorioQso = new();
        repositorioQso.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { qso });
        Mock<IRepositorioConfirmaciones> repositorioConfirmaciones = new();
        repositorioConfirmaciones.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(registros);
        DxccApiController controlador = new(repositorioQso.Object, repositorioConfirmaciones.Object);

        IActionResult resultado = await controlador.ObtenerEntidadesDxcc();

        object valor = resultado.Should().BeOfType<OkObjectResult>().Subject.Value!;
        return (int)valor.GetType().GetProperty("confirmados")!.GetValue(valor)!;
    }

    private static Qso CrearQso(string contacto)
    {
        return Qso.Crear(
            new Indicativo("EA4ABC"),
            new Indicativo(contacto),
            _fecha,
            Frecuencia.DesdeMHz(14.074),
            ModoOperacion.FT8,
            "-15");
    }
}
