using FluentAssertions;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.Tests.ServiciosLinea;

/// <summary>Cadena de indicativos, cache, modo estricto, limites, privacidad y autocompletado (solo servidores falsos locales).</summary>
public sealed class ConsultaIndicativosTests
{
    [Fact]
    public async Task Consultar_ConPrimerServicioCorrecto_DevuelveSusDatosYLaFuente()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        FuenteIndicativosFalsa ham = FuenteIndicativosFalsa.Con(FuenteServicioLinea.HamQth);
        BancoServiciosLinea b = new([qrz, ham]);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("ea4abc");

        // Assert
        r.Estado.Should().Be(EstadoConsultaIndicativo.Encontrado);
        r.FuenteUsada.Should().Be("QRZ.com");
        r.Datos!.Nombre.Should().Be("Ana");
        ham.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Consultar_ConPrimerServicioCaido_UsaElSiguienteEIndicaLaFuente()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Sin(FuenteServicioLinea.Qrz, ResultadoFuente.SinRespuesta);
        FuenteIndicativosFalsa ham = FuenteIndicativosFalsa.Con(FuenteServicioLinea.HamQth, "Luis");
        BancoServiciosLinea b = new([qrz, ham]);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        r.FuenteUsada.Should().Be("HamQTH");
        r.Datos!.Nombre.Should().Be("Luis");
    }

    [Fact]
    public async Task Consultar_ConServicioLentoDeMasDeCincoSegundos_PasaAlSiguiente()
    {
        // Arrange
        FuenteIndicativosFalsa lento = new(FuenteServicioLinea.Qrz, async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
            return RespuestaFuente<DatosIndicativo>.Sin(ResultadoFuente.SinRespuesta);
        });
        FuenteIndicativosFalsa ham = FuenteIndicativosFalsa.Con(FuenteServicioLinea.HamQth, "Luis");
        BancoServiciosLinea b = new([lento, ham]);

        // Act
        DateTime inicio = DateTime.UtcNow;
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        (DateTime.UtcNow - inicio).Should().BeLessThan(TimeSpan.FromSeconds(6.5));
        r.FuenteUsada.Should().Be("HamQTH");
    }

    [Fact]
    public async Task Consultar_ConNingunServicioDisponible_DevuelveDatosDelPrefijoMarcadosComoAproximados()
    {
        // Arrange
        BancoServiciosLinea b = new([FuenteIndicativosFalsa.Sin(FuenteServicioLinea.Qrz, ResultadoFuente.SinRespuesta), FuenteIndicativosFalsa.Sin(FuenteServicioLinea.HamQth, ResultadoFuente.SinRespuesta)]);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        r.Estado.Should().Be(EstadoConsultaIndicativo.Aproximado);
        r.Datos!.Aproximado.Should().BeTrue();
        r.Datos.Pais.Should().NotBeNullOrWhiteSpace();
        r.FuenteUsada.Should().Be("Prefijo");
        r.Motivo.Should().Be(MotivoDegradacion.SinConexion);
    }

    [Fact]
    public async Task Consultar_ConIndicativoRepetidoDentroDeLaCaducidad_RespondeDeCacheSinPeticionExterna()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz]);
        await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromDays(3));

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        r.DeCache.Should().BeTrue();
        qrz.Llamadas.Should().Be(1);
    }

    [Fact]
    public async Task Consultar_ConCacheCaducada_VuelveAConsultar()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz]);
        await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromDays(8));

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        r.DeCache.Should().BeFalse();
        qrz.Llamadas.Should().Be(2);
    }

    [Fact]
    public async Task Consultar_ConModoEstricto_NoGuardaNadaEnCache()
    {
        // Arrange
        AjustesServiciosLinea c = new() { ModoEstrictoCache = true };
        c.Activar(FuenteServicioLinea.Qrz, true);
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz], c);

        // Act
        await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromSeconds(2));
        await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        b.Cache.Todas.Should().BeEmpty();
        qrz.Llamadas.Should().Be(2);
    }

    [Fact]
    public async Task Consultar_ConNoEncontrado_GuardaEntradaNegativaDeUnDia()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Sin(FuenteServicioLinea.Qrz, ResultadoFuente.NoEncontrado);
        BancoServiciosLinea b = new([qrz]);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromHours(2));
        await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        r.Motivo.Should().Be(MotivoDegradacion.NoEncontradoEnServicios);
        b.Cache.Todas.Should().ContainSingle().Which.EsNegativo.Should().BeTrue();
        qrz.Llamadas.Should().Be(1);
        b.Cache.Todas.Single().CaducaEn.Should().Be(b.Cache.Todas.Single().ObtenidoEn.AddDays(1));
    }

    [Fact]
    public async Task Consultar_ConCredencialesRechazadas_NoReintentaEnBucle()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Sin(FuenteServicioLinea.Qrz, ResultadoFuente.CredencialesRechazadas);
        BancoServiciosLinea b = new([qrz]);

        // Act
        ResultadoConsultaIndicativo primera = await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromSeconds(5));
        ResultadoConsultaIndicativo segunda = await b.Servicio.ConsultarAsync("EA4XYZ");

        // Assert
        qrz.Llamadas.Should().Be(1);
        primera.Motivo.Should().Be(MotivoDegradacion.CredencialesRechazadas);
        segunda.Motivo.Should().Be(MotivoDegradacion.CredencialesRechazadas);
    }

    [Fact]
    public async Task Consultar_TrasGuardarCredencialesNuevas_VuelveAIntentar()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Sin(FuenteServicioLinea.Qrz, ResultadoFuente.CredencialesRechazadas);
        BancoServiciosLinea b = new([qrz]);
        await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromSeconds(5));

        // Act
        b.Servicio.LimpiarBloqueoCredenciales(FuenteServicioLinea.Qrz);
        await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        qrz.Llamadas.Should().Be(2);
    }

    [Fact]
    public async Task Consultar_AlLlegarAlTopeDiario_UsaSoloCacheYPrefijoYAvisaDelReinicio()
    {
        // Arrange
        AjustesServiciosLinea c = new();
        c.Activar(FuenteServicioLinea.Qrz, true);
        c.Fuentes["Qrz"].TopeDiario = 2;
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz], c);
        await b.Servicio.ConsultarAsync("EA4AAA");
        b.Reloj.Avanzar(TimeSpan.FromSeconds(2));
        await b.Servicio.ConsultarAsync("EA4BBB");
        b.Reloj.Avanzar(TimeSpan.FromSeconds(2));

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4CCC");
        ResultadoConsultaIndicativo deCache = await b.Servicio.ConsultarAsync("EA4AAA");

        // Assert
        qrz.Llamadas.Should().Be(2);
        r.Motivo.Should().Be(MotivoDegradacion.LimiteAlcanzado);
        r.Estado.Should().Be(EstadoConsultaIndicativo.Aproximado);
        r.ReinicioEn.Should().NotBeNull();
        deCache.DeCache.Should().BeTrue();
    }

    [Fact]
    public async Task Consultar_ConIndicativoConSufijo_ConsultaElBaseYAvisa()
    {
        // Arrange
        string? consultado = null;
        FuenteIndicativosFalsa qrz = new(FuenteServicioLinea.Qrz, (i, _) =>
        {
            consultado = i;
            return Task.FromResult(new RespuestaFuente<DatosIndicativo>(ResultadoFuente.Ok, new DatosIndicativo(i, "Ana", null, null, null, null, null, null, null, null, null, "x", DateTimeOffset.UnixEpoch)));
        });
        BancoServiciosLinea b = new([qrz]);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC/P");

        // Assert
        consultado.Should().Be("EA4ABC");
        r.Avisos.Should().Contain("indicativo_con_sufijo");
    }

    [Theory]
    [InlineData("EA4ABC/P", "EA4ABC", true)]
    [InlineData("EA/W1AW", "W1AW", true)]
    [InlineData("W1AW/KH6", "W1AW", true)]
    [InlineData("DL/EA4XYZ/P", "EA4XYZ", true)]
    [InlineData("w1aw", "W1AW", false)]
    public void Normalizar_ConIndicativoValido_DevuelveElBase(string texto, string esperado, bool conSufijo)
    {
        // Act
        (bool valido, string baseCall, bool sufijo) = ServicioConsultaIndicativos.Normalizar(texto);

        // Assert
        valido.Should().BeTrue();
        baseCall.Should().Be(esperado);
        sufijo.Should().Be(conSufijo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("AB")]
    [InlineData("EA4 ABC")]
    [InlineData("EA4ABC;DROP")]
    [InlineData("EA4ABC/P/P/P")]
    public async Task Consultar_ConIndicativoInvalido_DevuelveInvalidoSinLlamarAServicios(string texto)
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz]);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync(texto);

        // Assert
        r.Estado.Should().Be(EstadoConsultaIndicativo.Invalido);
        qrz.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Consultar_ConTodosLosServiciosDesactivados_NoHaceNingunaPeticionExterna()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        FuenteIndicativosFalsa ham = FuenteIndicativosFalsa.Con(FuenteServicioLinea.HamQth);
        BancoServiciosLinea b = new([qrz, ham], new AjustesServiciosLinea());

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        qrz.Llamadas.Should().Be(0);
        ham.Llamadas.Should().Be(0);
        r.Motivo.Should().Be(MotivoDegradacion.SinServicios);
        r.Estado.Should().Be(EstadoConsultaIndicativo.Aproximado);
    }

    [Fact]
    public async Task Consultar_ConModoSinConexion_NoHaceNingunaPeticionExternaPeroSirveCache()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz]);
        await b.Servicio.ConsultarAsync("EA4ABC");
        AjustesServiciosLinea c = b.Config.Actual.Clonar();
        c.ModoSinConexion = true;
        await b.Config.GuardarAsync(c);

        // Act
        ResultadoConsultaIndicativo cacheado = await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromSeconds(2));
        ResultadoConsultaIndicativo nuevo = await b.Servicio.ConsultarAsync("EA4XYZ");

        // Assert
        qrz.Llamadas.Should().Be(1);
        cacheado.DeCache.Should().BeTrue();
        nuevo.Motivo.Should().Be(MotivoDegradacion.SinConexion);
    }

    [Fact]
    public async Task Consultar_ConDireccionYCorreoDelServicio_LosDescartaPorDefecto()
    {
        // Arrange
        BancoServiciosLinea b = new([FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz)]);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        r.Datos!.Direccion.Should().BeNull();
        r.Datos.Correo.Should().BeNull();
        b.Cache.Todas.Single().Datos!.Direccion.Should().BeNull();
    }

    [Fact]
    public async Task Consultar_ConGuardarDireccionActivado_ConservaDireccionYCorreo()
    {
        // Arrange
        AjustesServiciosLinea c = new() { GuardarDireccionQsl = true };
        c.Activar(FuenteServicioLinea.Qrz, true);
        BancoServiciosLinea b = new([FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz)], c);

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4ABC");

        // Assert
        r.Datos!.Direccion.Should().Be("Calle Mayor 1");
        r.Datos.Correo.Should().Be("a@b.es");
    }

    [Fact]
    public async Task Consultar_ConFormatoNoReconocido_MarcaLaFuenteYDejaDeInsistir()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Sin(FuenteServicioLinea.Qrz, ResultadoFuente.FormatoNoReconocido);
        BancoServiciosLinea b = new([qrz]);

        // Act
        await b.Servicio.ConsultarAsync("EA4ABC");
        b.Reloj.Avanzar(TimeSpan.FromDays(1));
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("EA4XYZ");

        // Assert
        qrz.Llamadas.Should().Be(1);
        r.Motivo.Should().Be(MotivoDegradacion.FormatoNoReconocido);
        b.Estado.Instantanea(FuenteServicioLinea.Qrz, b.Reloj.GetUtcNow()).FormatoNoReconocido.Should().BeTrue();
    }

    [Fact]
    public async Task Consultar_ConPrefijoDesconocidoYSinServicios_DevuelveNoEncontrado()
    {
        // Arrange
        BancoServiciosLinea b = new([], new AjustesServiciosLinea());

        // Act
        ResultadoConsultaIndicativo r = await b.Servicio.ConsultarAsync("QQ9ZZZ");

        // Assert
        r.Estado.Should().Be(EstadoConsultaIndicativo.NoEncontrado);
        r.Datos.Should().BeNull();
    }

    [Fact]
    public async Task Consultar_VariasVeces_AnotaElHistorialConUnMaximoDeCien()
    {
        // Arrange
        BancoServiciosLinea b = new([], new AjustesServiciosLinea());

        // Act
        for (int i = 0; i < 130; i++)
        {
            await b.Servicio.ConsultarAsync("EA4A" + (char)('A' + (i % 26)) + (char)('A' + ((i / 26) % 26)));
        }

        // Assert
        b.Historial.Listar().Should().HaveCount(100);
        b.Historial.Borrar();
        b.Historial.Listar().Should().BeEmpty();
    }

    [Fact]
    public async Task BorrarCredenciales_BorraSecretosYCacheDeEsaFuenteYCierraLaSesion()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        FuenteIndicativosFalsa ham = FuenteIndicativosFalsa.Con(FuenteServicioLinea.HamQth);
        BancoServiciosLinea b = new([qrz, ham]);
        AlmacenCredencialesMemoria almacen = new();
        GestorCredencialesServiciosLinea g = new(almacen, b.Config, b.Cache, [qrz, ham], b.Servicio, b.Circuito);
        await g.GuardarAsync(FuenteServicioLinea.Qrz, "ea4abc", "pass1");
        await g.GuardarAsync(FuenteServicioLinea.HamQth, "ea4abc", "pass2");
        await b.Servicio.ConsultarAsync("EA4XYZ");
        b.Cache.Todas.Should().NotBeEmpty();

        // Act
        int borradas = await g.BorrarAsync(FuenteServicioLinea.Qrz);

        // Assert
        borradas.Should().Be(1);
        b.Cache.Todas.Should().BeEmpty();
        (await g.TieneAsync(FuenteServicioLinea.Qrz)).Should().BeFalse();
        (await g.TieneAsync(FuenteServicioLinea.HamQth)).Should().BeTrue();
        qrz.SesionesCerradas.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GuardarCredenciales_NoPoneLaContrasenaEnLaConfiguracion()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        GestorCredencialesServiciosLinea g = new(new AlmacenCredencialesMemoria(), b.Config, b.Cache, [], b.Servicio, b.Circuito);

        // Act
        bool ok = await g.GuardarAsync(FuenteServicioLinea.Qrz, "ea4abc", "S3creta-123");

        // Assert
        ok.Should().BeTrue();
        System.Text.Json.JsonSerializer.Serialize(b.Config.Actual).Should().NotContain("S3creta-123");
        b.Config.Actual.UsuarioQrz.Should().Be("EA4ABC");
    }

    [Fact]
    public async Task GuardarCredenciales_ConWebhook_SeGuardaCifradoEnElAlmacenYNoEnConfiguracion()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        AlmacenCredencialesMemoria almacen = new();
        GestorCredencialesServiciosLinea g = new(almacen, b.Config, b.Cache, [], b.Servicio, b.Circuito);

        // Act
        bool ok = await g.GuardarAsync(FuenteServicioLinea.Webhook, null, "https://ntfy.local/token-secreto");

        // Assert
        ok.Should().BeTrue();
        almacen.Cantidad.Should().Be(1);
        System.Text.Json.JsonSerializer.Serialize(b.Config.Actual).Should().NotContain("token-secreto");
    }

    [Fact]
    public void Autocompletar_ConCamposVaciosYEscritos_RellenaSoloLosVaciosYMuestraLaDiferencia()
    {
        // Arrange
        DatosIndicativo datos = new("EA4ABC", "Ana", "Madrid", "Spain", "IN80", 14, 37, "EU-031", null, null, null, "QRZ.com", DateTimeOffset.UnixEpoch);
        CamposContacto actuales = new("Pepe", null, "", "IN81", null, null, null, null, null);

        // Act
        PropuestaAutocompletado p = AutocompletadoContacto.Proponer(actuales, datos);
        CamposContacto resultado = AutocompletadoContacto.Aplicar(actuales, p);

        // Assert
        p.Diferencias.Select(d => d.Campo).Should().BeEquivalentTo(["nombre", "cuadricula"]);
        resultado.Nombre.Should().Be("Pepe");
        resultado.Cuadricula.Should().Be("IN81");
        resultado.Localidad.Should().Be("Madrid");
        resultado.Pais.Should().Be("Spain");
        resultado.ZonaCq.Should().Be("14");
        resultado.Isla.Should().Be("EU-031");
    }

    [Fact]
    public void Autocompletar_ConCamposAceptadosSueltos_AplicaSoloEsos()
    {
        // Arrange
        DatosIndicativo datos = new("EA4ABC", "Ana", "Madrid", "Spain", null, null, null, null, null, null, null, "QRZ.com", DateTimeOffset.UnixEpoch);
        CamposContacto actuales = new(null, null, null, null, null, null, null, null, null);
        PropuestaAutocompletado p = AutocompletadoContacto.Proponer(actuales, datos);

        // Act
        CamposContacto resultado = AutocompletadoContacto.Aplicar(actuales, p, ["pais"]);

        // Assert
        resultado.Pais.Should().Be("Spain");
        resultado.Nombre.Should().BeNull();
        resultado.Localidad.Should().BeNull();
    }

    [Fact]
    public void Autocompletar_SinAceptar_ElContactoQuedaSinCambios()
    {
        // Arrange
        DatosIndicativo datos = new("EA4ABC", "Ana", "Madrid", "Spain", null, null, null, null, null, null, null, "QRZ.com", DateTimeOffset.UnixEpoch);
        CamposContacto actuales = new(null, null, null, null, null, null, null, null, null);
        PropuestaAutocompletado p = AutocompletadoContacto.Proponer(actuales, datos);

        // Act
        CamposContacto resultado = AutocompletadoContacto.Aplicar(actuales, p, []);

        // Assert
        resultado.Should().Be(actuales);
    }

    [Theory]
    [MemberData(nameof(CamposEscritos))]
    public void Autocompletar_ConCualquierCampoEscrito_NuncaLoSobrescribe(string campo)
    {
        // Arrange
        DatosIndicativo datos = new("EA4ABC", "Ana", "Madrid", "Spain", "IN80", 14, 37, "EU-031", "Madrid", "EA4ABC", null, "QRZ.com", DateTimeOffset.UnixEpoch);
        CamposContacto vacios = new(null, null, null, null, null, null, null, null, null);
        CamposContacto escritos = campo switch
        {
            "nombre" => vacios with { Nombre = "X" },
            "localidad" => vacios with { Localidad = "X" },
            "pais" => vacios with { Pais = "X" },
            "cuadricula" => vacios with { Cuadricula = "X" },
            "zonaCq" => vacios with { ZonaCq = "X" },
            "zonaItu" => vacios with { ZonaItu = "X" },
            "isla" => vacios with { Isla = "X" },
            "estado" => vacios with { Estado = "X" },
            _ => vacios with { GestorQsl = "X" }
        };

        // Act
        CamposContacto r = AutocompletadoContacto.Aplicar(escritos, AutocompletadoContacto.Proponer(escritos, datos));

        // Assert
        string valor = campo switch
        {
            "nombre" => r.Nombre!,
            "localidad" => r.Localidad!,
            "pais" => r.Pais!,
            "cuadricula" => r.Cuadricula!,
            "zonaCq" => r.ZonaCq!,
            "zonaItu" => r.ZonaItu!,
            "isla" => r.Isla!,
            "estado" => r.Estado!,
            _ => r.GestorQsl!
        };
        valor.Should().Be("X");
    }

    /// <summary>Datos de la prueba de campos escritos.</summary>
    public static IEnumerable<object[]> CamposEscritos() => AutocompletadoContacto.Campos.Select(c => new object[] { c });
}

