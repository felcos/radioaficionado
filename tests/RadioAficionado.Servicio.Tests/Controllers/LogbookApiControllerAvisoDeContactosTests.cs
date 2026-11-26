using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Dtos;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// El logbook avisa de los contactos guardados (UDP de WSJT-X, N1MM+, Wavelog y roster) al registrar uno y al importar un ADIF,
/// y conserva los campos ADIF que no conoce.
/// </summary>
public sealed class LogbookApiControllerAvisoDeContactosTests
{
    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly Mock<IUnidadDeTrabajo> _unidad = new();
    private readonly Mock<IRepositorioCamposAdif> _campos = new();
    private readonly PublicadorQsoGuardado _publicador = new();
    private readonly List<QsoGuardadoArgs> _avisos = new();
    private readonly LogbookApiController _controlador;

    public LogbookApiControllerAvisoDeContactosTests()
    {
        _repositorio.Setup(r => r.ExisteDuplicadoAsync(It.IsAny<Indicativo>(), It.IsAny<DateTimeOffset>(), It.IsAny<Frecuencia>(), It.IsAny<ModoOperacion>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _repositorio.Setup(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _unidad.Setup(u => u.GuardarCambiosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _campos.Setup(c => c.GuardarAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _publicador.QsoGuardado += (_, a) => _avisos.Add(a);
        _controlador = new LogbookApiController(_repositorio.Object, _unidad.Object, NullLogger<LogbookApiController>.Instance, null, _publicador, _campos.Object);
    }

    [Fact]
    public async Task RegistrarQso_Correcto_AvisaDelContactoGuardadoConOrigenLocal()
    {
        // Arrange
        RegistroQsoDto registro = new("DL1ABC", 14_074_000, "FT8", "-10", "-12", null, null, null);

        // Act
        IActionResult resultado = await _controlador.RegistrarQso(registro, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _avisos.Should().ContainSingle();
        _avisos[0].Origen.Should().Be("local");
        _avisos[0].Qso.IndicativoContacto.Valor.Should().Be("DL1ABC");
    }

    [Fact]
    public async Task RegistrarQso_Duplicado_NoAvisa()
    {
        // Arrange
        _repositorio.Setup(r => r.ExisteDuplicadoAsync(It.IsAny<Indicativo>(), It.IsAny<DateTimeOffset>(), It.IsAny<Frecuencia>(), It.IsAny<ModoOperacion>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        RegistroQsoDto registro = new("DL1ABC", 14_074_000, "FT8", "-10", "-12", null, null, null);

        // Act
        IActionResult resultado = await _controlador.RegistrarQso(registro, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<ConflictObjectResult>();
        _avisos.Should().BeEmpty();
    }

    [Fact]
    public async Task ImportarAdif_AvisaDeCadaContactoNuevoYConservaLosCamposDesconocidos()
    {
        // Arrange
        string adif = "<eoh><call:6>DL1ABC<qso_date:8>20250302<time_on:6>183000<freq:9>14.074000<mode:3>FT8<state:2>NY<eor><call:5>F5ABC<qso_date:8>20250302<time_on:6>184000<freq:9>14.074000<mode:3>FT8<eor>";
        Mock<IFormFile> archivo = new();
        byte[] bytes = Encoding.UTF8.GetBytes(adif);
        archivo.Setup(a => a.FileName).Returns("log.adi");
        archivo.Setup(a => a.Length).Returns(bytes.Length);
        archivo.Setup(a => a.OpenReadStream()).Returns(() => new MemoryStream(bytes));

        // Act
        IActionResult resultado = await _controlador.ImportarAdif(archivo.Object, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _avisos.Should().HaveCount(2).And.OnlyContain(a => a.Origen == "adif");
        _campos.Verify(c => c.GuardarAsync(It.IsAny<Guid>(), It.Is<string>(j => j.Contains("\"STATE\":\"NY\"")), It.IsAny<CancellationToken>()), Times.Once);
    }
}
