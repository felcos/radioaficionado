using FluentAssertions;
using RadioAficionado.Compartido.Temas;
using Xunit;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests de la programacion del tema por hora o puesta de sol, del calculo solar y del simulador de daltonismo (Fase 7).
/// </summary>
public sealed class ProgramacionYSimuladorTests
{
    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    [Fact]
    public void TemaEn_Desactivada_DevuelveNull()
    {
        // Arrange
        ProgramacionTema p = new();

        // Act
        string? tema = p.TemaEn(DateTimeOffset.UtcNow, _utc, null, null);

        // Assert
        tema.Should().BeNull();
    }

    [Theory]
    [InlineData(21, 0, "oscuro")]
    [InlineData(3, 30, "oscuro")]
    [InlineData(7, 0, "azul-claro")]
    [InlineData(12, 0, "azul-claro")]
    [InlineData(19, 59, "azul-claro")]
    [InlineData(20, 0, "oscuro")]
    public void TemaEn_ModoHoraCruzandoMedianoche_ElijeDiaONoche(int hora, int minuto, string esperado)
    {
        // Arrange
        ProgramacionTema p = new(ProgramacionTema.ModoHora, "azul-claro", "oscuro", "20:00", "07:00");
        DateTimeOffset ahora = new(2026, 11, 26, hora, minuto, 0, TimeSpan.Zero);

        // Act
        string? tema = p.TemaEn(ahora, _utc, null, null);

        // Assert
        tema.Should().Be(esperado);
    }

    [Fact]
    public void TemaEn_ModoHoraSinCruzarMedianoche_RespetaLaFranja()
    {
        // Arrange
        ProgramacionTema p = new(ProgramacionTema.ModoHora, "azul-claro", "oscuro", "13:00", "15:00");

        // Assert
        p.TemaEn(new DateTimeOffset(2026, 11, 26, 14, 0, 0, TimeSpan.Zero), _utc, null, null).Should().Be("oscuro");
        p.TemaEn(new DateTimeOffset(2026, 11, 26, 16, 0, 0, TimeSpan.Zero), _utc, null, null).Should().Be("azul-claro");
    }

    [Fact]
    public void TemaEn_ZonaHoraria_UsaLaHoraLocal()
    {
        // Arrange
        TimeZoneInfo zona = TimeZoneInfo.CreateCustomTimeZone("prueba", TimeSpan.FromHours(5), "prueba", "prueba");
        ProgramacionTema p = new(ProgramacionTema.ModoHora, "azul-claro", "oscuro", "20:00", "07:00");

        // Act: 17:00 UTC = 22:00 local
        string? tema = p.TemaEn(new DateTimeOffset(2026, 11, 26, 17, 0, 0, TimeSpan.Zero), zona, null, null);

        // Assert
        tema.Should().Be("oscuro");
    }

    [Fact]
    public void TemaEn_ModoSol_UsaSalidaYPuestaDeSolDeLaEstacion()
    {
        // Arrange: Madrid en junio, dia largo (sol de ~04:50 a ~19:30 UTC)
        ProgramacionTema p = new(ProgramacionTema.ModoSol, "azul-claro", "oscuro");
        DateTimeOffset mediodia = new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero);
        DateTimeOffset nocheAunConLuz = new(2026, 6, 21, 19, 0, 0, TimeSpan.Zero);
        DateTimeOffset nocheCerrada = new(2026, 6, 21, 21, 0, 0, TimeSpan.Zero);

