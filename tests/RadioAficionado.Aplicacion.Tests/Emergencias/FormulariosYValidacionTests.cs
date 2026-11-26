using FluentAssertions;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Tests.Emergencias;

/// <summary>Formularios de fabrica, validador de definiciones (incluidas definiciones hostiles) y validacion de mensajes.</summary>
public sealed class FormulariosYValidacionTests
{
    private const string DefinicionMinima = """
        {
          "codigo": "PRUEBA-1",
          "titulo": { "es": "Prueba", "en": "Test" },
          "fuente": "Propia",
          "campos": [
            { "id": "asunto", "tipo": "texto", "etiqueta": { "es": "Asunto" }, "obligatorio": true },
            { "id": "prioridad", "tipo": "seleccion", "etiqueta": { "es": "Prioridad" },
              "opciones": [ { "valor": "a", "etiqueta": { "es": "Alta" } }, { "valor": "b", "etiqueta": { "es": "Baja" } } ] }
          ]
        }
        """;

    [Fact]
    public void FabricaCrear_DevuelveLosNueveFormulariosPrevistos()
    {
        // Act
        IReadOnlyList<DefinicionFormulario> formularios = FormulariosDeFabrica.Crear();

        // Assert
        formularios.Select(f => f.Codigo).Should().BeEquivalentTo(FormulariosDeFabrica.Codigos);
        formularios.Select(f => f.Codigo).Should().Contain(new[] { "ICS-213", "ICS-213RR", "ICS-214", "ICS-309", "ICS-205", "RADIOGRAMA", "BIENESTAR", "DANOS", "CHECKIN" });
    }

    [Fact]
    public void FabricaCrear_TodosPasanElValidadorYIndicanSuFuente()
    {
        // Act
        List<DefinicionFormulario> formularios = FormulariosDeFabrica.Crear().ToList();

        // Assert
        foreach (DefinicionFormulario f in formularios)
        {
            ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(ValidadorDefinicionesFormulario.Serializar(f));
            r.Errores.Should().BeEmpty("el formulario {0} debe ser valido", f.Codigo);
            f.Fuente.Should().NotBeNullOrWhiteSpace();
            f.Titulo.Should().ContainKeys("es", "en");
            f.Campos.Should().OnlyContain(c => c.Etiqueta.ContainsKey("es") && c.Etiqueta.ContainsKey("en"));
        }
    }

    [Fact]
    public void FabricaIcs213_TieneAlmenosOchoCamposObligatoriosYLaFuenteIndicaQueSeAsumeDominioPublico()
    {
        // Arrange
        DefinicionFormulario ics213 = FormulariosDeFabrica.Crear().Single(f => f.Codigo == "ICS-213");

        // Assert
        ics213.Campos.Count(c => c.Obligatorio).Should().BeGreaterThanOrEqualTo(8);
        ics213.Fuente.Should().Contain("dominio publico");
    }

    [Fact]
    public void Analizar_DefinicionValida_DevuelveLaDefinicion()
    {
        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(DefinicionMinima);

        // Assert
        r.EsValida.Should().BeTrue();
        r.Definicion!.Campos.Should().HaveCount(2);
        r.Definicion.Campos[1].Opciones.Should().HaveCount(2);
    }

    [Fact]
    public void Analizar_SerializarYVolverAAnalizar_ConservaLaDefinicion()
    {
        // Arrange
        DefinicionFormulario original = ValidadorDefinicionesFormulario.Analizar(DefinicionMinima).Definicion!;

        // Act
        ResultadoDefinicion copia = ValidadorDefinicionesFormulario.Analizar(ValidadorDefinicionesFormulario.Serializar(original));

        // Assert
        copia.EsValida.Should().BeTrue();
        copia.Definicion!.Codigo.Should().Be("PRUEBA-1");
        copia.Definicion.Campos.Select(c => c.Id).Should().Equal("asunto", "prioridad");
        copia.Definicion.Campos[0].Obligatorio.Should().BeTrue();
    }

    [Theory]
    [InlineData("", "json_invalido")]
    [InlineData("{ no es json", "json_invalido")]
    [InlineData("[1,2,3]", "json_invalido")]
    public void Analizar_TextoQueNoEsUnObjetoJson_SeRechazaConMotivo(string texto, string codigo)
    {
        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.EsValida.Should().BeFalse();
        r.Errores.Should().Contain(e => e.Codigo == codigo);
    }

