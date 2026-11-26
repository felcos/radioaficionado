using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Puerta en memoria: sustituye a la Web real (sin red). Guarda los lotes recibidos y puede simular fallos o contactos desconocidos.
/// </summary>
internal sealed class PuertaWebEnMemoria : IPuertaConfirmacionesWeb
{
    public List<IReadOnlyList<RegistroConfirmacionRemoto>> Lotes { get; } = new();

    public bool Configurada { get; set; } = true;

    public Exception? Fallo { get; set; }

    public HashSet<Guid> ContactosDesconocidos { get; } = new();

    public Task<bool> EstaConfiguradaAsync(CancellationToken ct) => Task.FromResult(Configurada);

    public Task<RespuestaConfirmacionesWeb> EnviarAsync(IReadOnlyList<RegistroConfirmacionRemoto> registros, CancellationToken ct)
    {
        if (Fallo is not null)
        {
            throw Fallo;
        }

        Lotes.Add(registros);
        List<Guid> sinContacto = registros.Where(r => ContactosDesconocidos.Contains(r.QsoId)).Select(r => r.QsoId).ToList();
        return Task.FromResult(new RespuestaConfirmacionesWeb(registros.Count - sinContacto.Count, 0, sinContacto, new List<string>()));
    }
}

/// <summary>
/// Tests del sincronizador de estado de confirmaciones con la Web (Fase 7): opt-in, solo novedades, lotes, reintentos y fallos de red.
/// </summary>
public sealed class SincronizadorConfirmacionesTests
{
    private static readonly DateTimeOffset _fecha = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    private readonly ConfiguracionEnMemoria _configuracion = new();
    private readonly Mock<IRepositorioConfirmaciones> _repositorio = new();
    private readonly PuertaWebEnMemoria _puerta = new();
    private readonly EstadoSincronizacionConfirmaciones _estado = new();
    private readonly List<RegistroConfirmacion> _registros = new();

