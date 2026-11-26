using FluentAssertions;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Dominio.Tests.HerramientasExtra;

/// <summary>Validacion de memorias, clasificacion de bandas, despachador de calculadoras, exportacion de texto y catalogo de satelites.</summary>
public sealed class MemoriaYDespachadorTests
{
    private static MemoriaRadio Valida()
    {
        MemoriaRadio m = new() { Nombre = "R0", Grupo = "Repetidores", FrecuenciaHz = 145_600_000, Duplex = ModoDuplex.Menos, SeparacionHz = 600_000, Modo = "fm" };
        ValidadorMemoria.Normalizar(m);
        return m;
    }

    [Fact]
    public void Validar_MemoriaCorrecta_NoDevuelveError()
    {
        // Act
        ErrorMemoria? error = ValidadorMemoria.Validar(Valida());

        // Assert
        error.Should().BeNull();
    }

    [Fact]
    public void Normalizar_ModoEnMinusculasYGrupoVacio_PoneMayusculasYGrupoPorDefecto()
    {
        // Arrange
        MemoriaRadio m = new() { Nombre = "  X ", Grupo = "  ", Modo = " usb ", FrecuenciaHz = 7_100_000 };

        // Act
        ValidadorMemoria.Normalizar(m);

        // Assert
        m.Modo.Should().Be("USB");
        m.Grupo.Should().Be("General");
        m.Nombre.Should().Be("X");
    }

    [Theory]
    [InlineData(0L, "Mem_Err_Frecuencia")]
    [InlineData(-5L, "Mem_Err_Frecuencia")]
    public void Validar_FrecuenciaNoPositiva_Rechaza(long hz, string codigo)
    {
        // Arrange
        MemoriaRadio m = Valida();
        m.FrecuenciaHz = hz;

        // Act
        ErrorMemoria? error = ValidadorMemoria.Validar(m);

        // Assert
        error!.Codigo.Should().Be(codigo);
    }

    [Fact]
    public void Validar_NombreDeMasDeTreintaYDosCaracteres_Rechaza()
    {
        // Arrange
        MemoriaRadio m = Valida();
        m.Nombre = new string('a', 33);

        // Act
        ErrorMemoria? error = ValidadorMemoria.Validar(m);

        // Assert
        error!.Codigo.Should().Be("Mem_Err_NombreLargo");
    }

    [Fact]
    public void Validar_SplitSinFrecuenciaDeTransmision_Rechaza()
    {
        // Arrange
        MemoriaRadio m = Valida();
        m.Duplex = ModoDuplex.Split;
        m.SeparacionHz = null;

        // Act
        ErrorMemoria? error = ValidadorMemoria.Validar(m);

        // Assert
        error!.Codigo.Should().Be("Mem_Err_SplitSinFrecuencia");
    }

    [Theory]
    [InlineData(400)]
    [InlineData(3500)]
    public void Validar_TonoFueraDeRango_Rechaza(int decimas)
    {
        // Arrange
        MemoriaRadio m = Valida();
        m.TipoTono = TipoTono.Tono;
        m.TonoTxHz10 = decimas;

        // Act
        ErrorMemoria? error = ValidadorMemoria.Validar(m);

        // Assert
        error!.Codigo.Should().Be("Mem_Err_Tono");
    }

    [Theory]
    [InlineData(23, true)]
    [InlineData(754, true)]
    [InlineData(89, false)]
    [InlineData(800, false)]
    public void Validar_CodigoDtcs_DebeSerOctalDeHastaTresCifras(int codigo, bool valido)
    {
        // Arrange
        MemoriaRadio m = Valida();
        m.TipoTono = TipoTono.DTCS;
        m.CodigoDtcs = codigo;

        // Act
        ErrorMemoria? error = ValidadorMemoria.Validar(m);

        // Assert
        (error is null).Should().Be(valido);
    }

    [Fact]
    public void Validar_PotenciaNegativa_Rechaza()
    {
        // Arrange
        MemoriaRadio m = Valida();
        m.PotenciaVatios = -1;

        // Act
        ErrorMemoria? error = ValidadorMemoria.Validar(m);

        // Assert
        error!.Codigo.Should().Be("Mem_Err_Potencia");
    }

    [Fact]
    public void FrecuenciaTransmisionHz_MenosYSplit_SeCalculaBien()
    {
        // Arrange
        MemoriaRadio menos = Valida();
        MemoriaRadio split = Valida();
        split.Duplex = ModoDuplex.Split;
        split.SeparacionHz = 147_000_000;

        // Act
        long tx1 = menos.FrecuenciaTransmisionHz();
        long tx2 = split.FrecuenciaTransmisionHz();

        // Assert
        tx1.Should().Be(145_000_000);
        tx2.Should().Be(147_000_000);
    }

    [Fact]
    public void ClaveDuplicado_MismaFrecuenciaModoYTonos_EsIgualAunqueCambieElNombre()
    {
        // Arrange
        MemoriaRadio a = Valida();
        MemoriaRadio b = Valida();
        b.Nombre = "Otro";
        b.Grupo = "Otro grupo";
        MemoriaRadio c = Valida();
        c.TipoTono = TipoTono.Tono;
        c.TonoTxHz10 = 885;

        // Act / Assert
        a.ClaveDuplicado().Should().Be(b.ClaveDuplicado());
        a.ClaveDuplicado().Should().NotBe(c.ClaveDuplicado());
    }

