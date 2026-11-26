using System.Text.Json.Nodes;
using FluentAssertions;
using RadioAficionado.Compartido.Temas;
using Xunit;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests de exportar e importar temas propios: solo datos, color estricto, suma de control, tamano maximo y contraste (Fase 7).
/// Los que tocan el registro estatico comparten coleccion para no pisarse.
/// </summary>
[Collection("RegistroTemasPropios")]
public sealed class ArchivoTemaPropioTests : IDisposable
{
    public ArchivoTemaPropioTests()
    {
        RegistroTemasPropios.Vaciar();
    }

    public void Dispose()
    {
        RegistroTemasPropios.Vaciar();
    }

    private static string FicheroValido(string nombre = "Mi tema") =>
        ArchivoTemaPropio.Exportar(CatalogoTemas.TemaPorDefecto, nombre);

    /// <summary>Reescribe un fichero modificando su cuerpo y recalculando la suma (para probar validaciones posteriores a la suma).</summary>
    private static string ConSumaValida(Action<JsonObject> modificar)
    {
        JsonObject objeto = (JsonObject)JsonNode.Parse(FicheroValido())!;
        objeto.Remove("suma");
        modificar(objeto);
        // La suma se calcula igual que en el exportador: se importa el cuerpo reexportado.
        string provisional = objeto.ToJsonString();
        return AnadirSuma(provisional);
    }

