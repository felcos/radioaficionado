using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Escritorio.ServicioLocal;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Paneles ampliados de Escritorio que consumen la API local del Servicio: SDR del Servicio, formularios y red de emergencia,
/// redaccion de correo y memorias. Estados vacio, carga y error, validaciones, acciones con doble pulsacion y paridad es/en.
/// </summary>
[Collection("IdiomaEscritorio")]
public sealed partial class PanelesServicioAmpliadosTests
{
    private sealed class ApiFalsa : IClienteApiLocal
    {
        public Dictionary<string, ResultadoApi> Respuestas { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, ResultadoTexto> Textos { get; } = new(StringComparer.Ordinal);

        public List<(HttpMethod Metodo, string Ruta, string Cuerpo)> Llamadas { get; } = new();

        public Task<ResultadoApi> ObtenerAsync(string ruta, CancellationToken ct = default) => Resolver(HttpMethod.Get, ruta, null);

        public Task<ResultadoApi> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo = null, CancellationToken ct = default) => Resolver(metodo, ruta, cuerpo);

        public Task<ResultadoTexto> ObtenerTextoAsync(string ruta, CancellationToken ct = default)
        {
            Llamadas.Add((HttpMethod.Get, ruta, string.Empty));
            foreach (KeyValuePair<string, ResultadoTexto> par in Textos)
            {
                if (ruta.StartsWith(par.Key, StringComparison.Ordinal))
                {
                    return Task.FromResult(par.Value);
                }
            }

            return Task.FromResult(ResultadoTexto.NoDisponible);
        }

        public bool Llamo(HttpMethod metodo, string fragmento) => Llamadas.Any(l => l.Metodo == metodo && l.Ruta.Contains(fragmento, StringComparison.Ordinal));

        public string CuerpoDe(HttpMethod metodo, string fragmento) =>
            Llamadas.Last(l => l.Metodo == metodo && l.Ruta.Contains(fragmento, StringComparison.Ordinal)).Cuerpo;

        private Task<ResultadoApi> Resolver(HttpMethod metodo, string ruta, object? cuerpo)
        {
            Llamadas.Add((metodo, ruta, cuerpo is null ? string.Empty : JsonSerializer.Serialize(cuerpo)));
            string clave = metodo.Method + " " + ruta;
            if (Respuestas.TryGetValue(clave, out ResultadoApi? exacta))
            {
                return Task.FromResult(exacta);
            }

            string? mejor = Respuestas.Keys.Where(k => clave.StartsWith(k, StringComparison.Ordinal)).OrderByDescending(k => k.Length).FirstOrDefault();
            return Task.FromResult(mejor is null ? new ResultadoApi(false, 404, default) : Respuestas[mejor]);
        }
    }

    private sealed class FicherosFalsos : IAccesoFicheros
    {
        public Dictionary<string, string> Contenidos { get; } = new(StringComparer.Ordinal);

        public List<string> Escritos { get; } = new();

        public Task<string> LeerTextoAsync(string ruta, CancellationToken ct = default) =>
            Contenidos.TryGetValue(ruta, out string? t) ? Task.FromResult(t) : throw new FileNotFoundException(ruta);

        public Task EscribirTextoAsync(string ruta, string texto, bool sobrescribir, CancellationToken ct = default)
        {
            Contenidos[ruta] = texto;
            Escritos.Add(ruta);
            return Task.CompletedTask;
        }

        public bool Existe(string ruta) => Contenidos.ContainsKey(ruta);
    }

    private static ResultadoApi Ok(string json) => new(true, 200, JsonDocument.Parse(json).RootElement.Clone());

    private static ResultadoApi SinCuerpo() => new(true, 204, default);

    private static ResultadoApi Fallo(int estado, string json) => new(false, estado, JsonDocument.Parse(json).RootElement.Clone());

    private static string RaizRepositorio()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RadioAficionado.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    // ------------------------------------------------------------------ Textos y vistas

    [GeneratedRegex(@"Textos\[([A-Za-z0-9_]+)\]")]
    private static partial Regex ClaveEnVista();

    [GeneratedRegex("\"((?:Sds|Efo|Ere|Crd|Mem)_[A-Za-z_]+)\"")]
    private static partial Regex ClaveEnCodigo();

    [Theory]
    [InlineData("PanelSdrServicio")]
    [InlineData("PanelEmergenciasFormularios")]
    [InlineData("PanelEmergenciasRed")]
    [InlineData("PanelCorreoRedactar")]
    [InlineData("PanelMemorias")]
    public void Vistas_UsanSoloClavesDeTextosQueExisten(string vista)
    {
        // Arrange
        string ruta = Path.Combine(RaizRepositorio(), "src", "RadioAficionado.Escritorio", "Vistas", vista + ".axaml");
        HashSet<string> propias = TextosPaneles.ClavesEs.ToHashSet();

        // Act
        List<string> sinTexto = ClaveEnVista().Matches(File.ReadAllText(ruta)).Select(m => m.Groups[1].Value).Distinct().Where(k => !propias.Contains(k)).ToList();

        // Assert
        sinTexto.Should().BeEmpty("una clave sin texto mostraria la clave tecnica");
    }

    [Theory]
    [InlineData("PanelSdrServicioViewModel")]
    [InlineData("PanelEmergenciasFormulariosViewModel")]
    [InlineData("PanelEmergenciasRedViewModel")]
    [InlineData("PanelCorreoRedactarViewModel")]
    [InlineData("PanelMemoriasViewModel")]
    public void ViewModels_UsanSoloClavesDeTextosQueExisten(string viewModel)
    {
        // Arrange
        string ruta = Path.Combine(RaizRepositorio(), "src", "RadioAficionado.Escritorio", "ViewModels", viewModel + ".cs");
        HashSet<string> propias = TextosPaneles.ClavesEs.ToHashSet();

        // Act
        List<string> sinTexto = ClaveEnCodigo().Matches(File.ReadAllText(ruta)).Select(m => m.Groups[1].Value).Distinct()
            .Where(k => k.EndsWith('_') ? !propias.Any(p => p.StartsWith(k, StringComparison.Ordinal)) : !propias.Contains(k))
            .ToList();

        // Assert
        sinTexto.Should().BeEmpty();
    }

    [Fact]
    public void Textos_NuevosPrefijos_TienenEspanolEInglesDistintoEnFrasesLargas()
    {
        // Act
        List<string> iguales = TextosPaneles.ClavesEs
            .Where(k => k.StartsWith("Sds_", StringComparison.Ordinal) || k.StartsWith("Efo_", StringComparison.Ordinal) || k.StartsWith("Ere_", StringComparison.Ordinal)
                || k.StartsWith("Crd_", StringComparison.Ordinal) || k.StartsWith("Mem_", StringComparison.Ordinal))
            .Where(k => TextosPaneles.De(k, "es")!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4 && TextosPaneles.De(k, "es") == TextosPaneles.De(k, "en"))
            .ToList();

        // Assert
        iguales.Should().BeEmpty();
    }

