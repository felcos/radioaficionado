using FluentAssertions;
using RadioAficionado.Dominio.Alertas;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Dominio.Tests.ServiciosLinea;

/// <summary>Prefijos de CQ WPX: 36 casos (indicativos base, prefijos de visita, sufijos numericos, portatil y movil maritimo).</summary>
public sealed class ExtractorPrefijoWpxTests
{
    [Theory]
    [InlineData("K1ABC", "K1")]
    [InlineData("W1AW", "W1")]
    [InlineData("EA4XYZ", "EA4")]
    [InlineData("EC1A", "EC1")]
    [InlineData("3DA0XX", "3DA0")]
    [InlineData("9A1A", "9A1")]
    [InlineData("HB9XYZ", "HB9")]
    [InlineData("OH0AM", "OH0")]
    [InlineData("A61Q", "A61")]
    [InlineData("VK2ABC", "VK2")]
    [InlineData("JA1YXP", "JA1")]
    [InlineData("DL1ABC", "DL1")]
    [InlineData("F5ABC", "F5")]
    [InlineData("I2ABC", "I2")]
    [InlineData("UA3ABC", "UA3")]
    [InlineData("4X4AAA", "4X4")]
    [InlineData("W1AW/4", "W4")]
    [InlineData("EA4XYZ/7", "EA7")]
    [InlineData("3DA0XX/7", "3DA7")]
    [InlineData("W1AW/P", "W1")]
    [InlineData("EA4XYZ/M", "EA4")]
    [InlineData("EA4XYZ/QRP", "EA4")]
    [InlineData("W1AW/KH6", "KH6")]
    [InlineData("KH6/W1AW", "KH6")]
    [InlineData("EA/W1AW", "EA0")]
    [InlineData("W1AW/EA", "EA0")]
    [InlineData("DL/EA4XYZ/P", "DL0")]
    [InlineData("EA4XYZ/EA8", "EA8")]
    [InlineData("W1AW/VP9", "VP9")]
    [InlineData("VP9/W1AW", "VP9")]
    [InlineData("W1AW/MM", null)]
    [InlineData("EA4XYZ/MM", null)]
    [InlineData("EA4XYZ/AM", null)]
    [InlineData("", null)]
    [InlineData("A/B/C/D", null)]
    [InlineData("w1aw", "W1")]
    public void Extraer_ConIndicativo_DevuelveElPrefijoDelPremio(string indicativo, string? esperado)
    {
        // Act
        string? prefijo = ExtractorPrefijoWpx.Extraer(indicativo);

        // Assert
        prefijo.Should().Be(esperado);
    }

    [Fact]
    public void Extraer_ConNulo_DevuelveNulo()
    {
        ExtractorPrefijoWpx.Extraer(null).Should().BeNull();
    }
}