    [Fact]
    public void Analizar_JsonConErrorDeSintaxis_IndicaLaLinea()
    {
        // Arrange
        string texto = "{\n  \"codigo\": \"X\",\n  \"titulo\": { \"es\": \"T\" },\n  \"campos\": [ { \"id\": \"a\", ] }\n}";

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Single().Linea.Should().BeGreaterThan(1);
    }

    [Fact]
    public void Analizar_PropiedadDesconocida_SeRechazaConLaLineaYElMotivo()
    {
        // Arrange
        string texto = DefinicionMinima.Replace("\"fuente\": \"Propia\",", "\"fuente\": \"Propia\",\n  \"script\": \"alert(1)\",");

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.EsValida.Should().BeFalse();
        ErrorDefinicion error = r.Errores.Single(e => e.Codigo == "campo_desconocido");
        error.Linea.Should().BeGreaterThan(0);
        error.Motivo.Should().Contain("script");
    }

    [Fact]
    public void Analizar_PropiedadDesconocidaEnUnCampo_SeRechaza()
    {
        // Arrange
        string texto = DefinicionMinima.Replace("\"obligatorio\": true", "\"obligatorio\": true, \"onclick\": \"x\"");

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().Contain(e => e.Codigo == "campo_desconocido" && e.Campo.Contains("onclick"));
    }

    [Theory]
    [InlineData("\"tipo\": \"texto\"", "\"tipo\": \"javascript\"", "tipo_desconocido")]
    [InlineData("\"id\": \"asunto\"", "\"id\": \"Asunto-1\"", "id_invalido")]
    [InlineData("\"codigo\": \"PRUEBA-1\"", "\"codigo\": \"../../etc\"", "codigo_invalido")]
    public void Analizar_ValoresHostiles_SeRechazanConSuCodigo(string buscado, string sustituto, string codigoEsperado)
    {
        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(DefinicionMinima.Replace(buscado, sustituto));

        // Assert
        r.EsValida.Should().BeFalse();
        r.Errores.Should().Contain(e => e.Codigo == codigoEsperado);
    }

    [Fact]
    public void Analizar_IdDuplicado_SeRechaza()
    {
        // Arrange
        string texto = DefinicionMinima.Replace("\"id\": \"prioridad\"", "\"id\": \"asunto\"");

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().Contain(e => e.Codigo == "id_duplicado");
    }

    [Fact]
    public void Analizar_SeleccionSinOpciones_SeRechaza()
    {
        // Arrange
        string texto = """
            { "codigo": "X", "titulo": { "es": "T" },
              "campos": [ { "id": "a", "tipo": "seleccion", "etiqueta": { "es": "A" } } ] }
            """;

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().Contain(e => e.Codigo == "opciones_obligatorias");
    }

    [Fact]
    public void Analizar_OpcionesEnUnCampoQueNoEsSeleccion_SeRechaza()
    {
        // Arrange
        string texto = """
            { "codigo": "X", "titulo": { "es": "T" },
              "campos": [ { "id": "a", "tipo": "texto", "etiqueta": { "es": "A" }, "opciones": [] } ] }
            """;

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().Contain(e => e.Codigo == "tipo_con_opciones");
    }

    [Fact]
    public void Analizar_MinimoMayorQueMaximo_SeRechaza()
    {
        // Arrange
        string texto = """
            { "codigo": "X", "titulo": { "es": "T" },
              "campos": [ { "id": "n", "tipo": "numero", "etiqueta": { "es": "N" }, "minimo": 10, "maximo": 1 } ] }
            """;

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().Contain(e => e.Codigo == "rango_invalido");
    }

    [Fact]
    public void Analizar_CampoSinEtiqueta_SeRechaza()
    {
        // Arrange
        string texto = """
            { "codigo": "X", "titulo": { "es": "T" }, "campos": [ { "id": "a", "tipo": "texto" } ] }
            """;

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().Contain(e => e.Codigo == "etiqueta_obligatoria");
    }

