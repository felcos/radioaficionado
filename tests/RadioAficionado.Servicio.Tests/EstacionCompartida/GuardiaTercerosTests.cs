using System.Text.Json;
using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Compliance;
using RadioAficionado.Servicio.EstacionCompartida;
using RadioAficionado.Servicio.Remoto;
using Xunit;

namespace RadioAficionado.Servicio.Tests.Estaciones;

/// <summary>Registro que guarda los eventos para inspeccionarlos.</summary>
public sealed class RegistroGrabador : IRegistroActividadEstacion
{
    public List<EventoActividad> Eventos { get; } = new();

    public Task AnotarAsync(Guid estacionId, EventoActividad evento, CancellationToken ct = default)
    {
        lock (Eventos)
        {
            Eventos.Add(evento);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Estacion completa de casa con dobles solo en el hardware.</summary>
public sealed class EscenarioCasa : IDisposable
{
    public const string Dueno = "dueno";

    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-casa-" + Guid.NewGuid().ToString("N"));

    public EscenarioCasa(bool estricto = true)
    {
        Directory.CreateDirectory(_carpeta);
        Reloj = new RelojManual();
        Politica = new PoliticaEstacionLocal(Path.Combine(_carpeta, "e.json"), Path.Combine(_carpeta, "e.clave"), new PropietarioEstacion(Dueno, true), Reloj);
        Contadores = new ContadoresCuotaEstacion(null, Reloj);
        Coordinador = new Mock<ICoordinadorPtt>();
        Coordinador.Setup(c => c.LiberarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Callback<string, bool, CancellationToken>((cliente, _, _) =>
            {
                lock (Liberados)
                {
                    Liberados.Add(cliente);
                }
            })
            .ReturnsAsync(new RespuestaPtt(ResultadoPtt.Hecho, null, string.Empty));
        Coordinador.Setup(c => c.LiberarRemotosAsync(It.IsAny<MotivoLiberacionPtt>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Coordinador.Setup(c => c.ClienteDesconectadoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Registro = new RegistroGrabador();
        Auditoria = new RegistroAuditoriaRemota(null, Reloj);
        Eleg = new ElegibilidadTurnoEstacion(Politica, Contadores);
        Arbitro = new ArbitroTurnosEstacion(
            () => Dueno,
            Eleg,
            (actor, ct) => Coordinador.Object.LiberarAsync(GuardiaTerceros.ClientePtt(actor), true, ct),
            () => (TimeSpan.FromSeconds(Politica.Politica?.TurnoMaximoSegundos ?? 600), TimeSpan.FromSeconds(Politica.Politica?.InactividadMaximaSegundos ?? 60)),
            Reloj);
        Radio = new EstadoRadioActual(7_048_000, "FT8", 10, 1.2, false);
        Guardia = new GuardiaTerceros(
            Politica,
            Arbitro,
            Eleg,
            Contadores,
            new CalculadorLimitesEfectivos(new ServicioCompliance()),
            () => Radio,
            new LimitadorComandosRemotos(Reloj, 20),
            Auditoria,
            Registro,
            Coordinador.Object,
            () => Dueno,
            Reloj);
        Politica.RegistrarPresencia();
        _ = estricto;
    }

    public RelojManual Reloj { get; }

    public PoliticaEstacionLocal Politica { get; }

    public ContadoresCuotaEstacion Contadores { get; }

    public Mock<ICoordinadorPtt> Coordinador { get; }

    public List<string> Liberados { get; } = new();

    public RegistroGrabador Registro { get; }

    public RegistroAuditoriaRemota Auditoria { get; }

    public ElegibilidadTurnoEstacion Eleg { get; }

    public ArbitroTurnosEstacion Arbitro { get; }

    public EstadoRadioActual? Radio { get; set; }

    public GuardiaTerceros Guardia { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    public void Aplicar(bool estricto = true, bool corte = false, bool habilitada = true, params MiembroPoliticaDto[] miembros)
    {
        long version = Reloj.GetUtcNow().UtcTicks + Politica.Politica?.Version ?? 1;
        Politica.AplicarPolitica(Politicas.Politica(Dueno, habilitada, estricto, corte, version + 1, miembros));
    }

    public static ComandoRemotoRig Orden(TipoComandoRig tipo, string actor, params (string Clave, string Valor)[] datos)
        => new(Guid.NewGuid(), tipo, Dueno, datos.ToDictionary(d => d.Clave, d => d.Valor), DateTime.UtcNow) { ActorId = actor };

    public Task<ResultadoGuardia> EnviarAsync(TipoComandoRig tipo, string actor, params (string Clave, string Valor)[] datos)
        => Guardia.AutorizarAsync(Orden(tipo, actor, datos));

    /// <summary>Invitado ya aprobado en local, con licencia basica y comprobada, con el turno concedido.</summary>
    public async Task<string> InvitadoConTurnoAsync(string usuario = "ana", LimitesOperador? limites = null, RolEstacion rol = RolEstacion.Invitado)
    {
        Aplicar(true, false, true, Politicas.Miembro(usuario, rol, limites: limites));
        Politica.AprobarLocal(usuario);
        ResultadoGuardia r = await EnviarAsync(TipoComandoRig.PedirTurno, usuario);
        r.Respuesta!.Exitoso.Should().BeTrue();
        return usuario;
    }
}

public class GuardiaTercerosTests : IDisposable
{
    private readonly EscenarioCasa _c = new();

    public void Dispose() => _c.Dispose();

    // -------------------------------------------------------------- actor y politica

    [Fact]
    public async Task ActorDesconocido_SeRechazaAunqueLaWebLoEnvie_YNadieTocaLaRadio()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana"));

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "intruso", ("valor", "7048000"));

        r.Respuesta!.CodigoHttp.Should().Be(403);
        r.Respuesta.CodigoMensaje.Should().Be("no_autorizado");
        _c.Auditoria.Ultimas(1).Single().UsuarioId.Should().Be("intruso");
        _c.Coordinador.Verify(x => x.ActivarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task ActorVacio_SeRechaza(string actor)
    {
        ResultadoGuardia r = await _c.Guardia.AutorizarAsync(EscenarioCasa.Orden(TipoComandoRig.ObtenerEstado, actor));

        r.Respuesta!.CodigoHttp.Should().Be(403);
    }

    [Fact]
    public async Task ActorConIdentificadorGigante_SeRechazaSinAuditarloEntero()
    {
        string actor = new('x', 5000);

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, actor);

        r.Respuesta!.CodigoHttp.Should().Be(403);
    }

    [Fact]
    public async Task SinPolitica_TodoTerceroSeRechaza()
    {
        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana");

        r.Respuesta!.CodigoHttp.Should().Be(503);
        r.Respuesta.CodigoMensaje.Should().Be("estacion_no_compartida");
    }

    [Fact]
    public async Task UsoCompartidoDesactivado_SeRechaza()
    {
        _c.Aplicar(habilitada: false, miembros: Politicas.Miembro("ana"));

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("estacion_no_compartida");
    }

    [Fact]
    public async Task MiembroBloqueadoEnLocal_SeRechazaAunqueLaWebLoAdmita()
    {
        _c.Aplicar(estricto: false, miembros: Politicas.Miembro("ana", RolEstacion.Operador));
        _c.Politica.Bloquear("ana");

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("no_autorizado");
    }

    [Fact]
    public async Task ConCorteActivo_SeRechazaTodoSalvoLoYaCortado()
    {
        _c.Aplicar(estricto: false, miembros: Politicas.Miembro("ana", RolEstacion.Operador));
        _c.Politica.EstablecerCorteLocal(true);

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("corte_activo");
    }

    // -------------------------------------------------------------- roles

    public static IEnumerable<object[]> TodosLosTipos() => Enum.GetValues<TipoComandoRig>().Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(TodosLosTipos))]
    public async Task SoloEscucha_NoPuedeEnviarNingunaOrden_SoloConsultarElEstado(TipoComandoRig tipo)
    {
        _c.Aplicar(miembros: Politicas.Miembro("oyente", RolEstacion.SoloEscucha));

        ResultadoGuardia r = await _c.EnviarAsync(tipo, "oyente", ("valor", "7048000"), ("activo", "true"), ("destinoId", "x"));

        if (tipo is TipoComandoRig.ObtenerEstado or TipoComandoRig.ObtenerEstadoEstacion)
        {
            r.Respuesta!.Exitoso.Should().BeTrue();
        }
        else
        {
            r.Respuesta.Should().NotBeNull();
            r.Respuesta!.Exitoso.Should().BeFalse();
            r.Respuesta.CodigoHttp.Should().Be(403);
        }

        _c.Coordinador.Verify(x => x.ActivarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(TipoComandoRig.Conectar)]
    [InlineData(TipoComandoRig.Desconectar)]
    [InlineData(TipoComandoRig.GuardarPerfil)]
    [InlineData(TipoComandoRig.ActivarPerfil)]
    [InlineData(TipoComandoRig.EliminarPerfil)]
    [InlineData(TipoComandoRig.ProbarCat)]
    [InlineData(TipoComandoRig.ProbarPtt)]
    [InlineData(TipoComandoRig.ListarPerfiles)]
    [InlineData(TipoComandoRig.ListarPuertos)]
    [InlineData(TipoComandoRig.SincronizarPolitica)]
    [InlineData(TipoComandoRig.CorteGeneral)]
    [InlineData(TipoComandoRig.ExpulsarMiembro)]
    [InlineData(TipoComandoRig.PresenciaPropietario)]
    [InlineData(TipoComandoRig.DetenerSeguimiento)]
    [InlineData(TipoComandoRig.CambiarVfo)]
    [InlineData(TipoComandoRig.CambiarSplit)]
    public async Task UnOperador_NuncaPuedeGestionarConexionPerfilesPoliticaNiCorte(TipoComandoRig tipo)
    {
        await _c.InvitadoConTurnoAsync("op", rol: RolEstacion.Operador);

        ResultadoGuardia r = await _c.EnviarAsync(tipo, "op", ("valor", "true"));

        r.Respuesta!.CodigoHttp.Should().Be(403);
        r.Respuesta.CodigoMensaje.Should().Be("solo_propietario");
    }

    [Fact]
    public async Task InvitadoPendienteDeAprobacionLocal_NoPuedePedirTurno()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado));

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");

        r.Respuesta!.CodigoMensaje.Should().Be("aprobacion_pendiente");
        _c.Arbitro.Estado.Titular.Should().BeNull();
    }

    [Fact]
    public async Task UnComandoDeTurnoDeSoloEscucha_NoLlegaAlArbitro()
    {
        _c.Aplicar(miembros: Politicas.Miembro("oyente", RolEstacion.SoloEscucha));

        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "oyente");

        _c.Arbitro.Estado.Titular.Should().BeNull();
        _c.Arbitro.Estado.Cola.Should().BeEmpty();
    }

    // -------------------------------------------------------------- turno y ordenes

    [Fact]
    public async Task SinTurno_UnaOrdenSobreLaRadioSeRechazaConConflicto()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana"));
        _c.Politica.AprobarLocal("ana");

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "ana", ("valor", "7048000"));

        r.Respuesta!.CodigoHttp.Should().Be(409);
        r.Respuesta.CodigoMensaje.Should().Be("no_es_titular");
    }

