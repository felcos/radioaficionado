using System.Diagnostics;
using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Infraestructura.Calidad;

namespace RadioAficionado.Infraestructura.Tests.Calidad;

/// <summary>Parser, importacion idempotente y almacen del historial de WSJT-X (ALL.TXT y ALL_WSPR.TXT).</summary>
public sealed class HistorialWsjtxTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-hist-" + Guid.NewGuid().ToString("N"));

    public HistorialWsjtxTests() => Directory.CreateDirectory(_carpeta);

    public void Dispose() => Directory.Delete(_carpeta, true);

    private const string LineaRx = "251012_185130    14.074 Rx FT8     -8  0.0  796 VA2PM G8IXM JO02";

    // ---------------------------------------------------------------- parser

    [Fact]
    public void ParsearLinea_RecepcionFt8_ExtraeTodosLosCampos()
    {
        // Act
        LineaHistorial? l = ParserHistorialWsjtx.ParsearLinea(LineaRx, out string? motivo);

        // Assert
        motivo.Should().BeNull();
        l.Should().NotBeNull();
        l!.IdPeriodo.Should().Be("251012_185130");
        l.FrecuenciaDialMHz.Should().Be(14.074);
        l.Direccion.Should().Be(DireccionHistorial.Rx);
        l.Modo.Should().Be("FT8");
        l.Snr.Should().Be(-8);
        l.DeltaTiempo.Should().Be(0.0);
        l.FrecuenciaAudioHz.Should().Be(796);
        l.Texto.Should().Be("VA2PM G8IXM JO02");
    }

    [Fact]
    public void ParsearLinea_Transmision_MarcaElIndicativoDeOrigen()
    {
        // Act
        LineaHistorial? l = ParserHistorialWsjtx.ParsearLinea("251003_130830     7.074 Tx FT8      0  0.0  300 CQ EA4IPV IN80", out _);

        // Assert
        l!.Direccion.Should().Be(DireccionHistorial.Tx);
        l.IndicativoOrigen.Should().Be("EA4IPV");
    }

    [Fact]
    public void ParsearLinea_FormatoConAnoDeCuatroDigitos_SeNormaliza()
    {
        // Act
        LineaHistorial? l = ParserHistorialWsjtx.ParsearLinea("20251012_185130    14.074 Rx FT8     -8  0.0  796 VA2PM G8IXM JO02", out _);

        // Assert
        l!.IdPeriodo.Should().Be("251012_185130");
    }

    [Fact]
    public void ParsearLinea_MarcaDeDecodificacionConInformacionPrevia_SeQuita()
    {
        // Act
        LineaHistorial? l = ParserHistorialWsjtx.ParsearLinea("251012_185130    14.074 Rx FT8     -8  0.0  796 VA2PM G8IXM JO02                a1", out _);

        // Assert
        l!.Texto.Should().Be("VA2PM G8IXM JO02");
    }

    [Theory]
    [InlineData("<DecodeFinished>   0   0        0", "marca_interna_de_wsjtx")]
    [InlineData("esto no es una linea", "formato_no_reconocido")]
    [InlineData("251012_18513    14.074 Rx FT8     -8  0.0  796 X", "formato_no_reconocido")]
    [InlineData("251399_185130    14.074 Rx FT8     -8  0.0  796 X Y Z", "fecha_invalida")]
    [InlineData("251012_185130    14.074 Rx XYZ9     -8  0.0  796 X Y Z", "modo_desconocido")]
    [InlineData("251012_185130    14.074 Rx FT8    -99  0.0  796 X Y Z", "snr_fuera_de_rango")]
    [InlineData("251012_185130    14.074 Rx FT8     -8  0.0 9999 X Y Z", "frecuencia_de_audio_fuera_de_rango")]
    [InlineData("251012_185130    14.074 Rx FT8     -8  0.0  796", "mensaje_vacio")]
    public void ParsearLinea_LineasNoValidas_SeDescartanConMotivo(string linea, string motivoEsperado)
    {
        // Act
        LineaHistorial? l = ParserHistorialWsjtx.ParsearLinea(linea, out string? motivo);

        // Assert
        l.Should().BeNull();
        motivo.Should().Be(motivoEsperado);
    }

    [Fact]
    public void Parsear_LineaCortada_SeDescartaYElRestoSeImporta()
    {
        // Arrange
        string[] lineas = { LineaRx, "251012_1851", string.Empty, LineaRx.Replace("796", "800", StringComparison.Ordinal) };

        // Act
        ResultadoParseoHistorial r = ParserHistorialWsjtx.Parsear(lineas);

        // Assert
        r.Lineas.Should().Be(3, "las lineas vacias no cuentan");
        r.Validas.Should().HaveCount(2);
        r.Descartadas.Should().Be(1);
    }

    [Fact]
    public void Parsear_CienMilLineas_TardaMenosDeTreintaSegundos()
    {
        // Arrange
        List<string> lineas = new(100_000);
        for (int i = 0; i < 100_000; i++)
        {
            int segundos = i % 86400;
            lineas.Add($"2510{1 + (i / 86400):D2}_{segundos / 3600:D2}{segundos / 60 % 60:D2}{segundos % 60:D2}    14.074 Rx FT8    -{i % 25:D2}  0.1 {200 + (i % 2800)} CQ K{i % 10}AB{(char)('A' + (i % 26))} FN42");
        }

        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResultadoParseoHistorial r = ParserHistorialWsjtx.Parsear(lineas);
        reloj.Stop();

        // Assert
        r.Validas.Count.Should().Be(100_000);
        reloj.Elapsed.TotalSeconds.Should().BeLessThan(30);
    }

    [Fact]
    public async Task Importar_CienMilLineas_ConAlmacenTardaMenosDeTreintaSegundosYSeGuardanTodas()
    {
        // Arrange
        List<string> lineas = new(100_000);
        for (int i = 0; i < 100_000; i++)
        {
            int segundos = i % 86400;
            lineas.Add($"2510{1 + (i / 86400):D2}_{segundos / 3600:D2}{segundos / 60 % 60:D2}{segundos % 60:D2}    14.074 Rx FT8    -{i % 25:D2}  0.1 {200 + (i % 2800)} CQ K{i % 10}AB{(char)('A' + (i % 26))} FN42");
        }

        AlmacenHistorialWsjtxJson almacen = new(Path.Combine(_carpeta, "historial-grande"));
        ImportadorHistorialWsjtx importador = new(almacen);
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResumenImportacion r = await importador.ImportarLineasAsync(lineas);
        reloj.Stop();

        // Assert
        r.Validas.Should().Be(100_000);
        r.Duplicadas.Should().Be(0);
        reloj.Elapsed.TotalSeconds.Should().BeLessThan(30);
        (await almacen.ConsultarRxPorModoAsync("FT8")).Should().HaveCount(100_000);
    }

    // ---------------------------------------------------------------- almacen e importacion

    private ImportadorHistorialWsjtx NuevoImportador(out AlmacenHistorialWsjtxJson almacen)
    {
        almacen = new AlmacenHistorialWsjtxJson(Path.Combine(_carpeta, "historial"));
        return new ImportadorHistorialWsjtx(almacen);
    }

    [Fact]
    public async Task Importar_DosVecesElMismoFichero_NoDuplicaRegistros()
    {
        // Arrange
        ImportadorHistorialWsjtx importador = NuevoImportador(out AlmacenHistorialWsjtxJson almacen);
        string[] lineas = { LineaRx, LineaRx.Replace("796", "800", StringComparison.Ordinal), "basura" };

        // Act
        ResumenImportacion primera = await importador.ImportarLineasAsync(lineas);
        ResumenImportacion segunda = await importador.ImportarLineasAsync(lineas);

        // Assert
        primera.Validas.Should().Be(2);
        primera.Descartadas.Should().Be(1);
        segunda.Validas.Should().Be(0);
        segunda.Duplicadas.Should().Be(2);
        (await almacen.ConsultarRxPorModoAsync("FT8")).Should().HaveCount(2);
    }

    [Fact]
    public async Task Importar_RepetidasEnElMismoFichero_SeContabilizanComoDuplicadas()
    {
        // Arrange
        ImportadorHistorialWsjtx importador = NuevoImportador(out _);

        // Act
        ResumenImportacion r = await importador.ImportarLineasAsync(new[] { LineaRx, LineaRx });

        // Assert
        r.Validas.Should().Be(1);
        r.Duplicadas.Should().Be(1);
    }

    [Fact]
    public async Task Importar_Flujo_LeeDesdeStreamConAcentosYSaltosDeLineaDeWindows()
    {
        // Arrange
        ImportadorHistorialWsjtx importador = NuevoImportador(out _);
        using MemoryStream flujo = new(Encoding.UTF8.GetBytes(LineaRx + "\r\n" + LineaRx.Replace("796", "801", StringComparison.Ordinal) + "\r\n"));

        // Act
        ResumenImportacion r = await importador.ImportarAsync(flujo);

        // Assert
        r.Validas.Should().Be(2);
    }

    [Fact]
    public async Task Almacen_ConsultaPorDiaYListaDias_SeparaRxYTx()
    {
        // Arrange
        ImportadorHistorialWsjtx importador = NuevoImportador(out AlmacenHistorialWsjtxJson almacen);
        await importador.ImportarLineasAsync(new[]
        {
            LineaRx,
            "251012_185145     7.074 Tx FT8      0  0.0  300 CQ EA4IPV IN80",
            "251013_100000    14.074 Rx FT8     -8  0.0  796 AB1CD EF2GH JO02",
            "251105_100000    14.074 Rx FT8     -8  0.0  796 AB1CD EF2GH JO02"
        });

        // Act
        IReadOnlyList<DiaHistorial> dias = await almacen.ListarDiasAsync();
        IReadOnlyList<LineaHistorial> dia = await almacen.ConsultarDiaAsync(new DateOnly(2025, 10, 12));

        // Assert
        dias.Should().HaveCount(3);
        dias.First().Rx.Should().Be(1);
        dias.First().Tx.Should().Be(1);
        dia.Should().HaveCount(2);
    }

    [Fact]
    public async Task Almacen_PersisteEntreInstancias()
    {
        // Arrange
        ImportadorHistorialWsjtx importador = NuevoImportador(out _);
        await importador.ImportarLineasAsync(new[] { LineaRx });

        // Act
        AlmacenHistorialWsjtxJson otro = new(Path.Combine(_carpeta, "historial"));
        IReadOnlyList<LineaHistorial> lineas = await otro.ConsultarRxPorModoAsync("FT8");

        // Assert
        lineas.Should().ContainSingle().Which.Texto.Should().Be("VA2PM G8IXM JO02");
    }

    [Fact]
    public async Task Importar_MensajesDeOtroIndicativoPropio_SeImportanMarcadosConSuOrigen()
    {
        // Arrange
        ImportadorHistorialWsjtx importador = NuevoImportador(out AlmacenHistorialWsjtxJson almacen);

        // Act
        await importador.ImportarLineasAsync(new[]
        {
            "251003_130830     7.074 Tx FT8      0  0.0  300 CQ EA4IPV IN80",
            "251003_130930     7.074 Tx FT8      0  0.0  300 CQ EC1XYZ IN80"
        });

        // Assert
        IReadOnlyList<LineaHistorial> dia = await almacen.ConsultarDiaAsync(new DateOnly(2025, 10, 3));
        dia.Select(l => l.IndicativoOrigen).Should().BeEquivalentTo(new[] { "EA4IPV", "EC1XYZ" });
    }

    // ---------------------------------------------------------------- informes

    [Theory]
    [InlineData("informe-calidad-20261125-100000", true)]
    [InlineData("../secreto", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("", false)]
    [InlineData("MAYUSCULAS", false)]
    [InlineData("a..b", false)]
    public void AlmacenInformes_IdValido_RechazaRutasYCaracteresRaros(string id, bool esperado)
    {
        // Act & Assert
        AlmacenInformes.IdValido(id).Should().Be(esperado);
    }

    [Fact]
    public async Task AlmacenInformes_GuardarListarLeer_FuncionaYNoEscapaDeLaCarpeta()
    {
        // Arrange
        AlmacenInformes almacen = new(Path.Combine(_carpeta, "informes"));

        // Act
        await almacen.GuardarAsync("informe-calidad-1", "{\"a\":1}");
        await almacen.GuardarAsync("informe-calidad-2", "{\"a\":2}");
        Func<Task> peligroso = () => almacen.GuardarAsync("../fuera", "x");

        // Assert
        almacen.Listar().Should().Equal("informe-calidad-2", "informe-calidad-1");
        (await almacen.LeerAsync("informe-calidad-1")).Should().Contain("1");
        (await almacen.LeerAsync("../fuera")).Should().BeNull();
        await peligroso.Should().ThrowAsync<ArgumentException>();
        File.Exists(Path.Combine(_carpeta, "fuera.json")).Should().BeFalse();
    }
}
