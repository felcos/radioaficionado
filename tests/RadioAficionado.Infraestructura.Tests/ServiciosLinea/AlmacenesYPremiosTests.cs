using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Infraestructura.Adif;
using RadioAficionado.Infraestructura.ServiciosLinea;

namespace RadioAficionado.Infraestructura.Tests.ServiciosLinea;

/// <summary>Base de las pruebas con fichero: carpeta temporal propia.</summary>
public abstract class PruebaConCarpeta : IDisposable
{
    /// <summary>Carpeta temporal.</summary>
    protected string Carpeta { get; } = Path.Combine(Path.GetTempPath(), "sl-" + Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(Carpeta))
        {
            Directory.Delete(Carpeta, true);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Ruta de un fichero dentro de la carpeta.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Ruta.</returns>
    protected string Ruta(string nombre) => Path.Combine(Carpeta, nombre);
}

/// <summary>Persistencia JSON: configuracion, cache de indicativos, copias y referencias.</summary>
public sealed class AlmacenesJsonTests : PruebaConCarpeta
{
    private static readonly DateTimeOffset _t = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static EntradaCacheIndicativo Entrada(string ind, FuenteServicioLinea f, bool negativa = false, DateTimeOffset? caduca = null) =>
        new(ind, f, negativa ? null : new DatosIndicativo(ind, "Ana", null, "Spain", "IN80", 14, 37, null, null, null, null, "QRZ.com", _t), negativa, _t, caduca ?? _t.AddDays(7));

    [Fact]
    public async Task Configuracion_AlGuardarYReabrir_ConservaLosAjustesSinSecretos()
    {
        // Arrange
        RepositorioConfiguracionServiciosLinea a = new(Ruta("c.json"));
        AjustesServiciosLinea n = a.Actual.Clonar();
        n.Activar(FuenteServicioLinea.Pota, true);
        n.UsuarioQrz = "EA4ABC";
        n.IntervaloSpotsSegundos = 10;

        // Act
        IReadOnlyList<string> avisos = await a.GuardarAsync(n);
        RepositorioConfiguracionServiciosLinea b = new(Ruta("c.json"));

        // Assert
        avisos.Should().Contain("intervalo_spots");
        b.Actual.EstaActiva(FuenteServicioLinea.Pota).Should().BeTrue();
        b.Actual.IntervaloSpotsSegundos.Should().Be(30);
        File.ReadAllText(Ruta("c.json")).Should().NotContainEquivalentOf("password");
    }

    [Fact]
    public void Configuracion_ConFicheroDanado_VuelveAValoresPorDefectoDesactivados()
    {
        // Arrange
        Directory.CreateDirectory(Carpeta);
        File.WriteAllText(Ruta("c.json"), "{esto no es json");

        // Act
        RepositorioConfiguracionServiciosLinea r = new(Ruta("c.json"));

        // Assert
        CatalogoFuentes.Todas.Should().OnlyContain(f => !r.Actual.EstaActiva(f));
    }

    [Fact]
    public async Task Cache_AlGuardarYReabrir_ConservaLasEntradas()
    {
        // Arrange
        CacheIndicativosJson a = new(Ruta("cache.json"));
        await a.GuardarAsync(Entrada("EA4ABC", FuenteServicioLinea.Qrz));

        // Act
        CacheIndicativosJson b = new(Ruta("cache.json"));
        EntradaCacheIndicativo? e = await b.ObtenerAsync("ea4abc", FuenteServicioLinea.Qrz);

        // Assert
        e.Should().NotBeNull();
        e!.Datos!.Nombre.Should().Be("Ana");
    }

    [Fact]
    public async Task Cache_BorrarPorFuente_SoloBorraLasDeEsaFuente()
    {
        // Arrange
        CacheIndicativosJson c = new(Ruta("cache.json"));
        await c.GuardarAsync(Entrada("EA4AAA", FuenteServicioLinea.Qrz));
        await c.GuardarAsync(Entrada("EA4BBB", FuenteServicioLinea.HamQth));

        // Act
        int n = await c.BorrarPorFuenteAsync(FuenteServicioLinea.Qrz);

        // Assert
        n.Should().Be(1);
        (await c.ObtenerAsync("EA4AAA", FuenteServicioLinea.Qrz)).Should().BeNull();
        (await c.ObtenerAsync("EA4BBB", FuenteServicioLinea.HamQth)).Should().NotBeNull();
        File.ReadAllText(Ruta("cache.json")).Should().NotContain("EA4AAA");
    }

