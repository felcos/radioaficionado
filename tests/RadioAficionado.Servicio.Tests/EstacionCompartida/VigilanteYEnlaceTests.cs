using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.EstacionCompartida;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Tests.ControlRig;
using Xunit;

namespace RadioAficionado.Servicio.Tests.Estaciones;

public sealed class VigilanteEstacionTests : IDisposable
{
    private readonly EscenarioCasa _c = new();
    private readonly List<AvisoEstacionDto> _avisos = new();
    private readonly VigilanteEstacion _vigilante;

    public VigilanteEstacionTests()
    {
        _vigilante = new VigilanteEstacion(_c.Arbitro, _c.Guardia, _c.Politica, _c.Contadores, _c.Coordinador.Object, _c.Registro, null, () => _c.Radio, _c.Reloj);
        _vigilante.AvisoEmitido += (_, a) => _avisos.Add(a);
        _c.Arbitro.TurnoCambiado += (_, cambio) => _vigilante.AlCambiarElTurno(cambio);
    }

    public void Dispose() => _c.Dispose();

    [Fact]
    public async Task Swr_SuperiorAlUmbralMientrasTransmiteUnTercero_LiberaElPttYAvisaAAmbos()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Radio = new EstadoRadioActual(7_048_000, "FT8", 10, 3.5, true);

