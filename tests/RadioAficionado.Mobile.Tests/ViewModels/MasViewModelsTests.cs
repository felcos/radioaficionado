using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.Tests.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>Pruebas de los ViewModels de la pestana "Mas": estacion compartida, emergencias, servicios en linea y consulta rapida.</summary>
public sealed class MasViewModelsTests
{
    private static EstadoEstacionDto Turno(string? titular = null, params string[] cola)
        => new(titular, cola, false, null, false, true, false, Array.Empty<string>());

    private static EstacionMiembroDto Operador(bool puede = true)
        => new("p1", "EA4P", "Operador", "Activo", puede ? new[] { "VerEstado", "Transmitir" } : new[] { "VerEstado" }, true, true);

    // ------------------------------------------------------------------ Estacion compartida

    private sealed class EntornoEstacion
    {
        public Mock<IServicioEstacionMovil> Servicio { get; } = new();

        public SesionFalsa Sesion { get; } = new();

        public RelayFalso Relay { get; } = new();

        public TextosMovil Textos { get; } = new();

        public PanelEstacionMobileViewModel Panel { get; }

        public EntornoEstacion(IEnumerable<EstacionMiembroDto>? estaciones = null, EstadoEstacionDto? turno = null, IEscanerQr? escaner = null)
        {
            Servicio.Setup(s => s.ListarMisAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ResultadoApi<IReadOnlyList<EstacionMiembroDto>>(EstadoApi.Ok, (estaciones ?? Array.Empty<EstacionMiembroDto>()).ToList()));
            Servicio.Setup(s => s.ObtenerEstadoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ResultadoApi<EstadoEstacionDto>(EstadoApi.Ok, turno ?? Turno()));
            Panel = new PanelEstacionMobileViewModel(Servicio.Object, Sesion, Relay, Textos, new HiloUiInmediato(), escaner);
        }
    }

    [Fact]
    public async Task Estacion_SinEstaciones_MuestraEstadoVacio()
    {
        // Arrange
        EntornoEstacion e = new();

        // Act
        await e.Panel.ActualizarAsync();

        // Assert
        e.Panel.Vacio.Should().BeTrue();
        e.Panel.Estaciones.Should().BeEmpty();
        e.Panel.ErrorTexto.Should().BeEmpty();
        e.Panel.Cargando.Should().BeFalse();
    }

    [Fact]
    public async Task Estacion_Actualizar_ListaYSeleccionaLaPrimeraYCargaElTurno()
    {
        // Arrange
        EntornoEstacion e = new(new[] { Operador() }, Turno("u2", "u1"));

        // Act
        await e.Panel.ActualizarAsync();

        // Assert
        e.Panel.Vacio.Should().BeFalse();
        e.Panel.Seleccionada!.PropietarioId.Should().Be("p1");
        e.Panel.TurnoTexto.Should().Contain("u2");
        e.Panel.PosicionTexto.Should().Contain("1");
        e.Panel.PuedePedirTurno.Should().BeFalse("ya esta en la cola");
        e.Panel.PuedeLiberarTurno.Should().BeTrue();
    }

