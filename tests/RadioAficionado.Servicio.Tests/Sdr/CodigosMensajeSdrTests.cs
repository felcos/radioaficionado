using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Sdr;

namespace RadioAficionado.Servicio.Tests.Sdr;

/// <summary>Codigos estables de mensaje del SDR (<c>codigoMensaje</c>): el Escritorio los traduce sin depender del texto libre del Servicio.</summary>
public sealed class CodigosMensajeSdrTests
{
    [Theory]
    [InlineData(503, "No hay fuente de senal: conecte un receptor o abra una grabacion.", "sdr_sin_fuente")]
    [InlineData(503, "No hay fuente de senal.", "sdr_sin_fuente")]
    [InlineData(409, "Esta fuente no permite cambiar la frecuencia central.", "sdr_frecuencia_fija")]
    [InlineData(400, "FrecuenciaHz: fuera de rango.", "sdr_frecuencia_fuera_rango")]
    [InlineData(400, "GananciaDb: debe estar entre 0 y 100.", "sdr_ganancia_fuera_rango")]
    [InlineData(400, "Ppm: debe estar entre -500 y 500.", "sdr_ppm_fuera_rango")]
    [InlineData(404, "No encontrado.", "sdr_no_encontrado")]
    [InlineData(409, "Ya se esta grabando.", "sdr_ya_grabando")]
    [InlineData(409, "Ya se esta grabando el audio de ese receptor.", "sdr_ya_grabando_audio")]
    [InlineData(400, "Segundos: maximo 600.", "sdr_segundos_maximo")]
    [InlineData(409, "El historial circular no esta activo.", "sdr_circular_inactivo")]
    [InlineData(409, "La fuente actual no es un archivo de grabacion.", "sdr_fuente_no_archivo")]
    [InlineData(400, "Accion: use pausa, reanudar o saltar.", "sdr_accion_invalida")]
    [InlineData(400, "Minutos: debe estar entre 1 y 43200.", "sdr_minutos_fuera_rango")]
    [InlineData(400, "Host: indique la direccion IP del radio HPSDR.", "sdr_hpsdr_sin_host")]
    [InlineData(400, "TasaHz: HPSDR admite 48000, 96000, 192000 y 384000.", "sdr_hpsdr_tasa")]
    [InlineData(400, "Ejecutable: solo se admiten rtl_sdr y el archivo debe existir.", "sdr_ejecutable_no_permitido")]
    [InlineData(400, "Argumentos: caracteres no permitidos.", "sdr_argumentos_invalidos")]
    [InlineData(404, "Ruta: el archivo de grabacion no existe.", "sdr_ruta_inexistente")]
    [InlineData(400, "Tipo de fuente no valido.", "sdr_tipo_fuente_invalido")]
    [InlineData(400, "Host: nombre o direccion no valida.", "sdr_host_invalido")]
    [InlineData(400, "Puerto: debe estar entre 1 y 65535.", "sdr_puerto_invalido")]
    [InlineData(400, "ModoDecodificador: indique un modo digital disponible (por ejemplo Ft8).", "sdr_modo_decodificador")]
    [InlineData(409, "Ya hay un receptor virtual enviando audio al decodificador Ft8.", "sdr_decodificador_ocupado")]
    [InlineData(400, "Rango o paso no validos.", "sdr_rango_paso_invalido")]
    public void Inferir_MensajeConocido_DevuelveSuCodigoEstable(int http, string mensaje, string esperado)
    {
        // Arrange / Act
        string codigo = CodigosSdr.Inferir(http, mensaje);

        // Assert
        codigo.Should().Be(esperado);
    }

    [Theory]
    [InlineData(400, "sdr_peticion_invalida")]
    [InlineData(404, "sdr_no_encontrado")]
    [InlineData(409, "sdr_conflicto")]
    [InlineData(503, "sdr_sin_fuente")]
    [InlineData(500, "sdr_error")]
    public void Inferir_MensajeDinamicoDesconocido_CaeAlCodigoGenericoPorEstadoHttp(int http, string esperado)
    {
        // Arrange / Act
        string codigo = CodigosSdr.Inferir(http, "texto que no esta en la tabla");

        // Assert
        codigo.Should().Be(esperado);
    }

