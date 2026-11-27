using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Escritorio.Rig;
using RadioAficionado.Escritorio.Satelites;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.Satelites;

/// <summary>Panel de satelites de Escritorio: ubicacion real (sin Madrid fijo), seguimiento como cliente del Servicio, textos es/en.</summary>
[Collection("IdiomaEscritorio")]
public sealed class SeguimientoEscritorioTests
{
    private sealed class ClienteFalso : IClienteSeguimiento
    {
        public List<string> Ordenes { get; } = new();

        public ResultadoOrdenCliente Respuesta { get; set; } = new(true, "ok", null);

        public EstadoSeguimientoDto? Estado { get; set; }

        public (int Norad, bool SoloMostrar, bool Simulacion)? Inicio { get; private set; }

        public Task<EstadoSeguimientoDto?> ObtenerEstadoAsync(CancellationToken ct = default) => Task.FromResult(Estado);

        public Task<(IReadOnlyList<PasoServicioDto> Pasos, bool RequiereUbicacion, string? Error)> ObtenerPasosAsync(int norad, int horas, CancellationToken ct = default)
            => Task.FromResult<(IReadOnlyList<PasoServicioDto>, bool, string?)>((Array.Empty<PasoServicioDto>(), false, null));

        public Task<ResultadoOrdenCliente> IniciarAsync(int norad, DateTime? aosUtc, bool soloMostrar, bool simulacion, CancellationToken ct = default)
        {
            Inicio = (norad, soloMostrar, simulacion);
            return Task.FromResult(Respuesta);
        }

        public Task<ResultadoOrdenCliente> EnviarOrdenAsync(string orden, CancellationToken ct = default)
        {
            Ordenes.Add(orden);
            return Task.FromResult(Respuesta);
        }
    }

    private static PanelSatelitesViewModel Crear(ConfiguracionCompleta? configuracion, IClienteSeguimiento? cliente = null)
    {
        Mock<IServicioSatelites> satelites = new();
        Mock<IServicioConfiguracion> config = new();
        config.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(configuracion ?? new ConfiguracionCompleta());
        return new PanelSatelitesViewModel(satelites.Object, NullLogger<PanelSatelitesViewModel>.Instance, config.Object, cliente);
    }

    private static async Task Esperar(Func<bool> condicion)
    {
        for (int i = 0; i < 100 && !condicion(); i++)
        {
            await Task.Delay(20);
        }
    }

    // ---------------------------------------------------------------- ubicacion

    [Fact]
    public async Task Ubicacion_SinConfigurar_NoUsaMadridYPideConfigurarla()
    {
        // Arrange & Act
        PanelSatelitesViewModel vm = Crear(new ConfiguracionCompleta());
        await Esperar(() => vm.TextoEstado != "Listo");

        // Assert
        vm.LatitudObservador.Should().BeNull();
        vm.LongitudObservador.Should().BeNull();
        vm.TextoEstado.Should().Be(TextosSeguimiento.Instancia["Seg_SinUbicacion"]);
    }

    [Fact]
    public async Task Ubicacion_ConLocalizadorEnLaConfiguracion_SeCargaEnElPanel()
    {
        // Arrange
        ConfiguracionCompleta cfg = new() { Estacion = new ConfiguracionEstacion { Localizador = "IN80DK" } };

        // Act
        PanelSatelitesViewModel vm = Crear(cfg);
        await Esperar(() => vm.LatitudObservador.HasValue);

        // Assert
        vm.LatitudObservador.Should().BeApproximately(40.4, 0.2);
        vm.LongitudObservador.Should().BeApproximately(-3.7, 0.2);
    }