        await _vigilante.EjecutarCicloAsync();

        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Liberados.Should().Contain("web:ana");
        _avisos.Should().Contain(a => a.ActorId == "ana" && a.Codigo == "proteccion_swr");
        _avisos.Should().Contain(a => a.ActorId == EscenarioCasa.Dueno && a.Codigo == "proteccion_swr");
        _c.Registro.Eventos.Should().Contain(e => e.Tipo == TipoEventoEstacion.ProteccionSwr && e.UsuarioId == "ana");
    }

    [Fact]
    public async Task Swr_DentroDelUmbral_NoHaceNada()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Radio = new EstadoRadioActual(7_048_000, "FT8", 10, 1.5, true);

        await _vigilante.EjecutarCicloAsync();

        _c.Arbitro.EsTitular("ana").Should().BeTrue();
    }

    [Fact]
    public async Task Swr_QueLaRadioNoInforma_NoBloqueaLaOperacion()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Radio = new EstadoRadioActual(7_048_000, "FT8", 10, 0, true);

        await _vigilante.EjecutarCicloAsync();

        _c.Arbitro.EsTitular("ana").Should().BeTrue();
    }

    [Fact]
    public async Task Swr_AlSerElPropietarioElTitular_NoSeVigila()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana"));
        await _c.Arbitro.PedirAsync(EscenarioCasa.Dueno);
        _c.Radio = new EstadoRadioActual(7_048_000, "FT8", 10, 9, true);

        await _vigilante.EjecutarCicloAsync();

        _c.Arbitro.Estado.Titular.Should().Be(EscenarioCasa.Dueno);
    }

    [Fact]
    public async Task Cuota_Al80Y100PorCiento_AvisaAlMiembroYAlPropietarioAlAgotarse()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { Cuotas = new CuotasOperador(TransmisionMinutosDia: 10) });
        _c.Contadores.SumarTransmision("ana", TimeSpan.FromMinutes(8), TimeZoneInfo.Utc);
        await _vigilante.EjecutarCicloAsync();

        _c.Contadores.SumarTransmision("ana", TimeSpan.FromMinutes(2), TimeZoneInfo.Utc);
        await _vigilante.EjecutarCicloAsync();

        _avisos.Should().Contain(a => a.ActorId == "ana" && a.Codigo == "cuota_80");
        _avisos.Should().Contain(a => a.ActorId == "ana" && a.Codigo == "cuota_agotada");
        _avisos.Should().Contain(a => a.ActorId == EscenarioCasa.Dueno && a.Codigo == "cuota_agotada");
        _c.Registro.Eventos.Should().Contain(e => e.Tipo == TipoEventoEstacion.CuotaAviso).And.Contain(e => e.Tipo == TipoEventoEstacion.CuotaAgotada);
    }

    [Fact]
    public async Task Cuota_AgotadaMidTurno_ElTurnoTerminaYSoloPuedeEscuchar()
    {
        await _c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { Cuotas = new CuotasOperador(TransmisionMinutosDia: 10) });
        _c.Contadores.SumarTransmision("ana", TimeSpan.FromMinutes(10), TimeZoneInfo.Utc);

        await _vigilante.EjecutarCicloAsync();
        ResultadoGuardia otra = await _c.EnviarAsync(TipoComandoRig.PedirTurno, "ana");

        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        otra.Respuesta!.CodigoHttp.Should().Be(429);
        (await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana")).Respuesta!.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task Identificacion_CadaDiezMinutosEnEstricto_SeRecuerdaAlTercero()
    {
        await _c.InvitadoConTurnoAsync();
        PoliticaEstacionDto actual = _c.Politica.Politica!;
        _c.Politica.AplicarPolitica(actual with { Version = actual.Version + 1, TurnoMaximoSegundos = 3600, InactividadMaximaSegundos = 600 });
        for (int i = 0; i < 11; i++)
        {
            _c.Reloj.Avanzar(TimeSpan.FromMinutes(1));
            _c.Politica.RegistrarPresencia();
            _c.Arbitro.RegistrarActividad("ana");
            await _vigilante.EjecutarCicloAsync();
        }

        _avisos.Should().Contain(a => a.ActorId == "ana" && a.Codigo == "recordar_identificacion");
        _c.Registro.Eventos.Should().Contain(e => e.Tipo == TipoEventoEstacion.IdentificacionRecordada);
    }

    [Fact]
    public async Task Turno_TiempoMaximoYInactividad_SeAplicanEnElCiclo()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        _c.Politica.RegistrarPresencia();
        await _vigilante.EjecutarCicloAsync();
        _c.Arbitro.EsTitular("ana").Should().BeTrue();

        _c.Reloj.Avanzar(TimeSpan.FromSeconds(40));
        _c.Politica.RegistrarPresencia();
        await _vigilante.EjecutarCicloAsync();

        _c.Arbitro.EsTitular("ana").Should().BeFalse("60 s sin orden ni audio");
    }

    [Fact]
    public async Task Presencia_ElPropietarioDejaDeEstarMasDe60s_SeSuspendeLaTransmisionDelTercero()
    {
        await _c.InvitadoConTurnoAsync();
        _c.Reloj.Avanzar(TimeSpan.FromSeconds(61));
        _c.Arbitro.RegistrarActividad("ana");

        await _vigilante.EjecutarCicloAsync();

        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Liberados.Should().Contain("web:ana");
    }

    [Fact]
    public async Task Ciclo_AcumulaElTiempoConectado()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.SoloEscucha));
        await _c.EnviarAsync(TipoComandoRig.ObtenerEstado, "ana");
        _c.Reloj.Avanzar(TimeSpan.FromSeconds(10));
        _c.Politica.RegistrarPresencia();

        await _vigilante.EjecutarCicloAsync();

        _c.Contadores.Evaluar("ana", new CuotasOperador(ConexionMinutosDia: 60), TimeZoneInfo.Utc).Single().Consumido.Should().Be(10);
    }
}

public sealed class ColaEventosEstacionTests : IDisposable
{
    private readonly string _ruta = Path.Combine(Path.GetTempPath(), "ra-cola-" + Guid.NewGuid().ToString("N") + ".jsonl");

    public void Dispose()
    {
        if (File.Exists(_ruta))
        {
            File.Delete(_ruta);
        }
    }

