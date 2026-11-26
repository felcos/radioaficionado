using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Infraestructura.Calidad;
using RadioAficionado.Infraestructura.HerramientasExtra;

namespace RadioAficionado.Infraestructura.Tests.HerramientasExtra;

/// <summary>Carpeta temporal por prueba.</summary>
public abstract class PruebaConCarpeta : IDisposable
{
    protected PruebaConCarpeta()
    {
        Carpeta = Path.Combine(Path.GetTempPath(), "ra-hx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Carpeta);
    }

    protected string Carpeta { get; }

    protected string FicheroFalso(string nombre = "herramienta.exe")
    {
        string ruta = Path.Combine(Carpeta, nombre);
        File.WriteAllText(ruta, "no es un ejecutable real");
        return ruta;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Carpeta, true);
        }
        catch (IOException)
        {
            // No se pudo limpiar la carpeta temporal de la prueba.
        }
    }
}

/// <summary>Ejecutor comun: validaciones, argumentos sin shell, salida acotada e interruptor de circuito.</summary>
public sealed class EjecutorHerramientaExternaTests : PruebaConCarpeta
{
    private static ResultadoProceso Proceso(int codigo = 0, string salida = "ok", bool tiempo = false, bool noLanzo = false) => new(codigo, salida, string.Empty, tiempo, noLanzo, 0.1);

    private SolicitudHerramientaExterna Solicitud(IReadOnlyList<string>? args = null) => new(FicheroFalso(), args ?? new[] { "--version" }, Path.Combine(Carpeta, "trabajo"), TimeSpan.FromSeconds(5));

    private static EjecutorHerramientaExterna Crear(Mock<IEjecutorProcesos> procesos) => new(procesos.Object);

    [Fact]
    public async Task Ejecutar_RutaVacia_NoConfigurada()
    {
        // Arrange
        EjecutorHerramientaExterna e = Crear(new Mock<IEjecutorProcesos>());

        // Act
        ResultadoHerramientaExterna r = await e.EjecutarAsync("x", new SolicitudHerramientaExterna(string.Empty, Array.Empty<string>(), Carpeta, TimeSpan.FromSeconds(1)), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.NoConfigurada);
    }

    [Theory]
    [InlineData("relativa.exe")]
    [InlineData("C:\\no\\existe\\nada.exe")]
    public async Task Ejecutar_RutaRelativaOInexistente_NoEncontrada(string ruta)
    {
        // Arrange
        EjecutorHerramientaExterna e = Crear(new Mock<IEjecutorProcesos>());

        // Act
        ResultadoHerramientaExterna r = await e.EjecutarAsync("x", new SolicitudHerramientaExterna(ruta, Array.Empty<string>(), Carpeta, TimeSpan.FromSeconds(1)), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.NoEncontrada);
    }

    [Fact]
    public async Task Ejecutar_ArgumentosConCaracteresEspeciales_SePasanTalCualComoLista()
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();
        IReadOnlyList<string>? recibidos = null;
        procesos.Setup(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, string, TimeSpan, CancellationToken>((_, a, _, _, _) => recibidos = a)
            .ReturnsAsync(Proceso());
        string[] peligrosos = { "NOAA 19 & calc.exe", "$(whoami)", "`id`", "a;b|c>d", "\"comillas\"" };

        // Act
        ResultadoHerramientaExterna r = await Crear(procesos).EjecutarAsync("x", Solicitud(peligrosos), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.Correcto);
        recibidos.Should().Equal(peligrosos);
    }

    [Fact]
    public async Task Ejecutar_ArgumentoConCaracterNulo_NoSeLanza()
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();