    [Fact]
    public void Analizar_DemasiadosCampos_SeRechaza()
    {
        // Arrange
        string campos = string.Join(",", Enumerable.Range(0, ValidadorDefinicionesFormulario.MaximoCampos + 1).Select(i => "{ \"id\": \"c" + i + "\", \"tipo\": \"texto\", \"etiqueta\": { \"es\": \"C\" } }"));
        string texto = "{ \"codigo\": \"X\", \"titulo\": { \"es\": \"T\" }, \"campos\": [" + campos + "] }";

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().Contain(e => e.Codigo == "demasiados_campos");
    }

    [Fact]
    public void Analizar_DefinicionDemasiadoGrande_SeRechazaSinAnalizarla()
    {
        // Arrange
        string texto = "{\"codigo\":\"X\",\"relleno\":\"" + new string('a', ValidadorDefinicionesFormulario.TamanoMaximoBytes) + "\"}";

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.Errores.Should().ContainSingle(e => e.Codigo == "demasiado_grande");
    }

    [Fact]
    public void Analizar_ProfundidadExcesiva_SeRechazaSinDesbordarLaPila()
    {
        // Arrange
        string texto = new string('[', 5000) + new string(']', 5000);

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.EsValida.Should().BeFalse();
    }

    [Fact]
    public void Analizar_TextosConHtmlOScript_SeAceptanComoDatosSinEjecutarNada()
    {
        // Arrange
        string texto = DefinicionMinima.Replace("\"Asunto\"", "\"<img src=x onerror=alert(1)>\"");

        // Act
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(texto);

        // Assert
        r.EsValida.Should().BeTrue("es un dato; la pantalla lo pinta siempre con textContent");
        r.Definicion!.Campos[0].Etiqueta["es"].Should().Contain("<img");
    }

    [Fact]
    public void Validar_CampoObligatorioVacio_ImpideMarcarloListoPeroNoComoBorrador()
    {
        // Arrange
        DefinicionFormulario definicion = ValidadorDefinicionesFormulario.Analizar(DefinicionMinima).Definicion!;
        Dictionary<string, string> campos = new();

        // Act
        IReadOnlyList<ErrorCampoMensaje> completo = ValidadorMensajeEmergencia.Validar(definicion, campos, completo: true);
        IReadOnlyList<ErrorCampoMensaje> borrador = ValidadorMensajeEmergencia.Validar(definicion, campos, completo: false);

        // Assert
        completo.Should().ContainSingle(e => e.CampoId == "asunto" && e.Codigo == "obligatorio");
        borrador.Should().BeEmpty();
    }

    [Fact]
    public void Validar_CampoDesconocido_SeRechazaTambienEnBorrador()
    {
        // Arrange
        DefinicionFormulario definicion = ValidadorDefinicionesFormulario.Analizar(DefinicionMinima).Definicion!;

        // Act
        IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(definicion, new Dictionary<string, string> { ["otro"] = "x" }, completo: false);

        // Assert
        errores.Should().ContainSingle(e => e.Codigo == "campo_desconocido");
    }

    [Theory]
    [InlineData(TipoCampoFormulario.Numero, "abc", "formato_numero")]
    [InlineData(TipoCampoFormulario.Numero, "NaN", "formato_numero")]
    [InlineData(TipoCampoFormulario.Fecha, "2026-13-40", "formato_fecha")]
    [InlineData(TipoCampoFormulario.Hora, "25:00", "formato_hora")]
    [InlineData(TipoCampoFormulario.FechaHora, "2026-01-01 10:00", "formato_fechahora")]
    [InlineData(TipoCampoFormulario.Casilla, "quizas", "formato_casilla")]
    [InlineData(TipoCampoFormulario.Indicativo, "ABC", "formato_indicativo")]
    [InlineData(TipoCampoFormulario.Telefono, "llamame", "formato_telefono")]
    public void Validar_FormatoIncorrecto_DevuelveElCodigoDelFormato(TipoCampoFormulario tipo, string valor, string codigo)
    {
        // Arrange
        DefinicionFormulario definicion = new() { Codigo = "X", Campos = [new CampoFormulario { Id = "c", Tipo = tipo }] };

        // Act
        IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(definicion, new Dictionary<string, string> { ["c"] = valor }, completo: true);

        // Assert
        errores.Should().ContainSingle(e => e.Codigo == codigo);
    }