    [Fact]
    public async Task Cache_BorrarIndicativoYVaciar_EliminanLosDatos()
    {
        // Arrange
        CacheIndicativosJson c = new(Ruta("cache.json"));
        await c.GuardarAsync(Entrada("EA4AAA", FuenteServicioLinea.Qrz));
        await c.GuardarAsync(Entrada("EA4AAA", FuenteServicioLinea.HamQth));
        await c.GuardarAsync(Entrada("EA4BBB", FuenteServicioLinea.Qrz));

        // Act
        int uno = await c.BorrarIndicativoAsync("ea4aaa");
        int resto = await c.VaciarAsync();

        // Assert
        uno.Should().Be(2);
        resto.Should().Be(1);
    }

    [Fact]
    public async Task Cache_ListarVigentes_ExcluyeNegativasYCaducadas()
    {
        // Arrange
        CacheIndicativosJson c = new(Ruta("cache.json"));
        await c.GuardarAsync(Entrada("EA4AAA", FuenteServicioLinea.Qrz));
        await c.GuardarAsync(Entrada("EA4BBB", FuenteServicioLinea.Qrz, true));
        await c.GuardarAsync(Entrada("EA4CCC", FuenteServicioLinea.Qrz, false, _t.AddDays(-1)));

        // Act
        IReadOnlyList<EntradaCacheIndicativo> v = await c.ListarVigentesAsync(_t, 10);

        // Assert
        v.Select(x => x.Indicativo).Should().Equal("EA4AAA");
    }

    [Fact]
    public async Task Cache_ConFicheroDanado_EmpiezaDeCeroSinFallar()
    {
        // Arrange
        Directory.CreateDirectory(Carpeta);
        File.WriteAllText(Ruta("cache.json"), "[[[");
        CacheIndicativosJson c = new(Ruta("cache.json"));

        // Act
        EntradaCacheIndicativo? e = await c.ObtenerAsync("EA4AAA", FuenteServicioLinea.Qrz);

        // Assert
        e.Should().BeNull();
    }

    [Fact]
    public async Task CopiaLocal_GuardaCargaYBorra()
    {
        // Arrange
        CopiaLocalJson<List<SpotUnificado>> copia = new(Ruta("spots.json"));
        SpotUnificado s = new("W1AW", 14_074_000, "FT8", _t, [OrigenSpot.Cluster, OrigenSpot.Pota], "K-0039", "Parque", null, "FN31", 5400, 290, [NecesidadSpot.ParqueNuevo], "20m");

        // Act
        await copia.GuardarAsync([s], _t);
        (List<SpotUnificado> Datos, DateTimeOffset GuardadoEn)? c = await copia.CargarAsync();
        await copia.BorrarAsync();

        // Assert
        c!.Value.GuardadoEn.Should().Be(_t);
        c.Value.Datos.Single().Should().BeEquivalentTo(s);
        (await copia.CargarAsync()).Should().BeNull();
    }

    [Fact]
    public async Task CopiaLocal_ConCalendarioYEnumeraciones_ViajaIntacto()
    {
        // Arrange
        CopiaLocalJson<List<EntradaCalendarioConcurso>> copia = new(Ruta("cal.json"));
        EntradaCalendarioConcurso e = new("a", "CQ WW", _t, _t.AddDays(2), ["20m"], ["CW"], "https://x.test", "WA7BNM", _t, RadioAficionado.Dominio.Contests.TipoContest.CqWw);

        // Act
        await copia.GuardarAsync([e], _t);
        List<EntradaCalendarioConcurso> leido = (await copia.CargarAsync())!.Value.Datos;

        // Assert
        leido.Single().TipoModoConcurso.Should().Be(RadioAficionado.Dominio.Contests.TipoContest.CqWw);
        leido.Single().Bandas.Should().Equal("20m");
    }

