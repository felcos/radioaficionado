using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas de seguridad y de funcionamiento de los comandos remotos del radio (PRP control-rig-hamlib, Fase 4):
/// aislamiento por usuario, limite de ritmo, validacion con listas blancas, aprobacion solo local, arbitraje de PTT y auditoria.
/// </summary>
public sealed class ServicioComandosRemotosRigTests : IAsyncDisposable
{
    private const string Propietario = "usuario-propietario";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly TiempoFalsoPtt _reloj = new();
    private readonly CoordinadorPtt _coordinador;
    private readonly EntornoConexionRig _entorno;
    private readonly RegistroAuditoriaRemota _auditoria;
    private readonly ServicioComandosRemotosRig _comandos;

    public ServicioComandosRemotosRigTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _entorno = new EntornoConexionRig(_coordinador);
        _auditoria = new RegistroAuditoriaRemota(null, _reloj);
        _comandos = new ServicioComandosRemotosRig(
            _entorno.Servicio,
            new ControlRigActivo(_entorno.Servicio),
            _coordinador,
            _auditoria,
            new LimitadorComandosRemotos(_reloj, 20),
            new PropietarioEstacion(Propietario, fijadoPorConfiguracion: true));
    }

    public async ValueTask DisposeAsync()
    {
        _coordinador.Dispose();
        await _entorno.DisposeAsync();
    }

    private static ComandoRemotoRig Comando(TipoComandoRig tipo, string usuario = Propietario, params (string Clave, string Valor)[] datos)
    {
        Dictionary<string, string> payload = datos.ToDictionary(d => d.Clave, d => d.Valor);
        return ComandoRemotoRig.Crear(tipo, usuario, payload);
    }

    private static string Serializar(PerfilRadio perfil) => JsonSerializer.Serialize(perfil, _json);

    private async Task<PerfilRadio> PerfilAprobadoActivoAsync()
    {
        PerfilRadio guardado = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));
        (await _entorno.Servicio.ActivarPerfilAsync(guardado.Id)).Exito.Should().BeTrue();
        return guardado;
    }

    // ---------------------------------------------------------------- aislamiento por usuario

    [Fact]
    public async Task EjecutarAsync_UsuarioDistintoAlPropietario_SeRechazaConCodigo403YSeAudita()
    {
        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ListarPerfiles, "otro-usuario"));

        // Assert
        respuesta.Exitoso.Should().BeFalse();
        respuesta.CodigoHttp.Should().Be(403);
        EntradaAuditoriaRemota entrada = _auditoria.Ultimas(1).Single();
        entrada.UsuarioId.Should().Be("otro-usuario");
        entrada.Resultado.Should().Be("rechazado");
        entrada.CodigoHttp.Should().Be(403);
    }

    [Fact]
    public async Task EjecutarAsync_SinPropietarioConocido_SeRechazaTodo()
    {
        // Arrange
        ServicioComandosRemotosRig sinPropietario = new(
            _entorno.Servicio, new ControlRigActivo(_entorno.Servicio), _coordinador, _auditoria,
            new LimitadorComandosRemotos(_reloj), new PropietarioEstacion());

        // Act
        RespuestaRemotoRig respuesta = await sinPropietario.EjecutarAsync(Comando(TipoComandoRig.ListarPerfiles));

        // Assert
        respuesta.CodigoHttp.Should().Be(403);
    }

    [Fact]
    public async Task EjecutarAsync_UnUsuarioAjenoNoPuedeVerNiTocarLosPerfilesDelPropietario()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("Mio"));

        // Act
        RespuestaRemotoRig listar = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ListarPerfiles, "intruso"));
        RespuestaRemotoRig activar = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ActivarPerfil, "intruso", ("perfilId", perfil.Id.ToString())));
        RespuestaRemotoRig eliminar = await _comandos.EjecutarAsync(Comando(TipoComandoRig.EliminarPerfil, "intruso", ("perfilId", perfil.Id.ToString()), ("confirmado", "true")));

        // Assert
        listar.CodigoHttp.Should().Be(403);
        activar.CodigoHttp.Should().Be(403);
        eliminar.CodigoHttp.Should().Be(403);
        (await _entorno.Repositorio.ObtenerAsync(perfil.Id)).Should().NotBeNull("el perfil sigue ahi");
        _entorno.Fabrica.Creados.Should().BeEmpty("ningun comando ajeno llega al hardware");
    }

    // ---------------------------------------------------------------- limite de ritmo

    [Fact]
    public async Task EjecutarAsync_MasDe20ComandosPorSegundo_ElExcedenteSeLimitaYSeAudita()
    {
        // Act
        List<RespuestaRemotoRig> respuestas = new();
        for (int i = 0; i < 25; i++)
        {
            respuestas.Add(await _comandos.EjecutarAsync(Comando(TipoComandoRig.ObtenerEstadoControlRig)));
        }

        // Assert
        respuestas.Take(20).Should().OnlyContain(r => r.Exitoso);
        respuestas.Skip(20).Should().OnlyContain(r => r.CodigoHttp == 429);
        _auditoria.Ultimas(100).Should().Contain(e => e.CodigoHttp == 429);
    }

    [Fact]
    public async Task EjecutarAsync_TrasUnSegundo_ElCupoSeRenueva()
    {
        // Arrange
        for (int i = 0; i < 20; i++)
        {
            await _comandos.EjecutarAsync(Comando(TipoComandoRig.ObtenerEstadoControlRig));
        }

        // Act
        _reloj.Avanzar(TimeSpan.FromMilliseconds(1100));
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ObtenerEstadoControlRig));

        // Assert
        respuesta.Exitoso.Should().BeTrue();
    }

    // ---------------------------------------------------------------- perfiles: validacion y aprobacion

    [Fact]
    public async Task GuardarPerfil_Valido_QuedaPendienteYNoSePuedeActivar()
    {
        // Arrange
        PerfilRadio perfil = EntornoConexionRig.PerfilHamlib("Desde la web") with { Estado = EstadoAprobacionPerfil.Aprobado, Origen = OrigenPerfil.Local };

        // Act
        RespuestaRemotoRig guardar = await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, Propietario, ("perfil", Serializar(perfil))));
        RespuestaRemotoRig activar = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ActivarPerfil, Propietario, ("perfilId", perfil.Id.ToString())));

        // Assert
        guardar.Exitoso.Should().BeTrue();
        PerfilRadio? guardado = await _entorno.Repositorio.ObtenerAsync(perfil.Id);
        guardado!.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente, "aunque el cliente diga Aprobado");
        guardado.Origen.Should().Be(OrigenPerfil.Remoto);
        activar.Exitoso.Should().BeFalse();
        activar.CodigoHttp.Should().Be(409);
        _entorno.Fabrica.Creados.Should().BeEmpty();
        _entorno.Motor.Arrancados.Should().BeEmpty();
    }

    [Theory]
    [InlineData("baudios")]
    [InlineData("modelo")]
    [InlineData("puerto")]
    [InlineData("inyeccion")]
    [InlineData("puertoPtt")]
    [InlineData("rutaMotor")]
    public async Task GuardarPerfil_ConParametrosInvalidos_SeRechazaSinLlegarAlHardwareYQuedaRegistrado(string caso)
    {
        // Arrange
        PerfilRadio basico = EntornoConexionRig.PerfilHamlib("Malicioso");
        PerfilRadio malo = caso switch
        {
            "baudios" => basico with { Baudios = 12345 },
            "modelo" => basico with { IdModeloHamlib = 99999 },
            "puerto" => basico with { Puerto = "COM99" },
            "inyeccion" => basico with { Puerto = "COM3 & calc.exe" },
            "puertoPtt" => basico with { MetodoPtt = MetodoPttPerfil.Rts, PuertoPtt = @"\\.\PhysicalDrive0" },
            _ => basico with { TipoConexion = TipoConexionPerfil.RigctldExterno, HostRigctld = "evil.example", PuertoRigctld = 4532 }
        };

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, Propietario, ("perfil", Serializar(malo))));

        // Assert
        respuesta.Exitoso.Should().BeFalse();
        respuesta.CodigoHttp.Should().Be(400);
        (await _entorno.Repositorio.ListarAsync()).Should().BeEmpty("no se guarda nada invalido");
        _entorno.Fabrica.Creados.Should().BeEmpty("no llega al hardware");
        _entorno.Motor.Arrancados.Should().BeEmpty();
        _entorno.Comprobador.Comprobados.Should().BeEmpty();
        _auditoria.Ultimas(1).Single().Should().Match<EntradaAuditoriaRemota>(e => e.UsuarioId == Propietario && e.Resultado == "rechazado" && e.CodigoHttp == 400);
    }

    [Fact]
    public async Task GuardarPerfil_ConJsonRoto_Devuelve400()
    {
        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, Propietario, ("perfil", "{ no es json")));

        // Assert
        respuesta.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task GuardarPerfil_ConNombreRepetido_Devuelve409()
    {
        // Arrange
        await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));
        PerfilRadio otro = EntornoConexionRig.PerfilHamlib("HF");

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, Propietario, ("perfil", Serializar(otro))));

        // Assert
        respuesta.CodigoHttp.Should().Be(409);
    }

    [Fact]
    public async Task EjecutarAsync_IntentoRemotoDeAprobar_SeRechazaYElPerfilSigueSiendoPendiente()
    {
        // Arrange: un perfil pendiente (llegado de fuera) y comandos que intentan aprobarlo por cualquier via.
        PerfilRadio pendiente = EntornoConexionRig.PerfilHamlib("Pendiente") with { Estado = EstadoAprobacionPerfil.Pendiente, Origen = OrigenPerfil.Remoto };
        await _entorno.GuardarAsync(pendiente);
        TipoComandoRig inventado = (TipoComandoRig)999;

        // Act
        RespuestaRemotoRig porTipoInventado = await _comandos.EjecutarAsync(Comando(inventado, Propietario, ("perfilId", pendiente.Id.ToString())));
        RespuestaRemotoRig porGuardado = await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, Propietario,
            ("perfil", Serializar(pendiente with { Estado = EstadoAprobacionPerfil.Aprobado, Origen = OrigenPerfil.Local })), ("aprobar", "true")));

        // Assert
        porTipoInventado.Exitoso.Should().BeFalse();
        porTipoInventado.CodigoHttp.Should().Be(400);
        porGuardado.Exitoso.Should().BeTrue("se guarda, pero como pendiente");
        (await _entorno.Repositorio.ObtenerAsync(pendiente.Id))!.EsActivable.Should().BeFalse();
        Enum.GetNames<TipoComandoRig>().Should().NotContain(n => n.Contains("Aprobar", StringComparison.OrdinalIgnoreCase),
            "el relay no tiene ningun comando de aprobar");
    }

    [Fact]
    public async Task EjecutarAsync_EditarDesdeFueraUnPerfilAprobado_VuelveAPendiente()
    {
        // Arrange
        PerfilRadio aprobado = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, Propietario,
            ("perfil", Serializar(aprobado with { Baudios = 19200 }))));

        // Assert
        respuesta.Exitoso.Should().BeTrue();
        (await _entorno.Repositorio.ObtenerAsync(aprobado.Id))!.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
    }

    [Fact]
    public async Task ProbarCat_ConPerfilPendiente_SeRechazaSinTocarElHardware()
    {
        // Arrange
        PerfilRadio pendiente = EntornoConexionRig.PerfilHamlib("Pendiente") with { Estado = EstadoAprobacionPerfil.Pendiente };
        await _entorno.GuardarAsync(pendiente);

        // Act
        RespuestaRemotoRig cat = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ProbarCat, Propietario, ("perfilId", pendiente.Id.ToString())));
        RespuestaRemotoRig ptt = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ProbarPtt, Propietario, ("perfilId", pendiente.Id.ToString())));

        // Assert
        cat.CodigoHttp.Should().Be(409);
        ptt.CodigoHttp.Should().Be(409);
        _entorno.Fabrica.Creados.Should().BeEmpty();
        _entorno.Motor.Arrancados.Should().BeEmpty();
    }

    [Fact]
    public async Task ProbarCat_ConPerfilAprobado_DevuelveElResultadoEnJson()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ProbarCat, Propietario, ("perfilId", perfil.Id.ToString())));

        // Assert
        respuesta.Exitoso.Should().BeTrue();
        using JsonDocument documento = JsonDocument.Parse(respuesta.Datos!["json"]);
        documento.RootElement.GetProperty("exito").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task ActivarPerfil_Aprobado_ConectaYElPerfilActivoSeVeEnElEstado()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ActivarPerfil, Propietario, ("perfilId", perfil.Id.ToString())));
        RespuestaRemotoRig estado = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ObtenerEstadoControlRig));

        // Assert
        respuesta.Exitoso.Should().BeTrue();
        using JsonDocument documento = JsonDocument.Parse(estado.Datos!["json"]);
        documento.RootElement.GetProperty("conectado").GetBoolean().Should().BeTrue();
        documento.RootElement.GetProperty("perfilActivoId").GetGuid().Should().Be(perfil.Id);
    }

    [Fact]
    public async Task EliminarPerfil_SinConfirmacion_Devuelve409YNoBorra()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));

        // Act
        RespuestaRemotoRig sinConfirmar = await _comandos.EjecutarAsync(Comando(TipoComandoRig.EliminarPerfil, Propietario, ("perfilId", perfil.Id.ToString())));
        RespuestaRemotoRig confirmado = await _comandos.EjecutarAsync(Comando(TipoComandoRig.EliminarPerfil, Propietario, ("perfilId", perfil.Id.ToString()), ("confirmado", "true")));

        // Assert
        sinConfirmar.CodigoHttp.Should().Be(409);
        confirmado.Exitoso.Should().BeTrue();
        (await _entorno.Repositorio.ObtenerAsync(perfil.Id)).Should().BeNull();
    }

    [Fact]
    public async Task ListarCatalogoYPuertos_DevuelvenDatos()
    {
        // Act
        RespuestaRemotoRig catalogo = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ListarCatalogo));
        RespuestaRemotoRig puertos = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ListarPuertos));

        // Assert
        using JsonDocument c = JsonDocument.Parse(catalogo.Datos!["json"]);
        c.RootElement.GetProperty("total").GetInt32().Should().BeGreaterThan(0);
        using JsonDocument p = JsonDocument.Parse(puertos.Datos!["json"]);
        p.RootElement.GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task EjecutarAsync_IdentificadorDePerfilInvalido_Devuelve400()
    {
        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.ActivarPerfil, Propietario, ("perfilId", "no-es-un-guid")));

        // Assert
        respuesta.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task EjecutarAsync_SinRadioConectado_LasOrdenesDeOperacionDevuelven503()
    {
        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarFrecuencia, Propietario, ("valor", "14074000")));

        // Assert
        respuesta.CodigoHttp.Should().Be(503);
    }

    // ---------------------------------------------------------------- valores numericos y mensajes (revision de seguridad)

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("-5")]
    [InlineData("5001")]
    [InlineData("1e308")]
    public async Task CambiarPotencia_ValorNoFinitoNegativoOAbsurdo_Devuelve400AntesDeTocarElRadio(string valor)
    {
        // Arrange
        await PerfilAprobadoActivoAsync();

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPotencia, Propietario, ("valor", valor)));

        // Assert
        respuesta.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task CambiarPotencia_ValorValido_NoSeRechaza()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPotencia, Propietario, ("valor", "50")));

        // Assert
        respuesta.CodigoHttp.Should().NotBe(400);
    }

    [Fact]
    public async Task EjecutarAsync_ValorNoNumerico_NoReflejaElTextoRecibidoEnLaRespuestaNiEnLaAuditoria()
    {
        // Arrange
        const string malicioso = "<img src=x onerror=alert(1)>";
        await PerfilAprobadoActivoAsync();

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarFrecuencia, Propietario, ("valor", malicioso)));

        // Assert
        respuesta.CodigoHttp.Should().Be(400);
        respuesta.MensajeError.Should().NotContain("onerror");
        _auditoria.Ultimas(10).Should().OnlyContain(e => !e.Detalle.Contains("onerror"));
    }

    // ---------------------------------------------------------------- auditoria sin credenciales

    [Fact]
    public async Task Auditoria_NoContieneClavesNiCredencialesNiDatosDelPayload()
    {
        // Arrange
        PerfilRadio perfil = EntornoConexionRig.PerfilHamlib("Perfil publico");

        // Act
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, Propietario,
            ("perfil", Serializar(perfil)), ("clave", "SECRETO-CLAVE-123"), ("password", "SECRETO-PASS-456"), ("token", "SECRETO-TOKEN-789")));
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.GuardarPerfil, "intruso\nFALSA LINEA DE LOG", ("clave", "SECRETO-CLAVE-123")));

        // Assert
        string todo = string.Join("\n", _auditoria.Ultimas(50).Select(e => $"{e.UsuarioId}|{e.Accion}|{e.Resultado}|{e.Detalle}"));
        todo.Should().NotContain("SECRETO");
        todo.Should().NotContain("\n\n");
        _auditoria.Ultimas(50).Should().OnlyContain(e => !e.UsuarioId.Contains('\n') && !e.Detalle.Contains('\n'));
        _auditoria.Ultimas(50).Should().Contain(e => e.Detalle == "perfil Perfil publico");
    }

    // ---------------------------------------------------------------- PTT

    [Fact]
    public async Task CambiarPtt_DosClientesDelMismoUsuario_SoloElPrimeroLoObtiene()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();

        // Act
        RespuestaRemotoRig primero = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "web:conexion-1")));
        RespuestaRemotoRig segundo = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "movil:conexion-2")));

        // Assert
        primero.Exitoso.Should().BeTrue();
        segundo.Exitoso.Should().BeFalse();
        segundo.CodigoHttp.Should().Be(409);
        segundo.MensajeError.Should().NotBeNullOrWhiteSpace();
        _coordinador.Titular.Should().Be("web:conexion-1");
    }

    [Fact]
    public async Task CambiarPtt_ElClienteSeDesconecta_ElOtroPuedePedirlo()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "web:uno")));

        // Act
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.ClienteDesconectado, Propietario, ("clienteId", "web:uno")));
        RespuestaRemotoRig otro = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "movil:dos")));

        // Assert
        otro.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarPtt_ClienteIdSuplantandoUnPrefijoLocal_SeIgnora()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();

        // Act
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "local:suplantado")));

        // Assert
        _coordinador.Titular.Should().Be("web:" + Propietario, "un remoto nunca puede presentarse como cliente local");
    }

    [Fact]
    public async Task CambiarPtt_RemotoSinLatidos_SeLiberaAlPasarMasDe2Segundos()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "movil:perdido")));

        // Act
        _reloj.Avanzar(TimeSpan.FromMilliseconds(2200));
        await _coordinador.VigilarAsync();

        // Assert
        _coordinador.Titular.Should().BeNull();
    }

    [Fact]
    public async Task AlPerderElTunelAsync_LiberaElPttDelClienteRemoto()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "web:uno")));

        // Act
        await _comandos.AlPerderElTunelAsync();

        // Assert
        _coordinador.Titular.Should().BeNull();
    }

    [Fact]
    public async Task CambiarPtt_DesactivarDeOtroCliente_SoloFuncionaForzado()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();
        await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "true"), ("clienteId", "web:uno")));

        // Act
        RespuestaRemotoRig ajeno = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "false"), ("clienteId", "movil:dos")));
        RespuestaRemotoRig forzado = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("valor", "false"), ("clienteId", "web:limite-de-tiempo"), ("forzar", "true")));

        // Assert
        ajeno.CodigoHttp.Should().Be(409);
        forzado.Exitoso.Should().BeTrue();
        _coordinador.Titular.Should().BeNull();
    }

    [Fact]
    public async Task CambiarPtt_ConLaClaveAntiguaActivar_TambienFunciona()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();

        // Act
        RespuestaRemotoRig respuesta = await _comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarPtt, Propietario, ("Activar", "true")));

        // Assert
        respuesta.Exitoso.Should().BeTrue();
    }

    // ---------------------------------------------------------------- PTT interno por el coordinador

    [Fact]
    public async Task ElPttDeServiciosInternos_TambienPasaPorElCoordinadorYElLimiteDe180s()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();

        // Act
        await _entorno.Servicio.ControlRig!.CambiarPttAsync(true);
        RespuestaPtt remoto = await _coordinador.ActivarAsync("web:a", true);
        _reloj.Avanzar(TimeSpan.FromSeconds(181));
        await _coordinador.VigilarAsync();

        // Assert
        remoto.Resultado.Should().Be(ResultadoPtt.OcupadoPorOtro);
        _coordinador.Titular.Should().BeNull("el limite de 180 s vale para todo PTT, venga de donde venga");
    }

    [Fact]
    public async Task ActivarOtroPerfil_ConElRadioTransmitiendo_LiberaElPttYElCoordinadorQuedaLibre()
    {
        // Arrange
        await PerfilAprobadoActivoAsync();
        PerfilRadio segundo = await _entorno.GuardarAsync(EntornoConexionRig.PerfilNativo("Respaldo"));
        await _coordinador.ActivarAsync("web:uno");

        // Act
        ResultadoActivacionRig resultado = await _entorno.Servicio.ActivarPerfilAsync(segundo.Id, confirmado: true);

        // Assert
        resultado.Exito.Should().BeTrue();
        _coordinador.Titular.Should().BeNull();
        _entorno.Fabrica.Creados.First().Control.Llamadas.Should().Contain("PTT 0");
    }
}
