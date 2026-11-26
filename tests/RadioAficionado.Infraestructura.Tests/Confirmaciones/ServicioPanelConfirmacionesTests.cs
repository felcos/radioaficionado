using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

internal sealed class ConfiguracionEnMemoria : IServicioConfiguracion
{
    public ConfiguracionCompleta Actual { get; private set; } = new();

    public int Guardados { get; private set; }

    public int Cargas { get; private set; }

    public Task<ConfiguracionCompleta> CargarAsync(CancellationToken ct = default)
    {
        Cargas++;
        // Copia por JSON: como el fichero real, lo guardado no comparte referencias con lo devuelto.
        string json = JsonSerializer.Serialize(Actual);
        return Task.FromResult(JsonSerializer.Deserialize<ConfiguracionCompleta>(json)!);
    }

    public Task GuardarAsync(ConfiguracionCompleta configuracion, CancellationToken ct = default)
    {
        Actual = JsonSerializer.Deserialize<ConfiguracionCompleta>(JsonSerializer.Serialize(configuracion))!;
        Guardados++;
        return Task.CompletedTask;
    }
}

internal sealed class AlmacenEnMemoria : IAlmacenCredenciales
{
    public Dictionary<(ServicioExterno, string, string), string> Secretos { get; } = new();

    public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
    {
        Secretos[(servicio, cuenta, nombreSecreto)] = secreto;
        return Task.CompletedTask;
    }

    public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
    {
        return Task.FromResult(Secretos.TryGetValue((servicio, cuenta, nombreSecreto), out string? valor) ? valor : null);
    }

    public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
    {
        return Task.FromResult(Secretos.Remove((servicio, cuenta, nombreSecreto)));
    }
}

