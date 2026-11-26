using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Infraestructura.HerramientasExtra;

namespace RadioAficionado.Infraestructura.Tests.HerramientasExtra;

/// <summary>Lectores y escritores de memorias: CHIRP tolerante, formato propio sin perdida, CSV con comillas y rendimiento.</summary>
public sealed class FormatosMemoriasTests
{
    private const string EjemploChirp =
        "Location,Name,Frequency,Duplex,Offset,Tone,rToneFreq,cToneFreq,DtcsCode,DtcsPolarity,Mode,TStep,Skip,Comment,URCALL,RPT1CALL,RPT2CALL,DVCODE\r\n" +
        "0,R-Madrid,145.600000,-,0.600000,Tone,88.5,88.5,023,NN,FM,5.00,,\"Repetidor, Madrid\",,,,\r\n" +
        "1,Simplex,145.500000,,0.600000,,88.5,88.5,023,NN,FM,5.00,,Llamada,,,,\r\n" +
        "2,,,,0.6,,88.5,88.5,023,NN,FM,5.00,,,,,,\r\n" +
        "3,Malo,abc,,0.6,,88.5,88.5,023,NN,FM,5.00,,,,,,\r\n" +
        "4,PMR1,462.562500,,0.000000,,88.5,88.5,023,NN,NFM,12.50,,PMR,,,,\r\n" +
        "5,Split,145.000000,split,147.000000,TSQL,88.5,100.0,023,NN,FM,5.00,,,,,,\r\n" +
        "6,Dcs,433.500000,+,1.600000,DTCS,88.5,88.5,047,NN,FM,5.00,,,,,,\r\n";

    private static MemoriaRadio Completa(int i)
    {
        MemoriaRadio m = new()
        {
            Nombre = "Mem " + i,
            Grupo = i % 2 == 0 ? "Repetidores" : "Satelites",
            FrecuenciaHz = 144_000_000 + (i * 12_500L),
            Duplex = ModoDuplex.Menos,
            SeparacionHz = 600_000,
            Modo = "FM",
            TipoTono = TipoTono.Tono,
            TonoTxHz10 = 885,
            PotenciaVatios = 5.5,
            Orden = i,
            Notas = i % 3 == 0 ? "con \"comillas\", comas\ny salto de linea" : null,
            FechaCreacion = new DateTimeOffset(2026, 11, 25, 10, 30, 15, TimeSpan.FromHours(1)).AddMinutes(i),
        };
        ValidadorMemoria.Normalizar(m);
        return m;
    }

    [Fact]
    public void Chirp_FicheroDeEjemplo_ImportaLasValidasRechazaLaMalaEIgnoraColumnas()
    {
        // Act
        ResultadoLectura r = new LectorMemoriasChirp().Leer(EjemploChirp);

        // Assert
        r.Memorias.Select(m => m.Nombre).Should().Equal("R-Madrid", "Simplex", "PMR1", "Split", "Dcs");
        r.Rechazadas.Should().ContainSingle();
        r.Rechazadas[0].Linea.Should().Be(5);
        r.Rechazadas[0].Codigo.Should().Be("Mem_Err_Frecuencia");
        r.ColumnasIgnoradas.Should().BeEquivalentTo("DtcsPolarity", "TStep", "Skip", "URCALL", "RPT1CALL", "RPT2CALL", "DVCODE");
        r.FueraDeBandas.Should().Be(1);
    }

    [Fact]
    public void Chirp_FilasConTonosDuplexYDtcs_SeInterpretanBien()
    {
        // Act
        IReadOnlyList<MemoriaRadio> m = new LectorMemoriasChirp().Leer(EjemploChirp).Memorias;

        // Assert
        m[0].FrecuenciaHz.Should().Be(145_600_000);
        m[0].Duplex.Should().Be(ModoDuplex.Menos);
        m[0].SeparacionHz.Should().Be(600_000);
        m[0].TipoTono.Should().Be(TipoTono.Tono);
        m[0].TonoTxHz10.Should().Be(885);
        m[0].Notas.Should().Be("Repetidor, Madrid");
        m[3].Duplex.Should().Be(ModoDuplex.Split);
        m[3].SeparacionHz.Should().Be(147_000_000);
        m[3].TipoTono.Should().Be(TipoTono.TSQL);
        m[3].TonoRxHz10.Should().Be(1000);
        m[4].TipoTono.Should().Be(TipoTono.DTCS);
        m[4].CodigoDtcs.Should().Be(47);
    }

