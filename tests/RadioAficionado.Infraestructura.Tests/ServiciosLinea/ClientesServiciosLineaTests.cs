using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Infraestructura.ServiciosLinea;

namespace RadioAficionado.Infraestructura.Tests.ServiciosLinea;

/// <summary>Servidor falso local: responde desde una funcion, anota las peticiones y NO abre ninguna conexion de red.</summary>
public sealed class ManejadorFalso : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    /// <summary>Crea el manejador.</summary>
    /// <param name="responder">Respuesta por peticion.</param>
    public ManejadorFalso(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    /// <summary>Direcciones recibidas.</summary>
    public List<Uri> Direcciones { get; } = [];

    /// <summary>Cuerpos recibidos.</summary>
    public List<string> Cuerpos { get; } = [];

    /// <summary>Respuesta de texto.</summary>
    /// <param name="cuerpo">Texto.</param>
    /// <param name="estado">Codigo.</param>
    /// <returns>Respuesta.</returns>
    public static HttpResponseMessage Texto(string cuerpo, HttpStatusCode estado = HttpStatusCode.OK) => new(estado) { Content = new StringContent(cuerpo, Encoding.UTF8, "text/plain") };

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Direcciones.Add(request.RequestUri!);
        Cuerpos.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
        return _responder(request);
    }
}

/// <summary>Almacen de credenciales en memoria.</summary>
public sealed class AlmacenMemoria : IAlmacenCredenciales
{
    private readonly Dictionary<string, string> _d = new();

    /// <inheritdoc />
    public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
    {
        _d[$"{servicio}|{cuenta}|{nombreSecreto}"] = secreto;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) =>
        Task.FromResult(_d.TryGetValue($"{servicio}|{cuenta}|{nombreSecreto}", out string? v) ? v : null);

    /// <inheritdoc />
    public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) =>
        Task.FromResult(_d.Remove($"{servicio}|{cuenta}|{nombreSecreto}"));
}

/// <summary>Configuracion fija.</summary>
public sealed class ConfigFija : IConfiguracionServiciosLinea
{
    /// <summary>Crea la configuracion con usuarios de ejemplo.</summary>
    public ConfigFija()
    {
        Actual = new AjustesServiciosLinea { UsuarioQrz = "EA4ABC", UsuarioHamQth = "EA4ABC" };
        foreach (FuenteServicioLinea f in CatalogoFuentes.Todas)
        {
            Actual.Activar(f, true);
        }
    }

    /// <inheritdoc />
    public AjustesServiciosLinea Actual { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GuardarAsync(AjustesServiciosLinea nueva, CancellationToken ct = default)
    {
        Actual = nueva;
        return Task.FromResult<IReadOnlyList<string>>([]);
    }
}

/// <summary>Cliente de QRZ con servidor falso: sesion, renovacion, errores y que la contrasena solo viaja al servicio propio.</summary>
public sealed class ClienteQrzTests
{
    private const string Password = "S3cr3tPass-123";

    private const string RespuestaLogin = "<?xml version=\"1.0\"?><QRZDatabase version=\"1.34\" xmlns=\"http://xmldata.qrz.com\"><Session><Key>CLAVE123</Key><Count>1</Count></Session></QRZDatabase>";

    private const string RespuestaDatos = "<?xml version=\"1.0\"?><QRZDatabase xmlns=\"http://xmldata.qrz.com\"><Callsign><call>EA4XYZ</call><fname>Ana</fname><name>Lopez</name><addr1>Calle Mayor 1</addr1><addr2>Madrid</addr2><country>Spain</country><grid>IN80dk</grid><cqzone>14</cqzone><ituzone>37</ituzone><email>ana@example.test</email><qslmgr>bureau</qslmgr><state>MD</state></Callsign><Session><Key>CLAVE123</Key></Session></QRZDatabase>";

    private static async Task<(ClienteQrz Cliente, ManejadorFalso Manejador)> CrearAsync(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        ManejadorFalso m = new(responder);
        AlmacenMemoria almacen = new();
        await almacen.GuardarAsync(ServicioExterno.Qrz, "EA4ABC", "password", Password);
        return (new ClienteQrz(new HttpClient(m), almacen, new ConfigFija()), m);
    }

