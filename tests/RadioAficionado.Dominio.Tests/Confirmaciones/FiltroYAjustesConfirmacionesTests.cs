using FluentAssertions;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Tests.Confirmaciones;

/// <summary>
/// Tests de los tipos de apoyo del panel de confirmaciones: filtro, ajustes por defecto y etiqueta de banda.
/// </summary>
public sealed class FiltroYAjustesConfirmacionesTests
{
    [Fact]
    public void TieneFiltroDeConfirmacion_SinNingunCriterio_EsFalso()
    {
        // Act
        FiltroConfirmacionesContactos filtro = new(new FiltroQso(Indicativo: "W1AW"));

        // Assert
        filtro.TieneFiltroDeConfirmacion.Should().BeFalse();
    }

    [Fact]
    public void TieneFiltroDeConfirmacion_ConServicioEstadoOFechas_EsVerdadero()
    {
        // Assert
        new FiltroConfirmacionesContactos(Servicio: ServicioExterno.LoTW).TieneFiltroDeConfirmacion.Should().BeTrue();
        new FiltroConfirmacionesContactos(Estado: EstadoConfirmacion.Enviado).TieneFiltroDeConfirmacion.Should().BeTrue();
        new FiltroConfirmacionesContactos(UltimoEnvioDesde: DateTimeOffset.UtcNow).TieneFiltroDeConfirmacion.Should().BeTrue();
        new FiltroConfirmacionesContactos(UltimoEnvioHasta: DateTimeOffset.UtcNow).TieneFiltroDeConfirmacion.Should().BeTrue();
    }

    [Fact]
    public void AutomatizacionConfirmaciones_PorDefecto_EstaDesactivadaConIntervalosRazonables()
    {
        // Act
        AutomatizacionConfirmaciones a = new();

        // Assert
        a.ModoEnvio.Should().Be(ModoEnvioAutomatico.Desactivado);
        a.DescargaPeriodica.Should().BeFalse();
        a.IntervaloEnvioMinutos.Should().BeGreaterThanOrEqualTo(AutomatizacionConfirmaciones.IntervaloMinimoMinutos);
        a.IntervaloDescargaHoras.Should().BeGreaterThanOrEqualTo(1);
        a.AvisarNovedades.Should().BeTrue();
    }

    [Fact]
    public void ConfiguracionCompleta_IncluyeLosAjustesDeConfirmacionesPorDefecto()
    {
        // Act
        ConfiguracionCompleta configuracion = new();

        // Assert
        configuracion.Confirmaciones.Should().NotBeNull();
        configuracion.Confirmaciones.Automatizacion.ModoEnvio.Should().Be(ModoEnvioAutomatico.Desactivado);
    }

    [Theory]
    [InlineData(BandaRadio.Banda20m, "20m")]
    [InlineData(BandaRadio.Banda160m, "160m")]
    [InlineData(BandaRadio.Banda70cm, "70cm")]
    [InlineData(BandaRadio.Banda1_25m, "1.25m")]
    public void ObtenerEtiqueta_ConBanda_DevuelveElTextoCorto(BandaRadio banda, string esperado)
    {
        // Act
        string etiqueta = ((BandaRadio?)banda).ObtenerEtiqueta();

        // Assert
        etiqueta.Should().Be(esperado);
    }

    [Fact]
    public void ObtenerEtiqueta_ConFrecuenciaFueraDeBandas_DevuelveVacio()
    {
        // Act
        string etiqueta = ((BandaRadio?)null).ObtenerEtiqueta();

        // Assert
        etiqueta.Should().BeEmpty();
    }
}
