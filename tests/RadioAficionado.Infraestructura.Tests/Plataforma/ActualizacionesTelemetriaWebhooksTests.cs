using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Compartido.Plataforma;
using Moq;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

public sealed class ServicioActualizacionesTests : PlataformaBase
{
    private readonly string _servidor;
    private readonly string _app;
    private readonly string _privada;
    private readonly string _publica;
    private readonly ServicioAjustesPlataforma _ajustes;

    public ServicioActualizacionesTests()
    {
        _servidor = Path.Combine(Raiz, "servidor");
        _app = Path.Combine(Raiz, "app");
        Directory.CreateDirectory(_servidor);
        Directory.CreateDirectory(_app);
        (_privada, _publica) = FirmadorManifiesto.GenerarPar();
        _ajustes = new ServicioAjustesPlataforma(Datos);
        Configurar("avisar", _publica);
    }

    private void Configurar(string modo, string? clave, string canal = "estable") =>
        _ajustes.Guardar(AjustesPlataforma.PorDefecto with { Actualizaciones = new AjustesActualizaciones(modo, canal, _servidor, clave) });

    private ServicioActualizaciones Servicio(string version = "1.0.0") =>
        new(_app, _ajustes, new FuenteActualizacionesAjustes(_ajustes), () => version, NullLogger<ServicioActualizaciones>.Instance);

    private byte[] CrearZip(string contenido = "binario")
    {
        using MemoryStream m = new();
        using (ZipArchive z = new(m, ZipArchiveMode.Create, true))
        {
            using StreamWriter w = new(z.CreateEntry("app.txt").Open());
            w.Write(contenido);
        }

        return m.ToArray();
    }

    private ManifiestoActualizacion Publicar(string version, byte[] paquete, string canal = "estable", string? sumaFalsa = null, string? clavePrivada = null)
    {
        File.WriteAllBytes(Path.Combine(_servidor, "Servicio-" + version + ".zip"), paquete);
        ManifiestoActualizacion m = new(version, canal, DateTimeOffset.UtcNow, new Dictionary<string, string> { ["es"] = "Novedades " + version },
            [new ComponenteActualizacion("Servicio-" + version + ".zip", "win-x64", "Servicio-" + version + ".zip", sumaFalsa ?? ManifiestoActualizacionJson.Sha256Hex(paquete), paquete.Length)]);
        File.WriteAllText(Path.Combine(_servidor, canal + ".json"), ManifiestoActualizacionJson.SerializarSobre(FirmadorManifiesto.Firmar(m, clavePrivada ?? _privada)));
        return m;
    }

    [Fact]
    public async Task Comprobar_Desactivado_NoContactaNiOfreceNada()
    {
        Publicar("2.0.0", CrearZip());
        Configurar("desactivado", _publica);

        ResultadoComprobacionActualizacion r = await Servicio().ComprobarAsync();

        r.Estado.Should().Be(EstadoComprobacionActualizacion.Desactivada);
    }

    [Fact]
    public async Task Comprobar_SinServidorNiClave_EstaDesactivada()
    {
        _ajustes.Guardar(AjustesPlataforma.PorDefecto);

        (await Servicio().ComprobarAsync()).Estado.Should().Be(EstadoComprobacionActualizacion.Desactivada);
    }

    [Fact]
    public async Task Comprobar_ConVersionNuevaAutentica_AvisaConLasNovedades()
    {
        Publicar("2.0.0", CrearZip());

        ResultadoComprobacionActualizacion r = await Servicio().ComprobarAsync();

        r.Estado.Should().Be(EstadoComprobacionActualizacion.Disponible);
        r.Manifiesto!.Novedades["es"].Should().Contain("2.0.0");
    }

    [Fact]
    public async Task Comprobar_ConLaMismaVersionOUnaAnterior_NoOfreceNada()
    {
        Publicar("1.0.0", CrearZip());

        (await Servicio("1.0.0").ComprobarAsync()).Estado.Should().Be(EstadoComprobacionActualizacion.SinNovedades);
        (await Servicio("3.0.0").ComprobarAsync()).Estado.Should().Be(EstadoComprobacionActualizacion.SinNovedades);
    }