/// <summary>
/// Tests de la fachada del panel de confirmaciones: ajustes, credenciales, comprobación, resumen, filtros e informe.
/// </summary>
public sealed class ServicioPanelConfirmacionesTests : IDisposable
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ContextoSqliteEnMemoria _bd = new();
    private readonly ConfiguracionEnMemoria _configuracion = new();
    private readonly AlmacenEnMemoria _almacen = new();
    private readonly ConfiguracionLoTW _lotw = new();
    private readonly ConfiguracionEQsl _eqsl = new();
    private readonly ConfiguracionClubLog _clubLog = new();
    private readonly Mock<IServicioEnvioConfirmaciones> _envio = new();
    private readonly Mock<IServicioConfirmaciones> _confirmaciones = new();
    private readonly EstadoAutomatizacionConfirmaciones _estado = new();
    private readonly ControlEnviosConfirmaciones _control = new(new TiempoFalso(_ahora));
    private bool _hayTqsl = true;

    public void Dispose()
    {
        _bd.Dispose();
    }

    [Fact]
    public async Task GuardarAjustesAsync_ConValoresValidos_LosPersisteYAplicaALosClientes()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        ConfiguracionConfirmacionesGuardada ajustes = new()
        {
            LoTWUsuario = " ea4abc ",
            LoTWNombreUbicacion = "Casa",
            EQslUsuario = "ea4abc",
            ClubLogEmail = "yo@ejemplo.es",
            ClubLogIndicativo = "ea4abc"
        };

        // Act
        await servicio.GuardarAjustesAsync(ajustes);

        // Assert
        _configuracion.Actual.Confirmaciones.LoTWUsuario.Should().Be("ea4abc");
        _lotw.Usuario.Should().Be("ea4abc");
        _lotw.NombreUbicacionTqsl.Should().Be("Casa");
        _eqsl.Usuario.Should().Be("ea4abc");
        _clubLog.Indicativo.Should().Be("EA4ABC");
    }

    [Theory]
    [InlineData("correo")]
    [InlineData("a@@b.es")]
    [InlineData("@b.es")]
    public async Task GuardarAjustesAsync_ConCorreoInvalido_LanzaArgumentExceptionConElCampo(string correo)
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        Func<Task> accion = () => servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { ClubLogEmail = correo });

        // Assert
        (await accion.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith("ClubLogEmail:");
        _configuracion.Guardados.Should().Be(0);
    }

    [Fact]
    public async Task GuardarAjustesAsync_ConIntervaloDeEnvioMenorAlMinimo_Rechaza()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        ConfiguracionConfirmacionesGuardada ajustes = new();
        ajustes.Automatizacion.IntervaloEnvioMinutos = 4;

        // Act
        Func<Task> accion = () => servicio.GuardarAjustesAsync(ajustes);

        // Assert
        (await accion.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith("IntervaloEnvioMinutos:");
    }

    [Fact]
    public async Task GuardarAjustesAsync_ConPlantillaSinMarcadores_Rechaza()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        Func<Task> accion = () => servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { LoTWPlantillaArgumentos = "-d -q" });

        // Assert
        (await accion.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith("LoTWPlantillaArgumentos:");
    }

    [Fact]
    public async Task GuardarAjustesAsync_ConDescargaDeClubLog_Rechaza()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        ConfiguracionConfirmacionesGuardada ajustes = new();
        ajustes.Automatizacion.ServiciosDescarga.Add(ServicioExterno.ClubLog);

        // Act
        Func<Task> accion = () => servicio.GuardarAjustesAsync(ajustes);

        // Assert
        (await accion.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith("ServiciosDescarga:");
    }

    [Fact]
    public async Task GuardarAjustesAsync_ConUbicacionSinNombre_Rechaza()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        ConfiguracionConfirmacionesGuardada ajustes = new();
        ajustes.LoTWUbicaciones.Add(new UbicacionLoTW { Indicativo = "EA4ABC", NombreUbicacion = " " });

        // Act
        Func<Task> accion = () => servicio.GuardarAjustesAsync(ajustes);

        // Assert
        (await accion.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith("LoTWUbicaciones:");
    }

    [Fact]
    public async Task GuardarAjustesAsync_ConCaracteresDeControl_Rechaza()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        Func<Task> accion = () => servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { LoTWUsuario = "ea4\nabc" });

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GuardarSecretoAsync_ConUsuarioConfigurado_LoCifraEnElAlmacenYNoEnLaConfiguracion()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { LoTWUsuario = "EA4ABC" });

        // Act
        await servicio.GuardarSecretoAsync(ServicioExterno.LoTW, "password", "S3creto!");

        // Assert
        _almacen.Secretos[(ServicioExterno.LoTW, "EA4ABC", "password")].Should().Be("S3creto!");
        JsonSerializer.Serialize(_configuracion.Actual).Should().NotContain("S3creto!");
        _lotw.Password.Should().BeEmpty();
    }

    [Fact]
    public async Task ObtenerAjustesAsync_ConContrasenaGuardada_IndicaQueExistePeroNuncaLaDevuelve()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { EQslUsuario = "EA4ABC" });
        await servicio.GuardarSecretoAsync(ServicioExterno.EQsl, "password", "ClaveSecreta123");

        // Act
        AjustesPanelConfirmaciones ajustes = await servicio.ObtenerAjustesAsync();

        // Assert
        ajustes.TieneContrasena[ServicioExterno.EQsl].Should().BeTrue();
        JsonSerializer.Serialize(ajustes).Should().NotContain("ClaveSecreta123");
    }

    [Fact]
    public async Task GuardarSecretoAsync_SinUsuarioConfigurado_LanzaArgumentException()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        Func<Task> accion = () => servicio.GuardarSecretoAsync(ServicioExterno.LoTW, "password", "x");

        // Assert
        (await accion.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith("usuario:");
    }

    [Theory]
    [InlineData(ServicioExterno.QslPapel, "password")]
    [InlineData(ServicioExterno.LoTW, "apikey")]
    [InlineData(ServicioExterno.EQsl, "otro")]
    public async Task GuardarSecretoAsync_ConServicioONombreNoPermitido_LanzaArgumentException(ServicioExterno servicioExterno, string nombre)
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        Func<Task> accion = () => servicio.GuardarSecretoAsync(servicioExterno, nombre, "valor");

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GuardarSecretoAsync_ConClaveApiDeClubLog_LaCargaEnLaConfiguracionEnMemoria()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { ClubLogEmail = "yo@ejemplo.es" });

        // Act
        await servicio.GuardarSecretoAsync(ServicioExterno.ClubLog, "apikey", "CLAVE-API");

        // Assert
        _clubLog.ApiKey.Should().Be("CLAVE-API");
        JsonSerializer.Serialize(_configuracion.Actual).Should().NotContain("CLAVE-API");
    }

    [Fact]
    public async Task GuardarAjustesAsync_AlCambiarElUsuario_BorraLosSecretosDeLaCuentaAnterior()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { LoTWUsuario = "VIEJO" });
        await servicio.GuardarSecretoAsync(ServicioExterno.LoTW, "password", "x");

        // Act
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { LoTWUsuario = "NUEVO" });

        // Assert
        _almacen.Secretos.Should().BeEmpty();
    }

    [Fact]
    public async Task EliminarCredencialesAsync_ConClubLog_BorraContrasenaYClaveApi()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { ClubLogEmail = "yo@ejemplo.es" });
        await servicio.GuardarSecretoAsync(ServicioExterno.ClubLog, "password", "p");
        await servicio.GuardarSecretoAsync(ServicioExterno.ClubLog, "apikey", "k");

        // Act
        bool borrado = await servicio.EliminarCredencialesAsync(ServicioExterno.ClubLog);

        // Assert
        borrado.Should().BeTrue();
        _almacen.Secretos.Should().BeEmpty();
        _clubLog.ApiKey.Should().BeEmpty();
    }

    [Fact]
    public async Task ProbarAsync_LoTWSinNada_ExplicaTodoLoQueFalta()
    {
        // Arrange
        _hayTqsl = false;
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoPruebaConfirmaciones resultado = await servicio.ProbarAsync(ServicioExterno.LoTW);

        // Assert
        resultado.Correcto.Should().BeFalse();
        resultado.Problemas.Should().HaveCount(4);
        resultado.Problemas.Should().Contain(p => p.Contains("TQSL"));
    }

    [Fact]
    public async Task ProbarAsync_LoTWCompleto_EsCorrecto()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { LoTWUsuario = "EA4ABC", LoTWNombreUbicacion = "Casa" });
        await servicio.GuardarSecretoAsync(ServicioExterno.LoTW, "password", "x");

        // Act
        ResultadoPruebaConfirmaciones resultado = await servicio.ProbarAsync(ServicioExterno.LoTW);

        // Assert
        resultado.Correcto.Should().BeTrue();
        resultado.Problemas.Should().BeEmpty();
    }

    [Fact]
    public async Task ProbarAsync_QslPapel_NoNecesitaConfiguracion()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        ResultadoPruebaConfirmaciones resultado = await servicio.ProbarAsync(ServicioExterno.QslPapel);

        // Assert
        resultado.Correcto.Should().BeTrue();
    }

    [Fact]
    public async Task ProbarAsync_ClubLogSinClaveApi_PideLaClave()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        await servicio.GuardarAjustesAsync(new ConfiguracionConfirmacionesGuardada { ClubLogEmail = "yo@ejemplo.es", ClubLogIndicativo = "EA4ABC" });
        await servicio.GuardarSecretoAsync(ServicioExterno.ClubLog, "password", "p");

        // Act
        ResultadoPruebaConfirmaciones resultado = await servicio.ProbarAsync(ServicioExterno.ClubLog);

        // Assert
        resultado.Problemas.Should().ContainSingle(p => p.Contains("clave de API"));
    }

    [Fact]
    public async Task ObtenerResumenAsync_ContabilizaEstadosPorServicioYPendientes()
    {
        // Arrange
        Qso a = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso b = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:20:00Z");
        await AgregarRegistroAsync(a, ServicioExterno.LoTW, EstadoConfirmacion.Confirmado);
        await AgregarRegistroAsync(b, ServicioExterno.LoTW, EstadoConfirmacion.Enviado);
        _confirmaciones.Setup(c => c.ObtenerEstadoAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        ResumenPanelConfirmaciones resumen = await servicio.ObtenerResumenAsync();

        // Assert
        EstadoServicioConfirmaciones lotw = resumen.Servicios.Single(s => s.Servicio == ServicioExterno.LoTW);
        resumen.TotalContactos.Should().Be(3);
        (lotw.Confirmados, lotw.Enviados, lotw.PendientesDeEnviar).Should().Be((1, 1, 1));
        resumen.Servicios.Should().HaveCount(4);
    }

    [Fact]
    public async Task ObtenerResumenAsync_ConDisyuntorAbierto_IndicaPausa()
    {
        // Arrange
        _control.RegistrarFallo(ServicioExterno.EQsl, 1, TimeSpan.FromMinutes(15));
        _confirmaciones.Setup(c => c.ObtenerEstadoAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        ResumenPanelConfirmaciones resumen = await servicio.ObtenerResumenAsync();

        // Assert
        resumen.Servicios.Single(s => s.Servicio == ServicioExterno.EQsl).Pausado.Should().BeTrue();
    }

    [Fact]
    public async Task ListarContactosAsync_ConFiltroServicioYEstado_DevuelveSoloLosQueCoinciden()
    {
        // Arrange
        Qso conf = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso env = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:20:00Z");
        await AgregarRegistroAsync(conf, ServicioExterno.LoTW, EstadoConfirmacion.Confirmado);
        await AgregarRegistroAsync(env, ServicioExterno.LoTW, EstadoConfirmacion.Enviado);
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        PaginaContactosConfirmaciones pagina = await servicio.ListarContactosAsync(
            new FiltroConfirmacionesContactos(null, ServicioExterno.LoTW, EstadoConfirmacion.Confirmado), 1, 50);

        // Assert
        pagina.Total.Should().Be(1);
        pagina.Contactos.Single().Qso.Id.Should().Be(conf.Id);
    }

    [Fact]
    public async Task ListarContactosAsync_ConEstadoSinEnviarYServicio_IncluyeLosContactosSinRegistro()
    {
        // Arrange
        Qso enviado = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso sinRegistro = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        await AgregarRegistroAsync(enviado, ServicioExterno.EQsl, EstadoConfirmacion.Enviado);
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        PaginaContactosConfirmaciones pagina = await servicio.ListarContactosAsync(
            new FiltroConfirmacionesContactos(null, ServicioExterno.EQsl, EstadoConfirmacion.SinEnviar), 1, 50);

        // Assert
        pagina.Contactos.Select(c => c.Qso.Id).Should().ContainSingle().Which.Should().Be(sinRegistro.Id);
    }

    [Fact]
    public async Task ListarContactosAsync_ConRangoDeUltimoEnvio_FiltraPorElServicio()
    {
        // Arrange
        Qso dentro = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso fuera = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        Qso otroServicio = await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:20:00Z");
        await AgregarRegistroAsync(dentro, ServicioExterno.LoTW, EstadoConfirmacion.Enviado, new DateTimeOffset(2025, 6, 10, 23, 30, 0, TimeSpan.Zero));
        await AgregarRegistroAsync(fuera, ServicioExterno.LoTW, EstadoConfirmacion.Enviado, new DateTimeOffset(2025, 6, 20, 8, 0, 0, TimeSpan.Zero));
        await AgregarRegistroAsync(otroServicio, ServicioExterno.EQsl, EstadoConfirmacion.Enviado, new DateTimeOffset(2025, 6, 10, 8, 0, 0, TimeSpan.Zero));
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        PaginaContactosConfirmaciones pagina = await servicio.ListarContactosAsync(
            new FiltroConfirmacionesContactos(
                null,
                ServicioExterno.LoTW,
                null,
                new DateTimeOffset(2025, 6, 5, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2025, 6, 10, 0, 0, 0, TimeSpan.Zero)),
            1,
            50);

        // Assert
        pagina.Contactos.Select(c => c.Qso.Id).Should().ContainSingle().Which.Should().Be(dentro.Id);
    }

    [Fact]
    public async Task ListarContactosAsync_SinFiltroDeConfirmacion_MarcaConfirmadoSoloConConfirmacionReal()
    {
        // Arrange
        Qso conLoTW = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso soloClubLog = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        Qso sincronizado = await _bd.AgregarQsoAsync("EA4ABC", "JA1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:20:00Z");
        sincronizado.MarcarComoSincronizado();
        await _bd.Contexto.SaveChangesAsync();
        await AgregarRegistroAsync(conLoTW, ServicioExterno.LoTW, EstadoConfirmacion.Confirmado);
        await AgregarRegistroAsync(soloClubLog, ServicioExterno.ClubLog, EstadoConfirmacion.Confirmado);
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        PaginaContactosConfirmaciones pagina = await servicio.ListarContactosAsync(new FiltroConfirmacionesContactos(), 1, 50);

        // Assert
        pagina.Contactos.Where(c => c.Confirmado).Select(c => c.Qso.Id).Should().ContainSingle().Which.Should().Be(conLoTW.Id);
    }

    [Fact]
    public async Task ListarContactosAsync_ConPaginacion_DevuelveLaPaginaPedidaYElTotal()
    {
        // Arrange
        for (int i = 0; i < 5; i++)
        {
            Qso q = await _bd.AgregarQsoAsync("EA4ABC", $"W{i + 1}AW", 14.074, ModoOperacion.FT8, $"2025-06-01T12:0{i}:00Z");
            await AgregarRegistroAsync(q, ServicioExterno.LoTW, EstadoConfirmacion.Enviado);
        }

        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        PaginaContactosConfirmaciones pagina = await servicio.ListarContactosAsync(
            new FiltroConfirmacionesContactos(null, ServicioExterno.LoTW, EstadoConfirmacion.Enviado), 2, 2);

        // Assert
        pagina.Total.Should().Be(5);
        pagina.Contactos.Should().HaveCount(2);
    }

    [Fact]
    public async Task ObtenerEstadosAsync_DevuelveSoloLosContactosPedidosConRegistros()
    {
        // Arrange
        Qso a = await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        Qso b = await _bd.AgregarQsoAsync("EA4ABC", "DL1ABC", 14.074, ModoOperacion.FT8, "2025-06-01T12:10:00Z");
        await AgregarRegistroAsync(a, ServicioExterno.LoTW, EstadoConfirmacion.Enviado);
        await AgregarRegistroAsync(b, ServicioExterno.LoTW, EstadoConfirmacion.Enviado);
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        IReadOnlyDictionary<Guid, IReadOnlyList<EstadoContactoServicio>> estados = await servicio.ObtenerEstadosAsync(new[] { a.Id });

        // Assert
        estados.Keys.Should().ContainSingle().Which.Should().Be(a.Id);
    }

    [Fact]
    public async Task ExportarPendientesCsvAsync_IncluyeCabeceraYContactosPendientes()
    {
        // Arrange
        await _bd.AgregarQsoAsync("EA4ABC", "W1AW", 14.074, ModoOperacion.FT8, "2025-06-01T12:00:00Z");
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        string csv = await servicio.ExportarPendientesCsvAsync();

        // Assert
        csv.Should().StartWith(ExportadorPendientesConfirmaciones.Cabecera);
        csv.Should().Contain("LoTW,PorEnviar,W1AW,2025-06-01 12:00");
    }

    [Fact]
    public async Task EnviarAsync_AplicaLaConfiguracionAntesDeDelegarEnElEnvio()
    {
        // Arrange
        ServicioPanelConfirmaciones servicio = CrearServicio();
        _configuracion.Actual.Confirmaciones.EQslUsuario = "EA4ABC";
        string usuarioVistoAlEnviar = string.Empty;
        _envio.Setup(e => e.EnviarPendientesAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .Callback(() => usuarioVistoAlEnviar = _eqsl.Usuario)
            .ReturnsAsync(new ResumenEnvio(ServicioExterno.EQsl, 0, 0, 0, false, false, null, Array.Empty<IncidenciaEnvio>()));

        // Act
        await servicio.EnviarAsync(ServicioExterno.EQsl);

        // Assert
        usuarioVistoAlEnviar.Should().Be("EA4ABC");
    }

    [Fact]
    public async Task ObtenerAvisos_DevuelveLosAvisosDelEstadoYMarcarLeidosLosPoneACero()
    {
        // Arrange
        _estado.AgregarAviso(new AvisoAutomatizacion(_ahora, NivelAviso.Informacion, ServicioExterno.LoTW, "hola"));
        ServicioPanelConfirmaciones servicio = CrearServicio();

        // Act
        IReadOnlyList<AvisoAutomatizacion> avisos = servicio.ObtenerAvisos();
        servicio.MarcarAvisosLeidos();

        // Assert
        avisos.Should().ContainSingle();
        _estado.AvisosSinLeer.Should().Be(0);
        await Task.CompletedTask;
    }

    private ServicioPanelConfirmaciones CrearServicio()
    {
        EntornoDeteccionTqsl entorno = new(_ => _hayTqsl, null, null, null, false, false);
        Mock<IServicioQslPapel> papel = new();
        papel.Setup(p => p.ObtenerPendientesDeEnvioAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
        papel.Setup(p => p.ObtenerPendientesDeRecepcionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());

        return new ServicioPanelConfirmaciones(
            _configuracion,
            _lotw,
            _eqsl,
            _clubLog,
            _almacen,
            _envio.Object,
            _confirmaciones.Object,
            papel.Object,
            new RepositorioQso(_bd.Contexto),
            new RepositorioConfirmaciones(_bd.Contexto),
            _control,
            _estado,
            NullLogger<ServicioPanelConfirmaciones>.Instance,
            entorno);
    }

    private async Task AgregarRegistroAsync(Qso qso, ServicioExterno servicio, EstadoConfirmacion estado, DateTimeOffset? fechaEnvio = null)
    {
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(qso.Id, servicio);
        if (estado == EstadoConfirmacion.Enviado)
        {
            registro.MarcarEnviado(fechaEnvio ?? _ahora);
        }
        else if (estado == EstadoConfirmacion.Confirmado)
        {
            registro.MarcarEnviado(fechaEnvio ?? _ahora);
            registro.MarcarConfirmado(_ahora);
        }

        _bd.Contexto.RegistrosConfirmacion.Add(registro);
        await _bd.Contexto.SaveChangesAsync();
    }
}
