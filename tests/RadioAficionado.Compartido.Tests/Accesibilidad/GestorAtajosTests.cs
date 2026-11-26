using FluentAssertions;
using RadioAficionado.Compartido.Accesibilidad;
using RadioAficionado.Compartido.Comandos;

namespace RadioAficionado.Compartido.Tests.Accesibilidad;

/// <summary>Normalizacion de atajos y gestion de esquemas, conflictos, restauracion, exportacion e importacion.</summary>
public class GestorAtajosTests
{
    [Theory]
    [InlineData("F1", "F1")]
    [InlineData("f12", "F12")]
    [InlineData("ctrl+k", "Ctrl+k")]
    [InlineData("Control+Shift+K", "Ctrl+Shift+k")]
    [InlineData("shift+ctrl+a", "Ctrl+Shift+a")]
    [InlineData("Esc", "Escape")]
    [InlineData("g  o", "g o")]
    [InlineData("?", "?")]
    [InlineData("Shift+?", "?")]
    [InlineData("Ctrl++", "Ctrl++")]
    [InlineData("numpad5", "Numpad5")]
    [InlineData("F24", "F24")]
    [InlineData("alt+arrowup", "Alt+ArrowUp")]
    public void Normalizar_FormasEquivalentes_DanLaMismaFormaNormal(string entrada, string esperado)
    {
        // Act
        string? resultado = NormalizadorAtajo.Normalizar(entrada);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Ctrl+k")]
    [InlineData("Hyper+k")]
    [InlineData("F25")]
    [InlineData("Ctrl+Shift")]
    [InlineData("a b c")]
    public void Normalizar_Invalidos_DevuelveNull(string? entrada)
    {
        // Act
        string? resultado = NormalizadorAtajo.Normalizar(entrada);

        // Assert
        resultado.Should().BeNull();
    }

    [Theory]
    [InlineData("Ctrl+W", MotivoAtajoInvalido.Reservado)]
    [InlineData("Alt+F4", MotivoAtajoInvalido.Reservado)]
    [InlineData("Meta+e", MotivoAtajoInvalido.Reservado)]
    [InlineData("g Ctrl+t", MotivoAtajoInvalido.Reservado)]
    [InlineData("a b c", MotivoAtajoInvalido.DemasiadosAcordes)]
    [InlineData("", MotivoAtajoInvalido.Vacio)]
    [InlineData("Hyper+k", MotivoAtajoInvalido.Formato)]
    [InlineData("Ctrl+K", MotivoAtajoInvalido.Ninguno)]
    public void Validar_DevuelveElMotivoEsperado(string atajo, MotivoAtajoInvalido esperado)
    {
        // Act
        MotivoAtajoInvalido motivo = NormalizadorAtajo.Validar(atajo, out string? normalizado);

        // Assert
        motivo.Should().Be(esperado);
        (normalizado is null).Should().Be(esperado != MotivoAtajoInvalido.Ninguno);
    }

    [Fact]
    public void CatalogoDeFabrica_NoTieneConflictosNiAtajosReservados()
    {
        // Arrange
        GestorAtajos gestor = new();

        // Assert
        gestor.Conflictos().Should().BeEmpty();
        List<string> invalidos = CatalogoComandos.Todos
            .Where(c => c.Atajo is not null && NormalizadorAtajo.Validar(c.Atajo, out string? normalizado) != MotivoAtajoInvalido.Ninguno)
            .Select(c => c.Id)
            .ToList();
        invalidos.Should().BeEmpty();
    }

    [Fact]
    public void AtajoDe_EsquemaDeFabrica_DevuelveElDelCatalogo()
    {
        // Arrange
        GestorAtajos gestor = new();

        // Assert
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F1");
        gestor.AtajoDe("parar-tx").Should().Be("Escape");
        gestor.AtajoDe("paleta-comandos").Should().Be("Ctrl+k");
        gestor.AtajoDe("ir-logbook").Should().Be("g l");
    }

    [Fact]
    public void Asignar_EnEsquemaDeFabrica_EsRechazado()
    {
        // Arrange
        GestorAtajos gestor = new();

        // Act
        ResultadoAsignacion resultado = gestor.Asignar("tx-mensaje-1", "F9");

        // Assert
        resultado.Estado.Should().Be(EstadoAsignacion.EsquemaDeFabrica);
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F1");
    }

    [Fact]
    public void Asignar_AtajoLibre_CambiaElAtajoDelComando()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Concurso");

        // Act
        ResultadoAsignacion resultado = gestor.Asignar("tx-mensaje-1", "F9");

        // Assert
        resultado.Estado.Should().Be(EstadoAsignacion.Asignado);
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F9");
        new GestorAtajos().AtajoDe("tx-mensaje-1").Should().Be("F1");
    }

