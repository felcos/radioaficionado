using System.Text;
using FluentAssertions;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Exportacion (CSV, JSON, HTML imprimible) e importacion en formatos abiertos, con paquetes danados y limites.</summary>
[Trait("Category", "Integration")]
public sealed class IntercambioTests : IDisposable
{
    private readonly EntornoEmergencias _origen = new();
    private readonly EntornoEmergencias _destino = new();

    public void Dispose()
    {
        _origen.Dispose();
        _destino.Dispose();
    }

    private ImportadorPaquete ImportadorDestino() => new(_destino.Repositorio, _destino.Formularios, _destino.Configuracion);

    private async Task<PaqueteEmergencias> PaqueteDeOrigenAsync(bool ejercicio = false)
    {
        ConfiguracionEmergencias config = _origen.Configuracion.Copiar();
        config.ModoEjercicioActivo = ejercicio;
        _origen.Configuracion.Guardar(config);
        SesionRed s = await _origen.Red.AbrirAsync(new DatosSesionRed("Riada", "145.500", "FM", "EA4ABC", null));
        await _origen.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4DEF", "Ana", "Refugio", EstadoCheckInRed.Ok, true, "nota"));
        await _origen.Red.AnotarTraficoAsync(s.Id, "Parte enviado");
        MensajeEmergencia m = await _origen.CrearPendienteAsync("Agua");
        PaqueteEmergencias paquete = new() { Sesion = s, Ejercicio = ejercicio };
        paquete.CheckIns.AddRange(await _origen.Red.ListarCheckInsAsync(s.Id));
        paquete.Trafico.AddRange(await _origen.Red.ListarTraficoAsync(s.Id));
        paquete.Mensajes.Add((await _origen.Mensajes.ObtenerAsync(m.Id))!);
        return paquete;
    }

    [Fact]
    public async Task ExportarEImportar_DatosCompletos_SeReimportanSinPerdidas()
    {
        // Arrange
        PaqueteEmergencias paquete = await PaqueteDeOrigenAsync();
        byte[] json = ExportadorEmergencias.Json(paquete);

        // Act
        ResultadoImportacion r = await ImportadorDestino().ImportarAsync(json);
        IReadOnlyList<ResumenMensajeEmergencia> mensajes = await _destino.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia());
        MensajeEmergencia importado = (await _destino.Repositorio.ObtenerMensajeAsync(paquete.Mensajes[0].Id))!;