/// <summary>Validacion de referencias de premio: formatos de isla, zona CQ, parque y cumbre.</summary>
public sealed class ValidadorReferenciasPremioTests
{
    [Theory]
    [InlineData(TipoReferenciaPremio.Iota, "EU-005", true, "EU-005")]
    [InlineData(TipoReferenciaPremio.Iota, "eu-005", true, "EU-005")]
    [InlineData(TipoReferenciaPremio.Iota, " NA-001 ", true, "NA-001")]
    [InlineData(TipoReferenciaPremio.Iota, "OC-999", true, "OC-999")]
    [InlineData(TipoReferenciaPremio.Iota, "AF-040", true, "AF-040")]
    [InlineData(TipoReferenciaPremio.Iota, "AN-011", true, "AN-011")]
    [InlineData(TipoReferenciaPremio.Iota, "AS-100", true, "AS-100")]
    [InlineData(TipoReferenciaPremio.Iota, "SA-020", true, "SA-020")]
    [InlineData(TipoReferenciaPremio.Iota, "EU005", false, "EU005")]
    [InlineData(TipoReferenciaPremio.Iota, "XX-005", false, "XX-005")]
    [InlineData(TipoReferenciaPremio.Iota, "EU-05", false, "EU-05")]
    [InlineData(TipoReferenciaPremio.Iota, "EU-0055", false, "EU-0055")]
    [InlineData(TipoReferenciaPremio.Iota, "", false, "")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "1", true, "1")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "14", true, "14")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "40", true, "40")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "05", true, "5")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "0", false, "0")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "41", false, "41")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "-3", false, "-3")]
    [InlineData(TipoReferenciaPremio.ZonaCq, "abc", false, "ABC")]
    [InlineData(TipoReferenciaPremio.Pota, "K-0039", true, "K-0039")]
    [InlineData(TipoReferenciaPremio.Pota, "ea-0012", true, "EA-0012")]
    [InlineData(TipoReferenciaPremio.Pota, "VE-1234", true, "VE-1234")]
    [InlineData(TipoReferenciaPremio.Pota, "US-12345", true, "US-12345")]
    [InlineData(TipoReferenciaPremio.Pota, "K-39", false, "K-39")]
    [InlineData(TipoReferenciaPremio.Pota, "KKKK-0039", false, "KKKK-0039")]
    [InlineData(TipoReferenciaPremio.Pota, "K0039", false, "K0039")]
    [InlineData(TipoReferenciaPremio.Sota, "W7W/LC-001", true, "W7W/LC-001")]
    [InlineData(TipoReferenciaPremio.Sota, "ea2/nv-001", true, "EA2/NV-001")]
    [InlineData(TipoReferenciaPremio.Sota, "G/LD-001", true, "G/LD-001")]
    [InlineData(TipoReferenciaPremio.Sota, "W7W-LC-001", false, "W7W-LC-001")]
    [InlineData(TipoReferenciaPremio.Sota, "W7W/LC-1", false, "W7W/LC-1")]
    public void Validar_ConReferencia_AceptaOReChazaSegunElFormato(TipoReferenciaPremio tipo, string valor, bool valida, string normalizado)
    {
        // Act
        ResultadoValidacionReferencia r = ValidadorReferenciasPremio.Validar(tipo, valor);

        // Assert
        r.Valida.Should().Be(valida);
        r.Normalizado.Should().Be(normalizado);
        (r.Motivo is null).Should().Be(valida);
    }

    [Fact]
    public void Crear_ConFormatoInvalido_LanzaExcepcionConElMotivo()
    {
        // Act
        Action accion = () => ReferenciaPremioQso.Crear(Guid.NewGuid(), TipoReferenciaPremio.Iota, "mal", OrigenReferenciaPremio.Manual);

        // Assert
        accion.Should().Throw<ArgumentException>().WithMessage("formato_iota*");
    }

    [Fact]
    public void Actualizar_ConReferenciaManualYOrigenConsulta_NoSobrescribe()
    {
        // Arrange
        ReferenciaPremioQso r = ReferenciaPremioQso.Crear(Guid.NewGuid(), TipoReferenciaPremio.Iota, "EU-005", OrigenReferenciaPremio.Manual);

        // Act
        bool aplicado = r.Actualizar("EU-006", OrigenReferenciaPremio.Consulta);

        // Assert
        aplicado.Should().BeFalse();
        r.Valor.Should().Be("EU-005");
    }

    [Fact]
    public void Actualizar_ConReferenciaDeConsultaYOrigenManual_Sobrescribe()
    {
        // Arrange
        ReferenciaPremioQso r = ReferenciaPremioQso.Crear(Guid.NewGuid(), TipoReferenciaPremio.ZonaCq, "14", OrigenReferenciaPremio.Consulta);

        // Act
        bool aplicado = r.Actualizar("15", OrigenReferenciaPremio.Manual);

        // Assert
        aplicado.Should().BeTrue();
        r.Origen.Should().Be(OrigenReferenciaPremio.Manual);
    }
}

/// <summary>Definiciones de premio, configuracion y catalogo de fuentes.</summary>
public sealed class ConfiguracionYDefinicionesTests
{
    [Fact]
    public void Parsear_ConJsonValido_DevuelveSoloLasDefinicionesCorrectas()
    {
        // Arrange
        const string json = "{\"premios\":[{\"id\":\"a\",\"nombre\":\"A\",\"elemento\":\"iota\",\"umbrales\":[1,2]},{\"id\":\"\",\"elemento\":\"iota\"},{\"id\":\"b\",\"elemento\":\"raro\"}]}";

        // Act
        IReadOnlyList<DefinicionPremio> d = CargadorDefinicionesPremio.Parsear(json);

        // Assert
        d.Should().ContainSingle().Which.Verificada.Should().BeFalse();
    }

    [Fact]
    public void Parsear_ConJsonRoto_DevuelveListaVacia()
    {
        CargadorDefinicionesPremio.Parsear("{no es json").Should().BeEmpty();
    }

