using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Data;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>
/// Buzon minimo de emergencias de la Web (ADR-043), nivel de servicio y controlador: saneado y limites, idempotencia, aislamiento entre personas,
/// entrega por el tunel solo a la estacion del propietario, acuses, retencion y degradacion a 503 si falta la tabla.
/// </summary>
public sealed class BuzonEmergenciasMovilTests : IDisposable
{
    private readonly ContextoIdentidadRadioAficionado _contexto;
    private readonly RepositorioBuzonEmergenciasMovilEf _repositorio;
    private readonly RegistroServiciosConectados _servicios = new();
    private readonly RelojDePrueba _reloj = new();
    private readonly Dictionary<string, Mock<IClienteHubTunel>> _estaciones = new();
    private readonly Mock<IHubContext<HubTunelServicio, IClienteHubTunel>> _tunel = new();
    private readonly ServicioBuzonEmergenciasMovil _servicio;

    public BuzonEmergenciasMovilTests()
    {
        DbContextOptions<ContextoIdentidadRadioAficionado> opciones = new DbContextOptionsBuilder<ContextoIdentidadRadioAficionado>()
            .UseInMemoryDatabase("buzon_" + Guid.NewGuid().ToString("N")).Options;
        _contexto = new ContextoIdentidadRadioAficionado(opciones);
        _repositorio = new RepositorioBuzonEmergenciasMovilEf(_contexto);
        Mock<IHubClients<IClienteHubTunel>> clientes = new();
        clientes.Setup(c => c.Client(It.IsAny<string>())).Returns<string>(conexion =>
        {
            if (!_estaciones.TryGetValue(conexion, out Mock<IClienteHubTunel>? estacion))
            {
                estacion = new Mock<IClienteHubTunel>();
                estacion.Setup(e => e.RecibirEmergenciaMovil(It.IsAny<EmergenciaMovilTunelDto>())).Returns(Task.CompletedTask);
                _estaciones[conexion] = estacion;
            }

            return estacion.Object;
        });
        _tunel.SetupGet(t => t.Clients).Returns(clientes.Object);
        _servicio = new ServicioBuzonEmergenciasMovil(_repositorio, _tunel.Object, _servicios, _reloj, NullLogger<ServicioBuzonEmergenciasMovil>.Instance);
    }

    public void Dispose() => _contexto.Dispose();

    private static Dictionary<string, string> Campos(string mensaje = "Necesitamos ayuda") => new() { ["estado"] = "operativo", ["notas"] = mensaje };

    private int Entregas(string conexion) => _estaciones.TryGetValue(conexion, out Mock<IClienteHubTunel>? m)
        ? m.Invocations.Count(i => i.Method.Name == nameof(IClienteHubTunel.RecibirEmergenciaMovil))
        : 0;

    [Fact]
    public void Sanear_QuitaControlesConservaSaltosYAcotaLaLongitud()
    {
        // Arrange
        string sucio = "  hola\u0000\u0007\r\nmundo\t" + new string('x', 5000);

        // Act
        string limpio = ServicioBuzonEmergenciasMovil.Sanear(sucio);

        // Assert
        limpio.Should().StartWith("hola\nmundo");
        limpio.Should().NotContain("\u0000").And.NotContain("\r").And.NotContain("\t");
        limpio.Length.Should().Be(ServicioBuzonEmergenciasMovil.MaximoValor);
    }

