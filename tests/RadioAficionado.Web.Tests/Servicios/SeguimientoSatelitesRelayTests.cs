using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Servicios;

/// <summary>
/// Seguimiento de satelites en la Web publica: solo lectura. El estado llega al navegador del propietario sin ubicacion de la estacion,
/// y la unica orden que puede cruzar el relay es la parada (DetenerSeguimiento), con el mismo saneado que el resto de comandos.
/// </summary>
public sealed class SeguimientoSatelitesRelayTests
{
    private static EstadoSeguimientoRemotoDto Estado() => new("siguiendo", "RS-44", 123.4, 45.6, 300, 0, false, false);

    private static (HubTunelServicio Hub, Mock<IClienteHubRelay> Relay, Mock<IHubClients<IClienteHubRelay>> Clientes) Crear(string? usuario)
    {
        Mock<IClienteHubRelay> relay = new();
        Mock<IHubContext<HubRelayRig, IClienteHubRelay>> contextoRelay = new();
        Mock<IHubClients<IClienteHubRelay>> clientes = new();
        clientes.Setup(c => c.User(It.IsAny<string>())).Returns(relay.Object);
        contextoRelay.SetupGet(c => c.Clients).Returns(clientes.Object);
        HubTunelServicio hub = new(new RegistroServiciosConectados(), contextoRelay.Object, NullLogger<HubTunelServicio>.Instance);
        Mock<HubCallerContext> contexto = new();
        ClaimsIdentity identidad = usuario is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuario) }, "clave");
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(identidad));
        hub.Context = contexto.Object;
        return (hub, relay, clientes);
    }

    [Fact]
    public async Task ReportarEstadoSeguimiento_ElServicioDeUnUsuario_LlegaSoloAlNavegadorDeEseUsuario()
    {
        // Arrange
        (HubTunelServicio hub, Mock<IClienteHubRelay> relay, Mock<IHubClients<IClienteHubRelay>> clientes) = Crear("u1");

        // Act
        await hub.ReportarEstadoSeguimiento(Estado());

        // Assert
        clientes.Verify(c => c.User("u1"), Times.Once);
        relay.Verify(r => r.RecibirEstadoSeguimiento(It.Is<EstadoSeguimientoRemotoDto>(e => e.Satelite == "RS-44" && e.Estado == "siguiendo")), Times.Once);
    }

    [Fact]
    public async Task ReportarEstadoSeguimiento_SinUsuarioAutenticado_NoSeReenviaANadie()
    {
        // Arrange
        (HubTunelServicio hub, Mock<IClienteHubRelay> relay, _) = Crear(null);

        // Act
        await hub.ReportarEstadoSeguimiento(Estado());

        // Assert
        relay.Verify(r => r.RecibirEstadoSeguimiento(It.IsAny<EstadoSeguimientoRemotoDto>()), Times.Never);
    }

    [Fact]
    public void ElContratoRemoto_NoLlevaUbicacionNiConfiguracionDelRotor()
    {
        // Act
        string[] propiedades = typeof(EstadoSeguimientoRemotoDto).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name.ToLowerInvariant()).ToArray();

        // Assert
        propiedades.Should().NotContain(new[] { "latitud", "longitud", "ubicacion", "localizador", "puerto", "limites", "rotor" });
        propiedades.Should().Contain(new[] { "estado", "azimut", "elevacion" });
    }

    [Fact]
    public void DetenerSeguimiento_EsUnComandoDelContratoQueElRelayAdmiteYSanea()
    {
        // Arrange
        ComandoRemotoRig comando = ComandoRemotoRig.Crear(TipoComandoRig.DetenerSeguimiento, "u1", new Dictionary<string, string> { ["clienteId"] = "falso" });

        // Act
        ComandoRemotoRig saneado = HubRelayRig.Sanear(comando, "u1", "nav-1");

        // Assert
        saneado.Tipo.Should().Be(TipoComandoRig.DetenerSeguimiento);
        saneado.Payload["clienteId"].Should().Be("web:nav-1");
        saneado.UsuarioId.Should().Be("u1");
    }

    [Fact]
    public void DetenerSeguimiento_TieneElValorNumericoQueUsaElNavegador()
    {
        // Assert (controlRemoto.js usa 22; los valores existentes no se renumeran)
        ((int)TipoComandoRig.DetenerSeguimiento).Should().Be(22);
        ((int)TipoComandoRig.LatidoPtt).Should().Be(18);
    }

    [Fact]
    public void ElScriptDeLaWeb_SoloOfreceLaParadaDelSeguimiento()
    {
        // Arrange
        string js = File.ReadAllText(BuscarJs());

        // Assert
        js.Should().Contain("'DetenerSeguimiento': 22");
        js.Should().NotContain("IniciarSeguimiento");
        js.Should().NotContain("MoverRotor");
        js.Should().NotContain("/api/seguimiento-satelites");
    }

    private static string BuscarJs()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            string candidato = Path.Combine(d.FullName, "src", "RadioAficionado.Web", "wwwroot", "js", "controlRemoto.js");
            if (File.Exists(candidato))
            {
                return candidato;
            }

            d = d.Parent;
        }

        throw new FileNotFoundException("controlRemoto.js");
    }
}