/// <summary>Enriquecimiento masivo del logbook propio.</summary>
public sealed class EnriquecimientoLogbookTests
{
    private sealed class OrigenFalso : IOrigenEnriquecimiento
    {
        public List<string> Pendientes { get; init; } = [];

        public List<string> Aplicados { get; } = [];

        public Task<IReadOnlyList<string>> ObtenerPendientesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>(Pendientes);

        public Task AplicarAsync(string indicativo, DatosIndicativo datos, CancellationToken ct = default)
        {
            Aplicados.Add(indicativo);
            return Task.CompletedTask;
        }

        public Task LimpiarAsync(string indicativo, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static ServicioEnriquecimientoLogbook Crear(OrigenFalso origen, BancoServiciosLinea b) => new(origen, b.Servicio, b.Config, b.Reloj);

    [Fact]
    public async Task Iniciar_SinAceptarElAviso_NoArrancaYNoConsulta()
    {
        // Arrange
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz]);
        ServicioEnriquecimientoLogbook s = Crear(new OrigenFalso { Pendientes = ["EA4AAA"] }, b);

        // Act
        ResultadoInicioEnriquecimiento r = await s.IniciarAsync(false);

        // Assert
        r.Should().Be(ResultadoInicioEnriquecimiento.FaltaConfirmacion);
        qrz.Llamadas.Should().Be(0);
        s.Progreso().Estado.Should().Be(EstadoEnriquecimiento.Inactivo);
    }