        // Assert
        r.MensajesNuevos.Should().Be(1);
        r.Sesiones.Should().Be(1);
        r.CheckIns.Should().Be(1);
        r.Trafico.Should().Be(1);
        mensajes.Should().ContainSingle();
        importado.Campos.Should().BeEquivalentTo(paquete.Mensajes[0].Campos);
        importado.Estado.Should().Be(EstadoMensajeEmergencia.Borrador, "importar nunca deja un mensaje pendiente de envio");
        (await _destino.Repositorio.ListarCheckInsAsync(paquete.Sesion!.Id)).Single().Nombre.Should().Be("Ana");
        (await _destino.Repositorio.ListarTraficoAsync(paquete.Sesion.Id)).Single().Descripcion.Should().Be("Parte enviado");
    }

    [Fact]
    public async Task Importar_ElMismoPaqueteDosVeces_NoCreaMensajesNuevos()
    {
        // Arrange
        byte[] json = ExportadorEmergencias.Json(await PaqueteDeOrigenAsync());
        await ImportadorDestino().ImportarAsync(json);

        // Act
        ResultadoImportacion segunda = await ImportadorDestino().ImportarAsync(json);

        // Assert
        segunda.MensajesNuevos.Should().Be(0);
        segunda.MensajesDuplicados.Should().Be(1);
        segunda.CheckIns.Should().Be(0);
        segunda.Trafico.Should().Be(0);
        (await _destino.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia())).Should().ContainSingle();
    }

    [Fact]
    public async Task Importar_PaqueteModificado_SeRechazaComoDanadoYNoCambiaNingunDato()
    {
        // Arrange
        byte[] json = ExportadorEmergencias.Json(await PaqueteDeOrigenAsync());
        string texto = Encoding.UTF8.GetString(json).Replace("Agua potable para 40 personas", "Agua potable para 4000 personas");

        // Act
        Func<Task> importar = () => ImportadorDestino().ImportarAsync(Encoding.UTF8.GetBytes(texto));

        // Assert
        (await importar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("paquete_danado");
        (await _destino.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia())).Should().BeEmpty();
        (await _destino.Repositorio.ListarSesionesAsync(null)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{\"formato\":\"otra-cosa\",\"version\":1}")]
    [InlineData("{\"formato\":\"ra-emergencias\",\"version\":9}")]
    [InlineData("null")]
    public async Task Importar_PaqueteInvalido_SeExplicaYNoSeAlteraNada(string contenido)
    {
        // Act
        Func<Task> importar = () => ImportadorDestino().ImportarAsync(Encoding.UTF8.GetBytes(contenido));

        // Assert
        (await importar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("paquete_invalido");
        (await _destino.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia())).Should().BeEmpty();
    }

    [Fact]
    public async Task Importar_PaqueteConUnMensajeDeCamposInvalidos_NoGuardaNingunoDelPaquete()
    {
        // Arrange
        PaqueteEmergencias paquete = await PaqueteDeOrigenAsync();
        paquete.Mensajes[0].Campos["fecha"] = "no-es-fecha-pero-en-borrador-vale";
        paquete.Mensajes.Add(new MensajeEmergencia { FormularioCodigo = "ICS-213", Campos = new Dictionary<string, string> { ["campo_inventado"] = "x" } });
        byte[] json = ExportadorEmergencias.Json(paquete);

        // Act
        Func<Task> importar = () => ImportadorDestino().ImportarAsync(json);

        // Assert
        (await importar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("paquete_invalido");
        (await _destino.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia())).Should().BeEmpty();
        (await _destino.Repositorio.ListarSesionesAsync(null)).Should().BeEmpty();
    }

    [Fact]
    public async Task Importar_PaqueteDemasiadoGrande_SeRechazaConElMaximo()
    {
        // Act
        Func<Task> importar = () => ImportadorDestino().ImportarAsync(new byte[ImportadorPaquete.TamanoMaximoBytes + 1]);

        // Assert
        (await importar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("paquete_demasiado_grande");
    }

    [Fact]
    public async Task Importar_ConUnMensajePendienteEnOrigen_ElDestinoNoLoEnviaSolo()
    {
        // Arrange
        byte[] json = ExportadorEmergencias.Json(await PaqueteDeOrigenAsync());
        _destino.Configuracion.Actual.CanalesActivos["winlink"] = true;
        await ImportadorDestino().ImportarAsync(json);

        // Act
        await _destino.Cola.ProcesarAsync();

        // Assert
        _destino.Canal.Enviados.Should().BeEmpty();
    }

    [Fact]
    public async Task Csv_ProtegeLasCeldasQueUnaHojaDeCalculoTomariaPorFormula()
    {
        // Arrange
        PaqueteEmergencias paquete = await PaqueteDeOrigenAsync();
        paquete.Mensajes[0].Campos["asunto"] = "=HYPERLINK(\"http://x\")";
        paquete.CheckIns[0].Nombre = "+cmd|' /C calc'!A0";

        // Act
        string mensajes = Encoding.UTF8.GetString(ExportadorEmergencias.CsvMensajes(paquete));
        string red = Encoding.UTF8.GetString(ExportadorEmergencias.CsvRegistroRed(paquete));

        // Assert
        mensajes.Should().Contain("asunto: =HYPERLINK").And.NotContain("\"=HYPERLINK");
        red.Should().Contain("\"'+cmd");
        ExportadorEmergencias.CeldaCsv("a\"b").Should().Be("\"a\"\"b\"");
        ExportadorEmergencias.CeldaCsv("@SUM(A1)").Should().Be("\"'@SUM(A1)\"");
    }

    [Fact]
    public async Task Csv_LlevaBomUtf8YUnaFilaPorMensaje()
    {
        // Arrange
        PaqueteEmergencias paquete = await PaqueteDeOrigenAsync();

        // Act
        byte[] csv = ExportadorEmergencias.CsvMensajes(paquete);

        // Assert
        csv.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        Encoding.UTF8.GetString(csv).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(2);
    }

    [Fact]
    public async Task HtmlImprimible_CodificaTodoValor_NoLlevaScriptsYMarcaElEjercicio()
    {
        // Arrange
        PaqueteEmergencias paquete = await PaqueteDeOrigenAsync(ejercicio: true);
        paquete.Mensajes[0].Campos["asunto"] = "<script>alert(1)</script>";
        paquete.CheckIns[0].Lugar = "\"><img src=x onerror=alert(2)>";
        Dictionary<string, DefinicionFormulario> definiciones = new() { ["ICS-213"] = (await _origen.Formularios.ObtenerAsync("ICS-213"))!.Definicion };

        // Act
        string html = Encoding.UTF8.GetString(ExportadorEmergencias.HtmlImprimible(paquete, definiciones, "es"));
        string ingles = Encoding.UTF8.GetString(ExportadorEmergencias.HtmlImprimible(paquete, definiciones, "en"));

        // Assert
        html.Should().NotContain("<script>alert").And.NotContain("<img src=x").And.Contain("&lt;script&gt;");
        html.Should().Contain("EJERCICIO - NO ES UNA EMERGENCIA REAL").And.Contain("datos personales").And.Contain("@media print");
        html.Should().NotContain("<script").And.NotContain("http://").And.NotContain("https://").And.NotMatchRegex("#[0-9a-fA-F]{3,8}\\b");
        ingles.Should().Contain("EXERCISE - NOT A REAL EMERGENCY").And.Contain("lang=\"en\"");
    }

    [Fact]
    public async Task HtmlImprimible_SinEjercicio_NoLlevaLaMarca()
    {
        // Arrange
        PaqueteEmergencias paquete = await PaqueteDeOrigenAsync(ejercicio: false);

        // Act
        string html = Encoding.UTF8.GetString(ExportadorEmergencias.HtmlImprimible(paquete, new Dictionary<string, DefinicionFormulario>(), "es"));

        // Assert
        html.Should().NotContain("EJERCICIO - NO ES UNA EMERGENCIA REAL");
    }

    [Fact]
    public async Task Huella_CambiaSiCambiaCualquierDatoYNoDependeDelFormatoDelJson()
    {
        // Arrange
        PaqueteEmergencias paquete = await PaqueteDeOrigenAsync();
        string antes = ExportadorEmergencias.CalcularHuella(paquete);

        // Act
        paquete.Mensajes[0].Campos["asunto"] = "otro";
        string despues = ExportadorEmergencias.CalcularHuella(paquete);

        // Assert
        antes.Should().NotBe(despues);
        antes.Should().HaveLength(64);
    }
}