        // Assert
        p.TemaEn(mediodia, _utc, 40.4, -3.7).Should().Be("azul-claro");
        p.TemaEn(nocheAunConLuz, _utc, 40.4, -3.7).Should().Be("azul-claro");
        p.TemaEn(nocheCerrada, _utc, 40.4, -3.7).Should().Be("oscuro");
    }

    [Fact]
    public void TemaEn_ModoSolConDesplazamiento_AdelantaElCambio()
    {
        // Arrange
        ProgramacionTema p = new(ProgramacionTema.ModoSol, "azul-claro", "oscuro", DesplazamientoMinutos: -120);
        DateTimeOffset ahora = new(2026, 6, 21, 18, 0, 0, TimeSpan.Zero);

        // Act
        string? tema = p.TemaEn(ahora, _utc, 40.4, -3.7);

        // Assert
        tema.Should().Be("oscuro");
    }

    [Fact]
    public void TemaEn_ModoSolSinPosicion_CaeALaFranjaHoraria()
    {
        // Arrange
        ProgramacionTema p = new(ProgramacionTema.ModoSol, "azul-claro", "oscuro", "20:00", "07:00");

        // Act
        string? tema = p.TemaEn(new DateTimeOffset(2026, 6, 21, 22, 0, 0, TimeSpan.Zero), _utc, null, null);

        // Assert
        tema.Should().Be("oscuro");
    }

    [Fact]
    public void Calcular_MadridEnJunio_DaHorasRazonables()
    {
        // Act
        (DateTime? salida, DateTime? puesta) = CalculadorSolar.Calcular(new DateOnly(2026, 6, 21), 40.4, -3.7);

        // Assert
        salida!.Value.TimeOfDay.Should().BeGreaterThan(new TimeSpan(4, 35, 0)).And.BeLessThan(new TimeSpan(5, 10, 0));
        puesta!.Value.TimeOfDay.Should().BeGreaterThan(new TimeSpan(19, 20, 0)).And.BeLessThan(new TimeSpan(19, 50, 0));
    }

    [Fact]
    public void Calcular_MadridEnDiciembre_ElDiaEsMasCorto()
    {
        // Act
        (DateTime? salidaJun, DateTime? puestaJun) = CalculadorSolar.Calcular(new DateOnly(2026, 6, 21), 40.4, -3.7);
        (DateTime? salidaDic, DateTime? puestaDic) = CalculadorSolar.Calcular(new DateOnly(2026, 12, 21), 40.4, -3.7);

        // Assert
        (puestaDic!.Value - salidaDic!.Value).Should().BeLessThan(puestaJun!.Value - salidaJun!.Value);
    }

    [Fact]
    public void Calcular_NochePolar_DevuelveNull()
    {
        // Act
        (DateTime? salida, DateTime? puesta) = CalculadorSolar.Calcular(new DateOnly(2026, 12, 21), 85.0, 0.0);

        // Assert
        salida.Should().BeNull();
        puesta.Should().BeNull();
    }

    [Theory]
    [InlineData(95.0, 0.0)]
    [InlineData(0.0, 200.0)]
    [InlineData(double.NaN, 0.0)]
    public void Calcular_PosicionInvalida_DevuelveNull(double latitud, double longitud)
    {
        // Act
        (DateTime? salida, DateTime? puesta) = CalculadorSolar.Calcular(new DateOnly(2026, 6, 21), latitud, longitud);

        // Assert
        (salida, puesta).Should().Be((null, null));
    }

    [Fact]
    public void Validar_ValoresInvalidos_ListaTodosLosErrores()
    {
        // Arrange
        ProgramacionTema p = new("raro", "no-existe", "tampoco", "25:99", "abc", 500);

        // Act
        IReadOnlyList<string> errores = p.Validar();

        // Assert
        errores.Should().HaveCount(6);
    }

    [Fact]
    public void Leer_JsonCorrupto_DaProgramacionDesactivada()
    {
        // Assert
        ProgramacionTema.Leer("{ no es json").Activa.Should().BeFalse();
        ProgramacionTema.Leer(new string('x', 9000)).Activa.Should().BeFalse();
        ProgramacionTema.Leer("{\"modo\":\"hora\",\"temaDia\":\"inexistente\"}").Activa.Should().BeFalse();
    }

    [Fact]
    public void EscribirYLeer_Programacion_HaceViajeDeIdaYVuelta()
    {
        // Arrange
        ProgramacionTema original = new(ProgramacionTema.ModoSol, "azul-claro", "sala-nocturna", DesplazamientoMinutos: 30);

        // Act
        ProgramacionTema leida = ProgramacionTema.Leer(original.Escribir());

        // Assert
        leida.Should().Be(original);
    }

    [Fact]
    public void Simulador_Matrices_CadaFilaSumaUno()
    {
        // Act / Assert
        foreach (string id in SimuladorDaltonismo.Ids)
        {
            IReadOnlyList<double> m = SimuladorDaltonismo.Matriz(id);
            for (int fila = 0; fila < 3; fila++)
            {
                (m[fila * 3] + m[(fila * 3) + 1] + m[(fila * 3) + 2]).Should().BeApproximately(1.0, 0.001, id);
            }
        }
    }

    [Theory]
    [InlineData(SimuladorDaltonismo.Protanopia)]
    [InlineData(SimuladorDaltonismo.Deuteranopia)]
    [InlineData(SimuladorDaltonismo.Tritanopia)]
    public void Simular_Blanco_SigueSiendoBlanco(string id)
    {
        // Act
        string resultado = SimuladorDaltonismo.Simular("#ffffff", id);

        // Assert
        CalculadorContraste.Razon(resultado, "#ffffff").Should().BeLessThan(1.05);
    }

    [Fact]
    public void Simular_RojoPuroEnProtanopia_PierdeLuminosidad()
    {
        // Act
        string visto = SimuladorDaltonismo.Simular("#ff0000", SimuladorDaltonismo.Protanopia);

        // Assert
        CalculadorContraste.LuminanciaRelativa(visto).Should().BeLessThan(CalculadorContraste.LuminanciaRelativa("#ff0000"));
    }

    [Fact]
    public void Simular_ParCorrectoErrorDelTemaDaltonismo_SigueDistinguiendoseEnLuminosidad()
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId("daltonismo-claro")!;

        // Act
        string correcto = SimuladorDaltonismo.Simular(tema.Tokens[NombresToken.Correcto], SimuladorDaltonismo.Deuteranopia);
        string error = SimuladorDaltonismo.Simular(tema.Tokens[NombresToken.Error], SimuladorDaltonismo.Deuteranopia);

        // Assert
        CalculadorContraste.Razon(correcto, error).Should().BeGreaterThan(1.5);
    }

    [Fact]
    public void Simular_Identificador_DesconocidoLanza()
    {
        // Act
        Action accion = () => SimuladorDaltonismo.Simular("#ffffff", "otra");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void GenerarSvgFiltros_Resultado_TieneUnFiltroPorSimulacionYNingunScript()
    {
        // Act
        string svg = SimuladorDaltonismo.GenerarSvgFiltros();

        // Assert
        svg.Should().Contain("ra-sim-protanopia").And.Contain("ra-sim-deuteranopia").And.Contain("ra-sim-tritanopia");
        svg.Should().NotContainEquivalentOf("<script");
    }
}
