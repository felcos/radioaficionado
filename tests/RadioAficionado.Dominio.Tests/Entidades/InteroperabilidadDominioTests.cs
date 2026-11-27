using FluentAssertions;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Tests.Entidades;

/// <summary>Piezas de dominio de la interoperabilidad: estado de entrega, campos ADIF conservados, notas y clave de entidad.</summary>
public sealed class InteroperabilidadDominioTests
{
    private static Qso CrearQso()
    {
        return Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddHours(-1), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10");
    }

    [Fact]
    public void Qso_AnadirNota_ConservaLasAnterioresYMarcaPendienteDeSincronizacion()
    {
        // Arrange
        Qso qso = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddHours(-1), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10", notas: "primera");
        qso.MarcarComoSincronizado();

        // Act
        qso.AnadirNota("  segunda  ");
        qso.AnadirNota("   ");

        // Assert
        qso.Notas.Should().Be("primera | segunda");
        qso.Sincronizado.Should().BeFalse();
    }

    [Fact]
    public void Qso_AnadirNota_SinNotasPrevias_LaCrea()
    {
        // Arrange
        Qso qso = CrearQso();

        // Act
        qso.AnadirNota("nueva");

        // Assert
        qso.Notas.Should().Be("nueva");
    }

    [Fact]
    public void ClaveEntidad_DistingueEntidadesConElMismoNumeroYMarcaLasEliminadas()
    {
        // Arrange
        EntidadDxcc suiza = CatalogoDxcc.ObtenerPorPrefijo("HB9")!;
        EntidadDxcc suecia = CatalogoDxcc.ObtenerPorPrefijo("SM5")!;
        EntidadDxcc eliminada = new(1, "Vieja", "UA", "EU", 16, 29, 0, 0, true);

        // Assert
        // Antes de 2026-11-27 el catalogo repetia el 284 (Suiza y Suecia) y este test lo daba por bueno; ahora los numeros son los oficiales y unicos,
        // y la clave sigue distinguiendo entidades (y marcando las eliminadas) aunque algun dia dos compartieran numero.
        suiza.Numero.Should().NotBe(suecia.Numero, "el catalogo ya no repite numeros de entidad");
        suiza.Clave().Should().NotBe(suecia.Clave());
        eliminada.Clave().Should().Be("UA*");
    }

    [Fact]
    public void Entrega_RechazarSinMotivoNoAcepta_SeRecortaElMotivoLargo()
    {
        // Arrange
        EntregaQso entrega = EntregaQso.Crear(Guid.NewGuid(), DestinoEntrega.Wavelog);

        // Act
        entrega.MarcarRechazado(DateTimeOffset.UtcNow, new string('x', 900));

        // Assert
        entrega.Estado.Should().Be(EstadoEntrega.Rechazado);
        entrega.Motivo!.Length.Should().Be(EntregaQso.LongitudMaximaMotivo);
    }

    [Fact]
    public void Entrega_Reabrir_LaDejaPendienteSinMotivo()
    {
        // Arrange
        EntregaQso entrega = EntregaQso.Crear(Guid.NewGuid(), DestinoEntrega.N1mm);
        entrega.MarcarRechazado(DateTimeOffset.UtcNow, "motivo");

        // Act
        entrega.Reabrir();

        // Assert
        entrega.Estado.Should().Be(EstadoEntrega.Pendiente);
        entrega.Motivo.Should().BeNull();
    }

    [Fact]
    public void Entrega_MarcarDuplicado_NoEsUnErrorYGuardaLaFecha()
    {
        // Arrange
        EntregaQso entrega = EntregaQso.Crear(Guid.NewGuid(), DestinoEntrega.Wavelog);
        DateTimeOffset fecha = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

        // Act
        entrega.MarcarDuplicado(fecha);

        // Assert
        entrega.Estado.Should().Be(EstadoEntrega.Duplicado);
        entrega.FechaEnvio.Should().Be(fecha);
        entrega.Motivo.Should().BeNull();
    }

    [Fact]
    public void CamposAdif_CrearConDatosInvalidos_Lanza()
    {
        // Act
        Action vacio = () => CamposAdifQso.Crear(Guid.Empty, "{}");
        Action largo = () => CamposAdifQso.Crear(Guid.NewGuid(), new string('x', CamposAdifQso.LongitudMaximaJson + 1));
        Action sinJson = () => CamposAdifQso.Crear(Guid.NewGuid(), " ");

        // Assert
        vacio.Should().Throw<ArgumentException>();
        largo.Should().Throw<ArgumentException>();
        sinJson.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Necesidad_EsNecesaria_SoloSiHayAlgoDistintoDeTrabajadoOConfirmado()
    {
        // Act
        NecesidadIndicativo trabajada = new("X", null, false, null, true, null, null, new[] { CategoriaNecesidad.YaTrabajado, CategoriaNecesidad.YaConfirmado }, true);
        NecesidadIndicativo nueva = new("X", null, false, null, true, null, null, new[] { CategoriaNecesidad.CuadriculaNueva }, true);

        // Assert
        trabajada.EsNecesaria.Should().BeFalse();
        nueva.EsNecesaria.Should().BeTrue();
        nueva.Tiene(CategoriaNecesidad.CuadriculaNueva).Should().BeTrue();
    }

    [Fact]
    public void ConfiguracionInteroperabilidad_VieneEnLaConfiguracionCompletaConValoresPorDefecto()
    {
        // Act
        RadioAficionado.Dominio.Configuracion.ConfiguracionCompleta completa = new();

        // Assert
        completa.Interoperabilidad.Should().NotBeNull();
        completa.Interoperabilidad.Udp.Destinos.Should().Equal("127.0.0.1:2237");
    }
}