    private static EventoActividad Evento(int i) => new(TipoEventoEstacion.OrdenAceptada, "ana", new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero).AddSeconds(i));

    [Fact]
    public async Task SinConexion_LosEventosSeGuardanYSobrevivenAUnReinicio()
    {
        ColaEventosEstacion cola = new(_ruta);
        await cola.AnotarAsync(Guid.NewGuid(), Evento(1));
        await cola.AnotarAsync(Guid.NewGuid(), Evento(2));

        ColaEventosEstacion despues = new(_ruta);

        despues.Pendientes.Should().Be(2);
    }

    [Fact]
    public async Task AlRecuperarLaConexion_SeEntreganEnOrdenYSeVacia()
    {
        ColaEventosEstacion cola = new(_ruta);
        for (int i = 0; i < 5; i++)
        {
            await cola.AnotarAsync(Guid.NewGuid(), Evento(i));
        }

        List<EventoEstacionDto> recibidos = new();
        cola.Enviador = lote =>
        {
            recibidos.AddRange(lote);
            return Task.FromResult(true);
        };

        int n = await cola.VaciarAsync();

        n.Should().Be(5);
        recibidos.Select(e => e.Fecha).Should().BeInAscendingOrder();
        cola.Pendientes.Should().Be(0);
        new ColaEventosEstacion(_ruta).Pendientes.Should().Be(0);
    }

    [Fact]
    public async Task SiLaEntregaFalla_NoSePierdeNada()
    {
        ColaEventosEstacion cola = new(_ruta);
        await cola.AnotarAsync(Guid.NewGuid(), Evento(1));
        cola.Enviador = _ => Task.FromResult(false);

        (await cola.VaciarAsync()).Should().Be(0);

        cola.Pendientes.Should().Be(1);
    }

    [Fact]
    public async Task SiElEnviadorLanza_NoSePierdeNadaNiSePropagaLaExcepcion()
    {
        ColaEventosEstacion cola = new(_ruta);
        await cola.AnotarAsync(Guid.NewGuid(), Evento(1));
        cola.Enviador = _ => throw new InvalidOperationException("sin conexion");

        (await cola.VaciarAsync()).Should().Be(0);

        cola.Pendientes.Should().Be(1);
    }

    [Fact]
    public async Task SinEnviador_NoHaceNada()
    {
        ColaEventosEstacion cola = new(_ruta);
        await cola.AnotarAsync(Guid.NewGuid(), Evento(1));

        (await cola.VaciarAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ArchivoDanado_EmpiezaVacio()
    {
        File.WriteAllText(_ruta, "esto no es json\n{tampoco");

        new ColaEventosEstacion(_ruta).Pendientes.Should().Be(0);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Lotes_SeEntreganDeA200()
    {
        ColaEventosEstacion cola = new(null);
        for (int i = 0; i < 450; i++)
        {
            await cola.AnotarAsync(Guid.NewGuid(), Evento(i));
        }

        List<int> tamanos = new();
        cola.Enviador = lote =>
        {
            tamanos.Add(lote.Count);
            return Task.FromResult(true);
        };

        await cola.VaciarAsync();
        await cola.VaciarAsync();
        await cola.VaciarAsync();

        tamanos.Should().Equal(200, 200, 50);
    }
}

public sealed class IntegracionComandosRemotosEstacionTests : IAsyncDisposable
{
    private const string Propietario = "dueno";

    private readonly TiempoFalsoPtt _tiempo = new();
    private readonly CoordinadorPtt _coordinador;
    private readonly EntornoConexionRig _entorno;
    private readonly RegistroAuditoriaRemota _auditoria;
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-intest-" + Guid.NewGuid().ToString("N"));
    private readonly PoliticaEstacionLocal _politica;
    private readonly ArbitroTurnosEstacion _arbitro;
    private readonly ContadoresCuotaEstacion _contadores;
    private readonly LimitadorComandosRemotos _limitador;
    private readonly GuardiaTerceros _guardia;
    private readonly ServicioComandosRemotosRig _comandosConGuardia;
    private readonly ServicioComandosRemotosRig _comandosSinGuardia;

    public IntegracionComandosRemotosEstacionTests()
    {
        Directory.CreateDirectory(_carpeta);
        _coordinador = new CoordinadorPtt(_tiempo);
        _entorno = new EntornoConexionRig(_coordinador);
        _auditoria = new RegistroAuditoriaRemota(null, _tiempo);
        _limitador = new LimitadorComandosRemotos(_tiempo, 20);
        PropietarioEstacion prop = new(Propietario, true);
        _politica = new PoliticaEstacionLocal(Path.Combine(_carpeta, "e.json"), Path.Combine(_carpeta, "e.clave"), prop, _tiempo);
        _contadores = new ContadoresCuotaEstacion(null, _tiempo);
        ElegibilidadTurnoEstacion eleg = new(_politica, _contadores);
        _arbitro = new ArbitroTurnosEstacion(() => Propietario, eleg, (actor, ct) => _coordinador.LiberarAsync(GuardiaTerceros.ClientePtt(actor), true, ct), () => (TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(60)), _tiempo);
        _guardia = new GuardiaTerceros(
            _politica, _arbitro, eleg, _contadores, new CalculadorLimitesEfectivos(new RadioAficionado.Infraestructura.Compliance.ServicioCompliance()),
            () => new EstadoRadioActual(7_048_000, "FT8", 10, 1.1, _coordinador.Transmitiendo), _limitador, _auditoria, new RegistroGrabador(), _coordinador, () => Propietario, _tiempo);
        _comandosConGuardia = new ServicioComandosRemotosRig(_entorno.Servicio, new ControlRigActivo(_entorno.Servicio), _coordinador, _auditoria, _limitador, prop, null, null, _guardia);
        _comandosSinGuardia = new ServicioComandosRemotosRig(_entorno.Servicio, new ControlRigActivo(_entorno.Servicio), _coordinador, _auditoria, new LimitadorComandosRemotos(_tiempo, 20), prop);
    }

    public async ValueTask DisposeAsync()
    {
        _coordinador.Dispose();
        await _entorno.DisposeAsync();
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    private static ComandoRemotoRig De(TipoComandoRig tipo, string? actor, params (string Clave, string Valor)[] datos)
        => new(Guid.NewGuid(), tipo, Propietario, datos.ToDictionary(d => d.Clave, d => d.Valor), DateTime.UtcNow) { ActorId = actor };

    private async Task PrepararAsync(RolEstacion rol = RolEstacion.Invitado)
    {
        _politica.AplicarPolitica(Politicas.Politica(Propietario, miembros: [Politicas.Miembro("ana", rol), Politicas.Miembro("beto", RolEstacion.SoloEscucha)]));
        _politica.AprobarLocal("ana");
        _politica.RegistrarPresencia();
        PerfilRadio guardado = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));
        (await _entorno.Servicio.ActivarPerfilAsync(guardado.Id)).Exito.Should().BeTrue();
    }

    [Fact]
    public async Task SinGuardia_UnaOrdenDeUnTercero_SeRechazaConOtroNombreDeAutor()
    {
        RespuestaRemotoRig r = await _comandosSinGuardia.EjecutarAsync(De(TipoComandoRig.ObtenerEstado, "ana"));

        r.CodigoHttp.Should().Be(403);
        _auditoria.Ultimas(1).Single().UsuarioId.Should().Be("ana");
    }

    [Fact]
    public async Task SinActor_LasOrdenesDelPropietarioSiguenFuncionandoIgual()
    {
        RespuestaRemotoRig r = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.ObtenerEstado, null));

        r.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task ActorIgualAlPropietario_SeTrataComoElPropietario()
    {
        RespuestaRemotoRig r = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.ObtenerEstado, Propietario));

        r.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task ConGuardia_ActorDesconocido_SeRechaza403()
    {
        await PrepararAsync();

        RespuestaRemotoRig r = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.CambiarFrecuencia, "intruso", ("valor", "7048000")));

        r.CodigoHttp.Should().Be(403);
    }

    [Fact]
    public async Task ConGuardia_ElInvitadoPideTurnoYTransmiteDeVerdadPorElCoordinador()
    {
        await PrepararAsync();
        (await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.PedirTurno, "ana"))).Exitoso.Should().BeTrue();

        RespuestaRemotoRig ptt = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.CambiarPtt, "ana", ("valor", "true")));

        ptt.Exitoso.Should().BeTrue();
        _coordinador.Titular.Should().Be("web:ana");
    }

    [Fact]
    public async Task ConGuardia_ElOyenteNoPuedeTransmitirNiPedirTurno()
    {
        await PrepararAsync();

        RespuestaRemotoRig turno = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.PedirTurno, "beto"));
        RespuestaRemotoRig ptt = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.CambiarPtt, "beto", ("valor", "true")));

        turno.CodigoHttp.Should().Be(403);
        ptt.CodigoHttp.Should().Be(403);
        _coordinador.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task ConGuardia_SinTurnoElPttNoSeActivaAunqueLaRadioEsteLibre()
    {
        await PrepararAsync();

        RespuestaRemotoRig ptt = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.CambiarPtt, "ana", ("valor", "true")));

        ptt.CodigoHttp.Should().Be(409);
        _coordinador.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task ConGuardia_ElPropietarioQuitaElTurnoYElPttDelInvitado()
    {
        await PrepararAsync();
        await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.PedirTurno, "ana"));
        await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.CambiarPtt, "ana", ("valor", "true")));

        RespuestaRemotoRig propio = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.PedirTurno, null));

        propio.Exitoso.Should().BeTrue();
        _coordinador.Transmitiendo.Should().BeFalse("el PTT del invitado se libero");
        _arbitro.EsTitular("ana").Should().BeFalse();
    }

    [Fact]
    public async Task ConGuardia_SeCaeElTunel_ElPttDelInvitadoSeLiberaSinDependerDeLaWeb()
    {
        await PrepararAsync();
        await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.PedirTurno, "ana"));
        await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.CambiarPtt, "ana", ("valor", "true")));
        _coordinador.Transmitiendo.Should().BeTrue();

        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();
        await _comandosConGuardia.AlPerderElTunelAsync();
        reloj.Stop();

        _coordinador.Transmitiendo.Should().BeFalse();
        _arbitro.Estado.Titular.Should().BeNull();
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task ConGuardia_LasOrdenesDeTercerosNoGastanElLimiteDelPropietario()
    {
        await PrepararAsync();
        for (int i = 0; i < 30; i++)
        {
            await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.ObtenerEstado, "beto"));
        }

        RespuestaRemotoRig r = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.ObtenerEstado, null));

        r.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task ConGuardia_LaAuditoriaRegistraAlTerceroNoAlPropietario()
    {
        await PrepararAsync();

        await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.PedirTurno, "ana"));

        _auditoria.Ultimas(5).Should().Contain(e => e.UsuarioId == "ana" && e.Accion == "PedirTurno");
    }

    [Fact]
    public async Task ConGuardia_ElOperadorNoPuedeActivarPerfilesAunqueTengaTurno()
    {
        await PrepararAsync(RolEstacion.Operador);
        await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.PedirTurno, "ana"));

        RespuestaRemotoRig r = await _comandosConGuardia.EjecutarAsync(De(TipoComandoRig.ActivarPerfil, "ana", ("perfilId", Guid.NewGuid().ToString())));

        r.CodigoHttp.Should().Be(403);
        r.CodigoMensaje.Should().Be("solo_propietario");
    }
}