    [Fact]
    public async Task Referencias_UnaPorTipoYContactoYLoManualNoSeSobrescribe()
    {
        // Arrange
        RepositorioReferenciasPremioJson r = new(Ruta("ref.json"));
        Guid qso = Guid.NewGuid();
        await r.GuardarAsync(ReferenciaPremioQso.Crear(qso, TipoReferenciaPremio.Iota, "EU-005", OrigenReferenciaPremio.Manual));

        // Act
        bool consulta = await r.GuardarAsync(ReferenciaPremioQso.Crear(qso, TipoReferenciaPremio.Iota, "EU-006", OrigenReferenciaPremio.Consulta));
        bool otroTipo = await r.GuardarAsync(ReferenciaPremioQso.Crear(qso, TipoReferenciaPremio.ZonaCq, "14", OrigenReferenciaPremio.Consulta));
        RepositorioReferenciasPremioJson reabierto = new(Ruta("ref.json"));
        IReadOnlyList<ReferenciaPremioQso> lista = await reabierto.ListarPorQsoAsync(qso);

        // Assert
        consulta.Should().BeFalse();
        otroTipo.Should().BeTrue();
        lista.Should().HaveCount(2);
        lista.Single(x => x.Tipo == TipoReferenciaPremio.Iota).Valor.Should().Be("EU-005");
        (await reabierto.EliminarAsync(qso, TipoReferenciaPremio.Iota)).Should().BeTrue();
        (await reabierto.ListarPorQsoAsync(qso)).Should().ContainSingle();
    }
}

/// <summary>Motor de premios recargable, catalogo IOTA y ADIF con referencias.</summary>
public sealed class PremiosYAdifTests : PruebaConCarpeta
{
    private static readonly DateTimeOffset _t = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static Qso Contacto(string indicativo, DateTimeOffset fecha) =>
        Qso.Crear(new Indicativo("EA4TEST"), new Indicativo(indicativo), fecha, Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10");

    [Fact]
    public void Motor_SinFicheroLocal_UsaLasDefinicionesIncrustadasNoVerificadas()
    {
        // Arrange
        MotorPremiosRecargable m = new(Ruta("premios.json"), new CatalogoIota(Ruta("iota.json")), new RelojFijo(_t));

        // Act
        IReadOnlyList<DefinicionPremio> d = m.Definiciones;

        // Assert
        d.Select(x => x.Id).Should().BeEquivalentTo(["iota", "wpx", "marathon", "pota_cazador", "sota_cazador"]);
        d.Should().OnlyContain(x => !x.Verificada && x.UrlReglas.StartsWith("https://", StringComparison.Ordinal));
        d.Single(x => x.Id == "marathon").AnioNatural.Should().BeTrue();
    }

    [Fact]
    public void Motor_ConFicheroLocalNuevo_RecargaLasReglasSinReiniciar()
    {
        // Arrange
        MotorPremiosRecargable m = new(Ruta("premios.json"), new CatalogoIota(Ruta("iota.json")), new RelojFijo(_t));
        m.Definiciones.Should().HaveCount(5);
        Directory.CreateDirectory(Carpeta);

        // Act
        File.WriteAllText(Ruta("premios.json"), "{\"premios\":[{\"id\":\"mio\",\"nombre\":\"Mio\",\"version\":3,\"verificada\":true,\"elemento\":\"wpx\",\"umbrales\":[2]}]}");
        File.SetLastWriteTimeUtc(Ruta("premios.json"), DateTime.UtcNow.AddMinutes(1));

        // Assert
        m.Definiciones.Should().ContainSingle().Which.Version.Should().Be(3);
    }

    [Fact]
    public void Motor_ConFicheroLocalInvalido_VuelveALasIncrustadas()
    {
        // Arrange
        Directory.CreateDirectory(Carpeta);
        File.WriteAllText(Ruta("premios.json"), "no es json");
        MotorPremiosRecargable m = new(Ruta("premios.json"), new CatalogoIota(Ruta("iota.json")), new RelojFijo(_t));

        // Assert
        m.Definiciones.Should().HaveCount(5);
    }

    [Fact]
    public void CatalogoIota_ConFicheroLocal_CargaSoloReferenciasValidasYAlimentaLosFaltantes()
    {
        // Arrange
        Directory.CreateDirectory(Carpeta);
        File.WriteAllText(Ruta("iota.json"), "{\"EU-001\":\"Isla A\",\"EU-002\":\"Isla B\",\"mal\":\"x\"}");
        CatalogoIota catalogo = new(Ruta("iota.json"));
        MotorPremiosRecargable m = new(Ruta("premios.json"), catalogo, new RelojFijo(_t));

        // Act
        ProgresoPremio p = m.Calcular("iota", [new ContactoPremio(Guid.NewGuid(), "EA4ABC", _t, "20m", "CW", new Dictionary<TipoReferenciaPremio, string> { [TipoReferenciaPremio.Iota] = "EU-001" })], new HashSet<Guid>())!;

        // Assert
        catalogo.Nombre("EU-001").Should().Be("Isla A");
        catalogo.Referencias().Should().BeEquivalentTo(["EU-001", "EU-002"]);
        p.Total.Should().Be(2);
        p.Faltantes.Should().Equal("EU-002");
    }

    [Fact]
    public void CatalogoIota_SinFichero_NoInventaIslas()
    {
        new CatalogoIota(Ruta("iota.json")).Referencias().Should().BeEmpty();
    }

    [Fact]
    public void Adif_Extraer_LeeIotaZonaParqueYCumbreYRechazaLoInvalidoConMotivo()
    {
        // Arrange
        RegistroAdif r = new();
        r["CALL"] = "EA4ABC";
        r["IOTA"] = "eu-005";
        r["CQZ"] = "14";
        r["POTA_REF"] = "mal, EA-0012";
        r["SOTA_REF"] = "no-vale";

        // Act
        (IReadOnlyList<(TipoReferenciaPremio Tipo, string Valor)> validas, IReadOnlyList<(string Campo, string Valor, string Motivo)> malas) = AdifReferenciasPremio.Extraer(r);

        // Assert
        validas.Should().BeEquivalentTo([(TipoReferenciaPremio.Iota, "EU-005"), (TipoReferenciaPremio.ZonaCq, "14"), (TipoReferenciaPremio.Pota, "EA-0012")]);
        malas.Should().ContainSingle().Which.Should().Be(("SOTA_REF", "no-vale", "formato_sota"));
    }

    [Fact]
    public async Task Adif_Importar_AsociaLasReferenciasALosContactosCoincidentes()
    {
        // Arrange
        Qso q1 = Contacto("EA4ABC", new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero));
        Qso q2 = Contacto("W1AW", new DateTimeOffset(2026, 11, 21, 11, 0, 0, TimeSpan.Zero));
        string adif = "<CALL:6>EA4ABC<QSO_DATE:8>20261120<TIME_ON:6>103000<IOTA:6>EU-031<CQZ:2>14<EOR>\n"
            + "<CALL:4>W1AW<QSO_DATE:8>20261121<TIME_ON:4>1100<POTA_REF:6>K-0039<EOR>\n"
            + "<CALL:5>NOEXI<QSO_DATE:8>20261122<TIME_ON:4>1100<IOTA:6>EU-001<EOR>\n"
            + "<CALL:4>W1AW<QSO_DATE:8>20261121<TIME_ON:4>1100<SOTA_REF:3>mal<EOR>\n";
        RepositorioReferenciasPremioJson repo = new(Ruta("ref.json"));

        // Act
        ResultadoImportacionReferencias r = await AdifReferenciasPremio.ImportarAsync(adif, [q1, q2], repo);

        // Assert
        r.Guardadas.Should().Be(3);
        r.SinContacto.Should().Be(1);
        r.Rechazadas.Should().ContainSingle().Which.Campo.Should().Be("SOTA_REF");
        (await repo.ListarPorQsoAsync(q1.Id)).Select(x => x.Valor).Should().BeEquivalentTo(["EU-031", "14"]);
        (await repo.ListarPorQsoAsync(q2.Id)).Single().Origen.Should().Be(OrigenReferenciaPremio.Adif);
    }

