using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Registro de red, ICS-309 derivado, logbook opcional, retencion y purga, PIN de dispositivos y canales conectados (Winlink y APRS).</summary>
[Trait("Category", "Integration")]
public sealed class RedRetencionYPinTests : IDisposable
{
    private readonly EntornoEmergencias _e = new();

    public void Dispose() => _e.Dispose();

    private Task<SesionRed> AbrirAsync(string nombre = "Red de pruebas") => _e.Red.AbrirAsync(new DatosSesionRed(nombre, "145.500 MHz", "FM", "ea4abc", null));

    [Fact]
    public async Task AbrirSesion_RegistraLaHoraDeInicioYUsaElNombreComoIncidente()
    {
        // Act
        SesionRed s = await AbrirAsync();

        // Assert
        s.Inicio.Should().Be(_e.Reloj.GetUtcNow());
        s.Incidente.Should().Be("Red de pruebas");
        s.EstacionControl.Should().Be("EA4ABC");
        s.Fin.Should().BeNull();
    }

    [Fact]
    public async Task AbrirSesion_ConOtraYaAbierta_EsUnConflicto()
    {
        // Arrange
        await AbrirAsync();

        // Act
        Func<Task> otra = () => AbrirAsync("Otra");

        // Assert
        (await otra.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("sesion_abierta");
    }

    [Fact]
    public async Task SesionDeEjercicioYSesionReal_SonIndependientes()
    {
        // Arrange
        await AbrirAsync("Real");
        ConfiguracionEmergencias config = _e.Configuracion.Copiar();
        config.ModoEjercicioActivo = true;
        _e.Configuracion.Guardar(config);

        // Act
        SesionRed ejercicio = await AbrirAsync("Simulacro");

        // Assert
        ejercicio.Ejercicio.Should().BeTrue();
        (await _e.Red.ObtenerAbiertaAsync(false))!.Nombre.Should().Be("Real");
        (await _e.Red.ObtenerAbiertaAsync(true))!.Nombre.Should().Be("Simulacro");
    }

    [Fact]
    public async Task CheckIn_SeRegistraConSuHora_YElMismoIndicativoActualizaConservandoElHistorial()
    {
        // Arrange
        SesionRed s = await AbrirAsync();

        // Act
        ResultadoCheckIn primero = await _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("ea4def", "Ana", "Refugio", EstadoCheckInRed.Ok, false, null));
        _e.Reloj.Avanzar(TimeSpan.FromMinutes(20));
        ResultadoCheckIn segundo = await _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4DEF", "Ana", "Hospital", EstadoCheckInRed.Prioridad, true, "trafico urgente"));
        IReadOnlyList<CheckInRed> lista = await _e.Red.ListarCheckInsAsync(s.Id);

        // Assert
        primero.EsNuevo.Should().BeTrue();
        segundo.EsNuevo.Should().BeFalse();
        lista.Should().ContainSingle();
        lista[0].Lugar.Should().Be("Hospital");
        lista[0].Estado.Should().Be(EstadoCheckInRed.Prioridad);
        lista[0].HistorialHoras.Should().HaveCount(2);
        lista[0].HistorialHoras[0].Should().Be(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task CheckIn_ConIndicativoInvalidoOSesionCerrada_SeRechaza()
    {
        // Arrange
        SesionRed s = await AbrirAsync();

        // Act
        Func<Task> invalido = () => _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("??", null, null, EstadoCheckInRed.Ok, false, null));
        ErrorEmergenciasException errorInvalido = (await invalido.Should().ThrowAsync<ErrorEmergenciasException>()).Which;
        await _e.Red.CerrarAsync(s.Id);
        Func<Task> cerrada = () => _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4DEF", null, null, EstadoCheckInRed.Ok, false, null));
        ErrorEmergenciasException errorCerrada = (await cerrada.Should().ThrowAsync<ErrorEmergenciasException>()).Which;

        // Assert
        errorInvalido.Codigo.Should().Be("indicativo_invalido");
        errorCerrada.Codigo.Should().Be("sesion_cerrada");
    }

    [Fact]
    public async Task CerrarSesion_RegistraLaHoraDeFinYElResumenDeEstacionesYMensajes()
    {
        // Arrange
        SesionRed s = await AbrirAsync();
        await _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4DEF", null, null, EstadoCheckInRed.Ok, true, null));
        await _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4GHI", null, null, EstadoCheckInRed.Ok, false, null));
        await _e.CrearPendienteAsync();
        _e.Reloj.Avanzar(TimeSpan.FromMinutes(45));

        // Act
        ResumenSesionCerrada resumen = await _e.Red.CerrarAsync(s.Id);

        // Assert
        resumen.Sesion.Fin.Should().Be(_e.Reloj.GetUtcNow());
        resumen.Estadisticas.Estaciones.Should().Be(2);
        resumen.Estadisticas.ConTrafico.Should().Be(1);
        resumen.Estadisticas.MensajesSalientes.Should().Be(1);
        resumen.Estadisticas.Duracion.Should().Be(TimeSpan.FromMinutes(45));
    }

    [Fact]
    public async Task RegistroDeComunicaciones_ListaMensajesCheckInsYTraficoEnOrdenDeHora()
    {
        // Arrange
        SesionRed s = await AbrirAsync();
        await _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4DEF", null, null, EstadoCheckInRed.Ok, true, null));
        _e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        await _e.Red.AnotarTraficoAsync(s.Id, "Parte meteorologico");
        _e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        IReadOnlyList<LineaRegistroComunicaciones> lineas = await _e.Red.GenerarRegistroComunicacionesAsync(s.Id, "es");

        // Assert
        lineas.Select(l => l.Tipo).Should().Equal("checkin", "trafico", "mensaje");
        lineas.Select(l => l.Hora).Should().BeInAscendingOrder();
        lineas[2].Referencia.Should().Be(m.Numero);
    }

    [Fact]
    public async Task CincuentaCheckIns_SeRegistranYSeExportanEnMenosDeCincoSegundosYSeReimportanSinPerdidas()
    {
        // Arrange
        SesionRed s = await AbrirAsync();
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 50; i++)
        {
            await _e.Red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4" + (char)('A' + i % 26) + (char)('A' + i / 26), "Nombre " + i, "Lugar " + i, EstadoCheckInRed.Ok, i % 2 == 0, null));
        }

        PaqueteEmergencias paquete = new() { Sesion = s };
        paquete.CheckIns.AddRange(await _e.Red.ListarCheckInsAsync(s.Id));
        byte[] json = ExportadorEmergencias.Json(paquete);
        byte[] csv = ExportadorEmergencias.CsvRegistroRed(paquete);
        reloj.Stop();
        using EntornoEmergencias destino = new();
        ImportadorPaquete importador = new(destino.Repositorio, destino.Formularios, destino.Configuracion);

        // Act
        ResultadoImportacion resultado = await importador.ImportarAsync(json);
        IReadOnlyList<CheckInRed> importados = await destino.Red.ListarCheckInsAsync(s.Id);

        // Assert
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        resultado.CheckIns.Should().Be(50);
        importados.Should().HaveCount(50);
        importados.Select(c => c.Indicativo).Should().BeEquivalentTo(paquete.CheckIns.Select(c => c.Indicativo));
        importados.Select(c => c.Nombre).Should().BeEquivalentTo(paquete.CheckIns.Select(c => c.Nombre));
        System.Text.Encoding.UTF8.GetString(csv).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(51);
    }