        // Act
        ResultadoHerramientaExterna r = await Crear(procesos).EjecutarAsync("x", Solicitud(new[] { "a\0b" }), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.ErrorEjecucion);
        procesos.Verify(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Ejecutar_TresFallosSeguidos_AbreElCircuitoYReactivarLoCierra()
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();
        procesos.Setup(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Proceso(codigo: 1, salida: "fallo"));
        EjecutorHerramientaExterna e = Crear(procesos);
        SolicitudHerramientaExterna s = Solicitud();

        // Act
        for (int i = 0; i < 3; i++)
        {
            await e.EjecutarAsync("sat", s, CancellationToken.None);
        }

        ResultadoHerramientaExterna cuarta = await e.EjecutarAsync("sat", s, CancellationToken.None);
        bool abierto = e.CircuitoAbierto("sat");
        e.Reactivar("sat");

        // Assert
        abierto.Should().BeTrue();
        cuarta.Estado.Should().Be(EstadoHerramienta.CircuitoAbierto);
        e.CircuitoAbierto("sat").Should().BeFalse();
        procesos.Verify(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task Ejecutar_UnExitoEntreFallos_ReiniciaLaCuenta()
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();
        Queue<ResultadoProceso> cola = new(new[] { Proceso(1), Proceso(1), Proceso(0), Proceso(1), Proceso(1) });
        procesos.Setup(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => cola.Dequeue());
        EjecutorHerramientaExterna e = Crear(procesos);

        // Act
        for (int i = 0; i < 5; i++)
        {
            await e.EjecutarAsync("sat", Solicitud(), CancellationToken.None);
        }

        // Assert
        e.CircuitoAbierto("sat").Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_TiempoAgotado_DevuelveTiempoAgotadoYCuentaComoFallo()
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();
        procesos.Setup(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Proceso(-1, tiempo: true));
        EjecutorHerramientaExterna e = Crear(procesos);

        // Act
        // H3: la herramienta "nec" ahora exige un nombre de fichero de la lista cerrada (nec2c.exe), no "herramienta.exe".
        SolicitudHerramientaExterna solicitud = new(FicheroFalso("nec2c.exe"), new[] { "--version" }, Path.Combine(Carpeta, "trabajo"), TimeSpan.FromSeconds(5));
        ResultadoHerramientaExterna r = await e.EjecutarAsync("nec", solicitud, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.TiempoAgotado);
    }

    [Theory]
    [InlineData("satdump", "malware.exe")]
    [InlineData("satdump", "cmd.exe")]
    [InlineData("nec", "powershell.exe")]
    [InlineData("nec", "satdump.exe")]
    public async Task Ejecutar_NombreFueraDeLaListaCerrada_NoEjecutaNada(string herramienta, string nombre)
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();
        EjecutorHerramientaExterna e = Crear(procesos);
        SolicitudHerramientaExterna solicitud = new(FicheroFalso(nombre), new[] { "--version" }, Path.Combine(Carpeta, "trabajo"), TimeSpan.FromSeconds(5));

        // Act
        ResultadoHerramientaExterna r = await e.EjecutarAsync(herramienta, solicitud, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.NoEncontrada);
        procesos.Verify(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("satdump", "SatDump.EXE", true)]
    [InlineData("satdump", "satdump-ui", true)]
    [InlineData("nec", "nec2c", true)]
    [InlineData("nec", "NEC2++.exe", true)]
    [InlineData("nec", "nec2c.exe.bat", false)]
    [InlineData("satdump", "x", false)]
    public void NombreEjecutableEsperado_AplicaLaListaCerradaSinDistinguirMayusculas(string herramienta, string nombre, bool esperado)
    {
        // Act
        bool resultado = EjecutorHerramientaExterna.NombreEjecutableEsperado(herramienta, Path.Combine(Path.GetTempPath(), nombre));

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public async Task Ejecutar_Cancelado_NoCuentaComoFallo()
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();
        procesos.Setup(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());
        EjecutorHerramientaExterna e = Crear(procesos);

        // Act
        for (int i = 0; i < 4; i++)
        {
            ResultadoHerramientaExterna r = await e.EjecutarAsync("sat", Solicitud(), CancellationToken.None);
            r.Estado.Should().Be(EstadoHerramienta.Cancelado);
        }

        // Assert
        e.CircuitoAbierto("sat").Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_SalidaMuyLarga_SeAcotaALosUltimosCaracteres()
    {
        // Arrange
        Mock<IEjecutorProcesos> procesos = new();
        procesos.Setup(p => p.EjecutarAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Proceso(0, new string('x', EjecutorHerramientaExterna.MaximoSalida * 3)));

        // Act
        ResultadoHerramientaExterna r = await Crear(procesos).EjecutarAsync("sat", Solicitud(), CancellationToken.None);

        // Assert
        r.Salida.Length.Should().Be(EjecutorHerramientaExterna.MaximoSalida);
    }

    [Fact]
    public async Task Ejecutar_ConUnEjecutableRealDelSistema_DevuelveCorrectoYSuSalida()
    {
        // Arrange
        string? dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (string.IsNullOrWhiteSpace(dotnet) || !File.Exists(dotnet))
        {
            return;
        }

        using EjecutorProcesos real = new();
        EjecutorHerramientaExterna e = new(real);

        // Act
        ResultadoHerramientaExterna r = await e.EjecutarAsync("dotnet", new SolicitudHerramientaExterna(dotnet, new[] { "--version" }, Carpeta, TimeSpan.FromSeconds(30)), CancellationToken.None);
        ResultadoHerramientaExterna mal = await e.EjecutarAsync("dotnet", new SolicitudHerramientaExterna(dotnet, new[] { "no-existe & calc.exe" }, Carpeta, TimeSpan.FromSeconds(30)), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.Correcto);
        r.Salida.Trim().Should().MatchRegex(@"^\d+\.\d+");
        mal.Estado.Should().Be(EstadoHerramienta.ErrorEjecucion);
        (mal.Salida + mal.SalidaError).Should().Contain("no-existe & calc.exe");
    }
}

/// <summary>Ejecutor falso de herramientas que escribe ficheros en la carpeta de trabajo.</summary>
internal sealed class EjecutorHerramientaFalso : IEjecutorHerramientaExterna
{
    private readonly Func<SolicitudHerramientaExterna, CancellationToken, Task<ResultadoHerramientaExterna>> _accion;
    private bool _abierto;

    public EjecutorHerramientaFalso(Func<SolicitudHerramientaExterna, CancellationToken, Task<ResultadoHerramientaExterna>> accion)
    {
        _accion = accion;
    }

    public List<SolicitudHerramientaExterna> Solicitudes { get; } = new();

    public Task<ResultadoHerramientaExterna> EjecutarAsync(string herramienta, SolicitudHerramientaExterna solicitud, CancellationToken ct)
    {
        Solicitudes.Add(solicitud);
        return _accion(solicitud, ct);
    }

    public bool CircuitoAbierto(string herramienta) => _abierto;

    public void Reactivar(string herramienta) => _abierto = false;

    public void Abrir() => _abierto = true;
}

/// <summary>SatDump: preparar, lanzar, sesiones, galeria y limpieza con un ejecutable falso.</summary>
public sealed class ServicioSatDumpTests : PruebaConCarpeta
{
    private static ResultadoHerramientaExterna Ok() => new(EstadoHerramienta.Correcto, 0, "listo", string.Empty, 1);

    private (ServicioSatDump Servicio, RepositorioAjustesHerramientas Ajustes, EjecutorHerramientaFalso Ejecutor) Crear(Func<SolicitudHerramientaExterna, CancellationToken, Task<ResultadoHerramientaExterna>>? accion = null, bool configurar = true, bool licencia = true)
    {
        EjecutorHerramientaFalso ejecutor = new(accion ?? ((s, _) =>
        {
            File.WriteAllBytes(Path.Combine(s.CarpetaTrabajo, "imagen.png"), new byte[] { 1, 2, 3 });
            Directory.CreateDirectory(Path.Combine(s.CarpetaTrabajo, "sub"));
            File.WriteAllBytes(Path.Combine(s.CarpetaTrabajo, "sub", "otra.jpg"), new byte[] { 4 });
            File.WriteAllText(Path.Combine(s.CarpetaTrabajo, "datos.txt"), "no es imagen");
            return Task.FromResult(Ok());
        }));
        RepositorioAjustesHerramientas ajustes = new(Path.Combine(Carpeta, "ajustes.json"));
        ServicioSatDump servicio = new(ejecutor, ajustes, Carpeta);
        if (configurar)
        {
            servicio.Configurar(FicheroFalso("satdump.exe"), licencia).Should().BeNull();
        }

        return (servicio, ajustes, ejecutor);
    }

    [Fact]
    public void Lanzar_SinConfigurar_ExplicaQueFalta()
    {
        // Arrange
        (ServicioSatDump s, _, EjecutorHerramientaFalso e) = Crear(configurar: false);
        PlanRecepcion plan = s.Preparar("NOAA 19", null, null, null).Plan!;

        // Act
        (SesionRecepcion? sesion, string? error) = s.Lanzar(plan);

        // Assert
        sesion.Should().BeNull();
        error.Should().Be("Sat_Err_NoConfigurada");
        e.Solicitudes.Should().BeEmpty();
    }

    [Fact]
    public void Lanzar_SinAceptarLaLicencia_NoLanza()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear(licencia: false);

        // Act
        (_, string? error) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);

        // Assert
        error.Should().Be("Sat_Err_LicenciaPendiente");
    }