    private static HttpResponseMessage Ruta(HttpRequestMessage r, string datos)
    {
        string q = r.RequestUri!.Query;
        return ManejadorFalso.Texto(q.Contains("username=", StringComparison.Ordinal) ? RespuestaLogin : datos);
    }

    [Fact]
    public async Task Consultar_ConCredencialesCorrectas_IniciaSesionYDevuelveLosDatos()
    {
        // Arrange
        (ClienteQrz c, ManejadorFalso m) = await CrearAsync(r => Ruta(r, RespuestaDatos));

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.Ok);
        r.Datos!.Nombre.Should().Be("Ana Lopez");
        r.Datos.Localidad.Should().Be("Madrid");
        r.Datos.Cuadricula.Should().Be("IN80dk");
        r.Datos.ZonaCq.Should().Be(14);
        r.Datos.Direccion.Should().Be("Calle Mayor 1");
        m.Direcciones.Should().HaveCount(2);
    }

    [Fact]
    public async Task Consultar_ConDosConsultas_ReutilizaLaSesion()
    {
        // Arrange
        (ClienteQrz c, ManejadorFalso m) = await CrearAsync(r => Ruta(r, RespuestaDatos));

        // Act
        await c.ConsultarAsync("EA4XYZ");
        await c.ConsultarAsync("EA4XYZ");

        // Assert
        m.Direcciones.Count(d => d.Query.Contains("username=", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task Consultar_ConSesionCaducada_LaRenuevaUnaVezYReintenta()
    {
        // Arrange
        int lookups = 0;
        (ClienteQrz c, ManejadorFalso m) = await CrearAsync(r =>
        {
            if (r.RequestUri!.Query.Contains("username=", StringComparison.Ordinal))
            {
                return ManejadorFalso.Texto(RespuestaLogin);
            }

            lookups++;
            return lookups == 1 ? ManejadorFalso.Texto("<QRZDatabase><Session><Error>Session Timeout</Error></Session></QRZDatabase>") : ManejadorFalso.Texto(RespuestaDatos);
        });

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.Ok);
        m.Direcciones.Count(d => d.Query.Contains("username=", StringComparison.Ordinal)).Should().Be(2);
    }

    [Fact]
    public async Task Consultar_ConSesionQueSiempreCaduca_NoEntraEnBucle()
    {
        // Arrange
        (ClienteQrz c, ManejadorFalso m) = await CrearAsync(r => r.RequestUri!.Query.Contains("username=", StringComparison.Ordinal)
            ? ManejadorFalso.Texto(RespuestaLogin)
            : ManejadorFalso.Texto("<QRZDatabase><Session><Error>Session Timeout</Error></Session></QRZDatabase>"));

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().NotBe(ResultadoFuente.Ok);
        m.Direcciones.Count.Should().BeLessThanOrEqualTo(4);
    }

    [Fact]
    public async Task Consultar_ConCredencialesRechazadas_DevuelveCredencialesRechazadas()
    {
        // Arrange
        (ClienteQrz c, _) = await CrearAsync(_ => ManejadorFalso.Texto("<QRZDatabase><Session><Error>Username/password incorrect </Error></Session></QRZDatabase>"));

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.CredencialesRechazadas);
    }

    [Fact]
    public async Task Consultar_ConIndicativoQueNoExiste_DevuelveNoEncontrado()
    {
        // Arrange
        (ClienteQrz c, _) = await CrearAsync(r => Ruta(r, "<QRZDatabase><Session><Error>Not found: EA4XYZ</Error><Key>CLAVE123</Key></Session></QRZDatabase>"));

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.NoEncontrado);
    }

