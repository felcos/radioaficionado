using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Escritorio.ServicioLocal;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Pendientes tecnicos de Escritorio: tiempo maximo en "Enviando" de emergencias, errores del SDR traducidos por codigo estable y
/// refresco automatico (periodico y por eventos del hub) de los paneles del Servicio.
/// </summary>
[Collection("IdiomaEscritorio")]
public sealed class RefrescoYConfiguracionPanelesTests
{
    private const string EstadoJson = "{\"listo\":true,\"modos\":{\"avisoAceptado\":true},\"canales\":[],\"cola\":{}}";

    private sealed class ApiFalsa : IClienteApiLocal
    {
        public Dictionary<string, ResultadoApi> Respuestas { get; } = new(StringComparer.Ordinal);

        public List<(HttpMethod Metodo, string Ruta, string Cuerpo)> Llamadas { get; } = [];

        public Action<string>? AlLlamar { get; set; }

        public int Cuenta(string ruta) => Llamadas.Count(l => l.Ruta == ruta);

        public Task<ResultadoApi> ObtenerAsync(string ruta, CancellationToken ct = default) => Resolver(HttpMethod.Get, ruta, null);

        public Task<ResultadoApi> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo = null, CancellationToken ct = default) => Resolver(metodo, ruta, cuerpo);

