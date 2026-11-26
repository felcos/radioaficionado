using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Servicio.Dtos;

namespace RadioAficionado.Servicio.Tests.Dtos;

/// <summary>
/// Prueba de contrato sobre el JSON (PRP saneamiento-tecnico, Fase 6): congela los nombres y los tipos de campo que consumen el
/// JavaScript de la interfaz local (estado, espectro y decodificaciones) y los que viajan al relay de la Web. Un renombrado o un
/// cambio de tipo rompe estas pruebas antes de romper la pantalla.
/// </summary>
/// <remarks>
/// Los contratos locales (<c>Servicio.Dtos</c>) y los remotos (<c>Compartido.Contratos</c>) siguen siendo dos formas distintas
/// (nombres y tipos diferentes); unificarlos exige decidir los nombres del JSON con el JavaScript de ambas interfaces y queda en DEUDA.md.
/// </remarks>
public sealed class ContratosJsonTests
{
    private static readonly JsonSerializerOptions _opcionesSignalR = new(JsonSerializerDefaults.Web);

    private static Dictionary<string, JsonValueKind> Campos<T>(T objeto)
    {
        using JsonDocument doc = JsonDocument.Parse(JsonSerializer.Serialize(objeto, _opcionesSignalR));
        return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind);
    }

    [Fact]
    public void EstadoRigDto_ConservaLosCamposQueLeeElJavaScriptLocal()
    {
        // Arrange
        EstadoRigDto dto = new(14074000, "14.074.000", "FT8", "20m", 5, 55.5, false, 'A', 100, false, 1.2, 0.3);

        // Act
        Dictionary<string, JsonValueKind> campos = Campos(dto);

        // Assert
        campos.Keys.Should().BeEquivalentTo("frecuenciaHz", "frecuenciaDisplay", "modo", "banda", "nivelSenal", "nivelSenalPorcentaje",
            "transmitiendo", "vfoActivo", "potenciaVatios", "splitActivo", "swr", "alc");
        campos["frecuenciaHz"].Should().Be(JsonValueKind.Number);
        campos["transmitiendo"].Should().Be(JsonValueKind.False);
        campos["modo"].Should().Be(JsonValueKind.String);
    }

    [Fact]
    public void LineaEspectroDto_ConservaLosCamposQueLeeElWaterfallLocal()
    {
        // Arrange
        LineaEspectroDto dto = new(new byte[] { 1, 2, 3 }, 2.93, 0.0);

        // Act
        Dictionary<string, JsonValueKind> campos = Campos(dto);

        // Assert
        campos.Keys.Should().BeEquivalentTo("magnitudesDb", "resolucionHz", "frecuenciaMinHz");
        campos["magnitudesDb"].Should().Be(JsonValueKind.String, "los bytes viajan en base64");
        campos["frecuenciaMinHz"].Should().Be(JsonValueKind.Number);
    }

    [Fact]
    public void MensajeDecodificadoDto_ConservaLosCamposQueLeeElPanelLocal()
    {
        // Arrange
        MensajeDecodificadoDto dto = new(DateTimeOffset.UtcNow, 1200, -10, 0.2, "FT8", "CQ EA4ABC IN80", "EA4ABC", null, "IN80", null, "verde");

        // Act
        Dictionary<string, JsonValueKind> campos = Campos(dto);

        // Assert
        campos.Keys.Should().BeEquivalentTo("marcaDeTiempo", "frecuenciaAudioHz", "snr", "deltaTiempo", "modo", "texto", "indicativoEmisor",
            "indicativoDestinatario", "localizador", "reporteSenal", "colorIndicativo", "claseNecesidad");
    }

    [Fact]
    public void EstadoRigRemotoDto_ConservaLosCamposQueLeeElRelayDeLaWeb()
    {
        // Arrange
        EstadoRigRemotoDto dto = new(14074000, "14.074.000", "FT8", "20m", 5, false, 'A', 100, false, true, 1.2, 0.3);

        // Act
        Dictionary<string, JsonValueKind> campos = Campos(dto);

        // Assert
        campos.Keys.Should().BeEquivalentTo("frecuenciaHz", "frecuenciaDisplay", "modo", "banda", "nivelSenal", "transmitiendo", "vfoActivo",
            "potenciaVatios", "splitActivo", "conectado", "swr", "alc", "simulado");
    }

    [Fact]
    public void EstadoRigRemotoDto_LaMarcaDeSimulacionEsCompatibleHaciaAtras_PorDefectoEsFalsaYSeConservaAlCopiar()
    {
        // Arrange
        EstadoRigRemotoDto real = new(14074000, "14.074.000", "FT8", "20m", 5, false, 'A', 100, false, true, 1.2, 0.3);

        // Act
        EstadoRigRemotoDto simulado = real with { Simulado = true };
        EstadoRigRemotoDto antiguo = System.Text.Json.JsonSerializer.Deserialize<EstadoRigRemotoDto>("{\"frecuenciaHz\":14074000,\"frecuenciaDisplay\":\"x\",\"modo\":\"FT8\",\"banda\":\"20m\",\"nivelSenal\":1,\"transmitiendo\":false,\"vfoActivo\":\"A\",\"potenciaVatios\":1,\"splitActivo\":false,\"conectado\":true,\"swr\":0,\"alc\":0}", new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        // Assert
        real.Simulado.Should().BeFalse();
        simulado.Simulado.Should().BeTrue();
        antiguo.Simulado.Should().BeFalse("un estado de una version anterior sin el campo sigue siendo valido");
    }

    [Fact]
    public void LineaEspectroRemotaDto_ConservaSusCamposYElTipoLongDeLaFrecuenciaMinima()
    {
        // Arrange
        LineaEspectroRemotaDto dto = new(new byte[] { 1 }, 2.93, 7_000_000L);

        // Act
        Dictionary<string, JsonValueKind> campos = Campos(dto);

        // Assert
        campos.Keys.Should().BeEquivalentTo("magnitudesComprimidas", "resolucionHz", "frecuenciaMinHz");
        typeof(LineaEspectroRemotaDto).GetProperty(nameof(LineaEspectroRemotaDto.FrecuenciaMinHz))!.PropertyType.Should().Be(typeof(long));
        typeof(LineaEspectroDto).GetProperty(nameof(LineaEspectroDto.FrecuenciaMinHz))!.PropertyType.Should().Be(typeof(double));
    }

    [Fact]
    public void MensajeDecodificadoRemotoDto_ConservaSusCampos()
    {
        // Arrange
        MensajeDecodificadoRemotoDto dto = new(DateTime.UtcNow, 1200, -10, 0.2, "FT8", "CQ EA4ABC", "EA4ABC", null, "IN80", null, "verde");

        // Act
        Dictionary<string, JsonValueKind> campos = Campos(dto);

        // Assert
        campos.Keys.Should().BeEquivalentTo("marcaDeTiempo", "frecuenciaAudioHz", "snr", "deltaTiempo", "modo", "texto", "indicativoEmisor",
            "indicativoDestinatario", "localizador", "reporteSenal", "color");
    }
}
