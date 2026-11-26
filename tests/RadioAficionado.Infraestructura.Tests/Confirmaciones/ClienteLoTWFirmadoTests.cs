using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del envío firmado a LoTW: nunca se sube ADIF plano y no se envía nada sin firma.
/// </summary>
public class ClienteLoTWFirmadoTests
{
    private const string AdifPlano = "<CALL:4>W1AW<EOR>";
    private static readonly byte[] _contenidoFirmado = Encoding.UTF8.GetBytes("CONTENIDO-FIRMADO-TQ8");

    [Fact]
    public async Task SubirAdifAsync_SinFirmador_NoEnviaNadaPorHttp()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        ClienteLoTW cliente = CrearCliente(manejador, firmador: null);

        // Act
        await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        manejador.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task SubirAdifAsync_SinFirmador_DevuelveErrorAccionableYNoSeEnvioNada()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        ClienteLoTW cliente = CrearCliente(manejador, firmador: null);

        // Act
        ResultadoSubida resultado = await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        resultado.Should().Match<ResultadoSubida>(r => !r.Exitoso && r.NoSeEnvioNada && r.Mensaje!.Contains("TQSL"));
    }

    [Fact]
    public async Task SubirAdifAsync_ConFirmaFallida_NoEnviaNadaPorHttp()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        Mock<IFirmadorLoTW> firmador = new();
        firmador.Setup(f => f.FirmarAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoFirma(false, null, ErrorFirma.CertificadoNoValido, "Certificado caducado."));
        ClienteLoTW cliente = CrearCliente(manejador, firmador.Object);

        // Act
        await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        manejador.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task SubirAdifAsync_ConFirmaFallida_DevuelveElMensajeDelFirmador()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        Mock<IFirmadorLoTW> firmador = new();
        firmador.Setup(f => f.FirmarAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoFirma(false, null, ErrorFirma.CertificadoNoValido, "Certificado caducado."));
        ClienteLoTW cliente = CrearCliente(manejador, firmador.Object);

        // Act
        ResultadoSubida resultado = await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        resultado.Mensaje.Should().Be("Certificado caducado.");
    }

    [Fact]
    public async Task SubirAdifAsync_ConFirmaCorrecta_SubeElFicheroFirmadoYNoElAdifPlano()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("5 accepted, 0 rejected") });
        ClienteLoTW cliente = CrearCliente(manejador, CrearFirmadorCorrecto().Object);

        // Act
        await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        string cuerpo = Encoding.UTF8.GetString(manejador.Cuerpos.Single());
        (cuerpo.Contains("CONTENIDO-FIRMADO-TQ8"), cuerpo.Contains(AdifPlano)).Should().Be((true, false));
    }

    [Fact]
    public async Task SubirAdifAsync_ConFirmaCorrecta_UsaElCampoUpfileYNombreTq8()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok queued") });
        ClienteLoTW cliente = CrearCliente(manejador, CrearFirmadorCorrecto().Object);

        // Act
        await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        string cuerpo = Encoding.UTF8.GetString(manejador.Cuerpos.Single());
        (cuerpo.Contains("name=upfile"), cuerpo.Contains(".tq8")).Should().Be((true, true));
    }

    [Fact]
    public async Task SubirAdifAsync_ConFirmaCorrecta_HacePostALaRutaDeSubidaConfigurada()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok queued") });
        ClienteLoTW cliente = CrearCliente(manejador, CrearFirmadorCorrecto().Object);

        // Act
        await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        (manejador.Peticiones.Single().Method, manejador.Peticiones.Single().RequestUri!.AbsolutePath)
            .Should().Be((HttpMethod.Post, "/lotw/upload"));
    }

    [Fact]
    public async Task SubirAdifAsync_ConIndicativoPropio_LoPasaAlFirmador()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok queued") });
        Mock<IFirmadorLoTW> firmador = CrearFirmadorCorrecto();
        ClienteLoTW cliente = CrearCliente(manejador, firmador.Object);

        // Act
        await cliente.SubirAdifAsync(AdifPlano, "EC4CLUB");

        // Assert
        firmador.Verify(f => f.FirmarAsync(AdifPlano, "EC4CLUB", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SubirAdifAsync_ConError503_EsFalloTransitorio()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("caido") });
        ClienteLoTW cliente = CrearCliente(manejador, CrearFirmadorCorrecto().Object);

        // Act
        ResultadoSubida resultado = await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        (resultado.Exitoso, resultado.EsFalloTransitorio).Should().Be((false, true));
    }

    [Fact]
    public async Task SubirAdifAsync_ConError400_NoEsFalloTransitorio()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("mal") });
        ClienteLoTW cliente = CrearCliente(manejador, CrearFirmadorCorrecto().Object);

        // Act
        ResultadoSubida resultado = await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        (resultado.Exitoso, resultado.EsFalloTransitorio).Should().Be((false, false));
    }

    [Fact]
    public async Task SubirAdifAsync_SinConexion_EsFalloTransitorio()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => throw new HttpRequestException("sin red"));
        ClienteLoTW cliente = CrearCliente(manejador, CrearFirmadorCorrecto().Object);

        // Act
        ResultadoSubida resultado = await cliente.SubirAdifAsync(AdifPlano);

        // Assert
        (resultado.Exitoso, resultado.EsFalloTransitorio).Should().Be((false, true));
    }

    [Fact]
    public async Task SubirAdifAsync_ConAdifVacio_NoLlamaAlFirmador()
    {
        // Arrange
        ManejadorHttpFalso manejador = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        Mock<IFirmadorLoTW> firmador = CrearFirmadorCorrecto();
        ClienteLoTW cliente = CrearCliente(manejador, firmador.Object);

        // Act
        await cliente.SubirAdifAsync("  ");

        // Assert
        firmador.Verify(f => f.FirmarAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Mock<IFirmadorLoTW> CrearFirmadorCorrecto()
    {
        Mock<IFirmadorLoTW> firmador = new();
        firmador.Setup(f => f.FirmarAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoFirma(true, _contenidoFirmado, ErrorFirma.Ninguno, "ok"));
        return firmador;
    }

    private static ClienteLoTW CrearCliente(ManejadorHttpFalso manejador, IFirmadorLoTW? firmador)
    {
        HttpClient http = new(manejador);
        ConfiguracionLoTW configuracion = new() { IndicativoPropio = "EA4ABC", Usuario = "EA4ABC" };
        return new ClienteLoTW(http, configuracion, NullLogger<ClienteLoTW>.Instance, firmador);
    }
}