    [Fact]
    public async Task Estacion_ErrorDelServidor_MuestraElMensajeTraducido()
    {
        // Arrange
        EntornoEstacion e = new();
        e.Servicio.Setup(s => s.ListarMisAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoApi<IReadOnlyList<EstacionMiembroDto>>(EstadoApi.NoDisponible));

        // Act
        await e.Panel.ActualizarAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["api.error.noDisponible"]);
        e.Panel.Vacio.Should().BeTrue();
    }

    [Fact]
    public async Task Estacion_UnirseConCodigoInvalido_NoLlamaAlServidor()
    {
        // Arrange
        EntornoEstacion e = new();
        e.Panel.CodigoInvitacion = "corto";
        e.Panel.AceptaAvisoLegal = true;
        e.Panel.AceptaReglas = true;

        // Act
        await e.Panel.UnirseAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.codigo"]);
        e.Servicio.Verify(s => s.UnirseAsync(It.IsAny<SolicitudUnirseEstacionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Estacion_UnirseSinAceptarAvisoYReglas_Rechaza()
    {
        // Arrange
        EntornoEstacion e = new();
        e.Panel.CodigoInvitacion = "ABCD1234";

        // Act
        await e.Panel.UnirseAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.aceptar"]);
        e.Servicio.Verify(s => s.UnirseAsync(It.IsAny<SolicitudUnirseEstacionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Estacion_UnirseConEnlaceDeOtroServidor_NoSeUsa()
    {
        // Arrange
        EntornoEstacion e = new();
        e.Panel.CodigoInvitacion = "https://otro.test/es/EstacionCompartida/Unirse?codigo=ABCD1234";
        e.Panel.AceptaAvisoLegal = true;
        e.Panel.AceptaReglas = true;

        // Act
        await e.Panel.UnirseAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.servidorDistinto"]);
        e.Servicio.Verify(s => s.UnirseAsync(It.IsAny<SolicitudUnirseEstacionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Estacion_UnirseConEnlaceDelMismoServidor_EnviaSoloElCodigoYRefresca()
    {
        // Arrange
        EntornoEstacion e = new(new[] { Operador() });
        SolicitudUnirseEstacionDto? enviada = null;
        e.Servicio.Setup(s => s.UnirseAsync(It.IsAny<SolicitudUnirseEstacionDto>(), It.IsAny<CancellationToken>()))
            .Callback<SolicitudUnirseEstacionDto, CancellationToken>((s, _) => enviada = s)
            .ReturnsAsync(new ResultadoApi<ResultadoUnirseEstacionDto>(EstadoApi.Ok, new ResultadoUnirseEstacionDto("p1", "Operador", "Activo")));
        e.Panel.CodigoInvitacion = "https://ham.ejemplo.test/es/EstacionCompartida/Unirse?codigo=ABCD1234";
        e.Panel.AceptaAvisoLegal = true;
        e.Panel.AceptaReglas = true;

        // Act
        await e.Panel.UnirseAsync();

        // Assert
        enviada!.Codigo.Should().Be("ABCD1234");
        enviada.AceptaAvisoLegal.Should().BeTrue();
        e.Panel.Mensaje.Should().Be(e.Textos["estacion.unido"]);
        e.Panel.CodigoInvitacion.Should().BeEmpty();
        e.Panel.Estaciones.Should().HaveCount(1);
    }

    [Fact]
    public async Task Estacion_UnirseEnModoEstricto_AvisaDeQueElPropietarioDebeAprobar()
    {
        // Arrange
        EntornoEstacion e = new();
        e.Servicio.Setup(s => s.UnirseAsync(It.IsAny<SolicitudUnirseEstacionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoApi<ResultadoUnirseEstacionDto>(EstadoApi.Ok, new ResultadoUnirseEstacionDto("p1", "Invitado", "Pendiente")));
        e.Panel.CodigoInvitacion = "ABCD1234";
        e.Panel.AceptaAvisoLegal = true;
        e.Panel.AceptaReglas = true;

        // Act
        await e.Panel.UnirseAsync();

        // Assert
        e.Panel.Mensaje.Should().Be(e.Textos["estacion.unido.pendiente"]);
    }

    [Fact]
    public async Task Estacion_InvitacionCaducada_ExplicaQueHayQuePedirOtra()
    {
        // Arrange
        EntornoEstacion e = new();
        e.Servicio.Setup(s => s.UnirseAsync(It.IsAny<SolicitudUnirseEstacionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoApi<ResultadoUnirseEstacionDto>(EstadoApi.Caducada));
        e.Panel.CodigoInvitacion = "ABCD1234";
        e.Panel.AceptaAvisoLegal = true;
        e.Panel.AceptaReglas = true;

        // Act
        await e.Panel.UnirseAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.invitacionCaducada"]);
    }

    [Fact]
    public async Task Estacion_PedirTurno_ConPermiso_ActualizaElTurno()
    {
        // Arrange
        EntornoEstacion e = new(new[] { Operador() }, Turno());
        e.Servicio.Setup(s => s.PedirTurnoAsync("p1", It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoApi<EstadoEstacionDto>(EstadoApi.Ok, Turno("u1")));
        await e.Panel.ActualizarAsync();
        e.Panel.PuedePedirTurno.Should().BeTrue();

        // Act
        await e.Panel.PedirTurnoAsync();

        // Assert
        e.Panel.PosicionTexto.Should().Be(e.Textos["estacion.posicion.tienes"]);
        e.Panel.Mensaje.Should().Be(e.Textos["estacion.turno.pedido"]);
        e.Panel.PuedePedirTurno.Should().BeFalse();
        e.Panel.PuedeLiberarTurno.Should().BeTrue();
    }

    [Fact]
    public async Task Estacion_RolDeSoloLectura_NoPuedePedirTurnoYLoExplica()
    {
        // Arrange
        EntornoEstacion e = new(new[] { Operador(puede: false) });
        await e.Panel.ActualizarAsync();

        // Act
        await e.Panel.PedirTurnoAsync();

        // Assert
        e.Panel.PuedePedirTurno.Should().BeFalse();
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.sinPermisoTransmitir"]);
        e.Panel.PttAyuda.Should().Be(e.Textos["estacion.ptt.soloLectura"]);
        e.Servicio.Verify(s => s.PedirTurnoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Estacion_CorteActivo_ImpidePedirTurno()
    {
        // Arrange
        EstadoEstacionDto corte = new(null, Array.Empty<string>(), false, null, true, true, false, Array.Empty<string>());
        EntornoEstacion e = new(new[] { Operador() }, corte);

        // Act
        await e.Panel.ActualizarAsync();

        // Assert
        e.Panel.PuedePedirTurno.Should().BeFalse();
        e.Panel.TurnoTexto.Should().Contain(e.Textos["estacion.turno.corte"]);
    }

    [Fact]
    public async Task Estacion_LiberarTurno_ActualizaElEstado()
    {
        // Arrange
        EntornoEstacion e = new(new[] { Operador() }, Turno("u1"));
        e.Servicio.Setup(s => s.LiberarTurnoAsync("p1", It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoApi<EstadoEstacionDto>(EstadoApi.Ok, Turno()));
        await e.Panel.ActualizarAsync();

        // Act
        await e.Panel.LiberarTurnoAsync();

        // Assert
        e.Panel.PosicionTexto.Should().BeEmpty();
        e.Panel.TurnoTexto.Should().Be(e.Textos["estacion.turno.libre"]);
        e.Panel.Mensaje.Should().Be(e.Textos["estacion.turno.liberado"]);
    }

    [Fact]
    public async Task Estacion_Escanear_SinCamara_Avisa()
    {
        // Arrange
        EntornoEstacion e = new();

        // Act
        await e.Panel.EscanearAsync();

        // Assert
        e.Panel.EscanerDisponible.Should().BeFalse();
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.sinCamara"]);
    }

    [Fact]
    public async Task Estacion_Escanear_ConCamara_RellenaElCodigo()
    {
        // Arrange
        Mock<IEscanerQr> escaner = new();
        escaner.SetupGet(x => x.Disponible).Returns(true);
        escaner.Setup(x => x.EscanearAsync(It.IsAny<CancellationToken>())).ReturnsAsync("https://ham.ejemplo.test/x?codigo=ABCD1234");
        EntornoEstacion e = new(escaner: escaner.Object);

        // Act
        await e.Panel.EscanearAsync();

        // Assert
        e.Panel.CodigoInvitacion.Should().Contain("ABCD1234");
    }

    [Fact]
    public void Estacion_RadioEnVivo_MuestraElUltimoEstadoYSeActualiza()
    {
        // Arrange
        EntornoEstacion e = new();
        e.Panel.VivoVacio.Should().BeFalse("el relay de prueba ya tiene un estado");

        // Act
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(7_074_000, transmitiendo: true));

        // Assert
        e.Panel.VivoTexto.Should().Contain("7074000").And.Contain(e.Textos["estacion.vivo.tx"]);
    }

    [Fact]
    public void Estacion_SinEstadoDeRadio_MuestraElEstadoVacio()
    {
        // Arrange
        RelayFalso relay = new() { UltimoEstadoRig = null };

        // Act
        PanelEstacionMobileViewModel panel = new(new Mock<IServicioEstacionMovil>().Object, new SesionFalsa(), relay, new TextosMovil(), new HiloUiInmediato());

        // Assert
        panel.VivoVacio.Should().BeTrue();
        panel.VivoTexto.Should().BeEmpty();
    }

    [Fact]
    public async Task Estacion_CambiarDeIdioma_LosNuevosTextosSalenEnIngles()
    {
        // Arrange
        EntornoEstacion e = new(new[] { Operador() });
        e.Textos.Idioma = "en";

        // Act
        await e.Panel.ActualizarAsync();

        // Assert
        e.Panel.Seleccionada!.Descripcion.Should().Contain("Operator").And.Contain("Active");
    }

    // ------------------------------------------------------------------ Emergencias

    private sealed class EntornoEmergencias
    {
        public ApiFalsa Api { get; } = new();

        public RelayFalso Relay { get; } = new();

        public TextosMovil Textos { get; } = new();

        public AlmacenLocalEnMemoria Almacen { get; } = new();

        public ColaEmergenciasMovil Cola { get; }

        public PanelEmergenciasMobileViewModel Panel { get; }

        public EntornoEmergencias()
        {
            Cola = new ColaEmergenciasMovil(Almacen, new RelojManual());
            Panel = new PanelEmergenciasMobileViewModel(Cola, Api, Relay, Textos, new HiloUiInmediato());
        }

        public void Rellenar(string codigo, Dictionary<string, string> valores)
        {
            Panel.FormularioElegido = Panel.Formularios.Single(f => f.Codigo == codigo);
            foreach (CampoItem c in Panel.Campos)
            {
                if (!valores.TryGetValue(c.Id, out string? v))
                {
                    continue;
                }

                if (c.EsLista)
                {
                    c.OpcionElegida = c.Opciones.Single(o => o.Valor == v);
                }
                else
                {
                    c.Valor = v;
                }
            }
        }
    }

    [Fact]
    public void Emergencias_AlAbrir_ElijeElPrimerFormularioYMuestraLaColaVacia()
    {
        // Arrange / Act
        EntornoEmergencias e = new();

        // Assert
        e.Panel.Formularios.Should().HaveCount(FormulariosEmergenciaMovil.Todos.Count);
        e.Panel.FormularioElegido!.Codigo.Should().Be("ICS-213");
        e.Panel.Campos.Should().NotBeEmpty();
        e.Panel.ColaVacia.Should().BeTrue();
        e.Panel.SinConexion.Should().BeFalse();
    }

    [Fact]
    public async Task Emergencias_EnviarFormularioIncompleto_MarcaLosCamposYNoEncola()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC" });

        // Act
        await e.Panel.EnviarAsync();

        // Assert
        e.Panel.ErrorTexto.Should().NotBeEmpty();
        e.Panel.Campos.Single(c => c.Id == "estado").Error.Should().NotBeEmpty();
        e.Panel.Campos.Single(c => c.Id == "indicativo").Error.Should().BeEmpty();
        e.Cola.Mensajes.Should().BeEmpty();
    }

    [Fact]
    public async Task Emergencias_EnviarConConexion_EncolaEnvíaYLimpiaElFormulario()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["lugar"] = "Plaza", ["estado"] = "ok", ["hora"] = "10:30" });

        // Act
        await e.Panel.EnviarAsync();

        // Assert
        e.Api.Llamadas.Should().ContainSingle(l => l.Ruta == "api/movil/emergencias/mensajes");
        e.Cola.Mensajes.Single().Estado.Should().Be(EstadoMensajeCola.Enviado);
        e.Panel.Cola.Should().ContainSingle(m => m.EstadoTexto == e.Textos["emerg.estado.enviado"]);
        e.Panel.Campos.Should().OnlyContain(c => c.Valor.Length == 0);
        e.Panel.Mensaje.Should().NotBeEmpty();
        e.Panel.ColaVacia.Should().BeFalse();
    }

    [Fact]
    public async Task Emergencias_SinConexion_GuardaElMensajeYNoLlamaAlServidor()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Relay.CambiarEstado(EstadoConexionRelay.Reconectando);
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["lugar"] = "Plaza", ["estado"] = "prioridad", ["hora"] = "10:30" });

        // Act
        await e.Panel.EnviarAsync();

        // Assert
        e.Panel.SinConexion.Should().BeTrue();
        e.Api.Llamadas.Should().BeEmpty();
        e.Cola.Pendientes.Should().Be(1);
        e.Panel.Mensaje.Should().Be(e.Textos["emerg.guardadoSinConexion"]);
        e.Panel.PendientesTexto.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Emergencias_AlVolverLaConexion_EnviaLosPendientesSolo()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Relay.CambiarEstado(EstadoConexionRelay.Reconectando);
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["lugar"] = "Plaza", ["estado"] = "ok", ["hora"] = "10:30" });
        await e.Panel.EnviarAsync();

        // Act
        e.Relay.CambiarEstado(EstadoConexionRelay.Conectado);
        await Task.Delay(50);

        // Assert
        e.Panel.SinConexion.Should().BeFalse();
        e.Cola.Pendientes.Should().Be(0);
        e.Cola.Mensajes.Single().Estado.Should().Be(EstadoMensajeCola.Enviado);
    }

    [Fact]
    public async Task Emergencias_ServidorSinLaFuncion_ElMensajeSigueGuardadoYSeAvisa()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Api.Responder = (_, _) => (EstadoApi.NoDisponible, null);
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["lugar"] = "Plaza", ["estado"] = "ok", ["hora"] = "10:30" });

        // Act
        await e.Panel.EnviarAsync();

        // Assert
        e.Cola.Pendientes.Should().Be(1);
        e.Panel.ErrorTexto.Should().Be(e.Textos["api.error.noDisponible"]);
    }

    [Fact]
    public void Emergencias_Borrador_SeRestauraAlVolverAElegirElFormulario()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["lugar"] = "Plaza Mayor" });

        // Act
        e.Panel.FormularioElegido = e.Panel.Formularios.Single(f => f.Codigo == "DANOS");
        e.Panel.FormularioElegido = e.Panel.Formularios.Single(f => f.Codigo == "CHECKIN");

        // Assert
        e.Panel.Campos.Single(c => c.Id == "lugar").Valor.Should().Be("Plaza Mayor");
    }

    [Fact]
    public async Task Emergencias_CancelarMensajePendiente_LoQuitaDeLosPendientes()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Relay.CambiarEstado(EstadoConexionRelay.Reconectando);
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["lugar"] = "Plaza", ["estado"] = "ok", ["hora"] = "10:30" });
        await e.Panel.EnviarAsync();

        // Act
        e.Panel.Cancelar(e.Panel.Cola.Single().Id);

        // Assert
        e.Cola.Pendientes.Should().Be(0);
        e.Panel.Cola.Single().EstadoTexto.Should().Be(e.Textos["emerg.estado.cancelado"]);
        e.Panel.Mensaje.Should().Be(e.Textos["emerg.cancelado"]);
    }

    [Fact]
    public async Task Emergencias_ReintentarMensajeFallido_LoVuelveAEnviar()
    {
        // Arrange
        EntornoEmergencias e = new();
        e.Api.Responder = (_, _) => (EstadoApi.SinPermiso, null);
        e.Rellenar("CHECKIN", new Dictionary<string, string> { ["indicativo"] = "EA4ABC", ["lugar"] = "Plaza", ["estado"] = "ok", ["hora"] = "10:30" });
        await e.Panel.EnviarAsync();
        MensajeColaItem fallido = e.Panel.Cola.Single();
        fallido.Mensaje.Estado.Should().Be(EstadoMensajeCola.Fallido);
        fallido.PuedeReintentar.Should().BeTrue();
        e.Api.Responder = (_, _) => (EstadoApi.Ok, null);

        // Act
        await e.Panel.ReintentarAsync(fallido.Id);

        // Assert
        e.Cola.Mensajes.Single().Estado.Should().Be(EstadoMensajeCola.Enviado);
    }

    [Fact]
    public void Emergencias_CambiarDeIdioma_ReconstruyeFormulariosYCampos()
    {
        // Arrange
        EntornoEmergencias e = new();
        string antes = e.Panel.Campos[0].Etiqueta;

        // Act
        e.Textos.Idioma = "en";

        // Assert
        antes.Should().Be("Incidente");
        e.Panel.Campos[0].Etiqueta.Should().Be("Incident");
        e.Panel.FormularioElegido!.Titulo.Should().Contain("General message");
    }

    // ------------------------------------------------------------------ Servicios en linea

    private sealed class ServiciosFalsos : IServiciosLineaMovil
    {
        public ListaExterna<SpotActivacion> Spots { get; set; } = new(Array.Empty<SpotActivacion>(), false, null, ResultadoFuente.Ok);

        public ListaExterna<EntradaCalendarioConcurso> Concursos { get; set; } = new(Array.Empty<EntradaCalendarioConcurso>(), false, null, ResultadoFuente.Ok);

        public Task<ListaExterna<SpotActivacion>> ObtenerSpotsAsync(bool forzar = false, CancellationToken ct = default) => Task.FromResult(Spots);

        public Task<ListaExterna<EntradaCalendarioConcurso>> ObtenerConcursosAsync(bool forzar = false, CancellationToken ct = default) => Task.FromResult(Concursos);
    }

    private static PanelServiciosLineaMobileViewModel CrearServicios(ServiciosFalsos servicios, ApiFalsa? api = null, RelayFalso? relay = null, RelojManual? reloj = null)
    {
        RelojManual r = reloj ?? new RelojManual();
        return new PanelServiciosLineaMobileViewModel(new ConsultaIndicativoMovil(api ?? new ApiFalsa { Responder = (_, _) => (EstadoApi.NoDisponible, null) }, r), servicios, relay ?? new RelayFalso(), new TextosMovil(), r);
    }

    private static SpotActivacion Spot(OrigenSpot o, string call, long hz)
        => new(o, "K-0001", call, hz, "SSB", new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero), null, null, "QRT 13z");

    [Fact]
    public async Task Servicios_Spots_SinDatos_MuestraVacioYElMotivo()
    {
        // Arrange
        ServiciosFalsos servicios = new() { Spots = new(Array.Empty<SpotActivacion>(), false, null, ResultadoFuente.SinRespuesta) };
        PanelServiciosLineaMobileViewModel panel = CrearServicios(servicios);

        // Act
        await panel.ActualizarSpotsCommand.ExecuteAsync(null);

        // Assert
        panel.SpotsVacio.Should().BeTrue();
        panel.ErrorTexto.Should().Be(panel.Textos["servicios.error.sinRespuesta"]);
        panel.Cargando.Should().BeFalse();
    }

    [Fact]
    public async Task Servicios_Spots_FiltranPorProgramaYBanda()
    {
        // Arrange
        ServiciosFalsos servicios = new()
        {
            Spots = new(new[] { Spot(OrigenSpot.Pota, "EA1AAA", 14_285_000), Spot(OrigenSpot.Sota, "EA2BBB", 7_100_000), Spot(OrigenSpot.Pota, "EA3CCC", 7_150_000) }, false, new DateTime(2026, 11, 26, 10, 0, 0, DateTimeKind.Utc), ResultadoFuente.Ok)
        };
        PanelServiciosLineaMobileViewModel panel = CrearServicios(servicios);
        await panel.ActualizarSpotsCommand.ExecuteAsync(null);

        // Act
        panel.ProgramaFiltro = "POTA";
        int pota = panel.Spots.Count;
        panel.BandaFiltro = panel.BandasFiltro.Single(b => b.Contains("40"));
        int pota40 = panel.Spots.Count;

        // Assert
        pota.Should().Be(2);
        pota40.Should().Be(1);
        panel.Spots.Single().Titulo.Should().Contain("EA3CCC");
        panel.EstadoSpots.Should().Contain("2026-11-26 10:00");
    }

    [Fact]
    public async Task Servicios_Spots_DeCopia_AvisaDeQueSonDatosGuardados()
    {
        // Arrange
        ServiciosFalsos servicios = new() { Spots = new(new[] { Spot(OrigenSpot.Pota, "EA1AAA", 14_285_000) }, true, new DateTime(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc), ResultadoFuente.SinRespuesta) };
        PanelServiciosLineaMobileViewModel panel = CrearServicios(servicios);

        // Act
        await panel.ActualizarSpotsCommand.ExecuteAsync(null);

        // Assert
        panel.EstadoSpots.Should().Be(panel.Textos.Formato("servicios.copia", "2026-11-25 08:00"));
        panel.Spots.Should().HaveCount(1);
        panel.ErrorTexto.Should().BeEmpty("hay datos guardados que ensenar");
    }

    [Fact]
    public async Task Servicios_SintonizarUnSpot_EnviaLaFrecuenciaALaRadio()
    {
        // Arrange
        RelayFalso relay = new();
        ServiciosFalsos servicios = new() { Spots = new(new[] { Spot(OrigenSpot.Pota, "EA1AAA", 14_285_000) }, false, DateTime.UtcNow, ResultadoFuente.Ok) };
        PanelServiciosLineaMobileViewModel panel = CrearServicios(servicios, relay: relay);
        await panel.ActualizarSpotsCommand.ExecuteAsync(null);

        // Act
        await panel.SintonizarAsync(panel.Spots.Single());

        // Assert
        relay.Comandos.Should().ContainSingle(c => c.Tipo == TipoComandoRig.CambiarFrecuencia && c.Payload!["valor"] == "14285000");
        panel.Mensaje.Should().Contain("EA1AAA");
    }

    [Fact]
    public async Task Servicios_SintonizarRechazado_MuestraElError()
    {
        // Arrange
        RelayFalso relay = new() { Responder = (_, _) => RespuestaRemotoRig.Error(Guid.NewGuid(), "fuera de banda") };
        ServiciosFalsos servicios = new() { Spots = new(new[] { Spot(OrigenSpot.Pota, "EA1AAA", 14_285_000) }, false, DateTime.UtcNow, ResultadoFuente.Ok) };
        PanelServiciosLineaMobileViewModel panel = CrearServicios(servicios, relay: relay);
        await panel.ActualizarSpotsCommand.ExecuteAsync(null);

        // Act
        await panel.SintonizarAsync(panel.Spots.Single());

        // Assert
        panel.ErrorTexto.Should().Contain("fuera de banda");
        panel.Mensaje.Should().BeEmpty();
    }

    [Fact]
    public async Task Servicios_Concursos_MuestraSoloLosDelPeriodoYMarcaElQueEstaEnCurso()
    {
        // Arrange
        RelojManual reloj = new();
        DateTimeOffset ahora = reloj.GetUtcNow();
        EntradaCalendarioConcurso EnCurso() => new("a", "CQ WW", ahora.AddHours(-2), ahora.AddHours(10), new[] { "20m" }, new[] { "CW" }, null, "WA7BNM", ahora, null);
        EntradaCalendarioConcurso Pasado() => new("b", "Viejo", ahora.AddDays(-5), ahora.AddDays(-4), Array.Empty<string>(), Array.Empty<string>(), null, "WA7BNM", ahora, null);
        EntradaCalendarioConcurso Lejano() => new("c", "Lejano", ahora.AddDays(45), ahora.AddDays(46), Array.Empty<string>(), Array.Empty<string>(), null, "WA7BNM", ahora, null);
        ServiciosFalsos servicios = new() { Concursos = new(new[] { EnCurso(), Pasado(), Lejano() }, false, DateTime.UtcNow, ResultadoFuente.Ok) };
        PanelServiciosLineaMobileViewModel panel = CrearServicios(servicios, reloj: reloj);

        // Act
        await panel.ActualizarConcursosCommand.ExecuteAsync(null);
        int con30 = panel.Concursos.Count;
        panel.Dias = 60;

        // Assert
        con30.Should().Be(1);
        panel.Concursos.Select(c => c.Titulo).Should().Equal("CQ WW", "Lejano");
        panel.Concursos[0].EnCurso.Should().BeTrue();
        panel.Concursos[0].Estado.Should().Be(panel.Textos["servicios.concurso.enCurso"]);
        panel.Concursos[1].Estado.Should().Be(panel.Textos["servicios.concurso.proximo"]);
        panel.ConcursosVacio.Should().BeFalse();
    }

    [Fact]
    public async Task Servicios_Concursos_SinDatos_MuestraVacio()
    {
        // Arrange
        PanelServiciosLineaMobileViewModel panel = CrearServicios(new ServiciosFalsos());

        // Act
        await panel.ActualizarConcursosCommand.ExecuteAsync(null);

        // Assert
        panel.ConcursosVacio.Should().BeTrue();
    }

    [Fact]
    public async Task Servicios_Indicativo_Invalido_MuestraError()
    {
        // Arrange
        PanelServiciosLineaMobileViewModel panel = CrearServicios(new ServiciosFalsos());
        panel.Indicativo = "!!";

        // Act
        await panel.ConsultarIndicativoCommand.ExecuteAsync(null);

        // Assert
        panel.ErrorTexto.Should().Be(panel.Textos["servicios.error.indicativo"]);
        panel.ResultadoIndicativo.Should().BeEmpty();
    }

    [Fact]
    public async Task Servicios_Indicativo_SinServicio_MuestraDatosDelPrefijoConAviso()
    {
        // Arrange
        PanelServiciosLineaMobileViewModel panel = CrearServicios(new ServiciosFalsos());
        panel.Indicativo = "ea4abc";

        // Act
        await panel.ConsultarIndicativoCommand.ExecuteAsync(null);

        // Assert
        panel.ResultadoIndicativo.Should().StartWith("EA4ABC");
        panel.AvisoIndicativo.Should().Be(panel.Textos["servicios.indicativo.aproximado"]);
        panel.ErrorTexto.Should().BeEmpty();
    }

    [Fact]
    public async Task Servicios_Indicativo_DelServidor_MuestraNombreYLocalidadSinAviso()
    {
        // Arrange
        DatosIndicativo datos = new("EA4ABC", "Ana Perez", "Madrid", "Spain", "IN80", 14, 37, null, null, "LoTW", "EU", "QRZ", DateTimeOffset.UtcNow);
        PanelServiciosLineaMobileViewModel panel = CrearServicios(new ServiciosFalsos(), new ApiFalsa { Responder = (_, _) => (EstadoApi.Ok, datos) });
        panel.Indicativo = "EA4ABC";

        // Act
        await panel.ConsultarIndicativoCommand.ExecuteAsync(null);

        // Assert
        panel.ResultadoIndicativo.Should().Contain("Ana Perez").And.Contain("Madrid").And.Contain("IN80");
        panel.AvisoIndicativo.Should().BeEmpty();
    }

    [Fact]
    public void Servicios_BandaDe_DevuelveElNombreDeLaBandaOVacioFueraDeBandas()
    {
        // Assert
        PanelServiciosLineaMobileViewModel.BandaDe(14_285_000).Should().Be(BandaRadio.Banda20m.ObtenerNombre());
        PanelServiciosLineaMobileViewModel.BandaDe(7_100_000).Should().Be(BandaRadio.Banda40m.ObtenerNombre());
        PanelServiciosLineaMobileViewModel.BandaDe(1_000).Should().BeEmpty();
    }

    // ------------------------------------------------------------------ Consulta rapida

    private sealed class EntornoConsulta
    {
        public Mock<IRepositorioQso> Repo { get; } = new();

        public Mock<IServicioConfiguracion> Config { get; } = new();

        public RelayFalso Relay { get; } = new();

        public RelojManual Reloj { get; } = new();

        public TextosMovil Textos { get; } = new();

        public List<Qso> Guardados { get; } = new();

        public ConsultaRapidaMobileViewModel Panel { get; }

        public EntornoConsulta(params Qso[] previos)
        {
            Repo.Setup(r => r.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ReturnsAsync(previos.ToList());
            Repo.Setup(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>())).Callback<Qso, CancellationToken>((q, _) => Guardados.Add(q)).Returns(Task.CompletedTask);
            ConfiguracionCompleta c = new();
            c.Estacion.IndicativoPropio = "EA4ABC";
            Config.Setup(x => x.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(c);
            Panel = new ConsultaRapidaMobileViewModel(Repo.Object, Config.Object, Relay, Textos, Reloj);
        }
    }

    private static Qso Previo(double mhz, ModoOperacion modo, DateTimeOffset fecha)
        => Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("EA1XYZ"), fecha, Frecuencia.DesdeMHz(mhz), modo, "59");

    [Theory]
    [InlineData("USB", true, ModoOperacion.SSB)]
    [InlineData("lsb", true, ModoOperacion.SSB)]
    [InlineData("CW-R", true, ModoOperacion.CW)]
    [InlineData("FM", true, ModoOperacion.FM)]
    [InlineData("zzz", false, ModoOperacion.SSB)]
    [InlineData("", false, ModoOperacion.SSB)]
    public void Consulta_TraducirModo_ConvierteLosModosDeLaRadio(string modoRadio, bool reconocido, ModoOperacion esperado)
    {
        // Act
        bool ok = ConsultaRapidaMobileViewModel.TraducirModo(modoRadio, out ModoOperacion modo);

        // Assert
        ok.Should().Be(reconocido);
        if (reconocido)
        {
            modo.Should().Be(esperado);
        }
    }

    [Fact]
    public async Task Consulta_IndicativoInvalido_MuestraError()
    {
        // Arrange
        EntornoConsulta e = new();
        e.Panel.Indicativo = "?";

        // Act
        await e.Panel.ConsultarAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["consulta.error.indicativo"]);
        e.Panel.Vacio.Should().BeTrue();
    }

    [Fact]
    public async Task Consulta_NuncaTrabajado_LoDiceYMuestraLaEntidad()
    {
        // Arrange
        EntornoConsulta e = new();
        e.Panel.Indicativo = "EA1XYZ";

        // Act
        await e.Panel.ConsultarAsync();

        // Assert
        e.Panel.ResumenTexto.Should().Be(e.Textos["consulta.nuevo"]);
        e.Panel.EntidadTexto.Should().NotBe(e.Textos["consulta.entidad.desconocida"]);
        e.Panel.Previos.Should().BeEmpty();
        e.Panel.PuedeRegistrar.Should().BeTrue();
        e.Panel.Vacio.Should().BeFalse();
        e.Panel.BandaActualTexto.Should().Contain("20");
    }

    [Fact]
    public async Task Consulta_YaTrabajado_ListaLosContactosYLasBandas()
    {
        // Arrange
        DateTimeOffset hoy = new RelojManual().GetUtcNow();
        EntornoConsulta e = new(Previo(14.074, ModoOperacion.FT8, hoy.AddDays(-3)), Previo(7.074, ModoOperacion.FT8, hoy.AddDays(-2)));
        e.Panel.Indicativo = "EA1XYZ";

        // Act
        await e.Panel.ConsultarAsync();

        // Assert
        e.Panel.Previos.Should().HaveCount(2);
        e.Panel.Previos[0].Banda.Should().Be(BandaRadio.Banda40m.ObtenerNombre(), "el mas reciente va primero");
        e.Panel.ResumenTexto.Should().Contain("2");
        e.Panel.BandaActualTexto.Should().Be(e.Textos.Formato("consulta.nuevoModo", BandaRadio.Banda20m.ObtenerNombre(), "SSB"));
    }

    [Fact]
    public async Task Consulta_MismaBandaYModoQueLaRadio_AvisaDeQueYaEstaTrabajado()
    {
        // Arrange
        DateTimeOffset hoy = new RelojManual().GetUtcNow();
        EntornoConsulta e = new(Previo(14.200, ModoOperacion.SSB, hoy.AddDays(-30)));
        e.Panel.Indicativo = "EA1XYZ";

        // Act
        await e.Panel.ConsultarAsync();

        // Assert
        e.Panel.BandaActualTexto.Should().Be(e.Textos.Formato("consulta.yaEnBandaModo", BandaRadio.Banda20m.ObtenerNombre(), "SSB"));
    }

    [Fact]
    public async Task Consulta_Registrar_UsaFrecuenciaYModoDeLaRadioEnVivo()
    {
        // Arrange
        EntornoConsulta e = new();
        e.Relay.UltimoEstadoRig = RelayFalso.EstadoRig(14_200_000);
        e.Panel.Indicativo = "ea1xyz";
        await e.Panel.ConsultarAsync();

        // Act
        await e.Panel.RegistrarAsync();

        // Assert
        Qso qso = e.Guardados.Single();
        qso.IndicativoContacto.Valor.Should().Be("EA1XYZ");
        qso.IndicativoPropio.Valor.Should().Be("EA4ABC");
        qso.Frecuencia.Hz.Should().Be(14_200_000);
        qso.Modo.Should().Be(ModoOperacion.SSB);
        qso.SenalEnviada.Should().Be("59");
        e.Panel.Mensaje.Should().Be(e.Textos.Formato("consulta.registrado", "EA1XYZ"));
        e.Panel.ErrorTexto.Should().BeEmpty();
    }

    [Fact]
    public async Task Consulta_Registrar_SinEstadoDeRadio_NoGuardaNada()
    {
        // Arrange
        EntornoConsulta e = new();
        e.Relay.UltimoEstadoRig = null;
        e.Panel.Indicativo = "EA1XYZ";
        await e.Panel.ConsultarAsync();

        // Act
        await e.Panel.RegistrarAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["consulta.error.sinRadio"]);
        e.Guardados.Should().BeEmpty();
    }

    [Fact]
    public async Task Consulta_Registrar_ModoDeRadioDesconocido_NoGuarda()
    {
        // Arrange
        EntornoConsulta e = new();
        e.Relay.UltimoEstadoRig = RelayFalso.EstadoRig(14_200_000) with { Modo = "ZZZ" };
        e.Panel.Indicativo = "EA1XYZ";
        await e.Panel.ConsultarAsync();

        // Act
        await e.Panel.RegistrarAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos.Formato("consulta.error.modo", "ZZZ"));
        e.Guardados.Should().BeEmpty();
    }

    [Fact]
    public async Task Consulta_Registrar_ContactoIgualReciente_SeRechazaSalvoQueSePermita()
    {
        // Arrange
        RelojManual reloj = new();
        EntornoConsulta e = new(Previo(14.200, ModoOperacion.SSB, reloj.GetUtcNow().AddMinutes(-3)));
        e.Panel.Indicativo = "EA1XYZ";
        await e.Panel.ConsultarAsync();

        // Act
        await e.Panel.RegistrarAsync();
        int sinPermiso = e.Guardados.Count;
        string error = e.Panel.ErrorTexto;
        e.Panel.PermitirDuplicado = true;
        await e.Panel.RegistrarAsync();

        // Assert
        sinPermiso.Should().Be(0);
        error.Should().Be(e.Textos.Formato("consulta.error.duplicado", ConsultaRapidaMobileViewModel.MinutosDuplicado));
        e.Guardados.Should().HaveCount(1);
    }

    [Fact]
    public async Task Consulta_Registrar_SenalInvalida_NoGuarda()
    {
        // Arrange
        EntornoConsulta e = new();
        e.Panel.Indicativo = "EA1XYZ";
        await e.Panel.ConsultarAsync();
        e.Panel.SenalEnviada = "12345";

        // Act
        await e.Panel.RegistrarAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["consulta.error.senal"]);
        e.Guardados.Should().BeEmpty();
    }

    [Fact]
    public async Task Consulta_ElRepositorioFalla_MuestraErrorSinLanzar()
    {
        // Arrange
        EntornoConsulta e = new();
        e.Repo.Setup(r => r.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("bd"));
        e.Panel.Indicativo = "EA1XYZ";

        // Act
        await e.Panel.ConsultarAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["consulta.error.logbook"]);
        e.Panel.Cargando.Should().BeFalse();
    }

    // ------------------------------------------------------------------ Menu "Mas"

    private static MasMobileViewModel CrearMas(out ApiFalsa api, out TextosMovil textos)
    {
        api = new ApiFalsa { Responder = (_, _) => (EstadoApi.NoDisponible, null) };
        textos = new TextosMovil();
        RelayFalso relay = new();
        RelojManual reloj = new();
        Mock<IServicioEstacionMovil> estacion = new();
        estacion.Setup(s => s.ListarMisAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoApi<IReadOnlyList<EstacionMiembroDto>>(EstadoApi.Ok, new List<EstacionMiembroDto>()));
        return new MasMobileViewModel(
            new PanelEstacionMobileViewModel(estacion.Object, new SesionFalsa(), relay, textos, new HiloUiInmediato()),
            new PanelEmergenciasMobileViewModel(new ColaEmergenciasMovil(new AlmacenLocalEnMemoria(), reloj), api, relay, textos, new HiloUiInmediato()),
            CrearServicios(new ServiciosFalsos(), api, relay, reloj),
            new EntornoConsulta().Panel,
            textos);
    }

    [Fact]
    public void Mas_AlAbrir_MuestraElMenu()
    {
        // Arrange / Act
        MasMobileViewModel mas = CrearMas(out _, out _);

        // Assert
        mas.EnMenu.Should().BeTrue();
        mas.VerEstacion.Should().BeFalse();
    }

    [Theory]
    [InlineData(SeccionMas.Estacion)]
    [InlineData(SeccionMas.Emergencias)]
    [InlineData(SeccionMas.Servicios)]
    [InlineData(SeccionMas.Consulta)]
    public async Task Mas_AbrirSeccion_MuestraSoloEsaSeccionYVolverRegresaAlMenu(SeccionMas seccion)
    {
        // Arrange
        MasMobileViewModel mas = CrearMas(out _, out _);
        List<string?> cambios = new();
        mas.PropertyChanged += (_, e) => cambios.Add(e.PropertyName);

        // Act
        await mas.AbrirAsync(seccion);
        bool[] visibles = { mas.VerEstacion, mas.VerEmergencias, mas.VerServicios, mas.VerConsulta };
        mas.VolverCommand.Execute(null);

        // Assert
        visibles.Count(v => v).Should().Be(1);
        mas.EnMenu.Should().BeTrue();
        cambios.Should().Contain(new[] { nameof(MasMobileViewModel.EnMenu), nameof(MasMobileViewModel.TituloSeccion) });
    }

    [Fact]
    public async Task Mas_TituloDeLaSeccion_SigueElIdioma()
    {
        // Arrange
        MasMobileViewModel mas = CrearMas(out _, out TextosMovil textos);
        await mas.AbrirAsync(SeccionMas.Estacion);

        // Act
        textos.Idioma = "en";

        // Assert
        mas.TituloSeccion.Should().Be("Shared station");
    }

    [Fact]
    public async Task Mas_AbrirEstacionYServicios_CarganSusDatos()
    {
        // Arrange
        MasMobileViewModel mas = CrearMas(out _, out _);

        // Act
        await mas.AbrirEstacionCommand.ExecuteAsync(null);
        bool estacionVacia = mas.Estacion.Vacio;
        await mas.AbrirServiciosCommand.ExecuteAsync(null);

        // Assert
        estacionVacia.Should().BeTrue();
        mas.Servicios.SpotsVacio.Should().BeTrue();
        mas.Servicios.ConcursosVacio.Should().BeTrue();
    }

    // ------------------------------------------------------------------ Ajustes de accesibilidad

    [Fact]
    public void Ajustes_Accesibilidad_EscalaYMovimientoSeGuardanYAplican()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        ServicioAjustesMovil ajustes = new(almacen);
        TextosMovil textos = new();
        Mock<IRegistroPushMovil> push = new();
        push.SetupGet(p => p.Disponible).Returns(false);
        AjustesMobileViewModel vm = new(new SesionFalsa(), ajustes, new ServicioConsumoDatos(ajustes, new RelojManual()), new RegistroTransmisionesLocal(almacen), push.Object, new RelayFalso(), new Mock<IConfirmacionBiometrica>().Object, almacen, textos, new HiloUiInmediato());

        // Act
        vm.EscalaTexto = "130";
        vm.ReducirMovimiento = true;

        // Assert
        vm.EscalaInterfaz.Should().BeApproximately(1.3, 0.0001);
        vm.OpcionesEscala.Should().Equal("100", "115", "130", "150");
        ajustes.Actuales.EscalaPorcentaje.Should().Be(130);
        ajustes.Actuales.ReducirMovimiento.Should().BeTrue();
        new ServicioAjustesMovil(almacen).Actuales.EscalaPorcentaje.Should().Be(130);
    }

    [Fact]
    public void Espectro_ConReducirMovimiento_PideUnaLineaPorSegundo()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        ServicioAjustesMovil ajustes = new(almacen);
        ajustes.Actuales.LineasPorSegundo = 8;
        PanelWaterfallMobileViewModel panel = new(new RelayFalso(), new TextosMovil(), ajustes, new ServicioConsumoDatos(ajustes, new RelojManual()), new HiloUiInmediato());
        int normal = panel.LineasPorSegundoPedidas;

        // Act
        ajustes.Actuales.ReducirMovimiento = true;

        // Assert
        normal.Should().Be(8);
        panel.LineasPorSegundoPedidas.Should().Be(1);
    }
}