    [Fact]
    public void Configurar_RutaRelativa_SeRechaza()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear(configurar: false);

        // Act / Assert
        s.Configurar("satdump", true).Should().Be("Sat_Err_RutaInvalida");
        s.Estado().Configurado.Should().BeFalse();
    }

    [Fact]
    public void Configurar_EjecutableConNombreNoEsperado_SeRechaza()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear(configurar: false);

        // Act / Assert
        s.Configurar(FicheroFalso("malware.exe"), true).Should().Be("Sat_Err_RutaInvalida");
        s.Estado().Configurado.Should().BeFalse();
    }

    [Fact]
    public void Lanzar_RutaQueYaNoExiste_DiceNoEncontrada()
    {
        // Arrange
        (ServicioSatDump s, RepositorioAjustesHerramientas ajustes, _) = Crear();
        AjustesHerramientasExternas a = ajustes.Actual;
        a.RutaSatDump = Path.Combine(Carpeta, "borrado.exe");
        ajustes.Guardar(a);

        // Act
        (_, string? error) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);

        // Assert
        error.Should().Be("Sat_Err_NoEncontrada");
    }

    [Theory]
    [InlineData("NOAA 19", "noaa_apt", 137_100_000L, "APT")]
    [InlineData("NOAA 15", "noaa_apt", 137_620_000L, "APT")]
    [InlineData("NOAA 18", "noaa_apt", 137_912_500L, "APT")]
    [InlineData("METEOR-M2 3", "meteor_m2-x_lrpt", 137_900_000L, "LRPT")]
    [InlineData("noaa19", "noaa_apt", 137_100_000L, "APT")]
    public void Preparar_SateliteConocido_RellenaLosParametrosDelPerfil(string satelite, string pipeline, long hz, string perfil)
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear();

        // Act
        (PlanRecepcion? plan, string? error) = s.Preparar(satelite, null, null, null);

        // Assert
        error.Should().BeNull();
        plan!.Pipeline.Should().Be(pipeline);
        plan.FrecuenciaHz.Should().Be(hz);
        plan.PerfilId.Should().Be(perfil);
        plan.Argumentos.Should().ContainInOrder("live", pipeline, plan.CarpetaSalida, "--source", "rtlsdr");
        plan.Argumentos.Should().ContainInOrder("--frequency", hz.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Preparar_ConPasoDeCuatroMinutos_LaDuracionEsElPasoMasMargen()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear();
        DateTimeOffset aos = DateTimeOffset.UtcNow.AddHours(1);

        // Act
        PlanRecepcion plan = s.Preparar("NOAA 19", null, aos, aos.AddMinutes(4)).Plan!;

        // Assert
        plan.DuracionSegundos.Should().BeInRange(268, 272);
    }

    [Theory]
    [InlineData("ISS", null, "Sat_Err_SateliteDesconocido")]
    [InlineData("NOAA 19", "XXX", "Sat_Err_PerfilDesconocido")]
    public void Preparar_SateliteOPerfilDesconocido_DaElError(string satelite, string? perfil, string esperado)
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear();

        // Act
        (PlanRecepcion? plan, string? error) = s.Preparar(satelite, perfil, null, null);

        // Assert
        plan.Should().BeNull();
        error.Should().Be(esperado);
    }

    [Fact]
    public async Task Lanzar_Correcto_LasImagenesAparecenEnLaGaleriaYSoloLasImagenes()
    {
        // Arrange
        (ServicioSatDump s, _, EjecutorHerramientaFalso e) = Crear();

        // Act
        (SesionRecepcion? sesion, string? error) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);
        await s.EsperarAsync(sesion!.Id);

        // Assert
        error.Should().BeNull();
        sesion.Estado.Should().Be(EstadoRecepcion.Terminada);
        sesion.Imagenes.Should().BeEquivalentTo("imagen.png", "sub/otra.jpg");
        e.Solicitudes.Should().ContainSingle().Which.RutaEjecutable.Should().EndWith("satdump.exe");
    }

    [Fact]
    public async Task Lanzar_ConError_MuestraElMotivoYLaSalida()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear((_, _) => Task.FromResult(new ResultadoHerramientaExterna(EstadoHerramienta.ErrorEjecucion, 2, "salida normal", "dispositivo no encontrado", 1)));

        // Act
        (SesionRecepcion? sesion, _) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);
        await s.EsperarAsync(sesion!.Id);

        // Assert
        sesion.Estado.Should().Be(EstadoRecepcion.Error);
        sesion.ResultadoProceso.Should().Be(EstadoHerramienta.ErrorEjecucion);
        sesion.Salida.Should().Contain("dispositivo no encontrado");
    }

    [Fact]
    public async Task Lanzar_ConUnaRecepcionEnCurso_RechazaLaSegunda()
    {
        // Arrange
        TaskCompletionSource<ResultadoHerramientaExterna> bloqueo = new();
        (ServicioSatDump s, _, _) = Crear((_, _) => bloqueo.Task);
        (SesionRecepcion? primera, _) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);

        // Act
        (SesionRecepcion? segunda, string? error) = s.Lanzar(s.Preparar("NOAA 18", null, null, null).Plan!);
        bloqueo.SetResult(Ok());
        await s.EsperarAsync(primera!.Id);

        // Assert
        segunda.Should().BeNull();
        error.Should().Be("Sat_Err_EnCurso");
    }

    [Fact]
    public async Task Cancelar_UnaRecepcionEnCurso_QuedaCancelada()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
            return Ok();
        });
        (SesionRecepcion? sesion, _) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);

        // Act
        bool cancelada = s.Cancelar(sesion!.Id);
        await s.EsperarAsync(sesion.Id).WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        cancelada.Should().BeTrue();
        sesion.Estado.Should().NotBe(EstadoRecepcion.EnCurso);
    }

    [Fact]
    public async Task RutaImagen_ConIntentosDeSalirDeLaCarpeta_Devuelve_Null()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear();
        File.WriteAllBytes(Path.Combine(Carpeta, "secreto.png"), new byte[] { 9 });
        (SesionRecepcion? sesion, _) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);
        await s.EsperarAsync(sesion!.Id);

        // Act / Assert
        s.RutaImagen(sesion.Id, "imagen.png").Should().NotBeNull();
        s.RutaImagen(sesion.Id, "sub/otra.jpg").Should().NotBeNull();
        s.RutaImagen(sesion.Id, "datos.txt").Should().BeNull();
        s.RutaImagen(sesion.Id, "../../secreto.png").Should().BeNull();
        s.RutaImagen(sesion.Id, "..\\..\\secreto.png").Should().BeNull();
        s.RutaImagen(sesion.Id, Path.Combine(Carpeta, "secreto.png")).Should().BeNull();
        s.RutaImagen("no-existe", "imagen.png").Should().BeNull();
    }

    [Fact]
    public void LimpiarSalidasAntiguas_BorraSoloLasCarpetasPropiasMasViejasQueElLimite()
    {
        // Arrange
        (ServicioSatDump s, _, _) = Crear();
        string raiz = s.CarpetasSalidasParaPrueba();
        string vieja = Path.Combine(raiz, "20200101-101010-NOAA_19");
        string nueva = Path.Combine(raiz, "20260101-101010-NOAA_19");
        string ajena = Path.Combine(raiz, "mis-documentos");
        foreach (string d in new[] { vieja, nueva, ajena })
        {
            Directory.CreateDirectory(d);
        }

        Directory.SetLastWriteTimeUtc(vieja, DateTime.UtcNow.AddDays(-60));
        Directory.SetLastWriteTimeUtc(ajena, DateTime.UtcNow.AddDays(-60));

        // Act
        int borradas = s.LimpiarSalidasAntiguas();

        // Assert
        borradas.Should().Be(1);
        Directory.Exists(vieja).Should().BeFalse();
        Directory.Exists(nueva).Should().BeTrue();
        Directory.Exists(ajena).Should().BeTrue();
    }

    [Fact]
    public void Lanzar_ConElCircuitoAbierto_NoLanzaYReactivarLoPermite()
    {
        // Arrange
        (ServicioSatDump s, _, EjecutorHerramientaFalso e) = Crear();
        e.Abrir();

        // Act
        (_, string? error) = s.Lanzar(s.Preparar("NOAA 19", null, null, null).Plan!);

        // Assert
        error.Should().Be("Sat_Err_CircuitoAbierto");
    }
}