    [Fact]
    public async Task Logbook_DesactivadoPorDefectoNoPropone_ActivadoProponeParaConfirmar()
    {
        // Arrange
        SesionRed s = await AbrirAsync();
        Mock<IRegistradorContactoEmergencia> registrador = new();
        registrador.Setup(r => r.RegistrarAsync(It.IsAny<PropuestaContactoLogbook>(), It.IsAny<CancellationToken>())).ReturnsAsync(string.Empty);
        ServicioRedEmergencia red = new(_e.Repositorio, _e.Configuracion, registrador.Object, _e.Reloj);

        // Act
        ResultadoCheckIn desactivado = await red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4DEF", null, null, EstadoCheckInRed.Ok, false, null));
        string sinOpcion = await red.ConfirmarContactoLogbookAsync(new PropuestaContactoLogbook("EA4DEF", "145.5", "FM", _e.Reloj.GetUtcNow()));
        ConfiguracionEmergencias config = _e.Configuracion.Copiar();
        config.CheckInsEnLogbook = true;
        _e.Configuracion.Guardar(config);
        ResultadoCheckIn activado = await red.RegistrarCheckInAsync(s.Id, new DatosCheckIn("EA4GHI", null, null, EstadoCheckInRed.Ok, false, null));
        string confirmado = await red.ConfirmarContactoLogbookAsync(activado.PropuestaLogbook!);

        // Assert
        desactivado.PropuestaLogbook.Should().BeNull();
        sinOpcion.Should().Be("opcion_desactivada");
        activado.PropuestaLogbook.Should().NotBeNull();
        activado.PropuestaLogbook!.Frecuencia.Should().Be("145.500 MHz");
        confirmado.Should().BeEmpty();
        registrador.Verify(r => r.RegistrarAsync(It.IsAny<PropuestaContactoLogbook>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Retencion_SoloAvisaTrasElPlazoYNuncaBorraSola()
    {
        // Arrange
        SesionRed s = await AbrirAsync("Riada 2026");
        await _e.CrearPendienteAsync();
        await _e.Red.CerrarAsync(s.Id);
        IReadOnlyList<AvisoRetencion> antes = await _e.Retencion.ObtenerAvisosAsync();
        _e.Reloj.Avanzar(TimeSpan.FromDays(91));

        // Act
        IReadOnlyList<AvisoRetencion> despues = await _e.Retencion.ObtenerAvisosAsync();

        // Assert
        antes.Should().BeEmpty();
        despues.Should().ContainSingle(a => a.Incidente == "Riada 2026" && a.Dias >= 90);
        (await _e.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia())).Should().ContainSingle("pasado el plazo solo se avisa");
    }

    [Fact]
    public async Task Purga_ExigeElRecuentoConfirmado_NoBorraPendientesNiSesionesAbiertasYSoloTocaElEjercicio()
    {
        // Arrange
        ConfiguracionEmergencias config = _e.Configuracion.Copiar();
        config.ModoEjercicioActivo = true;
        _e.Configuracion.Guardar(config);
        SesionRed ejercicio = await AbrirAsync("Simulacro");
        await _e.Red.RegistrarCheckInAsync(ejercicio.Id, new DatosCheckIn("EA4DEF", "Ana", "X", EstadoCheckInRed.Ok, false, null));
        MensajeEmergencia entregado = await _e.CrearPendienteAsync("entregado");
        await _e.Cola.ConfirmarEnvioRealDeEjercicioAsync(entregado.Id, "winlink");
        await _e.Cola.ProcesarAsync();
        _e.Canal.MarcarTodo(EstadoEntregaCanal.Entregado);
        await _e.Cola.ProcesarAsync();
        MensajeEmergencia pendiente = await _e.CrearPendienteAsync("pendiente");
        await _e.Red.CerrarAsync(ejercicio.Id);
        config.ModoEjercicioActivo = false;
        _e.Configuracion.Guardar(config);
        SesionRed real = await AbrirAsync("Real");
        MensajeEmergencia reales = await _e.CrearPendienteAsync("real");
        CriterioPurga soloEjercicio = new() { Ejercicio = true };

        // Act
        RecuentoPurga recuento = await _e.Retencion.ContarAsync(soloEjercicio);
        Func<Task> sinConfirmar = () => _e.Retencion.PurgarAsync(soloEjercicio, recuento.Total + 1);
        RecuentoPurga borrado = await _e.Retencion.PurgarAsync(soloEjercicio, recuento.Total);

        // Assert
        recuento.Sesiones.Should().Be(1);
        recuento.CheckIns.Should().Be(1);
        (await sinConfirmar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("recuento_distinto");
        borrado.Total.Should().Be(recuento.Total);
        (await _e.Repositorio.ObtenerMensajeAsync(pendiente.Id)).Should().NotBeNull("un mensaje pendiente nunca se purga");
        (await _e.Repositorio.ObtenerMensajeAsync(reales.Id)).Should().NotBeNull("los datos reales no se tocan al purgar el ejercicio");
        (await _e.Repositorio.ObtenerSesionAsync(real.Id)).Should().NotBeNull();
        (await _e.Repositorio.ObtenerSesionAsync(ejercicio.Id)).Should().BeNull();
        (await _e.Repositorio.ListarCheckInsAsync(ejercicio.Id)).Should().BeEmpty();
    }

    // ------------------------------------------------------------------ PIN

    private GestorPinDispositivos Gestor() => new(_e.Repositorio, _e.Configuracion, _e.Reloj, iteraciones: 2000);

    [Fact]
    public async Task Pin_TieneAlMenosSeisDigitos_SeMuestraUnaVezYSoloSeGuardaLaHuellaConSal()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();

        // Act
        (DispositivoAutorizado d, string pin) = await gestor.CrearAsync("Tablet");
        DispositivoAutorizado guardado = (await _e.Repositorio.ObtenerDispositivoAsync(d.Id))!;
        string bruto = _e.LeerBaseDeDatosEnBruto();

        // Assert
        pin.Length.Should().BeGreaterThanOrEqualTo(6);
        pin.Should().MatchRegex("^[0-9]+$");
        guardado.HuellaPin.Should().HaveCount(32).And.NotEqual(System.Text.Encoding.UTF8.GetBytes(pin));
        guardado.Sal.Should().HaveCount(16);
        bruto.Should().NotContain(pin, "el PIN no se guarda en ninguna parte");
        GestorPinDispositivos.IteracionesPorDefecto.Should().BeGreaterThanOrEqualTo(210_000);
    }

    [Fact]
    public async Task Pin_DosDispositivos_TienenSalYHuellaDistintas()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();

        // Act
        (DispositivoAutorizado a, _) = await gestor.CrearAsync("A");
        (DispositivoAutorizado b, _) = await gestor.CrearAsync("B");

        // Assert
        a.Sal.Should().NotEqual(b.Sal);
        a.HuellaPin.Should().NotEqual(b.HuellaPin);
    }

    [Fact]
    public async Task Pin_Correcto_DaAccesoYPinIncorrectoNo()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        (DispositivoAutorizado d, string pin) = await gestor.CrearAsync("Tablet");
        string malo = pin == "000000" ? "111111" : "000000";

        // Act
        ResultadoAccesoPin incorrecto = await gestor.ValidarAsync(malo, "10.0.0.5");
        ResultadoAccesoPin correcto = await gestor.ValidarAsync(pin, "10.0.0.5");

        // Assert
        incorrecto.Estado.Should().Be(EstadoAccesoPin.Invalido);
        correcto.Estado.Should().Be(EstadoAccesoPin.Correcto);
        correcto.DispositivoId.Should().Be(d.Id);
    }