    private static string AnadirSuma(string cuerpoSinSuma)
    {
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(cuerpoSinSuma));
        JsonObject objeto = (JsonObject)JsonNode.Parse(cuerpoSinSuma)!;
        objeto["suma"] = Convert.ToHexString(hash).ToLowerInvariant();
        return objeto.ToJsonString();
    }

    [Fact]
    public void Importar_FicheroExportado_EsValidoYMantieneLosValores()
    {
        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(FicheroValido("Mi tema"));

        // Assert
        resultado.Correcta.Should().BeTrue(string.Join("; ", resultado.Errores));
        resultado.Tema!.Id.Should().Be("propio-mi-tema");
        resultado.Tema.Propio.Should().BeTrue();
        resultado.Tema.Tokens[NombresToken.Texto].Should().Be(CatalogoTemas.TemaPorDefecto.Tokens[NombresToken.Texto]);
    }

    [Fact]
    public void Importar_CadaTemaDelCatalogoExportado_SeImportaSinErrores()
    {
        // Act
        List<ResultadoImportacionTema> resultados = CatalogoTemas.Todos
            .Select(t => ArchivoTemaPropio.Importar(ArchivoTemaPropio.Exportar(t)))
            .ToList();

        // Assert
        resultados.Should().OnlyContain(r => r.Correcta);
    }

    [Fact]
    public void Importar_SumaAlterada_SeRechazaPorOrigenDudoso()
    {
        // Arrange
        string alterado = FicheroValido().Replace("#13203a", "#13203b", StringComparison.Ordinal);

        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(alterado);

        // Assert
        resultado.Correcta.Should().BeFalse();
        resultado.Errores.Should().ContainSingle(e => e.StartsWith("suma:", StringComparison.Ordinal));
    }

    [Fact]
    public void Importar_ValorQueNoEsColor_SeRechazaSinInyectarCss()
    {
        // Arrange
        string fichero = ConSumaValida(o => o["tokens"]!["texto"] = "red;} body{display:none}/*");

        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(fichero);

        // Assert
        resultado.Correcta.Should().BeFalse();
        resultado.Errores.Should().Contain(e => e.StartsWith("tokens.texto", StringComparison.Ordinal));
    }

    [Fact]
    public void Importar_ColorConCanalAlfaOFormatoCorto_SeRechaza()
    {
        // Arrange
        string conAlfa = ConSumaValida(o => o["tokens"]!["fondo"] = "#ffffff80");
        string corto = ConSumaValida(o => o["tokens"]!["fondo"] = "#fff");

        // Assert
        ArchivoTemaPropio.Importar(conAlfa).Correcta.Should().BeFalse();
        ArchivoTemaPropio.Importar(corto).Correcta.Should().BeFalse();
    }

    [Fact]
    public void Importar_FicheroMayorDe64Kb_SeRechaza()
    {
        // Arrange
        string grande = new string('x', ValidadorColor.TamanoMaximoTemaBytes + 10);

        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(grande);

        // Assert
        resultado.Errores.Should().ContainSingle(e => e.Contains("64 KB", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no es json")]
    [InlineData("[1,2,3]")]
    [InlineData("{}")]
    public void Importar_ContenidoInvalido_NoLanzaYDevuelveErrores(string contenido)
    {
        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(contenido);

        // Assert
        resultado.Correcta.Should().BeFalse();
        resultado.Errores.Should().NotBeEmpty();
    }

    [Fact]
    public void Importar_TemaSinContrasteSuficiente_SeRechazaConLaListaDePares()
    {
        // Arrange: texto casi igual al fondo
        string fichero = ConSumaValida(o => o["tokens"]!["texto"] = o["tokens"]!["fondo"]!.GetValue<string>());

        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(fichero);

        // Assert
        resultado.Correcta.Should().BeFalse();
        resultado.Errores.Should().Contain(e => e.StartsWith("contraste:", StringComparison.Ordinal));
    }

    [Fact]
    public void Importar_FiltroDeTeselasNoPermitido_SeRechaza()
    {
        // Arrange
        string fichero = ConSumaValida(o => o["filtroTeselas"] = "url(http://malo)");

        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(fichero);

        // Assert
        resultado.Errores.Should().Contain(e => e.StartsWith("filtroTeselas", StringComparison.Ordinal));
    }

    [Fact]
    public void Importar_NombreConCaracteresDeControl_SeRechaza()
    {
        // Arrange
        string fichero = ConSumaValida(o => o["nombre"] = "Malo\u0007");

        // Act
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(fichero);

        // Assert
        resultado.Errores.Should().Contain(e => e.StartsWith("nombre", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Mi Tema Azul", "mi-tema-azul")]
    [InlineData("  Ñandú & Co.  ", "nandu-co")]
    [InlineData("!!!", "tema")]
    public void Normalizar_Nombre_ProduceKebabCase(string nombre, string esperado)
    {
        // Act / Assert
        ArchivoTemaPropio.Normalizar(nombre).Should().Be(esperado);
    }

    [Fact]
    public void Registro_TemaImportado_SeResuelveDesdeElCatalogo()
    {
        // Arrange
        DefinicionTema tema = ArchivoTemaPropio.Importar(FicheroValido("Azul club")).Tema!;

        // Act
        bool registrado = RegistroTemasPropios.Registrar(tema);

        // Assert
        registrado.Should().BeTrue();
        CatalogoTemas.EsPreferenciaValida("propio-azul-club").Should().BeTrue();
        CatalogoTemas.Resolver("propio-azul-club").Nombre.Should().Be("Azul club");
    }

    [Fact]
    public void Registro_TemaSinPrefijoOSinMarcaPropio_NoSeRegistraYNoPisaAlCatalogo()
    {
        // Act
        bool registrado = RegistroTemasPropios.Registrar(CatalogoTemas.TemaPorDefecto);

        // Assert
        registrado.Should().BeFalse();
        CatalogoTemas.Resolver("azul-claro").Propio.Should().BeFalse();
    }

    [Fact]
    public void Registro_MasDelMaximo_RechazaElSiguiente()
    {
        // Arrange
        for (int i = 0; i < RegistroTemasPropios.MaximoTemas; i++)
        {
            RegistroTemasPropios.Registrar(ArchivoTemaPropio.Importar(FicheroValido("Tema " + i)).Tema!).Should().BeTrue();
        }

        // Act
        bool desbordado = RegistroTemasPropios.Registrar(ArchivoTemaPropio.Importar(FicheroValido("Uno mas")).Tema!);

        // Assert
        desbordado.Should().BeFalse();
    }

    [Fact]
    public void Registro_TemaRegistrado_AparecenEnLaHojaYEnElArranque()
    {
        // Arrange
        RegistroTemasPropios.Registrar(ArchivoTemaPropio.Importar(FicheroValido("Azul club")).Tema!);

        // Act
        string hoja = ExportadorTemaCss.HojaConPropios();
        string arranque = RecursosTemas.ScriptArranque;

        // Assert
        hoja.Should().Contain(":root[data-tema=\"propio-azul-club\"]");
        arranque.Should().Contain("\"propio-azul-club\"");
        ExportadorTemaCss.HojaDelCatalogo.Should().NotContain("propio-azul-club");
    }

    [Fact]
    public void Registro_VersionConPropios_CambiaAlImportar()
    {
        // Arrange
        string antes = ExportadorTemaCss.VersionConPropios();

        // Act
        RegistroTemasPropios.Registrar(ArchivoTemaPropio.Importar(FicheroValido("Azul club")).Tema!);

        // Assert
        ExportadorTemaCss.VersionConPropios().Should().NotBe(antes);
    }

    [Fact]
    public void Registro_Quitar_EliminaElTemaYLaPreferenciaDejaDeSerValida()
    {
        // Arrange
        RegistroTemasPropios.Registrar(ArchivoTemaPropio.Importar(FicheroValido("Azul club")).Tema!);

        // Act
        bool quitado = RegistroTemasPropios.Quitar("propio-azul-club");

        // Assert
        quitado.Should().BeTrue();
        CatalogoTemas.EsPreferenciaValida("propio-azul-club").Should().BeFalse();
    }

    [Fact]
    public void OpcionTema_Construir_IncluyeLosTemasPropios()
    {
        // Arrange
        RegistroTemasPropios.Registrar(ArchivoTemaPropio.Importar(FicheroValido("Azul club")).Tema!);

        // Act
        IReadOnlyList<OpcionTema> opciones = OpcionTema.Construir();

        // Assert
        opciones.Should().Contain(o => o.Id == "propio-azul-club");
    }
}
