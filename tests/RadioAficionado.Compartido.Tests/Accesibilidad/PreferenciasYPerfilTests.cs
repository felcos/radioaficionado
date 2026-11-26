using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Compartido.Accesibilidad;
using RadioAficionado.Compartido.Comandos;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Accesibilidad;

/// <summary>Perfil de bajo consumo, descriptores de estado, preferencias de accesibilidad y contraste del foco y de los estados en todos los temas.</summary>
public class PreferenciasYPerfilTests
{
    [Fact]
    public void PerfilBajo_LimitaFotogramasYEspaciaLasConsultas()
    {
        // Assert
        PerfilConsumo.Bajo.FotogramasMaximosGrafico.Should().BeLessThan(PerfilConsumo.Normal.FotogramasMaximosGrafico);
        PerfilConsumo.Bajo.MultiplicadorIntervalos.Should().BeGreaterThan(PerfilConsumo.Normal.MultiplicadorIntervalos);
        PerfilConsumo.Bajo.AnimacionesActivas.Should().BeFalse();
        PerfilConsumo.Bajo.EfectosVisuales.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, 1000, 3000)]
    [InlineData(false, 1000, 1000)]
    [InlineData(true, 250, 750)]
    public void AjustarIntervalo_AplicaElMultiplicadorDelPerfil(bool bajo, int intervalo, int esperado)
    {
        // Act
        int ajustado = PerfilConsumo.Para(bajo).AjustarIntervalo(intervalo);

        // Assert
        ajustado.Should().Be(esperado);
    }

    [Fact]
    public void AjustarIntervalo_ConIntervaloNoPositivo_Lanza()
    {
        // Act
        Action accion = () => PerfilConsumo.Normal.AjustarIntervalo(0);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void IntervaloEntreFotogramas_BajoConsumo_EsMayorQueNormal()
    {
        // Assert
        PerfilConsumo.Bajo.IntervaloEntreFotogramasMs().Should().BeGreaterThan(PerfilConsumo.Normal.IntervaloEntreFotogramasMs());
        PerfilConsumo.Bajo.IntervaloEntreFotogramasMs().Should().Be(125);
    }

    [Fact]
    public void DescriptoresDeEstado_TodosLlevanIconoYTextoNoSoloColor()
    {
        // Assert
        DescriptorEstado.Todos.Should().HaveCount(Enum.GetValues<TipoEstado>().Length);
        DescriptorEstado.Todos.Should().OnlyContain(d => d.Icono.Length > 0 && d.ClaveTexto.StartsWith("Acc_Estado_", StringComparison.Ordinal));
        DescriptorEstado.Todos.Select(d => d.Icono).Distinct().Should().HaveCount(DescriptorEstado.Todos.Count, "cada estado se distingue por su simbolo, no solo por el color");
    }

    [Fact]
    public void DescriptorEstado_Componer_AnadeElPrefijoHablado()
    {
        // Act
        string texto = DescriptorEstado.De(TipoEstado.Error).Componer("Error", "sin conexion");
        string soloPrefijo = DescriptorEstado.De(TipoEstado.Correcto).Componer("Correcto", " ");

        // Assert
        texto.Should().Be("Error: sin conexion");
        soloPrefijo.Should().Be("Correcto");
    }

    [Fact]
    public void DescriptorEstado_ErrorYTransmision_SonUrgentes()
    {
        // Assert
        DescriptorEstado.De(TipoEstado.Error).Urgente.Should().BeTrue();
        DescriptorEstado.De(TipoEstado.Transmitiendo).Urgente.Should().BeTrue();
        DescriptorEstado.De(TipoEstado.Info).Urgente.Should().BeFalse();
    }

    [Fact]
    public void Preferencias_PorDefecto_AnunciosSiVozNoYConsumoNormal()
    {
        // Act
        PreferenciasAccesibilidad prefs = PreferenciasAccesibilidad.PorDefecto;

        // Assert
        prefs.Anuncios.Should().BeTrue();
        prefs.AvisosVoz.Should().BeFalse("la voz es opcional y esta apagada por defecto");
        prefs.BajoConsumo.Should().BeFalse();
        prefs.EventosDeVoz.Should().Be(new EventosVoz());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no es json")]
    [InlineData("[1,2]")]
    [InlineData("{ \"version\": 99 }")]
    public void Leer_ContenidoIlegibleOFuturo_DevuelveLosValoresPorDefecto(string? json)
    {
        // Act
        PreferenciasAccesibilidad prefs = PreferenciasAccesibilidad.Leer(json);

        // Assert
        prefs.Should().BeEquivalentTo(PreferenciasAccesibilidad.PorDefecto);
    }

    [Fact]
    public void EscribirYLeer_IdaYVuelta_ConservaLasPreferencias()
    {
        // Arrange
        GestorAtajos gestor = new();
        gestor.CrearEsquema("Concurso");
        gestor.Asignar("tx-mensaje-1", "F9");
        PreferenciasAccesibilidad original = new(Anuncios: false, AvisosVoz: true, Voz: new EventosVoz(Llamada: false), BajoConsumo: true, Atajos: gestor.Instantanea());

        // Act
        PreferenciasAccesibilidad leida = PreferenciasAccesibilidad.Leer(original.Escribir());

        // Assert
        leida.Anuncios.Should().BeFalse();
        leida.AvisosVoz.Should().BeTrue();
        leida.EventosDeVoz.Llamada.Should().BeFalse();
        leida.BajoConsumo.Should().BeTrue();
        GestorAtajos.Desde(leida.Atajos).AtajoDe("tx-mensaje-1").Should().Be("F9");
    }

    [Fact]
    public void Leer_ConAtajosInvalidosEnElFichero_LosDescarta()
    {
        // Arrange
        const string Json = "{\"version\":1,\"atajos\":{\"version\":1,\"activo\":\"Mio\",\"esquemas\":{\"Mio\":{\"tx-mensaje-1\":\"Ctrl+W\",\"tx-mensaje-2\":\"F10\"}}}}";

        // Act
        PreferenciasAccesibilidad prefs = PreferenciasAccesibilidad.Leer(Json);
        GestorAtajos gestor = GestorAtajos.Desde(prefs.Atajos);

        // Assert
        gestor.AtajoDe("tx-mensaje-1").Should().Be("F1");
        gestor.AtajoDe("tx-mensaje-2").Should().Be("F10");
    }

    [Fact]
    public void CatalogoComoJson_ContieneTodosLosComandosYEscapaElMarcado()
    {
        // Act
        string json = PreferenciasAccesibilidad.CatalogoComoJson(c => c.Id == "ayuda-atajos" ? "<b>\"x\"</b>" : c.Nombre);
        using JsonDocument documento = JsonDocument.Parse(json);

        // Assert
        documento.RootElement.GetArrayLength().Should().Be(CatalogoComandos.Todos.Count);
        json.Should().NotContain("<b>", "el JSON se incrusta en una etiqueta script: los angulos salen escapados");
        documento.RootElement.EnumerateArray().First(e => e.GetProperty("id").GetString() == "ayuda-atajos").GetProperty("nombre").GetString().Should().Be("<b>\"x\"</b>");
    }

    [Fact]
    public void Temas_ElFocoTieneContrasteSuficienteSobreTodasLasSuperficies()
    {
        // Act
        List<string> fallos = new();
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            foreach (string superficie in new[] { NombresToken.Fondo, NombresToken.FondoElevado, NombresToken.FondoHundido })
            {
                double razon = CalculadorContraste.Razon(tema.Valor(NombresToken.Foco), tema.Valor(superficie));
                if (razon < GeneradorDePares.MinimoComponentes)
                {
                    fallos.Add($"{tema.Id}: foco sobre {superficie} = {razon:F2}");
                }
            }
        }

        // Assert
        fallos.Should().BeEmpty("el anillo de foco es un componente de interfaz: minimo 3:1 (WCAG 1.4.11)");
    }

    [Fact]
    public void Temas_LosTextosDeEstadoTienenContrasteAASobreSuSuperficie()
    {
        // Arrange
        (string Texto, string Fondo)[] pares =
        {
            (NombresToken.CorrectoTexto, NombresToken.CorrectoFondo),
            (NombresToken.ErrorTexto, NombresToken.ErrorFondo),
            (NombresToken.AvisoTexto, NombresToken.AvisoFondo),
            (NombresToken.InfoTexto, NombresToken.InfoFondo)
        };

        // Act
        List<string> fallos = new();
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            foreach ((string texto, string fondo) in pares)
            {
                double razon = CalculadorContraste.Razon(tema.Valor(texto), tema.Valor(fondo));
                double minimo = tema.AltoContraste ? GeneradorDePares.MinimoAaa : GeneradorDePares.MinimoAa;
                if (razon < minimo)
                {
                    fallos.Add($"{tema.Id}: {texto} sobre {fondo} = {razon:F2} (minimo {minimo})");
                }
            }
        }

        // Assert
        fallos.Should().BeEmpty();
    }

    [Fact]
    public void Temas_TextoPrincipalYTenueCumplenAASobreElFondo_YAltoContrasteAAA()
    {
        // Act
        List<string> fallos = new();
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            double minimo = tema.AltoContraste ? GeneradorDePares.MinimoAaa : GeneradorDePares.MinimoAa;
            foreach (string token in new[] { NombresToken.Texto, NombresToken.TextoTenue })
            {
                double razon = CalculadorContraste.Razon(tema.Valor(token), tema.Valor(NombresToken.Fondo));
                if (razon < minimo)
                {
                    fallos.Add($"{tema.Id}: {token} sobre fondo = {razon:F2} (minimo {minimo})");
                }
            }
        }

        // Assert
        fallos.Should().BeEmpty();
    }
}