    [Fact]
    public async Task ActualizarPasos_SinUbicacion_NoCalculaNadaYAvisa()
    {
        // Arrange
        Mock<IServicioSatelites> satelites = new();
        PanelSatelitesViewModel vm = new(satelites.Object, NullLogger<PanelSatelitesViewModel>.Instance);
        vm.SateliteSeleccionado = vm.Satelites.First();

        // Act
        await vm.ActualizarPasosCommand.ExecuteAsync(null);

        // Assert
        vm.TextoEstado.Should().Be(TextosSeguimiento.Instancia["Seg_SinUbicacion"]);
        satelites.Verify(s => s.PredecirPasosAsync(It.IsAny<int>(), It.IsAny<RadioAficionado.Dominio.ObjetosDeValor.Coordenadas>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------------------------------------------------------------- estado y ordenes

    [Fact]
    public void AplicarEstado_Siguiendo_MuestraLosDatosYHabilitaPausar()
    {
        // Arrange
        PanelSatelitesViewModel vm = Crear(null);
        TextosSeguimiento.Instancia.EstablecerIdioma("es");

        // Act
        vm.AplicarEstado(new EstadoSeguimientoDto
        {
            Estado = "siguiendo", Azimut = 123.4, Elevacion = 45.6, DistanciaKm = 987, DopplerBajadaHz = 3500, BajadaHz = 435_613_500, SubidaHz = 145_960_000,
            RotorAzimutObjetivo = 123.0, RotorElevacionObjetivo = 45.0, Rotor = "correcto", Radio = "correcto", SegundosRestantes = 125
        });

        // Assert
        vm.SegActivo.Should().BeTrue();
        vm.SegEnCurso.Should().BeTrue();
        vm.SegPausado.Should().BeFalse();
        vm.SegEstadoTexto.Should().Be("Siguiendo");
        vm.SegTiempo.Should().Be("2:05");
        vm.SegBajada.Should().MatchRegex("435[.,]613500");
        vm.SegRotor.Should().MatchRegex("123[.,]0");
    }

    [Fact]
    public void AplicarEstado_EnEmergencia_PermiteReanudarYMuestraElTexto()
    {
        // Arrange
        PanelSatelitesViewModel vm = Crear(null);
        TextosSeguimiento.Instancia.EstablecerIdioma("es");

        // Act
        vm.AplicarEstado(new EstadoSeguimientoDto { Estado = "emergencia" });

        // Assert
        vm.SegPausado.Should().BeTrue();
        vm.SegEnCurso.Should().BeFalse();
        vm.SegEstadoTexto.Should().Be("PARADA DE EMERGENCIA");
    }

    [Fact]
    public void AplicarEstado_SinRespuestaDelServicio_AvisaDeQueNoResponde()
    {
        // Arrange
        PanelSatelitesViewModel vm = Crear(null);
        TextosSeguimiento.Instancia.EstablecerIdioma("es");

        // Act
        vm.AplicarEstado(null);

        // Assert
        vm.SegActivo.Should().BeFalse();
        vm.SegEstadoTexto.Should().Be(TextosSeguimiento.Instancia["Seg_SinServicio"]);
    }

    [Fact]
    public async Task Seguir_ConSateliteElegido_PideAlServicioIniciarElPasoConLasOpciones()
    {
        // Arrange
        ClienteFalso cliente = new();
        PanelSatelitesViewModel vm = Crear(null, cliente);
        vm.SateliteSeleccionado = vm.Satelites.First(s => s.NumeroNorad == 25544);
        vm.SegSoloMostrar = true;

        // Act
        await vm.SeguirCommand.ExecuteAsync(null);

        // Assert
        cliente.Inicio.Should().Be((25544, true, false));
        vm.SegMensaje.Should().Be(TextosSeguimiento.Instancia["Seg_Iniciado"]);
    }

    [Fact]
    public async Task Seguir_SinSateliteElegido_NoLlamaAlServicio()
    {
        // Arrange
        ClienteFalso cliente = new();
        PanelSatelitesViewModel vm = Crear(null, cliente);

        // Act
        await vm.SeguirCommand.ExecuteAsync(null);

        // Assert
        cliente.Inicio.Should().BeNull();
        vm.SegMensaje.Should().Be(TextosSeguimiento.Instancia["Seg_SinSatelite"]);
    }

    [Fact]
    public async Task Seguir_SiElServicioRechaza_MuestraElMotivoLocalizado()
    {
        // Arrange
        ClienteFalso cliente = new() { Respuesta = new ResultadoOrdenCliente(false, "rotor_sin_limites", null) };
        PanelSatelitesViewModel vm = Crear(null, cliente);
        vm.SateliteSeleccionado = vm.Satelites.First();

        // Act
        await vm.SeguirCommand.ExecuteAsync(null);

        // Assert
        vm.SegMensaje.Should().Be(TextosSeguimiento.Instancia["Seg_Err_rotor_sin_limites"]);
    }

    [Theory]
    [InlineData("PausarSeguimientoCommand", "pausar")]
    [InlineData("ReanudarSeguimientoCommand", "reanudar")]
    [InlineData("TerminarSeguimientoCommand", "detener")]
    [InlineData("EmergenciaSeguimientoCommand", "emergencia")]
    public async Task Ordenes_SeEnvianAlServicioConSuNombre(string comando, string orden)
    {
        // Arrange
        ClienteFalso cliente = new();
        PanelSatelitesViewModel vm = Crear(null, cliente);
        System.Reflection.PropertyInfo propiedad = typeof(PanelSatelitesViewModel).GetProperty(comando)!;
        CommunityToolkit.Mvvm.Input.IAsyncRelayCommand cmd = (CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)propiedad.GetValue(vm)!;

        // Act
        await cmd.ExecuteAsync(null);

        // Assert
        cliente.Ordenes.Should().ContainSingle().Which.Should().Be(orden);
    }

    [Fact]
    public async Task Emergencia_AlTerminar_MuestraQueSeHaEjecutado()
    {
        // Arrange
        ClienteFalso cliente = new();
        PanelSatelitesViewModel vm = Crear(null, cliente);
        TextosSeguimiento.Instancia.EstablecerIdioma("es");

        // Act
        await vm.EmergenciaSeguimientoCommand.ExecuteAsync(null);

        // Assert
        vm.SegMensaje.Should().Be(TextosSeguimiento.Instancia["Seg_EmergenciaHecha"]);
    }

    [Fact]
    public async Task Ordenes_SinClienteDelServicio_AvisanDeQueNoHayServicio()
    {
        // Arrange
        PanelSatelitesViewModel vm = Crear(null, null);

        // Act
        await vm.EmergenciaSeguimientoCommand.ExecuteAsync(null);

        // Assert
        vm.SegMensaje.Should().Be(TextosSeguimiento.Instancia["Seg_SinServicio"]);
    }

    // ---------------------------------------------------------------- textos

    [Fact]
    public void Textos_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Assert
        TextosSeguimiento.ClavesEn.Should().BeEquivalentTo(TextosSeguimiento.ClavesEs);
    }

    [Fact]
    public void Textos_CambianAlInglesYVuelvenAlEspanol()
    {
        // Arrange
        TextosSeguimiento t = TextosSeguimiento.Instancia;

        // Act
        t.EstablecerIdioma("en");
        string ingles = t["Seg_Emergencia"];
        t.EstablecerIdioma("fr");
        string otro = t["Seg_Emergencia"];
        t.EstablecerIdioma("es");

        // Assert
        ingles.Should().Be("EMERGENCY STOP");
        otro.Should().Be("PARADA DE EMERGENCIA");
    }

    [Fact]
    public void Textos_ConUnCodigoDeErrorDesconocido_UsanElTextoGenerico()
    {
        // Arrange
        TextosSeguimiento.Instancia.EstablecerIdioma("es");

        // Act
        string texto = TextosSeguimiento.Instancia.TextoDeError("lo_que_sea");

        // Assert
        texto.Should().Be(TextosSeguimiento.Instancia["Seg_Err_otro"]);
    }

    // ---------------------------------------------------------------- cliente HTTP

    private sealed class ManejadorFalso : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public ManejadorFalso(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public List<HttpRequestMessage> Peticiones { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Peticiones.Add(request);
            return Task.FromResult(_responder(request));
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode codigo, string json) => new(codigo) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Cliente_Emergencia_EnviaElPostConLaCabeceraDelPanelLocal()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => Json(HttpStatusCode.OK, "{\"exito\":true,\"codigo\":\"ok\"}"));
        ClienteSeguimientoServicio cliente = new(OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        ResultadoOrdenCliente r = await cliente.EnviarOrdenAsync("emergencia");

        // Assert
        r.Exito.Should().BeTrue();
        manejador.Peticiones.Should().ContainSingle();
        manejador.Peticiones[0].Method.Should().Be(HttpMethod.Post);
        manejador.Peticiones[0].RequestUri!.AbsolutePath.Should().Be("/api/seguimiento-satelites/emergencia");
        manejador.Peticiones[0].Headers.GetValues("X-Panel-Rig").Should().Contain("1");
    }

    [Fact]
    public async Task Cliente_ConOrdenNoPermitida_LanzaSinLlamarAlServicio()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => Json(HttpStatusCode.OK, "{}"));
        ClienteSeguimientoServicio cliente = new(OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        Func<Task> accion = () => cliente.EnviarOrdenAsync("ajustes");

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
        manejador.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task Cliente_ConElServicioRechazando_DevuelveElCodigoDeError()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => Json(HttpStatusCode.BadRequest, "{\"exito\":false,\"codigo\":\"sin_ubicacion\"}"));
        ClienteSeguimientoServicio cliente = new(OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        ResultadoOrdenCliente r = await cliente.IniciarAsync(25544, null, false, false);

        // Assert
        r.Exito.Should().BeFalse();
        r.Codigo.Should().Be("sin_ubicacion");
    }

    [Fact]
    public async Task Cliente_SinServicio_DevuelveNoDisponibleSinLanzar()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => throw new HttpRequestException("sin servicio (prueba)"));
        ClienteSeguimientoServicio cliente = new(OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        ResultadoOrdenCliente orden = await cliente.EnviarOrdenAsync("pausar");
        EstadoSeguimientoDto? estado = await cliente.ObtenerEstadoAsync();

        // Assert
        orden.Codigo.Should().Be("no_disponible");
        estado.Should().BeNull();
    }

    [Fact]
    public async Task Cliente_ObtenerPasos_SinUbicacionEnElServicio_LoIndica()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => Json(HttpStatusCode.OK, "{\"pases\":[],\"requiereUbicacion\":true}"));
        ClienteSeguimientoServicio cliente = new(OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        (IReadOnlyList<PasoServicioDto> pasos, bool requiere, string? error) = await cliente.ObtenerPasosAsync(25544, 24);

        // Assert
        pasos.Should().BeEmpty();
        requiere.Should().BeTrue();
        error.Should().BeNull();
    }

    [Fact]
    public async Task Cliente_ObtenerEstado_LeeElDtoDelServicio()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => Json(HttpStatusCode.OK, "{\"estado\":\"siguiendo\",\"azimut\":120.5,\"elevacion\":40.1,\"avisos\":[\"cenit\"],\"rotor\":\"correcto\"}"));
        ClienteSeguimientoServicio cliente = new(OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        EstadoSeguimientoDto? estado = await cliente.ObtenerEstadoAsync();

        // Assert
        estado.Should().NotBeNull();
        estado!.Estado.Should().Be("siguiendo");
        estado.Azimut.Should().Be(120.5);
        estado.Avisos.Should().Contain("cenit");
    }
}
