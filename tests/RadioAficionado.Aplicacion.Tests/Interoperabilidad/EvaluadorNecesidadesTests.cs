using FluentAssertions;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Tests.Interoperabilidad;

/// <summary>
/// Los 40 casos del criterio de exito del PRP (entidad nueva, nueva en banda, zona nueva, cuadricula nueva, continente nuevo,
/// ya trabajada, ya confirmada, indicativos con sufijo y prefijos especiales) contra un logbook de referencia:
/// EA4ABC 20m FT8 IN80; DL1AAA 40m CW JO31 (confirmado); W1AW 20m SSB FN31 (confirmado); JA1XYZ 15m FT8 PM95.
/// </summary>
public sealed class EvaluadorNecesidadesTests
{
    private const CategoriaNecesidad EN = CategoriaNecesidad.EntidadNueva;
    private const CategoriaNecesidad EB = CategoriaNecesidad.EntidadNuevaEnBanda;
    private const CategoriaNecesidad EM = CategoriaNecesidad.EntidadNuevaEnModo;
    private const CategoriaNecesidad ZN = CategoriaNecesidad.ZonaCqNueva;
    private const CategoriaNecesidad GN = CategoriaNecesidad.CuadriculaNueva;
    private const CategoriaNecesidad GB = CategoriaNecesidad.CuadriculaNuevaEnBanda;
    private const CategoriaNecesidad CN = CategoriaNecesidad.ContinenteNuevo;
    private const CategoriaNecesidad YT = CategoriaNecesidad.YaTrabajado;
    private const CategoriaNecesidad YC = CategoriaNecesidad.YaConfirmado;

    public static IEnumerable<object?[]> Casos()
    {
        BandaRadio b20 = BandaRadio.Banda20m;
        BandaRadio b40 = BandaRadio.Banda40m;
        BandaRadio b15 = BandaRadio.Banda15m;
        ModoOperacion ft8 = ModoOperacion.FT8;
        ModoOperacion cw = ModoOperacion.CW;
        ModoOperacion ssb = ModoOperacion.SSB;

        yield return new object?[] { "EA5XYZ", null, b20, ft8, Array.Empty<CategoriaNecesidad>() };
        yield return new object?[] { "EA5XYZ", null, b40, ft8, new[] { EB } };
        yield return new object?[] { "EA5XYZ", null, b20, cw, new[] { EM } };
        yield return new object?[] { "EA5XYZ", null, b40, cw, new[] { EB, EM } };
        yield return new object?[] { "EA4ABC", "IN80", b20, ft8, new[] { YT } };
        yield return new object?[] { "EA4ABC", "IN80", b20, cw, new[] { EM } };
        yield return new object?[] { "EA4ABC", "IN80", b40, ft8, new[] { EB, GB } };
        yield return new object?[] { "EA4ABC/P", "IN80", b20, ft8, new[] { YT } };
        yield return new object?[] { "DL1AAA", "JO31", b40, cw, new[] { YT, YC } };
        yield return new object?[] { "DL1AAA", "JO31", b20, cw, new[] { EB, GB } };
        yield return new object?[] { "DL2BBB", "JO32", b40, cw, new[] { GN } };
        yield return new object?[] { "W1AW", "FN31", b20, ssb, new[] { YT, YC } };
        yield return new object?[] { "K1ABC", "FN42", b20, ssb, new[] { GN } };
        yield return new object?[] { "K1ABC", null, b20, ssb, Array.Empty<CategoriaNecesidad>() };
        yield return new object?[] { "N0XYZ", null, b15, ssb, new[] { EB } };
        yield return new object?[] { "JA1XYZ", "PM95", b15, ft8, new[] { YT } };
        yield return new object?[] { "JA2ABC", null, b15, ft8, Array.Empty<CategoriaNecesidad>() };
        yield return new object?[] { "JA2ABC", "PM85", b15, ft8, new[] { GN } };
        yield return new object?[] { "VK2ABC", null, b20, ft8, new[] { EN, CN } };
        yield return new object?[] { "ZL1ABC", null, b20, ft8, new[] { EN, ZN, CN } };
        yield return new object?[] { "ZS6ABC", null, b20, ft8, new[] { EN, ZN, CN } };
        yield return new object?[] { "LU1ABC", "GF05", b20, ft8, new[] { EN, GN, CN } };
        yield return new object?[] { "CT1ABC", null, b20, ft8, new[] { EN } };
        yield return new object?[] { "F5ABC", null, b20, ft8, new[] { EN } };
        yield return new object?[] { "I2ABC", null, b20, ft8, new[] { EN, ZN } };
        yield return new object?[] { "OE1ABC", null, b20, ft8, new[] { EN, ZN } };
        yield return new object?[] { "QQ9ZZ", null, b20, ft8, Array.Empty<CategoriaNecesidad>() };
        yield return new object?[] { "QQ9ZZ", "AA00", b20, ft8, new[] { GN } };
        yield return new object?[] { "<EA4ABC>", null, b20, ft8, new[] { YT } };
        yield return new object?[] { "EA4ABC", null, null, null, new[] { YT } };
        yield return new object?[] { "DL1AAA", null, null, ft8, new[] { EM } };
        yield return new object?[] { "VP9ABC", null, b20, ft8, new[] { EN, ZN } };
        yield return new object?[] { "KH6ABC", null, b20, ft8, new[] { EN, ZN, CN } };
        yield return new object?[] { "KL7ABC", null, b20, ft8, new[] { EN, ZN } };
        yield return new object?[] { "EA8/DL1AAA", null, b20, cw, new[] { EM } };
        yield return new object?[] { "DL1AAA/P", null, b40, cw, new[] { YT, YC } };
        yield return new object?[] { "W1AW/4", null, b20, ssb, new[] { YT, YC } };
        yield return new object?[] { "ea4abc", null, b20, ft8, new[] { YT } };
        yield return new object?[] { "EA4ABC", "RR73", b20, ft8, new[] { YT } };
        yield return new object?[] { "EA4ABC", "in80ab", b20, ft8, new[] { YT } };
    }