        private Task<ResultadoApi> Resolver(HttpMethod metodo, string ruta, object? cuerpo)
        {
            lock (Llamadas)
            {
                Llamadas.Add((metodo, ruta, cuerpo is null ? string.Empty : JsonSerializer.Serialize(cuerpo)));
            }

            AlLlamar?.Invoke(metodo.Method + " " + ruta);
            return Task.FromResult(Respuestas.TryGetValue(metodo.Method + " " + ruta, out ResultadoApi? r) ? r : new ResultadoApi(true, 200, JsonDocument.Parse("[]").RootElement.Clone()));
        }
    }

    private sealed class EscuchaFalsa : IEscuchaEventosHub
    {
        public bool Conectada { get; private set; }

        public bool FallarAlIniciar { get; set; }

        public int Intentos { get; private set; }

        public event Action<string>? EventoRecibido;

        public Task IniciarAsync(CancellationToken ct = default)
        {
            Intentos++;
            if (FallarAlIniciar)
            {
                throw new HttpRequestException("Servicio apagado");
            }

            Conectada = true;
            return Task.CompletedTask;
        }

        public Task DetenerAsync(CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public void Emitir(string evento) => EventoRecibido?.Invoke(evento);
    }

    private sealed class FabricaFalsa(EscuchaFalsa escucha) : IFabricaEscuchasHub
    {
        public string? Hub { get; private set; }

        public IReadOnlyList<string>? Eventos { get; private set; }

        public IEscuchaEventosHub Crear(string nombreHub, IReadOnlyList<string> eventos)
        {
            Hub = nombreHub;
            Eventos = eventos;
            return escucha;
        }
    }

    private static ResultadoApi Ok(string json) => new(true, 200, JsonDocument.Parse(json).RootElement.Clone());

    private static async Task<bool> EsperarAsync(Func<bool> condicion, int milisegundos = 3000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (condicion())
            {
                return true;
            }

            await Task.Delay(5);
        }

        return condicion();
    }

    private static PanelEmergenciasViewModel CrearEmergencias(ApiFalsa api, IFabricaEscuchasHub? fabrica = null, int intervaloSegundos = 5)
    {
        api.Respuestas["GET /api/emergencias/estado"] = Ok(EstadoJson);
        api.Respuestas["GET /api/emergencias/mensajes"] = Ok("[]");
        api.Respuestas["GET /api/emergencias/formularios"] = Ok("[]");
        PanelEmergenciasViewModel vm = new(api, fabrica)
        {
            Refresco = new OpcionesRefrescoPaneles(null),
            Despachar = static a => a(),
            Esperar = static async (_, ct) => await Task.Delay(1, ct),
        };
        vm.Refresco.Establecer(intervaloSegundos);
        return vm;
    }

    // ------------------------------------------------------------------ 2) tiempo maximo en Enviando

    [Fact]
    public async Task Emergencias_Cargar_LeeElTiempoMaximoEnviandoDeLaConfiguracion()
    {
        // Arrange
        ApiFalsa api = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api);
        api.Respuestas["GET /api/emergencias/configuracion"] = Ok("{\"cifrarContenido\":true,\"tiempoMaximoEnviandoSegundos\":900}");
        vm.Refresco.Establecer(0);

        // Act
        await vm.CargarAsync(CancellationToken.None);
        vm.DetenerRefresco();

        // Assert
        vm.HayConfiguracion.Should().BeTrue();
        vm.TiempoMaximoEnviando.Should().Be(900);
    }

    [Fact]
    public async Task Emergencias_Guardar_EnviaElValorYConservaElRestoDeLaConfiguracion()
    {
        // Arrange
        ApiFalsa api = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api);
        api.Respuestas["GET /api/emergencias/configuracion"] = Ok("{\"cifrarContenido\":true,\"retencionDias\":90,\"tiempoMaximoEnviandoSegundos\":1800}");
        api.Respuestas["PUT /api/emergencias/configuracion"] = Ok("{\"configuracion\":{\"cifrarContenido\":true,\"retencionDias\":90,\"tiempoMaximoEnviandoSegundos\":120},\"avisos\":[]}");
        vm.Refresco.Establecer(0);
        await vm.CargarAsync(CancellationToken.None);
        vm.TiempoMaximoEnviando = 120;

        // Act
        await vm.GuardarConfiguracionAsync(CancellationToken.None);
        vm.DetenerRefresco();

        // Assert
        using JsonDocument cuerpo = JsonDocument.Parse(api.Llamadas.Last(l => l.Metodo == HttpMethod.Put).Cuerpo);
        cuerpo.RootElement.GetProperty("tiempoMaximoEnviandoSegundos").GetInt32().Should().Be(120);
        cuerpo.RootElement.GetProperty("cifrarContenido").GetBoolean().Should().BeTrue();
        cuerpo.RootElement.GetProperty("retencionDias").GetInt32().Should().Be(90);
        vm.MensajeEstado.Should().Be(vm.Textos["Eme_ConfigGuardada"]);
        vm.TiempoMaximoEnviando.Should().Be(120);
    }

    [Theory]
    [InlineData(5, 60)]
    [InlineData(999_999, 86_400)]
    [InlineData(1800, 1800)]
    public async Task Emergencias_Guardar_LimitaElValorAlRangoDelServicio(int escrito, int esperado)
    {
        // Arrange
        ApiFalsa api = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api);
        api.Respuestas["GET /api/emergencias/configuracion"] = Ok("{\"tiempoMaximoEnviandoSegundos\":1800}");
        vm.Refresco.Establecer(0);
        await vm.CargarAsync(CancellationToken.None);
        vm.TiempoMaximoEnviando = escrito;

        // Act
        await vm.GuardarConfiguracionAsync(CancellationToken.None);
        vm.DetenerRefresco();

        // Assert
        using JsonDocument cuerpo = JsonDocument.Parse(api.Llamadas.Last(l => l.Metodo == HttpMethod.Put).Cuerpo);
        cuerpo.RootElement.GetProperty("tiempoMaximoEnviandoSegundos").GetInt32().Should().Be(esperado);
    }

    [Fact]
    public async Task Emergencias_SinConfiguracionDisponible_NoOfreceAjustesNiGuarda()
    {
        // Arrange
        ApiFalsa api = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api);
        api.Respuestas["GET /api/emergencias/configuracion"] = new ResultadoApi(false, 403, default);
        vm.Refresco.Establecer(0);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.GuardarConfiguracionAsync(CancellationToken.None);
        vm.DetenerRefresco();

        // Assert
        vm.HayConfiguracion.Should().BeFalse();
        api.Llamadas.Should().NotContain(l => l.Metodo == HttpMethod.Put);
    }

    [Fact]
    public void TextosEmergenciasConfiguracion_ExistenEnEspanolEIngles()
    {
        // Arrange
        string[] claves = ["Eme_Config_Titulo", "Eme_Config_EnviandoMax", "Eme_Config_EnviandoMaxAyuda", "Eme_Config_Guardar", "Eme_ConfigGuardada"];

        // Act / Assert
        foreach (string clave in claves)
        {
            TextosPaneles.De(clave, "es").Should().NotBeNullOrWhiteSpace(clave);
            TextosPaneles.De(clave, "en").Should().NotBeNullOrWhiteSpace(clave);
            TextosPaneles.De(clave, "en").Should().NotBe(TextosPaneles.De(clave, "es"));
        }
    }

    // ------------------------------------------------------------------ 3) SDR: codigoMensaje estable

    private static readonly string[] _codigosSdr =
    [
        "sdr_sin_fuente", "sdr_frecuencia_fija", "sdr_frecuencia_fuera_rango", "sdr_ganancia_fuera_rango", "sdr_ppm_fuera_rango", "sdr_no_encontrado",
        "sdr_ya_grabando", "sdr_ya_grabando_audio", "sdr_segundos_maximo", "sdr_circular_inactivo", "sdr_fuente_no_archivo", "sdr_accion_invalida",
        "sdr_minutos_fuera_rango", "sdr_hpsdr_sin_host", "sdr_hpsdr_tasa", "sdr_ejecutable_no_permitido", "sdr_argumentos_invalidos", "sdr_ruta_inexistente",
        "sdr_tipo_fuente_invalido", "sdr_host_invalido", "sdr_puerto_invalido", "sdr_modo_decodificador", "sdr_decodificador_ocupado", "sdr_rango_paso_invalido",
        "sdr_texto_invalido", "sdr_memoria_invalida", "sdr_perfil_invalido", "sdr_peticion_invalida", "sdr_conflicto", "sdr_error",
    ];

    [Fact]
    public void TextosSdr_CadaCodigoDelServicioTieneTextoEnEspanolEIngles()
    {
        // Act
        List<string> sinTexto = _codigosSdr.Where(c => string.IsNullOrWhiteSpace(TextosPaneles.De("Err_" + c, "es")) || string.IsNullOrWhiteSpace(TextosPaneles.De("Err_" + c, "en"))).ToList();

        // Assert
        sinTexto.Should().BeEmpty();
    }

    [Theory]
    [InlineData("es", "No hay fuente de señal: conecta un receptor o abre una grabación.")]
    [InlineData("en", "No signal source: connect a receiver or open a recording.")]
    public async Task Sdr_ErrorConCodigoMensaje_SeMuestraTraducidoNoElTextoLibreDelServicio(string idioma, string esperado)
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["DELETE /api/sdr/fuente"] = new ResultadoApi(false, 503, JsonDocument.Parse("{\"mensaje\":\"No hay fuente de senal.\",\"codigoMensaje\":\"sdr_sin_fuente\"}").RootElement.Clone());
        PanelSdrServicioViewModel vm = new(api);
        TextosPaneles.Instancia.EstablecerIdioma(idioma);

        try
        {
            // Act
            await vm.DesconectarCommand.ExecuteAsync(null);

            // Assert
            vm.MensajeEstado.Should().Be(esperado);
            vm.MensajeEstado.Should().NotContain("No hay fuente de senal.");
        }
        finally
        {
            TextosPaneles.Instancia.EstablecerIdioma("es");
        }
    }

    // ------------------------------------------------------------------ 5) refresco automatico

    [Fact]
    public async Task Refresco_AntesDeAbrirElPanel_NoHaceNada()
    {
        // Arrange
        ApiFalsa api = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api);

        // Act
        bool refrescado = await vm.RefrescarSiProcedeAsync();

        // Assert
        refrescado.Should().BeFalse();
        api.Llamadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Refresco_Manual_RecargaSinMostrarElIndicadorDeCarga()
    {
        // Arrange
        ApiFalsa api = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api);
        vm.Refresco.Establecer(0);
        await vm.CargarAsync(CancellationToken.None);
        vm.DetenerRefresco();
        bool cargandoVisto = false;
        api.AlLlamar = ruta =>
        {
            if (ruta == "GET /api/emergencias/estado")
            {
                cargandoVisto |= vm.EstaCargando;
            }
        };

        // Act
        bool refrescado = await vm.RefrescarSiProcedeAsync();

        // Assert
        refrescado.Should().BeTrue();
        cargandoVisto.Should().BeFalse("el refresco automatico no parpadea con el indicador de carga");
        api.Cuenta("/api/emergencias/estado").Should().Be(2);
    }

    [Fact]
    public async Task Refresco_Periodico_RecargaCadaIntervaloYSePuedeDetener()
    {
        // Arrange
        ApiFalsa api = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api, intervaloSegundos: 5);

        // Act
        await vm.CargarAsync(CancellationToken.None);
        bool recargo = await EsperarAsync(() => api.Cuenta("/api/emergencias/estado") >= 3);
        vm.DetenerRefresco();
        int alParar = api.Cuenta("/api/emergencias/estado");
        await Task.Delay(100);

        // Assert
        vm.RefrescoEnMarcha.Should().BeFalse();
        recargo.Should().BeTrue();
        api.Cuenta("/api/emergencias/estado").Should().BeLessThanOrEqualTo(alParar + 1);
    }

    [Fact]
    public async Task Refresco_ConIntervaloCero_NoRecargaPeroLaEscuchaDelHubSigueActiva()
    {
        // Arrange
        ApiFalsa api = new();
        EscuchaFalsa escucha = new();
        PanelEmergenciasViewModel vm = CrearEmergencias(api, new FabricaFalsa(escucha), intervaloSegundos: 0);

        // Act
        await vm.CargarAsync(CancellationToken.None);
        await Task.Delay(120);
        int sinEventos = api.Cuenta("/api/emergencias/estado");
        escucha.Emitir("Aviso");
        bool porEvento = await EsperarAsync(() => api.Cuenta("/api/emergencias/estado") > sinEventos);
        vm.DetenerRefresco();

        // Assert
        sinEventos.Should().Be(1);
        porEvento.Should().BeTrue();
    }

    [Fact]
    public async Task Refresco_EventoDelHub_RefrescaAlMomentoYUsaElHubEmergencias()
    {
        // Arrange
        ApiFalsa api = new();
        EscuchaFalsa escucha = new();
        FabricaFalsa fabrica = new(escucha);
        PanelEmergenciasViewModel vm = CrearEmergencias(api, fabrica, intervaloSegundos: 3600);

        // Act
        await vm.CargarAsync(CancellationToken.None);
        bool conectada = await EsperarAsync(() => escucha.Conectada);
        escucha.Emitir("Aviso");
        bool refrescado = await EsperarAsync(() => api.Cuenta("/api/emergencias/estado") >= 2);
        vm.DetenerRefresco();

        // Assert
        fabrica.Hub.Should().Be("emergencias");
        fabrica.Eventos.Should().Contain("Aviso");
        conectada.Should().BeTrue();
        refrescado.Should().BeTrue();
    }

    [Fact]
    public async Task Refresco_ConElServicioApagadoAlConectarElHub_NoFallaYElPeriodicoSigue()
    {
        // Arrange
        ApiFalsa api = new();
        EscuchaFalsa escucha = new() { FallarAlIniciar = true };
        PanelEmergenciasViewModel vm = CrearEmergencias(api, new FabricaFalsa(escucha), intervaloSegundos: 5);

        // Act
        await vm.CargarAsync(CancellationToken.None);
        bool recargo = await EsperarAsync(() => api.Cuenta("/api/emergencias/estado") >= 2);
        vm.DetenerRefresco();

        // Assert
        recargo.Should().BeTrue();
        escucha.Intentos.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Refresco_PanelSinAccionDeRefresco_NoArrancaElBucle()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/formularios"] = Ok("[]");
        PanelEmergenciasFormulariosViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.RefrescoEnMarcha.Should().BeFalse("los formularios en edicion se perderian con una recarga");
        (await vm.RefrescarSiProcedeAsync()).Should().BeFalse();
    }

    // ------------------------------------------------------------------ opciones de refresco

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 5)]
    [InlineData(30, 30)]
    [InlineData(99_999, 3600)]
    public void Opciones_Normalizar_DesactivaConCeroYLimitaElRango(int pedido, int esperado)
    {
        // Arrange / Act
        int valido = OpcionesRefrescoPaneles.Normalizar(pedido);

        // Assert
        valido.Should().Be(esperado);
    }

    [Fact]
    public void Opciones_PorDefecto_Son30SegundosYActivo()
    {
        // Arrange / Act
        OpcionesRefrescoPaneles opciones = new(null);

        // Assert
        opciones.IntervaloSegundos.Should().Be(30);
        opciones.Activo.Should().BeTrue();
        opciones.Intervalo.Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Opciones_Establecer_PersisteAvisaYSeRecuperaEnOtraInstancia()
    {
        // Arrange
        string ruta = Path.Combine(Path.GetTempPath(), "ra-refresco-" + Guid.NewGuid().ToString("N")[..8], "refresco-paneles.json");
        OpcionesRefrescoPaneles opciones = new(ruta);
        List<string> cambios = [];
        opciones.PropertyChanged += (_, e) => cambios.Add(e.PropertyName ?? string.Empty);

        try
        {
            // Act
            opciones.Establecer(45);
            OpcionesRefrescoPaneles otra = new(ruta);

            // Assert
            cambios.Should().Contain("IntervaloSegundos");
            otra.IntervaloSegundos.Should().Be(45);
        }
        finally
        {
            string? carpeta = Path.GetDirectoryName(ruta);
            if (carpeta is not null && Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, recursive: true);
            }
        }
    }

    [Fact]
    public void Opciones_FicheroCorrupto_UsaElValorPorDefecto()
    {
        // Arrange
        string carpeta = Path.Combine(Path.GetTempPath(), "ra-refresco-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(carpeta);
        string ruta = Path.Combine(carpeta, "refresco-paneles.json");
        File.WriteAllText(ruta, "{ esto no es json");

        try
        {
            // Act
            OpcionesRefrescoPaneles opciones = new(ruta);

            // Assert
            opciones.IntervaloSegundos.Should().Be(30);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact]
    public void Opciones_ConCero_DesactivaElRefresco()
    {
        // Arrange
        OpcionesRefrescoPaneles opciones = new(null);

        // Act
        opciones.Establecer(0);

        // Assert
        opciones.Activo.Should().BeFalse();
    }

    // ------------------------------------------------------------------ escucha de hubs

    [Fact]
    public void Fabrica_UrlDe_ConstruyeLaDireccionDelHubSobreElMismoServidor()
    {
        // Arrange
        FabricaEscuchasHubSignalR fabrica = new("http://localhost:5200/hubs/rig");

        // Act
        string url = fabrica.UrlDe("emergencias");

        // Assert
        url.Should().Be("http://localhost:5200/hubs/emergencias");
    }

    [Fact]
    public void Fabrica_SinUrl_Lanza()
    {
        // Arrange / Act
        Action accion = () => _ = new FabricaEscuchasHubSignalR(" ");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Fabrica_Crear_DevuelveUnaEscuchaSinConectar()
    {
        // Arrange
        FabricaEscuchasHubSignalR fabrica = new("http://localhost:5200/hubs/rig");

        // Act
        IEscuchaEventosHub escucha = fabrica.Crear("correo", ["MensajesNuevos"]);

        // Assert
        escucha.Conectada.Should().BeFalse();
    }
}
