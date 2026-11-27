using FluentAssertions;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Mobile.ViewModels;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.Tests.Remoto;

/// <summary>
/// Alineacion del catalogo de emergencias del movil con los formularios de fabrica del Servicio: la estacion de casa rechaza como
/// <c>campos_invalidos</c> cualquier mensaje cuyos campos no coincidan, asi que el movil no puede desalinearse nunca.
/// </summary>
public sealed class AlineacionFormulariosEmergenciaTests
{
    private static DefinicionFormulario Fabrica(string codigo)
        => FormulariosDeFabrica.Crear().Single(d => d.Codigo == codigo);

    public static IEnumerable<object[]> Codigos() => FormulariosEmergenciaMovil.CodigosOfrecidos.Select(c => new object[] { c });

    [Fact]
    public void Catalogo_OfreceLosFormulariosEsperados()
    {
        // Assert
        FormulariosEmergenciaMovil.Todos.Select(f => f.Codigo).Should().Equal(FormulariosEmergenciaMovil.CodigosOfrecidos);
        FormulariosEmergenciaMovil.CodigosOfrecidos.Should().Contain(new[] { "ICS-213", "CHECKIN", "BIENESTAR", "DANOS", "ICS-213RR", "ICS-214", "RADIOGRAMA" });
        FormulariosEmergenciaMovil.CodigosOfrecidos.Should().OnlyContain(c => FormulariosDeFabrica.Codigos.Contains(c));
    }

    [Theory]
    [MemberData(nameof(Codigos))]
    public void Catalogo_CadaCampo_CoincideConLaDefinicionDeFabrica(string codigo)
    {
        // Arrange
        DefinicionFormulario fabrica = Fabrica(codigo);

        // Act
        FormularioEmergenciaMovil movil = FormulariosEmergenciaMovil.Buscar(codigo)!;

        // Assert
        movil.Campos.Select(c => c.Id).Should().Equal(fabrica.Campos.Select(c => c.Id), "mismos ids y mismo orden");
        for (int i = 0; i < fabrica.Campos.Count; i++)
        {
            CampoFormulario esperado = fabrica.Campos[i];
            CampoFormularioMovil actual = movil.Campos[i];
            actual.Tipo.Should().Be(esperado.Tipo, esperado.Id);
            actual.Obligatorio.Should().Be(esperado.Obligatorio, esperado.Id);
            actual.Definicion.LongitudMaxima.Should().Be(esperado.LongitudMaxima, esperado.Id);
            actual.Definicion.Minimo.Should().Be(esperado.Minimo, esperado.Id);
            actual.Definicion.Maximo.Should().Be(esperado.Maximo, esperado.Id);
            if (esperado.Tipo == TipoCampoFormulario.Seleccion)
            {
                actual.Opciones.Should().Equal(esperado.Opciones.Select(o => o.Valor), esperado.Id);
            }
            else if (esperado.Tipo == TipoCampoFormulario.Casilla)
            {
                actual.Opciones.Should().BeEquivalentTo(new[] { "true", "false" }, esperado.Id);
            }
            else
            {
                actual.Opciones.Should().BeNull(esperado.Id);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Codigos))]
    public void Validar_ValoresDeMuestraValidos_TambienLosAceptaElValidadorDelServicio(string codigo)
    {
        // Arrange
        FormularioEmergenciaMovil movil = FormulariosEmergenciaMovil.Buscar(codigo)!;
        Dictionary<string, string> valores = movil.Campos.ToDictionary(c => c.Id, c => Muestra(c), StringComparer.Ordinal);

        // Act
        IReadOnlyList<string> erroresMovil = FormulariosEmergenciaMovil.Validar(movil, valores, out Dictionary<string, string> saneados);
        IReadOnlyList<ErrorCampoMensaje> erroresServicio = ValidadorMensajeEmergencia.Validar(Fabrica(codigo), saneados, completo: true);

        // Assert
        erroresMovil.Should().BeEmpty();
        erroresServicio.Should().BeEmpty("lo que el movil acepta, la estacion de casa lo acepta");
    }

    [Theory]
    [MemberData(nameof(Codigos))]
    public void Validar_SinValores_DaLosMismosErroresQueElServicio(string codigo)
    {
        // Act
        IReadOnlyList<ErrorCampoMensaje> movil = FormulariosEmergenciaMovil.ValidarDetallado(FormulariosEmergenciaMovil.Buscar(codigo)!, new Dictionary<string, string>(), out _);
        IReadOnlyList<ErrorCampoMensaje> servicio = ValidadorMensajeEmergencia.Validar(Fabrica(codigo), new Dictionary<string, string>(), completo: true);

        // Assert
        movil.Should().BeEquivalentTo(servicio);
        movil.Select(e => e.CampoId).Should().BeEquivalentTo(Fabrica(codigo).Campos.Where(c => c.Obligatorio).Select(c => c.Id));
    }

    [Fact]
    public void Validar_FormatosDelServicio_SeRechazanEnElMovilConSuCodigo()
    {
        // Arrange
        FormularioEmergenciaMovil rr = FormulariosEmergenciaMovil.Buscar("ICS-213RR")!;
        Dictionary<string, string> valores = rr.Campos.ToDictionary(c => c.Id, c => Muestra(c), StringComparer.Ordinal);
        valores["cantidad"] = "0";
        valores["fecha_hora"] = "27/11/2026";

        // Act
        IReadOnlyList<ErrorCampoMensaje> errores = FormulariosEmergenciaMovil.ValidarDetallado(rr, valores, out _);

        // Assert
        errores.Should().BeEquivalentTo(new[] { new ErrorCampoMensaje("cantidad", "fuera_de_rango"), new ErrorCampoMensaje("fecha_hora", "formato_fechahora") });
    }