/// <summary>Metodo auxiliar de prueba para conocer la carpeta de salidas.</summary>
internal static class ServicioSatDumpPruebaExtension
{
    public static string CarpetasSalidasParaPrueba(this ServicioSatDump s) => s.CarpetaSalidas;
}

/// <summary>Simulador NEC: tarjetas, lectura de la salida y adaptador con un ejecutable falso.</summary>
public sealed class SimuladorNecTests : PruebaConCarpeta
{
    private const string SalidaDeEjemplo = @"
                              ---------- ANTENNA INPUT PARAMETERS ----------
  TAG   SEG       VOLTAGE (VOLTS)          CURRENT (AMPS)         IMPEDANCE (OHMS)        ADMITTANCE (MHOS)     POWER
  NO.   NO.     REAL      IMAGINARY     REAL      IMAGINARY     REAL      IMAGINARY     REAL      IMAGINARY   (WATTS)
    1    11  1.0000E+00  0.0000E+00  1.3640E-02 -1.2349E-03  7.2500E+01  6.5640E+00  1.3640E-02 -1.2349E-03  6.8200E-03

                             ---------- RADIATION PATTERNS -----------
 ---- ANGLES ----     ----- POWER GAINS -----       ---- POLARIZATION ----   ---- E(THETA) ----    ---- E(PHI) ----
  THETA     PHI       VERT.   HOR.    TOTAL       AXIAL     TILT  SENSE   MAGNITUDE    PHASE    MAGNITUDE    PHASE
 DEGREES  DEGREES       DB      DB      DB         RATIO  DEGREES         VOLTS/M    DEGREES    VOLTS/M    DEGREES
    0.00     0.00   -999.99   -999.99  -999.99    0.00000    0.00 LINEAR   0.0000E+00    0.00   0.0000E+00    0.00
   90.00     0.00   -999.99      6.38     6.38    0.00000    0.00 LINEAR   0.0000E+00    0.00   0.0000E+00    0.00
   80.00    90.00   -999.99      7.12     7.12    0.00000    0.00 LINEAR   0.0000E+00    0.00   0.0000E+00    0.00
";

