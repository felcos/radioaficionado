using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests de la automatización (Fase 6): desactivada por defecto, envío al guardar y periódico, descarga periódica,
/// avisos, disyuntor de descargas y bucle con bloqueo entre procesos.
/// </summary>
public sealed class AutomatizacionConfirmacionesTests : IDisposable
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ConfiguracionEnMemoria _configuracion = new();
    private readonly Mock<IServicioPanelConfirmaciones> _panel = new();
    private readonly Mock<IServicioConfirmaciones> _confirmaciones = new();
    private readonly Mock<IRepositorioQso> _repositorioQso = new();
    private readonly EstadoAutomatizacionConfirmaciones _estado = new();
    private readonly TiempoFalso _tiempo = new(_ahora);
    private readonly ControlEnviosConfirmaciones _control;
    private readonly ServiceProvider _proveedor;
    private int _conteoQsos = 10;

    public AutomatizacionConfirmacionesTests()
    {
        _control = new ControlEnviosConfirmaciones(_tiempo);
        _confirmaciones.Setup(c => c.ObtenerEstadoAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repositorioQso.Setup(r => r.ContarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _conteoQsos);
        _panel.Setup(p => p.EnviarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ServicioExterno s, CancellationToken _) => Resumen(s, 0, 0, 0));
        _panel.Setup(p => p.DescargarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ServicioExterno s, CancellationToken _) => Descarga(s, 0));

        ServiceCollection servicios = new();
        servicios.AddSingleton<IServicioConfiguracion>(_configuracion);
        servicios.AddScoped(_ => _panel.Object);
        servicios.AddScoped(_ => _confirmaciones.Object);
        servicios.AddScoped(_ => _repositorioQso.Object);
        _proveedor = servicios.BuildServiceProvider();
    }

    public void Dispose()
    {
        _proveedor.Dispose();
    }

    [Fact]
    public void AutomatizacionPorDefecto_EstaTotalmenteDesactivada()
    {
        // Act
        AutomatizacionConfirmaciones a = new ConfiguracionConfirmacionesGuardada().Automatizacion;

        // Assert
        a.ModoEnvio.Should().Be(ModoEnvioAutomatico.Desactivado);
        a.DescargaPeriodica.Should().BeFalse();
        a.ServiciosEnvio.Should().BeEmpty();
        a.ServiciosDescarga.Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConAutomatizacionDesactivada_NoEnviaNiDescargaNada()
    {
        // Arrange
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EjecutarCicloAsync_ModoDesactivadoConServiciosMarcados_NoEnviaNada()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Desactivado, ServicioExterno.LoTW);
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.EnviarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EjecutarCicloAsync_Periodico_EnviaLaPrimeraVezYNoHastaQuePaseElIntervalo()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.LoTW, intervaloMinutos: 60);
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        _tiempo.Avanzar(TimeSpan.FromMinutes(59));
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        _tiempo.Avanzar(TimeSpan.FromMinutes(2));
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task EjecutarCicloAsync_AlGuardar_EnviaCuandoCambiaElNumeroDeContactosEnMenosDeUnCiclo()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.AlGuardar, ServicioExterno.EQsl);
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Act
        _tiempo.Avanzar(BucleAutomatizacionConfirmaciones.IntervaloCiclo);
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        _conteoQsos++;
        _tiempo.Avanzar(BucleAutomatizacionConfirmaciones.IntervaloCiclo);
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.EnviarAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()), Times.Exactly(2));
        BucleAutomatizacionConfirmaciones.IntervaloCiclo.TotalSeconds.Should().BeLessThan(60);
    }

    [Fact]
    public async Task EjecutarCicloAsync_AlGuardarSinCambios_RevisaDeTodosModosCadaDiezMinutos()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.AlGuardar, ServicioExterno.LoTW);
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Act
        _tiempo.Avanzar(TimeSpan.FromMinutes(EjecutorAutomatizacionConfirmaciones.RevisionCompletaMinutos + 1));
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task EjecutarCicloAsync_ServicioSinConfigurar_NoEnviaYAvisaUnaSolaVez()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.LoTW, intervaloMinutos: 5);
        _confirmaciones.Setup(c => c.ObtenerEstadoAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.EnviarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
        _estado.ObtenerAvisos().Should().ContainSingle(a => a.Nivel == NivelAviso.Advertencia);
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConDisyuntorAbierto_NoEnviaYAvisa()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.EQsl);
        _control.RegistrarFallo(ServicioExterno.EQsl, 1, TimeSpan.FromMinutes(15));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.EnviarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
        _estado.ObtenerAvisos().Should().ContainSingle(a => a.Mensaje.Contains("pausa"));
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConEnviadosYRechazados_GeneraAvisosDeNovedades()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.LoTW);
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Resumen(ServicioExterno.LoTW, enviados: 3, rechazados: 1, pendientes: 0));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _estado.ObtenerAvisos().Should().Contain(a => a.Nivel == NivelAviso.Informacion && a.Mensaje.Contains("3 contacto"));
        _estado.ObtenerAvisos().Should().Contain(a => a.Nivel == NivelAviso.Advertencia && a.Mensaje.Contains("1 contacto"));
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConAvisosDesactivados_NoGeneraAvisosInformativos()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.LoTW, avisar: false);
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Resumen(ServicioExterno.LoTW, enviados: 3, rechazados: 0, pendientes: 0));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _estado.ObtenerAvisos().Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConFalloAlEnviar_RegistraAvisoDeErrorYNoLanza()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.LoTW);
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("caído"));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        Func<Task> accion = () => ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        await accion.Should().NotThrowAsync();
        _estado.ObtenerAvisos().Should().ContainSingle(a => a.Nivel == NivelAviso.Error && a.Mensaje.Contains("caído"));
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConUnServicioFallando_SigueConLosDemas()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.LoTW, ServicioExterno.EQsl);
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("x"));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.EnviarAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConCancelacion_LaPropagaEnVezDeConvertirlaEnAviso()
    {
        // Arrange
        ConfigurarEnvio(ModoEnvioAutomatico.Periodico, ServicioExterno.LoTW);
        using CancellationTokenSource cts = new();
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .Callback(() => cts.Cancel())
            .ThrowsAsync(new OperationCanceledException(cts.Token));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        Func<Task> accion = () => ejecutor.EjecutarCicloAsync(cts.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
        _estado.ObtenerAvisos().Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarCicloAsync_DescargaPeriodica_DescargaLaPrimeraVezYAvisaDeConfirmacionesNuevas()
    {
        // Arrange
        ConfigurarDescarga(ServicioExterno.LoTW, horas: 12);
        _panel.Setup(p => p.DescargarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ReturnsAsync(Descarga(ServicioExterno.LoTW, 4));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        _tiempo.Avanzar(TimeSpan.FromHours(11));
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.DescargarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()), Times.Once);
        _estado.ObtenerAvisos().Should().ContainSingle(a => a.Mensaje.Contains("4 confirmación"));
    }

    [Fact]
    public async Task EjecutarCicloAsync_DescargaPeriodicaTrasElIntervalo_VuelveADescargar()
    {
        // Arrange
        ConfigurarDescarga(ServicioExterno.EQsl, horas: 2);
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        _tiempo.Avanzar(TimeSpan.FromHours(2.1));
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.DescargarAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConCincoFallosDeDescarga_PausaLasDescargasYAvisa()
    {
        // Arrange
        ConfigurarDescarga(ServicioExterno.LoTW, horas: 1);
        _panel.Setup(p => p.DescargarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("sin red"));
        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        for (int i = 0; i < EjecutorAutomatizacionConfirmaciones.FallosDescargaParaPausar; i++)
        {
            await ejecutor.EjecutarCicloAsync(CancellationToken.None);
            if (i < EjecutorAutomatizacionConfirmaciones.FallosDescargaParaPausar - 1)
            {
                _tiempo.Avanzar(TimeSpan.FromMinutes(61));
            }
        }

        // Assert
        _panel.Verify(p => p.DescargarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()), Times.Exactly(EjecutorAutomatizacionConfirmaciones.FallosDescargaParaPausar));
        _estado.DescargaPausada(ServicioExterno.LoTW, _tiempo.GetUtcNow()).Should().BeTrue();
        _estado.ObtenerAvisos().Should().Contain(a => a.Nivel == NivelAviso.Advertencia && a.Mensaje.Contains("se pausa"));
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConLaDescargaPausada_NoDescarga()
    {
        // Arrange
        ConfigurarDescarga(ServicioExterno.LoTW, horas: 1);
        for (int i = 0; i < EjecutorAutomatizacionConfirmaciones.FallosDescargaParaPausar; i++)
        {
            _estado.RegistrarFalloDescarga(ServicioExterno.LoTW, _ahora, EjecutorAutomatizacionConfirmaciones.FallosDescargaParaPausar, TimeSpan.FromMinutes(60));
        }

        EjecutorAutomatizacionConfirmaciones ejecutor = CrearEjecutor();

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        _panel.Verify(p => p.DescargarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BucleEjecutarAsync_AnteUnFalloDelCiclo_ContinuaConElSiguiente()
    {
        // Arrange
        int ciclos = 0;
        _configuracion.Actual.Confirmaciones.Automatizacion.ModoEnvio = ModoEnvioAutomatico.Periodico;
        _configuracion.Actual.Confirmaciones.Automatizacion.ServiciosEnvio.Add(ServicioExterno.LoTW);
        _panel.Setup(p => p.AplicarConfiguracionAsync(It.IsAny<CancellationToken>()))
            .Callback(() => ciclos++)
            .ThrowsAsync(new InvalidOperationException("fallo de ciclo"));
        using CancellationTokenSource cts = new();
        int esperas = 0;
        BucleAutomatizacionConfirmaciones bucle = new(
            CrearEjecutor(),
            NullLogger<BucleAutomatizacionConfirmaciones>.Instance,
            (_, _) =>
            {
                esperas++;
                if (esperas > 3)
                {
                    cts.Cancel();
                }

                return Task.CompletedTask;
            },
            rutaBloqueo: string.Empty);

        // Act
        await bucle.EjecutarAsync(cts.Token);

        // Assert
        ciclos.Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task BucleEjecutarAsync_ConLaCancelacionPedida_TerminaSinLanzar()
    {
        // Arrange
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();
        BucleAutomatizacionConfirmaciones bucle = new(
            CrearEjecutor(),
            NullLogger<BucleAutomatizacionConfirmaciones>.Instance,
            (_, ct) => Task.Delay(Timeout.Infinite, ct),
            rutaBloqueo: string.Empty);

        // Act
        Func<Task> accion = () => bucle.EjecutarAsync(cts.Token);

        // Assert
        await accion.Should().NotThrowAsync();
    }

    [Fact]
    public async Task BucleEjecutarAsync_ConOtraInstanciaTeniendoElBloqueo_NoEjecutaCiclos()
    {
        // Arrange
        string ruta = Path.Combine(Path.GetTempPath(), $"conf-bloqueo-{Guid.NewGuid():N}.lock");
        using FileStream otraInstancia = new(ruta, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using CancellationTokenSource cts = new();
        int esperas = 0;
        BucleAutomatizacionConfirmaciones bucle = new(
            CrearEjecutor(),
            NullLogger<BucleAutomatizacionConfirmaciones>.Instance,
            (_, _) =>
            {
                esperas++;
                if (esperas > 3)
                {
                    cts.Cancel();
                }

                return Task.CompletedTask;
            },
            ruta);

        try
        {
            // Act
            await bucle.EjecutarAsync(cts.Token);

            // Assert
            _configuracion.Cargas.Should().Be(0);
        }
        finally
        {
            otraInstancia.Dispose();
            File.Delete(ruta);
        }
    }

    [Fact]
    public async Task BucleEjecutarAsync_SinOtraInstancia_AdquiereElBloqueoYEjecutaCiclos()
    {
        // Arrange
        string ruta = Path.Combine(Path.GetTempPath(), $"conf-bloqueo-{Guid.NewGuid():N}.lock");
        using CancellationTokenSource cts = new();
        int esperas = 0;
        BucleAutomatizacionConfirmaciones bucle = new(
            CrearEjecutor(),
            NullLogger<BucleAutomatizacionConfirmaciones>.Instance,
            (_, _) =>
            {
                esperas++;
                if (esperas > 2)
                {
                    cts.Cancel();
                }

                return Task.CompletedTask;
            },
            ruta);

        try
        {
            // Act
            await bucle.EjecutarAsync(cts.Token);

            // Assert
            _configuracion.Cargas.Should().BeGreaterThan(0);
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    private EjecutorAutomatizacionConfirmaciones CrearEjecutor()
    {
        return new EjecutorAutomatizacionConfirmaciones(
            _proveedor.GetRequiredService<IServiceScopeFactory>(),
            _estado,
            _control,
            _tiempo,
            NullLogger<EjecutorAutomatizacionConfirmaciones>.Instance);
    }

    private void ConfigurarEnvio(ModoEnvioAutomatico modo, ServicioExterno servicio, int intervaloMinutos = 60, bool avisar = true)
    {
        ConfigurarEnvio(modo, servicio, servicio, intervaloMinutos, avisar);
    }

    private void ConfigurarEnvio(ModoEnvioAutomatico modo, ServicioExterno primero, ServicioExterno segundo, int intervaloMinutos = 60, bool avisar = true)
    {
        AutomatizacionConfirmaciones a = _configuracion.Actual.Confirmaciones.Automatizacion;
        a.ModoEnvio = modo;
        a.IntervaloEnvioMinutos = intervaloMinutos;
        a.AvisarNovedades = avisar;
        a.ServiciosEnvio = new List<ServicioExterno> { primero };
        if (segundo != primero)
        {
            a.ServiciosEnvio.Add(segundo);
        }
    }

    private void ConfigurarDescarga(ServicioExterno servicio, int horas)
    {
        AutomatizacionConfirmaciones a = _configuracion.Actual.Confirmaciones.Automatizacion;
        a.DescargaPeriodica = true;
        a.IntervaloDescargaHoras = horas;
        a.ServiciosDescarga = new List<ServicioExterno> { servicio };
    }

    private static ResumenEnvio Resumen(ServicioExterno servicio, int enviados, int rechazados, int pendientes)
    {
        return new ResumenEnvio(servicio, enviados, rechazados, pendientes, false, false, null, Array.Empty<IncidenciaEnvio>());
    }

    private static ResultadoDescarga Descarga(ServicioExterno servicio, int nuevas)
    {
        return new ResultadoDescarga(servicio, nuevas, Array.Empty<ConfirmacionQso>(), nuevas, 0, 0, 0, 0, null);
    }
}