    [Theory]
    [InlineData("esto no es xml")]
    [InlineData("<html><body>Mantenimiento</body></html>")]
    [InlineData("")]
    public async Task Consultar_ConFormatoNoReconocido_FallaDeFormaControlada(string cuerpo)
    {
        // Arrange
        (ClienteQrz c, _) = await CrearAsync(_ => ManejadorFalso.Texto(cuerpo));

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.FormatoNoReconocido);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, ResultadoFuente.Limitado)]
    [InlineData(HttpStatusCode.InternalServerError, ResultadoFuente.SinRespuesta)]
    [InlineData(HttpStatusCode.Unauthorized, ResultadoFuente.CredencialesRechazadas)]
    public async Task Consultar_ConErrorHttp_LoTraduceSinLanzar(HttpStatusCode estado, ResultadoFuente esperado)
    {
        // Arrange
        (ClienteQrz c, _) = await CrearAsync(_ => ManejadorFalso.Texto("x", estado));

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(esperado);
    }

    [Fact]
    public async Task Consultar_ConAvisoDeLimite_DevuelveLaEsperaIndicadaPorElServicio()
    {
        // Arrange
        (ClienteQrz c, _) = await CrearAsync(_ =>
        {
            HttpResponseMessage resp = ManejadorFalso.Texto("x", HttpStatusCode.TooManyRequests);
            resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(90));
            return resp;
        });

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.EsperaSugerida.Should().Be(TimeSpan.FromSeconds(90));
    }

    [Fact]
    public async Task Consultar_ConServidorQueNoResponde_DevuelveSinRespuestaSinLanzar()
    {
        // Arrange
        ManejadorFalso m = new(_ => throw new HttpRequestException("conexion rechazada a https://xmldata.qrz.com/?password=" + Password));
        AlmacenMemoria almacen = new();
        await almacen.GuardarAsync(ServicioExterno.Qrz, "EA4ABC", "password", Password);
        ClienteQrz c = new(new HttpClient(m), almacen, new ConfigFija());

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.SinRespuesta);
        (r.Mensaje ?? string.Empty).Should().NotContain(Password);
    }

    [Fact]
    public async Task Consultar_SinCredencialesGuardadas_NoHacePeticiones()
    {
        // Arrange
        ManejadorFalso m = new(_ => ManejadorFalso.Texto(RespuestaLogin));
        ClienteQrz c = new(new HttpClient(m), new AlmacenMemoria(), new ConfigFija());

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.NoDisponible);
        m.Direcciones.Should().BeEmpty();
    }

    [Fact]
    public async Task Consultar_LaContrasenaSoloSaleHaciaElServicioDeQrz()
    {
        // Arrange
        (ClienteQrz c, ManejadorFalso m) = await CrearAsync(r => Ruta(r, RespuestaDatos));

        // Act
        await c.ConsultarAsync("EA4XYZ");

        // Assert
        m.Direcciones.Should().OnlyContain(d => d.Host == "xmldata.qrz.com" && d.Scheme == "https");
        m.Direcciones.Where(d => d.OriginalString.Contains(Password, StringComparison.Ordinal)).Should().OnlyContain(d => d.Query.Contains("username=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Probar_ConCredencialesCorrectas_DevuelveOk()
    {
        // Arrange
        (ClienteQrz c, _) = await CrearAsync(r => Ruta(r, RespuestaDatos));

        // Act
        RespuestaFuente<string> r = await c.ProbarAsync();

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.Ok);
    }

    [Fact]
    public async Task CerrarSesion_ForzarUnNuevoInicioDeSesion()
    {
        // Arrange
        (ClienteQrz c, ManejadorFalso m) = await CrearAsync(r => Ruta(r, RespuestaDatos));
        await c.ConsultarAsync("EA4XYZ");

        // Act
        c.CerrarSesion();
        await c.ConsultarAsync("EA4XYZ");

        // Assert
        m.Direcciones.Count(d => d.Query.Contains("username=", StringComparison.Ordinal)).Should().Be(2);
    }

    [Fact]
    public void Interpretar_ConHoraDelServidor_NoDependeDelEspacioDeNombres()
    {
        // Act
        (ResultadoFuente res, DatosIndicativo? datos, _, string? clave) = ClienteQrz.Interpretar(RespuestaDatos, "EA4XYZ", DateTimeOffset.UnixEpoch);

        // Assert
        res.Should().Be(ResultadoFuente.Ok);
        datos!.Correo.Should().Be("ana@example.test");
        clave.Should().Be("CLAVE123");
    }
}

/// <summary>Cliente de HamQTH con servidor falso.</summary>
public sealed class ClienteHamQthTests
{
    private const string Login = "<?xml version=\"1.0\"?><HamQTH version=\"2.8\" xmlns=\"https://www.hamqth.com\"><session><session_id>ID777</session_id></session></HamQTH>";

    private const string Datos = "<?xml version=\"1.0\"?><HamQTH xmlns=\"https://www.hamqth.com\"><search><callsign>EA4XYZ</callsign><nick>Ana</nick><adr_name>Ana Lopez</adr_name><adr_city>Madrid</adr_city><country>Spain</country><grid>IN80dk</grid><itu>37</itu><cq>14</cq><qsl_via>via bureau</qsl_via><iota>EU-031</iota><adr_street1>Calle 1</adr_street1><email>a@b.test</email></search></HamQTH>";

    private static async Task<(ClienteHamQth Cliente, ManejadorFalso Manejador)> CrearAsync(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        ManejadorFalso m = new(responder);
        AlmacenMemoria almacen = new();
        await almacen.GuardarAsync(ServicioExterno.HamQth, "EA4ABC", "password", "clave-ham");
        return (new ClienteHamQth(new HttpClient(m), almacen, new ConfigFija()), m);
    }

    [Fact]
    public async Task Consultar_ConCredencialesCorrectas_DevuelveLosDatos()
    {
        // Arrange
        (ClienteHamQth c, ManejadorFalso m) = await CrearAsync(r => ManejadorFalso.Texto(r.RequestUri!.Query.Contains("u=", StringComparison.Ordinal) ? Login : Datos));

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.Ok);
        r.Datos!.Nombre.Should().Be("Ana Lopez");
        r.Datos.Isla.Should().Be("EU-031");
        r.Datos.ZonaItu.Should().Be(37);
        m.Direcciones.Should().OnlyContain(d => d.Host == "www.hamqth.com");
    }

    [Theory]
    [InlineData("<HamQTH><session><error>Wrong user name or password</error></session></HamQTH>", ResultadoFuente.CredencialesRechazadas)]
    [InlineData("<HamQTH><session><error>Callsign not found</error></session></HamQTH>", ResultadoFuente.NoEncontrado)]
    [InlineData("<otra/>", ResultadoFuente.FormatoNoReconocido)]
    [InlineData("basura", ResultadoFuente.FormatoNoReconocido)]
    public async Task Consultar_ConRespuestasDeError_LasTraduce(string cuerpo, ResultadoFuente esperado)
    {
        // Arrange
        (ClienteHamQth c, _) = await CrearAsync(r => ManejadorFalso.Texto(r.RequestUri!.Query.Contains("u=", StringComparison.Ordinal) ? Login : cuerpo));
        if (esperado == ResultadoFuente.CredencialesRechazadas || esperado == ResultadoFuente.FormatoNoReconocido)
        {
            (c, _) = await CrearAsync(_ => ManejadorFalso.Texto(cuerpo));
        }

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(esperado);
    }

    [Fact]
    public async Task Consultar_ConSesionCaducada_LaRenuevaUnaVez()
    {
        // Arrange
        int n = 0;
        (ClienteHamQth c, ManejadorFalso m) = await CrearAsync(r =>
        {
            if (r.RequestUri!.Query.Contains("u=", StringComparison.Ordinal))
            {
                return ManejadorFalso.Texto(Login);
            }

            n++;
            return ManejadorFalso.Texto(n == 1 ? "<HamQTH><session><error>Session does not exist or expired</error></session></HamQTH>" : Datos);
        });

        // Act
        RespuestaFuente<DatosIndicativo> r = await c.ConsultarAsync("EA4XYZ");

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.Ok);
        m.Direcciones.Count(d => d.Query.Contains("u=", StringComparison.Ordinal)).Should().Be(2);
    }
}

