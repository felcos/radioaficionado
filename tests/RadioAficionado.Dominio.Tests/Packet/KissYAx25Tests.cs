using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Dominio.Tests.Packet;

/// <summary>KISS (escapes, tramas partidas, limites) y AX.25 (direcciones, SSID, repetidores, ida y vuelta con 50 casos).</summary>
public sealed class KissYAx25Tests
{
    // ---------------------------------------------------------------- KISS

    [Fact]
    public void Codificar_ConFendYFescEnLosDatos_LosEscapa()
    {
        // Arrange
        byte[] datos = { 0x01, 0xC0, 0xDB, 0x02 };

        // Act
        byte[] kiss = CodificadorKiss.Codificar(datos);

        // Assert
        kiss.Should().Equal(0xC0, 0x00, 0x01, 0xDB, 0xDC, 0xDB, 0xDD, 0x02, 0xC0);
    }

    [Fact]
    public void Codificar_ConPuertoKiss_LoPoneEnElNibbleAlto()
    {
        // Act
        byte[] kiss = CodificadorKiss.Codificar(new byte[] { 0x41 }, puerto: 3);

        // Assert
        kiss[1].Should().Be(0x30);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(16)]
    public void Codificar_ConPuertoFueraDeRango_Lanza(int puerto)
    {
        // Act
        Action accion = () => CodificadorKiss.Codificar(new byte[] { 1 }, puerto);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Alimentar_ConLaTramaPartidaEnTresLecturas_LaCompletaAlFinal()
    {
        // Arrange
        byte[] kiss = CodificadorKiss.Codificar(new byte[] { 1, 2, 0xC0, 3, 0xDB, 4 });
        DecodificadorKiss decodificador = new();

        // Act
        IReadOnlyList<TramaKiss> a = decodificador.Alimentar(kiss.AsSpan(0, 3));
        IReadOnlyList<TramaKiss> b = decodificador.Alimentar(kiss.AsSpan(3, 4));
        IReadOnlyList<TramaKiss> c = decodificador.Alimentar(kiss.AsSpan(7));

        // Assert
        a.Should().BeEmpty();
        b.Should().BeEmpty();
        c.Should().ContainSingle().Which.Datos.Should().Equal(1, 2, 0xC0, 3, 0xDB, 4);
    }

    [Fact]
    public void Alimentar_ConDosTramasEnUnaLectura_DevuelveLasDos()
    {
        // Arrange
        byte[] uno = CodificadorKiss.Codificar(new byte[] { 1 });
        byte[] dos = CodificadorKiss.Codificar(new byte[] { 2 }, puerto: 1);
        DecodificadorKiss decodificador = new();

        // Act
        IReadOnlyList<TramaKiss> tramas = decodificador.Alimentar(uno.Concat(dos).ToArray());

        // Assert
        tramas.Should().HaveCount(2);
        tramas[1].Puerto.Should().Be(1);
    }

    [Fact]
    public void Alimentar_ConFendRepetidos_IgnoraLasTramasVacias()
    {
        // Arrange
        DecodificadorKiss decodificador = new();

        // Act
        IReadOnlyList<TramaKiss> tramas = decodificador.Alimentar(new byte[] { 0xC0, 0xC0, 0xC0, 0x00, 0x55, 0xC0, 0xC0 });

        // Assert
        tramas.Should().ContainSingle().Which.Datos.Should().Equal(0x55);
    }

    [Fact]
    public void Alimentar_ConEscapeInvalido_DescartaLaTramaYLaCuenta()
    {
        // Arrange
        DecodificadorKiss decodificador = new();

        // Act
        IReadOnlyList<TramaKiss> tramas = decodificador.Alimentar(new byte[] { 0xC0, 0x00, 0x01, 0xDB, 0x99, 0x02, 0xC0 });

        // Assert
        tramas.Should().BeEmpty();
        decodificador.DescartadasInvalidas.Should().Be(1);
    }

    [Fact]
    public void Alimentar_ConUnaTramaMayorQueElMaximo_ADescartaYLaCuenta()
    {
        // Arrange
        DecodificadorKiss decodificador = new(maximoBytes: 32);
        byte[] grande = CodificadorKiss.Codificar(new byte[100]);
        byte[] normal = CodificadorKiss.Codificar(new byte[] { 7 });

        // Act
        IReadOnlyList<TramaKiss> tramas = decodificador.Alimentar(grande.Concat(normal).ToArray());

        // Assert
        decodificador.DescartadasPorTamano.Should().Be(1);
        tramas.Should().ContainSingle().Which.Datos.Should().Equal(7);
    }

    // ---------------------------------------------------------------- AX.25

    [Theory]
    [InlineData("EA4ABC", "EA4ABC", 0, false)]
    [InlineData("EA4ABC-9", "EA4ABC", 9, false)]
    [InlineData("n0call-15", "N0CALL", 15, false)]
    [InlineData("WIDE2-1*", "WIDE2", 1, true)]
    public void TryParse_ConDireccionValida_LaInterpreta(string texto, string indicativo, int ssid, bool repetido)
    {
        // Act
        bool valida = DireccionAx25.TryParse(texto, out DireccionAx25 direccion);

        // Assert
        valida.Should().BeTrue();
        direccion.Should().Be(new DireccionAx25(indicativo, ssid, repetido));
    }

    [Theory]
    [InlineData("")]
    [InlineData("EA4ABCD")]
    [InlineData("EA4ABC-16")]
    [InlineData("EA4ABC-")]
    [InlineData("EA 4ABC")]
    [InlineData("EA4AB!")]
    public void TryParse_ConDireccionInvalida_DevuelveFalse(string texto)
    {
        // Act
        bool valida = DireccionAx25.TryParse(texto, out _);

        // Assert
        valida.Should().BeFalse();
    }

    [Fact]
    public void Codificar_UnaTramaUi_ProduceLosBytesDeAx25()
    {
        // Arrange
        TramaAx25 trama = TramaAx25.CrearUi(new DireccionAx25("APRS"), new DireccionAx25("EA4ABC", 9), Array.Empty<DireccionAx25>(), Encoding.ASCII.GetBytes("!"));

        // Act
        byte[] bytes = ConversorAx25.Codificar(trama);

        // Assert: destino APRS (con C=1), origen EA4ABC-9 (con extension) , control 03, PID F0, informacion
        bytes.Take(7).Should().Equal(0x82, 0xA0, 0xA4, 0xA6, 0x40, 0x40, 0xE0);
        bytes.Skip(7).Take(7).Should().Equal(0x8A, 0x82, 0x68, 0x82, 0x84, 0x86, 0x73);
        bytes.Skip(14).Should().Equal(0x03, 0xF0, 0x21);
    }

    [Fact]
    public void Decodificar_ConLaTramaTruncada_DevuelveNull()
    {
        // Arrange
        byte[] bytes = ConversorAx25.Codificar(TramaAx25.CrearUi(new DireccionAx25("APRS"), new DireccionAx25("EA4ABC"), Array.Empty<DireccionAx25>(), new byte[] { 0x21 }));

        // Act
        TramaAx25? truncada = ConversorAx25.Decodificar(bytes.AsSpan(0, 10));
        TramaAx25? sinPid = ConversorAx25.Decodificar(bytes.AsSpan(0, 15));
        TramaAx25? vacia = ConversorAx25.Decodificar(ReadOnlySpan<byte>.Empty);

        // Assert
        truncada.Should().BeNull();
        sinPid.Should().BeNull();
        vacia.Should().BeNull();
    }

    [Fact]
    public void Decodificar_ConCaracterNoValidoEnElIndicativo_DevuelveNull()
    {
        // Arrange
        byte[] bytes = ConversorAx25.Codificar(TramaAx25.CrearUi(new DireccionAx25("APRS"), new DireccionAx25("EA4ABC"), Array.Empty<DireccionAx25>(), new byte[] { 0x21 }));
        bytes[2] = (byte)('!' << 1);

        // Act
        TramaAx25? trama = ConversorAx25.Decodificar(bytes);

        // Assert
        trama.Should().BeNull();
    }

    [Fact]
    public void Decodificar_ConMasDeOchoRepetidores_DevuelveNull()
    {
        // Arrange: se fuerza una cadena de direcciones sin marca de fin
        List<byte> bytes = new();
        for (int i = 0; i < 12; i++)
        {
            bytes.AddRange(new byte[] { 0x82, 0xA0, 0xA4, 0xA6, 0x40, 0x40, 0x60 });
        }

        bytes.AddRange(new byte[] { 0x03, 0xF0 });

        // Act
        TramaAx25? trama = ConversorAx25.Decodificar(bytes.ToArray());

        // Assert
        trama.Should().BeNull();
    }

    [Fact]
    public void Codificar_ConMasDeOchoRepetidores_Lanza()
    {
        // Arrange
        List<DireccionAx25> ruta = Enumerable.Range(0, 9).Select(_ => new DireccionAx25("WIDE1", 1)).ToList();
        TramaAx25 trama = TramaAx25.CrearUi(new DireccionAx25("APRS"), new DireccionAx25("EA4ABC"), ruta, new byte[] { 0x21 });

        // Act
        Action accion = () => ConversorAx25.Codificar(trama);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ATexto_ConRepetidoresUsados_PoneElAsteriscoEnElUltimoUsado()
    {
        // Arrange
        TramaAx25 trama = TramaAx25.CrearUi(
            new DireccionAx25("APRS"),
            new DireccionAx25("EA4ABC", 9),
            new[] { new DireccionAx25("DIGI", 0, true), new DireccionAx25("WIDE2", 1, false) },
            Encoding.ASCII.GetBytes("!4025.00N/00341.00W>x"));

        // Act
        string texto = ConversorAx25.ATexto(trama);

        // Assert
        texto.Should().Be("EA4ABC-9>APRS,DIGI*,WIDE2-1:!4025.00N/00341.00W>x");
    }

    [Fact]
    public void DeTexto_ConAsteriscoEnElSegundoRepetidor_MarcaTodosLosAnterioresComoUsados()
    {
        // Act
        TramaAx25? trama = ConversorAx25.DeTexto("EA4ABC>APRS,A1,B2*,WIDE2-1:hola");

        // Assert
        trama.Should().NotBeNull();
        trama!.Repetidores.Select(r => r.Repetido).Should().Equal(true, true, false);
    }

    [Theory]
    [InlineData("EA4ABC>APRS:hola", true)]
    [InlineData("EA4ABCDEF>APRS:hola", false)]
    [InlineData("EA4ABC>APRS,W1,W2,W3,W4,W5,W6,W7,W8,W9:hola", false)]
    [InlineData("EA4ABC-16>APRS:hola", false)]
    [InlineData("sin-formato", false)]
    public void DeTexto_ValidaLaForma(string texto, bool valido)
    {
        // Act
        TramaAx25? trama = ConversorAx25.DeTexto(texto);

        // Assert
        (trama is not null).Should().Be(valido);
    }

    public static IEnumerable<object[]> CincuentaCasos()
    {
        string[] origenes = { "EA4ABC", "EA4ABC-9", "N0CALL-15", "W1AW", "EB1XY-7" };
        string[] destinos = { "APRS", "APZRAF", "APRX28", "S32U6T", "APDW17" };
        string[] rutas =
        {
            string.Empty,
            ",WIDE1-1",
            ",WIDE1-1,WIDE2-1",
            ",DIGI*,WIDE2-1",
            ",A1,B2*,WIDE2-2"
        };
        string[] informaciones = { "!4025.00N/00341.00W>Prueba", "::EA4XYZ-9 :Hola{12" };

        int i = 0;
        foreach (string origen in origenes)
        {
            foreach (string ruta in rutas)
            {
                foreach (string info in informaciones)
                {
                    string destino = destinos[i++ % destinos.Length];
                    yield return new object[] { origen + ">" + destino + ruta + ":" + info };
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(CincuentaCasos))]
    public void IdaYVuelta_TextoTramaBytesTramaTexto_ConservaTodosLosCampos(string texto)
    {
        // Arrange
        TramaAx25 original = ConversorAx25.DeTexto(texto)!;

        // Act
        byte[] bytes = ConversorAx25.Codificar(original);
        TramaAx25? decodificada = ConversorAx25.Decodificar(bytes);
        string devuelto = ConversorAx25.ATexto(decodificada!);

        // Assert
        decodificada.Should().NotBeNull();
        decodificada!.Origen.Should().Be(original.Origen);
        decodificada.Destino.Should().Be(original.Destino);
        decodificada.Repetidores.Should().Equal(original.Repetidores);
        decodificada.Control.Should().Be(0x03);
        decodificada.Pid.Should().Be(0xF0);
        decodificada.Informacion.Should().Equal(original.Informacion);
        devuelto.Should().Be(texto);
    }

    [Fact]
    public void CincuentaCasos_SonCincuentaYDistintos()
    {
        // Act
        List<string> casos = CincuentaCasos().Select(c => (string)c[0]).ToList();

        // Assert
        casos.Should().HaveCount(50);
        casos.Distinct().Should().HaveCount(50);
    }

    [Fact]
    public void IdaYVuelta_ConBytesAltosEnLaInformacion_NoPierdeNingunValor()
    {
        // Arrange: informacion de tipo Mic-E con caracteres de control y bytes mayores de 0x7F
        byte[] informacion = Enumerable.Range(0x1C, 0x100 - 0x1C).Select(v => (byte)v).Where(v => v != 0x0A && v != 0x0D).ToArray();
        TramaAx25 trama = TramaAx25.CrearUi(new DireccionAx25("S32U6T"), new DireccionAx25("EA4ABC", 7), Array.Empty<DireccionAx25>(), informacion);

        // Act
        TramaAx25? decodificada = ConversorAx25.Decodificar(ConversorAx25.Codificar(trama));
        TramaAx25? porTexto = ConversorAx25.DeTexto(ConversorAx25.ATexto(trama));

        // Assert
        decodificada!.Informacion.Should().Equal(informacion);
        porTexto!.Informacion.Should().Equal(informacion);
    }

    [Fact]
    public void Familia_SegunElCampoDeControl_EsLaEsperada()
    {
        // Arrange
        DireccionAx25 a = new("APRS");
        DireccionAx25 b = new("EA4ABC");

        // Act / Assert
        new TramaAx25(a, b, Array.Empty<DireccionAx25>(), 0x03, 0xF0, Array.Empty<byte>()).Familia.Should().Be(FamiliaTramaAx25.NoNumerada);
        new TramaAx25(a, b, Array.Empty<DireccionAx25>(), 0x00, 0xF0, Array.Empty<byte>()).Familia.Should().Be(FamiliaTramaAx25.Informacion);
        new TramaAx25(a, b, Array.Empty<DireccionAx25>(), 0x01, null, Array.Empty<byte>()).Familia.Should().Be(FamiliaTramaAx25.Supervision);
        new TramaAx25(a, b, Array.Empty<DireccionAx25>(), 0x03, 0xF0, Array.Empty<byte>()).EsUi.Should().BeTrue();
    }
}