    [Fact]
    public async Task Iniciar_ConAvisoAceptado_EnriqueceTodosLosPendientesYTermina()
    {
        // Arrange
        AjustesServiciosLinea c = new();
        c.Activar(FuenteServicioLinea.Qrz, true);
        FuenteIndicativosFalsa qrz = new(FuenteServicioLinea.Qrz, (i, _) => Task.FromResult(new RespuestaFuente<DatosIndicativo>(ResultadoFuente.Ok, new DatosIndicativo(i, "Ana", null, null, "IN80", null, null, null, null, null, null, "x", DateTimeOffset.UnixEpoch))));
        BancoServiciosLinea b = new([qrz], c, TimeSpan.Zero);
        OrigenFalso origen = new() { Pendientes = ["EA4AAA", "EA4BBB"] };
        ServicioEnriquecimientoLogbook s = Crear(origen, b);

        // Act
        ResultadoInicioEnriquecimiento r = await s.IniciarAsync(true);
        await s.EsperarAsync();

        // Assert
        r.Should().Be(ResultadoInicioEnriquecimiento.Iniciado);
        s.Progreso().Procesados.Should().Be(2);
        origen.Aplicados.Should().Equal("EA4AAA", "EA4BBB");
    }

    [Fact]
    public async Task Iniciar_ConUnProcesoEnCurso_DevuelveYaEnCurso()
    {
        // Arrange
        TaskCompletionSource liberar = new();
        FuenteIndicativosFalsa lenta = new(FuenteServicioLinea.Qrz, async (i, _) =>
        {
            await liberar.Task;
            return new RespuestaFuente<DatosIndicativo>(ResultadoFuente.Ok, new DatosIndicativo(i, "Ana", null, null, null, null, null, null, null, null, null, "x", DateTimeOffset.UnixEpoch));
        });
        BancoServiciosLinea b = new([lenta]);
        ServicioEnriquecimientoLogbook s = Crear(new OrigenFalso { Pendientes = ["EA4AAA"] }, b);
        await s.IniciarAsync(true);

        // Act
        ResultadoInicioEnriquecimiento segunda = await s.IniciarAsync(true);
        liberar.SetResult();
        await s.EsperarAsync();

        // Assert
        segunda.Should().Be(ResultadoInicioEnriquecimiento.YaEnCurso);
    }