    [Fact]
    public async Task Comprobar_ConManifiestoFirmadoPorOtraClave_LoRechaza()
    {
        (string otraPrivada, _) = FirmadorManifiesto.GenerarPar();
        Publicar("2.0.0", CrearZip(), clavePrivada: otraPrivada);

        ResultadoComprobacionActualizacion r = await Servicio().ComprobarAsync();

        r.Estado.Should().Be(EstadoComprobacionActualizacion.Rechazada);
        r.Motivo.Should().Be("firma_invalida");
    }

    [Fact]
    public async Task Comprobar_ConManifiestoDeOtroCanal_LoRechaza()
    {
        Publicar("2.0.0", CrearZip(), canal: "estable");
        File.Move(Path.Combine(_servidor, "estable.json"), Path.Combine(_servidor, "beta.json"));
        Configurar("avisar", _publica, canal: "beta");

        ResultadoComprobacionActualizacion r = await Servicio().ComprobarAsync();

        r.Estado.Should().Be(EstadoComprobacionActualizacion.Rechazada);
        r.Motivo.Should().Be("canal_distinto");
    }

    [Fact]
    public async Task Comprobar_SinConexion_SeOmiteSinMolestar()
    {
        Directory.Delete(_servidor, recursive: true);

        (await Servicio().ComprobarAsync()).Estado.Should().Be(EstadoComprobacionActualizacion.SinConexion);
    }

    [Fact]
    public async Task Preparar_SinConsentimiento_NoDescargaNada()
    {
        ManifiestoActualizacion m = Publicar("2.0.0", CrearZip());

        ResultadoActualizacion r = await Servicio().PrepararAsync(m, "win-x64", consentimiento: false);

        r.Exito.Should().BeFalse();
        r.Codigo.Should().Be("sin_consentimiento");
        Directory.Exists(Path.Combine(_app, "versiones")).Should().BeFalse();
    }

    [Fact]
    public async Task Preparar_ConSumaIncorrecta_NoInstalaYLimpia()
    {
        ManifiestoActualizacion m = Publicar("2.0.0", CrearZip(), sumaFalsa: new string('0', 64));

        ResultadoActualizacion r = await Servicio().PrepararAsync(m, "win-x64", consentimiento: true);

        r.Exito.Should().BeFalse();
        r.Codigo.Should().Be("suma_invalida");
        Directory.Exists(Path.Combine(_app, "versiones", "2.0.0")).Should().BeFalse();
        Directory.Exists(Path.Combine(_app, "versiones", "2.0.0.preparando")).Should().BeFalse();
    }

    [Fact]
    public async Task Preparar_ConPaqueteCorruptoQueNoCoincideEnTamano_Rechaza()
    {
        byte[] bueno = CrearZip();
        ManifiestoActualizacion m = Publicar("2.0.0", bueno);
        File.WriteAllBytes(Path.Combine(_servidor, "Servicio-2.0.0.zip"), [.. bueno, 1, 2, 3]);

        ResultadoActualizacion r = await Servicio().PrepararAsync(m, "win-x64", consentimiento: true);

        r.Exito.Should().BeFalse();
    }

    [Fact]
    public async Task Preparar_ConPaqueteCorrecto_ExtraeEnCarpetaParalelaSinCambiarElPuntero()
    {
        ManifiestoActualizacion m = Publicar("2.0.0", CrearZip("contenido-nuevo"));
        ServicioActualizaciones s = Servicio();

        ResultadoActualizacion r = await s.PrepararAsync(m, "win-x64", consentimiento: true);

        r.Exito.Should().BeTrue();
        File.ReadAllText(Path.Combine(_app, "versiones", "2.0.0", "Servicio-2.0.0", "app.txt")).Should().Be("contenido-nuevo");
        s.ObtenerPuntero().Should().BeNull();
    }

