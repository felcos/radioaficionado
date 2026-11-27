using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Servicios.Demo;

namespace RadioAficionado.Web.Tests.Demo;

/// <summary>Pruebas de la regla "sin sesion = demostracion; con sesion = tus datos" y del filtrado en memoria.</summary>
public sealed class ServicioDatosWebTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 26, 18, 30, 7, TimeSpan.Zero);

    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly Mock<UserManager<UsuarioRadio>> _gestor;
    private readonly ProveedorDatosDemoWeb _demo = new(new RelojFijo(Ahora));
    private readonly ServicioDatosWeb _servicio;

    public ServicioDatosWebTests()
    {
        _gestor = new Mock<UserManager<UsuarioRadio>>(
            new Mock<IUserStore<UsuarioRadio>>().Object,
            new Mock<IOptions<IdentityOptions>>().Object,
            new Mock<IPasswordHasher<UsuarioRadio>>().Object,
            Array.Empty<IUserValidator<UsuarioRadio>>(),
            Array.Empty<IPasswordValidator<UsuarioRadio>>(),
            new Mock<ILookupNormalizer>().Object,
            new Mock<IdentityErrorDescriber>().Object,
            new Mock<IServiceProvider>().Object,
            new Mock<ILogger<UserManager<UsuarioRadio>>>().Object);
        _servicio = new ServicioDatosWeb(_repositorio.Object, _gestor.Object, _demo);
    }

    private static ClaimsPrincipal Anonimo() => new(new ClaimsIdentity());

    private static ClaimsPrincipal ConSesion() => new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "ea4abc") }, "Prueba"));

    private static Qso CrearQso(string propio, string contacto, int horasAtras = 2, long hz = 14_074_000, ModoOperacion modo = ModoOperacion.FT8)
    {
        return Qso.Crear(new Indicativo(propio), new Indicativo(contacto), DateTimeOffset.UtcNow.AddHours(-horasAtras), Frecuencia.DesdeHz(hz), modo, "59");
    }

    [Fact]
    public async Task ObtenerQsosAsync_Anonimo_DevuelveDemoSinTocarLaBaseDeDatos()
    {
        // Act
        ResultadoDatosWeb resultado = await _servicio.ObtenerQsosAsync(Anonimo(), false, CancellationToken.None);

        // Assert
        resultado.Origen.Should().Be(OrigenDatosWeb.Demo);
        resultado.EsDemo.Should().BeTrue();
        resultado.Qsos.Should().HaveCount(ProveedorDatosDemoWeb.TotalQsosDemo);
        _repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ObtenerQsosAsync_ConSesionYDemoExplicita_DevuelveDemoSinConsultarDatosPropios()
    {
        // Act
        ResultadoDatosWeb resultado = await _servicio.ObtenerQsosAsync(ConSesion(), true, CancellationToken.None);

        // Assert
        resultado.EsDemo.Should().BeTrue();
        _repositorio.VerifyNoOtherCalls();
        _gestor.Verify(g => g.GetUserAsync(It.IsAny<ClaimsPrincipal>()), Times.Never);
    }

    [Fact]
    public async Task ObtenerQsosAsync_ConSesion_DevuelveSoloContactosPropiosYNingunoDeDemo()
    {
        // Arrange
        _gestor.Setup(g => g.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(new UsuarioRadio { Indicativo = "ea4abc" });
        Qso propio = CrearQso("EA4ABC", "DL1XYZ");
        Qso meContactaron = CrearQso("W1AW", "EA4ABC");
        _repositorio.Setup(r => r.BuscarPorIndicativoAsync(new Indicativo("EA4ABC"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Qso> { propio, meContactaron });

        // Act
        ResultadoDatosWeb resultado = await _servicio.ObtenerQsosAsync(ConSesion(), false, CancellationToken.None);

        // Assert
        resultado.Origen.Should().Be(OrigenDatosWeb.Propios);
        resultado.Qsos.Should().ContainSingle().Which.Should().BeSameAs(propio);
        resultado.Indicativo.Should().Be("EA4ABC");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("###")]
    public async Task ObtenerQsosAsync_ConSesionSinIndicativoValido_NoSustituyePorDemo(string indicativo)
    {
        // Arrange
        _gestor.Setup(g => g.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(new UsuarioRadio { Indicativo = indicativo });

        // Act
        ResultadoDatosWeb resultado = await _servicio.ObtenerQsosAsync(ConSesion(), false, CancellationToken.None);

        // Assert
        resultado.Origen.Should().Be(OrigenDatosWeb.SinIndicativo);
        resultado.Qsos.Should().BeEmpty();
        resultado.EsDemo.Should().BeFalse();
        _repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ObtenerQsosAsync_UsuarioNulo_LanzaArgumentNullException()
    {
        // Act
        Func<Task> accion = () => _servicio.ObtenerQsosAsync(null!, false, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Filtrar_PorIndicativoParcialBandaYModo_DevuelveSoloCoincidencias()
    {
        // Arrange
        Qso a = CrearQso("EA4ABC", "DL1XYZ", hz: 14_074_000, modo: ModoOperacion.FT8);
        Qso b = CrearQso("EA4ABC", "DL2AAA", hz: 7_074_000, modo: ModoOperacion.FT8);
        Qso c = CrearQso("EA4ABC", "W1AW", hz: 14_250_000, modo: ModoOperacion.SSB);
        List<Qso> todos = new() { a, b, c };

        // Act
        IReadOnlyList<Qso> porIndicativo = ConsultaQsosEnMemoria.Filtrar(todos, new FiltroQso(Indicativo: "dl"));
        IReadOnlyList<Qso> porBanda = ConsultaQsosEnMemoria.Filtrar(todos, new FiltroQso(Banda: BandaRadio.Banda20m));
        IReadOnlyList<Qso> porModo = ConsultaQsosEnMemoria.Filtrar(todos, new FiltroQso(Modo: ModoOperacion.SSB));

        // Assert
        porIndicativo.Should().Equal(a, b);
        porBanda.Should().Equal(a, c);
        porModo.Should().Equal(c);
    }

    [Fact]
    public void Filtrar_FechaHastaIncluyeElDiaCompleto()
    {
        // Arrange
        DateTimeOffset tarde = new(2026, 3, 10, 23, 30, 0, TimeSpan.Zero);
        Qso qso = Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("DL1XYZ"), tarde, Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, "59");

        // Act
        IReadOnlyList<Qso> incluido = ConsultaQsosEnMemoria.Filtrar(new List<Qso> { qso }, new FiltroQso(FechaHasta: new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero)));
        IReadOnlyList<Qso> excluido = ConsultaQsosEnMemoria.Filtrar(new List<Qso> { qso }, new FiltroQso(FechaHasta: new DateTimeOffset(2026, 3, 9, 0, 0, 0, TimeSpan.Zero)));

        // Assert
        incluido.Should().HaveCount(1);
        excluido.Should().BeEmpty();
    }

    [Fact]
    public void Paginar_DevuelveLaPaginaPedidaYElTotalFiltrado()
    {
        // Arrange
        IReadOnlyList<Qso> qsos = _demo.ObtenerQsos();

        // Act
        ResultadoPaginado<Qso> segunda = ConsultaQsosEnMemoria.Paginar(qsos, 2, 25, null);
        ResultadoPaginado<Qso> fueraDeRango = ConsultaQsosEnMemoria.Paginar(qsos, 999, 25, null);

        // Assert
        segunda.Elementos.Should().HaveCount(25);
        segunda.Elementos[0].Should().BeSameAs(qsos[25]);
        segunda.TotalElementos.Should().Be(qsos.Count);
        fueraDeRango.Elementos.Should().BeEmpty();
    }
}