    [Fact]
    public async Task Pin_MasDeDoceCaracteres_SeRechazaSinValidar()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        await gestor.CrearAsync("Tablet");

        // Act
        ResultadoAccesoPin r = await gestor.ValidarAsync(new string('1', 5000), "10.0.0.5");

        // Assert
        r.Estado.Should().Be(EstadoAccesoPin.Invalido);
    }

    [Fact]
    public async Task Pin_ConMuchosOrigenes_ElLimiteGlobalBloqueaIncluidoElPinBueno()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        (_, string pin) = await gestor.CrearAsync("Tablet");
        for (int i = 0; i < GestorPinDispositivos.IntentosGlobalesPorMinuto; i++)
        {
            await gestor.ValidarAsync("999999", "10.0.1." + i);
        }

        // Act
        ResultadoAccesoPin r = await gestor.ValidarAsync(pin, "10.0.2.1");

        // Assert
        r.Estado.Should().Be(EstadoAccesoPin.Bloqueado);
    }

    [Fact]
    public async Task Token_LigadoALaIp_NoValeDesdeOtraIp()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        (DispositivoAutorizado d, _) = await gestor.CrearAsync("Tablet");
        string token = await gestor.EmitirTokenAsync(d.Id, default, "192.168.1.50");

        // Act
        Guid? mismaIp = await gestor.ValidarTokenAsync(token, default, "192.168.1.50");
        Guid? otraIp = await gestor.ValidarTokenAsync(token, default, "192.168.1.99");

        // Assert
        (mismaIp, otraIp).Should().Be((d.Id, (Guid?)null));
    }

    [Fact]
    public async Task Pin_CincoFallosSeguidos_BloqueanElOrigenYElBloqueoCaduca()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        (_, string pin) = await gestor.CrearAsync("Tablet");

        // Act
        ResultadoAccesoPin ultimo = new(EstadoAccesoPin.Invalido, null, 0);
        for (int i = 0; i < 5; i++)
        {
            ultimo = await gestor.ValidarAsync("999999", "10.0.0.9");
        }

        ResultadoAccesoPin conPinBuenoBloqueado = await gestor.ValidarAsync(pin, "10.0.0.9");
        ResultadoAccesoPin otroOrigen = await gestor.ValidarAsync(pin, "10.0.0.10");
        _e.Reloj.Avanzar(TimeSpan.FromMinutes(6));
        ResultadoAccesoPin tras = await gestor.ValidarAsync(pin, "10.0.0.9");

        // Assert
        ultimo.Estado.Should().Be(EstadoAccesoPin.Bloqueado);
        ultimo.EsperarSegundos.Should().BeGreaterThan(0);
        conPinBuenoBloqueado.Estado.Should().Be(EstadoAccesoPin.Bloqueado, "durante el bloqueo ni el PIN bueno entra");
        otroOrigen.Estado.Should().Be(EstadoAccesoPin.Correcto);
        tras.Estado.Should().Be(EstadoAccesoPin.Correcto);
    }

    [Fact]
    public async Task Pin_CaducadoORevocado_NoValeYElTokenDejaDeValer()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        (DispositivoAutorizado caduca, string pinCaduca) = await gestor.CrearAsync("Caduca");
        (DispositivoAutorizado revoca, string pinRevoca) = await gestor.CrearAsync("Revoca");
        string tokenRevoca = await gestor.EmitirTokenAsync(revoca.Id);
        string tokenCaduca = await gestor.EmitirTokenAsync(caduca.Id);
        (await gestor.ValidarTokenAsync(tokenRevoca)).Should().Be(revoca.Id);

        // Act
        bool revocado = await gestor.RevocarAsync(revoca.Id);
        ResultadoAccesoPin conRevocado = await gestor.ValidarAsync(pinRevoca, "10.0.0.1");
        Guid? tokenTrasRevocar = await gestor.ValidarTokenAsync(tokenRevoca);
        _e.Reloj.Avanzar(TimeSpan.FromHours(13));
        ResultadoAccesoPin conCaducado = await gestor.ValidarAsync(pinCaduca, "10.0.0.2");
        Guid? tokenCaducado = await gestor.ValidarTokenAsync(tokenCaduca);

        // Assert
        revocado.Should().BeTrue();
        conRevocado.Estado.Should().NotBe(EstadoAccesoPin.Correcto);
        tokenTrasRevocar.Should().BeNull();
        conCaducado.Estado.Should().NotBe(EstadoAccesoPin.Correcto);
        tokenCaducado.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("token-inventado")]
    public async Task Token_Invalido_NoDaAcceso(string? token)
    {
        // Act
        Guid? dispositivo = await Gestor().ValidarTokenAsync(token);

        // Assert
        dispositivo.Should().BeNull();
    }

    [Fact]
    public async Task Pin_LimiteDeDispositivosActivos()
    {
        // Arrange
        GestorPinDispositivos gestor = Gestor();
        for (int i = 0; i < GestorPinDispositivos.MaximoDispositivos; i++)
        {
            await gestor.CrearAsync("D" + i);
        }

        // Act
        Func<Task> uno = () => gestor.CrearAsync("Uno mas");

        // Assert
        (await uno.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("demasiados_dispositivos");
    }

    // ------------------------------------------------------------------ canales conectados

    [Fact]
    public async Task CanalWinlink_SinModuloOSinDestinos_NoEstaDisponibleYExplicaPorQue()
    {
        // Arrange
        CanalWinlink sinModulo = new(() => null, _e.Configuracion);
        Mock<IEncoladorCorreo> encolador = new();
        CanalWinlink sinDestinos = new(() => encolador.Object, _e.Configuracion);
        _e.Configuracion.Actual.DestinosWinlink.Clear();

        // Act
        DisponibilidadCanal a = await sinModulo.ConsultarDisponibilidadAsync();
        DisponibilidadCanal b = await sinDestinos.ConsultarDisponibilidadAsync();

        // Assert
        a.Should().Be(new DisponibilidadCanal(false, "winlink_no_disponible", "revisar_modulo_winlink"));
        b.Should().Be(new DisponibilidadCanal(false, "sin_destinos", "configurar_destinos_winlink"));
    }

    [Fact]
    public async Task CanalWinlink_EncolaEnElBuzonYTraduceLosEstados()
    {
        // Arrange
        Mock<IEncoladorCorreo> encolador = new();
        Guid local = Guid.NewGuid();
        List<string> destinosRecibidos = [];
        string asuntoRecibido = string.Empty;
        string cuerpoRecibido = string.Empty;
        encolador.Setup(x => x.EncolarAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>(), "emergencias", It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<string>, string, string, string, CancellationToken>((d, a, c, _, _) =>
            {
                destinosRecibidos.AddRange(d);
                asuntoRecibido = a;
                cuerpoRecibido = c;
            })
            .ReturnsAsync(local);
        _e.Configuracion.Actual.DestinosWinlink.Add("EA4XYZ");
        CanalWinlink canal = new(() => encolador.Object, _e.Configuracion);
        MensajeEmergencia m = await _e.CrearPendienteAsync();
        FormularioGuardado f = (await _e.Formularios.ObtenerAsync("ICS-213"))!;

        // Act
        ResultadoEnvioCanal r = await canal.EnviarAsync(new SolicitudEnvioCanal(m, f.Definicion, ServicioFormularios.Formatear(f.Definicion, m, "es"), "es"));
        EstadoEntregaCanal enCola = await Estado(encolador, local, EstadoMensajeCorreo.EnCola, canal, r.Referencia!);
        EstadoEntregaCanal enviado = await Estado(encolador, local, EstadoMensajeCorreo.Enviado, canal, r.Referencia!);
        EstadoEntregaCanal error = await Estado(encolador, local, EstadoMensajeCorreo.Error, canal, r.Referencia!);
        encolador.Setup(x => x.ConsultarAsync(local, It.IsAny<CancellationToken>())).ReturnsAsync(new EstadoEncolado(EstadoMensajeCorreo.Error, null, false));
        EstadoEntregaCanal inexistente = await canal.ConfirmarAsync(r.Referencia!);

        // Assert
        r.Resultado.Should().Be(ResultadoEnvio.Aceptado);
        destinosRecibidos.Should().Equal("EA4XYZ");
        asuntoRecibido.Should().Contain("[EMG] ICS-213 #").And.NotContain("EJERCICIO");
        cuerpoRecibido.Should().Contain(SobreIntercambioEmergencias.Marca);
        SobreIntercambioEmergencias.TryLeer(cuerpoRecibido, out MensajeEmergencia? reconstruido).Should().BeTrue();
        reconstruido!.Id.Should().Be(m.Id);
        enCola.Should().Be(EstadoEntregaCanal.EnCurso);
        enviado.Should().Be(EstadoEntregaCanal.Entregado);
        error.Should().Be(EstadoEntregaCanal.Fallido);
        inexistente.Should().Be(EstadoEntregaCanal.Desconocido);
    }

    private static async Task<EstadoEntregaCanal> Estado(Mock<IEncoladorCorreo> encolador, Guid local, EstadoMensajeCorreo estado, CanalWinlink canal, string referencia)
    {
        encolador.Setup(x => x.ConsultarAsync(local, It.IsAny<CancellationToken>())).ReturnsAsync(new EstadoEncolado(estado, null, true));
        return await canal.ConfirmarAsync(referencia);
    }

    [Fact]
    public async Task RecepcionDesdeCorreo_GuardaLosMensajesDeEmergenciaDelBuzonSinDuplicar()
    {
        // Arrange
        MensajeEmergencia original = new() { Incidente = "Riada", Numero = "3", FormularioCodigo = "ICS-213", Campos = EntornoEmergencias.CamposIcs213("recibido por correo") };
        Mock<IRepositorioCorreo> correo = new();
        Guid idCorreo = Guid.NewGuid();
        correo.Setup(c => c.ListarAsync(CarpetaCorreo.Entrada, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ResumenMensajeCorreo(idCorreo, "MID1", CarpetaCorreo.Entrada, EstadoMensajeCorreo.Recibido, "EA4ABC", "EA4XYZ", "Asunto", false, 100, DateTimeOffset.UtcNow, null, false)]);
        correo.Setup(c => c.ObtenerAsync(idCorreo, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MensajeCorreo { Id = idCorreo, Cuerpo = SobreIntercambioEmergencias.Componer(original, "texto") });
        RecepcionDesdeCorreo recepcion = new(() => correo.Object, _e.Mensajes);
        RecepcionDesdeCorreo otraInstancia = new(() => correo.Object, _e.Mensajes);

        // Act
        int primera = await recepcion.ProcesarEntradaAsync();
        int segunda = await recepcion.ProcesarEntradaAsync();
        int tercera = await otraInstancia.ProcesarEntradaAsync();

        // Assert
        primera.Should().Be(1);
        segunda.Should().Be(0);
        tercera.Should().Be(0, "el identificador unico evita el duplicado aunque se vuelva a leer");
        (await _e.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia { Direccion = DireccionMensaje.Entrante })).Should().ContainSingle();
    }

    [Fact]
    public async Task CanalAprs_SinPuenteOSinDestino_NoEstaDisponible_YConPuenteUsaLaDisponibilidadDePacket()
    {
        // Arrange
        Mock<IPuenteAprsEmergencias> puente = new();
        puente.Setup(p => p.Disponibilidad()).Returns(new DisponibilidadCanal(false, "transmision_desactivada", "activar_transmision_packet"));
        CanalAprs sinPuente = new(() => null, _e.Configuracion);
        CanalAprs canal = new(() => puente.Object, _e.Configuracion);

        // Act
        DisponibilidadCanal a = await sinPuente.ConsultarDisponibilidadAsync();
        DisponibilidadCanal sinDestino = await canal.ConsultarDisponibilidadAsync();
        _e.Configuracion.Actual.DestinoAprs = "EA4XYZ-7";
        DisponibilidadCanal conDestino = await canal.ConsultarDisponibilidadAsync();

        // Assert
        a.Causa.Should().Be("packet_no_disponible");
        sinDestino.Causa.Should().Be("sin_destino_aprs");
        conDestino.Causa.Should().Be("transmision_desactivada");
    }

    [Fact]
    public async Task CanalAprs_EnviaElResumenPorElPuenteYLaEntregaLaConfirmaElAcuse()
    {
        // Arrange
        Mock<IPuenteAprsEmergencias> puente = new();
        string textoEnviado = string.Empty;
        puente.Setup(p => p.EnviarAsync("EA4XYZ-7", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((_, t, _) => textoEnviado = t)
            .ReturnsAsync(("abc", null));
        puente.SetupSequence(p => p.Estado("abc")).Returns(EstadoEntregaCanal.EnCurso).Returns(EstadoEntregaCanal.Entregado);
        _e.Configuracion.Actual.DestinoAprs = "EA4XYZ-7";
        CanalAprs canal = new(() => puente.Object, _e.Configuracion);
        MensajeEmergencia m = await _e.CrearPendienteAsync();

        // Act
        ResultadoEnvioCanal r = await canal.EnviarAsync(new SolicitudEnvioCanal(m, null, string.Empty, "es"));
        EstadoEntregaCanal sinAcuse = await canal.ConfirmarAsync("abc");
        EstadoEntregaCanal conAcuse = await canal.ConfirmarAsync("abc");

        // Assert
        r.Resultado.Should().Be(ResultadoEnvio.Aceptado);
        textoEnviado.Length.Should().BeLessThanOrEqualTo(CanalAprs.MaximoCaracteres);
        textoEnviado.Should().StartWith("EMG #1 ICS-213");
        sinAcuse.Should().Be(EstadoEntregaCanal.EnCurso);
        conAcuse.Should().Be(EstadoEntregaCanal.Entregado);
    }

    // ------------------------------------------------------------------ modo emergencia y copia de seguridad

    [Fact]
    public async Task ModoEmergencia_ExigeElAvisoAceptado_SuspendeYRestauraLasTareasSecundarias()
    {
        // Arrange
        Mock<IControlTareasSecundarias> tareas = new();
        tareas.Setup(t => t.SuspenderAsync(It.IsAny<CancellationToken>())).ReturnsAsync(["ClienteDxClusterTelnet"]);
        tareas.Setup(t => t.RestaurarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(["ClienteDxClusterTelnet"]);
        ServicioModoEmergencia modo = new(_e.Configuracion, tareas.Object);

        // Act
        Func<Task> sinAviso = () => modo.ActivarEmergenciaAsync();
        ErrorEmergenciasException errorSinAviso = (await sinAviso.Should().ThrowAsync<ErrorEmergenciasException>()).Which;
        await modo.AceptarAvisoAsync();
        EstadoModos activo = await modo.ActivarEmergenciaAsync();
        EstadoModos desactivado = await modo.DesactivarEmergenciaAsync();

        // Assert
        errorSinAviso.Codigo.Should().Be("aviso_no_aceptado");
        activo.Emergencia.Should().BeTrue();
        activo.TareasSuspendidas.Should().Equal("ClienteDxClusterTelnet");
        desactivado.Emergencia.Should().BeFalse();
        desactivado.TareasSuspendidas.Should().BeEmpty();
        tareas.Verify(t => t.RestaurarAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ModoEmergencia_SiLaSuspensionFalla_ElModoSigueActivo()
    {
        // Arrange
        Mock<IControlTareasSecundarias> tareas = new();
        tareas.Setup(t => t.SuspenderAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        ServicioModoEmergencia modo = new(_e.Configuracion, tareas.Object);
        await modo.AceptarAvisoAsync();

        // Act
        EstadoModos estado = await modo.ActivarEmergenciaAsync();

        // Assert
        estado.Emergencia.Should().BeTrue();
    }

    [Fact]
    public async Task FuenteBackup_CopiaLaBaseDeDatosYAvisaDeLaClaveSoloSiHayCifrado()
    {
        // Arrange
        await _e.CrearPendienteAsync("para la copia");
        FuenteBackupEmergencias fuente = new(() => _e.Fabrica, () => _e.Configuracion.Actual);
        string destino = Path.Combine(_e.Carpeta, "copia");

        // Act
        bool habilitada = fuente.Habilitada();
        (int ficheros, IReadOnlyList<string> avisos) = await fuente.CopiarAsync(destino, CancellationToken.None);
        _e.Configuracion.Actual.CifrarContenido = false;
        (_, IReadOnlyList<string> avisosSinCifrado) = await fuente.CopiarAsync(Path.Combine(_e.Carpeta, "copia2"), CancellationToken.None);

        // Assert
        habilitada.Should().BeTrue();
        ficheros.Should().Be(1);
        File.Exists(Path.Combine(destino, "emergencias.db")).Should().BeTrue();
        avisos.Should().Contain("clave_cifrado_aparte");
        avisosSinCifrado.Should().BeEmpty();
        fuente.Nombre.Should().Be("emergencias");
    }

    [Fact]
    public void FuenteBackup_DesactivadaOSinContexto_NoEntraEnLaCopia()
    {
        // Arrange
        _e.Configuracion.Actual.IncluirEnBackup = false;
        FuenteBackupEmergencias desactivada = new(() => _e.Fabrica, () => _e.Configuracion.Actual);
        FuenteBackupEmergencias sinContexto = new(() => null, () => new ConfiguracionEmergencias());

        // Assert
        desactivada.Habilitada().Should().BeFalse();
        sinContexto.Habilitada().Should().BeFalse();
    }
}