    [Fact]
    public async Task Preparar_ConNombreDeComponenteQueEscapa_Rechaza()
    {
        byte[] paquete = CrearZip();
        ManifiestoActualizacion m = new("2.0.0", "estable", DateTimeOffset.UtcNow, new Dictionary<string, string>(),
            [new ComponenteActualizacion("../../fuera.zip", "win-x64", "x.zip", ManifiestoActualizacionJson.Sha256Hex(paquete), paquete.Length)]);

        ResultadoActualizacion r = await Servicio().PrepararAsync(m, "win-x64", consentimiento: true);

        r.Exito.Should().BeFalse();
        r.Codigo.Should().Be("componente_invalido");
        File.Exists(Path.Combine(Raiz, "fuera.zip")).Should().BeFalse();
    }

    [Fact]
    public async Task Aplicar_CambiaElPunteroConservandoLaAnterior()
    {
        ManifiestoActualizacion m = Publicar("2.0.0", CrearZip());
        ServicioActualizaciones s = Servicio("1.0.0");
        await s.PrepararAsync(m, "win-x64", true);

        ResultadoActualizacion r = await s.AplicarAsync("2.0.0");

        r.Exito.Should().BeTrue();
        PunteroVersion p = s.ObtenerPuntero()!;
        p.Version.Should().Be("2.0.0");
        p.Anterior.Should().Be("1.0.0");
        p.Confirmada.Should().BeFalse();
    }

    [Fact]
    public async Task Aplicar_VersionNoPreparada_Falla()
    {
        (await Servicio().AplicarAsync("7.7.7")).Codigo.Should().Be("version_no_preparada");
    }

    [Fact]
    public async Task ResolverVersionAArrancar_SiLaNuevaNoConfirmaTrasVariosIntentos_VuelveALaAnterior()
    {
        ManifiestoActualizacion m = Publicar("2.0.0", CrearZip());
        ServicioActualizaciones s = Servicio("1.0.0");
        await s.PrepararAsync(m, "win-x64", true);
        await s.AplicarAsync("2.0.0");

        string? primero = await s.ResolverVersionAArrancarAsync();
        string? segundo = await s.ResolverVersionAArrancarAsync();
        string? tercero = await s.ResolverVersionAArrancarAsync();

        primero.Should().Be("2.0.0");
        segundo.Should().Be("2.0.0");
        tercero.Should().Be("1.0.0", "la version nueva no arranco: reversion automatica");
        s.ObtenerPuntero()!.Version.Should().Be("1.0.0");
    }

    [Fact]
    public async Task ResolverVersionAArrancar_SiLaNuevaConfirma_SeQuedaConLaNueva()
    {
        ManifiestoActualizacion m = Publicar("2.0.0", CrearZip());
        ServicioActualizaciones s = Servicio("1.0.0");
        await s.PrepararAsync(m, "win-x64", true);
        await s.AplicarAsync("2.0.0");

        await s.ResolverVersionAArrancarAsync();
        await s.ConfirmarArranqueAsync("2.0.0");

        (await s.ResolverVersionAArrancarAsync()).Should().Be("2.0.0");
        (await s.ResolverVersionAArrancarAsync()).Should().Be("2.0.0");
        s.ObtenerPuntero()!.Confirmada.Should().BeTrue();
    }

    [Fact]
    public async Task Revertir_VuelveALaVersionAnterior()
    {
        ManifiestoActualizacion m = Publicar("2.0.0", CrearZip());
        ServicioActualizaciones s = Servicio("1.0.0");
        await s.PrepararAsync(m, "win-x64", true);
        await s.AplicarAsync("2.0.0");

        ResultadoActualizacion r = await s.RevertirAsync();

        r.Exito.Should().BeTrue();
        s.ObtenerPuntero()!.Version.Should().Be("1.0.0");
    }

    [Fact]
    public async Task Revertir_SinPuntero_Falla()
    {
        (await Servicio().RevertirAsync()).Codigo.Should().Be("sin_version_anterior");
    }