/// <summary>Calendario, POTA y SOTA con muestras locales.</summary>
public sealed class ClientesCalendarioYSpotsTests
{
    private static readonly DateTimeOffset _hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private const string Rss = "<?xml version=\"1.0\"?><rss version=\"2.0\"><channel><title>Contest Calendar</title>"
        + "<item><title>CQ WW DX Contest, CW</title><link>https://www.contestcalendar.com/contestcal.php?x=1</link><description>0000Z, Nov 28 to 2359Z, Nov 29</description></item>"
        + "<item><title>Concurso de un dia</title><link>http://inseguro.test/x</link><description>1200Z-1400Z, Dec 6</description></item>"
        + "<item><title>Sin fechas</title><link>https://x.test</link><description>texto sin fechas</description></item>"
        + "</channel></rss>";

    [Fact]
    public void Rss_ConConcursos_LeeInicioYFinEnUtcYSoloEnlacesHttps()
    {
        // Act
        (bool valido, IReadOnlyList<EntradaCalendarioConcurso> e) = ClienteCalendarioWa7bnm.Interpretar(Rss, _hoy);

        // Assert
        valido.Should().BeTrue();
        e.Should().HaveCount(2);
        e[0].InicioUtc.Should().Be(new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero));
        e[0].FinUtc.Should().Be(new DateTimeOffset(2026, 11, 29, 23, 59, 0, TimeSpan.Zero));
        e[0].UrlReglas.Should().StartWith("https://");
        e[1].InicioUtc.Should().Be(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        e[1].FinUtc.Should().Be(new DateTimeOffset(2026, 12, 6, 14, 0, 0, TimeSpan.Zero));
        e[1].UrlReglas.Should().BeNull();
        e.Select(x => x.Id).Should().OnlyHaveUniqueItems();
        e[0].Fuente.Should().Contain("WA7BNM");
    }

