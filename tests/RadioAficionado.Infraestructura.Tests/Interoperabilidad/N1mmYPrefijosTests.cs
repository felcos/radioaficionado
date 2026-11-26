using System.Text;
using FluentAssertions;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Tests.Interoperabilidad;

/// <summary>Mensajes XML de N1MM+ (ejemplos de la documentacion oficial), interpretacion segura y fichero de prefijos.</summary>
public sealed class N1mmYPrefijosTests
{
    private const string ContactoOficial = """
        <?xml version="1.0" encoding="utf-8"?>
        <contactinfo>
        	<app>N1MM</app>
        	<contestname>CWOPS</contestname>
        	<contestnr>73</contestnr>
        	<timestamp>2020-01-17 16:43:38</timestamp>
        	<mycall>W2XYZ</mycall>
        	<band>3.5</band>
        	<rxfreq>352519</rxfreq>
        	<txfreq>352519</txfreq>
        	<operator></operator>
        	<mode>CW</mode>
        	<call>W1AW</call>
        	<countryprefix>K</countryprefix>
        	<continent>NA</continent>
        	<snt>599</snt>
        	<rcv>599</rcv>
        	<gridsquare></gridsquare>
        	<comment>prueba</comment>
        	<IsOriginal>False</IsOriginal>
        	<ID>f9ffac4fcd3e479ca86e137df1338531</ID>
        	<oldtimestamp>2020-01-17 16:43:38</oldtimestamp>
        	<oldcall>W1AW</oldcall>
        </contactinfo>
        """;

    private static byte[] Bytes(string xml) => Encoding.UTF8.GetBytes(xml);

    [Fact]
    public void Analizar_ContactoOficial_InterpretaCamposYUnidades()
    {
        // Act
        ResultadoN1mm resultado = ParserN1mmXml.Analizar(Bytes(ContactoOficial), 16384);

        // Assert
        resultado.Valido.Should().BeTrue(resultado.Motivo);
        ContactoN1mm contacto = resultado.Contacto!;
        contacto.Tipo.Should().Be(TipoMensajeN1mm.Contacto);
        contacto.Indicativo.Should().Be("W1AW");
        contacto.IndicativoPropio.Should().Be("W2XYZ");
        contacto.FrecuenciaHz.Should().Be(3_525_190, "la frecuencia de N1MM+ va en unidades de 10 Hz");
        contacto.Marca.Should().Be(new DateTimeOffset(2020, 1, 17, 16, 43, 38, TimeSpan.Zero));
        contacto.Modo.Should().Be("CW");
        contacto.Id.Should().Be("f9ffac4fcd3e479ca86e137df1338531");
    }

    [Fact]
    public void Analizar_ReemplazoYBorrado_SeClasificanPorElElementoRaiz()
    {
        // Arrange
        string reemplazo = ContactoOficial.Replace("contactinfo", "contactreplace", StringComparison.Ordinal);
        string borrado = """
            <?xml version="1.0" encoding="utf-8"?>
            <contactdelete><app>N1MM</app><timestamp>2020-01-17 16:43:38</timestamp><mycall>W2XYZ</mycall><band>3.5</band><call>W1AW</call><ID>a1b2</ID></contactdelete>
            """;

        // Act
        ResultadoN1mm r1 = ParserN1mmXml.Analizar(Bytes(reemplazo), 16384);
        ResultadoN1mm r2 = ParserN1mmXml.Analizar(Bytes(borrado), 16384);

        // Assert
        r1.Contacto!.Tipo.Should().Be(TipoMensajeN1mm.Reemplazo);
        r2.Contacto!.Tipo.Should().Be(TipoMensajeN1mm.Borrado);
        r2.Contacto.Indicativo.Should().Be("W1AW");
    }

    [Fact]
    public void Analizar_HoraConEspaciosComoEnLaDocumentacion_SeAcepta()
    {
        // Arrange: la documentacion oficial muestra "16 :43:38" en los ejemplos de reemplazo y borrado
        string xml = ContactoOficial.Replace("<timestamp>2020-01-17 16:43:38</timestamp>", "<timestamp>2020-01-17 16 :43:38</timestamp>", StringComparison.Ordinal);

        // Act
        ResultadoN1mm resultado = ParserN1mmXml.Analizar(Bytes(xml), 16384);

        // Assert
        resultado.Valido.Should().BeTrue();
    }