    [Theory]
    [InlineData(145_500_000L, true)]
    [InlineData(7_100_000L, true)]
    [InlineData(433_500_000L, true)]
    [InlineData(446_006_250L, true)]
    [InlineData(156_800_000L, false)]
    [InlineData(100_000_000L, false)]
    public void EsRadioaficion_FrecuenciaDeReferencia_Clasifica(long hz, bool esperado)
    {
        // Act / Assert
        ClasificadorBandasAficion.EsRadioaficion(hz).Should().Be(esperado);
    }

    [Fact]
    public void Calcular_TipoDesconocido_Rechaza()
    {
        // Act
        RespuestaCalculo r = DespachadorCalculos.Calcular("no-existe", new Dictionary<string, string>());

        // Assert
        r.Resultado.CodigoError.Should().Be("Calc_Err_TipoDesconocido");
    }

    [Fact]
    public void Calcular_EntradaFaltanteONoNumerica_RechazaConElCampo()
    {
        // Act
        RespuestaCalculo falta = DespachadorCalculos.Calcular("dipolo", new Dictionary<string, string>());
        RespuestaCalculo texto = DespachadorCalculos.Calcular("dipolo", new Dictionary<string, string> { ["frecuenciaMhz"] = "abc" });

        // Assert
        falta.Resultado.CodigoError.Should().Be("Calc_Err_Falta");
        texto.Resultado.CodigoError.Should().Be("Calc_Err_NoNumerico");
        texto.Resultado.Campo.Should().Be("frecuenciaMhz");
    }

    [Fact]
    public void Calcular_ComaDecimal_SeAceptaIgualQuePunto()
    {
        // Act
        RespuestaCalculo coma = DespachadorCalculos.Calcular("dipolo", new Dictionary<string, string> { ["frecuenciaMhz"] = "7,1", ["factor"] = "0,95" });
        RespuestaCalculo punto = DespachadorCalculos.Calcular("dipolo", new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1", ["factor"] = "0.95" });

        // Assert
        coma.Resultado.Obtener("LongitudTotal").Should().Be(punto.Resultado.Obtener("LongitudTotal"));
    }

    [Fact]
    public void Calcular_TodosLosEjemplosPrecargados_SonValidos()
    {
        // Act / Assert
        foreach (string tipo in DespachadorCalculos.Tipos)
        {
            DespachadorCalculos.Ejemplos.Should().ContainKey(tipo);
            RespuestaCalculo r = DespachadorCalculos.Calcular(tipo, DespachadorCalculos.Ejemplos[tipo]);
            r.Resultado.Valido.Should().BeTrue("el ejemplo de {0} debe calcular", tipo);
            r.Resultado.Valores.Should().NotBeEmpty();
        }
    }

    [Fact]
    public void Calcular_Yagi_DevuelveLosElementos()
    {
        // Act
        RespuestaCalculo r = DespachadorCalculos.Calcular("yagi", new Dictionary<string, string> { ["frecuenciaMhz"] = "144.3", ["elementos"] = "4" });

        // Assert
        r.Elementos.Should().HaveCount(4);
    }

    [Fact]
    public void Calcular_TrazadorRoe_DevuelvePuntosYLineasRechazadas()
    {
        // Act
        RespuestaCalculo r = DespachadorCalculos.Calcular("trazador-roe", new Dictionary<string, string> { ["limiteRoe"] = "2", ["puntos"] = "7.0 3\nxx\n7.1 1.2\n7.2 2.5" });

        // Assert
        r.Puntos.Should().HaveCount(3);
        r.LineasRechazadas.Should().Equal(2);
    }

    [Fact]
    public void Calcular_PerdidaConCableDesconocido_Rechaza()
    {
        // Act
        RespuestaCalculo r = DespachadorCalculos.Calcular("perdida-linea", new Dictionary<string, string> { ["cable"] = "NO-EXISTE", ["longitudMetros"] = "10", ["frecuenciaMhz"] = "14" });

        // Assert
        r.Resultado.CodigoError.Should().Be("Calc_Err_CableDesconocido");
    }

    [Fact]
    public void ExportarTexto_IncluyeEntradasResultadosFormulasEHipotesis()
    {
        // Arrange
        Dictionary<string, string> entradas = new() { ["frecuenciaMhz"] = "7.1", ["factor"] = "0.95" };
        RespuestaCalculo r = DespachadorCalculos.Calcular("dipolo", entradas);

        // Act
        string texto = DespachadorCalculos.ExportarTexto("Mi dipolo", "dipolo", entradas, r.Resultado, "para el jardin");

        // Assert
        texto.Should().Contain("Mi dipolo").And.Contain("[Entradas]").And.Contain("frecuenciaMhz = 7.1").And.Contain("LongitudTotal = 20.05")
            .And.Contain("[Formulas]").And.Contain("[Hipotesis]").And.Contain("para el jardin");
    }

    [Fact]
    public void CatalogoRecepcion_SatelitesYPerfiles_SeBuscanSinDistinguirMayusculasNiEspacios()
    {
        // Act
        SateliteMeteorologico? sat = CatalogoRecepcionSatelites.BuscarSatelite("noaa19");
        PerfilRecepcionSatelite? perfil = CatalogoRecepcionSatelites.BuscarPerfil("lrpt");

        // Assert
        sat!.Nombre.Should().Be("NOAA 19");
        perfil!.Pipeline.Should().Be("meteor_m2-x_lrpt");
        CatalogoRecepcionSatelites.BuscarSatelite("ISS").Should().BeNull();
    }
}