    [Fact]
    public void Rss_ConFinDeAnoYConcursoEnEnero_AsumeElAnoSiguiente()
    {
        // Arrange
        const string rss = "<rss><channel><item><title>Concurso de enero</title><link>https://x.test</link><description>0000Z, Jan 10 to 2359Z, Jan 11</description></item></channel></rss>";

        // Act
        (_, IReadOnlyList<EntradaCalendarioConcurso> e) = ClienteCalendarioWa7bnm.Interpretar(rss, new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero));

        // Assert
        e.Single().InicioUtc.Year.Should().Be(2027);
    }

    [Theory]
    [InlineData("no es xml")]
    [InlineData("<html><body/></html>")]
    [InlineData("")]
    public void Rss_ConFormatoDesconocido_NoEsValido(string texto)
    {
        ClienteCalendarioWa7bnm.Interpretar(texto, _hoy).Valido.Should().BeFalse();
    }

    [Fact]
    public void Rss_ConEntidadExternaXml_NoLaResuelve()
    {
        // Arrange
        const string malicioso = "<?xml version=\"1.0\"?><!DOCTYPE rss [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><rss><channel><item><title>&x;</title></item></channel></rss>";

        // Act
        (bool valido, _) = ClienteCalendarioWa7bnm.Interpretar(malicioso, _hoy);

        // Assert
        valido.Should().BeFalse();
    }

    [Fact]
    public async Task Calendario_ConServidorFalso_DevuelveLasEntradas()
    {
        // Arrange
        ManejadorFalso m = new(_ => ManejadorFalso.Texto(Rss));
        ClienteCalendarioWa7bnm c = new(new HttpClient(m), new RelojFijo(_hoy));

        // Act
        RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> r = await c.ObtenerAsync();

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.Ok);
        r.Datos.Should().HaveCount(2);
        m.Direcciones.Single().ToString().Should().Be(ClienteCalendarioWa7bnm.Url);
    }

    [Fact]
    public async Task Calendario_ConFormatoCambiado_FallaDeFormaControlada()
    {
        // Arrange
        ClienteCalendarioWa7bnm c = new(new HttpClient(new ManejadorFalso(_ => ManejadorFalso.Texto("<html/>"))), new RelojFijo(_hoy));

        // Act
        RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> r = await c.ObtenerAsync();

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.FormatoNoReconocido);
    }

    [Fact]
    public void Ics_ConEventosUtc_LosLee()
    {
        // Arrange
        const string ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nSUMMARY:CQ WPX\\, SSB\r\nDTSTART:20261128T000000Z\r\nDTEND:20261129T235900Z\r\nURL:https://x.test/r\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";

        // Act
        IReadOnlyList<EntradaCalendarioConcurso>? e = ClienteCalendarioIcs.Interpretar(ics, "x.test", _hoy);

        // Assert
        e.Should().ContainSingle().Which.Nombre.Should().Be("CQ WPX, SSB");
        e![0].FinUtc.Should().Be(new DateTimeOffset(2026, 11, 29, 23, 59, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Ics_RoundTripConElGenerador_ConservaLosConcursos()
    {
        // Arrange
        EntradaCalendarioConcurso original = new("a", "CQ WW; CW, prueba", new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero), [], [], "https://example.test/r", "x", _hoy, null);

        // Act
        IReadOnlyList<EntradaCalendarioConcurso> leidas = ClienteCalendarioIcs.Interpretar(GeneradorIcalendario.Generar([original], _hoy), "x", _hoy)!;

        // Assert
        leidas.Single().InicioUtc.Should().Be(original.InicioUtc);
        leidas.Single().FinUtc.Should().Be(original.FinUtc);
    }

    [Theory]
    [InlineData("https://example.test/calendario.ics", true)]
    [InlineData("http://example.test/calendario.ics", false)]
    [InlineData("https://user:pass@example.test/c.ics", false)]
    [InlineData("https://example.test/c.ics?token=1", false)]
    [InlineData("", false)]
    [InlineData("no-es-url", false)]
    public void Ics_ValidarDireccionAlternativa_ExigeHttpsSinCredenciales(string url, bool valida)
    {
        (ClienteCalendarioIcs.Validar(url) is not null).Should().Be(valida);
    }

    [Fact]
    public async Task Ics_SinDireccionConfigurada_NoHacePeticiones()
    {
        // Arrange
        ManejadorFalso m = new(_ => ManejadorFalso.Texto("x"));
        ClienteCalendarioIcs c = new(new HttpClient(m), new ConfigFija(), new RelojFijo(_hoy));

        // Act
        RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> r = await c.ObtenerAsync();

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.NoDisponible);
        m.Direcciones.Should().BeEmpty();
    }

    private const string Pota = "[{\"spotId\":1,\"activator\":\"w1aw\",\"frequency\":\"14074\",\"mode\":\"FT8\",\"reference\":\"k-0039\",\"name\":\"Parque Uno\",\"spotTime\":\"2026-11-26T11:55:00\",\"grid6\":\"FN31pr\",\"comments\":\"fuerte\"},"
        + "{\"activator\":\"EA4ABC\",\"frequency\":7030.5,\"mode\":\"CW\",\"reference\":\"EA-0012\",\"spotTime\":\"2026-11-26T11:50:00Z\"},"
        + "{\"activator\":\"sin-frecuencia\",\"reference\":\"K-1\",\"spotTime\":\"2026-11-26T11:50:00\"}]";

    [Fact]
    public void Pota_ConSpots_LosLeeEnUtcYDescartaLosIncompletos()
    {
        // Act
        IReadOnlyList<SpotActivacion>? s = ClientePotaSpots.Interpretar(Pota);

        // Assert
        s.Should().HaveCount(2);
        s![0].Activador.Should().Be("W1AW");
        s[0].Referencia.Should().Be("K-0039");
        s[0].FrecuenciaHz.Should().Be(14_074_000);
        s[0].Hora.Should().Be(new DateTimeOffset(2026, 11, 26, 11, 55, 0, TimeSpan.Zero));
        s[0].Localizador.Should().Be("FN31pr");
        s[1].FrecuenciaHz.Should().Be(7_030_500);
    }

    [Theory]
    [InlineData("{\"no\":\"lista\"}")]
    [InlineData("<html/>")]
    [InlineData("")]
    public void Pota_ConFormatoDesconocido_DevuelveNulo(string json)
    {
        ClientePotaSpots.Interpretar(json).Should().BeNull();
    }

    private const string Sota = "[{\"id\":1,\"timeStamp\":\"2026-11-26T11:58:00\",\"activatorCallsign\":\"g4abc\",\"associationCode\":\"G\",\"summitCode\":\"LD-001\",\"frequency\":\"14.285\",\"mode\":\"SSB\",\"summitDetails\":\"Scafell Pike, 978m, 10 points\",\"comments\":\"QSY\"},"
        + "{\"timeStamp\":\"x\",\"activatorCallsign\":\"mal\",\"associationCode\":\"G\",\"summitCode\":\"LD-002\",\"frequency\":\"14.0\"}]";

    [Fact]
    public void Sota_ConSpots_ConvierteMegahercios()
    {
        // Act
        IReadOnlyList<SpotActivacion>? s = ClienteSotaSpots.Interpretar(Sota);

        // Assert
        s.Should().ContainSingle();
        s![0].Referencia.Should().Be("G/LD-001");
        s[0].FrecuenciaHz.Should().Be(14_285_000);
        s[0].Programa.Should().Be(OrigenSpot.Sota);
    }

    [Fact]
    public async Task PotaYSota_ConServidorFalso_UsanSuDireccionFija()
    {
        // Arrange
        ManejadorFalso mp = new(_ => ManejadorFalso.Texto(Pota));
        ManejadorFalso ms = new(_ => ManejadorFalso.Texto(Sota));

        // Act
        RespuestaFuente<IReadOnlyList<SpotActivacion>> rp = await new ClientePotaSpots(new HttpClient(mp)).ObtenerAsync();
        RespuestaFuente<IReadOnlyList<SpotActivacion>> rs = await new ClienteSotaSpots(new HttpClient(ms)).ObtenerAsync();

        // Assert
        rp.Datos.Should().HaveCount(2);
        rs.Datos.Should().HaveCount(1);
        mp.Direcciones.Single().Host.Should().Be("api.pota.app");
        ms.Direcciones.Single().Host.Should().Be("api2.sota.org.uk");
    }

    [Fact]
    public async Task Spots_ConServidorCaido_DevuelveSinRespuestaSinLanzar()
    {
        // Arrange
        ClientePotaSpots c = new(new HttpClient(new ManejadorFalso(_ => throw new HttpRequestException("caido"))));

        // Act
        RespuestaFuente<IReadOnlyList<SpotActivacion>> r = await c.ObtenerAsync();

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.SinRespuesta);
    }

    [Fact]
    public async Task Spots_ConUserAgentSinDatosPersonales_IdentificaAlaApp()
    {
        // Arrange
        string? ua = null;
        ManejadorFalso m = new(r =>
        {
            ua = r.Headers.UserAgent.ToString();
            return ManejadorFalso.Texto("[]");
        });

        // Act
        await new ClientePotaSpots(new HttpClient(m)).ObtenerAsync();

        // Assert
        ua.Should().Be("RadioAficionado/1.0");
    }
}

