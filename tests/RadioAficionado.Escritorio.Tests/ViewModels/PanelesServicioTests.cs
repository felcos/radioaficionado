using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Escritorio.ServicioLocal;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Paneles de Escritorio que consumen la API local del Servicio (Herramientas, Emergencias, Servicios en linea, Correo y
/// Estacion compartida): estados vacio, carga y error, acciones con confirmacion, y paridad de textos es/en.
/// </summary>
[Collection("IdiomaEscritorio")]
public sealed partial class PanelesServicioTests
{
    private sealed class ApiFalsa : IClienteApiLocal
    {
        public Dictionary<string, ResultadoApi> Respuestas { get; } = new(StringComparer.Ordinal);

        public List<(HttpMethod Metodo, string Ruta, object? Cuerpo)> Llamadas { get; } = new();

        public Task<ResultadoApi> ObtenerAsync(string ruta, CancellationToken ct = default) => Resolver(HttpMethod.Get, ruta, null);

        public Task<ResultadoApi> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo = null, CancellationToken ct = default) => Resolver(metodo, ruta, cuerpo);

        private Task<ResultadoApi> Resolver(HttpMethod metodo, string ruta, object? cuerpo)
        {
            Llamadas.Add((metodo, ruta, cuerpo));
            if (Respuestas.TryGetValue(metodo.Method + " " + ruta, out ResultadoApi? exacta))
            {
                return Task.FromResult(exacta);
            }

            foreach (KeyValuePair<string, ResultadoApi> par in Respuestas)
            {
                if ((metodo.Method + " " + ruta).StartsWith(par.Key, StringComparison.Ordinal))
                {
                    return Task.FromResult(par.Value);
                }
            }

            return Task.FromResult(new ResultadoApi(false, 404, default));
        }
    }

    private static ResultadoApi Ok(string json) => new(true, 200, JsonDocument.Parse(json).RootElement.Clone());

    private static ResultadoApi Fallo(int estado, string json) => new(false, estado, JsonDocument.Parse(json).RootElement.Clone());

    // ------------------------------------------------------------------ Textos

    [Fact]
    public void TextosPaneles_EspanolEIngles_TienenLasMismasClaves()
    {
        // Act
        List<string> faltanEnIngles = TextosPaneles.ClavesEs.Where(k => TextosPaneles.De(k, "en") is null).ToList();
        List<string> faltanEnEspanol = TextosPaneles.ClavesEn.Where(k => TextosPaneles.De(k, "es") is null).ToList();

        // Assert
        faltanEnIngles.Should().BeEmpty();
        faltanEnEspanol.Should().BeEmpty();
    }

    [Fact]
    public void TextosPaneles_NoHayVaciosYLosMarcadoresCoinciden()
    {
        // Act
        List<string> vacios = TextosPaneles.ClavesEs.Where(k => string.IsNullOrWhiteSpace(TextosPaneles.De(k, "es")) || string.IsNullOrWhiteSpace(TextosPaneles.De(k, "en"))).ToList();
        List<string> marcadores = TextosPaneles.ClavesEs.Where(k => !ValidadorMarcadores.Coinciden(TextosPaneles.De(k, "es")!, TextosPaneles.De(k, "en")!)).ToList();

        // Assert
        vacios.Should().BeEmpty();
        marcadores.Should().BeEmpty();
    }

    [Fact]
    public void TextosPaneles_Ingles_NoDejaFrasesLargasEnEspanol()
    {
        // Act
        List<string> iguales = TextosPaneles.ClavesEs
            .Where(k => TextosPaneles.De(k, "es")!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 5 && TextosPaneles.De(k, "es") == TextosPaneles.De(k, "en"))
            .ToList();

        // Assert
        iguales.Should().BeEmpty();
    }

    [GeneratedRegex(@"Textos\[([A-Za-z0-9_]+)\]")]
    private static partial Regex ClaveEnVista();

    [Theory]
    [InlineData("PanelHerramientas")]
    [InlineData("PanelEmergencias")]
    [InlineData("PanelServiciosLinea")]
    [InlineData("PanelCorreo")]
    [InlineData("PanelEstacionCompartida")]
    [InlineData("VentanaPrincipal")]
    public void Vistas_UsanSoloClavesDeTextosQueExisten(string vista)
    {
        // Arrange
        string ruta = Path.Combine(RaizRepositorio(), "src", "RadioAficionado.Escritorio", "Vistas", vista + ".axaml");
        HashSet<string> propias = TextosPaneles.ClavesEs.ToHashSet();

        // Act
        List<string> sinTexto = ClaveEnVista().Matches(File.ReadAllText(ruta)).Select(m => m.Groups[1].Value).Distinct()
            .Where(k => (k.StartsWith("Her_", StringComparison.Ordinal) || k.StartsWith("Eme_", StringComparison.Ordinal) || k.StartsWith("Lin_", StringComparison.Ordinal)
                    || k.StartsWith("Cor_", StringComparison.Ordinal) || k.StartsWith("Est_", StringComparison.Ordinal) || k.StartsWith("Pan_", StringComparison.Ordinal)
                    || k.StartsWith("Nav_Herr", StringComparison.Ordinal) || k.StartsWith("Nav_Emerg", StringComparison.Ordinal) || k.StartsWith("Nav_Serv", StringComparison.Ordinal)
                    || k.StartsWith("Nav_Corr", StringComparison.Ordinal) || k.StartsWith("Nav_Est", StringComparison.Ordinal))
                && !propias.Contains(k))
            .ToList();

        // Assert
        sinTexto.Should().BeEmpty("una clave sin texto mostraria la clave tecnica");
    }

    [Fact]
    public void TextosPaneles_TodoTipoDeCalculoTieneNombre()
    {
        // Act
        List<string> sinNombre = DespachadorCalculos.Tipos.Where(t => TextosPaneles.De("Her_Calc_" + t, "es") is null || TextosPaneles.De("Her_Calc_" + t, "en") is null).ToList();

        // Assert
        sinNombre.Should().BeEmpty();
    }

    [Fact]
    public void TextosPaneles_TodoDatoDeEjemploTieneEtiqueta()
    {
        // Act
        List<string> sinEtiqueta = DespachadorCalculos.Ejemplos.Values.SelectMany(e => e.Keys).Distinct()
            .Where(c => TextosPaneles.De("Her_Campo_" + c, "es") is null || TextosPaneles.De("Her_Campo_" + c, "en") is null).ToList();

        // Assert
        sinEtiqueta.Should().BeEmpty();
    }

    [Fact]
    public void TextosPaneles_EstablecerIdioma_CambiaLosTextosYAvisaALosEnlaces()
    {
        // Arrange
        TextosPaneles textos = new();
        List<string?> avisos = new();
        ((System.ComponentModel.INotifyPropertyChanged)textos).PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        // Act
        textos.EstablecerIdioma("en");
        string ingles = textos["Her_Titulo"];
        textos.EstablecerIdioma("klingon");
        string respaldo = textos["Her_Titulo"];

        // Assert
        ingles.Should().Be("Tools");
        respaldo.Should().Be("Herramientas");
        avisos.Should().Contain("Item[]");
    }

    [Fact]
    public void TextoDeError_CodigoConocido_DevuelveTextoLocalizado()
    {
        // Arrange
        TextosPaneles textos = new();
        textos.EstablecerIdioma("es");

        // Act
        string conocido = textos.TextoDeError("Mem_Err_SinRadio");
        string desconocido = textos.TextoDeError("raro");

        // Assert
        conocido.Should().Be("No hay una radio conectada.");
        desconocido.Should().Contain("raro");
    }

    private static string RaizRepositorio()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    // ------------------------------------------------------------------ JsonLector y cliente

    [Fact]
    public void JsonLector_CampoAusenteODeOtroTipo_DaValorPorDefecto()
    {
        // Arrange
        JsonElement json = JsonDocument.Parse("{\"Nombre\":\"x\",\"n\":3,\"ok\":true}").RootElement;

        // Act / Assert
        JsonLector.Texto(json, "nombre").Should().Be("x");
        JsonLector.Entero(json, "N").Should().Be(3);
        JsonLector.Booleano(json, "ok").Should().BeTrue();
        JsonLector.Texto(json, "falta").Should().BeEmpty();
        JsonLector.Entero(json, "nombre").Should().Be(0);
        JsonLector.Lista(json, "falta").Should().BeEmpty();
    }

    [Fact]
    public void JsonLector_Aplanar_UneUnNivelYOmiteNulosYVacios()
    {
        // Arrange
        JsonElement json = JsonDocument.Parse("{\"a\":\"1\",\"b\":null,\"c\":{\"d\":\"2\",\"e\":\"\"},\"f\":[\"x\",\"y\"]}").RootElement;

        // Act
        IReadOnlyList<KeyValuePair<string, string>> pares = JsonLector.Aplanar(json);

        // Assert
        pares.Select(p => p.Key + "=" + p.Value).Should().Equal("a=1", "c.d=2", "f=x, y");
    }

    private sealed class ManejadorFalso(Func<HttpRequestMessage, HttpResponseMessage> respuesta) : HttpMessageHandler
    {
        public HttpRequestMessage? Ultima { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Ultima = request;
            return Task.FromResult(respuesta(request));
        }
    }

    [Fact]
    public async Task ClienteApiLocal_Orden_LlevaLaCabeceraDelPanelYLeeElCuerpo()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") });
        ClienteApiLocal cliente = new(RadioAficionado.Escritorio.Rig.OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        ResultadoApi r = await cliente.EnviarAsync(HttpMethod.Post, "/api/x", new { a = 1 });

        // Assert
        r.Exito.Should().BeTrue();
        JsonLector.Booleano(r.Datos, "ok").Should().BeTrue();
        manejador.Ultima!.Headers.Contains("X-Panel-Rig").Should().BeTrue();
    }

    [Fact]
    public async Task ClienteApiLocal_Lectura_NoLlevaLaCabeceraDelPanel()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("[]") });
        ClienteApiLocal cliente = new(RadioAficionado.Escritorio.Rig.OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        ResultadoApi r = await cliente.ObtenerAsync("/api/x");

        // Assert
        r.Exito.Should().BeTrue();
        manejador.Ultima!.Headers.Contains("X-Panel-Rig").Should().BeFalse();
    }

    [Fact]
    public async Task ClienteApiLocal_ServicioApagado_DevuelveNoDisponibleSinLanzar()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => throw new HttpRequestException("sin conexion"));
        ClienteApiLocal cliente = new(RadioAficionado.Escritorio.Rig.OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        ResultadoApi r = await cliente.ObtenerAsync("/api/x");

        // Assert
        r.SinServicio.Should().BeTrue();
        r.Exito.Should().BeFalse();
    }

    [Fact]
    public async Task ClienteApiLocal_ErrorConCodigo_ExponeElCodigoEstable()
    {
        // Arrange
        ManejadorFalso manejador = new(_ => new HttpResponseMessage(System.Net.HttpStatusCode.Conflict) { Content = new StringContent("{\"codigoMensaje\":\"Mem_Err_FueraDeLicencia\"}") });
        ClienteApiLocal cliente = new(RadioAficionado.Escritorio.Rig.OpcionesServicioLocal.Predeterminadas(), new HttpClient(manejador));

        // Act
        ResultadoApi r = await cliente.EnviarAsync(HttpMethod.Post, "/api/x");

        // Assert
        r.Estado.Should().Be(409);
        r.Codigo.Should().Be("Mem_Err_FueraDeLicencia");
    }

    // ------------------------------------------------------------------ Herramientas

    private const string MemoriasJson = "{\"memorias\":[{\"id\":\"11111111-1111-1111-1111-111111111111\",\"grupo\":\"VHF\",\"nombre\":\"Repetidor\",\"frecuenciaHz\":145600000,\"modo\":\"FM\",\"tipoTono\":\"Ninguno\",\"tonoTxHz10\":1318,\"fueraDeBandas\":false}],"
        + "\"grupos\":[{\"grupo\":\"VHF\",\"cantidad\":1}],\"hayRadio\":true,\"deshacer\":1}";

    [Fact]
    public void Herramientas_CambiarTipo_CargaLosDatosDelEjemplo()
    {
        // Arrange
        PanelHerramientasViewModel vm = new(new ApiFalsa());

        // Act
        vm.TipoSeleccionado = vm.Tipos.First(t => t.Id == "roe-potencias");

        // Assert
        vm.Entradas.Select(e => e.Clave).Should().Equal("potenciaDirecta", "potenciaReflejada");
        vm.Entradas.Select(e => e.Valor).Should().Equal("100", "4");
    }

    [Fact]
    public void Herramientas_Calcular_Dipolo_MuestraResultadosYFormulas()
    {
        // Arrange
        PanelHerramientasViewModel vm = new(new ApiFalsa());
        vm.TipoSeleccionado = vm.Tipos.First(t => t.Id == "dipolo");

        // Act
        vm.CalcularCommand.Execute(null);

        // Assert
        vm.HayResultados.Should().BeTrue();
        vm.Resultados.Should().NotBeEmpty();
        vm.Formulas.Should().NotBeEmpty();
        vm.MensajeCalculo.Should().BeEmpty();
    }

    [Fact]
    public void Herramientas_Calcular_DatoNoNumerico_MuestraErrorSinResultados()
    {
        // Arrange
        PanelHerramientasViewModel vm = new(new ApiFalsa());
        vm.TipoSeleccionado = vm.Tipos.First(t => t.Id == "dipolo");
        vm.Entradas.First(e => e.Clave == "frecuenciaMhz").Valor = "abc";

        // Act
        vm.CalcularCommand.Execute(null);

        // Assert
        vm.HayResultados.Should().BeFalse();
        vm.Resultados.Should().BeEmpty();
        vm.MensajeCalculo.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Herramientas_Cargar_ConMemorias_RellenaListaGruposYDeshacer()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias"] = Ok(MemoriasJson);
        PanelHerramientasViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.Memorias.Should().ContainSingle();
        vm.Memorias[0].Nombre.Should().Be("Repetidor");
        vm.Memorias[0].Tono.Should().Contain("131");
        vm.Grupos.Select(g => g.Valor).Should().Equal(string.Empty, "VHF");
        vm.PuedeDeshacer.Should().BeTrue();
        vm.MemoriasVacias.Should().BeFalse();
        vm.EstaCargado.Should().BeTrue();
    }

    [Fact]
    public async Task Herramientas_Cargar_SinMemorias_MuestraEstadoVacio()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias"] = Ok("{\"memorias\":[],\"grupos\":[],\"deshacer\":0}");
        PanelHerramientasViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.MemoriasVacias.Should().BeTrue();
        vm.MemoriasSinCoincidencias.Should().BeFalse();
        vm.HayError.Should().BeFalse();
    }

    [Fact]
    public async Task Herramientas_Cargar_ServicioApagado_MuestraErrorLocalizado()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias"] = ResultadoApi.NoDisponible;
        PanelHerramientasViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.HayError.Should().BeTrue();
        vm.TextoError.Should().Be(vm.Textos["Pan_SinServicio"]);
        vm.EstaCargando.Should().BeFalse();
    }

    [Fact]
    public async Task Herramientas_GuardarMemoria_FrecuenciaInvalida_NoLlamaAlServicio()
    {
        // Arrange
        ApiFalsa api = new();
        PanelHerramientasViewModel vm = new(api)
        {
            NuevaNombre = "Prueba",
            NuevaFrecuenciaMhz = "no es un numero"
        };

        // Act
        await vm.GuardarMemoriaCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Her_MemFrecuenciaInvalida"]);
    }

    [Fact]
    public async Task Herramientas_GuardarMemoria_AceptaComaDecimalYEnviaHertzEnteros()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/herramientas/memorias"] = Ok("{}");
        api.Respuestas["GET /api/herramientas/memorias"] = Ok("{\"memorias\":[],\"grupos\":[]}");
        PanelHerramientasViewModel vm = new(api)
        {
            NuevaNombre = "Simplex",
            NuevaFrecuenciaMhz = "145,500"
        };

        // Act
        await vm.GuardarMemoriaCommand.ExecuteAsync(null);

        // Assert
        (HttpMethod Metodo, string Ruta, object? Cuerpo) envio = api.Llamadas.First(l => l.Metodo == HttpMethod.Post);
        JsonSerializer.Serialize(envio.Cuerpo).Should().Contain("\"frecuenciaHz\":145500000");
        vm.NuevaNombre.Should().BeEmpty();
    }

    [Fact]
    public async Task Herramientas_AplicarMemoria_FueraDeLicencia_PideConfirmacionYLaSegundaVezConfirma()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias"] = Ok(MemoriasJson);
        api.Respuestas["POST /api/herramientas/memorias/11111111-1111-1111-1111-111111111111/aplicar?confirmar=false"] =
            Fallo(409, "{\"codigoMensaje\":\"Mem_Err_FueraDeLicencia\"}");
        api.Respuestas["POST /api/herramientas/memorias/11111111-1111-1111-1111-111111111111/aplicar?confirmar=true"] = Ok("{\"aplicada\":true}");
        PanelHerramientasViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);
        MemoriaVm memoria = vm.Memorias[0];

        // Act
        await vm.AplicarMemoriaCommand.ExecuteAsync(memoria);
        string primero = vm.MensajeEstado;
        await vm.AplicarMemoriaCommand.ExecuteAsync(memoria);

        // Assert
        primero.Should().Be(vm.Textos["Her_MemConfirmarAplicar"]);
        vm.MensajeEstado.Should().Be(vm.Textos["Her_MemAplicada"]);
        api.Llamadas.Count(l => l.Ruta.Contains("aplicar", StringComparison.Ordinal)).Should().Be(2);
    }

    [Fact]
    public async Task Herramientas_BorrarMemoria_LlamaADeleteYRecarga()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias"] = Ok(MemoriasJson);
        api.Respuestas["DELETE /api/herramientas/memorias/11111111-1111-1111-1111-111111111111"] = new ResultadoApi(true, 204, default);
        PanelHerramientasViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.BorrarMemoriaCommand.ExecuteAsync(vm.Memorias[0]);

        // Assert
        api.Llamadas.Should().Contain(l => l.Metodo == HttpMethod.Delete);
        vm.MensajeEstado.Should().Be(vm.Textos["Her_MemBorrada"]);
    }

    // ------------------------------------------------------------------ Emergencias

    private const string EstadoEmergenciasJson = "{\"listo\":true,\"modos\":{\"emergencia\":false,\"ejercicio\":true,\"avisoAceptado\":true},"
        + "\"canales\":[{\"id\":\"winlink\",\"tipo\":\"Winlink\",\"esReal\":true,\"disponible\":false,\"pausado\":true,\"causa\":\"fallos\",\"accion\":\"reanudar\"}],"
        + "\"cola\":{\"Pendiente\":2,\"Fallido\":1},\"retencion\":[{\"incidente\":\"INC-1\",\"dias\":40}],\"sesionAbierta\":{\"nombre\":\"Red\",\"canal\":\"145.500\"}}";

    private const string MensajesEmergenciasJson = "[{\"id\":\"22222222-2222-2222-2222-222222222222\",\"incidente\":\"INC-1\",\"numero\":1,\"formulario\":\"ICS-213\","
        + "\"estado\":\"Fallido\",\"direccion\":\"Saliente\",\"ejercicio\":true,\"leido\":false,\"actualizado\":\"2026-11-20T10:00:00Z\"}]";

    [Fact]
    public async Task Emergencias_Cargar_MuestraModosCanalesColaYMensajes()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/estado"] = Ok(EstadoEmergenciasJson);
        api.Respuestas["GET /api/emergencias/mensajes"] = Ok(MensajesEmergenciasJson);
        api.Respuestas["GET /api/emergencias/formularios"] = Ok("[{\"codigo\":\"ICS-213\",\"titulo\":\"Mensaje general\"}]");
        PanelEmergenciasViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.ModuloListo.Should().BeTrue();
        vm.ModoEjercicio.Should().BeTrue();
        vm.ModoEmergencia.Should().BeFalse();
        vm.Canales.Should().ContainSingle(c => c.Pausado);
        vm.Cola.Should().HaveCount(2);
        vm.Mensajes.Should().ContainSingle();
        vm.Mensajes[0].PuedeReintentarse.Should().BeTrue();
        vm.Mensajes[0].Incidente.Should().StartWith("INC-1 [");
        vm.AvisosRetencion.Should().ContainSingle();
        vm.Formularios.Should().ContainSingle().Which.Should().Contain("ICS-213");
        vm.HaySesion.Should().BeTrue();
    }

    [Fact]
    public async Task Emergencias_Cargar_ModuloNoListo_MuestraExplicacionYNoPideMensajes()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/estado"] = Ok("{\"listo\":false,\"error\":\"base de datos\",\"modos\":{}}");
        PanelEmergenciasViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.ModuloListo.Should().BeFalse();
        vm.TextoNoListo.Should().Contain("base de datos");
        api.Llamadas.Should().NotContain(l => l.Ruta.Contains("mensajes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Emergencias_Cargar_SinMensajes_MuestraEstadoVacio()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/estado"] = Ok("{\"listo\":true,\"modos\":{\"avisoAceptado\":true},\"canales\":[],\"cola\":{}}");
        api.Respuestas["GET /api/emergencias/mensajes"] = Ok("[]");
        api.Respuestas["GET /api/emergencias/formularios"] = Ok("[]");
        PanelEmergenciasViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.EstaVacio.Should().BeTrue();
        vm.HayFormularios.Should().BeFalse();
        vm.HaySesion.Should().BeFalse();
    }

    [Fact]
    public async Task Emergencias_Cargar_ServicioApagado_MuestraError()
    {
        // Arrange
        PanelEmergenciasViewModel vm = new(new ApiFalsa { Respuestas = { ["GET /api/emergencias/estado"] = ResultadoApi.NoDisponible } });

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.HayError.Should().BeTrue();
        vm.ModuloListo.Should().BeFalse();
    }

    [Fact]
    public async Task Emergencias_ActivarModoEmergencia_ExigePulsarDosVeces()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/emergencias/modo/emergencia"] = Ok("{\"emergencia\":true,\"avisoAceptado\":true}");
        PanelEmergenciasViewModel vm = new(api);

        // Act
        await vm.AlternarEmergenciaCommand.ExecuteAsync(null);
        int llamadasTrasPrimera = api.Llamadas.Count;
        await vm.AlternarEmergenciaCommand.ExecuteAsync(null);

        // Assert
        llamadasTrasPrimera.Should().Be(0);
        api.Llamadas.Should().ContainSingle();
        vm.ModoEmergencia.Should().BeTrue();
    }

    [Fact]
    public async Task Emergencias_DesactivarModoEmergencia_NoPideConfirmacion()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/emergencias/modo/emergencia"] = Ok("{\"emergencia\":false,\"avisoAceptado\":true}");
        PanelEmergenciasViewModel vm = new(api) { ModoEmergencia = true };

        // Act
        await vm.AlternarEmergenciaCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().ContainSingle();
        vm.ModoEmergencia.Should().BeFalse();
    }

    [Fact]
    public async Task Emergencias_ReintentarMensaje_LlamaALaRutaDelMensaje()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/estado"] = Ok(EstadoEmergenciasJson);
        api.Respuestas["GET /api/emergencias/mensajes"] = Ok(MensajesEmergenciasJson);
        api.Respuestas["GET /api/emergencias/formularios"] = Ok("[]");
        api.Respuestas["POST /api/emergencias/mensajes/22222222-2222-2222-2222-222222222222/reintentar"] = new ResultadoApi(true, 204, default);
        PanelEmergenciasViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.ReintentarCommand.ExecuteAsync(vm.Mensajes[0]);

        // Assert
        api.Llamadas.Should().Contain(l => l.Ruta.EndsWith("/reintentar", StringComparison.Ordinal));
        vm.MensajeEstado.Should().Be(vm.Textos["Pan_Hecho"]);
    }

    [Fact]
    public async Task Emergencias_ReanudarCanal_UsaElIdDelCanal()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/estado"] = Ok(EstadoEmergenciasJson);
        api.Respuestas["GET /api/emergencias/mensajes"] = Ok("[]");
        api.Respuestas["GET /api/emergencias/formularios"] = Ok("[]");
        api.Respuestas["POST /api/emergencias/canales/winlink/reanudar"] = new ResultadoApi(true, 204, default);
        PanelEmergenciasViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.ReanudarCanalCommand.ExecuteAsync(vm.Canales[0]);

        // Assert
        api.Llamadas.Should().Contain(l => l.Ruta == "/api/emergencias/canales/winlink/reanudar");
    }

    // ------------------------------------------------------------------ Servicios en linea

    [Fact]
    public async Task ServiciosLinea_Cargar_MuestraFuentesCalendarioYAvisos()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/servicios-linea/estado"] = Ok("{\"modoSinConexion\":true,\"fuentes\":["
            + "{\"nombre\":\"QRZ\",\"requiereCuenta\":true,\"tieneCredenciales\":false,\"activa\":true,\"pausada\":false,\"peticionesHoy\":3,\"topeDiario\":100},"
            + "{\"nombre\":\"POTA\",\"requiereCuenta\":false,\"activa\":true,\"pausada\":true,\"peticionesHoy\":0,\"topeDiario\":0}]}");
        api.Respuestas["GET /api/servicios-linea/calendario"] = Ok("{\"concursos\":[{\"nombre\":\"CQ WW\",\"inicioUtc\":\"2026-11-28T00:00:00Z\",\"finUtc\":\"2026-11-29T23:59:00Z\",\"bandas\":\"HF\",\"modos\":\"CW\"}]}");
        api.Respuestas["GET /api/servicios-linea/spots"] = Ok("{\"spots\":[{\"indicativo\":\"EA4XYZ\",\"frecuenciaHz\":14074000,\"modo\":\"FT8\",\"origenes\":[\"Pota\"],\"referencia\":\"ES-0001\",\"nombre\":\"Parque\",\"distanciaKm\":123.4}]}");
        PanelServiciosLineaViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.ModoSinConexion.Should().BeTrue();
        vm.Fuentes.Should().HaveCount(2);
        vm.Fuentes[0].Estado.Should().Be(vm.Textos["Lin_SinCuenta"]);
        vm.Fuentes[1].Estado.Should().Be(vm.Textos["Lin_Pausada"]);
        vm.Concursos.Should().ContainSingle().Which.Inicio.Should().Be("2026-11-28 00:00");
        vm.Spots.Should().ContainSingle().Which.Origen.Should().Be("Pota");
        vm.Spots[0].Distancia.Should().Contain("123");
        vm.CalendarioVacio.Should().BeFalse();
    }

    [Fact]
    public async Task ServiciosLinea_Cargar_SinDatos_MuestraEstadosVacios()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/servicios-linea/estado"] = Ok("{\"fuentes\":[]}");
        api.Respuestas["GET /api/servicios-linea/calendario"] = Ok("{\"concursos\":[]}");
        api.Respuestas["GET /api/servicios-linea/spots"] = Ok("{\"spots\":[]}");
        PanelServiciosLineaViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.FuentesVacias.Should().BeTrue();
        vm.CalendarioVacio.Should().BeTrue();
        vm.SpotsVacios.Should().BeTrue();
    }

    [Fact]
    public async Task ServiciosLinea_Cargar_ServicioApagado_MuestraError()
    {
        // Arrange
        PanelServiciosLineaViewModel vm = new(new ApiFalsa { Respuestas = { ["GET /api/servicios-linea/estado"] = ResultadoApi.NoDisponible } });

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.HayError.Should().BeTrue();
        vm.FuentesVacias.Should().BeFalse();
    }

    [Fact]
    public async Task ServiciosLinea_Consultar_SinIndicativo_NoLlamaAlServicio()
    {
        // Arrange
        ApiFalsa api = new();
        PanelServiciosLineaViewModel vm = new(api);

        // Act
        await vm.ConsultarCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeConsulta.Should().Be(vm.Textos["Lin_IndicativoVacio"]);
    }

    [Fact]
    public async Task ServiciosLinea_Consultar_Correcto_MuestraDatosYFuente()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/servicios-linea/indicativo/EA4XYZ"] = Ok("{\"estado\":\"Ok\",\"fuente\":\"HamQth\",\"deCache\":true,\"datos\":{\"nombre\":\"Ana\",\"pais\":\"Espana\",\"vacio\":\"\"}}");
        PanelServiciosLineaViewModel vm = new(api) { Indicativo = " ea4xyz " };

        // Act
        await vm.ConsultarCommand.ExecuteAsync(null);

        // Assert
        vm.DatosIndicativo.Select(d => d.Nombre).Should().Equal("nombre", "pais");
        vm.MensajeConsulta.Should().Contain("HamQth").And.Contain(vm.Textos["Lin_DeCache"]);
        vm.HayDatosIndicativo.Should().BeTrue();
    }

    [Fact]
    public async Task ServiciosLinea_Consultar_NoEncontrado_MuestraSinDatos()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/servicios-linea/indicativo/"] = Fallo(404, "{\"estado\":\"NoEncontrado\",\"datos\":null}");
        PanelServiciosLineaViewModel vm = new(api) { Indicativo = "EA4XYZ" };

        // Act
        await vm.ConsultarCommand.ExecuteAsync(null);

        // Assert
        vm.MensajeConsulta.Should().Be(vm.Textos["Lin_SinDatos"]);
        vm.DatosIndicativo.Should().BeEmpty();
    }

    // ------------------------------------------------------------------ Correo

    private const string EstadoCorreoJson = "{\"indicativo\":\"EA4XYZ\",\"transporte\":\"Packet\",\"demostracion\":false,\"sesionEnCurso\":false,"
        + "\"carpetas\":{\"Entrada\":{\"total\":2,\"noLeidos\":1},\"Salida\":{\"total\":3,\"noLeidos\":0}},\"pasarela\":{\"estado\":\"Verificada\"},"
        + "\"transportes\":{\"packet\":{\"disponible\":true},\"ardop\":{\"disponible\":false,\"causa\":\"sin modem\"}},\"avisoLegalAceptado\":true}";

    private const string BandejaJson = "[{\"id\":\"33333333-3333-3333-3333-333333333333\",\"estado\":\"Recibido\",\"origen\":\"EA1AAA\",\"destinos\":\"EA4XYZ\",\"asunto\":\"Hola\",\"leido\":false,\"tamano\":2048,\"fecha\":\"2026-11-20T10:00:00Z\",\"tieneAdjuntos\":true}]";

    [Fact]
    public async Task Correo_Cargar_MuestraEstadoCarpetasYBandeja()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/estado"] = Ok(EstadoCorreoJson);
        api.Respuestas["GET /api/correo/mensajes"] = Ok(BandejaJson);
        PanelCorreoViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.ModuloListo.Should().BeTrue();
        vm.Indicativo.Should().Be("EA4XYZ");
        vm.Carpetas.Should().HaveCount(6);
        vm.CarpetaSeleccionada!.Id.Should().Be("Entrada");
        vm.Carpetas.First(c => c.Id == "Entrada").Texto.Should().Contain("●1");
        vm.TextoArdop.Should().Contain("sin modem");
        vm.TextoCola.Should().Contain("3");
        vm.Mensajes.Should().ContainSingle();
        vm.Mensajes[0].Asunto.Should().Contain("Hola");
        vm.Mensajes[0].Tamano.Should().Contain("KB");
        vm.CarpetaVacia.Should().BeFalse();
    }

    [Fact]
    public async Task Correo_Cargar_CarpetaVacia_MuestraEstadoVacio()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/estado"] = Ok(EstadoCorreoJson);
        api.Respuestas["GET /api/correo/mensajes"] = Ok("[]");
        PanelCorreoViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.CarpetaVacia.Should().BeTrue();
    }

    [Fact]
    public async Task Correo_Cargar_BuzonNoDisponible_MuestraError()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/estado"] = Fallo(503, "{\"codigoMensaje\":\"modulo_no_disponible\"}");
        PanelCorreoViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.ModuloListo.Should().BeFalse();
        vm.HayError.Should().BeTrue();
        vm.TextoError.Should().Be(vm.Textos["Err_modulo_no_disponible"]);
    }

    [Fact]
    public async Task Correo_IniciarSesion_SinAvisoLegal_NoTransmite()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/estado"] = Ok(EstadoCorreoJson.Replace("\"avisoLegalAceptado\":true", "\"avisoLegalAceptado\":false", StringComparison.Ordinal));
        api.Respuestas["GET /api/correo/mensajes"] = Ok("[]");
        PanelCorreoViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.IniciarSesionCommand.ExecuteAsync(null);

        // Assert
        vm.FaltaAvisoLegal.Should().BeTrue();
        vm.MensajeEstado.Should().Be(vm.Textos["Cor_AvisoLegal"]);
        api.Llamadas.Should().NotContain(l => l.Ruta.Contains("sesion/iniciar", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Correo_IniciarSesion_ExigePulsarDosVecesFueraDeDemostracion()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/estado"] = Ok(EstadoCorreoJson);
        api.Respuestas["GET /api/correo/mensajes"] = Ok("[]");
        api.Respuestas["POST /api/correo/sesion/iniciar"] = Ok("{}");
        PanelCorreoViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.IniciarSesionCommand.ExecuteAsync(null);
        bool enviadoTrasPrimera = api.Llamadas.Any(l => l.Ruta.Contains("sesion/iniciar", StringComparison.Ordinal));
        await vm.IniciarSesionCommand.ExecuteAsync(null);

        // Assert
        enviadoTrasPrimera.Should().BeFalse();
        api.Llamadas.Should().ContainSingle(l => l.Ruta.Contains("sesion/iniciar", StringComparison.Ordinal));
        vm.SesionEnCurso.Should().BeTrue();
    }

    [Fact]
    public async Task Correo_CambiarCarpeta_PapeleraCambiaLasAcciones()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/estado"] = Ok(EstadoCorreoJson);
        api.Respuestas["GET /api/correo/mensajes"] = Ok("[]");
        PanelCorreoViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        vm.CarpetaSeleccionada = vm.Carpetas.First(c => c.Id == "Papelera");

        // Assert
        vm.EnPapelera.Should().BeTrue();
    }

    [Fact]
    public async Task Correo_BorrarMensaje_LlamaALaRutaYRecarga()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/estado"] = Ok(EstadoCorreoJson);
        api.Respuestas["GET /api/correo/mensajes"] = Ok(BandejaJson);
        api.Respuestas["POST /api/correo/mensajes/33333333-3333-3333-3333-333333333333/borrar"] = new ResultadoApi(true, 204, default);
        PanelCorreoViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.BorrarCommand.ExecuteAsync(vm.Mensajes[0]);

        // Assert
        api.Llamadas.Should().Contain(l => l.Ruta.EndsWith("/borrar", StringComparison.Ordinal));
        vm.MensajeEstado.Should().Be(vm.Textos["Cor_Hecho"]);
    }

    // ------------------------------------------------------------------ Estacion compartida

    private const string EstadoEstacionJson = "{\"habilitada\":true,\"estricto\":true,\"corte\":false,\"corteLocal\":false,\"firmaInvalida\":false,\"propietarioPresente\":true,"
        + "\"pendientes\":[{\"usuarioId\":\"u2\",\"indicativo\":\"EA1BBB\",\"rol\":\"Operador\",\"permisos\":[\"rx\",\"tx\"]}],\"bloqueados\":[\"u9\"],"
        + "\"miembros\":[{\"usuarioId\":\"u1\",\"indicativo\":\"EA4XYZ\",\"rol\":\"Operador\",\"estado\":\"Aprobado\",\"conectado\":true}],"
        + "\"turno\":{\"titular\":\"EA4XYZ\",\"cola\":[\"EA1BBB\"],\"suspendido\":false}}";

    [Fact]
    public async Task Estacion_Cargar_MuestraMiembrosPendientesTurnoEInvitaciones()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/estacion-compartida/presencia"] = Ok("{\"ok\":true}");
        api.Respuestas["GET /api/estacion-compartida/estado"] = Ok(EstadoEstacionJson);
        api.Respuestas["GET /api/sdr/compartir"] = Ok("{\"invitaciones\":[{\"id\":\"i1\",\"etiqueta\":\"Club\",\"caduca\":\"2026-12-01T10:00:00Z\"}],\"sesiones\":[]}");
        PanelEstacionCompartidaViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.Habilitada.Should().BeTrue();
        vm.Miembros.Should().ContainSingle().Which.Conexion.Should().Be(vm.Textos["Est_Conectado"]);
        vm.Pendientes.Should().ContainSingle().Which.Permisos.Should().Be("rx, tx");
        vm.Bloqueados.Should().Equal("u9");
        vm.Titular.Should().Be("EA4XYZ");
        vm.ColaTurno.Should().Equal("EA1BBB");
        vm.Invitaciones.Should().ContainSingle().Which.Etiqueta.Should().Be("Club");
        vm.EstaVacio.Should().BeFalse();
        api.Llamadas.First().Ruta.Should().EndWith("/presencia");
    }

    [Fact]
    public async Task Estacion_Cargar_NoHabilitada_MuestraEstadoVacio()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/estacion-compartida/estado"] = Ok("{\"habilitada\":false,\"miembros\":[],\"pendientes\":[],\"bloqueados\":[],\"turno\":{}}");
        PanelEstacionCompartidaViewModel vm = new(api);

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.EstaVacio.Should().BeTrue();
        vm.TextoTitular.Should().Be(vm.Textos["Est_NadieTiene"]);
    }

    [Fact]
    public async Task Estacion_Cargar_ServicioApagado_MuestraError()
    {
        // Arrange
        PanelEstacionCompartidaViewModel vm = new(new ApiFalsa { Respuestas = { ["GET /api/estacion-compartida/estado"] = ResultadoApi.NoDisponible } });

        // Act
        await vm.CargarAsync(CancellationToken.None);

        // Assert
        vm.HayError.Should().BeTrue();
        vm.EstaVacio.Should().BeFalse();
    }

    [Fact]
    public async Task Estacion_Aprobar_LlamaALaRutaDeLaPersonaYRecarga()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/estacion-compartida/estado"] = Ok(EstadoEstacionJson);
        api.Respuestas["POST /api/estacion-compartida/aprobar/u2"] = Ok("{\"ok\":true}");
        api.Respuestas["POST /api/estacion-compartida/presencia"] = Ok("{}");
        PanelEstacionCompartidaViewModel vm = new(api);
        await vm.CargarAsync(CancellationToken.None);

        // Act
        await vm.AprobarCommand.ExecuteAsync(vm.Pendientes[0]);

        // Assert
        api.Llamadas.Should().Contain(l => l.Ruta == "/api/estacion-compartida/aprobar/u2");
        vm.MensajeEstado.Should().Be(vm.Textos["Est_Hecho"]);
    }

    [Fact]
    public async Task Estacion_ActivarCorte_ExigePulsarDosVeces()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/estacion-compartida/corte"] = Ok("{\"corte\":true}");
        api.Respuestas["GET /api/estacion-compartida/estado"] = Ok(EstadoEstacionJson);
        api.Respuestas["POST /api/estacion-compartida/presencia"] = Ok("{}");
        PanelEstacionCompartidaViewModel vm = new(api);

        // Act
        await vm.AlternarCorteCommand.ExecuteAsync(null);
        bool enviadoTrasPrimera = api.Llamadas.Any(l => l.Ruta.EndsWith("/corte", StringComparison.Ordinal));
        await vm.AlternarCorteCommand.ExecuteAsync(null);

        // Assert
        enviadoTrasPrimera.Should().BeFalse();
        api.Llamadas.Should().ContainSingle(l => l.Ruta.EndsWith("/corte", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Estacion_CrearInvitacion_MinutosInvalidos_NoLlamaAlServicio()
    {
        // Arrange
        ApiFalsa api = new();
        PanelEstacionCompartidaViewModel vm = new(api) { InvitacionMinutos = "cero" };

        // Act
        await vm.CrearInvitacionCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Est_InvMinutosInvalido"]);
    }

    [Fact]
    public async Task Estacion_CrearInvitacion_MuestraElTokenUnaVez()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/sdr/compartir/invitaciones"] = Ok("{\"id\":\"i2\",\"token\":\"TOKEN-123\",\"caduca\":\"2026-12-01T10:00:00Z\"}");
        api.Respuestas["GET /api/sdr/compartir"] = Ok("{\"invitaciones\":[],\"sesiones\":[]}");
        PanelEstacionCompartidaViewModel vm = new(api) { InvitacionEtiqueta = "Club", InvitacionMinutos = "30" };

        // Act
        await vm.CrearInvitacionCommand.ExecuteAsync(null);

        // Assert
        vm.MensajeInvitacion.Should().Contain("TOKEN-123");
    }

    // ------------------------------------------------------------------ Contenedor

    [Fact]
    public void PanelesServicio_ConstruyeLosCincoPanelesYNoAceptaNulos()
    {
        // Arrange
        ApiFalsa api = new();

        // Act
        PanelesServicioViewModel paneles = new(new PanelHerramientasViewModel(api), new PanelEmergenciasViewModel(api), new PanelServiciosLineaViewModel(api),
            new PanelCorreoViewModel(api), new PanelEstacionCompartidaViewModel(api), new PanelSdrServicioViewModel(api), new PanelEmergenciasFormulariosViewModel(api),
            new PanelEmergenciasRedViewModel(api), new PanelCorreoRedactarViewModel(api), new PanelMemoriasViewModel(api));
        Action nulo = () => _ = new PanelesServicioViewModel(null!, paneles.Emergencias, paneles.ServiciosLinea, paneles.Correo, paneles.Estacion, paneles.Sdr,
            paneles.FormulariosEmergencia, paneles.RedEmergencia, paneles.RedactarCorreo, paneles.Memorias);

        // Assert
        paneles.Herramientas.Should().NotBeNull();
        paneles.Textos["Nav_Estacion"].Should().NotBeNullOrWhiteSpace();
        nulo.Should().Throw<ArgumentNullException>();
    }
}