public sealed class GestorParesWebRtcTests
{
    private sealed class ParFalso : IParWebRtc
    {
        public bool Cerrado { get; private set; }

        public int Audios { get; private set; }

        public bool Conectado => !Cerrado;

        public event Action<string>? RespuestaSdpGenerada;

        public event Action<CandidatoIceLocal>? CandidatoIceGenerado;

        public Task<string?> ProcesarOfertaAsync(string sdp)
        {
            RespuestaSdpGenerada?.Invoke("respuesta");
            CandidatoIceGenerado?.Invoke(new CandidatoIceLocal("cand", "0", 0));
            return Task.FromResult<string?>(sdp == "mala" ? null : "respuesta");
        }

        public Task ProcesarCandidatoIceAsync(string candidato, string? sdpMid, int? indiceLinea) => Task.CompletedTask;

        public void EnviarAudioPcm(short[] muestras, int tasaMuestreo) => Audios++;

        public ValueTask DisposeAsync()
        {
            Cerrado = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FabricaFalsa : IFabricaParesWebRtc
    {
        public List<ParFalso> Creados { get; } = new();

        public IParWebRtc Crear()
        {
            ParFalso p = new();
            Creados.Add(p);
            return p;
        }
    }

    private readonly FabricaFalsa _fabrica = new();

    private GestorParesWebRtc Nuevo(int max = 3, Func<string, bool>? puedeAudio = null) => new(_fabrica, () => max, puedeAudio);

    [Fact]
    public async Task Abrir_UnOyente_DevuelveLaRespuestaSdp()
    {
        GestorParesWebRtc g = Nuevo();

        ResultadoPar r = await g.AbrirAsync("ana", "c1", "oferta", false);

        r.Exito.Should().BeTrue();
        r.RespuestaSdp.Should().Be("respuesta");
        g.Oyentes.Should().Be(1);
    }

    [Fact]
    public async Task Abrir_ElOyenteMasAlla_Del_Maximo_RecibeUnRechazoExplicado429()
    {
        GestorParesWebRtc g = Nuevo(3);
        for (int i = 0; i < 3; i++)
        {
            (await g.AbrirAsync("u" + i, "c", "oferta", false)).Exito.Should().BeTrue();
        }

        ResultadoPar r = await g.AbrirAsync("u3", "c", "oferta", false);

        r.Exito.Should().BeFalse();
        r.CodigoHttp.Should().Be(429);
        r.Codigo.Should().Be("oyentes_maximos");
        g.Oyentes.Should().Be(3);
    }

    [Fact]
    public async Task Abrir_ElPropietarioNoCuentaParaElTope()
    {
        GestorParesWebRtc g = Nuevo(1);
        await g.AbrirAsync("ana", "c", "oferta", false);

        ResultadoPar propietario = await g.AbrirAsync("dueno", "c", "oferta", true);

        propietario.Exito.Should().BeTrue();
        g.Oyentes.Should().Be(1);
    }

    [Fact]
    public async Task Abrir_MaximoCero_NadieEscuchaAudio()
    {
        GestorParesWebRtc g = Nuevo(0);

        (await g.AbrirAsync("ana", "c", "oferta", false)).CodigoHttp.Should().Be(429);
    }

    [Fact]
    public async Task Abrir_OtraConexionDeLaMismaPersonaCuentaComoOtroOyente()
    {
        GestorParesWebRtc g = Nuevo(2);
        await g.AbrirAsync("ana", "c1", "oferta", false);
        await g.AbrirAsync("ana", "c2", "oferta", false);

        (await g.AbrirAsync("ana", "c3", "oferta", false)).CodigoHttp.Should().Be(429);
    }

    [Fact]
    public async Task Abrir_LaMismaConexionDosVeces_ReemplazaElParSinAgotarElTope()
    {
        GestorParesWebRtc g = Nuevo(1);
        await g.AbrirAsync("ana", "c1", "oferta", false);

        ResultadoPar r = await g.AbrirAsync("ana", "c1", "oferta2", false);

        r.Exito.Should().BeTrue();
        g.Oyentes.Should().Be(1);
        _fabrica.Creados[0].Cerrado.Should().BeTrue();
    }

    [Fact]
    public async Task Abrir_ConLaOfertaRechazada_NoDejaElParAbierto()
    {
        GestorParesWebRtc g = Nuevo();

        ResultadoPar r = await g.AbrirAsync("ana", "c", "mala", false);

        r.CodigoHttp.Should().Be(503);
        g.Oyentes.Should().Be(0);
    }

    [Theory]
    [InlineData("", "c", "o")]
    [InlineData("a", "", "o")]
    [InlineData("a", "c", "")]
    public async Task Abrir_ParametrosVacios_Da400(string actor, string conexion, string oferta)
    {
        GestorParesWebRtc g = Nuevo();

        (await g.AbrirAsync(actor, conexion, oferta, false)).CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Abrir_OfertaEnorme_Da400()
    {
        GestorParesWebRtc g = Nuevo();

        (await g.AbrirAsync("ana", "c", new string('x', 100_000), false)).CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Cerrar_UnaPersona_CierraTodosSusPares()
    {
        GestorParesWebRtc g = Nuevo();
        await g.AbrirAsync("ana", "c1", "o", false);
        await g.AbrirAsync("ana", "c2", "o", false);
        await g.AbrirAsync("beto", "c1", "o", false);

        int cerrados = await g.CerrarDePersonaAsync("ana");

        cerrados.Should().Be(2);
        g.Oyentes.Should().Be(1);
    }

    [Fact]
    public async Task CerrarInvitados_ConservaElDelPropietario()
    {
        GestorParesWebRtc g = Nuevo();
        await g.AbrirAsync("ana", "c", "o", false);
        await g.AbrirAsync("dueno", "c", "o", true);

        await g.CerrarInvitadosAsync();

        g.Oyentes.Should().Be(0);
        _fabrica.Creados[1].Cerrado.Should().BeFalse();
    }

    [Fact]
    public async Task DifundirAudio_LlegaATodosLosParesConectados()
    {
        GestorParesWebRtc g = Nuevo();
        await g.AbrirAsync("ana", "c", "o", false);
        await g.AbrirAsync("beto", "c", "o", false);

        g.DifundirAudio(new short[160], 8000);

        _fabrica.Creados.Should().OnlyContain(p => p.Audios == 1);
    }

    [Fact]
    public async Task AudioEntrante_SoloSePermiteAlTitularConPermiso()
    {
        GestorParesWebRtc g = Nuevo(3, actor => actor == "ana");
        await Task.CompletedTask;

        g.PermitirAudioEntrante("ana").Should().BeTrue();
        g.PermitirAudioEntrante("beto").Should().BeFalse();
        g.PermitirAudioEntrante(string.Empty).Should().BeFalse();
    }

    [Fact]
    public async Task AudioEntrante_PorDefectoNadieEnvia()
    {
        GestorParesWebRtc g = Nuevo();
        await Task.CompletedTask;

        g.PermitirAudioEntrante("ana").Should().BeFalse();
    }

    [Fact]
    public async Task Senalizacion_LosEventosDelParLlevanActorYConexion()
    {
        GestorParesWebRtc g = Nuevo();
        List<string> vistos = new();
        g.RespuestaSdpGenerada += (a, c, s) => vistos.Add($"{a}|{c}|{s}");
        g.CandidatoIceGenerado += (a, c, i) => vistos.Add($"{a}|{c}|{i.Candidato}");

        await g.AbrirAsync("ana", "c9", "o", false);

        vistos.Should().Contain("ana|c9|respuesta").And.Contain("ana|c9|cand");
    }

    [Fact]
    public async Task Candidato_SoloSeAceptaDeUnParAbierto()
    {
        GestorParesWebRtc g = Nuevo();
        await g.AbrirAsync("ana", "c", "o", false);

        (await g.ProcesarCandidatoAsync("ana", "c", "cand", "0", 0)).Should().BeTrue();
        (await g.ProcesarCandidatoAsync("beto", "c", "cand", "0", 0)).Should().BeFalse();
        (await g.ProcesarCandidatoAsync("ana", "c", new string('x', 5000), "0", 0)).Should().BeFalse();
    }

    [Theory]
    [InlineData(512, 3, 3)]
    [InlineData(128, 3, 2)]
    [InlineData(64, 3, 1)]
    [InlineData(10, 3, 1)]
    [InlineData(10_000, 3, 3)]
    [InlineData(10_000, 20, 20)]
    public void MaximoPorSubida_SeCalculaConLosKbitDelCodec(int subida, int tope, int esperado)
    {
        GestorParesWebRtc.MaximoPorSubida(subida, tope).Should().Be(esperado);
    }

    [Fact]
    public async Task Concurrencia_CienIntentosSimultaneos_NuncaSuperanElTope()
    {
        GestorParesWebRtc g = Nuevo(3);

        ResultadoPar[] r = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(() => g.AbrirAsync("u" + i, "c", "o", false))));

        r.Count(x => x.Exito).Should().Be(3);
        g.Oyentes.Should().Be(3);
    }
}

public sealed class EstacionCompartidaApiControllerTests : IDisposable
{
    private readonly EscenarioCasa _c = new();
    private readonly PropietarioEstacion _prop = new(EscenarioCasa.Dueno, true);
    private readonly EstacionCompartidaApiController _api;