    [Theory]
    [InlineData(TipoCampoFormulario.Numero, "12.5")]
    [InlineData(TipoCampoFormulario.Fecha, "2026-11-25")]
    [InlineData(TipoCampoFormulario.Hora, "23:59")]
    [InlineData(TipoCampoFormulario.FechaHora, "2026-11-25T10:30")]
    [InlineData(TipoCampoFormulario.Casilla, "true")]
    [InlineData(TipoCampoFormulario.Indicativo, "EA4ABC/P")]
    [InlineData(TipoCampoFormulario.Telefono, "+34 600 123 456")]
    public void Validar_FormatoCorrecto_NoDaErrores(TipoCampoFormulario tipo, string valor)
    {
        // Arrange
        DefinicionFormulario definicion = new() { Codigo = "X", Campos = [new CampoFormulario { Id = "c", Tipo = tipo }] };

        // Act
        IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(definicion, new Dictionary<string, string> { ["c"] = valor }, completo: true);

        // Assert
        errores.Should().BeEmpty();
    }

    [Fact]
    public void Validar_NumeroFueraDeRangoYOpcionInvalida_SeDetectan()
    {
        // Arrange
        DefinicionFormulario definicion = new()
        {
            Codigo = "X",
            Campos =
            [
                new CampoFormulario { Id = "n", Tipo = TipoCampoFormulario.Numero, Minimo = 1, Maximo = 10 },
                new CampoFormulario { Id = "s", Tipo = TipoCampoFormulario.Seleccion, Opciones = [new OpcionCampo { Valor = "a" }, new OpcionCampo { Valor = "b" }] }
            ]
        };

        // Act
        IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(definicion, new Dictionary<string, string> { ["n"] = "11", ["s"] = "z" }, completo: true);

        // Assert
        errores.Select(e => e.Codigo).Should().BeEquivalentTo("fuera_de_rango", "opcion_invalida");
    }

    [Fact]
    public void Validar_TextoMasLargoQueElLimite_SeRechazaTambienEnBorrador()
    {
        // Arrange
        DefinicionFormulario definicion = new() { Codigo = "X", Campos = [new CampoFormulario { Id = "t", Tipo = TipoCampoFormulario.Texto, LongitudMaxima = 5 }] };

        // Act
        IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(definicion, new Dictionary<string, string> { ["t"] = "demasiado largo" }, completo: false);

        // Assert
        errores.Should().ContainSingle(e => e.Codigo == "demasiado_largo");
    }

    [Fact]
    public void Formatear_ConMensajeDeEjercicio_LlevaLaMarcaYLasEtiquetasDelIdioma()
    {
        // Arrange
        DefinicionFormulario ics213 = FormulariosDeFabrica.Crear().Single(f => f.Codigo == "ICS-213");
        MensajeEmergencia mensaje = new() { Numero = "7", Ejercicio = true, FormularioCodigo = "ICS-213", Campos = new Dictionary<string, string> { ["asunto"] = "Agua", ["para"] = "Mando" } };

        // Act
        string es = ServicioFormularios.Formatear(ics213, mensaje, "es");
        string en = ServicioFormularios.Formatear(ics213, mensaje, "en");

        // Assert
        es.Should().Contain("EJERCICIO").And.Contain("Asunto: Agua").And.Contain("#7");
        en.Should().Contain("EXERCISE").And.Contain("Subject: Agua");
    }

    [Theory]
    [InlineData("uno dos  tres\ncuatro", 4)]
    [InlineData("   ", 0)]
    [InlineData("", 0)]
    public void ContarPalabras_CuentaLasPalabrasSeparadasPorBlancos(string texto, int esperado)
    {
        // Act
        int palabras = ServicioFormularios.ContarPalabras(texto);

        // Assert
        palabras.Should().Be(esperado);
    }

    [Fact]
    public void Deletrear_IndicativoConBarra_UsaElAlfabetoFoneticoYLosDigitos()
    {
        // Act
        string texto = GeneradorLecturaVoz.Deletrear("EA4/P");

        // Assert
        texto.Should().Be("Echo Alfa cuatro barra Papa");
    }