    [Fact]
    public void Analizar_RadioInfo_InterpretaFrecuencias()
    {
        // Arrange
        string xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><RadioInfo><app>N1MM</app><StationName>CW-80m</StationName><RadioNr>1</RadioNr><Freq>352211</Freq><TXFreq>352211</TXFreq><Mode>CW</Mode><IsTransmitting>False</IsTransmitting></RadioInfo>";

        // Act
        ResultadoN1mm resultado = ParserN1mmXml.Analizar(Bytes(xml), 16384);

        // Assert
        resultado.Radio!.FrecuenciaHz.Should().Be(3_522_110);
        resultado.Radio.Transmitiendo.Should().BeFalse();
    }

    [Theory]
    [InlineData("<!DOCTYPE contactinfo [<!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\">]><contactinfo><call>&xxe;</call></contactinfo>")]
    [InlineData("<!DOCTYPE lol [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]><contactinfo><call>&b;</call></contactinfo>")]
    [InlineData("<contactinfo><call>W1AW</call><timestamp>2020-01-17 16:43:38</timestamp>")]
    [InlineData("<contactinfo><call>W1AW")]
    [InlineData("no es xml")]
    [InlineData("")]
    [InlineData("<otro><call>W1AW</call></otro>")]
    public void Analizar_EntidadesExternasIncompletoOHostil_SeDescarta(string xml)
    {
        // Act
        ResultadoN1mm resultado = ParserN1mmXml.Analizar(Bytes(xml), 16384);

        // Assert
        resultado.Valido.Should().BeFalse();
        resultado.Motivo.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Analizar_SuperaElTamanoMaximo_SeDescarta()
    {
        // Arrange
        string xml = ContactoOficial.Replace("<comment>prueba</comment>", "<comment>" + new string('x', 200) + "</comment>", StringComparison.Ordinal);

        // Act
        ResultadoN1mm resultado = ParserN1mmXml.Analizar(Bytes(xml), 400);

        // Assert
        resultado.Valido.Should().BeFalse();
        resultado.Motivo.Should().Contain("tamano");
    }

    [Theory]
    [InlineData("<call>NO ES UN INDICATIVO!</call><timestamp>2020-01-17 16:43:38</timestamp><rxfreq>352519</rxfreq>")]
    [InlineData("<call>W1AW</call><timestamp>ayer</timestamp><rxfreq>352519</rxfreq>")]
    [InlineData("<call>W1AW</call><timestamp>2020-01-17 16:43:38</timestamp><rxfreq>-5</rxfreq>")]
    [InlineData("<call>W1AW</call><timestamp>2020-01-17 16:43:38</timestamp><rxfreq>abc</rxfreq>")]
    public void Analizar_CamposInvalidos_SeDescarta(string cuerpo)
    {
        // Act
        ResultadoN1mm resultado = ParserN1mmXml.Analizar(Bytes("<contactinfo>" + cuerpo + "</contactinfo>"), 16384);

        // Assert
        resultado.Valido.Should().BeFalse();
    }

    [Fact]
    public void Analizar_200DatagramasHostiles_NingunoLanzaNiSeAcepta()
    {
        // Arrange
        Random azar = new(1234);
        int aceptados = 0;

        // Act
        for (int i = 0; i < 200; i++)
        {
            byte[] datos = new byte[azar.Next(0, 3000)];
            azar.NextBytes(datos);
            ResultadoN1mm resultado = ParserN1mmXml.Analizar(datos, 16384);
            if (resultado.Valido)
            {
                aceptados++;
            }
        }

        // Assert
        aceptados.Should().Be(0);
    }

    [Fact]
    public void Formateador_Contacto_EsXmlQueElParserVuelveAInterpretar()
    {
        // Arrange
        Qso qso = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), new DateTimeOffset(2025, 3, 2, 18, 30, 15, TimeSpan.Zero), Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, "-12", 5, new Localizador("JO31"), "Comentario <con> & caracteres");
        qso.Completar(new DateTimeOffset(2025, 3, 2, 18, 31, 0, TimeSpan.Zero), "-08");

        // Act
        string xml = FormateadorN1mm.CrearContacto(qso, "RadioAficionadoEstacion");
        ResultadoN1mm leido = ParserN1mmXml.Analizar(Bytes(xml), 16384);