    public SincronizadorConfirmacionesTests()
    {
        _repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _registros.ToList());
        _configuracion.Actual.Confirmaciones.SincronizacionWeb.Activada = true;
        _configuracion.Actual.Confirmaciones.SincronizacionWeb.UrlServidor = "https://ham.ejemplo.test";
    }

    private SincronizadorConfirmaciones Crear(RadioAficionado.Dominio.Demo.IServicioModoDemo? demo = null)
    {
        return new SincronizadorConfirmaciones(
            _repositorio.Object,
            _puerta,
            _configuracion,
            _estado,
            new TiempoFalso(_fecha),
            NullLogger<SincronizadorConfirmaciones>.Instance,
            demo);
    }

    private RegistroConfirmacion AgregarEnviado(ServicioExterno servicio = ServicioExterno.LoTW)
    {
        RegistroConfirmacion r = RegistroConfirmacion.Crear(Guid.NewGuid(), servicio);
        r.MarcarEnviado(_fecha);
        _registros.Add(r);
        return r;
    }

    [Fact]
    public void SincronizacionWeb_PorDefecto_EstaDesactivada()
    {
        // Act
        SincronizacionWebConfirmaciones a = new ConfiguracionConfirmacionesGuardada().SincronizacionWeb;

        // Assert
        a.Activada.Should().BeFalse();
    }

    [Fact]
    public async Task SincronizarAsync_Desactivada_NoEnviaNadaYSeOmite()
    {
        // Arrange
        _configuracion.Actual.Confirmaciones.SincronizacionWeb.Activada = false;
        AgregarEnviado();

        // Act
        ResultadoSincronizacionConfirmaciones resultado = await Crear().SincronizarAsync(false, CancellationToken.None);

        // Assert
        (resultado.Omitida, _puerta.Lotes.Count).Should().Be((true, 0));
    }

    [Fact]
    public async Task SincronizarAsync_EnModoDemo_NoEnviaNadaALaWeb()
    {
        // Arrange
        Mock<RadioAficionado.Dominio.Demo.IServicioModoDemo> demo = new();
        demo.SetupGet(d => d.EsSimulado).Returns(true);
        AgregarEnviado();

        // Act
        ResultadoSincronizacionConfirmaciones resultado = await Crear(demo.Object).SincronizarAsync(false, CancellationToken.None);

        // Assert
        (resultado.Omitida, _puerta.Lotes.Count).Should().Be((true, 0));
    }

    [Fact]
    public async Task SincronizarAsync_SinClaveODireccion_SeOmiteSinEnviar()
    {
        // Arrange
        _puerta.Configurada = false;
        AgregarEnviado();

        // Act
        ResultadoSincronizacionConfirmaciones resultado = await Crear().SincronizarAsync(false, CancellationToken.None);

        // Assert
        (resultado.Omitida, _puerta.Lotes.Count).Should().Be((true, 0));
    }

    [Fact]
    public async Task SincronizarAsync_ConRegistrosSinEnviar_NoLosEnvia()
    {
        // Arrange
        _registros.Add(RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.EQsl));
        RegistroConfirmacion enviado = AgregarEnviado();

        // Act
        await Crear().SincronizarAsync(false, CancellationToken.None);

        // Assert
        _puerta.Lotes.Single().Select(r => r.QsoId).Should().Equal(enviado.QsoId);
    }

    [Fact]
    public async Task SincronizarAsync_SegundoCicloSinCambios_NoVuelveAEnviar()
    {
        // Arrange
        AgregarEnviado();
        SincronizadorConfirmaciones sincronizador = Crear();
        await sincronizador.SincronizarAsync(false, CancellationToken.None);

        // Act
        ResultadoSincronizacionConfirmaciones segundo = await sincronizador.SincronizarAsync(false, CancellationToken.None);

        // Assert
        (segundo.Enviados, _puerta.Lotes.Count).Should().Be((0, 1));
    }

    [Fact]
    public async Task SincronizarAsync_CuandoCambiaUnEstado_EnviaSoloEseRegistro()
    {
        // Arrange
        RegistroConfirmacion cambiante = AgregarEnviado();
        AgregarEnviado(ServicioExterno.EQsl);
        SincronizadorConfirmaciones sincronizador = Crear();
        await sincronizador.SincronizarAsync(false, CancellationToken.None);
        cambiante.MarcarConfirmado(_fecha.AddDays(1));

        // Act
        await sincronizador.SincronizarAsync(false, CancellationToken.None);

        // Assert
        _puerta.Lotes[1].Select(r => (r.QsoId, r.Estado)).Should().Equal((cambiante.QsoId, EstadoConfirmacion.Confirmado));
    }

    [Fact]
    public async Task SincronizarAsync_TrasReintentarUnRechazado_EnviaElRegresoASinEnviar()
    {
        // Arrange
        RegistroConfirmacion r = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        r.MarcarRechazado("Certificado caducado");
        _registros.Add(r);
        SincronizadorConfirmaciones sincronizador = Crear();
        await sincronizador.SincronizarAsync(false, CancellationToken.None);
        r.Reintentar();

        // Act
        await sincronizador.SincronizarAsync(false, CancellationToken.None);

        // Assert
        _puerta.Lotes[1].Single().Estado.Should().Be(EstadoConfirmacion.SinEnviar);
    }

    [Fact]
    public async Task SincronizarAsync_ConMasDeUnLote_ParteEnLotesDeDoscientos()
    {
        // Arrange
        for (int i = 0; i < 450; i++)
        {
            AgregarEnviado();
        }

        // Act
        await Crear().SincronizarAsync(false, CancellationToken.None);

        // Assert
        _puerta.Lotes.Select(l => l.Count).Should().Equal(200, 200, 50);
    }

    [Fact]
    public async Task SincronizarAsync_ConContactoDesconocidoEnLaWeb_QuedaPendienteYSeReintenta()
    {
        // Arrange
        RegistroConfirmacion r = AgregarEnviado();
        _puerta.ContactosDesconocidos.Add(r.QsoId);
        SincronizadorConfirmaciones sincronizador = Crear();
        ResultadoSincronizacionConfirmaciones primero = await sincronizador.SincronizarAsync(false, CancellationToken.None);
        _puerta.ContactosDesconocidos.Clear();

        // Act
        ResultadoSincronizacionConfirmaciones segundo = await sincronizador.SincronizarAsync(false, CancellationToken.None);

        // Assert
        (primero.Pendientes, segundo.Aplicados, segundo.Pendientes).Should().Be((1, 1, 0));
    }

    [Fact]
    public async Task SincronizarAsync_ConFalloDeRed_NoLanzaConservaPendientesYReintenta()
    {
        // Arrange
        AgregarEnviado();
        _puerta.Fallo = new HttpRequestException("sin red");
        SincronizadorConfirmaciones sincronizador = Crear();

        // Act
        ResultadoSincronizacionConfirmaciones fallido = await sincronizador.SincronizarAsync(false, CancellationToken.None);
        _puerta.Fallo = null;
        ResultadoSincronizacionConfirmaciones recuperado = await sincronizador.SincronizarAsync(false, CancellationToken.None);

        // Assert
        (fallido.Pendientes, _estado.UltimaSincronizacion is not null, recuperado.Aplicados).Should().Be((1, true, 1));
    }

    [Fact]
    public async Task SincronizarAsync_ConFalloDeRed_NoMarcaLaSincronizacionComoCompleta()
    {
        // Arrange
        AgregarEnviado();
        _puerta.Fallo = new HttpRequestException("sin red");

        // Act
        await Crear().SincronizarAsync(false, CancellationToken.None);

        // Assert
        (_estado.UltimaSincronizacion, _estado.UltimoIntento).Should().Be((null, _fecha));
    }

    [Fact]
    public async Task SincronizarAsync_Forzando_ReenviaTodoAunqueYaEstuvieraEnviado()
    {
        // Arrange
        AgregarEnviado();
        SincronizadorConfirmaciones sincronizador = Crear();
        await sincronizador.SincronizarAsync(false, CancellationToken.None);

        // Act
        await sincronizador.SincronizarAsync(true, CancellationToken.None);

        // Assert
        _puerta.Lotes.Count.Should().Be(2);
    }

    [Fact]
    public async Task SincronizarAsync_Cancelado_PropagaLaCancelacion()
    {
        // Arrange
        AgregarEnviado();
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task> accion = () => Crear().SincronizarAsync(false, cts.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task EjecutarCicloAsync_SoloConLaWebActivada_SincronizaYRespetaElIntervalo()
    {
        // Arrange
        Mock<ISincronizadorConfirmaciones> sincronizador = new();
        sincronizador.Setup(s => s.SincronizarAsync(false, It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                _estado.Anotar(new ResultadoSincronizacionConfirmaciones(false, 0, 0, 0, "ok"), _fecha, true);
                return Task.FromResult(new ResultadoSincronizacionConfirmaciones(false, 0, 0, 0, "ok"));
            });
        ServiceCollection servicios = new();
        servicios.AddSingleton<IServicioConfiguracion>(_configuracion);
        servicios.AddSingleton(_estado);
        servicios.AddScoped(_ => sincronizador.Object);
        using ServiceProvider proveedor = servicios.BuildServiceProvider();
        TiempoFalso tiempo = new(_fecha);
        EjecutorAutomatizacionConfirmaciones ejecutor = new(
            proveedor.GetRequiredService<IServiceScopeFactory>(),
            new EstadoAutomatizacionConfirmaciones(),
            new ControlEnviosConfirmaciones(tiempo),
            tiempo,
            NullLogger<EjecutorAutomatizacionConfirmaciones>.Instance);

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        tiempo.Avanzar(TimeSpan.FromMinutes(10));
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);
        tiempo.Avanzar(TimeSpan.FromMinutes(25));
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        sincronizador.Verify(s => s.SincronizarAsync(false, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public void AgregarCapaDeInfraestructura_ResuelveElSincronizadorYLaPuertaHttp()
    {
        // Arrange
        using SqliteConnection conexion = new("DataSource=:memory:");
        conexion.Open();
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AddDbContext<ContextoRadioAficionado>(o => o.UseSqlite(conexion));
        servicios.AgregarCapaDeInfraestructura();
        servicios.AddSingleton(new Mock<IAlmacenCredenciales>().Object);
        using ServiceProvider proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using IServiceScope ambito = proveedor.CreateScope();

        // Act
        ISincronizadorConfirmaciones sincronizador = ambito.ServiceProvider.GetRequiredService<ISincronizadorConfirmaciones>();

        // Assert
        sincronizador.Should().BeOfType<SincronizadorConfirmaciones>();
    }

    [Fact]
    public async Task EjecutarCicloAsync_ConLaWebDesactivada_NoLlamaAlSincronizador()
    {
        // Arrange
        _configuracion.Actual.Confirmaciones.SincronizacionWeb.Activada = false;
        Mock<ISincronizadorConfirmaciones> sincronizador = new();
        ServiceCollection servicios = new();
        servicios.AddSingleton<IServicioConfiguracion>(_configuracion);
        servicios.AddScoped(_ => sincronizador.Object);
        using ServiceProvider proveedor = servicios.BuildServiceProvider();
        TiempoFalso tiempo = new(_fecha);
        EjecutorAutomatizacionConfirmaciones ejecutor = new(
            proveedor.GetRequiredService<IServiceScopeFactory>(),
            new EstadoAutomatizacionConfirmaciones(),
            new ControlEnviosConfirmaciones(tiempo),
            tiempo,
            NullLogger<EjecutorAutomatizacionConfirmaciones>.Instance);

        // Act
        await ejecutor.EjecutarCicloAsync(CancellationToken.None);

        // Assert
        sincronizador.VerifyNoOtherCalls();
    }
}

/// <summary>
/// Tests de la salida HTTP hacia la Web: dirección, clave en cabecera, contrato JSON y errores sin filtrar la clave. Sin red real.
/// </summary>
public sealed class PuertaConfirmacionesWebHttpTests
{
    private const string ClaveSecreta = "ra_clave-secreta-de-prueba";

    private sealed class ManejadorFalso : HttpMessageHandler
    {
        public HttpRequestMessage? Peticion { get; private set; }

        public string? Cuerpo { get; private set; }

        public HttpStatusCode Estado { get; set; } = HttpStatusCode.OK;

        public string Respuesta { get; set; } = "{\"aplicados\":1,\"sinCambios\":0,\"sinContacto\":[],\"errores\":[]}";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Peticion = request;
            Cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(Estado) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") };
        }
    }

    private readonly ConfiguracionEnMemoria _configuracion = new();
    private readonly AlmacenEnMemoria _almacen = new();
    private readonly ManejadorFalso _manejador = new();

    private async Task<PuertaConfirmacionesWebHttp> CrearAsync(string url = "https://ham.ejemplo.test/", bool conClave = true)
    {
        _configuracion.Actual.Confirmaciones.SincronizacionWeb.UrlServidor = url;
        if (conClave)
        {
            await _almacen.GuardarAsync(ServicioExterno.RelayWeb, PuertaConfirmacionesWebHttp.CuentaRelay, PuertaConfirmacionesWebHttp.SecretoRelay, ClaveSecreta);
        }

        return new PuertaConfirmacionesWebHttp(new HttpClient(_manejador), _configuracion, _almacen);
    }

    private static RegistroConfirmacionRemoto Registro(string? motivo = null)
    {
        return new RegistroConfirmacionRemoto(
            Guid.NewGuid(), ServicioExterno.LoTW, motivo is null ? EstadoConfirmacion.Enviado : EstadoConfirmacion.Rechazado,
            new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero), null, motivo);
    }

    [Theory]
    [InlineData("https://ham.felcos.es", true)]
    [InlineData("https://ham.felcos.es/", true)]
    [InlineData("http://localhost:5700", true)]
    [InlineData("http://127.0.0.1:5700", true)]
    [InlineData("http://ham.felcos.es", false)]
    [InlineData("ftp://ham.felcos.es", false)]
    [InlineData("ham.felcos.es", false)]
    [InlineData("", false)]
    public void TryNormalizarUrl_SegunEsquema_ExigeHttpsSalvoLocalhost(string url, bool esperado)
    {
        // Act
        bool valida = PuertaConfirmacionesWebHttp.TryNormalizarUrl(url, out _);

        // Assert
        valida.Should().Be(esperado);
    }

    [Fact]
    public async Task EnviarAsync_ConConfiguracionValida_PostConClaveEnCabeceraYSinClaveEnCuerpoNiUrl()
    {
        // Arrange
        PuertaConfirmacionesWebHttp puerta = await CrearAsync();

        // Act
        RespuestaConfirmacionesWeb respuesta = await puerta.EnviarAsync(new[] { Registro() }, CancellationToken.None);

        // Assert
        (_manejador.Peticion!.RequestUri!.ToString(), _manejador.Peticion.Headers.GetValues("X-Api-Key").Single(), _manejador.Cuerpo!.Contains(ClaveSecreta), respuesta.Aplicados)
            .Should().Be(("https://ham.ejemplo.test/api/confirmaciones/sincronizar", ClaveSecreta, false, 1));
    }

    [Fact]
    public async Task EnviarAsync_SerializaEstadosComoTextoYSoloCamposDeEstado()
    {
        // Arrange
        PuertaConfirmacionesWebHttp puerta = await CrearAsync();

        // Act
        await puerta.EnviarAsync(new[] { Registro("Certificado caducado") }, CancellationToken.None);

        // Assert
        using JsonDocument json = JsonDocument.Parse(_manejador.Cuerpo!);
        JsonElement r = json.RootElement.GetProperty("registros")[0];
        (r.GetProperty("servicio").GetString(), r.GetProperty("estado").GetString(), r.EnumerateObject().Count())
            .Should().Be(("LoTW", "Rechazado", 6));
    }

    [Fact]
    public async Task EnviarAsync_ConRespuestaDeError_LanzaSinIncluirLaClaveEnElMensaje()
    {
        // Arrange
        PuertaConfirmacionesWebHttp puerta = await CrearAsync();
        _manejador.Estado = HttpStatusCode.Unauthorized;

        // Act
        Func<Task> accion = () => puerta.EnviarAsync(new[] { Registro() }, CancellationToken.None);

        // Assert
        (await accion.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().NotContain(ClaveSecreta);
    }

    [Fact]
    public async Task EnviarAsync_SinClaveGuardada_LanzaInvalidOperation()
    {
        // Arrange
        PuertaConfirmacionesWebHttp puerta = await CrearAsync(conClave: false);

        // Act
        Func<Task> accion = () => puerta.EnviarAsync(new[] { Registro() }, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task EnviarAsync_ConDireccionHttpNoLocal_NoEnviaNada()
    {
        // Arrange
        PuertaConfirmacionesWebHttp puerta = await CrearAsync("http://ham.ejemplo.test");

        // Act
        Func<Task> accion = () => puerta.EnviarAsync(new[] { Registro() }, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
        _manejador.Peticion.Should().BeNull();
    }

    [Fact]
    public async Task EnviarAsync_ConLoteDeMasDeDoscientos_LanzaArgumentException()
    {
        // Arrange
        PuertaConfirmacionesWebHttp puerta = await CrearAsync();
        List<RegistroConfirmacionRemoto> lote = Enumerable.Range(0, 201).Select(_ => Registro()).ToList();

        // Act
        Func<Task> accion = () => puerta.EnviarAsync(lote, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task EstaConfiguradaAsync_ConDireccionYClave_EsTrueYSinClaveEsFalse()
    {
        // Arrange
        PuertaConfirmacionesWebHttp conClave = await CrearAsync();
        bool con = await conClave.EstaConfiguradaAsync(CancellationToken.None);
        ConfiguracionEnMemoria otraConfiguracion = new();
        otraConfiguracion.Actual.Confirmaciones.SincronizacionWeb.UrlServidor = "https://ham.ejemplo.test";
        PuertaConfirmacionesWebHttp sinClave = new(new HttpClient(_manejador), otraConfiguracion, new AlmacenEnMemoria());

        // Act
        bool sin = await sinClave.EstaConfiguradaAsync(CancellationToken.None);

        // Assert
        (con, sin).Should().Be((true, false));
    }
}
