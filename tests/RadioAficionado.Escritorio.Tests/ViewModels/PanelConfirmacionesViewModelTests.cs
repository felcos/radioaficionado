using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Colección que serializa los tests que usan los textos compartidos (instancia estática con idioma).
/// </summary>
[CollectionDefinition("TextosConfirmaciones", DisableParallelization = true)]
public sealed class ColeccionTextosConfirmaciones
{
}

/// <summary>
/// Tests del ViewModel del panel de confirmaciones de Escritorio: carga, estados, ajustes, credenciales, envío con confirmación,
/// vista previa, descarga, informe CSV, papel y automatización.
/// </summary>
[Collection("TextosConfirmaciones")]
public sealed class PanelConfirmacionesViewModelTests : IDisposable
{
    private readonly Mock<IServicioPanelConfirmaciones> _panel = new();
    private readonly Mock<IServicioQslPapel> _papel = new();
    private readonly Mock<IServicioConfiguracion> _configuracion = new();
    private readonly PanelConfirmacionesViewModel _vm;
    private ConfiguracionCompleta _config = new();

    public PanelConfirmacionesViewModelTests()
    {
        TextosConfirmaciones.Instancia.EstablecerIdioma("es");
        _configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _config);
        _panel.Setup(p => p.ObtenerResumenAsync(It.IsAny<CancellationToken>())).ReturnsAsync(ResumenPorDefecto());
        _panel.Setup(p => p.ObtenerAjustesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AjustesPorDefecto());
        _panel.Setup(p => p.ObtenerAvisos()).Returns(Array.Empty<AvisoAutomatizacion>());
        _papel.Setup(p => p.ObtenerPendientesDeEnvioAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
        _papel.Setup(p => p.ObtenerPendientesDeRecepcionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
        _vm = new PanelConfirmacionesViewModel(_panel.Object, _papel.Object, _configuracion.Object, new Mock<ILogger<PanelConfirmacionesViewModel>>().Object);
    }

    public void Dispose()
    {
        TextosConfirmaciones.Instancia.EstablecerIdioma("es");
    }

    private static ResumenPanelConfirmaciones ResumenPorDefecto(bool lotwConfigurado = true)
    {
        List<EstadoServicioConfirmaciones> servicios = new()
        {
            new(ServicioExterno.LoTW, lotwConfigurado, "EA4ABC", 0, 2, 5, 1, 7, false, null, false),
            new(ServicioExterno.EQsl, false, string.Empty, 0, 0, 0, 0, 12, false, null, false),
            new(ServicioExterno.ClubLog, true, "yo@ejemplo.es", 0, 3, 0, 0, 9, true, DateTimeOffset.UtcNow.AddMinutes(10), false),
            new(ServicioExterno.QslPapel, true, string.Empty, 0, 0, 0, 0, 12, false, null, false)
        };
        return new ResumenPanelConfirmaciones(servicios, new EstadoTqsl(true, "C:\\TQSL\\tqsl.exe", "ok"), 12, 0, 0, ModoEnvioAutomatico.Desactivado, false, 0);
    }

    private static AjustesPanelConfirmaciones AjustesPorDefecto()
    {
        ConfiguracionConfirmacionesGuardada g = new() { LoTWUsuario = "EA4ABC", EQslUsuario = "EA4ABC", ClubLogEmail = "yo@ejemplo.es" };
        g.LoTWUbicaciones.Add(new UbicacionLoTW { Indicativo = "EC4CLUB", NombreUbicacion = "Club" });
        return new AjustesPanelConfirmaciones(
            g,
            new EstadoTqsl(true, "C:\\TQSL\\tqsl.exe", "ok"),
            new Dictionary<ServicioExterno, bool> { [ServicioExterno.LoTW] = true, [ServicioExterno.EQsl] = false, [ServicioExterno.ClubLog] = true },
            false);
    }

    private static Qso CrearQso(string contacto = "W1AW")
    {
        return Qso.Crear(new Indicativo("EA4ABC"), new Indicativo(contacto), new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");
    }

    [Fact]
    public async Task Cargar_Correcta_PintaLasCuatroTarjetasConContadoresEIconosDeEstado()
    {
        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.Servicios.Should().HaveCount(4);
        _vm.Servicios[0].EstadoConfiguracion.Should().StartWith("✓");
        _vm.Servicios[1].EstadoConfiguracion.Should().StartWith("⚠");
        _vm.Servicios[0].TextoConfirmados.Should().Be("Confirmados: 5");
        _vm.Servicios[0].TextoPorEnviar.Should().Be("Por enviar: 7");
        _vm.EstaCargado.Should().BeTrue();
        _vm.HayError.Should().BeFalse();
        _vm.EstaCargando.Should().BeFalse();
    }

    [Fact]
    public async Task Cargar_ClubLog_NoMuestraContadorDeConfirmados()
    {
        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.Servicios.Single(s => s.Servicio == ServicioExterno.ClubLog).TextoConfirmados.Should().BeEmpty();
    }

    [Fact]
    public async Task Cargar_ConServicioPausado_MuestraLaPausaConIcono()
    {
        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.Servicios.Single(s => s.Servicio == ServicioExterno.ClubLog).TextoSituacion.Should().StartWith("⏸").And.Contain("En pausa hasta");
    }

    [Fact]
    public async Task Cargar_TarjetasDeServicioEnLinea_PermitenDescargarSoloLoTWYEQsl()
    {
        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.Servicios.Where(s => s.PuedeDescargar).Select(s => s.Servicio).Should().BeEquivalentTo(new[] { ServicioExterno.LoTW, ServicioExterno.EQsl });
        _vm.Servicios.Single(s => s.Servicio == ServicioExterno.QslPapel).EsEnLinea.Should().BeFalse();
    }

    [Fact]
    public async Task Cargar_ConAjustes_RellenaLosCamposYNuncaLasContrasenas()
    {
        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.LoTWUsuario.Should().Be("EA4ABC");
        _vm.UbicacionesTexto.Should().Be("EC4CLUB=Club");
        _vm.LoTWPassword.Should().BeEmpty();
        _vm.EQslPassword.Should().BeEmpty();
        _vm.ClubLogPassword.Should().BeEmpty();
        _vm.ClubLogApiKey.Should().BeEmpty();
        _vm.TextoCredencialLoTW.Should().StartWith("✓");
        _vm.TextoCredencialEQsl.Should().StartWith("⚠");
        _vm.TextoClaveClubLog.Should().StartWith("⚠");
    }

    [Fact]
    public async Task Cargar_ConFalloDelServicio_MuestraElErrorYPermiteReintentar()
    {
        // Arrange
        _panel.SetupSequence(p => p.ObtenerResumenAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("sin base de datos"))
            .ReturnsAsync(ResumenPorDefecto());

        // Act
        await _vm.CargarAsync();
        bool huboError = _vm.HayError;
        string texto = _vm.TextoError;
        await _vm.CargarAsync();

        // Assert
        huboError.Should().BeTrue();
        texto.Should().Contain("sin base de datos");
        _vm.HayError.Should().BeFalse();
        _vm.EstaCargado.Should().BeTrue();
    }

    [Fact]
    public async Task Cargar_SinAvisos_MuestraElEstadoVacio()
    {
        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.Avisos.Should().ContainSingle().Which.Should().Be("Sin avisos.");
        _vm.PapelVacio.Should().BeTrue();
    }

    [Fact]
    public async Task Cargar_ConAvisos_LosMuestraConIconoSegunElNivel()
    {
        // Arrange
        _panel.Setup(p => p.ObtenerAvisos()).Returns(new[]
        {
            new AvisoAutomatizacion(DateTimeOffset.UtcNow, NivelAviso.Error, ServicioExterno.LoTW, "fallo"),
            new AvisoAutomatizacion(DateTimeOffset.UtcNow, NivelAviso.Informacion, ServicioExterno.EQsl, "novedad")
        });

        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.Avisos[0].Should().StartWith("✖").And.Contain("fallo");
        _vm.Avisos[1].Should().StartWith("ℹ").And.Contain("novedad");
    }

    [Fact]
    public async Task Cargar_ConIdiomaIngles_CambiaLosTextos()
    {
        // Arrange
        _config = new ConfiguracionCompleta();
        _config.General.IdiomaInterfaz = "en";

        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.Servicios[0].TextoBotonEnviar.Should().Be("Send");
        _vm.Servicios[0].EstadoConfiguracion.Should().Contain("Configured");
    }

    [Fact]
    public async Task Cargar_ConQslDePapelPendientes_CreaLosElementosConSuBoton()
    {
        // Arrange
        _papel.Setup(p => p.ObtenerPendientesDeEnvioAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { CrearQso() });

        // Act
        await _vm.CargarAsync();

        // Assert
        _vm.PapelPorEnviar.Should().ContainSingle();
        _vm.PapelPorEnviar[0].Texto.Should().Contain("W1AW").And.Contain("20m");
        _vm.PapelVacio.Should().BeFalse();
    }

    [Fact]
    public async Task MarcarPapelEnviada_LlamaAlServicioYRecarga()
    {
        // Arrange
        Qso qso = CrearQso();
        _papel.Setup(p => p.ObtenerPendientesDeEnvioAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { qso });
        _papel.Setup(p => p.RegistrarEnviadaAsync(qso.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        await _vm.CargarAsync();

        // Act
        await _vm.PapelPorEnviar[0].MarcarCommand.ExecuteAsync(null);

        // Assert
        _papel.Verify(p => p.RegistrarEnviadaAsync(qso.Id, It.IsAny<CancellationToken>()), Times.Once);
        _vm.MensajeEstado.Should().StartWith("✓");
    }

    [Fact]
    public async Task GuardarAjustes_Correcto_LlamaAlServicioConLosCamposYMuestraConfirmacion()
    {
        // Arrange
        ConfiguracionConfirmacionesGuardada? guardado = null;
        _panel.Setup(p => p.GuardarAjustesAsync(It.IsAny<ConfiguracionConfirmacionesGuardada>(), It.IsAny<CancellationToken>()))
            .Callback((ConfiguracionConfirmacionesGuardada g, CancellationToken _) => guardado = g)
            .Returns(Task.CompletedTask);
        await _vm.CargarAsync();
        _vm.LoTWUsuario = "EA4XYZ";
        _vm.ModoEnvioIndice = 2;
        _vm.IntervaloEnvioTexto = "30";
        _vm.AutoEnvioLoTW = true;
        _vm.AutoDescargaEQsl = true;
        _vm.DescargaPeriodica = true;

        // Act
        await _vm.GuardarAjustesCommand.ExecuteAsync(null);

        // Assert
        guardado!.LoTWUsuario.Should().Be("EA4XYZ");
        guardado.Automatizacion.ModoEnvio.Should().Be(ModoEnvioAutomatico.Periodico);
        guardado.Automatizacion.IntervaloEnvioMinutos.Should().Be(30);
        guardado.Automatizacion.ServiciosEnvio.Should().Equal(ServicioExterno.LoTW);
        guardado.Automatizacion.ServiciosDescarga.Should().Equal(ServicioExterno.EQsl);
        guardado.Automatizacion.DescargaPeriodica.Should().BeTrue();
        _vm.MensajeEstado.Should().StartWith("✓");
    }

    [Fact]
    public async Task GuardarAjustes_ConNumeroInvalido_MuestraElErrorSinLlamarAlServicio()
    {
        // Arrange
        await _vm.CargarAsync();
        _vm.IntervaloEnvioTexto = "abc";

        // Act
        await _vm.GuardarAjustesCommand.ExecuteAsync(null);

        // Assert
        _vm.MensajeEstado.Should().StartWith("✖").And.Contain("IntervaloEnvioMinutos");
        _panel.Verify(p => p.GuardarAjustesAsync(It.IsAny<ConfiguracionConfirmacionesGuardada>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GuardarAjustes_ConValorRechazadoPorElServicio_MuestraCampoYMotivo()
    {
        // Arrange
        _panel.Setup(p => p.GuardarAjustesAsync(It.IsAny<ConfiguracionConfirmacionesGuardada>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("ClubLogEmail: no parece un correo válido."));
        await _vm.CargarAsync();

        // Act
        await _vm.GuardarAjustesCommand.ExecuteAsync(null);

        // Assert
        _vm.MensajeEstado.Should().StartWith("✖").And.Contain("ClubLogEmail:");
    }

    [Fact]
    public void ConstruirAjustes_ConUbicacionesPorLinea_LasConvierteEnLista()
    {
        // Arrange
        _vm.UbicacionesTexto = "EA4ABC=Casa\n  EC4CLUB = Club del pueblo \n\n";

        // Act
        ConfiguracionConfirmacionesGuardada ajustes = _vm.ConstruirAjustes();

        // Assert
        ajustes.LoTWUbicaciones.Select(u => (u.Indicativo, u.NombreUbicacion)).Should().Equal(("EA4ABC", "Casa"), ("EC4CLUB", "Club del pueblo"));
    }

    [Theory]
    [InlineData("SinIgual")]
    [InlineData("=SinIndicativo")]
    [InlineData("EA4ABC=")]
    public void ConstruirAjustes_ConUbicacionMalFormada_LanzaFormatException(string linea)
    {
        // Arrange
        _vm.UbicacionesTexto = linea;

        // Act
        Action accion = () => _vm.ConstruirAjustes();

        // Assert
        accion.Should().Throw<FormatException>().WithMessage("LoTWUbicaciones:*");
    }

    [Fact]
    public void ConstruirAjustes_PorDefecto_LaAutomatizacionEstaDesactivada()
    {
        // Act
        ConfiguracionConfirmacionesGuardada ajustes = _vm.ConstruirAjustes();

        // Assert
        ajustes.Automatizacion.ModoEnvio.Should().Be(ModoEnvioAutomatico.Desactivado);
        ajustes.Automatizacion.DescargaPeriodica.Should().BeFalse();
        ajustes.Automatizacion.ServiciosEnvio.Should().BeEmpty();
    }

    [Fact]
    public async Task GuardarSecreto_GuardaPrimeroLosAjustesDespuesLaCredencialYVaciaElCampo()
    {
        // Arrange
        List<string> orden = new();
        _panel.Setup(p => p.GuardarAjustesAsync(It.IsAny<ConfiguracionConfirmacionesGuardada>(), It.IsAny<CancellationToken>()))
            .Callback(() => orden.Add("ajustes")).Returns(Task.CompletedTask);
        _panel.Setup(p => p.GuardarSecretoAsync(ServicioExterno.LoTW, "password", "Sup3r", It.IsAny<CancellationToken>()))
            .Callback(() => orden.Add("secreto")).Returns(Task.CompletedTask);
        await _vm.CargarAsync();
        _vm.LoTWPassword = "Sup3r";

        // Act
        await _vm.GuardarSecretoCommand.ExecuteAsync("LoTW|password");

        // Assert
        orden.Should().Equal("ajustes", "secreto");
        _vm.LoTWPassword.Should().BeEmpty();
        _vm.MensajeEstado.Should().StartWith("✓");
    }

    [Fact]
    public async Task GuardarSecreto_ConClaveApiDeClubLog_UsaElNombreApikeyYVaciaSuCampo()
    {
        // Arrange
        await _vm.CargarAsync();
        _vm.ClubLogApiKey = "CLAVE";
        _vm.ClubLogPassword = "NOSE-TOCA";

        // Act
        await _vm.GuardarSecretoCommand.ExecuteAsync("ClubLog|apikey");

        // Assert
        _panel.Verify(p => p.GuardarSecretoAsync(ServicioExterno.ClubLog, "apikey", "CLAVE", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GuardarSecreto_RechazadoPorElServicio_MuestraElErrorYNoRevelaElSecreto()
    {
        // Arrange
        _panel.Setup(p => p.GuardarSecretoAsync(It.IsAny<ServicioExterno>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("usuario: guarda primero el usuario."));
        await _vm.CargarAsync();
        _vm.LoTWPassword = "Sup3rSecreta";

        // Act
        await _vm.GuardarSecretoCommand.ExecuteAsync("LoTW|password");

        // Assert
        _vm.MensajeEstado.Should().StartWith("✖").And.NotContain("Sup3rSecreta");
        _vm.LoTWPassword.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("LoTW")]
    [InlineData("Inventado|password")]
    public async Task GuardarSecreto_ConParametroInvalido_MuestraErrorSinLlamarAlServicio(string? parametro)
    {
        // Act
        await _vm.GuardarSecretoCommand.ExecuteAsync(parametro);

        // Assert
        _vm.MensajeEstado.Should().StartWith("✖");
        _panel.Verify(p => p.GuardarSecretoAsync(It.IsAny<ServicioExterno>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Enviar_PrimeraPulsacion_PideConfirmacionSinEnviar()
    {
        // Act
        await _vm.EnviarAsync(ServicioExterno.LoTW);

        // Assert
        _vm.MensajeEstado.Should().StartWith("⚠").And.Contain("LoTW");
        _panel.Verify(p => p.EnviarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Enviar_SegundaPulsacion_EnviaYMuestraElResumen()
    {
        // Arrange
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResumenEnvio(ServicioExterno.EQsl, 5, 0, 0, false, false, null, Array.Empty<IncidenciaEnvio>()));

        // Act
        await _vm.EnviarAsync(ServicioExterno.EQsl);
        await _vm.EnviarAsync(ServicioExterno.EQsl);

        // Assert
        _panel.Verify(p => p.EnviarAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()), Times.Once);
        _vm.MensajeEstado.Should().StartWith("✓").And.Contain("Enviados: 5");
    }

    [Fact]
    public async Task Enviar_ConPulsacionesEnServiciosDistintos_NoEnviaNinguno()
    {
        // Act
        await _vm.EnviarAsync(ServicioExterno.LoTW);
        await _vm.EnviarAsync(ServicioExterno.EQsl);

        // Assert
        _panel.Verify(p => p.EnviarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Enviar_SinProgresoPorProblemaLocal_AvisaConElMensajeDelServicio()
    {
        // Arrange
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResumenEnvio(ServicioExterno.LoTW, 0, 0, 4, false, false, "TQSL no está instalada", Array.Empty<IncidenciaEnvio>()));

        // Act
        await _vm.EnviarAsync(ServicioExterno.LoTW);
        await _vm.EnviarAsync(ServicioExterno.LoTW);

        // Assert
        _vm.MensajeEstado.Should().StartWith("⚠").And.Contain("TQSL no está instalada");
    }

    [Fact]
    public async Task Enviar_ConEnvioEnCurso_AvisaSinMarcarloComoCorrecto()
    {
        // Arrange
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResumenEnvio(ServicioExterno.LoTW, 0, 0, 0, false, true, "Ya hay un envío en curso", Array.Empty<IncidenciaEnvio>()));

        // Act
        await _vm.EnviarAsync(ServicioExterno.LoTW);
        await _vm.EnviarAsync(ServicioExterno.LoTW);

        // Assert
        _vm.MensajeEstado.Should().StartWith("⚠");
    }

    [Fact]
    public async Task EliminarCredenciales_NecesitaDosPulsaciones()
    {
        // Arrange
        _panel.Setup(p => p.EliminarCredencialesAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        await _vm.EliminarCredencialesCommand.ExecuteAsync("LoTW");
        _panel.Verify(p => p.EliminarCredencialesAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
        await _vm.EliminarCredencialesCommand.ExecuteAsync("LoTW");

        // Assert
        _panel.Verify(p => p.EliminarCredencialesAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Probar_ConProblemas_LosMuestraConIconoDeAviso()
    {
        // Arrange
        _panel.Setup(p => p.ProbarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoPruebaConfirmaciones(ServicioExterno.LoTW, false, new[] { "Falta la contraseña de LoTW.", "No se encuentra TQSL." }, "Faltan 2"));

        // Act
        await _vm.ProbarAsync(ServicioExterno.LoTW);

        // Assert
        _vm.MensajeEstado.Should().StartWith("⚠").And.Contain("Falta la contraseña").And.Contain("TQSL");
    }

    [Fact]
    public async Task Probar_Correcto_MuestraIconoDeExito()
    {
        // Arrange
        _panel.Setup(p => p.ProbarAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoPruebaConfirmaciones(ServicioExterno.EQsl, true, Array.Empty<string>(), "ok"));

        // Act
        await _vm.ProbarAsync(ServicioExterno.EQsl);

        // Assert
        _vm.MensajeEstado.Should().StartWith("✓").And.Contain("eQSL");
    }

    [Fact]
    public async Task VistaPrevia_ConIncidencias_LasListaYMuestraElResumen()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        _panel.Setup(p => p.VistaPreviaAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VistaPreviaEnvio(
                ServicioExterno.LoTW,
                10,
                3,
                new List<Guid> { Guid.NewGuid(), Guid.NewGuid() },
                new List<IncidenciaEnvio> { new(id, TipoIncidenciaEnvio.FechaImposible, "Fecha en el futuro: corrígela.") },
                new Dictionary<string, int>()));

        // Act
        await _vm.ProbarAsync(ServicioExterno.LoTW);
        await _vm.VistaPreviaAsync(ServicioExterno.LoTW);

        // Assert
        _vm.HayVistaPrevia.Should().BeTrue();
        _vm.TextoVistaPrevia.Should().Contain("2 contacto(s)").And.Contain("3 ya enviados").And.Contain("1 con problemas");
        _vm.IncidenciasVistaPrevia.Should().ContainSingle().Which.Should().StartWith("⚠").And.Contain("corrígela");
    }

    [Fact]
    public async Task VistaPrevia_SinIncidencias_MuestraElMensajeDeTodoCorrecto()
    {
        // Arrange
        _panel.Setup(p => p.VistaPreviaAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VistaPreviaEnvio(ServicioExterno.EQsl, 0, 0, new List<Guid>(), new List<IncidenciaEnvio>(), new Dictionary<string, int>()));

        // Act
        await _vm.VistaPreviaAsync(ServicioExterno.EQsl);

        // Assert
        _vm.IncidenciasVistaPrevia.Should().ContainSingle().Which.Should().Contain("Sin problemas");
    }

    [Fact]
    public async Task Descargar_MuestraElResumenConLosContadores()
    {
        // Arrange
        _panel.Setup(p => p.DescargarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDescarga(ServicioExterno.LoTW, 20, Array.Empty<ConfirmacionQso>(), 6, 2, 11, 1, 0, null));

        // Act
        await _vm.DescargarAsync(ServicioExterno.LoTW);

        // Assert
        _vm.MensajeEstado.Should().StartWith("✓").And.Contain("Descargadas: 20").And.Contain("Confirmadas nuevas: 6").And.Contain("Ignoradas: 11");
    }

    [Fact]
    public async Task Descargar_ConFalloDelServicio_MuestraErrorYNoSeCae()
    {
        // Arrange
        _panel.Setup(p => p.DescargarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("sin red"));

        // Act
        await _vm.DescargarAsync(ServicioExterno.LoTW);

        // Assert
        _vm.MensajeEstado.Should().StartWith("✖").And.Contain("sin red");
        _vm.EstaCargando.Should().BeFalse();
    }

    [Fact]
    public async Task ExportarPendientes_ConRutaElegida_EscribeElCsvConMarcaBom()
    {
        // Arrange
        string ruta = Path.Combine(Path.GetTempPath(), $"pend-{Guid.NewGuid():N}.csv");
        _panel.Setup(p => p.ExportarPendientesCsvAsync(It.IsAny<CancellationToken>())).ReturnsAsync("servicio,situacion\r\nLoTW,PorEnviar\r\n");
        _vm.SolicitarRutaGuardado = _ => Task.FromResult<string?>(ruta);

        try
        {
            // Act
            await _vm.ExportarPendientesCommand.ExecuteAsync(null);

            // Assert
            byte[] bytes = await File.ReadAllBytesAsync(ruta);
            bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
            System.Text.Encoding.UTF8.GetString(bytes).Should().Contain("LoTW,PorEnviar");
            _vm.MensajeEstado.Should().StartWith("✓");
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Fact]
    public async Task ExportarPendientes_SiElUsuarioCancela_NoEscribeNiGeneraElInforme()
    {
        // Arrange
        _vm.SolicitarRutaGuardado = _ => Task.FromResult<string?>(null);

        // Act
        await _vm.ExportarPendientesCommand.ExecuteAsync(null);

        // Assert
        _panel.Verify(p => p.ExportarPendientesCsvAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void MarcarAvisosLeidos_LoDelegaEnLaFachada()
    {
        // Act
        _vm.MarcarAvisosLeidosCommand.Execute(null);

        // Assert
        _panel.Verify(p => p.MarcarAvisosLeidos(), Times.Once);
    }

    [Fact]
    public async Task Probar_ConEstaCargandoActivo_NoLanzaOperacionesEnParalelo()
    {
        // Arrange
        TaskCompletionSource<ResultadoPruebaConfirmaciones> pendiente = new();
        _panel.Setup(p => p.ProbarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).Returns(pendiente.Task);

        // Act
        Task primera = _vm.ProbarAsync(ServicioExterno.LoTW);
        await _vm.ProbarAsync(ServicioExterno.LoTW);
        pendiente.SetResult(new ResultadoPruebaConfirmaciones(ServicioExterno.LoTW, true, Array.Empty<string>(), "ok"));
        await primera;

        // Assert
        _panel.Verify(p => p.ProbarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()), Times.Once);
    }
}