    [Fact]
    public async Task Adif_Importar_NoSobrescribeUnaReferenciaManual()
    {
        // Arrange
        Qso q = Contacto("EA4ABC", new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero));
        RepositorioReferenciasPremioJson repo = new(Ruta("ref.json"));
        await repo.GuardarAsync(ReferenciaPremioQso.Crear(q.Id, TipoReferenciaPremio.Iota, "EU-001", OrigenReferenciaPremio.Manual));

        // Act
        ResultadoImportacionReferencias r = await AdifReferenciasPremio.ImportarAsync("<CALL:6>EA4ABC<QSO_DATE:8>20261120<TIME_ON:4>1030<IOTA:6>EU-999<EOR>", [q], repo);

        // Assert
        r.Guardadas.Should().Be(0);
        (await repo.ListarPorQsoAsync(q.Id)).Single().Valor.Should().Be("EU-001");
    }

    [Fact]
    public void Adif_Exportar_IncluyeLasReferenciasEnSusCamposEstandar()
    {
        // Arrange
        Qso q = Contacto("EA4ABC", new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero));
        List<ReferenciaPremioQso> refs =
        [
            ReferenciaPremioQso.Crear(q.Id, TipoReferenciaPremio.Iota, "EU-031", OrigenReferenciaPremio.Manual),
            ReferenciaPremioQso.Crear(q.Id, TipoReferenciaPremio.ZonaCq, "14", OrigenReferenciaPremio.Manual),
            ReferenciaPremioQso.Crear(q.Id, TipoReferenciaPremio.Pota, "K-0039", OrigenReferenciaPremio.Manual),
            ReferenciaPremioQso.Crear(q.Id, TipoReferenciaPremio.Sota, "G/LD-001", OrigenReferenciaPremio.Manual)
        ];