    [Fact]
    public async Task DosOrdenesALaVezDeDosUsuarios_SoloSeEjecutaLaDelTitular()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana"), Politicas.Miembro("beto")]);
        _c.Politica.AprobarLocal("ana");
        _c.Politica.AprobarLocal("beto");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "beto");

        ResultadoGuardia[] r = await Task.WhenAll(
            _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "ana", ("valor", "7048000")),
            _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "beto", ("valor", "7048000")));

        r[0].Respuesta.Should().BeNull("la del titular sigue su camino");
        r[0].Comando.Should().NotBeNull();
        r[1].Respuesta!.CodigoMensaje.Should().Be("no_es_titular");
    }

    [Fact]
    public async Task PedirTurno_ConElTurnoOcupado_DevuelveLaPosicionEnCola()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana"), Politicas.Miembro("beto")]);
        _c.Politica.AprobarLocal("ana");
        _c.Politica.AprobarLocal("beto");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.PedirTurno, "beto");

        r.Respuesta!.CodigoHttp.Should().Be(409);
        r.Respuesta.Datos!["posicion"].Should().Be("1");
    }

    [Fact]
    public async Task OrdenDeFrecuenciaDentroDeLosLimites_SigueSuCaminoYQuedaRegistrada()
    {
        await _c.InvitadoConTurnoAsync();

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "ana", ("valor", "7048500"));

        r.Respuesta.Should().BeNull();
        r.Comando!.Payload["valor"].Should().Be("7048500");
        EventoActividad e = _c.Registro.Eventos.Last(x => x.Tipo == TipoEventoEstacion.OrdenAceptada);
        e.UsuarioId.Should().Be("ana");
        e.FrecuenciaHz.Should().Be(7_048_500);
    }

    [Fact]
    public async Task OrdenFueraDeLaBandaDelPropietario_SeRechazaConMotivoYQuedaRegistrada()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { Bandas = [BandaRadio.Banda40m] });

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "ana", ("valor", "14074000"));

        r.Respuesta!.CodigoHttp.Should().Be(403);
        r.Respuesta.CodigoMensaje.Should().Be("fuera_de_banda");
        _c.Registro.Eventos.Should().Contain(x => x.Tipo == TipoEventoEstacion.OrdenDenegada && x.UsuarioId == "ana" && x.Detalle!["motivo"] == "fuera_de_banda");
    }

    [Fact]
    public async Task OrdenFueraDeLosPrivilegiosDeLaClase_SeRechaza()
    {
        await _c.InvitadoConTurnoAsync();

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "ana", ("valor", "1810500"));

        r.Respuesta!.CodigoMensaje.Should().BeOneOf("licencia_insuficiente", "modo_no_permitido");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("0")]
    [InlineData("999999999999999999")]
    [InlineData("")]
    public async Task OrdenDeFrecuenciaConValorNoValido_Da400(string valor)
    {
        await _c.InvitadoConTurnoAsync();

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "ana", ("valor", valor));

        r.Respuesta!.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task OrdenDeModoNoPermitidoPorElPropietario_SeRechaza()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { Modos = [ModoOperacion.CW] });

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarModo, "ana", ("valor", "FT8"));

        r.Respuesta!.CodigoMensaje.Should().Be("modo_no_permitido");
    }

    [Theory]
    [InlineData("")]
    [InlineData("MUY-LARGO-Y-RARO")]
    [InlineData("F T8")]
    public async Task OrdenDeModoMalformada_Da400(string modo)
    {
        await _c.InvitadoConTurnoAsync();

        (await _c.EnviarAsync(TipoComandoRig.CambiarModo, "ana", ("valor", modo))).Respuesta!.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Potencia_SuperiorSinRecortar_SeRechaza()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { PotenciaMaximaVatios = 20, LimitarPotencia = false });

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPotencia, "ana", ("valor", "100"));

        r.Respuesta!.CodigoMensaje.Should().Be("potencia_excedida");
    }

    [Fact]
    public async Task Potencia_SuperiorConRecorte_SeEjecutaConElMaximo()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { PotenciaMaximaVatios = 20, LimitarPotencia = true });

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPotencia, "ana", ("valor", "100"));

        r.Respuesta.Should().BeNull();
        r.Comando!.Payload["valor"].Should().Be("20");
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-3")]
    [InlineData("mucho")]
    public async Task Potencia_ConValoresAbsurdos_SeRechaza(string valor)
    {
        await _c.InvitadoConTurnoAsync();

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPotencia, "ana", ("valor", valor));

        r.Respuesta.Should().NotBeNull();
        r.Respuesta!.Exitoso.Should().BeFalse();
    }

    [Fact]
    public async Task Potencia_ElLimiteDeLaLicenciaBasicaSeAplicaAunqueElPropietarioNoPongaNinguno()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones);

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPotencia, "ana", ("valor", "500"));

        r.Respuesta!.CodigoMensaje.Should().Be("potencia_excedida");
    }

    // -------------------------------------------------------------- PTT

    [Fact]
    public async Task Ptt_ActivarConTurnoYRadioEnBanda_FijaLaIdentidadDelClienteYQuitaForzar()
    {
        await _c.InvitadoConTurnoAsync();

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"), ("clienteId", "local:suplantado"), ("forzar", "true"));

        r.Respuesta.Should().BeNull();
        r.Comando!.Payload["clienteId"].Should().Be("web:ana");
        r.Comando.Payload.Should().NotContainKey("forzar");
    }

    [Fact]
    public async Task Ptt_Activar_ConLaRadioFueraDeSuBanda_SeRechaza()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { Bandas = [BandaRadio.Banda20m] });

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"));

        r.Respuesta!.CodigoMensaje.Should().Be("fuera_de_banda");
        _c.Contadores.SegundosTransmitidos("ana", PeriodoCuota.Dia, TimeZoneInfo.Utc).Should().Be(0);
    }

    [Fact]
    public async Task Ptt_Activar_SinEstadoDeLaRadio_SeRechaza()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Radio = null;

        (await _c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"))).Respuesta!.CodigoHttp.Should().Be(503);
    }

    [Fact]
    public async Task Ptt_Activar_ConCuotaAgotada_Da429()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { Cuotas = new CuotasOperador(TransmisionMinutosDia: 5) });
        _c.Contadores.SumarTransmision("ana", TimeSpan.FromMinutes(5), TimeZoneInfo.Utc);

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"));

        r.Respuesta!.CodigoHttp.Should().Be(429);
        r.Respuesta.CodigoMensaje.Should().Be("cuota_agotada");
    }

    [Fact]
    public async Task Ptt_Soltar_SiempreSePermiteAunqueNoHayaLimites()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Radio = null;

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "false"));

        r.Respuesta.Should().BeNull();
        r.Comando!.Payload["clienteId"].Should().Be("web:ana");
    }

    [Fact]
    public async Task Ptt_Activar_RegistraElInicioDeLaTransmisionConDatosDeLaRadio()
    {
        await _c.InvitadoConTurnoAsync();

        await _c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"));
        // El inicio se anota cuando el coordinador concede el PTT de verdad (auditoria de codigo 2026-11-26, M-1), no al aceptar la orden.
        _c.Guardia.AlConcederseElPtt(null, new ConcesionPtt(GuardiaTerceros.ClientePtt("ana")));

        EventoActividad e = _c.Registro.Eventos.Single(x => x.Tipo == TipoEventoEstacion.TransmisionInicio);
        e.FrecuenciaHz.Should().Be(7_048_000);
        e.Modo.Should().Be("FT8");
        e.PotenciaW.Should().Be(10);
    }

    // -------------------------------------------------------------- presencia, limite y turnos

    [Fact]
    public async Task ModoEstricto_ConElPropietarioAusente_SeRechazanLasOrdenesPeroNoElEstado()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Reloj.Avanzar(TimeSpan.FromSeconds(61));

        ResultadoGuardia orden = await _c.EnviarAsync(TipoComandoRig.CambiarFrecuencia, "ana", ("valor", "7048000"));
        ResultadoGuardia estado = await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana");

        orden.Respuesta!.CodigoHttp.Should().Be(503);
        orden.Respuesta.CodigoMensaje.Should().Be("propietario_ausente");
        estado.Respuesta!.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task LimiteDeOrdenes_MasDe20PorSegundoDeUnaPersona_SeLimitan_SinAfectarAOtra()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha), Politicas.Miembro("beto", RolEstacion.SoloEscucha)]);

        List<ResultadoGuardia> ana = new();
        for (int i = 0; i < 30; i++)
        {
            ana.Add(await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana"));
        }

        ana.Count(r => r.Respuesta!.CodigoHttp == 429).Should().Be(10);
        (await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "beto")).Respuesta!.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task Latido_SoloLoAceptaElTitular()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana"), Politicas.Miembro("beto")]);
        _c.Politica.AprobarLocal("ana");
        _c.Politica.AprobarLocal("beto");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");

        ResultadoGuardia titular = await _c.EnviarAsync(TipoComandoRig.LatidoPtt, "ana");
        ResultadoGuardia otro = await _c.EnviarAsync(TipoComandoRig.LatidoPtt, "beto");

        titular.Respuesta!.Exitoso.Should().BeTrue();
        otro.Respuesta!.CodigoHttp.Should().Be(409);
        _c.Coordinador.Verify(x => x.RegistrarLatido("web:ana"), Times.Once);
        _c.Coordinador.Verify(x => x.RegistrarLatido("web:beto"), Times.Never);
    }

    [Fact]
    public async Task ClienteDesconectado_PierdeElTurnoYSeSueltaSuPtt()
    {
        await _c.InvitadoConTurnoAsync();

        await _c.EnviarAsync(TipoComandoRig.ClienteDesconectado, "ana");

        _c.Arbitro.Estado.Titular.Should().BeNull();
        _c.Liberados.Should().Contain("web:ana");
        _c.Coordinador.Verify(x => x.ClienteDesconectadoAsync("web:ana", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CederTurno_AOtroMiembroElegible_PasaSinCola()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana"), Politicas.Miembro("beto")]);
        _c.Politica.AprobarLocal("ana");
        _c.Politica.AprobarLocal("beto");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");

        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CederTurno, "ana", ("destinoId", "beto"));

        r.Respuesta!.Exitoso.Should().BeTrue();
        _c.Arbitro.EsTitular("beto").Should().BeTrue();
        _c.Registro.Eventos.Should().Contain(x => x.Tipo == TipoEventoEstacion.TurnoConcedido && x.UsuarioId == "beto");
    }

    [Fact]
    public async Task CederTurno_ADestinoNoValido_Da400()
    {
        await _c.InvitadoConTurnoAsync();

        (await _c.EnviarAsync(TipoComandoRig.CederTurno, "ana")).Respuesta!.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task LiberarTurno_PasaAlSiguienteEnCola()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana"), Politicas.Miembro("beto")]);
        _c.Politica.AprobarLocal("ana");
        _c.Politica.AprobarLocal("beto");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "beto");

        await _c.EnviarAsync(TipoComandoRig.LiberarTurno, "ana");

        _c.Arbitro.EsTitular("beto").Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerEstado_MarcaLaSesionYLaRegistraUnaSolaVez()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.SoloEscucha));

        await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana");
        await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana");

        _c.Guardia.Conectados().Should().Equal("ana");
        _c.Registro.Eventos.Count(x => x.Tipo == TipoEventoEstacion.SesionEntrada).Should().Be(1);
    }

    // -------------------------------------------------------------- propietario

    [Fact]
    public async Task Propietario_PedirTurnoYLiberar_SeAtiendenYSuspendenAlTercero()
    {
        await _c.InvitadoConTurnoAsync();

        RespuestaRemotoRig? pedir = await _c.Guardia.AtenderPropietarioAsync(new ComandoRemotoRig(Guid.NewGuid(), TipoComandoRig.PedirTurno, EscenarioCasa.Dueno, new Dictionary<string, string>(), DateTime.UtcNow));

        pedir!.Exitoso.Should().BeTrue();
        _c.Arbitro.Estado.Titular.Should().Be(EscenarioCasa.Dueno);
        _c.Liberados.Should().Contain("web:ana");
    }

    [Theory]
    [InlineData(TipoComandoRig.CambiarFrecuencia)]
    [InlineData(TipoComandoRig.CambiarModo)]
    [InlineData(TipoComandoRig.CambiarPotencia)]
    public async Task Propietario_OperarLaRadio_LeQuitaElTurnoAlTercero(TipoComandoRig tipo)
    {
        await _c.InvitadoConTurnoAsync();

        RespuestaRemotoRig? r = await _c.Guardia.AtenderPropietarioAsync(new ComandoRemotoRig(Guid.NewGuid(), tipo, EscenarioCasa.Dueno, new Dictionary<string, string> { ["valor"] = "10" }, DateTime.UtcNow));

        r.Should().BeNull("el comando del propietario sigue su camino");
        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Liberados.Should().Contain("web:ana");
    }

    [Fact]
    public async Task Propietario_ActivarPtt_LeQuitaElTurnoAlTercero_PeroSoltarNo()
    {
        await _c.InvitadoConTurnoAsync();
        ComandoRemotoRig soltar = new(Guid.NewGuid(), TipoComandoRig.CambiarPtt, EscenarioCasa.Dueno, new Dictionary<string, string> { ["valor"] = "false" }, DateTime.UtcNow);
        ComandoRemotoRig activar = soltar with { Payload = new Dictionary<string, string> { ["valor"] = "true" } };

        await _c.Guardia.AtenderPropietarioAsync(soltar);
        _c.Arbitro.EsTitular("ana").Should().BeTrue();
        await _c.Guardia.AtenderPropietarioAsync(activar);

        _c.Arbitro.EsTitular("ana").Should().BeFalse();
    }

    [Fact]
    public async Task Propietario_PresenciaRegistraLaSenal()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana"));
        _c.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        _c.Politica.PropietarioPresente(_c.Reloj.GetUtcNow()).Should().BeFalse();

        await _c.Guardia.AtenderPropietarioAsync(new ComandoRemotoRig(Guid.NewGuid(), TipoComandoRig.PresenciaPropietario, EscenarioCasa.Dueno, new Dictionary<string, string>(), DateTime.UtcNow));

        _c.Politica.PropietarioPresente(_c.Reloj.GetUtcNow()).Should().BeTrue();
    }

    [Fact]
    public async Task Propietario_SincronizarPolitica_LaAplicaYLeQuitaElTurnoAUnRevocado()
    {
        await _c.InvitadoConTurnoAsync();
        PoliticaEstacionDto nueva = Politicas.Politica(version: long.MaxValue / 2, miembros: [Politicas.Miembro("ana", RolEstacion.Invitado, EstadoMiembro.Revocado)]);

        RespuestaRemotoRig? r = await _c.Guardia.AtenderPropietarioAsync(ComandoPolitica(JsonSerializer.Serialize(nueva, new JsonSerializerOptions(JsonSerializerDefaults.Web))));

        r!.Exitoso.Should().BeTrue();
        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Liberados.Should().Contain("web:ana");
    }

    [Fact]
    public async Task Propietario_SincronizarPolitica_DeOtroPropietario_SeRechazaCon409()
    {
        PoliticaEstacionDto ajena = Politicas.Politica(propietario: "intruso", version: 5);

        RespuestaRemotoRig? r = await _c.Guardia.AtenderPropietarioAsync(ComandoPolitica(JsonSerializer.Serialize(ajena, new JsonSerializerOptions(JsonSerializerDefaults.Web))));

        r!.CodigoHttp.Should().Be(409);
        _c.Politica.Politica.Should().BeNull();
    }

    [Theory]
    [InlineData("{no es json")]
    [InlineData("null")]
    public async Task Propietario_SincronizarPolitica_Invalida_Da400o409(string json)
    {
        RespuestaRemotoRig? r = await _c.Guardia.AtenderPropietarioAsync(ComandoPolitica(json));

        r!.Exitoso.Should().BeFalse();
    }

    [Fact]
    public async Task Propietario_SincronizarPolitica_Enorme_Da400()
    {
        RespuestaRemotoRig? r = await _c.Guardia.AtenderPropietarioAsync(ComandoPolitica(new string('x', 600 * 1024)));

        r!.CodigoHttp.Should().Be(400);
    }

    private static ComandoRemotoRig ComandoPolitica(string json)
        => new(Guid.NewGuid(), TipoComandoRig.SincronizarPolitica, EscenarioCasa.Dueno, new Dictionary<string, string> { ["politica"] = json }, DateTime.UtcNow);

    [Fact]
    public async Task Propietario_CorteGeneral_LiberaElPttYExpulsaATodos()
    {
        await _c.InvitadoConTurnoAsync();

        await _c.Guardia.AtenderPropietarioAsync(new ComandoRemotoRig(Guid.NewGuid(), TipoComandoRig.CorteGeneral, EscenarioCasa.Dueno, new Dictionary<string, string> { ["activo"] = "true" }, DateTime.UtcNow));

        _c.Arbitro.Estado.Titular.Should().BeNull();
        _c.Coordinador.Verify(x => x.LiberarRemotosAsync(MotivoLiberacionPtt.Forzada, It.IsAny<CancellationToken>()), Times.Once);
        _c.Politica.CorteLocalActivo.Should().BeFalse("el corte de la web lo levanta la web, no se confunde con el local");
    }

    [Fact]
    public async Task Propietario_ExpulsarMiembro_QuitaTurnoYPtt()
    {
        await _c.InvitadoConTurnoAsync();

        await _c.Guardia.AtenderPropietarioAsync(new ComandoRemotoRig(Guid.NewGuid(), TipoComandoRig.ExpulsarMiembro, EscenarioCasa.Dueno, new Dictionary<string, string> { ["miembroId"] = "ana" }, DateTime.UtcNow));

        _c.Arbitro.Estado.Titular.Should().BeNull();
        _c.Liberados.Should().Contain("web:ana");
    }

    [Fact]
    public async Task Propietario_ExpulsarMiembroConIdentificadorMalo_Da400()
    {
        RespuestaRemotoRig? r = await _c.Guardia.AtenderPropietarioAsync(new ComandoRemotoRig(Guid.NewGuid(), TipoComandoRig.ExpulsarMiembro, EscenarioCasa.Dueno, new Dictionary<string, string> { ["miembroId"] = new string('a', 100) }, DateTime.UtcNow));

        r!.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Propietario_OtroComando_SigueSuCamino()
    {
        (await _c.Guardia.AtenderPropietarioAsync(new ComandoRemotoRig(Guid.NewGuid(), TipoComandoRig.ListarPerfiles, EscenarioCasa.Dueno, new Dictionary<string, string>(), DateTime.UtcNow))).Should().BeNull();
    }

    // -------------------------------------------------------------- corte, enlace y revalidacion

    [Fact]
    public async Task AlPerderElTunel_TodosLosTercerosPierdenElTurnoYElPttSeSuelta()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana"), Politicas.Miembro("beto")]);
        _c.Politica.AprobarLocal("ana");
        _c.Politica.AprobarLocal("beto");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");
        await _c.EnviarAsync(TipoComandoRig.PedirTurno, "beto");

        await _c.Guardia.AlPerderElTunelAsync();

        _c.Arbitro.Estado.Titular.Should().BeNull();
        _c.Arbitro.Estado.Cola.Should().BeEmpty();
        _c.Liberados.Should().Contain("web:ana");
    }

    [Fact]
    public async Task ExpulsarLocal_QuitaTurnoPttYSesion()
    {
        await _c.InvitadoConTurnoAsync();
        await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana");

        await _c.Guardia.ExpulsarAsync("ana");

        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Guardia.Conectados().Should().BeEmpty();
        _c.Registro.Eventos.Should().Contain(x => x.Tipo == TipoEventoEstacion.Expulsion);
    }

    [Fact]
    public async Task Revalidar_SiElNuevoLimiteYaEstaInfringido_SeLiberaElPttYSeAnota()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Radio = new EstadoRadioActual(7_048_000, "FT8", 10, 1.2, true);
        _c.Aplicar(true, false, true, Politicas.Miembro("ana", RolEstacion.Invitado, limites: LimitesOperador.SinRestricciones with { Bandas = [BandaRadio.Banda20m] }));
        _c.Politica.AprobarLocal("ana");

        await _c.Guardia.RevalidarTurnosAsync();

        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Liberados.Should().Contain("web:ana");
        _c.Registro.Eventos.Should().Contain(x => x.Tipo == TipoEventoEstacion.OrdenDenegada && x.Detalle!["motivo"] == "fuera_de_banda");
    }

    [Fact]
    public async Task AcumularConexion_SumaTiempoSoloALosConectados()
    {
        _c.Aplicar(miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha), Politicas.Miembro("beto", RolEstacion.SoloEscucha)]);
        await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana");

        _c.Guardia.AcumularConexion(TimeSpan.FromMinutes(3));

        _c.Contadores.Evaluar("ana", new CuotasOperador(ConexionMinutosDia: 60), TimeZoneInfo.Utc).Single().Consumido.Should().Be(180);
        _c.Contadores.Evaluar("beto", new CuotasOperador(ConexionMinutosDia: 60), TimeZoneInfo.Utc).Single().Consumido.Should().Be(0);
    }

    [Fact]
    public async Task LicenciaDelMiembroCaducada_NoPuedePedirTurno()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado, licenciaCaduca: "2026-11-24"));
        _c.Politica.AprobarLocal("ana");

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("licencia_caducada");
    }

    [Fact]
    public async Task LicenciaSinComprobarPorElPropietario_NoPuedePedirTurno()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado, comprobada: false));
        _c.Politica.AprobarLocal("ana");

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("licencia_no_comprobada");
    }

    [Fact]
    public async Task SinLicenciaDeclarada_NoPuedePedirTurno()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado, nivel: null));
        _c.Politica.AprobarLocal("ana");

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("sin_licencia");
    }

    [Fact]
    public async Task AvisoLegalNoVigente_NoPuedePedirTurno()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado, avisoLegal: false));
        _c.Politica.AprobarLocal("ana");

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("aviso_legal_pendiente");
    }

    [Fact]
    public async Task FueraDeLaFranja_NoPuedePedirTurno()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { Franjas = [new FranjaHoraria([], new TimeOnly(18, 0), new TimeOnly(23, 0))] };
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado, limites: limites));
        _c.Politica.AprobarLocal("ana");

        (await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana")).Respuesta!.CodigoMensaje.Should().Be("fuera_de_franja");
    }

    [Fact]
    public async Task CuotaDiariaAgotada_NoPuedePedirTurnoHastaElReinicio()
    {
        LimitesOperador limites = LimitesOperador.SinRestricciones with { Cuotas = new CuotasOperador(TransmisionMinutosDia: 10) };
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado, limites: limites));
        _c.Politica.AprobarLocal("ana");
        _c.Contadores.SumarTransmision("ana", TimeSpan.FromMinutes(10), TimeZoneInfo.Utc);

        ResultadoGuardia hoy = await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");
        _c.Reloj.Avanzar(TimeSpan.FromDays(1));
        _c.Politica.RegistrarPresencia();
        ResultadoGuardia manana = await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");

        hoy.Respuesta!.CodigoHttp.Should().Be(429);
        manana.Respuesta!.Exitoso.Should().BeTrue();
    }
}