        // Assert
        leido.Valido.Should().BeTrue(leido.Motivo);
        leido.Contacto!.Indicativo.Should().Be("DL1ABC");
        leido.Contacto.FrecuenciaHz.Should().Be(14_074_000);
        leido.Contacto.Modo.Should().Be("FT8");
        leido.Contacto.Localizador.Should().Be("JO31");
        leido.Contacto.Id.Should().Be(qso.Id.ToString("N"));
        xml.Should().Contain("<StationName>RadioAficionado</StationName>", "el nombre de estacion se acota a 15 caracteres");
    }

    private const string CtyMuestra = """
        Spain:                    14:  37:  EU:   40.00:     4.00:    -1.0:  EA:
            EA,=EA4TST/MM;
        Canary Islands:           33:  36:  AF:   28.30:    16.50:     0.0:  EA8:
            EA8;
        United States:            05:  08:  NA:   37.53:    91.67:     5.0:  K:
            AA,K,N,W,K6(3)[6],K7(3)[6],=W1AW(5),
            VER20260101;
        """;

    [Fact]
    public void Prefijos_FicheroValido_ResuelveExactoPrefijoLargoYExcepcionDeZona()
    {
        // Act
        ResultadoCargaPrefijos carga = CargadorPrefijos.Cargar(CtyMuestra, "fecha", entidadesMinimas: 1);
        ResolutorEntidadesPrefijos resolutor = new(carga.Tabla!, new ResolutorEntidadesCatalogo());

        // Assert
        carga.Error.Should().BeNull();
        carga.Entidades.Should().Be(3);
        carga.Tabla!.Version.Should().Be("2026-01-01");
        resolutor.Resolver("EA8ABC").Entidad!.Nombre.Should().Be("Canary Islands");
        resolutor.Resolver("EA4ABC").Entidad!.Nombre.Should().Be("Spain");
        resolutor.Resolver("K6ABC").ZonaCq.Should().Be(3);
        resolutor.Resolver("K6ABC").ZonaSegura.Should().BeTrue();
        resolutor.Resolver("W1AW").ZonaCq.Should().Be(5);
        resolutor.Resolver("W2ABC").ZonaSegura.Should().BeFalse("en una entidad con varias zonas, un prefijo sin excepcion no afirma la zona");
    }

    [Theory]
    [InlineData("Spain: 14: 37: EU: 40.00: 4.00:")]
    [InlineData("Spain:  99:  37:  EU:   40.00:     4.00:    -1.0:  EA:\n    EA;")]
    [InlineData("Spain:  14:  37:  EU:   40.00:     4.00:    -1.0:  EA:\n    EA,EB")]
    [InlineData("   EA;")]
    [InlineData("Spain:  14:  37:  EU:   abc:     4.00:    -1.0:  EA:\n    EA;")]
    [InlineData("")]
    public void Prefijos_FicheroDanado_DevuelveErrorYNoTabla(string texto)
    {
        // Act
        ResultadoCargaPrefijos carga = CargadorPrefijos.Cargar(texto, "x", entidadesMinimas: 1);

        // Assert
        carga.Tabla.Should().BeNull();
        carga.Error.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void ServicioTablaPrefijos_FicheroDanado_ConservaLaTablaAnterior()
    {
        // Arrange
        ProveedorResolutorEntidades proveedor = new();
        ServicioTablaPrefijos servicio = new(proveedor);
        servicio.Aplicar(CargadorPrefijos.Cargar(CtyMuestra, "v1", 1), "cty.dat");

        // Act
        ResultadoCargaPrefijos mala = servicio.Aplicar(CargadorPrefijos.Cargar("basura", "v2", 1), "malo.dat");

        // Assert
        mala.Tabla.Should().BeNull();
        servicio.Version.Should().Be("2026-01-01");
        servicio.Ruta.Should().Be("cty.dat");
    }

    [Fact]
    public async Task ServicioTablaPrefijos_CargarDesdeFichero_UsaLaFechaDelFicheroSiNoHayVersion()
    {
        // Arrange
        string ruta = Path.Combine(Path.GetTempPath(), $"cty-{Guid.NewGuid():N}.dat");
        await File.WriteAllTextAsync(ruta, CtyMuestra.Replace("VER20260101", string.Empty, StringComparison.Ordinal).Replace("=W1AW(5),", "=W1AW(5)", StringComparison.Ordinal));
        ProveedorResolutorEntidades proveedor = new();
        ServicioTablaPrefijos servicio = new(proveedor);

        try
        {
            // Act
            ResultadoCargaPrefijos carga = await servicio.CargarAsync(ruta, CancellationToken.None);

            // Assert (el minimo de 50 entidades rechaza una muestra tan pequena)
            carga.Tabla.Should().BeNull();
            carga.Error.Should().Contain("entidades");
        }
        finally
        {
            File.Delete(ruta);
        }
    }
}