    [Fact]
    public void Textos_Navegacion_TieneLasCincoPestanasNuevas()
    {
        // Arrange
        string[] claves = { "Nav_Sdr", "Nav_EmeFormularios", "Nav_EmeRed", "Nav_CorreoRedactar", "Nav_Memorias" };

        // Act
        List<string> faltan = claves.Where(k => TextosPaneles.De(k, "es") is null || TextosPaneles.De(k, "en") is null).ToList();

        // Assert
        faltan.Should().BeEmpty();
    }

    // ------------------------------------------------------------------ Ayudas

    [Fact]
    public void ConfirmacionDoble_SegundaPulsacionConLaMismaClave_Confirma()
    {
        // Arrange
        ConfirmacionDoble c = new();

        // Act
        bool primera = c.Confirmada("a");
        bool segunda = c.Confirmada("a");

        // Assert
        (primera, segunda).Should().Be((false, true));
    }

    [Fact]
    public void ConfirmacionDoble_OtraClaveReiniciaLaEspera()
    {
        // Arrange
        ConfirmacionDoble c = new();
        c.Confirmada("a");

        // Act
        bool otra = c.Confirmada("b");

        // Assert
        otra.Should().BeFalse();
    }

    [Theory]
    [InlineData("145,500", true, 145.5)]
    [InlineData("145.500", true, 145.5)]
    [InlineData("abc", false, 0)]
    [InlineData("", false, 0)]
    public void EntradaNumerica_AdmiteComaOPunto(string texto, bool esperado, double valor)
    {
        // Act
        bool ok = EntradaNumerica.TryDecimal(texto, out double v);

        // Assert
        (ok, v).Should().Be((esperado, valor));
    }

    // ------------------------------------------------------------------ SDR del Servicio

    private const string EstadoSdrConectado = """
        {"conectado":true,"fuente":"rtl_tcp 127.0.0.1","tipo":"RtlTcp","estado":"Activa","motivo":null,"frecuenciaCentralHz":145000000,"tasaHz":2048000,
         "canales":[{"id":1,"configuracion":{"nombre":"Rx","frecuenciaHz":145500000,"modo":2},"nivelDbfs":-42.4,"silenciadorAbierto":true}],
         "motor":{"muestrasProcesadas":10,"muestrasPerdidas":3,"carga":0.25,"canales":1,"limiteCanales":8,"espectroReducido":false},
         "grabando":false,"rutaGrabacion":null,"circularSegundos":0,"invitados":0,"estacionDisponible":true,"reproduccion":null}
        """;

    private static PanelSdrServicioViewModel CrearSdr(ApiFalsa api) => new(api);

    [Fact]
    public async Task Sdr_Cargar_SinServicio_MuestraElError()
    {
        // Arrange
        ApiFalsa api = new() { Respuestas = { ["GET /api/sdr/estado"] = ResultadoApi.NoDisponible } };
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.HayError.Should().BeTrue();
        vm.TextoError.Should().Be(vm.Textos["Pan_SinServicio"]);
    }

