using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Seguridad;
using RadioAficionado.Servicio.Servicios;
using RadioAficionado.Servicio.Tests.ControlRig;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Pruebas de la API local de la pantalla de radio (PRP control-rig-hamlib, Fase 5): catalogo, perfiles, activacion, aprobacion con token,
/// pruebas de CAT y PTT, radio compartido, importacion y exportacion, y los filtros de seguridad.
/// </summary>
public sealed class ControlRigApiControllerTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly EntornoConexionRig _entorno = new();
    private readonly ServicioEstadoOperacion _estado;
    private readonly ServidorProxyRigctl _proxy;
    private readonly RegistroAuditoriaRemota _auditoria = new();
    private readonly ControlRigApiController _controlador;

    public ControlRigApiControllerTests()
    {
        _estado = new ServicioEstadoOperacion(
            new Mock<IAudioPipeline>().Object,
            new Mock<IServicioWaterfall>().Object,
            new Mock<ILogger<ServicioEstadoOperacion>>().Object,
            _entorno.Servicio);
        _proxy = new ServidorProxyRigctl(() => null, new CoordinadorPtt(), new AjustesProxyRigctl(false, 0));
        _controlador = new ControlRigApiController(_estado, _proxy, _auditoria, NullLogger<ControlRigApiController>.Instance);
    }

    public async ValueTask DisposeAsync()
    {
        await _proxy.DisposeAsync();
        await _entorno.DisposeAsync();
    }

    private static JsonElement Cuerpo(object contenido) => JsonSerializer.SerializeToElement(contenido, _json);

    private static (int Codigo, JsonDocument Documento) Leer(IActionResult resultado)
    {
        ContentResult contenido = resultado.Should().BeOfType<ContentResult>().Subject;
        return (contenido.StatusCode ?? 200, JsonDocument.Parse(contenido.Content ?? "null"));
    }

    private async Task<PerfilRadio> GuardarPendienteAsync(string nombre = "Remoto")
    {
        PerfilRadio perfil = EntornoConexionRig.PerfilHamlib(nombre);
        return (await _entorno.Servicio.GuardarPerfilAsync(perfil, esLocal: false)).Perfil!;
    }

    // ---------------------------------------------------------------- consultas

    [Fact]
    public async Task Catalogo_DevuelveLosModelosAgrupadosPorFabricante()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.Catalogo(false, CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.GetProperty("total").GetInt32().Should().BeGreaterThan(0);
        doc.RootElement.GetProperty("fabricantes").GetArrayLength().Should().BeGreaterThan(0);
        doc.RootElement.GetProperty("modelos")[0].GetProperty("estabilidad").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task Puertos_IncluyenElNombreDelDispositivo()
    {
        // Act
        (_, JsonDocument doc) = Leer(await _controlador.Puertos(CancellationToken.None));

        // Assert
        doc.RootElement.EnumerateArray().Should().Contain(p => p.GetProperty("etiqueta").GetString()!.Contains("Silicon Labs"));
    }

    [Fact]
    public async Task Perfiles_SinPerfiles_DevuelveListaVaciaYSinActivo()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.Perfiles(CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.GetProperty("perfiles").GetArrayLength().Should().Be(0);
        doc.RootElement.GetProperty("activoId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public void Estado_SinRadio_EstaDesconectado()
    {
        // Act
        (_, JsonDocument doc) = Leer(_controlador.Estado().GetAwaiter().GetResult());

        // Assert
        doc.RootElement.GetProperty("estado").GetString().Should().Be("Desconectado");
        doc.RootElement.GetProperty("conectado").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Proponer_ModeloDelCatalogo_DevuelveValoresDerivados()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.Proponer(Cuerpo(new ProponerPerfilDto(1036, "HF", "YaesuFt891")), CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.GetProperty("bitsDeParada").GetInt32().Should().Be(2);
        doc.RootElement.GetProperty("controlFlujo").GetString().Should().Be("Hardware");
    }

    [Fact]
    public async Task Proponer_ModeloInexistente_Devuelve404()
    {
        // Act
        (int codigo, _) = Leer(await _controlador.Proponer(Cuerpo(new ProponerPerfilDto(99999, "X", null)), CancellationToken.None));

        // Assert
        codigo.Should().Be(404);
    }

    // ---------------------------------------------------------------- perfiles

    [Fact]
    public async Task Guardar_PerfilValidoLocal_QuedaAprobadoYSeLista()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.Guardar(Cuerpo(EntornoConexionRig.PerfilHamlib("HF")), CancellationToken.None));
        (_, JsonDocument lista) = Leer(await _controlador.Perfiles(CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.GetProperty("estado").GetString().Should().Be("Aprobado");
        lista.RootElement.GetProperty("perfiles").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Guardar_NombreRepetido_Devuelve409()
    {
        // Arrange
        await _controlador.Guardar(Cuerpo(EntornoConexionRig.PerfilHamlib("HF")), CancellationToken.None);

        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.Guardar(Cuerpo(EntornoConexionRig.PerfilHamlib("HF")), CancellationToken.None));

        // Assert
        codigo.Should().Be(409);
        doc.RootElement.GetProperty("codigoMensaje").GetString().Should().Be("nombre_duplicado");
    }

    [Fact]
    public async Task Guardar_ConBaudiosNoPermitidos_Devuelve400YNoGuarda()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.Guardar(Cuerpo(EntornoConexionRig.PerfilHamlib("HF") with { Baudios = 777 }), CancellationToken.None));

        // Assert
        codigo.Should().Be(400);
        doc.RootElement.GetProperty("errores").EnumerateArray().Should().Contain(e => e.GetProperty("campo").GetString() == "Baudios");
        (await _entorno.Repositorio.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Eliminar_SinConfirmar_Devuelve409YConConfirmacionBorra()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));

        // Act
        (int sinConfirmar, _) = Leer(await _controlador.Eliminar(perfil.Id, false, CancellationToken.None));
        (int confirmado, _) = Leer(await _controlador.Eliminar(perfil.Id, true, CancellationToken.None));

        // Assert
        sinConfirmar.Should().Be(409);
        confirmado.Should().Be(200);
        (await _entorno.Repositorio.ObtenerAsync(perfil.Id)).Should().BeNull();
    }

    [Fact]
    public async Task Eliminar_Inexistente_Devuelve404()
    {
        (int codigo, _) = Leer(await _controlador.Eliminar(Guid.NewGuid(), true, CancellationToken.None));
        codigo.Should().Be(404);
    }

    [Fact]
    public async Task Aprobar_PerfilPendiente_LoDejaActivableYQuedaAuditado()
    {
        // Arrange
        PerfilRadio pendiente = await GuardarPendienteAsync();

        // Act
        (int codigo, _) = Leer(await _controlador.Aprobar(pendiente.Id, CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        (await _entorno.Repositorio.ObtenerAsync(pendiente.Id))!.EsActivable.Should().BeTrue();
        _auditoria.Ultimas(1).Single().Accion.Should().Be("AprobarPerfil");
    }

    [Fact]
    public async Task Activar_PerfilPendiente_Devuelve409ConElCodigoDePendiente()
    {
        // Arrange
        PerfilRadio pendiente = await GuardarPendienteAsync();

        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.Activar(pendiente.Id, false, CancellationToken.None));

        // Assert
        codigo.Should().Be(409);
        doc.RootElement.GetProperty("codigoMensaje").GetString().Should().Be("perfil_pendiente");
        _entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task Activar_PerfilAprobado_ConectaYElEstadoLoRefleja()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));

        // Act
        (int codigo, _) = Leer(await _controlador.Activar(perfil.Id, false, CancellationToken.None));
        (_, JsonDocument estado) = Leer(await _controlador.Estado());
        (int desconectar, _) = Leer(await _controlador.Desconectar());

        // Assert
        codigo.Should().Be(200);
        estado.RootElement.GetProperty("conectado").GetBoolean().Should().BeTrue();
        desconectar.Should().Be(200);
        _estado.Conectado.Should().BeFalse();
    }

    [Fact]
    public async Task Activar_ConElRadioTransmitiendo_PideConfirmacionConSuCodigo()
    {
        // Arrange
        PerfilRadio a = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("A"));
        PerfilRadio b = await _entorno.GuardarAsync(EntornoConexionRig.PerfilNativo("B"));
        await _controlador.Activar(a.Id, false, CancellationToken.None);
        _entorno.Fabrica.Creados.First().Control.Estado = new EstadoRig
        {
            Frecuencia = RadioAficionado.Dominio.ObjetosDeValor.Frecuencia.DesdeHz(14_074_000),
            Transmitiendo = true
        };

        // Act
        (int sinConfirmar, JsonDocument doc) = Leer(await _controlador.Activar(b.Id, false, CancellationToken.None));
        (int confirmado, _) = Leer(await _controlador.Activar(b.Id, true, CancellationToken.None));

        // Assert
        sinConfirmar.Should().Be(409);
        doc.RootElement.GetProperty("codigoMensaje").GetString().Should().Be("confirmar_transmitiendo");
        confirmado.Should().Be(200);
    }

    // ---------------------------------------------------------------- pruebas

    [Fact]
    public async Task ProbarCat_ConBorradorValido_DevuelveExito()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.ProbarCat(Cuerpo(EntornoConexionRig.PerfilHamlib("Borrador")), CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.GetProperty("exito").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("duracionMs").GetInt64().Should().BeLessThan(5000);
    }

    [Fact]
    public async Task ProbarCat_ConBorradorInvalido_DevuelveElMotivoSinTocarElHardware()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.ProbarCat(Cuerpo(EntornoConexionRig.PerfilHamlib("Borrador") with { Baudios = 777 }), CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.GetProperty("exito").GetBoolean().Should().BeFalse();
        doc.RootElement.GetProperty("mensaje").GetString().Should().NotBeNullOrWhiteSpace();
        _entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ProbarPtt_LiberaElPttSiempre()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(await _controlador.ProbarPtt(Cuerpo(EntornoConexionRig.PerfilHamlib("Borrador")), CancellationToken.None));

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.GetProperty("pttLiberado").GetBoolean().Should().BeTrue();
        _entorno.Fabrica.Creados.Single().Control.Llamadas.Should().ContainInOrder("PTT 1", "PTT 0");
    }

    // ---------------------------------------------------------------- exportar, importar, diagnostico, auditoria

    [Fact]
    public async Task ExportarEImportar_LosPerfilesImportadosQuedanPendientesYSinPuerto()
    {
        // Arrange
        await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));
        (_, JsonDocument exportado) = Leer(await _controlador.Exportar(CancellationToken.None));
        string json = exportado.RootElement.GetProperty("json").GetString()!;

        // Act
        (int codigo, JsonDocument resultado) = Leer(await _controlador.Importar(Cuerpo(new ImportarPerfilesDto(json)), CancellationToken.None));
        IReadOnlyList<PerfilRadio> perfiles = await _entorno.Repositorio.ListarAsync();

        // Assert
        json.Should().NotContain("COM3");
        codigo.Should().Be(200);
        resultado.RootElement.GetProperty("importados").GetInt32().Should().Be(1);
        perfiles.Should().Contain(p => p.Origen == OrigenPerfil.Importado && p.Estado == EstadoAprobacionPerfil.Pendiente && string.IsNullOrEmpty(p.Puerto));
    }

    [Theory]
    [InlineData("")]
    [InlineData("esto no es json")]
    public async Task Importar_ArchivoNoValido_Devuelve400(string texto)
    {
        // Act
        (int codigo, _) = Leer(await _controlador.Importar(Cuerpo(new ImportarPerfilesDto(texto)), CancellationToken.None));

        // Assert
        codigo.Should().Be(400);
    }

    [Fact]
    public void Diagnostico_SinIntercambios_DevuelveTextoVacioONoNulo()
    {
        // Act
        (int codigo, JsonDocument doc) = Leer(_controlador.Diagnostico().GetAwaiter().GetResult());

        // Assert
        codigo.Should().Be(200);
        doc.RootElement.TryGetProperty("texto", out _).Should().BeTrue();
    }

    [Fact]
    public void Auditoria_DevuelveLasUltimasOrdenesRemotas()
    {
        // Arrange
        _auditoria.Registrar("usuario-1", "GuardarPerfil", "ok", 200, "perfil HF");

        // Act
        (_, JsonDocument doc) = Leer(_controlador.Auditoria().GetAwaiter().GetResult());

        // Assert
        doc.RootElement.EnumerateArray().Should().Contain(e => e.GetProperty("usuarioId").GetString() == "usuario-1");
    }

    // ---------------------------------------------------------------- radio compartido

    private static int PuertoLibre()
    {
        // Puerto unico en todo el proceso de pruebas (evita la colision entre clases que corren en paralelo).
        return RadioAficionado.Servicio.Tests.Interoperabilidad.ApoyoRed.PuertoLibre();
    }

    [Fact]
    public async Task Compartir_ActivarYDesactivar_CambiaElEstadoDelProxy()
    {
        // Arrange
        int puerto = PuertoLibre();

        // Act
        (int activar, JsonDocument activo) = Leer(await _controlador.EstablecerCompartir(Cuerpo(new AjustesCompartirDto(true, puerto))));
        (int desactivar, JsonDocument inactivo) = Leer(await _controlador.EstablecerCompartir(Cuerpo(new AjustesCompartirDto(false, puerto))));

        // Assert
        activar.Should().Be(200);
        activo.RootElement.GetProperty("activo").GetBoolean().Should().BeTrue();
        desactivar.Should().Be(200);
        inactivo.RootElement.GetProperty("activo").GetBoolean().Should().BeFalse();
        _auditoria.Ultimas(10).Should().Contain(e => e.Accion == "CompartirRadio");
    }

    [Theory]
    [InlineData(80)]
    [InlineData(70000)]
    public async Task Compartir_PuertoFueraDeRango_Devuelve400(int puerto)
    {
        (int codigo, _) = Leer(await _controlador.EstablecerCompartir(Cuerpo(new AjustesCompartirDto(true, puerto))));
        codigo.Should().Be(400);
    }

    // ---------------------------------------------------------------- filtros de seguridad

    private static ActionExecutingContext ContextoFiltro(IPAddress? origen, string? cabecera, string? nombreCabecera = RequierePanelRigAttribute.NombreCabecera, IServiceProvider? servicios = null)
    {
        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = origen;
        if (cabecera is not null && nombreCabecera is not null)
        {
            http.Request.Headers[nombreCabecera] = cabecera;
        }

        if (servicios is not null)
        {
            http.RequestServices = servicios;
        }

        return new ActionExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
    }

    [Fact]
    public void RequierePanelRig_SinCabecera_Rechaza403()
    {
        ActionExecutingContext contexto = ContextoFiltro(IPAddress.Loopback, null);
        new RequierePanelRigAttribute().OnActionExecuting(contexto);
        contexto.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
    }

    [Fact]
    public void RequierePanelRig_DesdeFueraDelEquipo_Rechaza403AunqueTengaLaCabecera()
    {
        ActionExecutingContext contexto = ContextoFiltro(IPAddress.Parse("203.0.113.9"), "1");
        new RequierePanelRigAttribute().OnActionExecuting(contexto);
        contexto.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
    }

    [Fact]
    public void RequierePanelRig_LoopbackConCabecera_Permite()
    {
        ActionExecutingContext contexto = ContextoFiltro(IPAddress.Loopback, "1");
        new RequierePanelRigAttribute().OnActionExecuting(contexto);
        contexto.Result.Should().BeNull();
    }

    [Fact]
    public void RequiereTokenLocal_SinValidadorOConTokenFalso_Rechaza403()
    {
        // Arrange
        ServicioTokenSesionLocal token = new();
        IServiceProvider conValidador = new ServiceCollection().AddSingleton<IValidadorCredencialLocal>(token).BuildServiceProvider();
        IServiceProvider sinValidador = new ServiceCollection().BuildServiceProvider();

        // Act
        ActionExecutingContext sinServicio = ContextoFiltro(IPAddress.Loopback, token.Token, ServicioTokenSesionLocal.NombreCabecera, sinValidador);
        ActionExecutingContext falso = ContextoFiltro(IPAddress.Loopback, "falso", ServicioTokenSesionLocal.NombreCabecera, conValidador);
        ActionExecutingContext vacio = ContextoFiltro(IPAddress.Loopback, null, ServicioTokenSesionLocal.NombreCabecera, conValidador);
        new RequiereTokenLocalAttribute("control").OnActionExecuting(sinServicio);
        new RequiereTokenLocalAttribute("control").OnActionExecuting(falso);
        new RequiereTokenLocalAttribute("control").OnActionExecuting(vacio);

        // Assert
        sinServicio.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        falso.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        vacio.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
    }

    [Fact]
    public void RequiereTokenLocal_ConTokenCorrecto_Permite()
    {
        // Arrange
        ServicioTokenSesionLocal token = new();
        IServiceProvider servicios = new ServiceCollection().AddSingleton<IValidadorCredencialLocal>(token).BuildServiceProvider();
        ActionExecutingContext contexto = ContextoFiltro(IPAddress.Loopback, token.Token, ServicioTokenSesionLocal.NombreCabecera, servicios);

        // Act
        new RequiereTokenLocalAttribute("control").OnActionExecuting(contexto);

        // Assert
        contexto.Result.Should().BeNull();
    }

    [Fact]
    public void ElControlador_TieneElFiltroDelPanelYLaAprobacionExigeTokenLocal()
    {
        // Assert
        typeof(ControlRigApiController).GetCustomAttributes(typeof(RequierePanelRigAttribute), true).Should().NotBeEmpty();
        System.Reflection.MethodInfo aprobar = typeof(ControlRigApiController).GetMethod(nameof(ControlRigApiController.Aprobar))!;
        aprobar.GetCustomAttributes(typeof(RequiereTokenLocalAttribute), true).Should().NotBeEmpty();
    }
}