/// <summary>Reloj fijo.</summary>
public sealed class RelojFijo : TimeProvider
{
    private readonly DateTimeOffset _t;

    /// <summary>Crea el reloj.</summary>
    /// <param name="t">Hora.</param>
    public RelojFijo(DateTimeOffset t)
    {
        _t = t;
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _t;
}

/// <summary>Capturador de registros: guarda cada mensaje para comprobar que no hay credenciales (Art. 6).</summary>
public sealed class ProveedorRegistrosCaptura : ILoggerProvider
{
    /// <summary>Mensajes registrados.</summary>
    public List<string> Mensajes { get; } = [];

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Captura(this);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Captura : ILogger
    {
        private readonly ProveedorRegistrosCaptura _p;

        public Captura(ProveedorRegistrosCaptura p)
        {
            _p = p;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_p.Mensajes)
            {
                _p.Mensajes.Add(formatter(state, exception) + (exception?.ToString() ?? string.Empty));
            }
        }
    }
}

/// <summary>Registro en DI: ningun registro contiene contrasenas ni direcciones con credenciales (Art. 6) y todo arranca desactivado.</summary>
public sealed class RegistroServiciosLineaTests : IDisposable
{
    private const string Password = "Cl4ve-MUY-secreta-987";
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "sl-" + Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    [Fact]
    public async Task ConsultaCompleta_ConContrasenaEnLaPeticion_NingunRegistroNiFicheroLaContiene()
    {
        // Arrange: servidor falso en lugar de la red, con los registradores de peticiones de .NET activos en el contenedor
        ProveedorRegistrosCaptura captura = new();
        ManejadorFalso falso = new(r => ManejadorFalso.Texto(r.RequestUri!.Query.Contains("username=", StringComparison.Ordinal)
            ? "<QRZDatabase><Session><Key>CLAVE-SESION-777</Key></Session></QRZDatabase>"
            : "<QRZDatabase><Callsign><call>EA4XYZ</call><fname>Ana</fname><grid>IN80</grid></Callsign></QRZDatabase>"));
        ServiceCollection servicios = new();
        servicios.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(captura));
        servicios.AgregarServiciosEnLinea(_carpeta);
        servicios.AddHttpClient("sl-qrz").ConfigurePrimaryHttpMessageHandler(() => falso);
        servicios.AddSingleton<IAlmacenCredenciales, AlmacenMemoria>();
        await using ServiceProvider sp = servicios.BuildServiceProvider();
        IConfiguracionServiciosLinea cfg = sp.GetRequiredService<IConfiguracionServiciosLinea>();
        AjustesServiciosLinea nueva = cfg.Actual.Clonar();
        nueva.Activar(FuenteServicioLinea.Qrz, true);
        await cfg.GuardarAsync(nueva);
        GestorCredencialesServiciosLinea gestor = sp.GetRequiredService<GestorCredencialesServiciosLinea>();
        await gestor.GuardarAsync(FuenteServicioLinea.Qrz, "EA4ABC", Password);

