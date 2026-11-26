using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>Pruebas unitarias de las piezas del servidor movil: tickets, limitador, versiones, espectro por suscripcion y claves.</summary>
public sealed class ServiciosMovilUnitariosTests
{
    [Fact]
    public void Ticket_Consumir_SoloValeUnaVez()
    {
        // Arrange
        TicketsHub tickets = new(new RelojDePrueba(), 30);
        TicketHubMovil ticket = tickets.Emitir("u1", "ea4aaa", Guid.NewGuid(), "sello");

        // Act
        (string Usuario, string Nombre, Guid Dispositivo, string Sello)? primero = tickets.Consumir(ticket.Ticket);
        (string Usuario, string Nombre, Guid Dispositivo, string Sello)? segundo = tickets.Consumir(ticket.Ticket);

        // Assert
        primero.Should().NotBeNull();
        segundo.Should().BeNull();
    }

    [Fact]
    public void Ticket_Consumir_CaducaALos30Segundos()
    {
        // Arrange
        RelojDePrueba reloj = new();
        TicketsHub tickets = new(reloj, 30);
        TicketHubMovil ticket = tickets.Emitir("u1", "ea4aaa", Guid.NewGuid(), "sello");
        reloj.Avanzar(TimeSpan.FromSeconds(31));

        // Act
        (string Usuario, string Nombre, Guid Dispositivo, string Sello)? resultado = tickets.Consumir(ticket.Ticket);

        // Assert
        resultado.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("inventado")]
    public void Ticket_Consumir_ValoresInvalidos_DevuelveNull(string? valor)
    {
        // Arrange
        TicketsHub tickets = new(new RelojDePrueba(), 30);

        // Act
        (string Usuario, string Nombre, Guid Dispositivo, string Sello)? resultado = tickets.Consumir(valor);

        // Assert
        resultado.Should().BeNull();
    }