    [Fact]
    public void SdrException_ConCodigoExplicito_LoRespeta()
    {
        // Arrange / Act
        SdrException ex = new(400, "texto cualquiera", "sdr_memoria_invalida");

        // Assert
        ex.CodigoMensaje.Should().Be("sdr_memoria_invalida");
    }

    [Fact]
    public void SdrException_SinCodigo_LoInfiereDelTexto()
    {
        // Arrange / Act
        SdrException ex = new(503, "No hay fuente de senal.");

        // Assert
        ex.CodigoMensaje.Should().Be("sdr_sin_fuente");
    }

    [Fact]
    public void Todos_ContieneLosCodigosGenericosYLosDeLaTabla()
    {
        // Arrange / Act
        IReadOnlyList<string> todos = CodigosSdr.Todos;

        // Assert
        todos.Should().Contain(["sdr_sin_fuente", "sdr_conflicto", "sdr_peticion_invalida", "sdr_error", "sdr_memoria_invalida", "sdr_perfil_invalido"]);
        todos.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Escritorio_TraduceTodosLosCodigosDelServicio()
    {
        // Arrange
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
        {
            d = d.Parent;
        }

        string textos = File.ReadAllText(Path.Combine(d!.FullName, "src", "RadioAficionado.Escritorio", "ViewModels", "TextosPaneles.cs"));
        List<string> codigos = [.. CodigosSdr.Todos, "sdr_memoria_invalida", "sdr_perfil_invalido"];

        // Act
        List<string> sinTraduccion = codigos.Where(c => System.Text.RegularExpressions.Regex.Count(textos, System.Text.RegularExpressions.Regex.Escape("[\"Err_" + c + "\"]")) != 2).ToList();

        // Assert
        sinTraduccion.Should().BeEmpty("cada codigo necesita una entrada en espanol y otra en ingles");
    }

    [Fact]
    public async Task Api_ErrorDeSdr_DevuelveMensajeYCodigoMensaje()
    {
        // Arrange
        string carpeta = Path.Combine(Path.GetTempPath(), "ra-cod-sdr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        MotorReceptores motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
        Mock<IClienteHubSdr> clienteHub = new();
        Mock<IHubClients<IClienteHubSdr>> clientes = new();
        clientes.SetupGet(c => c.All).Returns(clienteHub.Object);
        Mock<IHubContext<HubSdr, IClienteHubSdr>> hub = new();
        hub.SetupGet(h => h.Clients).Returns(clientes.Object);
        ProveedorInvitacionesSdrMinimo proveedor = new(Path.Combine(carpeta, "inv.json"), Path.Combine(carpeta, "inv.clave"));
        PoliticaComparticionSdr politica = new(RegionItu.Region1);
        ServicioSdr servicio = new(
            motor, Mock.Of<IReceptorSdr>(), proveedor, new ServicioComparticionSdr(proveedor, motor, politica), politica,
            new AlmacenMemoriasSdr(Path.Combine(carpeta, "mem.json")), new RepositorioPerfilesSdr(Path.Combine(carpeta, "perf.json")),
            hub.Object, NullLogger<ServicioSdr>.Instance, Path.Combine(carpeta, "grabaciones"));
        SdrApiController api = new(servicio);

        try
        {
            // Act
            IActionResult respuesta = await api.FrecuenciaCentral(new ValorSdrDto(7_000_000), CancellationToken.None);

            // Assert
            ObjectResult objeto = (ObjectResult)respuesta;
            using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(objeto.Value));
            objeto.StatusCode.Should().Be(503);
            json.RootElement.GetProperty("codigoMensaje").GetString().Should().Be("sdr_sin_fuente");
            json.RootElement.GetProperty("mensaje").GetString().Should().NotBeNullOrWhiteSpace();
        }
        finally
        {
            await servicio.DisposeAsync();
            await motor.DisposeAsync();
            try
            {
                Directory.Delete(carpeta, true);
            }
            catch (IOException)
            {
                // Limpieza de mejor esfuerzo.
            }
        }
    }
}