    [Fact]
    public void Casos_Son40()
    {
        // Act
        int total = Casos().Count();

        // Assert
        total.Should().Be(40);
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Evaluar_CasoDelCriterio_EtiquetaCorrectamente(string indicativo, string? grid, BandaRadio? banda, ModoOperacion? modo, CategoriaNecesidad[] esperadas)
    {
        // Arrange
        EvaluadorNecesidades evaluador = AyudantesInterop.CrearEvaluadorReferencia();

        // Act
        NecesidadIndicativo resultado = evaluador.Evaluar(indicativo, grid, banda, modo);

        // Assert
        resultado.Categorias.Should().BeEquivalentTo(esperadas);
    }

    [Fact]
    public void Evaluar_EntidadDesconocida_NoSeMarcaComoNuevaYSeIndica()
    {
        // Arrange
        EvaluadorNecesidades evaluador = AyudantesInterop.CrearEvaluadorReferencia();

        // Act
        NecesidadIndicativo resultado = evaluador.Evaluar("QQ9ZZ", null, BandaRadio.Banda20m, ModoOperacion.FT8);

        // Assert
        resultado.EntidadDesconocida.Should().BeTrue();
        resultado.Tiene(CategoriaNecesidad.EntidadNueva).Should().BeFalse();
    }

    [Fact]
    public void Evaluar_ZonaNoSegura_NoAfirmaZonaNuevaYLoIndica()
    {
        // Arrange
        EvaluadorNecesidades evaluador = AyudantesInterop.CrearEvaluadorReferencia();

        // Act
        NecesidadIndicativo resultado = evaluador.Evaluar("VK6ABC", null, BandaRadio.Banda20m, ModoOperacion.FT8);

        // Assert
        resultado.ZonaSegura.Should().BeFalse();
        resultado.Tiene(CategoriaNecesidad.ZonaCqNueva).Should().BeFalse();
    }

    [Fact]
    public void Evaluar_ContactoSoloSincronizado_NuncaProduceYaConfirmado()
    {
        // Arrange: contacto sincronizado con la web pero sin registro de confirmacion
        ProveedorResolutorEntidades resolutor = new();
        IndiceLogbook indice = new(resolutor);
        Qso qso = AyudantesInterop.CrearQso("EA4ABC", 14.074, ModoOperacion.FT8, "IN80");
        qso.MarcarComoSincronizado();
        indice.Reconstruir(new[] { qso }, new HashSet<Guid>(), confirmacionesDisponibles: true);
        EvaluadorNecesidades evaluador = new(indice, resolutor);

        // Act
        NecesidadIndicativo resultado = evaluador.Evaluar("EA4ABC", "IN80", BandaRadio.Banda20m, ModoOperacion.FT8);

        // Assert
        resultado.Categorias.Should().Contain(CategoriaNecesidad.YaTrabajado);
        resultado.Categorias.Should().NotContain(CategoriaNecesidad.YaConfirmado);
    }

    [Fact]
    public void Evaluar_SinDatosDeConfirmacion_NoMuestraConfirmadoYLoIndica()
    {
        // Arrange
        EvaluadorNecesidades evaluador = AyudantesInterop.CrearEvaluadorReferencia(confirmaciones: false);

        // Act
        NecesidadIndicativo resultado = evaluador.Evaluar("DL1AAA", null, BandaRadio.Banda40m, ModoOperacion.CW);

        // Assert
        resultado.ConfirmacionDisponible.Should().BeFalse();
        resultado.Categorias.Should().BeEquivalentTo(new[] { CategoriaNecesidad.YaTrabajado });
    }

    [Fact]
    public void Evaluar_ConLogbookDe50000Contactos_TardaMenosDe50msAlP95()
    {
        // Arrange
        string[] prefijos = { "EA", "DL", "F", "I", "G", "SM", "OH", "PA", "ON", "HB", "OE", "CT", "W", "K", "N", "JA", "VK", "ZL", "LU", "PY" };
        ModoOperacion[] modos = { ModoOperacion.FT8, ModoOperacion.CW, ModoOperacion.SSB, ModoOperacion.FT4 };
        double[] frecuencias = { 3.573, 7.074, 14.074, 21.074, 28.074 };
        List<Qso> qsos = new(50_000);
        for (int i = 0; i < 50_000; i++)
        {
            string sufijo = string.Concat((char)('A' + (i % 26)), (char)('A' + ((i / 26) % 26)), (char)('A' + ((i / 676) % 26)));
            qsos.Add(AyudantesInterop.CrearQso(prefijos[i % prefijos.Length] + (i % 9 + 1) + sufijo, frecuencias[i % frecuencias.Length], modos[i % modos.Length]));
        }

        ProveedorResolutorEntidades resolutor = new();
        IndiceLogbook indice = new(resolutor);
        indice.Reconstruir(qsos, new HashSet<Guid>(), false);
        EvaluadorNecesidades evaluador = new(indice, resolutor);
        string[] llamadas = { "EA4ABC", "VK2XYZ", "JA1AAA", "ZS6ABC", "DL1ABC", "K1ABC" };
        List<double> milisegundos = new();

        // Act
        for (int i = 0; i < 1000; i++)
        {
            long inicio = System.Diagnostics.Stopwatch.GetTimestamp();
            evaluador.Evaluar(llamadas[i % llamadas.Length], "IN80", BandaRadio.Banda20m, ModoOperacion.FT8);
            milisegundos.Add(System.Diagnostics.Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
        }

        milisegundos.Sort();
        double p95 = milisegundos[(int)(milisegundos.Count * 0.95)];

        // Assert
        indice.TotalContactos.Should().Be(50_000);
        p95.Should().BeLessThan(50);
    }
}