    private (AdaptadorSimuladorNec Adaptador, EjecutorHerramientaFalso Ejecutor) Crear(Func<SolicitudHerramientaExterna, CancellationToken, Task<ResultadoHerramientaExterna>> accion, bool configurar = true)
    {
        EjecutorHerramientaFalso ejecutor = new(accion);
        RepositorioAjustesHerramientas ajustes = new(Path.Combine(Carpeta, "ajustes.json"));
        AdaptadorSimuladorNec adaptador = new(ejecutor, ajustes, Path.Combine(Carpeta, "tmp"));
        if (configurar)
        {
            adaptador.Configurar(FicheroFalso("nec2c.exe"), true).Should().BeNull();
        }

        return (adaptador, ejecutor);
    }

    [Theory]
    [InlineData("dipolo", 7.1, 10, 1, 3)]
    [InlineData("vertical", 14.2, 2, 1, 3)]
    [InlineData("yagi", 144.3, 10, 1, 5)]
    public void Generar_DisenosValidos_ProducenTarjetasConLosComandosBasicos(string tipo, double mhz, double altura, double radioMm, int elementos)
    {
        // Act
        string? tarjetas = GeneradorTarjetasNec.Generar(new DisenoNec(tipo, mhz, altura, radioMm, elementos), out string? error);

        // Assert
        error.Should().BeNull();
        tarjetas.Should().StartWith("CM ").And.Contain("\nGW 1 ").And.Contain("\nGE ").And.Contain("\nEX ").And.Contain("\nFR 0 1 0 0 ").And.EndWith("EN\n");
    }

