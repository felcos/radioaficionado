using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;
using ConfirmacionDescarga = RadioAficionado.Dominio.Interfaces.ConfirmacionQso;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests de la descarga, cruce y persistencia de confirmaciones, y de la resolución de credenciales protegidas.
/// </summary>
public sealed class ServicioConfirmacionesDescargaTests : IDisposable
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ContextoSqliteEnMemoria _bd = new();
    private readonly Mock<IClienteLoTW> _lotw = new();
    private readonly Mock<IClienteEQsl> _eqsl = new();
    private readonly Mock<IClienteClubLog> _clublog = new();
    private readonly Mock<IAlmacenCredenciales> _almacen = new();
    private readonly ConfiguracionLoTW _configLoTW = new() { Usuario = "EA4ABC", Password = string.Empty, IndicativoPropio = "EA4ABC" };
    private readonly ConfiguracionEQsl _configEQsl = new() { Usuario = "EA4ABC", Password = string.Empty };
    private readonly ConfiguracionClubLog _configClubLog = new() { Email = "a@b.com", Password = string.Empty, Indicativo = "EA4ABC", ApiKey = "k" };

    public void Dispose()
    {
        _bd.Dispose();
    }

    [Fact]
    public async Task DescargarYCruzarAsync_ConConfirmacionQueCoincide_MarcaElContactoComoConfirmadoConLaFecha()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("W1AW", "20250601", "120000", "20250603"));
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoDescarga resultado = await servicio.DescargarYCruzarAsync(ServicioExterno.LoTW);

        // Assert
        resultado.NuevasConfirmadas.Should().Be(1);
        RegistroConfirmacion registro = await _bd.Registros.SingleAsync(r => r.QsoId == qso.Id);
        registro.Should().Match<RegistroConfirmacion>(r =>
            r.Estado == EstadoConfirmacion.Confirmado && r.FechaConfirmacion == new DateTimeOffset(2025, 6, 3, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task ConsultarConfirmacionesAsync_ConConfirmacionQueCoincide_DevuelveLaConfirmacion()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("W1AW", "20250601", "120000", "20250603"));
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        IReadOnlyList<ConfirmacionDescarga> confirmaciones = await servicio.ConsultarConfirmacionesAsync(ServicioExterno.LoTW);

        // Assert
        confirmaciones.Should().ContainSingle(c => c.QsoId == qso.Id && c.Servicio == ServicioExterno.LoTW && c.Estado == "Confirmado");
    }

    [Fact]
    public async Task DescargarYCruzarAsync_ConConfirmacionSinContacto_LaIgnoraYLaCuenta()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("JA1ABC", "20250601", "120000", "20250603"));
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoDescarga resultado = await servicio.DescargarYCruzarAsync(ServicioExterno.LoTW);

        // Assert
        (resultado.Ignoradas, resultado.NuevasConfirmadas).Should().Be((1, 0));
        (await _bd.Registros.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task DescargarYCruzarAsync_RepetidaDosVeces_NoDuplicaNiReconfirma()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("W1AW", "20250601", "120000", "20250603"));
        ServicioConfirmaciones servicio = CrearServicio();
        await servicio.DescargarYCruzarAsync(ServicioExterno.LoTW);

        // Act
        ResultadoDescarga segunda = await servicio.DescargarYCruzarAsync(ServicioExterno.LoTW);

        // Assert
        (segunda.NuevasConfirmadas, segunda.YaConfirmadas).Should().Be((0, 1));
        (await _bd.Registros.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task DescargarYCruzarAsync_ConContactoYaEnviado_LoPasaDeEnviadoAConfirmado()
    {
        // Arrange
        Qso qso = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RegistroConfirmacion enviado = RegistroConfirmacion.Crear(qso.Id, ServicioExterno.LoTW);
        enviado.MarcarEnviado(_ahora);
        _bd.Contexto.RegistrosConfirmacion.Add(enviado);
        await _bd.Contexto.SaveChangesAsync();
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("W1AW", "20250601", "120000", "20250603"));
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.DescargarYCruzarAsync(ServicioExterno.LoTW);

        // Assert
        (await _bd.Registros.SingleAsync()).Estado.Should().Be(EstadoConfirmacion.Confirmado);
    }

    [Fact]
    public async Task DescargarYCruzarAsync_ConVariosContactosCercanos_ConfirmaSoloElMasCercanoYAvisaAmbiguedad()
    {
        // Arrange
        Qso lejano = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:20:00Z");
        Qso cercano = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:02:00Z");
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("W1AW", "20250601", "120000", "20250603"));
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoDescarga resultado = await servicio.DescargarYCruzarAsync(ServicioExterno.LoTW);

        // Assert
        resultado.Ambiguas.Should().Be(1);
        (await _bd.Registros.SingleAsync()).QsoId.Should().Be(cercano.Id);
        resultado.Confirmaciones.Select(c => c.QsoId).Should().NotContain(lejano.Id);
    }

    [Fact]
    public async Task DescargarYCruzarAsync_ConConfirmacionDeOtroIndicativoPropio_NoMarcaNada()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        string adif = "<EOH><CALL:4>W1AW<BAND:3>20M<MODE:3>FT8<QSO_DATE:8>20250601<TIME_ON:6>120000<QSL_RCVD:1>Y<QSLRDATE:8>20250603<APP_LoTW_OWNCALL:6>EC4CLU<EOR>";
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(adif);
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoDescarga resultado = await servicio.DescargarYCruzarAsync(ServicioExterno.LoTW);

        // Assert
        resultado.NuevasConfirmadas.Should().Be(0);
    }

    [Fact]
    public async Task DescargarYCruzarAsync_ConEQsl_UsaLaContrasenaYElUsuarioDeEQsl()
    {
        // Arrange
        _configEQsl.Password = "pw-eqsl";
        _eqsl.Setup(c => c.DescargarConfirmacionesAsync("EA4ABC", "pw-eqsl", It.IsAny<CancellationToken>())).ReturnsAsync(string.Empty);
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        await servicio.DescargarYCruzarAsync(ServicioExterno.EQsl);

        // Assert
        _eqsl.Verify(c => c.DescargarConfirmacionesAsync("EA4ABC", "pw-eqsl", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DescargarYCruzarAsync_ConClubLog_NoDescargaNada()
    {
        // Arrange
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoDescarga resultado = await servicio.DescargarYCruzarAsync(ServicioExterno.ClubLog);

        // Assert
        resultado.Confirmaciones.Should().BeEmpty();
        _lotw.VerifyNoOtherCalls();
        _eqsl.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DescargarYCruzarAsync_SinRepositorios_ConservaElComportamientoAnterior()
    {
        // Arrange
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("W1AW", "20250601", "120000", "20250603"));
        ServicioConfirmaciones servicio = new(
            _lotw.Object, _eqsl.Object, _clublog.Object, _configLoTW, _configEQsl, _configClubLog,
            NullLogger<ServicioConfirmaciones>.Instance);

        // Act
        IReadOnlyList<ConfirmacionDescarga> confirmaciones = await servicio.ConsultarConfirmacionesAsync(ServicioExterno.LoTW);

        // Assert
        confirmaciones.Should().BeEmpty();
    }

    [Fact]
    public async Task EntidadesConfirmadas_TrasDescargar_SoloCuentaLoConfirmadoDeVerdad()
    {
        // Arrange
        Qso enviadoSolo = await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T10:00:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        RegistroConfirmacion enviado = RegistroConfirmacion.Crear(enviadoSolo.Id, ServicioExterno.LoTW);
        enviado.MarcarEnviado(_ahora);
        _bd.Contexto.RegistrosConfirmacion.Add(enviado);
        await _bd.Contexto.SaveChangesAsync();
        _lotw.Setup(c => c.DescargarConfirmacionesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AdifConfirmado("W1AW", "20250601", "120000", "20250603"));
        await CrearServicio().DescargarYCruzarAsync(ServicioExterno.LoTW);
        IReadOnlyList<Qso> qsos = await new RepositorioQso(_bd.Contexto).ObtenerTodosAsync(CancellationToken.None);
        IReadOnlyList<RegistroConfirmacion> registros = await new RepositorioConfirmaciones(_bd.Contexto).ObtenerTodosAsync(CancellationToken.None);

        // Act
        HashSet<int> confirmadas = new EstadisticasDxcc().EntidadesConfirmadas(qsos, ConfirmacionesParaPremios.Desde(registros));

        // Assert
        confirmadas.Should().HaveCount(1);
    }

    [Fact]
    public async Task ObtenerEstadoAsync_ConContrasenaSoloEnElAlmacen_DevuelveVerdadero()
    {
        // Arrange
        _almacen.Setup(a => a.ObtenerAsync(ServicioExterno.LoTW, "EA4ABC", "password", It.IsAny<CancellationToken>())).ReturnsAsync("guardada");
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        bool configurado = await servicio.ObtenerEstadoAsync(ServicioExterno.LoTW);

        // Assert
        configurado.Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerEstadoAsync_SinContrasenaEnNingunSitio_DevuelveFalso()
    {
        // Arrange
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        bool configurado = await servicio.ObtenerEstadoAsync(ServicioExterno.LoTW);

        // Assert
        configurado.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerEstadoAsync_ConContrasenaEnMemoriaYAlmacen_LaMigraAlAlmacenYVaciaElCampo()
    {
        // Arrange
        _configLoTW.Password = "heredada";
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        bool configurado = await servicio.ObtenerEstadoAsync(ServicioExterno.LoTW);

        // Assert
        configurado.Should().BeTrue();
        _almacen.Verify(a => a.GuardarAsync(ServicioExterno.LoTW, "EA4ABC", "password", "heredada", It.IsAny<CancellationToken>()), Times.Once);
        _configLoTW.Password.Should().BeEmpty();
    }

    [Fact]
    public async Task SubirQsosAsync_ParaEQslConContrasenaEnElAlmacen_LaUsaEnLaSubida()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _almacen.Setup(a => a.ObtenerAsync(ServicioExterno.EQsl, "EA4ABC", "password", It.IsAny<CancellationToken>())).ReturnsAsync("desde-almacen");
        _eqsl.Setup(c => c.SubirAdifAsync(It.IsAny<string>(), "EA4ABC", "desde-almacen", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSubida(true, 1, 0, "ok", ServicioExterno.EQsl));
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoSubida resultado = await servicio.SubirQsosAsync(new[] { qso }, ServicioExterno.EQsl);

        // Assert
        resultado.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task SubirQsosDeIndicativoAsync_ParaLoTW_UsaLaSubidaPorIndicativo()
    {
        // Arrange
        Qso qso = ApoyoQso.Crear("EC4CLUB", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        _lotw.Setup(c => c.SubirAdifAsync(It.IsAny<string>(), "EC4CLUB", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSubida(true, 1, 0, "ok", ServicioExterno.LoTW));
        ServicioConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoSubida resultado = await servicio.SubirQsosDeIndicativoAsync(new[] { qso }, ServicioExterno.LoTW, "EC4CLUB");

        // Assert
        resultado.Exitoso.Should().BeTrue();
    }

    private ServicioConfirmaciones CrearServicio()
    {
        return new ServicioConfirmaciones(
            _lotw.Object, _eqsl.Object, _clublog.Object, _configLoTW, _configEQsl, _configClubLog,
            NullLogger<ServicioConfirmaciones>.Instance,
            new RepositorioQso(_bd.Contexto),
            new RepositorioConfirmaciones(_bd.Contexto),
            new UnidadDeTrabajo(_bd.Contexto),
            _almacen.Object,
            new ConfiguracionConfirmaciones(),
            new TiempoFalso(_ahora));
    }

    private static string AdifConfirmado(string indicativo, string fecha, string hora, string fechaConfirmacion)
    {
        return "<PROGRAMID:4>LoTW<EOH>" +
               $"<CALL:{indicativo.Length}>{indicativo}<BAND:3>20M<MODE:3>FT8<APP_LoTW_MODEGROUP:4>DATA" +
               $"<QSO_DATE:8>{fecha}<TIME_ON:6>{hora}<QSL_RCVD:1>Y<QSLRDATE:8>{fechaConfirmacion}<EOR>";
    }
}