        // Act
        string adif = AdifReferenciasPremio.Exportar([q], refs);
        RegistroAdif leido = ParserAdif.Parsear(adif).Registros.Single();

        // Assert
        leido["IOTA"].Should().Be("EU-031");
        leido["CQZ"].Should().Be("14");
        leido["POTA_REF"].Should().Be("K-0039");
        leido["SOTA_REF"].Should().Be("G/LD-001");
        leido["CALL"].Should().Be("EA4ABC");
    }

    [Fact]
    public async Task OrigenEnriquecimiento_ConDatosDelServicio_CompletaLocalizadorSoloSiEstabaVacioYGuardaReferencias()
    {
        // Arrange
        Qso vacio = Contacto("EA4ABC", _t.AddDays(-2));
        Qso conLocalizador = Contacto("EA4ABC", _t.AddDays(-1));
        conLocalizador.CompletarLocalizadorSiVacio(new Localizador("JN11"));
        Mock<IRepositorioQso> repo = new();
        repo.Setup(r => r.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ReturnsAsync([vacio, conLocalizador]);
        ServiceCollection servicios = new();
        servicios.AddSingleton(repo.Object);
        using ServiceProvider sp = servicios.BuildServiceProvider();
        RepositorioReferenciasPremioJson refs = new(Ruta("ref.json"));
        OrigenEnriquecimientoLogbook origen = new(sp.GetRequiredService<IServiceScopeFactory>(), refs);
        DatosIndicativo datos = new("EA4ABC", "Ana", null, null, "IN80", 14, 37, "EU-031", null, null, null, "QRZ.com", _t);

        // Act
        await origen.AplicarAsync("EA4ABC", datos);

        // Assert
        vacio.LocalizadorContacto!.Value.Valor.Should().Be("IN80");
        conLocalizador.LocalizadorContacto!.Value.Valor.Should().Be("JN11");
        repo.Verify(r => r.ActualizarAsync(vacio, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.ActualizarAsync(conLocalizador, It.IsAny<CancellationToken>()), Times.Never);
        (await refs.ListarPorQsoAsync(vacio.Id)).Select(x => x.Valor).Should().BeEquivalentTo(["14", "EU-031"]);
        (await refs.ListarPorQsoAsync(vacio.Id)).Should().OnlyContain(x => x.Origen == OrigenReferenciaPremio.Consulta);
    }
}

/// <summary>Webhook y push simulado: sin red real, contenido minimo y URL validada.</summary>
public sealed class PushYWebhookTests
{
    private static readonly DateTimeOffset _t = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static EventoNotificacion Evento() => new(new ReglaNotificacion { Nombre = "r" }, "Alerta W1AW", "W1AW 14074 kHz", "W1AW", 14_074_000, _t);

    private static async Task<(NotificadorWebhook N, ManejadorFalso M, ConfigFija Cfg)> CrearAsync(Func<HttpRequestMessage, HttpResponseMessage>? responder = null, bool activo = true, string? url = "https://ntfy.local/mi-token-secreto")
    {
        ManejadorFalso m = new(responder ?? (_ => ManejadorFalso.Texto("ok")));
        AlmacenMemoria almacen = new();
        if (url is not null)
        {
            await almacen.GuardarAsync(ServicioExterno.Webhook, GestorCredencialesServiciosLinea.CuentaWebhook, GestorCredencialesServiciosLinea.NombreUrlWebhook, url);
        }

        ConfigFija cfg = new();
        cfg.Actual.Activar(FuenteServicioLinea.Webhook, activo);
        RegistroEstadoFuentes estado = new();
        RelojFijo reloj = new(_t);
        LimitadorDeRitmo lim = new(reloj, estado, _ => 100, TimeSpan.Zero);
        EjecutorFuente ej = new(new PuertaDeSalida(cfg), new InterruptorDeCircuito(reloj), lim, estado, reloj);
        return (new NotificadorWebhook(new HttpClient(m), almacen, ej), m, cfg);
    }

    [Fact]
    public async Task Notificar_ConWebhookConfigurado_EnviaElJsonDirectamenteALaDireccionDelUsuario()
    {
        // Arrange
        (NotificadorWebhook n, ManejadorFalso m, _) = await CrearAsync();

        // Act
        bool ok = await n.NotificarAsync(Evento(), false);

        // Assert
        ok.Should().BeTrue();
        m.Direcciones.Single().ToString().Should().Be("https://ntfy.local/mi-token-secreto");
        m.Cuerpos.Single().Should().Contain("W1AW").And.Contain("14074000");
    }

    [Fact]
    public async Task Notificar_ConContenidoMinimo_NoIncluyeIndicativoNiFrecuencia()
    {
        // Arrange
        (NotificadorWebhook n, ManejadorFalso m, _) = await CrearAsync();

        // Act
        await n.NotificarAsync(Evento(), true);

        // Assert
        m.Cuerpos.Single().Should().NotContain("W1AW").And.NotContain("14074").And.Contain("RadioAficionado");
    }

    [Fact]
    public async Task Notificar_ConWebhookDesactivado_NoHaceNingunaPeticion()
    {
        // Arrange
        (NotificadorWebhook n, ManejadorFalso m, _) = await CrearAsync(activo: false);

        // Act
        bool ok = await n.NotificarAsync(Evento(), false);

        // Assert
        ok.Should().BeFalse();
        m.Direcciones.Should().BeEmpty();
    }

    [Fact]
    public async Task Notificar_SinDireccionGuardada_NoHaceNingunaPeticion()
    {
        // Arrange
        (NotificadorWebhook n, ManejadorFalso m, _) = await CrearAsync(url: null);

        // Act
        bool ok = await n.NotificarAsync(Evento(), false);

        // Assert
        ok.Should().BeFalse();
        m.Direcciones.Should().BeEmpty();
    }

    [Fact]
    public async Task Notificar_ConServidorCaido_NoLanzaYDevuelveFalse()
    {
        // Arrange
        (NotificadorWebhook n, _, _) = await CrearAsync(_ => throw new HttpRequestException("caido"));

        // Act
        bool ok = await n.NotificarAsync(Evento(), false);

        // Assert
        ok.Should().BeFalse();
    }

    [Theory]
    [InlineData("https://ntfy.local/x", true)]
    [InlineData("http://192.168.1.5:8080/hook", true)]
    [InlineData("ftp://x.test/a", false)]
    [InlineData("https://user:pass@x.test/a", false)]
    [InlineData("https://x.test/a#frag", false)]
    [InlineData("", false)]
    [InlineData("no-es-url", false)]
    public void Validar_ConDireccion_AceptaSoloHttpOHttpsSinUsuario(string url, bool valida)
    {
        (NotificadorWebhook.Validar(url) is not null).Should().Be(valida);
    }

    [Fact]
    public async Task ProveedorSimulado_RegistraLoQueSeEnviariaSinRed()
    {
        // Arrange
        ProveedorPushSimulado p = new();

        // Act
        bool ok = await p.EnviarAsync("android", "tok", new NotificacionPush("t", null, null));
        p.Habilitado = false;
        bool deshabilitado = await p.EnviarAsync("android", "tok", new NotificacionPush("t", null, null));

        // Assert
        ok.Should().BeTrue();
        deshabilitado.Should().BeFalse();
        p.Enviados.Should().ContainSingle();
        p.Configurado.Should().BeFalse();
    }

    [Fact]
    public void HttpStatus_PruebaDeCodigo()
    {
        ((int)HttpStatusCode.TooManyRequests).Should().Be(429);
    }
}