    [Fact]
    public void Preparar_IncluyeRecuentoDePalabrasHoraYMarcaDeEjercicio()
    {
        // Arrange
        DateTimeOffset ahora = new(2026, 11, 25, 10, 30, 0, TimeSpan.Zero);

        // Act
        LecturaVoz lectura = GeneradorLecturaVoz.Preparar("12", "EA4ABC", "Necesitamos agua potable en el refugio", ahora, ejercicio: true, "es");

        // Assert
        lectura.Palabras.Should().Be(6);
        lectura.Texto.Should().Contain("EJERCICIO").And.Contain("6 palabras").And.Contain("1030 UTC").And.Contain("Echo Alfa cuatro Alfa Bravo Charlie").And.Contain("uno dos");
    }

    [Fact]
    public void Preparar_EnIngles_UsaTextosEnIngles()
    {
        // Act
        LecturaVoz lectura = GeneradorLecturaVoz.Preparar("3", null, "Need water", new DateTimeOffset(2026, 1, 1, 9, 5, 0, TimeSpan.Zero), ejercicio: false, "en");

        // Assert
        lectura.Texto.Should().Contain("Message number three").And.Contain("2 words").And.Contain("0905 UTC").And.Contain("End of message");
    }

    [Fact]
    public void SobreIntercambio_ComponerYLeer_ReconstruyeElMensajeConSuIdentificador()
    {
        // Arrange
        MensajeEmergencia original = new() { Incidente = "Riada", Numero = "5", FormularioCodigo = "ICS-213", Ejercicio = true, Campos = new Dictionary<string, string> { ["asunto"] = "Puente cortado" } };

        // Act
        string cuerpo = SobreIntercambioEmergencias.Componer(original, "texto legible");
        bool leido = SobreIntercambioEmergencias.TryLeer(cuerpo, out MensajeEmergencia? copia);

        // Assert
        leido.Should().BeTrue();
        copia!.Id.Should().Be(original.Id);
        copia.Incidente.Should().Be("Riada");
        copia.Ejercicio.Should().BeTrue();
        copia.Campos["asunto"].Should().Be("Puente cortado");
        cuerpo.Should().StartWith("texto legible");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("correo normal sin bloque")]
    [InlineData("---RA-EMG-1---\n{ roto")]
    [InlineData("---RA-EMG-1---\n{\"v\":2,\"id\":\"x\"}")]
    public void SobreIntercambio_TryLeer_ConCuerposQueNoSonDeEmergencias_DevuelveFalso(string? cuerpo)
    {
        // Act
        bool leido = SobreIntercambioEmergencias.TryLeer(cuerpo, out MensajeEmergencia? mensaje);

        // Assert
        leido.Should().BeFalse();
        mensaje.Should().BeNull();
    }

    [Theory]
    [InlineData(1, 5, 300, 5)]
    [InlineData(2, 5, 300, 10)]
    [InlineData(3, 5, 300, 20)]
    [InlineData(10, 5, 300, 300)]
    [InlineData(40, 5, 300, 300)]
    public void Espera_CreceDeFormaExponencialConTope(int intentos, int baseSeg, int maxSeg, int esperadoSeg)
    {
        // Act
        TimeSpan espera = ColaMensajes.Espera(intentos, baseSeg, maxSeg);

        // Assert
        espera.Should().Be(TimeSpan.FromSeconds(esperadoSeg));
    }

    [Fact]
    public void ResumenAprs_NoSuperaSesentaYSieteCaracteresNiRevelaDatosDeBienestar()
    {
        // Arrange
        MensajeEmergencia largo = new() { Numero = "12", FormularioCodigo = "ICS-213", Campos = new Dictionary<string, string> { ["asunto"] = new string('x', 200) } };
        MensajeEmergencia bienestar = new() { Numero = "13", FormularioCodigo = "BIENESTAR", Campos = new Dictionary<string, string> { ["persona"] = "Maria Lopez", ["texto"] = "herida" } };

        // Act
        string resumenLargo = CanalAprs.Resumen(largo);
        string resumenBienestar = CanalAprs.Resumen(bienestar);

        // Assert
        resumenLargo.Length.Should().Be(CanalAprs.MaximoCaracteres);
        resumenBienestar.Should().Be("EMG #13 BIENESTAR");
    }
}