    [Fact]
    public void Normalizar_ConValoresFueraDeRango_LosCorrigeYLoInforma()
    {
        // Arrange
        AjustesServiciosLinea c = new() { IntervaloSpotsSegundos = 5, IntervaloCalendarioHoras = 1, LimitePorHora = 0, CaducidadDatosDias = 0, SilencioInicio = "xx" };

        // Act
        IReadOnlyList<string> avisos = c.Normalizar();

        // Assert
        c.IntervaloSpotsSegundos.Should().Be(AjustesServiciosLinea.MinimoIntervaloSpotsSegundos);
        c.IntervaloCalendarioHoras.Should().Be(AjustesServiciosLinea.MinimoIntervaloCalendarioHoras);
        c.LimitePorHora.Should().Be(10);
        c.CaducidadDatosDias.Should().Be(7);
        avisos.Should().Contain(["intervalo_spots", "intervalo_calendario", "limite_hora", "caducidad_datos", "silencio_inicio"]);
    }

    [Fact]
    public void Ajustes_PorDefecto_NoActivanNingunaFuente()
    {
        // Arrange
        AjustesServiciosLinea c = new();

        // Assert
        CatalogoFuentes.Todas.Should().OnlyContain(f => !c.EstaActiva(f));
        c.CadenaIndicativos.Should().Equal(FuenteServicioLinea.Qrz, FuenteServicioLinea.HamQth);
        c.CaducidadDatosDias.Should().Be(7);
        c.CaducidadNegativoDias.Should().Be(1);
        c.GuardarDireccionQsl.Should().BeFalse();
    }

    [Fact]
    public void IntervaloSpotsEfectivo_ConConexionMedida_SeDuplica()
    {
        // Arrange
        AjustesServiciosLinea c = new() { IntervaloSpotsSegundos = 60, ConexionMedida = true };

        // Assert
        c.IntervaloSpotsEfectivo().Should().Be(120);
    }

    [Fact]
    public void Clonar_DevuelveUnaCopiaIndependiente()
    {
        // Arrange
        AjustesServiciosLinea c = new();
        c.Activar(FuenteServicioLinea.Pota, true);

        // Act
        AjustesServiciosLinea copia = c.Clonar();
        copia.Activar(FuenteServicioLinea.Pota, false);

        // Assert
        c.EstaActiva(FuenteServicioLinea.Pota).Should().BeTrue();
    }

    [Theory]
    [InlineData(FuenteServicioLinea.Qrz, ServicioExterno.Qrz)]
    [InlineData(FuenteServicioLinea.HamQth, ServicioExterno.HamQth)]
    [InlineData(FuenteServicioLinea.Webhook, ServicioExterno.Webhook)]
    public void ServicioDeCredenciales_ConFuenteConCuenta_DevuelveElServicioDelAlmacen(FuenteServicioLinea fuente, ServicioExterno esperado)
    {
        CatalogoFuentes.ServicioDeCredenciales(fuente).Should().Be(esperado);
    }

    [Fact]
    public void ServicioDeCredenciales_ConFuentePublica_DevuelveNulo()
    {
        CatalogoFuentes.ServicioDeCredenciales(FuenteServicioLinea.Pota).Should().BeNull();
    }

    [Fact]
    public void DatosIndicativo_SinDatosPrivados_QuitaDireccionYCorreo()
    {
        // Arrange
        DatosIndicativo d = new("EA4ABC", "Ana", null, null, null, null, null, null, null, null, null, "QRZ.com", DateTimeOffset.UnixEpoch, false, "Calle 1", "a@b.es");

        // Act
        DatosIndicativo limpio = d.SinDatosPrivados();

        // Assert
        limpio.Direccion.Should().BeNull();
        limpio.Correo.Should().BeNull();
        limpio.Nombre.Should().Be("Ana");
    }

    [Fact]
    public void TipoAlerta_ValoresAntiguos_ConservanSuNumero()
    {
        // La serializacion de reglas antiguas depende de que los valores previos no cambien (los nuevos van al final).
        ((int)TipoAlerta.DxccNueva).Should().Be(0);
        ((int)TipoAlerta.BandaYModo).Should().Be(4);
        ((int)TipoAlerta.ActivacionPota).Should().Be(5);
    }

    [Fact]
    public void ServicioExterno_ValoresAntiguos_ConservanSuNumero()
    {
        ((int)ServicioExterno.LoTW).Should().Be(0);
        ((int)ServicioExterno.Winlink).Should().Be(7);
        ((int)ServicioExterno.Qrz).Should().BeGreaterThan((int)ServicioExterno.Winlink);
    }
}