    [Fact]
    public void Generar_YagiDeCincoElementos_TieneCincoHilos()
    {
        // Act
        string tarjetas = GeneradorTarjetasNec.Generar(new DisenoNec("yagi", 144.3, 10, 1, 5), out _)!;

        // Assert
        tarjetas.Split('\n').Count(l => l.StartsWith("GW ", StringComparison.Ordinal)).Should().Be(5);
    }

    [Theory]
    [InlineData("dipolo", 0, 10, 1)]
    [InlineData("dipolo", 7.1, 0.1, 1)]
    [InlineData("dipolo", 7.1, 10, 0)]
    [InlineData("raro", 7.1, 10, 1)]
    public void Generar_ParametrosInvalidos_DevuelveNullYElCodigo(string tipo, double mhz, double altura, double radio)
    {
        // Act
        string? tarjetas = GeneradorTarjetasNec.Generar(new DisenoNec(tipo, mhz, altura, radio, 3), out string? error);

        // Assert
        tarjetas.Should().BeNull();
        error.Should().StartWith("Nec_Err_");
    }

    [Fact]
    public void LeerSalida_SalidaTipicaDeNec2_ExtraeImpedanciaYGananciaMaxima()
    {
        // Act
        (double? r, double? x, double? g) = GeneradorTarjetasNec.LeerSalida(SalidaDeEjemplo);

        // Assert
        r.Should().BeApproximately(72.5, 0.001);
        x.Should().BeApproximately(6.564, 0.001);
        g.Should().BeApproximately(7.12, 0.001);
    }