    [Fact]
    public async Task Sdr_Cargar_SinFuente_MuestraEstadosVacios()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/sdr/estado"] = Ok("""{"conectado":false,"estado":"Desconectada","frecuenciaCentralHz":0,"tasaHz":0,"canales":[]}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.SinFuente.Should().BeTrue();
        vm.SinReceptores.Should().BeTrue();
        vm.TextoEstado.Should().StartWith("○");
    }

    [Fact]
    public async Task Sdr_Cargar_ConFuente_RellenaEstadoYReceptores()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/sdr/estado"] = Ok(EstadoSdrConectado);
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.Conectado.Should().BeTrue();
        vm.Receptores.Should().ContainSingle();
        vm.TextoMotor.Should().Contain("25").And.Contain("1/8");
    }

    [Fact]
    public async Task Sdr_Cargar_ElModoNumericoSeMuestraComoTexto()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/sdr/estado"] = Ok(EstadoSdrConectado);
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.Receptores[0].Descripcion.Should().Contain(vm.Textos["Sds_Modo_FmAncha"]);
    }

    [Fact]
    public async Task Sdr_Cargar_LeeInvitacionesYAvisoLegal()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/sdr/estado"] = Ok(EstadoSdrConectado);
        api.Respuestas["GET /api/sdr/compartir"] = Ok("""{"invitaciones":[{"id":"abc","etiqueta":"Club","creada":"2026-11-26T10:00:00Z","caduca":"2026-11-26T11:00:00Z"}],"sesiones":[{"id":"12345678-0000","bajaTasaDatos":true}],"avisoLegal":"Aviso X","disponible":true}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.Invitaciones.Should().ContainSingle(i => i.Etiqueta == "Club");
        vm.Sesiones.Should().ContainSingle(s => s.Texto.StartsWith("12345678", StringComparison.Ordinal));
        vm.AvisoLegal.Should().Be("Aviso X");
    }

    [Fact]
    public async Task Sdr_Conectar_Sintetica_EnviaElTipoCero()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/sdr/fuente"] = Ok(EstadoSdrConectado);
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.ConectarCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/api/sdr/fuente").Should().Contain("\"tipo\":0").And.Contain("\"frecuenciaHz\":145000000");
        vm.Conectado.Should().BeTrue();
    }

    [Fact]
    public async Task Sdr_Conectar_FrecuenciaInvalida_NoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = new();
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.FrecuenciaMhz = "no";

        // Act
        await vm.ConectarCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Sds_FrecuenciaInvalida"]);
    }

    [Fact]
    public async Task Sdr_Conectar_ProcesoExterno_PideDobleAPulsacion()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/sdr/fuente"] = Ok(EstadoSdrConectado);
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.TipoElegido = vm.TiposFuente.First(t => t.Valor == "ProcesoExterno");

        // Act
        await vm.ConectarCommand.ExecuteAsync(null);
        bool llamoTrasPrimera = api.Llamo(HttpMethod.Post, "/api/sdr/fuente");
        await vm.ConectarCommand.ExecuteAsync(null);

        // Assert
        llamoTrasPrimera.Should().BeFalse();
        api.Llamo(HttpMethod.Post, "/api/sdr/fuente").Should().BeTrue();
    }

    [Fact]
    public void Sdr_ElegirRtlTcp_PoneElPuertoPorDefecto()
    {
        // Arrange
        PanelSdrServicioViewModel vm = CrearSdr(new ApiFalsa());

        // Act
        vm.TipoElegido = vm.TiposFuente.First(t => t.Valor == "RtlTcp");

        // Assert
        vm.Puerto.Should().Be("1234");
        vm.UsaRed.Should().BeTrue();
    }

    [Fact]
    public async Task Sdr_Conectar_PuertoInvalido_Avisa()
    {
        // Arrange
        ApiFalsa api = new();
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.TipoElegido = vm.TiposFuente.First(t => t.Valor == "Tci");
        vm.Puerto = "99999";

        // Act
        await vm.ConectarCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Sds_PuertoInvalido"]);
    }

    [Fact]
    public async Task Sdr_Desconectar_EnviaDelete()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["DELETE /api/sdr/fuente"] = Ok("""{"conectado":false,"estado":"Desconectada","canales":[]}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.DesconectarCommand.ExecuteAsync(null);

        // Assert
        vm.Conectado.Should().BeFalse();
        vm.MensajeEstado.Should().Be(vm.Textos["Sds_Desconectada"]);
    }

    [Fact]
    public async Task Sdr_AnadirReceptor_EnviaElModoElegido()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/sdr/canales"] = Ok("""{"id":2}""");
        api.Respuestas["GET /api/sdr/estado"] = Ok(EstadoSdrConectado);
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.FrecuenciaNuevoReceptorMhz = "100,5";
        vm.ModoNuevoReceptor = vm.Modos.First(m => m.Valor == "FmAncha");

        // Act
        await vm.AnadirReceptorCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/api/sdr/canales").Should().Contain("\"modo\":2").And.Contain("\"frecuenciaHz\":100500000");
        vm.Receptores.Should().ContainSingle();
    }

    [Fact]
    public async Task Sdr_EliminarReceptor_LlamaALaRutaDelCanal()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["DELETE /api/sdr/canales/1"] = Ok("""{"conectado":true,"estado":"Activa","canales":[]}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.EliminarReceptorCommand.ExecuteAsync(new ReceptorSdrServicioVm { Id = 1 });

        // Assert
        api.Llamo(HttpMethod.Delete, "/api/sdr/canales/1").Should().BeTrue();
        vm.SinReceptores.Should().BeTrue();
    }

    [Fact]
    public async Task Sdr_IniciarGrabacion_ConWav_EnviaFormatoUno()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/sdr/grabacion"] = Ok("""{"ruta":"C:\\grab\\a.wav"}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.FormatoElegido = vm.Formatos.First(f => f.Valor == "Wav");

        // Act
        await vm.IniciarGrabacionCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/api/sdr/grabacion").Should().Contain("\"formato\":1");
    }

    [Fact]
    public async Task Sdr_Estimar_MuestraEspacioYHoras()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/sdr/grabacion/estimacion"] = Ok("""{"bytesPorHora":7516192768,"bytesLibres":107374182400,"alcanzaUnaHora":true,"horasDisponibles":14.3}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.EstimarGrabacionCommand.ExecuteAsync(null);

        // Assert
        vm.TextoEstimacion.Should().Contain("7").And.Contain("100");
    }

    [Fact]
    public async Task Sdr_Circular_SegundosInvalidos_NoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = new();
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.SegundosCircular = "-3";

        // Act
        await vm.ConfigurarCircularCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Sds_SegundosInvalidos"]);
    }

    [Fact]
    public async Task Sdr_CrearInvitacion_ConAmpliacion_MuestraElAvisoYPideConfirmar()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/sdr/compartir/invitaciones"] = Ok("""{"id":"x","token":"TOK123","caduca":"2026-11-26T12:00:00Z"}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.AvisoLegal = "Aviso legal del Servicio.";
        vm.InvitacionAmplia = true;

        // Act
        await vm.CrearInvitacionCommand.ExecuteAsync(null);
        bool llamoTrasPrimera = api.Llamo(HttpMethod.Post, "/compartir/invitaciones");
        string avisoPrimera = vm.MensajeEstado;
        await vm.CrearInvitacionCommand.ExecuteAsync(null);

        // Assert
        llamoTrasPrimera.Should().BeFalse();
        avisoPrimera.Should().Contain("Aviso legal del Servicio.");
        api.CuerpoDe(HttpMethod.Post, "/compartir/invitaciones").Should().Contain("\"ampliacionConfirmada\":true");
    }

    [Fact]
    public async Task Sdr_CrearInvitacion_SinAmpliar_MuestraElTokenUnaVez()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/sdr/compartir/invitaciones"] = Ok("""{"id":"x","token":"TOK123","caduca":"2026-11-26T12:00:00Z"}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.CrearInvitacionCommand.ExecuteAsync(null);

        // Assert
        vm.TextoToken.Should().Contain("TOK123");
        vm.HayToken.Should().BeTrue();
    }

    [Fact]
    public async Task Sdr_CrearInvitacion_OyentesFueraDeRango_Avisa()
    {
        // Arrange
        ApiFalsa api = new();
        PanelSdrServicioViewModel vm = CrearSdr(api);
        vm.InvitacionOyentes = "50";

        // Act
        await vm.CrearInvitacionCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Sds_OyentesInvalidos"]);
    }

    [Fact]
    public async Task Sdr_Revocar_LlamaYRecargaLaComparticion()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["DELETE /api/sdr/compartir/invitaciones/abc"] = Ok("""{"cerradas":2}""");
        api.Respuestas["GET /api/sdr/compartir"] = Ok("""{"invitaciones":[],"sesiones":[],"disponible":true}""");
        PanelSdrServicioViewModel vm = CrearSdr(api);

        // Act
        await vm.RevocarInvitacionCommand.ExecuteAsync(new InvitacionSdrVm { Id = "abc" });

        // Assert
        vm.MensajeEstado.Should().Contain("2");
        vm.SinInvitaciones.Should().BeTrue();
    }

    // ------------------------------------------------------------------ Formularios de emergencia

    private const string EstadoEmergenciasListo = """{"listo":true,"modos":{"emergencia":false,"ejercicio":true,"avisoAceptado":true},"canales":[],"cola":{}}""";

    private const string DefinicionIcs = """
        {"codigo":"ICS-213","version":1,"titulo":{"es":"Mensaje general","en":"General message"},"descripcion":{"es":"Mensaje corto","en":"Short message"},
         "campos":[
           {"id":"para","tipo":"texto","etiqueta":{"es":"Para","en":"To"},"obligatorio":true,"longitudMaxima":20},
           {"id":"asunto","tipo":"seleccion","etiqueta":{"es":"Asunto","en":"Subject"},"opciones":[{"valor":"a","etiqueta":{"es":"Alfa","en":"Alpha"}},{"valor":"b","etiqueta":{"es":"Bravo","en":"Bravo"}}]},
           {"id":"personas","tipo":"numero","etiqueta":{"es":"Personas","en":"People"},"minimo":0,"maximo":100},
           {"id":"urgente","tipo":"casilla","etiqueta":{"es":"Urgente","en":"Urgent"}},
           {"id":"texto","tipo":"textoLargo","etiqueta":{"es":"Texto","en":"Text"}}]}
        """;

    private static ApiFalsa ApiConFormulario(bool ejercicio = true, bool aviso = true)
    {
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/estado"] = Ok(EstadoEmergenciasListo.Replace("\"ejercicio\":true", "\"ejercicio\":" + (ejercicio ? "true" : "false"), StringComparison.Ordinal)
            .Replace("\"avisoAceptado\":true", "\"avisoAceptado\":" + (aviso ? "true" : "false"), StringComparison.Ordinal));
        api.Respuestas["GET /api/emergencias/formularios?"] = Ok("""[{"codigo":"ICS-213","titulo":"Mensaje general","campos":5}]""");
        api.Respuestas["GET /api/emergencias/formularios/ICS-213"] = Ok(DefinicionIcs);
        api.Respuestas["POST /api/emergencias/mensajes/"] = Ok("""{"id":"11111111-1111-1111-1111-111111111111","estado":"Pendiente"}""");
        api.Respuestas["POST /api/emergencias/mensajes"] = Ok("""{"id":"11111111-1111-1111-1111-111111111111","numero":7,"estado":"Borrador"}""");
        api.Respuestas["POST /api/emergencias/cola/procesar"] = Ok("""{"enviados":1,"entregados":1,"fallos":0,"canalesPausados":0}""");
        return api;
    }

    private static async Task<PanelEmergenciasFormulariosViewModel> FormularioCargadoAsync(ApiFalsa api)
    {
        PanelEmergenciasFormulariosViewModel vm = new(api);
        await vm.CargarCommand.ExecuteAsync(null);
        await vm.CargarDefinicionAsync("ICS-213", CancellationToken.None);
        return vm;
    }

    [Fact]
    public async Task Formularios_Cargar_ListaLosFormularios()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario();
        PanelEmergenciasFormulariosViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.Formularios.Should().ContainSingle(f => f.Codigo == "ICS-213");
        vm.ModoEjercicio.Should().BeTrue();
        vm.SinFormularios.Should().BeFalse();
    }

    [Fact]
    public async Task Formularios_Cargar_ModuloNoListo_MuestraElMotivo()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/estado"] = Ok("""{"listo":false,"error":"sin base","modos":{}}""");
        PanelEmergenciasFormulariosViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.ModuloListo.Should().BeFalse();
        vm.TextoNoListo.Should().Contain("sin base");
    }

    [Fact]
    public async Task Formularios_Cargar_SinServicio_MuestraElError()
    {
        // Arrange
        ApiFalsa api = new() { Respuestas = { ["GET /api/emergencias/estado"] = ResultadoApi.NoDisponible } };
        PanelEmergenciasFormulariosViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.HayError.Should().BeTrue();
    }

    [Fact]
    public async Task Formularios_Definicion_CreaCadaCampoConSuTipo()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario();

        // Act
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);

        // Assert
        vm.Campos.Should().HaveCount(5);
        vm.Campos.Single(c => c.Id == "asunto").EsSeleccion.Should().BeTrue();
        vm.Campos.Single(c => c.Id == "urgente").EsCasilla.Should().BeTrue();
        vm.Campos.Single(c => c.Id == "texto").EsTextoLargo.Should().BeTrue();
        vm.Campos.Single(c => c.Id == "para").Etiqueta.Should().EndWith("*");
    }

    [Fact]
    public async Task Formularios_Enviar_SinObligatorios_NoLlamaALaApiDeEnvio()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario();
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        vm.FormularioElegido = vm.Formularios[0];
        int antes = api.Llamadas.Count(l => l.Metodo == HttpMethod.Post);

        // Act
        await vm.EnviarCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Count(l => l.Metodo == HttpMethod.Post).Should().Be(antes);
        vm.MensajeEstado.Should().Contain(vm.Campos.Single(c => c.Id == "para").Etiqueta.TrimEnd('*', ' '));
    }

    [Fact]
    public async Task Formularios_Enviar_EnEjercicio_GuardaMarcaListoYProcesaLaCola()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario(ejercicio: true);
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        vm.FormularioElegido = vm.Formularios[0];
        vm.Campos.Single(c => c.Id == "para").Valor = "EA4XYZ";

        // Act
        await vm.EnviarCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/api/emergencias/mensajes/11111111-1111-1111-1111-111111111111/listo").Should().BeTrue();
        api.Llamo(HttpMethod.Post, "/api/emergencias/cola/procesar").Should().BeTrue();
        vm.MensajeEstado.Should().Be(vm.Textos["Efo_EnviadoEjercicio"]);
        vm.Campos.Single(c => c.Id == "para").Valor.Should().BeEmpty();
    }

    [Fact]
    public async Task Formularios_Enviar_Real_PideDobleAPulsacion()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario(ejercicio: false);
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        vm.FormularioElegido = vm.Formularios[0];
        vm.Campos.Single(c => c.Id == "para").Valor = "EA4XYZ";

        // Act
        await vm.EnviarCommand.ExecuteAsync(null);
        bool procesoTrasPrimera = api.Llamo(HttpMethod.Post, "/api/emergencias/cola/procesar");
        string avisoPrimera = vm.MensajeEstado;
        await vm.EnviarCommand.ExecuteAsync(null);

        // Assert
        procesoTrasPrimera.Should().BeFalse();
        avisoPrimera.Should().Be(vm.Textos["Efo_ConfirmarEnvioReal"]);
        api.Llamo(HttpMethod.Post, "/api/emergencias/cola/procesar").Should().BeTrue();
        vm.MensajeEstado.Should().Be(vm.Textos["Efo_Enviado"]);
    }

    [Fact]
    public async Task Formularios_Enviar_SinAvisoAceptado_NoEnvia()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario(aviso: false);
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        vm.FormularioElegido = vm.Formularios[0];
        vm.Campos.Single(c => c.Id == "para").Valor = "EA4XYZ";

        // Act
        await vm.EnviarCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/cola/procesar").Should().BeFalse();
        vm.MensajeEstado.Should().Be(vm.Textos["Eme_AvisoPendiente"]);
    }

    [Fact]
    public async Task Formularios_GuardarBorrador_NoLoMarcaListo()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario();
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        vm.FormularioElegido = vm.Formularios[0];
        vm.Campos.Single(c => c.Id == "para").Valor = "EA4XYZ";

        // Act
        await vm.GuardarBorradorCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/listo").Should().BeFalse();
        vm.BorradorId.Should().NotBeNull();
        vm.MensajeEstado.Should().Be(vm.Textos["Efo_BorradorOk"]);
    }

    [Fact]
    public async Task Formularios_NumeroFueraDeRango_NoEnvia()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario();
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        vm.FormularioElegido = vm.Formularios[0];
        vm.Campos.Single(c => c.Id == "para").Valor = "EA4XYZ";
        vm.Campos.Single(c => c.Id == "personas").Valor = "500";

        // Act
        await vm.EnviarCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/cola/procesar").Should().BeFalse();
        vm.MensajeEstado.Should().Contain(vm.Campos.Single(c => c.Id == "personas").Etiqueta);
    }

    [Fact]
    public async Task Formularios_Casilla_SinTocar_SeEnviaComoFalse()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario();
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        vm.FormularioElegido = vm.Formularios[0];
        vm.Campos.Single(c => c.Id == "para").Valor = "EA4XYZ";

        // Act
        await vm.GuardarBorradorCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/api/emergencias/mensajes").Should().Contain("\"urgente\":\"false\"");
    }

    [Fact]
    public async Task Formularios_Seleccion_ElValorEsLaOpcionElegida()
    {
        // Arrange
        ApiFalsa api = ApiConFormulario();
        PanelEmergenciasFormulariosViewModel vm = await FormularioCargadoAsync(api);
        CampoFormularioVm campo = vm.Campos.Single(c => c.Id == "asunto");

        // Act
        campo.OpcionElegida = campo.Opciones[1];

        // Assert
        campo.Valor.Should().Be("b");
    }

    // ------------------------------------------------------------------ Red de emergencia

    private const string IdSesion = "22222222-2222-2222-2222-222222222222";

    private static ApiFalsa ApiConRed()
    {
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/sesiones"] = Ok($$"""[{"id":"{{IdSesion}}","nombre":"Red del club","canal":"145.500","modo":"FM","fin":null,"ejercicio":false}]""");
        api.Respuestas[$"GET /api/emergencias/sesiones/{IdSesion}/checkins"] = Ok("""[{"indicativo":"EA4ABC","nombre":"Ana","lugar":"Madrid","estado":"Ok","traeTrafico":true,"hora":"2026-11-26T10:00:00Z","notas":"n"}]""");
        api.Respuestas[$"GET /api/emergencias/sesiones/{IdSesion}"] = Ok("""{"sesion":{},"estadisticas":{"estaciones":1,"conTrafico":1,"mensajesSalientes":0,"mensajesEntrantes":2,"duracionSegundos":600}}""");
        return api;
    }

    [Fact]
    public async Task Red_Cargar_ElijeLaSesionAbiertaYMuestraSusCheckIns()
    {
        // Arrange
        ApiFalsa api = ApiConRed();
        PanelEmergenciasRedViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.SesionElegida.Should().NotBeNull();
        vm.SesionAbiertaElegida.Should().BeTrue();
        vm.CheckIns.Should().ContainSingle(c => c.Indicativo == "EA4ABC" && c.Trafico.Length > 0);
        vm.TextoEstadisticas.Should().Contain("10");
    }

    [Fact]
    public async Task Red_Cargar_SinSesiones_MuestraElEstadoVacio()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/sesiones"] = Ok("[]");
        PanelEmergenciasRedViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.SinSesiones.Should().BeTrue();
        vm.SesionAbiertaElegida.Should().BeFalse();
    }

    [Fact]
    public async Task Red_Cargar_ModuloNoDisponible_MarcaElError()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/emergencias/sesiones"] = Fallo(503, """{"codigoMensaje":"modulo_no_disponible"}""");
        PanelEmergenciasRedViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.ModuloListo.Should().BeFalse();
        vm.HayError.Should().BeTrue();
    }

    [Fact]
    public async Task Red_RegistrarCheckIn_IndicativoInvalido_NoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = ApiConRed();
        PanelEmergenciasRedViewModel vm = new(api);
        await vm.CargarCommand.ExecuteAsync(null);
        vm.CheckInIndicativo = "###";

        // Act
        await vm.RegistrarCheckInCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/checkins").Should().BeFalse();
        vm.MensajeEstado.Should().Be(vm.Textos["Ere_IndicativoInvalido"]);
    }

    [Fact]
    public async Task Red_RegistrarCheckIn_ConPropuesta_LaMuestra()
    {
        // Arrange
        ApiFalsa api = ApiConRed();
        api.Respuestas[$"POST /api/emergencias/sesiones/{IdSesion}/checkins"] = Ok("""{"checkIn":{},"esNuevo":true,"propuestaLogbook":{"indicativo":"EA4XYZ","frecuencia":"145.500","modo":"FM","hora":"2026-11-26T10:05:00Z"}}""");
        PanelEmergenciasRedViewModel vm = new(api);
        await vm.CargarCommand.ExecuteAsync(null);
        vm.CheckInIndicativo = "ea4xyz";

        // Act
        await vm.RegistrarCheckInCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/checkins").Should().Contain("\"indicativo\":\"EA4XYZ\"");
        vm.HayPropuesta.Should().BeTrue();
        vm.CheckInIndicativo.Should().BeEmpty();
    }

    [Fact]
    public async Task Red_ConfirmarLogbook_EnviaLaPropuestaYLaLimpia()
    {
        // Arrange
        ApiFalsa api = ApiConRed();
        api.Respuestas[$"POST /api/emergencias/sesiones/{IdSesion}/checkins"] = Ok("""{"checkIn":{},"esNuevo":true,"propuestaLogbook":{"indicativo":"EA4XYZ","frecuencia":"145.500","modo":"FM","hora":"2026-11-26T10:05:00Z"}}""");
        api.Respuestas["POST /api/emergencias/logbook/confirmar"] = SinCuerpo();
        PanelEmergenciasRedViewModel vm = new(api);
        await vm.CargarCommand.ExecuteAsync(null);
        vm.CheckInIndicativo = "EA4XYZ";
        await vm.RegistrarCheckInCommand.ExecuteAsync(null);

        // Act
        await vm.ConfirmarLogbookCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/logbook/confirmar").Should().Contain("EA4XYZ");
        vm.HayPropuesta.Should().BeFalse();
    }

    [Fact]
    public async Task Red_CerrarSesion_PideDobleAPulsacion()
    {
        // Arrange
        ApiFalsa api = ApiConRed();
        api.Respuestas[$"POST /api/emergencias/sesiones/{IdSesion}/cerrar"] = Ok("""{"sesion":{},"estadisticas":{}}""");
        PanelEmergenciasRedViewModel vm = new(api);
        await vm.CargarCommand.ExecuteAsync(null);

        // Act
        await vm.CerrarSesionCommand.ExecuteAsync(null);
        bool cerroTrasPrimera = api.Llamo(HttpMethod.Post, "/cerrar");
        await vm.CerrarSesionCommand.ExecuteAsync(null);

        // Assert
        cerroTrasPrimera.Should().BeFalse();
        api.Llamo(HttpMethod.Post, "/cerrar").Should().BeTrue();
    }

    [Fact]
    public async Task Red_AbrirSesion_SinNombre_NoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = ApiConRed();
        PanelEmergenciasRedViewModel vm = new(api);

        // Act
        await vm.AbrirSesionCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/api/emergencias/sesiones").Should().BeFalse();
        vm.MensajeEstado.Should().Be(vm.Textos["Ere_NombreVacio"]);
    }

    [Fact]
    public async Task Red_AbrirSesion_EnviaLosDatosYRecarga()
    {
        // Arrange
        ApiFalsa api = ApiConRed();
        api.Respuestas["POST /api/emergencias/sesiones"] = Ok($$"""{"id":"{{IdSesion}}","nombre":"Red"}""");
        PanelEmergenciasRedViewModel vm = new(api);
        vm.NuevaNombre = "Red del club";
        vm.NuevaCanal = "145.500";
        vm.NuevaControl = "ea4ctl";

        // Act
        await vm.AbrirSesionCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/api/emergencias/sesiones").Should().Contain("\"estacionControl\":\"EA4CTL\"");
        vm.Sesiones.Should().ContainSingle();
    }

    // ------------------------------------------------------------------ Redactar correo

    private static ApiFalsa ApiConCorreo()
    {
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/plantillas"] = Ok("""[{"id":"33333333-3333-3333-3333-333333333333","nombre":"Parte","categoria":"Radio","asunto":"Parte {{indicativo}}","cuerpo":"Hola {{nombre}}","deFabrica":true,"campos":["indicativo","nombre"]}]""");
        api.Respuestas["GET /api/correo/contactos"] = Ok("""[{"id":"44444444-4444-4444-4444-444444444444","nombre":"Ana","direccion":"EA4ABC"},{"id":"55555555-5555-5555-5555-555555555555","nombre":"Luis","direccion":"luis@correo.es"}]""");
        return api;
    }

    [Fact]
    public async Task Redactar_Cargar_LeePlantillasYContactos()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        PanelCorreoRedactarViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.Plantillas.Should().ContainSingle(p => p.Campos.Count == 2);
        vm.Contactos.Should().HaveCount(2);
        vm.SinPlantillas.Should().BeFalse();
    }

    [Fact]
    public async Task Redactar_Cargar_SinPlantillasNiContactos_MuestraEstadosVacios()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/correo/plantillas"] = Ok("[]");
        api.Respuestas["GET /api/correo/contactos"] = Ok("[]");
        PanelCorreoRedactarViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.SinPlantillas.Should().BeTrue();
        vm.SinContactos.Should().BeTrue();
    }

    [Fact]
    public async Task Redactar_Cargar_SinServicio_MuestraElError()
    {
        // Arrange
        ApiFalsa api = new() { Respuestas = { ["GET /api/correo/plantillas"] = ResultadoApi.NoDisponible } };
        PanelCorreoRedactarViewModel vm = new(api);

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.HayError.Should().BeTrue();
    }

    [Fact]
    public async Task Redactar_BusquedaDeContactos_Filtra()
    {
        // Arrange
        PanelCorreoRedactarViewModel vm = new(ApiConCorreo());
        await vm.CargarCommand.ExecuteAsync(null);

        // Act
        vm.BusquedaContacto = "luis";

        // Assert
        vm.Contactos.Should().ContainSingle(c => c.Nombre == "Luis");
    }

    [Fact]
    public async Task Redactar_BusquedaSinResultados_MarcaSinCoincidencias()
    {
        // Arrange
        PanelCorreoRedactarViewModel vm = new(ApiConCorreo());
        await vm.CargarCommand.ExecuteAsync(null);

        // Act
        vm.BusquedaContacto = "zzz";

        // Assert
        vm.ContactosSinCoincidencias.Should().BeTrue();
    }

    [Fact]
    public async Task Redactar_AnadirDestinatario_NoRepite()
    {
        // Arrange
        PanelCorreoRedactarViewModel vm = new(ApiConCorreo());
        await vm.CargarCommand.ExecuteAsync(null);
        ContactoCorreoVm ana = vm.Contactos.First(c => c.Nombre == "Ana");

        // Act
        vm.AnadirDestinatarioCommand.Execute(ana);
        vm.AnadirDestinatarioCommand.Execute(ana);
        vm.AnadirDestinatarioCommand.Execute(vm.Contactos.First(c => c.Nombre == "Luis"));

        // Assert
        vm.Destinos.Should().Be("EA4ABC, luis@correo.es");
    }

    [Fact]
    public async Task Redactar_AplicarPlantilla_RellenaAsuntoYCuerpo()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        api.Respuestas["POST /api/correo/plantillas/33333333-3333-3333-3333-333333333333/aplicar"] = Ok("""{"id":"66666666-6666-6666-6666-666666666666","asunto":"Parte EA4ABC","cuerpo":"Hola Ana"}""");
        PanelCorreoRedactarViewModel vm = new(api);
        await vm.CargarCommand.ExecuteAsync(null);
        vm.PlantillaElegida = vm.Plantillas[0];
        vm.ValoresPlantilla[0].Valor = "EA4ABC";

        // Act
        await vm.AplicarPlantillaCommand.ExecuteAsync(null);

        // Assert
        vm.Asunto.Should().Be("Parte EA4ABC");
        vm.Cuerpo.Should().Be("Hola Ana");
        vm.BorradorId.Should().NotBeNull();
        api.CuerpoDe(HttpMethod.Post, "/aplicar").Should().Contain("EA4ABC");
    }

    [Fact]
    public async Task Redactar_PonerEnCola_SinDestinatario_NoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        PanelCorreoRedactarViewModel vm = new(api);
        vm.Asunto = "Hola";

        // Act
        await vm.PonerEnColaCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/encolar").Should().BeFalse();
        vm.MensajeEstado.Should().Be(vm.Textos["Crd_SinDestinatario"]);
    }

    [Fact]
    public async Task Redactar_PonerEnCola_DestinatarioInvalido_Avisa()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        PanelCorreoRedactarViewModel vm = new(api);
        vm.Destinos = "EA4ABC, esto no vale";
        vm.Asunto = "Hola";

        // Act
        await vm.PonerEnColaCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/encolar").Should().BeFalse();
        vm.MensajeEstado.Should().Contain("esto");
    }

    [Fact]
    public async Task Redactar_PonerEnCola_Correcto_LimpiaElMensaje()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        api.Respuestas["POST /api/correo/mensajes/encolar"] = Ok("""{"id":"77777777-7777-7777-7777-777777777777","encolado":true,"requiereConfirmacion":false,"tamano":200}""");
        PanelCorreoRedactarViewModel vm = new(api);
        vm.Destinos = "EA4ABC";
        vm.Asunto = "Hola";
        vm.Cuerpo = "Texto";

        // Act
        await vm.PonerEnColaCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/encolar").Should().Contain("\"destinos\":[\"EA4ABC\"]");
        vm.Asunto.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Crd_EnCola"]);
    }

    [Fact]
    public async Task Redactar_PonerEnCola_SuperaElUmbral_ExigeSegundaPulsacion()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        api.Respuestas["POST /api/correo/mensajes/encolar?confirmarAviso=false"] = Ok("""{"id":"77777777-7777-7777-7777-777777777777","encolado":false,"requiereConfirmacion":true,"tamano":50000}""");
        api.Respuestas["POST /api/correo/mensajes/encolar?confirmarAviso=true"] = Ok("""{"id":"77777777-7777-7777-7777-777777777777","encolado":true,"requiereConfirmacion":false,"tamano":50000}""");
        PanelCorreoRedactarViewModel vm = new(api);
        vm.Destinos = "EA4ABC";
        vm.Asunto = "Grande";

        // Act
        await vm.PonerEnColaCommand.ExecuteAsync(null);
        string avisoPrimera = vm.MensajeEstado;
        await vm.PonerEnColaCommand.ExecuteAsync(null);

        // Assert
        avisoPrimera.Should().Contain("50");
        api.Llamo(HttpMethod.Post, "confirmarAviso=true").Should().BeTrue();
        vm.MensajeEstado.Should().Be(vm.Textos["Crd_EnCola"]);
    }

    [Fact]
    public async Task Redactar_GuardarContacto_DireccionInvalida_NoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        PanelCorreoRedactarViewModel vm = new(api);
        vm.ContactoDireccion = "??";

        // Act
        await vm.GuardarContactoCommand.ExecuteAsync(null);

        // Assert
        api.Llamo(HttpMethod.Post, "/api/correo/contactos").Should().BeFalse();
        vm.MensajeEstado.Should().Be(vm.Textos["Crd_DireccionInvalida"]);
    }

    [Fact]
    public async Task Redactar_Estimar_MuestraTamanoYTiempos()
    {
        // Arrange
        ApiFalsa api = ApiConCorreo();
        api.Respuestas["POST /api/correo/estimar"] = Ok("""{"tamano":1200,"superaMaximo":false,"estimaciones":[{"modo":"Packet","segundos":120}]}""");
        PanelCorreoRedactarViewModel vm = new(api);
        vm.Cuerpo = "x";

        // Act
        await vm.EstimarCommand.ExecuteAsync(null);

        // Assert
        vm.TextoEstimacion.Should().Contain("Packet").And.Contain("2");
    }

    // ------------------------------------------------------------------ Memorias

    private const string IdMemoria1 = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string IdMemoria2 = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";

    private static ApiFalsa ApiConMemorias()
    {
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias?"] = Ok($$"""
            {"memorias":[
              {"id":"{{IdMemoria1}}","grupo":"Repetidores","nombre":"R0","frecuenciaHz":145600000,"duplex":"Menos","separacionHz":600000,"modo":"FM","tipoTono":"Tono","tonoTxHz10":885,"potenciaVatios":5.0,"notas":"Madrid","fueraDeBandas":false},
              {"id":"{{IdMemoria2}}","grupo":"Repetidores","nombre":"R1","frecuenciaHz":145625000,"duplex":"Ninguno","modo":"FM","tipoTono":"Ninguno","fueraDeBandas":false}],
             "grupos":[{"grupo":"Repetidores","cantidad":2}],"hayRadio":false,"deshacer":0}
            """);
        return api;
    }

    [Fact]
    public async Task Memorias_Cargar_MarcaSubirYBajar()
    {
        // Arrange
        PanelMemoriasViewModel vm = new(ApiConMemorias(), new FicherosFalsos());

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.Memorias.Should().HaveCount(2);
        vm.Memorias[0].PuedeSubir.Should().BeFalse();
        vm.Memorias[0].PuedeBajar.Should().BeTrue();
        vm.Memorias[1].PuedeBajar.Should().BeFalse();
        vm.Memorias[0].Tono.Should().Contain("88");
    }

    [Fact]
    public async Task Memorias_Cargar_Vacio_MuestraElEstadoVacio()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias?"] = Ok("""{"memorias":[],"grupos":[],"deshacer":0}""");
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.MemoriasVacias.Should().BeTrue();
        vm.MemoriasSinCoincidencias.Should().BeFalse();
    }

    [Fact]
    public async Task Memorias_Cargar_SinServicio_MuestraElError()
    {
        // Arrange
        ApiFalsa api = new() { Respuestas = { ["GET /api/herramientas/memorias?"] = ResultadoApi.NoDisponible } };
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());

        // Act
        await vm.CargarCommand.ExecuteAsync(null);

        // Assert
        vm.HayError.Should().BeTrue();
    }

    [Fact]
    public async Task Memorias_Editar_CargaElEditorYGuardaConPut()
    {
        // Arrange
        ApiFalsa api = ApiConMemorias();
        api.Respuestas[$"PUT /api/herramientas/memorias/{IdMemoria1}"] = Ok("{}");
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());
        await vm.CargarCommand.ExecuteAsync(null);

        // Act
        vm.EditarMemoriaCommand.Execute(vm.Memorias[0]);
        string duplexCargado = vm.DuplexElegido.Valor;
        vm.EdNombre = "R0 nuevo";
        await vm.GuardarMemoriaCommand.ExecuteAsync(null);

        // Assert
        duplexCargado.Should().Be("Menos");
        api.CuerpoDe(HttpMethod.Put, "/api/herramientas/memorias/").Should().Contain("R0 nuevo").And.Contain("\"separacionHz\":600000");
        vm.Editando.Should().BeFalse();
    }

    [Fact]
    public async Task Memorias_Guardar_Nueva_UsaPost()
    {
        // Arrange
        ApiFalsa api = ApiConMemorias();
        api.Respuestas["POST /api/herramientas/memorias"] = Ok("{}");
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());
        vm.EdNombre = "Nueva";
        vm.EdFrecuenciaMhz = "433,500";

        // Act
        await vm.GuardarMemoriaCommand.ExecuteAsync(null);

        // Assert
        api.CuerpoDe(HttpMethod.Post, "/api/herramientas/memorias").Should().Contain("\"frecuenciaHz\":433500000");
    }

    [Fact]
    public async Task Memorias_Guardar_DuplexSinSeparacion_Avisa()
    {
        // Arrange
        ApiFalsa api = new();
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());
        vm.EdNombre = "R";
        vm.EdFrecuenciaMhz = "145,600";
        vm.DuplexElegido = vm.Duplexes.First(d => d.Valor == "Mas");

        // Act
        await vm.GuardarMemoriaCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Mem_FaltaSeparacion"]);
    }

    [Fact]
    public async Task Memorias_Guardar_TonoFueraDeRango_Avisa()
    {
        // Arrange
        ApiFalsa api = new();
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());
        vm.EdNombre = "R";
        vm.EdFrecuenciaMhz = "145,600";
        vm.EdTonoTxHz = "5";

        // Act
        await vm.GuardarMemoriaCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Mem_TonoInvalido"]);
    }

    [Fact]
    public async Task Memorias_Ordenar_SinGrupo_NoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = ApiConMemorias();
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());
        await vm.CargarCommand.ExecuteAsync(null);

        // Act
        await vm.OrdenarGrupoCommand.ExecuteAsync("nombre");

        // Assert
        api.Llamo(HttpMethod.Post, "/ordenar").Should().BeFalse();
        vm.MensajeEstado.Should().Be(vm.Textos["Mem_ElijaGrupo"]);
    }

    [Fact]
    public async Task Memorias_Ordenar_ConGrupo_LlamaConElCriterio()
    {
        // Arrange
        ApiFalsa api = ApiConMemorias();
        api.Respuestas["POST /api/herramientas/memorias/ordenar"] = SinCuerpo();
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());
        await vm.CargarCommand.ExecuteAsync(null);
        vm.GrupoSeleccionado = vm.Grupos.First(g => g.Valor == "Repetidores");

        // Act
        await vm.OrdenarGrupoCommand.ExecuteAsync("frecuencia");

        // Assert
        api.Llamo(HttpMethod.Post, "ordenar?grupo=Repetidores&criterio=frecuencia").Should().BeTrue();
    }

    [Fact]
    public async Task Memorias_Bajar_PideLaPosicionSiguiente()
    {
        // Arrange
        ApiFalsa api = ApiConMemorias();
        api.Respuestas[$"POST /api/herramientas/memorias/{IdMemoria1}/mover"] = SinCuerpo();
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());
        await vm.CargarCommand.ExecuteAsync(null);

        // Act
        await vm.BajarCommand.ExecuteAsync(vm.Memorias[0]);

        // Assert
        api.Llamo(HttpMethod.Post, $"{IdMemoria1}/mover?posicion=1").Should().BeTrue();
    }

    [Fact]
    public async Task Memorias_Previsualizar_ResumeSinGuardar()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["POST /api/herramientas/memorias/previsualizar"] = Ok("""{"formato":"Chirp","validas":10,"rechazadas":[{"linea":4,"codigo":"Mem_Err_Frecuencia"}],"duplicadas":2,"fueraDeBandas":1}""");
        FicherosFalsos ficheros = new();
        ficheros.Contenidos["C:\\m.csv"] = "Location,Name";
        PanelMemoriasViewModel vm = new(api, ficheros) { RutaImportar = "C:\\m.csv" };

        // Act
        await vm.PrevisualizarCommand.ExecuteAsync(null);

        // Assert
        vm.TextoImportacion.Should().Contain("10").And.Contain("L4");
        api.Llamo(HttpMethod.Post, "/importar").Should().BeFalse();
    }

    [Fact]
    public async Task Memorias_Importar_EnviaFormatoYPolitica()
    {
        // Arrange
        ApiFalsa api = ApiConMemorias();
        api.Respuestas["POST /api/herramientas/memorias/importar"] = Ok("""{"formato":"Chirp","importadas":8,"fusionadas":1,"omitidas":2,"rechazadas":[]}""");
        FicherosFalsos ficheros = new();
        ficheros.Contenidos["C:\\m.csv"] = "Location,Name";
        PanelMemoriasViewModel vm = new(api, ficheros) { RutaImportar = "\"C:\\m.csv\"" };
        vm.FormatoImportarElegido = vm.FormatosImportar.First(f => f.Valor == "chirp");
        vm.PoliticaElegida = vm.Politicas.First(p => p.Valor == "fusionar");

        // Act
        await vm.ImportarCommand.ExecuteAsync(null);

        // Assert
        string cuerpo = api.CuerpoDe(HttpMethod.Post, "/importar");
        cuerpo.Should().Contain("\"formato\":\"chirp\"").And.Contain("\"politica\":\"fusionar\"");
        vm.TextoImportacion.Should().Contain("8");
    }

    [Fact]
    public async Task Memorias_Importar_FicheroInexistente_AvisaYNoLlamaALaApi()
    {
        // Arrange
        ApiFalsa api = new();
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos()) { RutaImportar = "C:\\no-existe.csv" };

        // Act
        await vm.ImportarCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Contain("no-existe.csv");
    }

    [Fact]
    public async Task Memorias_Importar_RutaVacia_Avisa()
    {
        // Arrange
        PanelMemoriasViewModel vm = new(new ApiFalsa(), new FicherosFalsos());

        // Act
        await vm.ImportarCommand.ExecuteAsync(null);

        // Assert
        vm.MensajeEstado.Should().Be(vm.Textos["Mem_RutaVacia"]);
    }

    [Fact]
    public async Task Memorias_Exportar_EscribeElFicheroConAvisos()
    {
        // Arrange
        ApiFalsa api = new();
        api.Respuestas["GET /api/herramientas/memorias/exportar/avisos"] = Ok("""[{"campo":"Grupo","afectadas":3}]""");
        api.Textos["/api/herramientas/memorias/exportar?"] = new ResultadoTexto(true, 200, "Location,Name\n0,R0");
        FicherosFalsos ficheros = new();
        PanelMemoriasViewModel vm = new(api, ficheros) { RutaExportar = "C:\\salida.csv" };

        // Act
        await vm.ExportarCommand.ExecuteAsync(null);

        // Assert
        ficheros.Contenidos["C:\\salida.csv"].Should().Contain("R0");
        vm.TextoExportacion.Should().Contain("Grupo");
    }

    [Fact]
    public async Task Memorias_Exportar_FicheroExistente_PideDobleAPulsacion()
    {
        // Arrange
        ApiFalsa api = new();
        api.Textos["/api/herramientas/memorias/exportar?"] = new ResultadoTexto(true, 200, "Location,Name\n0,R0");
        FicherosFalsos ficheros = new();
        ficheros.Contenidos["C:\\salida.csv"] = "viejo";
        PanelMemoriasViewModel vm = new(api, ficheros) { RutaExportar = "C:\\salida.csv" };

        // Act
        await vm.ExportarCommand.ExecuteAsync(null);
        string tras1 = ficheros.Contenidos["C:\\salida.csv"];
        await vm.ExportarCommand.ExecuteAsync(null);

        // Assert
        tras1.Should().Be("viejo");
        ficheros.Contenidos["C:\\salida.csv"].Should().Contain("R0");
    }

    [Fact]
    public async Task Memorias_Exportar_RutaVacia_Avisa()
    {
        // Arrange
        ApiFalsa api = new();
        PanelMemoriasViewModel vm = new(api, new FicherosFalsos());

        // Act
        await vm.ExportarCommand.ExecuteAsync(null);

        // Assert
        api.Llamadas.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Mem_RutaVacia"]);
    }

    [Fact]
    public async Task Memorias_Exportar_SinServicio_NoEscribeNada()
    {
        // Arrange
        FicherosFalsos ficheros = new();
        PanelMemoriasViewModel vm = new(new ApiFalsa(), ficheros) { RutaExportar = "C:\\salida.csv" };

        // Act
        await vm.ExportarCommand.ExecuteAsync(null);

        // Assert
        ficheros.Escritos.Should().BeEmpty();
        vm.MensajeEstado.Should().Be(vm.Textos["Pan_SinServicio"]);
    }

    // ------------------------------------------------------------------ Contenedor

    [Fact]
    public void ClienteApi_ObtenerTextoPorDefecto_DevuelveSinServicio()
    {
        // Arrange
        IClienteApiLocal api = new ClienteMinimo();

        // Act
        ResultadoTexto r = api.ObtenerTextoAsync("/x").GetAwaiter().GetResult();

        // Assert
        r.SinServicio.Should().BeTrue();
    }

    private sealed class ClienteMinimo : IClienteApiLocal
    {
        public Task<ResultadoApi> ObtenerAsync(string ruta, CancellationToken ct = default) => Task.FromResult(ResultadoApi.NoDisponible);

        public Task<ResultadoApi> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo = null, CancellationToken ct = default) => Task.FromResult(ResultadoApi.NoDisponible);
    }
}