    [Fact]
    public void Casilla_OfreceSiNoConValoresDelServicio()
    {
        // Arrange
        CampoFormularioMovil campo = FormulariosEmergenciaMovil.Buscar("CHECKIN")!.Campos.Single(c => c.Id == "trae_trafico");

        // Assert
        campo.Opciones.Should().Equal("true", "false");
        campo.EtiquetaOpcion("true", "es").Should().Be("Sí");
        campo.EtiquetaOpcion("false", "en").Should().Be("No");
    }

    [Fact]
    public void Textos_ErroresYSugerencias_TienenEsYEn()
    {
        // Arrange
        string[] codigos = { "obligatorio", "demasiado_largo", "formato_numero", "fuera_de_rango", "formato_fecha", "formato_hora", "formato_fechahora", "opcion_invalida", "formato_casilla", "formato_indicativo", "formato_telefono" };

        // Act
        List<string> sinTexto = codigos.Select(c => "emerg.err." + c).Append("emerg.ilegible.aviso")
            .Where(k => string.IsNullOrWhiteSpace(TextosMovil.De(k, "es")) || string.IsNullOrWhiteSpace(TextosMovil.De(k, "en")))
            .ToList();

        // Assert
        sinTexto.Should().BeEmpty();
    }

    // ------------------------------------------------------------------ Panel

    [Fact]
    public async Task Panel_ErrorDeFormato_MuestraElMensajeEspecificoDelCampo()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        PanelEmergenciasMobileViewModel panel = new(cola, new ApiFalsa(), new RelayFalso { Estado = EstadoConexionRelay.Desconectado }, new TextosMovil(), new HiloUiInmediato());
        panel.FormularioElegido = panel.Formularios.Single(f => f.Codigo == "RADIOGRAMA");
        Dictionary<string, string> valores = panel.FormularioElegido.Definicion.Campos.ToDictionary(c => c.Id, c => Muestra(c), StringComparer.Ordinal);
        valores["fecha"] = "27 NOV";
        foreach (CampoItem c in panel.Campos)
        {
            if (c.EsLista)
            {
                c.OpcionElegida = c.Opciones.Single(o => o.Valor == valores[c.Id]);
            }
            else
            {
                c.Valor = valores[c.Id];
            }
        }

        // Act
        await panel.EnviarAsync();

        // Assert
        panel.Campos.Single(c => c.Id == "fecha").Error.Should().Be(panel.Textos["emerg.err.formato_fecha"]);
        panel.Campos.Single(c => c.Id == "fecha").Sugerencia.Should().Be("AAAA-MM-DD");
        cola.Mensajes.Should().BeEmpty();
    }

    [Fact]
    public async Task Panel_ColaIlegible_AvisaConIconoTextoYCopiaDelArchivo()
    {
        // Arrange: cola cifrada con una clave y almacen seguro que ya no la devuelve.
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil original = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        await original.InicializarAsync();
        original.Encolar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["estado"] = "ok", ["hora"] = "10:30" });
        ColaEmergenciasMovil sinClave = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));

        // Act
        PanelEmergenciasMobileViewModel panel = new(sinClave, new ApiFalsa(), new RelayFalso { Estado = EstadoConexionRelay.Desconectado }, new TextosMovil(), new HiloUiInmediato());
        await panel.InicioCola;

        // Assert
        panel.DatosIlegiblesAviso.Should().BeTrue();
        panel.DatosIlegiblesTexto.Should().Contain("cola-emergencias.ilegible").And.Contain("memoria");
    }

    [Fact]
    public async Task Panel_ColaIlegible_EnIngles_AvisaEnIngles()
    {
        // Arrange
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil original = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        await original.InicializarAsync();
        original.Encolar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["estado"] = "ok", ["hora"] = "10:30" });
        ColaEmergenciasMovil sinClave = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        TextosMovil textos = new() { Idioma = "en" };

        // Act
        PanelEmergenciasMobileViewModel panel = new(sinClave, new ApiFalsa(), new RelayFalso { Estado = EstadoConexionRelay.Desconectado }, textos, new HiloUiInmediato());
        await panel.InicioCola;

        // Assert
        panel.DatosIlegiblesTexto.Should().Contain("memory").And.Contain("cola-emergencias.ilegible");
    }

    [Fact]
    public async Task Panel_ColaLegible_NoMuestraElAvisoDeColaIlegible()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));

        // Act
        PanelEmergenciasMobileViewModel panel = new(cola, new ApiFalsa(), new RelayFalso { Estado = EstadoConexionRelay.Desconectado }, new TextosMovil(), new HiloUiInmediato());
        await panel.InicioCola;

        // Assert
        panel.DatosIlegiblesAviso.Should().BeFalse();
        panel.DatosIlegiblesTexto.Should().BeEmpty();
    }

    private static string Muestra(CampoFormularioMovil campo) => Muestra(campo.Definicion);

    private static string Muestra(CampoFormulario campo)
    {
        return campo.Tipo switch
        {
            TipoCampoFormulario.Numero => Math.Max(5, campo.Minimo ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
            TipoCampoFormulario.Fecha => "2026-11-27",
            TipoCampoFormulario.Hora => "10:30",
            TipoCampoFormulario.FechaHora => "2026-11-27T10:30",
            TipoCampoFormulario.Seleccion => campo.Opciones[0].Valor,
            TipoCampoFormulario.Casilla => "true",
            TipoCampoFormulario.Indicativo => "EA4ABC",
            TipoCampoFormulario.Telefono => "+34 600 000 000",
            _ => "Texto de prueba"
        };
    }
}