    [Fact]
    public void LeerSalida_TextoSinDatos_DevuelveNulos()
    {
        // Act
        (double? r, double? x, double? g) = GeneradorTarjetasNec.LeerSalida("nada util");

        // Assert
        r.Should().BeNull();
        x.Should().BeNull();
        g.Should().BeNull();
    }

    [Fact]
    public async Task Simular_SinConfigurar_Desactivada()
    {
        // Arrange
        (AdaptadorSimuladorNec a, EjecutorHerramientaFalso e) = Crear((_, _) => Task.FromResult(new ResultadoHerramientaExterna(EstadoHerramienta.Correcto, 0, string.Empty, string.Empty, 0)), configurar: false);

        // Act
        ResultadoSimulacion r = await a.SimularAsync(new DisenoNec("dipolo", 7.1, 10, 1, 3), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.NoConfigurada);
        r.Codigo.Should().Be("Nec_Err_NoConfigurado");
        e.Solicitudes.Should().BeEmpty();
    }

    [Fact]
    public async Task Simular_Correcto_DevuelveImpedanciaGananciaYRoeYBorraLaCarpetaTemporal()
    {
        // Arrange
        string? carpetaUsada = null;
        (AdaptadorSimuladorNec a, EjecutorHerramientaFalso e) = Crear(async (s, ct) =>
        {
            carpetaUsada = s.CarpetaTrabajo;
            await File.WriteAllTextAsync(Path.Combine(s.CarpetaTrabajo, "salida.out"), SalidaDeEjemplo, ct);
            return new ResultadoHerramientaExterna(EstadoHerramienta.Correcto, 0, string.Empty, string.Empty, 1);
        });

        // Act
        ResultadoSimulacion r = await a.SimularAsync(new DisenoNec("dipolo", 7.1, 10, 1, 3), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.Correcto);
        r.ResistenciaOhm.Should().BeApproximately(72.5, 0.001);
        r.GananciaDbi.Should().BeApproximately(7.12, 0.001);
        r.Roe50.Should().BeGreaterThan(1).And.BeLessThan(2);
        e.Solicitudes[0].Argumentos.Should().ContainInOrder("-i", Path.Combine(carpetaUsada!, "entrada.nec"), "-o", Path.Combine(carpetaUsada!, "salida.out"));
        Directory.Exists(carpetaUsada).Should().BeFalse();
    }

    [Fact]
    public async Task Simular_TiempoAgotado_SeCancelaYSeInforma()
    {
        // Arrange
        (AdaptadorSimuladorNec a, _) = Crear((_, _) => Task.FromResult(new ResultadoHerramientaExterna(EstadoHerramienta.TiempoAgotado, -1, string.Empty, string.Empty, 60)));

        // Act
        ResultadoSimulacion r = await a.SimularAsync(new DisenoNec("dipolo", 7.1, 10, 1, 3), CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoHerramienta.TiempoAgotado);
        r.Codigo.Should().Be("Nec_Err_Tiempo");
    }

    [Fact]
    public async Task Simular_SalidaSinImpedancia_DiceQueEsIlegible()
    {
        // Arrange
        (AdaptadorSimuladorNec a, _) = Crear(async (s, ct) =>
        {
            await File.WriteAllTextAsync(Path.Combine(s.CarpetaTrabajo, "salida.out"), "basura", ct);
            return new ResultadoHerramientaExterna(EstadoHerramienta.Correcto, 0, string.Empty, string.Empty, 1);
        });

        // Act
        ResultadoSimulacion r = await a.SimularAsync(new DisenoNec("dipolo", 7.1, 10, 1, 3), CancellationToken.None);

        // Assert
        r.Codigo.Should().Be("Nec_Err_SalidaIlegible");
    }
}