    [Fact]
    public void Chirp_ColumnasEnOtroOrdenConBomYExtras_SeLeenPorNombre()
    {
        // Arrange
        string csv = "﻿Mode,Frequency,Name,ColumnaRara,Duplex\n" + "FM,145.5,Prueba,xx,\n";

        // Act
        ResultadoLectura r = new LectorMemoriasChirp().Leer(csv);

        // Assert
        r.Memorias.Should().ContainSingle().Which.Nombre.Should().Be("Prueba");
        r.ColumnasIgnoradas.Should().Equal("ColumnaRara");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n  ")]
    public void Chirp_FicheroVacio_DevuelveMotivoSinLanzar(string contenido)
    {
        // Act
        ResultadoLectura r = new LectorMemoriasChirp().Leer(contenido);

        // Assert
        r.Memorias.Should().BeEmpty();
        r.Rechazadas.Should().ContainSingle().Which.Codigo.Should().Be("Mem_Err_FicheroVacio");
    }

    [Fact]
    public void Chirp_CabeceraDesconocida_NoLanzaYDiceElMotivo()
    {
        // Act
        ResultadoLectura r = new LectorMemoriasChirp().Leer("uno,dos,tres\n1,2,3\n");

        // Assert
        r.Rechazadas.Should().ContainSingle().Which.Codigo.Should().Be("Mem_Err_CabeceraDesconocida");
    }

    [Theory]
    [InlineData("0,A,145.5,x,0.6,,,,,,FM", "Mem_Err_Duplex")]
    [InlineData("0,A,145.5,,0.6,Raro,,,,,FM", "Mem_Err_TipoTono")]
    [InlineData("0,A,145.5,,0.6,Tone,abc,,,,FM", "Mem_Err_Tono")]
    [InlineData("0,A,145.5,+,xx,,,,,,FM", "Mem_Err_Separacion")]
    [InlineData("0,A,145.5,,0.6,DTCS,,,089,,FM", "Mem_Err_Dtcs")]
    [InlineData("0,A,-3,,0.6,,,,,,FM", "Mem_Err_Frecuencia")]
    public void Chirp_FilaInvalida_SeRechazaConSuMotivo(string fila, string codigo)
    {
        // Arrange
        string csv = "Location,Name,Frequency,Duplex,Offset,Tone,rToneFreq,cToneFreq,DtcsCode,DtcsPolarity,Mode\n" + fila + "\n";

        // Act
        ResultadoLectura r = new LectorMemoriasChirp().Leer(csv);

        // Assert
        r.Memorias.Should().BeEmpty();
        r.Rechazadas.Should().ContainSingle().Which.Codigo.Should().Be(codigo);
    }

    [Fact]
    public void Reconoce_ChirpYPropio_NoSeConfunden()
    {
        // Arrange
        string propio = new EscritorMemoriasPropio().Escribir(new[] { Completa(1) });
        LectorMemoriasChirp chirp = new();
        LectorMemoriasPropio lectorPropio = new();

        // Act / Assert
        chirp.Reconoce(EjemploChirp).Should().BeTrue();
        lectorPropio.Reconoce(EjemploChirp).Should().BeFalse();
        lectorPropio.Reconoce(propio).Should().BeTrue();
        chirp.Reconoce(propio).Should().BeFalse();
    }

    [Fact]
    public void Propio_IdaYVuelta_ProduceExactamenteLasMismasMemorias()
    {
        // Arrange
        List<MemoriaRadio> originales = Enumerable.Range(0, 30).Select(Completa).ToList();
        originales[4].Duplex = ModoDuplex.Split;
        originales[4].SeparacionHz = 146_000_000;
        originales[5].TipoTono = TipoTono.DTCS;
        originales[5].CodigoDtcs = 47;
        originales[5].TonoTxHz10 = null;
        originales[6].PotenciaVatios = 0.1 + 0.2;
        originales[7].Nombre = string.Empty;

        // Act
        string texto = new EscritorMemoriasPropio().Escribir(originales);
        ResultadoLectura r = new LectorMemoriasPropio().Leer(texto);

        // Assert
        r.Rechazadas.Should().BeEmpty();
        r.Memorias.Should().BeEquivalentTo(originales, o => o.WithStrictOrdering());
    }

    [Fact]
    public void Propio_FilaInvalida_NoImpideImportarLasDemas()
    {
        // Arrange
        string texto = new EscritorMemoriasPropio().Escribir(new[] { Completa(1), Completa(2), Completa(3) });
        string[] lineas = texto.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas[2] = lineas[2].Replace(",FM,", ",,", StringComparison.Ordinal).Replace("Menos", "Raro", StringComparison.Ordinal);

        // Act
        ResultadoLectura r = new LectorMemoriasPropio().Leer(string.Join("\r\n", lineas));

        // Assert
        r.Memorias.Should().HaveCount(2);
        r.Rechazadas.Should().ContainSingle().Which.Linea.Should().Be(3);
    }

    [Fact]
    public void Chirp_IdaYVuelta_ConservaLosCamposQueTieneEseFormato()
    {
        // Arrange
        List<MemoriaRadio> originales = Enumerable.Range(0, 10).Select(Completa).ToList();
        originales[1].Duplex = ModoDuplex.Split;
        originales[1].SeparacionHz = 147_000_000;
        originales[2].TipoTono = TipoTono.TSQL;
        originales[2].TonoRxHz10 = 1000;
        originales[2].TonoTxHz10 = 1000;

        // Act
        string texto = new EscritorMemoriasChirp().Escribir(originales);
        ResultadoLectura r = new LectorMemoriasChirp().Leer(texto);

        // Assert
        r.Rechazadas.Should().BeEmpty();
        r.Memorias.Should().HaveCount(10);
        for (int i = 0; i < 10; i++)
        {
            MemoriaRadio a = originales[i];
            MemoriaRadio b = r.Memorias[i];
            b.FrecuenciaHz.Should().Be(a.FrecuenciaHz);
            b.Nombre.Should().Be(a.Nombre);
            b.Duplex.Should().Be(a.Duplex);
            b.SeparacionHz.Should().Be(a.SeparacionHz);
            b.TipoTono.Should().Be(a.TipoTono);
            b.TonoTxHz10.Should().Be(a.TonoTxHz10);
            b.Modo.Should().Be(a.Modo);
            b.PotenciaVatios.Should().Be(a.PotenciaVatios);
            b.Notas.Should().Be(a.Notas);
        }
    }

    [Fact]
    public void Chirp_AvisosDePerdida_DicenQueCamposNoTienenEquivalente()
    {
        // Arrange
        List<MemoriaRadio> memorias = new() { Completa(0), Completa(1) };
        memorias[1].Modo = "DSTAR";
        memorias[1].Grupo = "Satelites";

        // Act
        IReadOnlyList<AvisoExportacion> avisos = new EscritorMemoriasChirp().AvisosDePerdida(memorias);

        // Assert
        avisos.Should().Contain(a => a.Campo == "Grupo" && a.Afectadas == 2);
        avisos.Should().Contain(a => a.Campo == "Id" && a.Afectadas == 2);
        avisos.Should().Contain(a => a.Campo == "FechaCreacion");
        avisos.Should().Contain(a => a.Campo == "Modo" && a.Afectadas == 1);
        new EscritorMemoriasPropio().AvisosDePerdida(memorias).Should().BeEmpty();
        new EscritorMemoriasChirp().AvisosDePerdida(Array.Empty<MemoriaRadio>()).Should().BeEmpty();
    }

    [Fact]
    public void Csv_CamposConSaltosDeLineaYComillas_MantienenElNumeroDeLineaDeCadaRegistro()
    {
        // Arrange
        string csv = "a,b\n1,\"x\ny\"\n\n3,\"q\"\"r\"\n";

        // Act
        IReadOnlyList<RegistroCsv> r = CsvMemorias.Leer(csv);

        // Assert
        r.Should().HaveCount(3);
        r[1].Linea.Should().Be(2);
        r[1].Campos[1].Should().Be("x\ny");
        r[2].Linea.Should().Be(5);
        r[2].Campos[1].Should().Be("q\"r");
    }

    [Fact]
    public void Rendimiento_QuinientasMemorias_ExportarEImportarTardaMenosDeCincoSegundos()
    {
        // Arrange
        List<MemoriaRadio> memorias = Enumerable.Range(0, 500).Select(Completa).ToList();
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        string chirp = new EscritorMemoriasChirp().Escribir(memorias);
        TimeSpan exportar = reloj.Elapsed;
        reloj.Restart();
        ResultadoLectura r = new LectorMemoriasChirp().Leer(chirp);
        TimeSpan importar = reloj.Elapsed;

        // Assert
        r.Memorias.Should().HaveCount(500);
        exportar.Should().BeLessThan(TimeSpan.FromSeconds(5));
        importar.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }
}
