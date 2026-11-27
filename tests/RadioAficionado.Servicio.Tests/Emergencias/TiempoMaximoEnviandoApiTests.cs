using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Emergencias;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Emergencias;

/// <summary>El tiempo maximo en "Enviando" se expone en la API de configuracion de emergencias y en la pantalla local (con i18n es/en).</summary>
public sealed class TiempoMaximoEnviandoApiTests
{
    private static JsonElement Proyectar(ConfiguracionEmergencias configuracion)
    {
        MethodInfo metodo = typeof(EmergenciasApiController).GetMethod("Configuracion", BindingFlags.NonPublic | BindingFlags.Static)!;
        object resultado = metodo.Invoke(null, [configuracion])!;
        return JsonDocument.Parse(JsonSerializer.Serialize(resultado)).RootElement;
    }

    [Fact]
    public void Configuracion_ExponeTiempoMaximoEnviandoSegundos()
    {
        // Arrange
        ConfiguracionEmergencias configuracion = new() { TiempoMaximoEnviandoSegundos = 900 };

        // Act
        JsonElement json = Proyectar(configuracion);

        // Assert
        json.GetProperty("tiempoMaximoEnviandoSegundos").GetInt32().Should().Be(900);
    }

    [Fact]
    public void Configuracion_PorDefecto_Son1800Segundos()
    {
        // Arrange / Act
        JsonElement json = Proyectar(new ConfiguracionEmergencias());

        // Assert
        json.GetProperty("tiempoMaximoEnviandoSegundos").GetInt32().Should().Be(1800);
    }

    [Theory]
    [InlineData(1, 60)]
    [InlineData(100_000, 86_400)]
    [InlineData(1800, 1800)]
    public void Normalizar_LimitaElTiempoMaximoEntre60Y86400(int pedido, int esperado)
    {
        // Arrange
        ConfiguracionEmergencias configuracion = new() { TiempoMaximoEnviandoSegundos = pedido };

        // Act
        RepositorioConfiguracionEmergencias.Normalizar(configuracion);

        // Assert
        configuracion.TiempoMaximoEnviandoSegundos.Should().Be(esperado);
    }

    [Fact]
    public void Pantalla_TieneCampoYGuardaElValor()
    {
        // Arrange
        string raiz = RaizDelRepositorio();
        string vista = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Servicio", "Views", "Emergencias", "Index.cshtml"));
        string js = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Servicio", "wwwroot", "js", "emergencias.js"));

        // Act / Assert
        vista.Should().Contain("emg-aj-enviando-max").And.Contain("Emg_Ajustes_EnviandoMax");
        js.Should().Contain("tiempoMaximoEnviandoSegundos");
    }

    [Fact]
    public void Pantalla_TextoTraducidoEnEspanolEIngles()
    {
        // Arrange
        string raiz = RaizDelRepositorio();
        string es = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Servicio", "Resources", "RecursoEmergencias.es.resx"));
        string en = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Servicio", "Resources", "RecursoEmergencias.en.resx"));

        // Act / Assert
        es.Should().Contain("Emg_Ajustes_EnviandoMax");
        en.Should().Contain("Emg_Ajustes_EnviandoMax");
        ClavesEmergencias.Todas.Should().Contain("Emg_Ajustes_EnviandoMax");
    }

    private static string RaizDelRepositorio()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
        {
            d = d.Parent;
        }

        return d?.FullName ?? throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }
}