/// <summary>Almacen de calculos, ajustes y catalogo de cables del usuario.</summary>
public sealed class AlmacenesHerramientasTests : PruebaConCarpeta
{
    [Fact]
    public async Task AlmacenCalculos_GuardarListarYEliminar_ConservaLasEntradas()
    {
        // Arrange
        AlmacenCalculosJson almacen = new(Path.Combine(Carpeta, "calc", "calculos.json"));
        CalculoGuardado c = new(Guid.NewGuid(), "Mi dipolo", "dipolo", new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1", ["factor"] = "0.95" }, "notas", DateTimeOffset.UtcNow);

        // Act
        await almacen.GuardarAsync(c, CancellationToken.None);
        await almacen.GuardarAsync(c with { Nombre = "Renombrado" }, CancellationToken.None);
        IReadOnlyList<CalculoGuardado> lista = await almacen.ListarAsync(CancellationToken.None);
        bool borrado = await almacen.EliminarAsync(c.Id, CancellationToken.None);
        IReadOnlyList<CalculoGuardado> vacia = await almacen.ListarAsync(CancellationToken.None);

        // Assert
        lista.Should().ContainSingle();
        lista[0].Nombre.Should().Be("Renombrado");
        lista[0].Entradas["frecuenciaMhz"].Should().Be("7.1");
        borrado.Should().BeTrue();
        vacia.Should().BeEmpty();
    }

    [Fact]
    public async Task AlmacenCalculos_FicheroCorrupto_ListaVaciaYSeSobrescribeAlGuardar()
    {
        // Arrange
        string ruta = Path.Combine(Carpeta, "calculos.json");
        await File.WriteAllTextAsync(ruta, "{esto no es json");
        AlmacenCalculosJson almacen = new(ruta);

        // Act
        IReadOnlyList<CalculoGuardado> antes = await almacen.ListarAsync(CancellationToken.None);
        await almacen.GuardarAsync(new CalculoGuardado(Guid.NewGuid(), "x", "roe", new Dictionary<string, string>(), null, DateTimeOffset.UtcNow), CancellationToken.None);
        IReadOnlyList<CalculoGuardado> despues = await almacen.ListarAsync(CancellationToken.None);

        // Assert
        antes.Should().BeEmpty();
        despues.Should().ContainSingle();
    }

    [Fact]
    public void RepositorioAjustes_GuardaYLeeDeNuevoYUnFicheroIlegibleDaValoresPorDefecto()
    {
        // Arrange
        string ruta = Path.Combine(Carpeta, "ajustes.json");
        RepositorioAjustesHerramientas repo = new(ruta);
        AjustesHerramientasExternas a = repo.Actual;
        a.RutaSatDump = "C:\\sat\\satdump.exe";
        a.LicenciaSatDumpAceptada = true;

        // Act
        repo.Guardar(a);
        AjustesHerramientasExternas leidos = new RepositorioAjustesHerramientas(ruta).Actual;
        File.WriteAllText(ruta, "{{{");
        AjustesHerramientasExternas defecto = new RepositorioAjustesHerramientas(ruta).Actual;

        // Assert
        leidos.RutaSatDump.Should().Be("C:\\sat\\satdump.exe");
        leidos.LicenciaSatDumpAceptada.Should().BeTrue();
        defecto.RutaSatDump.Should().BeNull();
        defecto.LicenciaSatDumpAceptada.Should().BeFalse();
    }

    [Fact]
    public void ProveedorCatalogoCables_SinFichero_DevuelveElCatalogoDeSerieYRecargaSiElFicheroCambia()
    {
        // Arrange
        string ruta = Path.Combine(Carpeta, "cables-usuario.json");
        ProveedorCatalogoCables proveedor = new(ruta);

        // Act
        CatalogoCables sin = proveedor.Obtener(out IReadOnlyList<string> e1);
        File.WriteAllText(ruta, "[{\"id\":\"MIO\",\"impedanciaOhm\":50,\"factorVelocidad\":0.8,\"puntos\":[{\"mhz\":1,\"dbPor100m\":1},{\"mhz\":100,\"dbPor100m\":5}]}]");
        File.SetLastWriteTimeUtc(ruta, DateTime.UtcNow.AddMinutes(1));
        CatalogoCables con = proveedor.Obtener(out IReadOnlyList<string> e2);

        // Assert
        sin.Buscar("MIO").Should().BeNull();
        e1.Should().BeEmpty();
        con.Buscar("MIO").Should().NotBeNull();
        e2.Should().BeEmpty();
    }
}