    [Fact]
    public async Task ResolverVersionAArrancar_SinPuntero_DevuelveNulo()
    {
        (await Servicio().ResolverVersionAArrancarAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Fuente_NoSigueRutasQueSalenDeLaCarpetaDelServidor()
    {
        File.WriteAllText(Path.Combine(Raiz, "secreto.txt"), "no");
        FuenteActualizacionesAjustes fuente = new(_ajustes);

        Stream? flujo = await fuente.AbrirComponenteAsync("../secreto.txt");

        flujo.Should().BeNull();
    }

    [Theory]
    [InlineData("http://servidor-publico.example/x")]
    [InlineData("ftp://servidor.example/x")]
    public async Task Fuente_ConDireccionNoHttps_NoContacta(string url)
    {
        _ajustes.Guardar(AjustesPlataforma.PorDefecto with { Actualizaciones = new AjustesActualizaciones("avisar", "estable", url, _publica) });

        string? sobre = await new FuenteActualizacionesAjustes(_ajustes).ObtenerSobreAsync("estable");

        sobre.Should().BeNull();
    }
}

public sealed class ServicioTelemetriaTests : PlataformaBase
{
    private readonly DestinoContador _destino = new();

    private ServicioTelemetria Crear() => new(Datos, _destino, () => "1.2.3");

    private static Exception Fallo()
    {
        try
        {
            throw new InvalidOperationException("mensaje con datos privados C:\\Users\\felipe\\x password=abcEjemplo");
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }
    }

    [Fact]
    public async Task RegistrarFallo_ConLaTelemetriaApagada_NoEscribeNiGuardaNada()
    {
        ServicioTelemetria t = Crear();

        InformeFallo? informe = await t.RegistrarFalloAsync(Fallo());

        informe.Should().BeNull();
        Directory.Exists(Path.Combine(Datos, "telemetria")).Should().BeFalse();
    }

    [Fact]
    public async Task EnviarAprobados_ConLaTelemetriaApagada_EnviaCeroBytes()
    {
        ServicioTelemetria t = Crear();

        int enviados = await t.EnviarAprobadosAsync(["cualquiera"]);

        enviados.Should().Be(0);
        _destino.Llamadas.Should().Be(0);
        _destino.Bytes.Should().Be(0);
    }

    [Fact]
    public async Task Activar_SinDestino_NuncaEnvia()
    {
        ServicioTelemetria t = Crear();
        await t.ActivarAsync(null);
        InformeFallo? informe = await t.RegistrarFalloAsync(Fallo());

        int enviados = await t.EnviarAprobadosAsync([informe!.Id]);

        enviados.Should().Be(0);
        _destino.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task RegistrarFallo_ElInformeNoLlevaMensajesNiRutasNiArgumentos()
    {
        ServicioTelemetria t = Crear();
        await t.ActivarAsync("https://destino-propio.test/informes");

        InformeFallo informe = (await t.RegistrarFalloAsync(Fallo()))!;
        string contenido = t.VistaPrevia(informe);

        contenido.Should().NotContain("felipe").And.NotContain("password").And.NotContain("mensaje con datos").And.NotContain(" in C:");
        informe.TipoExcepcion.Should().Be("System.InvalidOperationException");
        informe.Traza.Should().Contain("Fallo");
        informe.VersionApp.Should().Be("1.2.3");
    }

    [Fact]
    public async Task EnviarAprobados_SoloEnviaLosAprobadosYLosBorra()
    {
        ServicioTelemetria t = Crear();
        await t.ActivarAsync("https://destino-propio.test/informes");
        InformeFallo uno = (await t.RegistrarFalloAsync(Fallo()))!;
        InformeFallo dos = (await t.RegistrarFalloAsync(Fallo()))!;

        int enviados = await t.EnviarAprobadosAsync([uno.Id]);

        enviados.Should().Be(1);
        _destino.Cuerpos.Should().ContainSingle().Which.Should().Contain(uno.Id);
        (await t.ObtenerResumenAsync()).Pendientes.Should().ContainSingle(i => i.Id == dos.Id);
    }

    [Fact]
    public async Task Desactivar_BorraLosPendientesYElIdentificadorDeInstalacion()
    {
        ServicioTelemetria t = Crear();
        await t.ActivarAsync("https://destino-propio.test/informes");
        await t.RegistrarFalloAsync(Fallo());
        (await t.ObtenerResumenAsync()).IdInstalacion.Should().NotBeEmpty();

        await t.DesactivarAsync();

        ResumenTelemetria r = await t.ObtenerResumenAsync();
        r.Activada.Should().BeFalse();
        r.Pendientes.Should().BeEmpty();
        r.IdInstalacion.Should().BeEmpty();
    }

    [Fact]
    public async Task BorrarTodo_DejaActivadaPeroSinInformesNiIdentificador()
    {
        ServicioTelemetria t = Crear();
        await t.ActivarAsync("https://destino-propio.test/informes");
        await t.RegistrarFalloAsync(Fallo());

        await t.BorrarTodoAsync();

        ResumenTelemetria r = await t.ObtenerResumenAsync();
        r.Activada.Should().BeTrue();
        r.Pendientes.Should().BeEmpty();
        r.IdInstalacion.Should().BeEmpty();
    }

    [Fact]
    public async Task Reactivar_GeneraUnIdentificadorDistinto()
    {
        ServicioTelemetria t = Crear();
        await t.ActivarAsync("https://d.test/");
        string primero = (await t.ObtenerResumenAsync()).IdInstalacion;
        await t.DesactivarAsync();
        await t.ActivarAsync("https://d.test/");

        (await t.ObtenerResumenAsync()).IdInstalacion.Should().NotBe(primero);
    }

    [Fact]
    public void Anonimizar_QuitaRutasYArgumentosDeLasTrazas()
    {
        string traza = ServicioTelemetria.Anonimizar(Fallo());

        traza.Should().NotContain("C:\\").And.NotContain("(").And.Contain("[System.InvalidOperationException]");
    }

    [Fact]
    public async Task DestinoHttp_ConDireccionNoSegura_NoEnvia()
    {
        DestinoTelemetriaHttp d = new();

        (await d.EnviarAsync("http://publico.example/x", "{}")).Should().BeFalse();
        (await d.EnviarAsync("no es una url", "{}")).Should().BeFalse();
    }

    private sealed class DestinoContador : IDestinoTelemetria
    {
        public int Llamadas { get; private set; }

        public long Bytes { get; private set; }

        public List<string> Cuerpos { get; } = [];

        public Task<bool> EnviarAsync(string destino, string cuerpoJson, CancellationToken ct = default)
        {
            Llamadas++;
            Bytes += Encoding.UTF8.GetByteCount(cuerpoJson);
            Cuerpos.Add(cuerpoJson);
            return Task.FromResult(true);
        }
    }
}

public sealed class EmisorWebhooksTests : PlataformaBase
{
    private readonly ManejadorFalso _manejador = new();
    private readonly List<TimeSpan> _esperas = [];
    private DateTimeOffset _ahora = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private EmisorWebhooks Crear() => new(
        Datos,
        CrearProtector(),
        new HttpClient(_manejador),
        (t, _) =>
        {
            _esperas.Add(t);
            return Task.CompletedTask;
        },
        (host, _) => Task.FromResult(host == "nas.local" ? new[] { IPAddress.Parse("192.168.1.20") } : host == "malo.example" ? new[] { IPAddress.Parse("8.8.8.8") } : Array.Empty<IPAddress>()),
        () => _ahora);

    [Theory]
    [InlineData("http://127.0.0.1:8080/hook", MotivoDestinoWebhook.Ninguno)]
    [InlineData("http://192.168.1.50/hook", MotivoDestinoWebhook.Ninguno)]
    [InlineData("http://10.0.0.5/hook", MotivoDestinoWebhook.Ninguno)]
    [InlineData("http://172.16.4.4/hook", MotivoDestinoWebhook.Ninguno)]
    [InlineData("http://[::1]:9000/hook", MotivoDestinoWebhook.Ninguno)]
    [InlineData("http://nas.local/hook", MotivoDestinoWebhook.Ninguno)]
    [InlineData("http://8.8.8.8/hook", MotivoDestinoWebhook.NoLocal)]
    [InlineData("http://malo.example/hook", MotivoDestinoWebhook.NoLocal)]
    [InlineData("http://169.254.169.254/latest/meta-data", MotivoDestinoWebhook.NoLocal)]
    [InlineData("http://172.32.0.1/hook", MotivoDestinoWebhook.NoLocal)]
    [InlineData("http://usuario:clave@192.168.1.5/hook", MotivoDestinoWebhook.ConCredenciales)]
    [InlineData("ftp://192.168.1.5/hook", MotivoDestinoWebhook.Formato)]
    [InlineData("no es una url", MotivoDestinoWebhook.Formato)]
    [InlineData("http://desconocido.example/hook", MotivoDestinoWebhook.NoResuelve)]
    public async Task Anadir_ValidaElDestino(string url, MotivoDestinoWebhook esperado)
    {
        EmisorWebhooks e = Crear();

        (DestinoWebhook? destino, MotivoDestinoWebhook motivo, string? secreto) = await e.AnadirAsync(url, ["contacto.guardado"]);

        motivo.Should().Be(esperado);
        (destino is not null).Should().Be(esperado == MotivoDestinoWebhook.Ninguno);
        (secreto is not null).Should().Be(esperado == MotivoDestinoWebhook.Ninguno);
    }

    [Fact]
    public async Task Anadir_GuardaElSecretoCifradoNoEnClaro()
    {
        EmisorWebhooks e = Crear();

        (_, _, string? secreto) = await e.AnadirAsync("http://127.0.0.1/hook", []);

        File.ReadAllText(Path.Combine(Datos, EmisorWebhooks.NombreFichero)).Should().NotContain(secreto!);
        e.SecretosEnClaro().Should().Contain(secreto!);
    }

    [Fact]
    public async Task Emitir_EnviaElEventoFirmadoQueElReceptorPuedeVerificar()
    {
        EmisorWebhooks e = Crear();
        (_, _, string? secreto) = await e.AnadirAsync("http://127.0.0.1/hook", ["contacto.guardado"]);

        IReadOnlyList<EntregaWebhook> entregas = await e.EmitirAsync("contacto.guardado", new { indicativo = "EA4ABC" });

        entregas.Single().Entregado.Should().BeTrue();
        PeticionRecibida p = _manejador.Recibidas.Single();
        long marca = long.Parse(p.Marca, System.Globalization.CultureInfo.InvariantCulture);
        FirmaWebhook.Verificar(secreto!, marca, p.Cuerpo, p.Firma, _ahora, TimeSpan.FromMinutes(5)).Should().BeTrue();
        JsonDocument.Parse(p.Cuerpo).RootElement.GetProperty("evento").GetString().Should().Be("contacto.guardado");
    }

    [Fact]
    public async Task Emitir_SoloAlosDestinosSuscritosAlEvento()
    {
        EmisorWebhooks e = Crear();
        await e.AnadirAsync("http://127.0.0.1/a", ["alerta"]);
        await e.AnadirAsync("http://127.0.0.1/b", ["contacto.guardado"]);

        await e.EmitirAsync("alerta", new { });

        _manejador.Recibidas.Should().ContainSingle().Which.Url.Should().EndWith("/a");
    }

    [Fact]
    public async Task Emitir_SiElDestinoNoResponde_ReintentaConEsperaCreciente()
    {
        _manejador.Respuestas = new Queue<HttpStatusCode>([HttpStatusCode.InternalServerError, HttpStatusCode.InternalServerError, HttpStatusCode.OK]);
        EmisorWebhooks e = Crear();
        await e.AnadirAsync("http://127.0.0.1/hook", []);

        IReadOnlyList<EntregaWebhook> entregas = await e.EmitirAsync("alerta", new { });

        entregas.Single().Intentos.Should().Be(3);
        entregas.Single().Entregado.Should().BeTrue();
        _esperas.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Emitir_TrasFallosRepetidos_PausaElDestino()
    {
        _manejador.SiempreFalla = true;
        EmisorWebhooks e = Crear();
        await e.AnadirAsync("http://127.0.0.1/hook", []);

        for (int i = 0; i < EmisorWebhooks.FallosParaPausar; i++)
        {
            await e.EmitirAsync("alerta", new { });
        }

        IReadOnlyList<EntregaWebhook> siguiente = await e.EmitirAsync("alerta", new { });
        siguiente.Single().Codigo.Should().Be("pausado");
        (await e.ListarAsync()).Single().PausadoHasta.Should().NotBeNull();

        _ahora = _ahora.AddMinutes(20);
        _manejador.SiempreFalla = false;
        (await e.EmitirAsync("alerta", new { })).Single().Entregado.Should().BeTrue();
        (await e.ListarAsync()).Single().Fallos.Should().Be(0);
    }

    [Fact]
    public async Task Emitir_UnaRedireccionCuentaComoFalloYNoSeSigue()
    {
        _manejador.SiempreFalla = true;
        _manejador.CodigoFallo = HttpStatusCode.Redirect;
        EmisorWebhooks e = Crear();
        await e.AnadirAsync("http://127.0.0.1/hook", []);

        IReadOnlyList<EntregaWebhook> entregas = await e.EmitirAsync("alerta", new { });

        entregas.Single().Entregado.Should().BeFalse();
        _manejador.Recibidas.Select(r => r.Url).Distinct().Should().ContainSingle();
    }

    [Fact]
    public async Task Emitir_SiElNombreAhoraResuelveAUnaIpPublica_NoEnvia()
    {
        EmisorWebhooks e = Crear();
        await e.AnadirAsync("http://nas.local/hook", []);
        EmisorWebhooks otro = new(Datos, CrearProtector(), new HttpClient(_manejador), (_, _) => Task.CompletedTask, (_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }), () => _ahora);

        IReadOnlyList<EntregaWebhook> entregas = await otro.EmitirAsync("alerta", new { });

        entregas.Single().Codigo.Should().Be("destino_invalido");
        _manejador.Recibidas.Should().BeEmpty();
    }

    [Fact]
    public async Task Quitar_EliminaElDestino()
    {
        EmisorWebhooks e = Crear();
        (DestinoWebhook? d, _, _) = await e.AnadirAsync("http://127.0.0.1/hook", []);

        (await e.QuitarAsync(d!.Id)).Should().BeTrue();

        (await e.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Emitir_UnDestinoLentoNoRetieneAlRestoYSeLimitaPorTiempo()
    {
        // Arrange
        ManejadorLento manejador = new();
        EmisorWebhooks e = new(
            Datos,
            CrearProtector(),
            new HttpClient(manejador),
            (_, _) => Task.CompletedTask,
            (_, _) => Task.FromResult(Array.Empty<IPAddress>()),
            () => _ahora,
            concurrenciaMaxima: 4,
            tiempoMaximoPorDestino: TimeSpan.FromMilliseconds(300));
        await e.AnadirAsync("http://127.0.0.1/lento", []);
        await e.AnadirAsync("http://127.0.0.2/rapido", []);

        // Act
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();
        IReadOnlyList<EntregaWebhook> entregas = await e.EmitirAsync("alerta", new { });
        reloj.Stop();

        // Assert
        entregas.Should().HaveCount(2);
        entregas.Count(x => x.Entregado).Should().Be(1);
        entregas.Single(x => !x.Entregado).Codigo.Should().Be("fallo");
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Emitir_ConUnSecretoCorrupto_SoloFallaEseDestinoYElSaneadorNoLanza()
    {
        // Arrange
        EmisorWebhooks e = Crear();
        await e.AnadirAsync("http://127.0.0.1/uno", []);
        await e.AnadirAsync("http://127.0.0.1/dos", []);
        string ruta = Path.Combine(Datos, EmisorWebhooks.NombreFichero);
        string json = File.ReadAllText(ruta);
        System.Text.RegularExpressions.Regex patron = new(@"""secretoProtegido""\s*:\s*""[^""]*""", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        System.Text.RegularExpressions.Match primero = patron.Match(json);
        primero.Success.Should().BeTrue();
        File.WriteAllText(ruta, json.Remove(primero.Index, primero.Length).Insert(primero.Index, "\"secretoProtegido\":\"%%no-es-base64%%\""));

        // Act
        Func<IReadOnlyList<string>> secretos = () => e.SecretosEnClaro();
        IReadOnlyList<EntregaWebhook> entregas = await e.EmitirAsync("alerta", new { });

        // Assert
        secretos.Should().NotThrow();
        entregas.Should().HaveCount(2);
        entregas.Count(x => x.Codigo == "destino_invalido").Should().Be(1);
        entregas.Count(x => x.Entregado).Should().Be(1);
    }

    private sealed class ManejadorLento : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/lento")
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed record PeticionRecibida(string Url, string Cuerpo, string Firma, string Marca);

    private sealed class ManejadorFalso : HttpMessageHandler
    {
        public List<PeticionRecibida> Recibidas { get; } = [];

        public Queue<HttpStatusCode>? Respuestas { get; set; }

        public bool SiempreFalla { get; set; }

        public HttpStatusCode CodigoFallo { get; set; } = HttpStatusCode.InternalServerError;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string cuerpo = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Recibidas.Add(new PeticionRecibida(
                request.RequestUri!.ToString(),
                cuerpo,
                request.Headers.TryGetValues(FirmaWebhook.CabeceraFirma, out IEnumerable<string>? f) ? f.First() : string.Empty,
                request.Headers.TryGetValues(FirmaWebhook.CabeceraMarcaTiempo, out IEnumerable<string>? m) ? m.First() : string.Empty));
            HttpStatusCode codigo = SiempreFalla ? CodigoFallo : (Respuestas is { Count: > 0 } ? Respuestas.Dequeue() : HttpStatusCode.OK);
            return new HttpResponseMessage(codigo);
        }
    }
}

public sealed class ModoDemoPlataformaTests : PlataformaBase
{
    private static IServicioModoDemo Simulado()
    {
        Mock<IServicioModoDemo> demo = new();
        demo.Setup(d => d.EsSimulado).Returns(true);
        return demo.Object;
    }

    [Fact]
    public async Task Webhooks_EnDemo_NoEnvianNada()
    {
        int llamadas = 0;
        ManejadorContador manejador = new(() => llamadas++);
        EmisorWebhooks e = new(Datos, CrearProtector(), new HttpClient(manejador), (_, _) => Task.CompletedTask, (_, _) => Task.FromResult(Array.Empty<IPAddress>()), null, null, Simulado());
        await e.AnadirAsync("http://127.0.0.1/hook", []);

        IReadOnlyList<EntregaWebhook> entregas = await e.EmitirAsync("alerta", new { });

        entregas.Should().BeEmpty();
        llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Telemetria_EnDemo_NoEnviaNadaAunqueEsteActivada()
    {
        int llamadas = 0;
        ServicioTelemetria t = new(Datos, new DestinoQueCuenta(() => llamadas++), () => "1.0", null, Simulado());
        await t.ActivarAsync("https://destino-propio.test/x");
        InformeFallo informe = (await t.RegistrarFalloAsync(new InvalidOperationException("x")))!;

        int enviados = await t.EnviarAprobadosAsync([informe.Id]);

        enviados.Should().Be(0);
        llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Actualizaciones_EnDemo_NoComprueban()
    {
        ServicioAjustesPlataforma ajustes = new(Datos);
        ajustes.Guardar(AjustesPlataforma.PorDefecto with { Actualizaciones = new AjustesActualizaciones("avisar", "estable", Raiz, "clave") });
        ServicioActualizaciones s = new(Path.Combine(Raiz, "app"), ajustes, new FuenteActualizacionesAjustes(ajustes), () => "1.0.0", NullLogger<ServicioActualizaciones>.Instance, null, null, Simulado());

        ResultadoComprobacionActualizacion r = await s.ComprobarAsync();

        r.Estado.Should().Be(EstadoComprobacionActualizacion.Desactivada);
    }

    private sealed class ManejadorContador(Action alLlamar) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            alLlamar();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class DestinoQueCuenta(Action alLlamar) : IDestinoTelemetria
    {
        public Task<bool> EnviarAsync(string destino, string cuerpoJson, CancellationToken ct = default)
        {
            alLlamar();
            return Task.FromResult(true);
        }
    }
}