    [Theory]
    [InlineData("https://h/hubs/relay-rig?ticket=abc123&x=1", "https://h/hubs/relay-rig?ticket=***&x=1")]
    [InlineData("/hubs/relay-rig?access_token=zzz", "/hubs/relay-rig?access_token=***")]
    [InlineData("/sin/secreto", "/sin/secreto")]
    public void Enmascarar_OcultaElTicketYElToken(string entrada, string esperado)
    {
        // Act
        string resultado = EnmascaradorTickets.Enmascarar(entrada);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public void Limitador_SuperadoElLimite_RechazaYDespuesDeUnMinutoVuelveAPermitir()
    {
        // Arrange
        RelojDePrueba reloj = new();
        LimitadorLoginMovil limitador = new(reloj, 2);
        limitador.Intentar("1.2.3.4");
        limitador.Intentar("1.2.3.4");

        // Act
        (bool permitido, int espera) = limitador.Intentar("1.2.3.4");
        reloj.Avanzar(TimeSpan.FromSeconds(61));
        (bool despues, _) = limitador.Intentar("1.2.3.4");

        // Assert
        permitido.Should().BeFalse();
        espera.Should().BeGreaterThan(0);
        despues.Should().BeTrue();
    }

    [Fact]
    public void Limitador_OtraDireccion_TieneSuPropioCupo()
    {
        // Arrange
        LimitadorLoginMovil limitador = new(new RelojDePrueba(), 1);
        limitador.Intentar("1.1.1.1");

        // Act
        (bool permitido, _) = limitador.Intentar("2.2.2.2");

        // Assert
        permitido.Should().BeTrue();
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0", true)]
    [InlineData("1.2.0", "1.0.0", true)]
    [InlineData("0.9.9", "1.0.0", false)]
    [InlineData("no-es-version", "1.0.0", false)]
    [InlineData(null, "1.0.0", false)]
    [InlineData("0.0.1", "", true)]
    public void CumpleMinima_CompararVersiones(string? version, string? minima, bool esperado)
    {
        // Act
        bool resultado = VersionProtocoloRelay.CumpleMinima(version, minima);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public void ReductorEspectro_LineaGrande_ConservaLosMaximosYAjustaLaResolucion()
    {
        // Arrange
        byte[] datos = new byte[2048];
        datos[1000] = 200;
        LineaEspectroRemotaDto linea = new(datos, 10.0, 14_000_000);

        // Act
        LineaEspectroRemotaDto reducida = ReductorEspectro.Reducir(linea);

        // Assert
        reducida.MagnitudesComprimidas.Length.Should().BeLessThanOrEqualTo(ReductorEspectro.MaxBinsBajoConsumo);
        reducida.MagnitudesComprimidas.Max().Should().Be(200);
        reducida.ResolucionHz.Should().BeGreaterThan(10.0);
    }

    [Fact]
    public void ReductorEspectro_LineaPequena_NoLaToca()
    {
        // Arrange
        LineaEspectroRemotaDto linea = new(new byte[100], 10.0, 14_000_000);

        // Act
        LineaEspectroRemotaDto resultado = ReductorEspectro.Reducir(linea);

        // Assert
        resultado.Should().BeSameAs(linea);
    }

    [Fact]
    public void Suscripciones_NavegadorPorDefecto_RecibeEspectroYDecodificacionesYElMovilNada()
    {
        // Arrange
        RegistroSuscripciones registro = new();
        registro.SuscribirPorDefecto("web1", "u1");
        registro.SinSuscripciones("movil1", "u1");

        // Act
        IReadOnlyList<string> espectro = registro.ConexionesEspectro("u1", false);
        IReadOnlyList<string> decodificaciones = registro.ConexionesDecodificaciones("u1");

        // Assert
        espectro.Should().BeEquivalentTo("web1");
        decodificaciones.Should().BeEquivalentTo("web1");
    }

    [Fact]
    public void Suscripciones_MovilEligeBajoConsumo_VaPorElNivelReducidoYNoPorElNormal()
    {
        // Arrange
        RegistroSuscripciones registro = new();
        registro.SinSuscripciones("movil1", "u1");

        // Act
        registro.EstablecerEspectro("movil1", "u1", new SuscripcionEspectro(true, 2));

        // Assert
        registro.ConexionesEspectro("u1", true).Should().BeEquivalentTo("movil1");
        registro.ConexionesEspectro("u1", false).Should().BeEmpty();
    }

    [Fact]
    public void Suscripciones_OtroUsuario_NoApareceEnLasConexionesDeU1()
    {
        // Arrange
        RegistroSuscripciones registro = new();
        registro.SuscribirPorDefecto("webU2", "u2");

        // Act
        IReadOnlyList<string> espectro = registro.ConexionesEspectro("u1", false);

        // Assert
        espectro.Should().BeEmpty();
    }

    [Fact]
    public void Suscripciones_Quitar_DejaDeRecibir()
    {
        // Arrange
        RegistroSuscripciones registro = new();
        registro.SuscribirPorDefecto("web1", "u1");

        // Act
        registro.Quitar("web1");

        // Assert
        registro.ConexionesEspectro("u1", false).Should().BeEmpty();
    }

    private static (HubTunelServicio Hub, Mock<IClienteHubRelay> Relay, Mock<IHubClients<IClienteHubRelay>> Clientes) CrearTunel(RegistroSuscripciones registro)
    {
        Mock<IClienteHubRelay> relay = new();
        Mock<IHubContext<HubRelayRig, IClienteHubRelay>> contextoRelay = new();
        Mock<IHubClients<IClienteHubRelay>> clientes = new();
        clientes.Setup(c => c.Clients(It.IsAny<IReadOnlyList<string>>())).Returns(relay.Object);
        clientes.Setup(c => c.User(It.IsAny<string>())).Returns(relay.Object);
        contextoRelay.SetupGet(c => c.Clients).Returns(clientes.Object);
        HubTunelServicio hub = new(new RegistroServiciosConectados(), contextoRelay.Object, NullLogger<HubTunelServicio>.Instance, null, registro);
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "u1") }, "clave")));
        hub.Context = contexto.Object;
        return (hub, relay, clientes);
    }

    [Fact]
    public async Task Tunel_Espectro_LlegaAlNavegadorSuscritoPorDefectoYNoAlMovilSinSuscripcion()
    {
        // Arrange
        RegistroSuscripciones registro = new();
        registro.SuscribirPorDefecto("web1", "u1");
        registro.SinSuscripciones("movil1", "u1");
        (HubTunelServicio hub, Mock<IClienteHubRelay> relay, Mock<IHubClients<IClienteHubRelay>> clientes) = CrearTunel(registro);

        // Act
        await hub.ReportarLineaEspectro(new LineaEspectroRemotaDto(new byte[1024], 10, 14_000_000));

        // Assert
        clientes.Verify(c => c.Clients(It.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "web1")), Times.Once);
        relay.Verify(r => r.RecibirLineaEspectro(It.IsAny<LineaEspectroRemotaDto>()), Times.Once);
    }

    [Fact]
    public async Task Tunel_Espectro_MovilEnBajoConsumo_RecibeLineaReducida()
    {
        // Arrange
        RegistroSuscripciones registro = new();
        registro.SinSuscripciones("movil1", "u1");
        registro.EstablecerEspectro("movil1", "u1", new SuscripcionEspectro(true, 1));
        (HubTunelServicio hub, Mock<IClienteHubRelay> relay, _) = CrearTunel(registro);

        // Act
        await hub.ReportarLineaEspectro(new LineaEspectroRemotaDto(new byte[4096], 10, 14_000_000));

        // Assert
        relay.Verify(r => r.RecibirLineaEspectro(It.Is<LineaEspectroRemotaDto>(l => l.MagnitudesComprimidas.Length <= ReductorEspectro.MaxBinsBajoConsumo)), Times.Once);
    }

    [Fact]
    public async Task Tunel_Decodificaciones_SoloALosSuscritos()
    {
        // Arrange
        RegistroSuscripciones registro = new();
        registro.SinSuscripciones("movil1", "u1");
        (HubTunelServicio hub, Mock<IClienteHubRelay> relay, _) = CrearTunel(registro);
        MensajeDecodificadoRemotoDto mensaje = new(DateTime.UtcNow, 1500, -10, 0.1, "FT8", "CQ EA4AAA IN80", "EA4AAA", null, "IN80", null, "#fff");

        // Act
        await hub.ReportarMensajeDecodificado(mensaje);

        // Assert
        relay.Verify(r => r.RecibirMensajeDecodificado(It.IsAny<MensajeDecodificadoRemotoDto>()), Times.Never);
    }

    [Fact]
    public void Sanear_ElMovilNoPuedeSuplantarOtroClienteNiForzarLaLiberacion()
    {
        // Arrange
        ComandoRemotoRig comando = ComandoRemotoRig.Crear(
            TipoComandoRig.CambiarPtt, "u1", new Dictionary<string, string> { ["valor"] = "false", ["clienteId"] = "web:otro", ["forzar"] = "true" });
        Guid dispositivo = Guid.NewGuid();

        // Act
        ComandoRemotoRig saneado = HubRelayRig.Sanear(comando, "u1", dispositivo.ToString("N"), HubRelayRig.PrefijoClienteMovil);

        // Assert
        saneado.Payload["clienteId"].Should().Be("movil:" + dispositivo.ToString("N"));
        saneado.Payload.Should().NotContainKey("forzar");
    }

    [Fact]
    public void AnilloDeClaves_SinRuta_NoEsPersistenteYAvisa()
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarDataProtectionWeb(new ConfigurationBuilder().Build());
        using ServiceProvider proveedor = servicios.BuildServiceProvider();

        // Act
        EstadoAnilloClaves estado = proveedor.GetRequiredService<VerificadorAnilloClaves>().Comprobar();

        // Assert
        estado.Persistente.Should().BeFalse();
        estado.Aviso.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void AnilloDeClaves_ConRuta_EsPersistenteYLasClavesSobrevivenAlReinicio()
    {
        // Arrange
        string carpeta = Path.Combine(Path.GetTempPath(), "anillo_" + Guid.NewGuid().ToString("N"));
        IConfiguration configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [ConfiguracionDataProtectionWeb.ClaveRuta] = carpeta })
            .Build();
        string Proteger()
        {
            ServiceCollection servicios = new();
            servicios.AddLogging();
            servicios.AgregarDataProtectionWeb(configuracion);
            using ServiceProvider p = servicios.BuildServiceProvider();
            return p.GetRequiredService<IDataProtectionProvider>().CreateProtector("prueba").Protect("secreto");
        }

        try
        {
            // Act
            string protegido = Proteger();
            ServiceCollection segundo = new();
            segundo.AddLogging();
            segundo.AgregarDataProtectionWeb(configuracion);
            using ServiceProvider reinicio = segundo.BuildServiceProvider();
            string recuperado = reinicio.GetRequiredService<IDataProtectionProvider>().CreateProtector("prueba").Unprotect(protegido);
            EstadoAnilloClaves estado = reinicio.GetRequiredService<VerificadorAnilloClaves>().Comprobar();

            // Assert
            recuperado.Should().Be("secreto");
            estado.Persistente.Should().BeTrue();
            estado.ClavesActivas.Should().BeGreaterThan(0);
            Directory.GetFiles(carpeta, "key-*.xml").Should().NotBeEmpty();
        }
        finally
        {
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, true);
            }
        }
    }

    [Fact]
    public void OpcionesMovil_ValoresPorDefecto_SonLosDelPrp()
    {
        // Act
        OpcionesMovil opciones = new();

        // Assert
        opciones.DuracionTokenMinutos.Should().Be(15);
        opciones.DiasInactividad.Should().Be(30);
        opciones.DiasAbsolutos.Should().Be(90);
        opciones.GraciaRotacionSegundos.Should().Be(60);
        opciones.SegundosTicketHub.Should().Be(30);
    }

    [Fact]
    public void ClaimsMovil_ObtenerDispositivo_SesionDeNavegadorDevuelveNull()
    {
        // Arrange
        ClaimsPrincipal navegador = new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "u1") }, "cookie"));

        // Act
        Guid? dispositivo = ClaimsMovil.ObtenerDispositivo(navegador);

        // Assert
        dispositivo.Should().BeNull();
    }
}
