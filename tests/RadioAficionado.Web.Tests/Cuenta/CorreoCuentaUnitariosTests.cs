using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Tests.Movil;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>
/// Pruebas unitarias del limitador de envios, la codificacion de tokens y los enviadores de correo.
/// </summary>
public sealed class CorreoCuentaUnitariosTests
{
    [Fact]
    public void Permitir_SuperadoElMaximo_Deniega()
    {
        // Arrange
        LimitadorEnviosCorreo limitador = new(new RelojDePrueba());

        // Act
        bool[] resultados = Enumerable.Range(0, 4).Select(_ => limitador.Permitir("k", 3, TimeSpan.FromHours(1))).ToArray();

        // Assert
        resultados.Should().Equal(true, true, true, false);
    }

    [Fact]
    public void Permitir_PasadaLaVentana_VuelveAPermitir()
    {
        // Arrange
        RelojDePrueba reloj = new();
        LimitadorEnviosCorreo limitador = new(reloj);
        limitador.Permitir("k", 1, TimeSpan.FromHours(1));

        // Act
        reloj.Avanzar(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        bool permitido = limitador.Permitir("k", 1, TimeSpan.FromHours(1));

        // Assert
        permitido.Should().BeTrue();
    }

    [Fact]
    public void Permitir_ClavesDistintas_NoSeAfectan()
    {
        // Arrange
        LimitadorEnviosCorreo limitador = new(new RelojDePrueba());
        limitador.Permitir("a", 1, TimeSpan.FromHours(1));

        // Act
        bool permitido = limitador.Permitir("b", 1, TimeSpan.FromHours(1));

        // Assert
        permitido.Should().BeTrue();
    }

    [Fact]
    public void DecodificarToken_IdaYVuelta_DevuelveElOriginal()
    {
        // Arrange
        const string original = "CfDJ8N+/abc==token";

        // Act
        string? resultado = ServicioCorreosCuenta.DecodificarToken(ServicioCorreosCuenta.CodificarToken(original));

        // Assert
        resultado.Should().Be(original);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("***no-es-base64***")]
    public void DecodificarToken_EntradaInvalida_DevuelveNull(string? entrada)
    {
        // Arrange / Act
        string? resultado = ServicioCorreosCuenta.DecodificarToken(entrada);

        // Assert
        resultado.Should().BeNull();
    }

    [Fact]
    public void OpcionesSmtp_SinHostORemitente_NoEstaConfigurado()
    {
        // Arrange
        OpcionesSmtp sinHost = new() { Remitente = "a@b.c" };
        OpcionesSmtp completo = new() { Host = "smtp.ejemplo.test", Remitente = "a@b.c" };

        // Act / Assert
        sinHost.EstaConfigurado.Should().BeFalse();
        completo.EstaConfigurado.Should().BeTrue();
    }

    [Fact]
    public async Task EnviadorCorreoRegistro_Enviar_EscribeElEnlaceEnElLog()
    {
        // Arrange
        ProveedorLogCaptura captura = new();
        using ILoggerFactory fabrica = LoggerFactory.Create(b => b.AddProvider(captura));
        EnviadorCorreoRegistro enviador = new(fabrica.CreateLogger<EnviadorCorreoRegistro>());

        // Act
        await enviador.EnviarAsync(new MensajeCorreo("a@b.c", "Asunto", "Cuerpo", "https://x/enlace?token=abc"));

        // Assert
        captura.Mensajes.Should().ContainSingle().Which.Should().Contain("https://x/enlace?token=abc");
    }

    [Fact]
    public async Task EnviadorCorreoRegistro_MensajeNulo_Lanza()
    {
        // Arrange
        EnviadorCorreoRegistro enviador = new(NullLogger<EnviadorCorreoRegistro>.Instance);

        // Act
        Func<Task> accion = () => enviador.EnviarAsync(null!);

        // Assert
        await accion.Should().ThrowAsync<ArgumentNullException>();
    }

    [Theory]
    [InlineData(null, typeof(EnviadorCorreoRegistro))]
    [InlineData("smtp.ejemplo.test", typeof(EnviadorCorreoSmtp))]
    public void Selector_SegunSmtp_ElijeElEnviadorCorrecto(string? host, Type esperado)
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.Configure<OpcionesCorreo>(o =>
        {
            o.Smtp.Host = host;
            o.Smtp.Remitente = "no-responder@ejemplo.test";
        });
        using ServiceProvider proveedor = servicios.BuildServiceProvider();

        // Act
        IEnviadorCorreo enviador = SelectorEnviadorCorreo.Crear(proveedor);

        // Assert
        enviador.Should().BeOfType(esperado);
    }
}