        // Act
        ResultadoConsultaIndicativo r = await sp.GetRequiredService<IConsultaIndicativos>().ConsultarAsync("EA4XYZ");

        // Assert
        r.FuenteUsada.Should().Be("QRZ.com");
        falso.Direcciones.Should().NotBeEmpty();
        captura.Mensajes.Should().NotContain(m => m.Contains(Password, StringComparison.Ordinal) || m.Contains("CLAVE-SESION-777", StringComparison.Ordinal) || m.Contains("password=", StringComparison.OrdinalIgnoreCase));
        foreach (string f in Directory.EnumerateFiles(_carpeta, "*", SearchOption.AllDirectories))
        {
            File.ReadAllText(f).Should().NotContain(Password, "ninguna contrasena debe quedar en ficheros legibles: " + Path.GetFileName(f));
        }
    }

    [Fact]
    public void Arranque_SinConfiguracionPrevia_TodasLasFuentesEstanDesactivadas()
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarServiciosEnLinea(_carpeta);
        using ServiceProvider sp = servicios.BuildServiceProvider();

        // Act
        AjustesServiciosLinea c = sp.GetRequiredService<IConfiguracionServiciosLinea>().Actual;

        // Assert
        CatalogoFuentes.Todas.Should().OnlyContain(f => !c.EstaActiva(f));
        sp.GetServices<IFuenteIndicativos>().Should().HaveCount(2);
        sp.GetServices<IClienteCalendarioConcursos>().Should().HaveCount(2);
        sp.GetServices<IFuenteSpotsActivaciones>().Should().HaveCount(2);
        sp.GetServices<INotificador>().Select(n => n.Canal).Should().BeEquivalentTo([CanalAlerta.Pantalla, CanalAlerta.Sonido, CanalAlerta.Escritorio, CanalAlerta.Movil, CanalAlerta.Webhook]);
    }

    [Fact]
    public async Task ConConfiguracionPorDefecto_ConsultarYActualizar_NoHacenNingunaPeticion()
    {
        // Arrange
        ManejadorFalso falso = new(_ => ManejadorFalso.Texto("x"));
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarServiciosEnLinea(_carpeta);
        foreach (string n in new[] { "sl-qrz", "sl-hamqth", "sl-calendario", "sl-calendario-ics", "sl-pota", "sl-sota", "sl-webhook" })
        {
            servicios.AddHttpClient(n).ConfigurePrimaryHttpMessageHandler(() => falso);
        }

        await using ServiceProvider sp = servicios.BuildServiceProvider();

        // Act
        await sp.GetRequiredService<IConsultaIndicativos>().ConsultarAsync("EA4XYZ");
        await sp.GetRequiredService<ServicioCalendarioConcursos>().ActualizarAsync(true);
        await sp.GetRequiredService<ServicioSpotsUnificados>().ActualizarAsync();

        // Assert
        falso.Direcciones.Should().BeEmpty();
    }
}