    public EstacionCompartidaApiControllerTests()
    {
        _api = new EstacionCompartidaApiController(_c.Politica, _c.Arbitro, _c.Guardia, _c.Auditoria, _prop)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    public void Dispose() => _c.Dispose();

    [Fact]
    public async Task Aprobar_MarcaAlMiembroYLoAudita()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado));

        IActionResult r = _api.Aprobar("ana");

        r.Should().BeOfType<OkObjectResult>();
        _c.Politica.ObtenerMiembro("ana")!.PendienteAprobacionLocal.Should().BeFalse();
        _c.Auditoria.Ultimas(1).Single().UsuarioId.Should().Be("local");
        await Task.CompletedTask;
    }

    [Fact]
    public void Aprobar_AlguienDesconocido_Da404()
    {
        _c.Aplicar();

        _api.Aprobar("fantasma").Should().BeOfType<NotFoundObjectResult>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Aprobar_IdVacio_Da400(string id)
    {
        _api.Aprobar(id).Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public void Aprobar_IdGigante_Da400()
    {
        _api.Aprobar(new string('x', 200)).Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Bloquear_ExpulsaYImpideElAcceso()
    {
        await _c.InvitadoConTurnoAsync();

        await _api.Bloquear("ana");

        _c.Politica.Bloqueados.Should().Contain("ana");
        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Liberados.Should().Contain("web:ana");
    }

    [Fact]
    public async Task Retirar_QuitaLaAprobacionYElTurno()
    {
        await _c.InvitadoConTurnoAsync();

        await _api.Retirar("ana");

        _c.Arbitro.EsTitular("ana").Should().BeFalse();
        _c.Politica.ObtenerMiembro("ana")!.PendienteAprobacionLocal.Should().BeTrue();
    }

    [Fact]
    public void Desbloquear_QuitaElBloqueo()
    {
        _c.Aplicar(estricto: false, miembros: Politicas.Miembro("ana", RolEstacion.SoloEscucha));
        _c.Politica.Bloquear("ana");

        _api.Desbloquear("ana");

        _c.Politica.Bloqueados.Should().BeEmpty();
    }

    [Fact]
    public async Task Corte_LiberaElPttYExpulsaATodos_YSeLevanta()
    {
        await _c.InvitadoConTurnoAsync();

        await _api.Corte(new CorteLocalDto(true));

        _c.Politica.CorteLocalActivo.Should().BeTrue();
        _c.Arbitro.Estado.Titular.Should().BeNull();
        _c.Coordinador.Verify(x => x.LiberarRemotosAsync(It.IsAny<MotivoLiberacionPtt>(), It.IsAny<CancellationToken>()), Times.Once);

        await _api.Corte(new CorteLocalDto(false));
        _c.Politica.CorteLocalActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Corte_CuerpoNulo_Da400()
    {
        (await _api.Corte(null!)).Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Corte_CuandoSeOrdenaTardaMenosDe2Segundos()
    {
        await _c.InvitadoConTurnoAsync();
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();

        await _api.Corte(new CorteLocalDto(true));

        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Presencia_Registra()
    {
        _c.Aplicar();
        _c.Reloj.Avanzar(TimeSpan.FromMinutes(5));

        _api.Presencia();

        _c.Politica.PropietarioPresente(_c.Reloj.GetUtcNow()).Should().BeTrue();
    }

    [Fact]
    public async Task TomarYDevolverRadio_CambiaElTitular()
    {
        await _c.InvitadoConTurnoAsync();

        await _api.TomarRadio();
        _c.Arbitro.Estado.Titular.Should().Be(EscenarioCasa.Dueno);
        await _api.DevolverRadio();

        _c.Arbitro.EsTitular("ana").Should().BeTrue();
    }

    [Fact]
    public async Task Estado_ListaPendientesBloqueadosYTurno()
    {
        _c.Aplicar(miembros: Politicas.Miembro("ana", RolEstacion.Invitado));
        _c.Politica.Bloquear("otro");

        IActionResult r = _api.Estado();

        r.Should().BeOfType<OkObjectResult>();
        string json = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)r).Value);
        json.Should().Contain("ana").And.Contain("otro");
        await Task.CompletedTask;
    }

    [Fact]
    public void LosEndpointsQueCambianPrivilegiosOCortanExigenElTokenLocal()
    {
        string[] acciones = [nameof(EstacionCompartidaApiController.Aprobar), nameof(EstacionCompartidaApiController.Retirar), nameof(EstacionCompartidaApiController.Bloquear), nameof(EstacionCompartidaApiController.Desbloquear), nameof(EstacionCompartidaApiController.Corte), nameof(EstacionCompartidaApiController.TomarRadio), nameof(EstacionCompartidaApiController.DevolverRadio)];

        foreach (string accion in acciones)
        {
            typeof(EstacionCompartidaApiController).GetMethod(accion)!
                .GetCustomAttributes(typeof(RequiereTokenLocalAttribute), false).Should().NotBeEmpty($"{accion} cambia privilegios o corta");
        }
    }

    [Fact]
    public void ElControlador_ExigeLaCabeceraDelPanel()
    {
        typeof(EstacionCompartidaApiController).GetCustomAttributes(typeof(RequierePanelRigAttribute), false).Should().NotBeEmpty();
    }
}