    [Fact]
    public async Task Recibir_MensajeValido_QuedaRecibidoConCuerpoSaneado()
    {
        // Arrange
        Guid id = Guid.NewGuid();

        // Act
        ResultadoRecepcionBuzon r = await _servicio.RecibirAsync("u1", id, "checkin", new Dictionary<string, string> { ["notas"] = "ok\u0001", ["vacio"] = "   " }, _reloj.GetUtcNow().UtcDateTime);

        // Assert
        r.Resultado.Should().Be(ResultadoBuzonEmergencias.Aceptado);
        r.Mensaje!.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Recibido);
        r.Mensaje.Formulario.Should().Be("CHECKIN");
        r.Mensaje.CamposJson.Should().Be("{\"notas\":\"ok\"}");
    }

    [Fact]
    public async Task Recibir_MismoIdDosVeces_EsIdempotente()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Act
        ResultadoRecepcionBuzon segunda = await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos("otro texto distinto"), null);

        // Assert
        segunda.Resultado.Should().Be(ResultadoBuzonEmergencias.Duplicado);
        (await _contexto.MensajesEmergenciaMovil.CountAsync()).Should().Be(1);
        segunda.Mensaje!.CamposJson.Should().Contain("Necesitamos ayuda", "el reintento nunca sobrescribe el mensaje original");
    }

    [Fact]
    public async Task Recibir_MismoIdDeOtraPersona_NoColisionaNiSeFiltra()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos("secreto de u1"), null);

        // Act
        ResultadoRecepcionBuzon deU2 = await _servicio.RecibirAsync("u2", id, "CHECKIN", Campos("de u2"), null);
        MensajeEmergenciaMovil? u2LeeElDeU1 = await _servicio.ObtenerAsync("u2", Guid.NewGuid());

        // Assert
        deU2.Resultado.Should().Be(ResultadoBuzonEmergencias.Aceptado);
        deU2.Mensaje!.CamposJson.Should().NotContain("secreto de u1");
        u2LeeElDeU1.Should().BeNull();
        (await _contexto.MensajesEmergenciaMovil.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Obtener_MensajeDeOtraPersona_DevuelveNull()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Act
        MensajeEmergenciaMovil? ajeno = await _servicio.ObtenerAsync("u2", id);
        IReadOnlyList<MensajeEmergenciaMovil> listaAjena = await _servicio.ListarAsync("u2", 50);

        // Assert
        ajeno.Should().BeNull();
        listaAjena.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ICS 213")]
    [InlineData("a;drop table")]
    public async Task Recibir_FormularioInvalido_SeRechaza(string formulario)
    {
        // Act
        ResultadoRecepcionBuzon r = await _servicio.RecibirAsync("u1", Guid.NewGuid(), formulario, Campos(), null);

        // Assert
        r.Resultado.Should().Be(ResultadoBuzonEmergencias.Invalido);
    }

    [Fact]
    public async Task Recibir_IdVacio_SeRechaza()
    {
        // Act
        ResultadoRecepcionBuzon r = await _servicio.RecibirAsync("u1", Guid.Empty, "CHECKIN", Campos(), null);

        // Assert
        r.Resultado.Should().Be(ResultadoBuzonEmergencias.Invalido);
    }

    [Fact]
    public async Task Recibir_CamposAusentesVaciosOSoloEspacios_SeRechaza()
    {
        // Act
        ResultadoRecepcionBuzon nulo = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", null, null);
        ResultadoRecepcionBuzon vacio = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", new Dictionary<string, string>(), null);
        ResultadoRecepcionBuzon espacios = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", new Dictionary<string, string> { ["a"] = "  " }, null);

        // Assert
        nulo.Resultado.Should().Be(ResultadoBuzonEmergencias.CamposInvalidos);
        vacio.Resultado.Should().Be(ResultadoBuzonEmergencias.CamposInvalidos);
        espacios.Resultado.Should().Be(ResultadoBuzonEmergencias.CamposInvalidos);
    }

    [Fact]
    public async Task Recibir_ClaveDeCampoInvalidaOMasDeLosCamposPermitidos_SeRechaza()
    {
        // Arrange
        Dictionary<string, string> demasiados = Enumerable.Range(0, ServicioBuzonEmergenciasMovil.MaximoCampos + 1).ToDictionary(i => "c" + i, _ => "x");

        // Act
        ResultadoRecepcionBuzon clave = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", new Dictionary<string, string> { ["a b"] = "x" }, null);
        ResultadoRecepcionBuzon muchos = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", demasiados, null);

        // Assert
        clave.Resultado.Should().Be(ResultadoBuzonEmergencias.CamposInvalidos);
        muchos.Resultado.Should().Be(ResultadoBuzonEmergencias.CamposInvalidos);
    }

    [Fact]
    public async Task Recibir_ContenidoSuperaElTope_DaTamanoExcedidoYNoGuarda()
    {
        // Arrange
        Dictionary<string, string> grande = Enumerable.Range(0, 10).ToDictionary(i => "c" + i, _ => new string('x', ServicioBuzonEmergenciasMovil.MaximoValor));

        // Act
        ResultadoRecepcionBuzon r = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", grande, null);

        // Assert
        r.Resultado.Should().Be(ResultadoBuzonEmergencias.TamanoExcedido);
        (await _contexto.MensajesEmergenciaMovil.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Recibir_BuzonLleno_RechazaNuevosPeroAceptaElReintentoDeUnoExistente()
    {
        // Arrange
        Guid primero = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", primero, "CHECKIN", Campos(), null);
        for (int i = 1; i < ServicioBuzonEmergenciasMovil.MaximoPendientes; i++)
        {
            (await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", Campos(), null)).Resultado.Should().Be(ResultadoBuzonEmergencias.Aceptado);
        }

        // Act
        ResultadoRecepcionBuzon nuevo = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", Campos(), null);
        ResultadoRecepcionBuzon reintento = await _servicio.RecibirAsync("u1", primero, "CHECKIN", Campos(), null);
        ResultadoRecepcionBuzon deOtraPersona = await _servicio.RecibirAsync("u2", Guid.NewGuid(), "CHECKIN", Campos(), null);

        // Assert
        nuevo.Resultado.Should().Be(ResultadoBuzonEmergencias.BuzonLleno);
        reintento.Resultado.Should().Be(ResultadoBuzonEmergencias.Duplicado);
        deOtraPersona.Resultado.Should().Be(ResultadoBuzonEmergencias.Aceptado, "la cuota es por persona");
    }

    [Fact]
    public async Task Recibir_FechaDelTelefonoAbsurda_SeAcotaALaDelServidor()
    {
        // Arrange
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;

        // Act
        ResultadoRecepcionBuzon futura = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", Campos(), ahora.AddYears(5));
        ResultadoRecepcionBuzon antigua = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", Campos(), ahora.AddYears(-5));
        ResultadoRecepcionBuzon razonable = await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", Campos(), ahora.AddHours(-2));

        // Assert
        futura.Mensaje!.CreadoEnCliente.Should().Be(ahora);
        antigua.Mensaje!.CreadoEnCliente.Should().Be(ahora);
        razonable.Mensaje!.CreadoEnCliente.Should().Be(ahora.AddHours(-2));
    }

    [Fact]
    public async Task Recibir_EstacionConectada_EntregaPorElTunelSoloAEsaConexion()
    {
        // Arrange
        _servicios.Registrar("u1", "conn-u1");
        _servicios.Registrar("u2", "conn-u2");
        Guid id = Guid.NewGuid();

        // Act
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Assert
        Entregas("conn-u1").Should().Be(1);
        Entregas("conn-u2").Should().Be(0, "el mensaje de una persona nunca llega a la estacion de otra");
        MensajeEmergenciaMovil guardado = (await _servicio.ObtenerAsync("u1", id))!;
        guardado.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Recibido, "solo el acuse de la estacion lo marca como entregado");
        guardado.Intentos.Should().Be(1);
    }

    [Fact]
    public async Task Recibir_EstacionDesconectada_QuedaPendienteYSeReenviaAlConectarse()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);
        _estaciones.Should().BeEmpty();
        _servicios.Registrar("u1", "conn-u1");

        // Act
        int reenviados = await _servicio.EntregarPendientesAsync("u1");

        // Assert
        reenviados.Should().Be(1);
        Entregas("conn-u1").Should().Be(1);
    }

    [Fact]
    public async Task Recibir_ReintentoDeUnMensajeYaEntregado_NoSeVuelveAEnviar()
    {
        // Arrange
        _servicios.Registrar("u1", "conn-u1");
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);
        await _servicio.RegistrarAcuseAsync("u1", new AcuseEmergenciaMovilDto(id, AcuseEmergenciaMovilDto.Entregado));

        // Act
        ResultadoRecepcionBuzon r = await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Assert
        r.Resultado.Should().Be(ResultadoBuzonEmergencias.Duplicado);
        r.Mensaje!.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Entregado);
        Entregas("conn-u1").Should().Be(1);
    }

    [Fact]
    public async Task Recibir_FalloDelTunel_NoRompeYElMensajeSigueEnElBuzon()
    {
        // Arrange
        _servicios.Registrar("u1", "conn-u1");
        Mock<IClienteHubTunel> rota = new();
        rota.Setup(e => e.RecibirEmergenciaMovil(It.IsAny<EmergenciaMovilTunelDto>())).ThrowsAsync(new InvalidOperationException("conexion cerrada"));
        _estaciones["conn-u1"] = rota;
        Guid id = Guid.NewGuid();

        // Act
        ResultadoRecepcionBuzon r = await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Assert
        r.Resultado.Should().Be(ResultadoBuzonEmergencias.Aceptado);
        (await _servicio.ObtenerAsync("u1", id))!.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Recibido);
    }

    [Fact]
    public async Task Acuse_Entregado_MarcaEntregadoYNoVuelveAcambiar()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Act
        bool primero = await _servicio.RegistrarAcuseAsync("u1", new AcuseEmergenciaMovilDto(id, AcuseEmergenciaMovilDto.Entregado));
        bool segundo = await _servicio.RegistrarAcuseAsync("u1", new AcuseEmergenciaMovilDto(id, AcuseEmergenciaMovilDto.Descartado, "campos_invalidos"));

        // Assert
        primero.Should().BeTrue();
        segundo.Should().BeFalse("un estado final no se reabre");
        MensajeEmergenciaMovil m = (await _servicio.ObtenerAsync("u1", id))!;
        m.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Entregado);
        m.EntregadoEn.Should().NotBeNull();
    }

    [Fact]
    public async Task Acuse_Descartado_GuardaElMotivoEstable()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Act
        await _servicio.RegistrarAcuseAsync("u1", new AcuseEmergenciaMovilDto(id, AcuseEmergenciaMovilDto.Descartado, "campos_invalidos"));

        // Assert
        MensajeEmergenciaMovil m = (await _servicio.ObtenerAsync("u1", id))!;
        m.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Descartado);
        m.MotivoDescarte.Should().Be("campos_invalidos");
    }

    [Fact]
    public async Task Acuse_DeLaEstacionDeOtraPersona_NoTocaElMensaje()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Act
        bool cambio = await _servicio.RegistrarAcuseAsync("u2", new AcuseEmergenciaMovilDto(id, AcuseEmergenciaMovilDto.Entregado));

        // Assert
        cambio.Should().BeFalse();
        (await _servicio.ObtenerAsync("u1", id))!.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Recibido);
    }

    [Fact]
    public async Task Acuse_ResultadoDesconocidoOMotivoConCaracteresRaros_SeNeutraliza()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);

        // Act
        bool desconocido = await _servicio.RegistrarAcuseAsync("u1", new AcuseEmergenciaMovilDto(id, "otra-cosa"));
        await _servicio.RegistrarAcuseAsync("u1", new AcuseEmergenciaMovilDto(id, AcuseEmergenciaMovilDto.Descartado, "<script>alert(1)</script>"));

        // Assert
        desconocido.Should().BeFalse();
        (await _servicio.ObtenerAsync("u1", id))!.MotivoDescarte.Should().Be("rechazado");
    }

    [Fact]
    public async Task Retencion_PendientesViejosCaducanYFinalesViejosSeEliminan()
    {
        // Arrange
        Guid pendiente = Guid.NewGuid();
        Guid entregado = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", pendiente, "CHECKIN", Campos(), null);
        await _servicio.RecibirAsync("u1", entregado, "CHECKIN", Campos(), null);
        await _servicio.RegistrarAcuseAsync("u1", new AcuseEmergenciaMovilDto(entregado, AcuseEmergenciaMovilDto.Entregado));
        _reloj.Avanzar(TimeSpan.FromDays(ServicioBuzonEmergenciasMovil.DiasRetencionFinal + 1));

        // Act
        await _servicio.RecibirAsync("u1", Guid.NewGuid(), "CHECKIN", Campos(), null);

        // Assert
        MensajeEmergenciaMovil caducado = (await _servicio.ObtenerAsync("u1", pendiente))!;
        caducado.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Descartado);
        caducado.MotivoDescarte.Should().Be("caducado");
        (await _servicio.ObtenerAsync("u1", entregado)).Should().BeNull();
    }

    [Fact]
    public void EsTablaInexistente_DetectaLa42P01AunqueVayaEnvuelta()
    {
        // Arrange
        PostgresException pg = new("la relacion no existe", "ERROR", "ERROR", PostgresErrorCodes.UndefinedTable);
        Exception envuelta = new InvalidOperationException("fallo", new DbUpdateException("x", pg));
        PostgresException otra = new("duplicado", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation);

        // Assert
        EmergenciasMovilController.EsTablaInexistente(pg).Should().BeTrue();
        EmergenciasMovilController.EsTablaInexistente(envuelta).Should().BeTrue();
        EmergenciasMovilController.EsTablaInexistente(otra).Should().BeFalse();
        EmergenciasMovilController.EsTablaInexistente(null).Should().BeFalse();
    }

    private static EmergenciasMovilController ControladorCon(ServicioBuzonEmergenciasMovil servicio, ILimitadorEnviosCorreo limitador, string usuario)
    {
        EmergenciasMovilController c = new(servicio, limitador, NullLogger<EmergenciasMovilController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, usuario)], "prueba")) }
            }
        };
        return c;
    }

    [Fact]
    public async Task Controlador_SinTabla_ContestaUn503UniformeConRetryAfterYNuncaUn500()
    {
        // Arrange
        Mock<IRepositorioBuzonEmergenciasMovil> repo = new();
        repo.Setup(r => r.AplicarRetencionAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PostgresException("no existe", "ERROR", "ERROR", PostgresErrorCodes.UndefinedTable));
        repo.Setup(r => r.ObtenerAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("fallo", new PostgresException("no existe", "ERROR", "ERROR", PostgresErrorCodes.UndefinedTable)));
        repo.Setup(r => r.ListarAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PostgresException("no existe", "ERROR", "ERROR", PostgresErrorCodes.UndefinedTable));
        ServicioBuzonEmergenciasMovil servicio = new(repo.Object, _tunel.Object, _servicios, _reloj, NullLogger<ServicioBuzonEmergenciasMovil>.Instance);
        EmergenciasMovilController controlador = ControladorCon(servicio, new LimitadorEnviosCorreo(_reloj), "u1");

        // Act
        IActionResult post = await controlador.RecibirMensaje(new EnvioMensajeEmergenciaMovil(Guid.NewGuid(), "CHECKIN", Campos(), null, "movil"), default);
        IActionResult get = await controlador.Estado(Guid.NewGuid(), default);
        IActionResult lista = await controlador.Listar(50, default);

        // Assert
        foreach (IActionResult r in new[] { post, get, lista })
        {
            ObjectResult o = r.Should().BeOfType<ObjectResult>().Subject;
            o.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
            o.Value.Should().BeOfType<ErrorApiMovil>().Which.Codigo.Should().Be(EmergenciasMovilController.CodigoNoDisponible);
        }

        controlador.Response.Headers.RetryAfter.ToString().Should().Be("300");
    }

    [Fact]
    public async Task Controlador_UnErrorDistintoDeTablaInexistente_NoSeEnmascaraComo503()
    {
        // Arrange
        Mock<IRepositorioBuzonEmergenciasMovil> repo = new();
        repo.Setup(r => r.AplicarRetencionAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("otro fallo"));
        ServicioBuzonEmergenciasMovil servicio = new(repo.Object, _tunel.Object, _servicios, _reloj, NullLogger<ServicioBuzonEmergenciasMovil>.Instance);
        EmergenciasMovilController controlador = ControladorCon(servicio, new LimitadorEnviosCorreo(_reloj), "u1");

        // Act
        Func<Task> accion = () => controlador.RecibirMensaje(new EnvioMensajeEmergenciaMovil(Guid.NewGuid(), "CHECKIN", Campos(), null, "movil"), default);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>("solo la tabla inexistente degrada a 503; el resto lo registra el middleware de errores");
    }

    [Fact]
    public async Task Controlador_LimiteDeRitmo_Da429ConRetryAfterYNoGuarda()
    {
        // Arrange
        EmergenciasMovilController controlador = ControladorCon(_servicio, new LimitadorEnviosCorreo(_reloj), "u1");
        IActionResult ultimo = new OkResult();

        // Act
        for (int i = 0; i <= EmergenciasMovilController.MaximoEnviosPorVentana; i++)
        {
            ultimo = await controlador.RecibirMensaje(new EnvioMensajeEmergenciaMovil(Guid.NewGuid(), "CHECKIN", Campos(), null, "movil"), default);
        }

        // Assert
        ObjectResult o = ultimo.Should().BeOfType<ObjectResult>().Subject;
        o.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        controlador.Response.Headers.RetryAfter.ToString().Should().Be("60");
        (await _contexto.MensajesEmergenciaMovil.CountAsync()).Should().Be(EmergenciasMovilController.MaximoEnviosPorVentana);
    }

    [Fact]
    public async Task Hub_AcuseDeLaEstacion_SoloAfectaAMensajesDelPropietarioDeLaConexion()
    {
        // Arrange
        Guid idU1 = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", idU1, "CHECKIN", Campos(), null);
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u2")], "prueba")));
        Mock<IHubContext<HubRelayRig, IClienteHubRelay>> relay = new();
        HubTunelServicio hubDeU2 = new(_servicios, relay.Object, NullLogger<HubTunelServicio>.Instance, _buzonEmergencias: _servicio) { Context = contexto.Object };

        // Act
        await hubDeU2.ReportarEmergenciaMovilRecibida(new AcuseEmergenciaMovilDto(idU1, AcuseEmergenciaMovilDto.Entregado));

        // Assert
        (await _servicio.ObtenerAsync("u1", idU1))!.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Recibido);
    }

    [Fact]
    public async Task Hub_AcuseDeLaEstacionPropia_MarcaEntregado()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        await _servicio.RecibirAsync("u1", id, "CHECKIN", Campos(), null);
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "prueba")));
        Mock<IHubContext<HubRelayRig, IClienteHubRelay>> relay = new();
        HubTunelServicio hub = new(_servicios, relay.Object, NullLogger<HubTunelServicio>.Instance, _buzonEmergencias: _servicio) { Context = contexto.Object };

        // Act
        await hub.ReportarEmergenciaMovilRecibida(new AcuseEmergenciaMovilDto(id, AcuseEmergenciaMovilDto.Entregado));

        // Assert
        (await _servicio.ObtenerAsync("u1", id))!.Estado.Should().Be(EstadoMensajeEmergenciaMovil.Entregado);
    }
}