    [Fact]
    public void Asignar_AtajoYaUsado_DevuelveConflictoYNoGuardaNada()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Concurso");

        // Act
        ResultadoAsignacion resultado = gestor.Asignar("tx-mensaje-1", "F2");

        // Assert
        resultado.Estado.Should().Be(EstadoAsignacion.Conflicto);
        resultado.ComandosEnConflicto.Should().Equal("tx-mensaje-2");
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F1");
        gestor.AtajoDe("tx-mensaje-2").Should().Be("F2");
    }

    [Fact]
    public void Asignar_ConflictoConfirmado_QuitaElAtajoAlOtroComando()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Concurso");

        // Act
        ResultadoAsignacion resultado = gestor.Asignar("tx-mensaje-1", "F2", sustituir: true);

        // Assert
        resultado.Estado.Should().Be(EstadoAsignacion.Asignado);
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F2");
        gestor.AtajoDe("tx-mensaje-2").Should().BeNull();
        gestor.Conflictos().Should().BeEmpty();
    }

    [Fact]
    public void Asignar_PrefijoDeUnaSecuencia_EsConflicto()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Pruebas");

        // Act
        ResultadoAsignacion resultado = gestor.Asignar("ayuda-atajos", "g");

        // Assert
        resultado.Estado.Should().Be(EstadoAsignacion.Conflicto);
        resultado.ComandosEnConflicto.Should().Contain("ir-logbook");
    }

    [Fact]
    public void Asignar_AmbitoOperacionNoChocaConOtroOperacionDistintoPeroSiConGlobal()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Pruebas");

        // Act
        ResultadoAsignacion conGlobal = gestor.Asignar("tx-mensaje-1", "Ctrl+k");

        // Assert
        conGlobal.Estado.Should().Be(EstadoAsignacion.Conflicto);
        conGlobal.ComandosEnConflicto.Should().Equal("paleta-comandos");
    }

    [Theory]
    [InlineData("Ctrl+W", MotivoAtajoInvalido.Reservado)]
    [InlineData("Hyper+x", MotivoAtajoInvalido.Formato)]
    public void Asignar_AtajoInvalidoOReservado_EsInvalido(string atajo, MotivoAtajoInvalido motivo)
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Pruebas");

        // Act
        ResultadoAsignacion resultado = gestor.Asignar("tx-mensaje-1", atajo);

        // Assert
        resultado.Estado.Should().Be(EstadoAsignacion.Invalido);
        resultado.Motivo.Should().Be(motivo);
    }

    [Fact]
    public void Asignar_ComandoDesconocido_DevuelveComandoDesconocido()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Pruebas");

        // Act
        ResultadoAsignacion resultado = gestor.Asignar("no-existe", "F9");

        // Assert
        resultado.Estado.Should().Be(EstadoAsignacion.ComandoDesconocido);
    }

    [Fact]
    public void Asignar_NuloOVacio_DejaElComandoSinAtajo()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Pruebas");

        // Act
        gestor.Asignar("tx-mensaje-6", null);

        // Assert
        gestor.AtajoDe("tx-mensaje-6").Should().BeNull();
    }

    [Fact]
    public void RestaurarPorDefecto_VuelveALosValoresDeFabrica()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Concurso");
        gestor.Asignar("tx-mensaje-1", "F9");

        // Act
        gestor.RestaurarPorDefecto();

        // Assert
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F1");
    }

    [Fact]
    public void CambiarDeEsquema_CambiaLosAtajosAlInstante()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Concurso");
        gestor.Asignar("tx-mensaje-1", "F9");

        // Act
        gestor.Activar(GestorAtajos.EsquemaDefecto);
        string? enFabrica = gestor.AtajoDe("tx-mensaje-1");
        gestor.Activar("Concurso");
        string? enConcurso = gestor.AtajoDe("tx-mensaje-1");

        // Assert
        enFabrica.Should().Be("F1");
        enConcurso.Should().Be("F9");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<script>")]
    [InlineData("defecto")]
    public void CrearEsquema_ConNombreInvalidoORepetido_Falla(string nombre)
    {
        // Arrange
        GestorAtajos gestor = new();

        // Act
        bool creado = gestor.CrearEsquema(nombre);

        // Assert
        creado.Should().BeFalse();
    }

    [Fact]
    public void CrearEsquema_MasDelMaximo_Falla()
    {
        // Arrange
        GestorAtajos gestor = new();
        for (int i = 0; i < GestorAtajos.MaximoEsquemas; i++)
        {
            gestor.CrearEsquema("Esquema " + i).Should().BeTrue();
        }

        // Act
        bool creado = gestor.CrearEsquema("Uno mas");

        // Assert
        creado.Should().BeFalse();
    }

    [Fact]
    public void Eliminar_EsquemaActivo_VuelveAlDeFabrica()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Concurso");

        // Act
        bool eliminado = gestor.Eliminar("Concurso");

        // Assert
        eliminado.Should().BeTrue();
        gestor.Activo.Should().Be(GestorAtajos.EsquemaDefecto);
        gestor.Eliminar(GestorAtajos.EsquemaDefecto).Should().BeFalse();
    }

    [Fact]
    public void ExportarEImportar_IdaYVuelta_ReproduceLosEsquemas()
    {
        // Arrange
        GestorAtajos origen = new();
        origen.CrearEsquema("Concurso");
        origen.Asignar("tx-mensaje-1", "F9");
        origen.Asignar("tx-mensaje-6", null);
        string json = origen.Exportar();

        // Act
        GestorAtajos destino = new();
        ResultadoImportacionAtajos resultado = destino.Importar(json);

        // Assert
        resultado.Error.Should().BeNull();
        resultado.Esquemas.Should().Equal("Concurso");
        destino.Activo.Should().Be("Concurso");
        destino.AtajoDe("tx-mensaje-1").Should().Be("F9");
        destino.AtajoDe("tx-mensaje-6").Should().BeNull();
        destino.AtajoDe("tx-mensaje-2").Should().Be("F2");
    }

    [Theory]
    [InlineData("esto no es json")]
    [InlineData("[]")]
    [InlineData("{ \"version\": 99, \"activo\": \"x\", \"esquemas\": {} }")]
    public void Importar_FicheroIlegibleOFuturo_SeRechazaSinCambiarNada(string json)
    {
        // Arrange
        GestorAtajos gestor = new();

        // Act
        ResultadoImportacionAtajos resultado = gestor.Importar(json);

        // Assert
        resultado.Error.Should().NotBeNull();
        gestor.Esquemas.Should().Equal(GestorAtajos.EsquemaDefecto);
    }

    [Fact]
    public void Importar_FicheroDemasiadoGrande_SeRechaza()
    {
        // Arrange
        GestorAtajos gestor = new();
        string grande = new('x', GestorAtajos.TamanoMaximoImportacion + 1);

        // Act
        ResultadoImportacionAtajos resultado = gestor.Importar(grande);

        // Assert
        resultado.Error.Should().Be("tamano");
    }

    [Fact]
    public void Importar_AtajosInvalidosYComandosDesconocidos_SeIgnoranYSeCuentan()
    {
        // Arrange
        const string Json = "{\"version\":1,\"activo\":\"Mio\",\"esquemas\":{\"Mio\":{\"tx-mensaje-1\":\"Ctrl+W\",\"no-existe\":\"F9\",\"tx-mensaje-2\":\"Hyper+x\",\"tx-mensaje-3\":\"F10\"}}}";
        GestorAtajos gestor = new();

        // Act
        ResultadoImportacionAtajos resultado = gestor.Importar(Json);

        // Assert
        resultado.AtajosIgnorados.Should().Be(3);
        gestor.AtajoDe("tx-mensaje-3").Should().Be("F10");
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F1");
    }

    [Fact]
    public void Importar_EsquemaConConflictos_AvisaDeLosConflictos()
    {
        // Arrange
        const string Json = "{\"version\":1,\"activo\":\"Mio\",\"esquemas\":{\"Mio\":{\"tx-mensaje-1\":\"F2\"}}}";
        GestorAtajos gestor = new();

        // Act
        ResultadoImportacionAtajos resultado = gestor.Importar(Json);

        // Assert
        resultado.Conflictos.Should().ContainSingle().Which.Should().Contain("tx-mensaje-1");
    }

    [Fact]
    public void Importar_NombreDeFabrica_NoSobrescribeElEsquemaDeFabrica()
    {
        // Arrange
        const string Json = "{\"version\":1,\"activo\":\"defecto\",\"esquemas\":{\"defecto\":{\"tx-mensaje-1\":\"F9\"}}}";
        GestorAtajos gestor = new();

        // Act
        gestor.Importar(Json);

        // Assert
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F1");
        gestor.Esquemas.Should().Equal(GestorAtajos.EsquemaDefecto);
    }

    [Fact]
    public void ComandoPara_RespetaElAmbito()
    {
        // Arrange
        GestorAtajos gestor = new();

        // Act
        ComandoInterfaz? enOperacion = gestor.ComandoPara("F1", AmbitoComando.Operacion);
        ComandoInterfaz? enGlobal = gestor.ComandoPara("F1", AmbitoComando.Global);

        // Assert
        enOperacion!.Id.Should().Be("tx-mensaje-1");
        enGlobal.Should().BeNull();
    }
}