    [Fact]
    public async Task Cancelar_ConProcesoEnCurso_ConservaLoYaEnriquecidoYDejaElRestoIntacto()
    {
        // Arrange
        TaskCompletionSource liberar = new();
        int n = 0;
        FuenteIndicativosFalsa f = new(FuenteServicioLinea.Qrz, async (i, ct) =>
        {
            n++;
            if (n == 2)
            {
                await liberar.Task.WaitAsync(ct);
            }

            return new RespuestaFuente<DatosIndicativo>(ResultadoFuente.Ok, new DatosIndicativo(i, "Ana", null, null, "IN80", null, null, null, null, null, null, "x", DateTimeOffset.UnixEpoch));
        });
        BancoServiciosLinea b = new([f], null, TimeSpan.Zero);
        OrigenFalso origen = new() { Pendientes = ["EA4AAA", "EA4BBB", "EA4CCC"] };
        ServicioEnriquecimientoLogbook s = Crear(origen, b);

        // Act
        await s.IniciarAsync(true);
        while (n < 2)
        {
            await Task.Delay(10);
        }

        s.Cancelar();
        await s.EsperarAsync();

        // Assert
        s.Progreso().Estado.Should().Be(EstadoEnriquecimiento.Cancelado);
        origen.Aplicados.Should().NotContain("EA4CCC");
    }

    [Fact]
    public async Task Iniciar_AlAgotarseElTopeDiario_SePausaPorTopeYNoContinuaSiElUsuarioNoLoPermitio()
    {
        // Arrange
        AjustesServiciosLinea c = new();
        c.Activar(FuenteServicioLinea.Qrz, true);
        c.Fuentes["Qrz"].TopeDiario = 1;
        FuenteIndicativosFalsa qrz = FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz);
        BancoServiciosLinea b = new([qrz], c);
        ServicioEnriquecimientoLogbook s = Crear(new OrigenFalso { Pendientes = ["EA4AAA", "EA4BBB", "EA4CCC"] }, b);

        // Act
        await s.IniciarAsync(true);
        await s.EsperarAsync();

        // Assert
        s.Progreso().Estado.Should().Be(EstadoEnriquecimiento.PausadoPorTope);
        s.Progreso().ReinicioEn.Should().NotBeNull();
        qrz.Llamadas.Should().Be(1);
    }
}
