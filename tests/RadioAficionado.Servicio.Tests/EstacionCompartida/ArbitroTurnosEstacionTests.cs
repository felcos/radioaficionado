using FluentAssertions;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Servicio.EstacionCompartida;
using Xunit;

namespace RadioAficionado.Servicio.Tests.Estaciones;

/// <summary>Reloj controlado a mano.</summary>
public sealed class RelojManual : TimeProvider
{
    private long _ticks;
    private readonly DateTimeOffset _inicio = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    public override DateTimeOffset GetUtcNow() => _inicio.AddTicks(Interlocked.Read(ref _ticks));

    public void Avanzar(TimeSpan t) => Interlocked.Add(ref _ticks, t.Ticks);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Inerte();

    private sealed class Inerte : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Elegibilidad controlable.</summary>
public sealed class ElegibilidadFalsa : IElegibilidadTurno
{
    private readonly object _bloqueo = new();
    private readonly Dictionary<string, string> _rechazados = new();

    public bool Presente { get; set; } = true;

    public string? Reserva { get; set; }

    public bool TodosElegibles { get; set; } = true;

    public void Rechazar(string actor, string motivo)
    {
        lock (_bloqueo)
        {
            _rechazados[actor] = motivo;
        }
    }

    public void Permitir(string actor)
    {
        lock (_bloqueo)
        {
            _rechazados.Remove(actor);
        }
    }

    public ElegibilidadTurno Evaluar(string actorId, DateTimeOffset ahora)
    {
        lock (_bloqueo)
        {
            if (_rechazados.TryGetValue(actorId, out string? m))
            {
                return ElegibilidadTurno.No(m);
            }
        }

        if (!Presente)
        {
            return ElegibilidadTurno.No("propietario_ausente");
        }

        return TodosElegibles ? ElegibilidadTurno.Si : ElegibilidadTurno.No("sin_permiso");
    }

    public string? TitularDeReservaVigente(DateTimeOffset ahora) => Reserva;

    public bool PropietarioPresente(DateTimeOffset ahora) => Presente;
}

public class ArbitroTurnosEstacionTests
{
    private const string Dueno = "dueno";

    private readonly RelojManual _reloj = new();
    private readonly ElegibilidadFalsa _eleg = new();
    private readonly List<string> _ptt = new();
    private readonly List<CambioTurno> _cambios = new();
    private readonly ArbitroTurnosEstacion _arbitro;
    private TimeSpan _turnoMax = TimeSpan.FromMinutes(10);
    private TimeSpan _inactividad = TimeSpan.FromSeconds(60);

    public ArbitroTurnosEstacionTests()
    {
        _arbitro = new ArbitroTurnosEstacion(
            () => Dueno,
            _eleg,
            (actor, ct) =>
            {
                lock (_ptt)
                {
                    _ptt.Add(actor);
                }

                return Task.CompletedTask;
            },
            () => (_turnoMax, _inactividad),
            _reloj);
        _arbitro.TurnoCambiado += (_, c) =>
        {
            lock (_cambios)
            {
                _cambios.Add(c);
            }
        };
    }

    [Fact]
    public async Task Pedir_ConElTurnoLibre_LoConcedeConElTiempoMaximo()
    {
        RespuestaTurno r = await _arbitro.PedirAsync("ana");

        r.Resultado.Should().Be(ResultadoTurno.Concedido);
        r.TiempoMaximoSegundos.Should().Be(600);
        _arbitro.EsTitular("ana").Should().BeTrue();
    }

    [Fact]
    public async Task Pedir_ConElTurnoOcupado_EntraEnColaConSuPosicion()
    {
        await _arbitro.PedirAsync("ana");

        RespuestaTurno beto = await _arbitro.PedirAsync("beto");
        RespuestaTurno carla = await _arbitro.PedirAsync("carla");

        beto.Resultado.Should().Be(ResultadoTurno.EnCola);
        beto.Posicion.Should().Be(1);
        beto.CodigoHttp.Should().Be(409);
        carla.Posicion.Should().Be(2);
        _arbitro.EsTitular("beto").Should().BeFalse();
    }

    [Fact]
    public async Task Pedir_DosVecesElTitular_NoAmpliaElTiempo()
    {
        await _arbitro.PedirAsync("ana");
        _reloj.Avanzar(TimeSpan.FromMinutes(5));

        RespuestaTurno r = await _arbitro.PedirAsync("ana");

        r.Resultado.Should().Be(ResultadoTurno.YaEsTitular);
        _arbitro.Estado.TurnoCaducaEn.Should().Be(_reloj.GetUtcNow().AddMinutes(5));
    }

    [Fact]
    public async Task Pedir_DosVecesEnCola_NoDuplicaLaPosicion()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");

        RespuestaTurno r = await _arbitro.PedirAsync("beto");

        r.Posicion.Should().Be(1);
        _arbitro.Estado.Cola.Should().Equal("beto");
    }

    [Fact]
    public async Task Liberar_ElTitular_PasaAlSiguienteYSueltaElPtt()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");

        await _arbitro.LiberarAsync("ana");

        _arbitro.EsTitular("beto").Should().BeTrue();
        _ptt.Should().Equal("ana");
        _cambios.Should().Contain(c => c.ActorId == "ana" && !c.Concedido && c.Motivo == MotivoFinTurno.Voluntario);
        _cambios.Should().Contain(c => c.ActorId == "beto" && c.Concedido);
    }

    [Fact]
    public async Task Liberar_UnoDeLaCola_SaleDeLaColaSinAfectarAlTitular()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");

        await _arbitro.LiberarAsync("beto");

        _arbitro.Estado.Cola.Should().BeEmpty();
        _arbitro.EsTitular("ana").Should().BeTrue();
        _ptt.Should().BeEmpty();
    }

    [Theory]
    [InlineData("cuota_agotada", 429, ResultadoTurno.Rechazado)]
    [InlineData("sin_permiso", 403, ResultadoTurno.Rechazado)]
    [InlineData("fuera_de_franja", 403, ResultadoTurno.Rechazado)]
    [InlineData("licencia_caducada", 403, ResultadoTurno.Rechazado)]
    [InlineData("propietario_ausente", 503, ResultadoTurno.NoDisponible)]
    [InlineData("corte_activo", 503, ResultadoTurno.NoDisponible)]
    [InlineData("estacion_no_disponible", 503, ResultadoTurno.NoDisponible)]
    public async Task Pedir_SiNoEsElegible_SeRechazaConElMotivo(string motivo, int http, ResultadoTurno esperado)
    {
        _eleg.Rechazar("ana", motivo);

        RespuestaTurno r = await _arbitro.PedirAsync("ana");

        r.Resultado.Should().Be(esperado);
        r.Motivo.Should().Be(motivo);
        r.CodigoHttp.Should().Be(http);
        _arbitro.Estado.Titular.Should().BeNull();
    }

    [Fact]
    public async Task Propietario_TomaLaRadio_SuspendeAlTitularYEsteQuedaPrimeroDeLaCola()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");

        RespuestaTurno r = await _arbitro.PedirAsync(Dueno);

        r.Resultado.Should().Be(ResultadoTurno.Concedido);
        _arbitro.Estado.Titular.Should().Be(Dueno);
        _arbitro.Estado.Suspendido.Should().BeTrue();
        _arbitro.Estado.Cola.Should().Equal("ana", "beto");
        _ptt.Should().Equal("ana");
        _cambios.Should().Contain(c => c.ActorId == "ana" && c.Motivo == MotivoFinTurno.PropietarioTomaRadio);
    }

    [Fact]
    public async Task Propietario_MientrasTieneLaRadio_NadieMasLaObtiene()
    {
        await _arbitro.PedirAsync(Dueno);

        RespuestaTurno r = await _arbitro.PedirAsync("ana");

        r.Resultado.Should().Be(ResultadoTurno.EnCola);
        r.Motivo.Should().Be("propietario_en_control");
    }

    [Fact]
    public async Task Propietario_Devuelve_LaRadioYSeReanudaElSuspendido()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync(Dueno);

        await _arbitro.LiberarAsync(Dueno);

        _arbitro.EsTitular("ana").Should().BeTrue();
        _arbitro.Estado.Suspendido.Should().BeFalse();
    }

    [Fact]
    public async Task Propietario_NoTieneTiempoMaximoNiInactividad()
    {
        await _arbitro.PedirAsync(Dueno);
        _reloj.Avanzar(TimeSpan.FromHours(3));

        await _arbitro.ProcesarTemporizadoresAsync();

        _arbitro.Estado.Titular.Should().Be(Dueno);
    }

    [Fact]
    public async Task Tick_TiempoMaximo_TerminaElTurnoYPasaAlSiguiente()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");
        for (int i = 0; i < 11; i++)
        {
            _reloj.Avanzar(TimeSpan.FromMinutes(1));
            _arbitro.RegistrarActividad("ana");
        }

        await _arbitro.ProcesarTemporizadoresAsync();

        _cambios.Should().Contain(c => c.ActorId == "ana" && c.Motivo == MotivoFinTurno.TiempoMaximo);
        _arbitro.EsTitular("beto").Should().BeTrue();
        _ptt.Should().Contain("ana");
    }

    [Fact]
    public async Task Tick_Inactividad_TerminaElTurno()
    {
        await _arbitro.PedirAsync("ana");
        _reloj.Avanzar(TimeSpan.FromSeconds(61));

        await _arbitro.ProcesarTemporizadoresAsync();

        _cambios.Should().Contain(c => c.ActorId == "ana" && c.Motivo == MotivoFinTurno.Inactividad);
        _arbitro.Estado.Titular.Should().BeNull();
    }

    [Fact]
    public async Task Tick_LaActividadReiniciaLaInactividad()
    {
        await _arbitro.PedirAsync("ana");
        _reloj.Avanzar(TimeSpan.FromSeconds(50));
        _arbitro.RegistrarActividad("ana");
        _reloj.Avanzar(TimeSpan.FromSeconds(50));

        await _arbitro.ProcesarTemporizadoresAsync();

        _arbitro.EsTitular("ana").Should().BeTrue();
    }

    [Fact]
    public async Task Tick_CuotaAgotadaMidTurno_TerminaConSuMotivo()
    {
        await _arbitro.PedirAsync("ana");
        _eleg.Rechazar("ana", "cuota_agotada");

        await _arbitro.ProcesarTemporizadoresAsync();

        _cambios.Should().Contain(c => c.ActorId == "ana" && c.Motivo == MotivoFinTurno.CuotaAgotada);
        _ptt.Should().Contain("ana");
    }

    [Fact]
    public async Task Tick_PropietarioAusente_SuspendeAlTitularSinSacarDeLaCola()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");
        _eleg.Presente = false;

        await _arbitro.ProcesarTemporizadoresAsync();

        _cambios.Should().Contain(c => c.ActorId == "ana" && c.Motivo == MotivoFinTurno.PropietarioAusente);
        _arbitro.Estado.Titular.Should().BeNull("no se conceden turnos nuevos");
        _arbitro.Estado.Cola.Should().Equal("beto");

        _eleg.Presente = true;
        await _arbitro.ProcesarTemporizadoresAsync();
        _arbitro.EsTitular("beto").Should().BeTrue();
    }

    [Fact]
    public async Task Tick_UnoDeLaColaPierdeElPermisoParaSiempre_SaleDeLaCola()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");
        _eleg.Rechazar("beto", "sin_permiso");

        await _arbitro.ProcesarTemporizadoresAsync();

        _arbitro.Estado.Cola.Should().BeEmpty();
    }

    [Fact]
    public async Task Ceder_ElTitularPasaElTurnoSinPasarPorLaCola()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");

        RespuestaTurno r = await _arbitro.CederAsync("ana", "carla");

        r.Resultado.Should().Be(ResultadoTurno.Concedido);
        _arbitro.EsTitular("carla").Should().BeTrue();
        _arbitro.Estado.Cola.Should().Equal("beto");
        _cambios.Should().Contain(c => c.ActorId == "ana" && c.Motivo == MotivoFinTurno.Cedido);
        _ptt.Should().Equal("ana");
    }

    [Fact]
    public async Task Ceder_SiNoEresTitular_SeRechaza()
    {
        await _arbitro.PedirAsync("ana");

        (await _arbitro.CederAsync("beto", "carla")).Motivo.Should().Be("no_es_titular");
    }

    [Fact]
    public async Task Ceder_AAlguienQueNoCumpleSusLimites_SeRechazaYElTitularLoConserva()
    {
        await _arbitro.PedirAsync("ana");
        _eleg.Rechazar("carla", "fuera_de_franja");

        RespuestaTurno r = await _arbitro.CederAsync("ana", "carla");

        r.Resultado.Should().Be(ResultadoTurno.Rechazado);
        _arbitro.EsTitular("ana").Should().BeTrue();
    }

    [Fact]
    public async Task Ceder_AlPropietario_SeRechaza()
    {
        await _arbitro.PedirAsync("ana");

        (await _arbitro.CederAsync("ana", Dueno)).Motivo.Should().Be("destino_invalido");
    }

    [Fact]
    public async Task Expulsar_ElTitular_LiberaElPttYPromueveAlSiguiente()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");

        await _arbitro.ExpulsarAsync("ana", MotivoFinTurno.Expulsado);

        _ptt.Should().Equal("ana");
        _arbitro.EsTitular("beto").Should().BeTrue();
    }

    [Fact]
    public async Task Expulsar_UnoDeLaCola_LoQuitaDeLaCola()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");

        await _arbitro.ExpulsarAsync("beto", MotivoFinTurno.Expulsado);

        _arbitro.Estado.Cola.Should().BeEmpty();
        _arbitro.EsTitular("ana").Should().BeTrue();
    }

    [Fact]
    public async Task ExpulsarATodos_VaciaLaColaYSueltaElPtt()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");
        await _arbitro.PedirAsync("carla");

        await _arbitro.ExpulsarATodosAsync(MotivoFinTurno.Corte);

        _arbitro.Estado.Titular.Should().BeNull();
        _arbitro.Estado.Cola.Should().BeEmpty();
        _ptt.Should().Equal("ana");
    }

    [Fact]
    public async Task ExpulsarATodos_NoQuitaElTurnoAlPropietario()
    {
        await _arbitro.PedirAsync(Dueno);

        await _arbitro.ExpulsarATodosAsync(MotivoFinTurno.Corte);

        _arbitro.Estado.Titular.Should().Be(Dueno);
    }

    [Fact]
    public async Task Reserva_ElTitularDeLaReservaTienePrioridadSobreLaCola()
    {
        await _arbitro.PedirAsync("ana");
        await _arbitro.PedirAsync("beto");
        await _arbitro.PedirAsync("carla");
        _eleg.Reserva = "carla";

        await _arbitro.LiberarAsync("ana");

        _arbitro.EsTitular("carla").Should().BeTrue();
    }

    [Fact]
    public async Task Reserva_SiNoEsTuFranjaAunqueEsteLibre_EntrasEnColaYTrasLaGraciaPasasTu()
    {
        _eleg.Reserva = "carla";

        RespuestaTurno r = await _arbitro.PedirAsync("beto");
        _reloj.Avanzar(ArbitroTurnosEstacion.GraciaDeReserva + TimeSpan.FromSeconds(1));
        await _arbitro.ProcesarTemporizadoresAsync();

        r.Resultado.Should().Be(ResultadoTurno.EnCola);
        r.Motivo.Should().Be("reservado");
        _arbitro.EsTitular("beto").Should().BeTrue();
    }

    [Fact]
    public async Task Reserva_ElPropietarioTienePrioridadSobreLaReserva()
    {
        _eleg.Reserva = "carla";
        await _arbitro.PedirAsync("carla");

        await _arbitro.PedirAsync(Dueno);

        _arbitro.Estado.Titular.Should().Be(Dueno);
    }

    [Fact]
    public async Task Estado_IndicaLaCaducidadDelTurno()
    {
        await _arbitro.PedirAsync("ana");

        _arbitro.Estado.TurnoCaducaEn.Should().Be(_reloj.GetUtcNow().AddMinutes(10));
    }

    [Fact]
    public async Task Evento_UnManejadorPuedeVolverAlArbitroSinBloquearse()
    {
        await _arbitro.PedirAsync("ana");
        _arbitro.TurnoCambiado += (_, c) =>
        {
            if (!c.Concedido)
            {
                _arbitro.PedirAsync("beto").GetAwaiter().GetResult();
            }
        };

        Task t = _arbitro.LiberarAsync("ana");
        Task ganador = await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(5)));

        ganador.Should().Be(t);
        _arbitro.EsTitular("beto").Should().BeTrue();
    }

    [Fact]
    public async Task Pedir_ActorVacio_Lanza()
    {
        Func<Task> f = () => _arbitro.PedirAsync(" ");

        await f.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Concurrencia_MilIntentosDeMilPersonas_SoloUnoObtieneElTurno()
    {
        RespuestaTurno[] r = await Task.WhenAll(Enumerable.Range(0, 1000).Select(i => Task.Run(() => _arbitro.PedirAsync("u" + i))));

        r.Count(x => x.Resultado == ResultadoTurno.Concedido).Should().Be(1);
        r.Count(x => x.Resultado == ResultadoTurno.EnCola).Should().Be(999);
        _arbitro.Estado.Cola.Should().HaveCount(999).And.OnlyHaveUniqueItems();
        Enumerable.Range(0, 1000).Count(i => _arbitro.EsTitular("u" + i)).Should().Be(1);
    }

    [Fact]
    public async Task Concurrencia_LaMismaPersonaMilVeces_UnaConcedidaYElRestoYaEsTitular()
    {
        RespuestaTurno[] r = await Task.WhenAll(Enumerable.Range(0, 1000).Select(_ => Task.Run(() => _arbitro.PedirAsync("ana"))));

        r.Count(x => x.Resultado == ResultadoTurno.Concedido).Should().Be(1);
        r.Count(x => x.Resultado == ResultadoTurno.YaEsTitular).Should().Be(999);
        _arbitro.Estado.Cola.Should().BeEmpty();
    }

    [Fact]
    public async Task Concurrencia_PedirYLiberarMezclados_NuncaHayDosTitularesAlaVez()
    {
        int violaciones = 0;
        _arbitro.TurnoCambiado += (_, _) =>
        {
            int titulares = Enumerable.Range(0, 40).Count(i => _arbitro.EsTitular("u" + i));
            if (titulares > 1)
            {
                Interlocked.Increment(ref violaciones);
            }
        };

        await Task.WhenAll(Enumerable.Range(0, 400).Select(i => Task.Run(async () =>
        {
            string actor = "u" + (i % 40);
            await _arbitro.PedirAsync(actor);
            if (i % 3 == 0)
            {
                await _arbitro.LiberarAsync(actor);
            }
        })));

        violaciones.Should().Be(0);
        Enumerable.Range(0, 40).Count(i => _arbitro.EsTitular("u" + i)).Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task Concurrencia_CadaConcesionVaSeguidaDeUnaSolaLiberacionDePttDelAnterior()
    {
        for (int i = 0; i < 50; i++)
        {
            await _arbitro.PedirAsync("u" + i);
        }

        for (int i = 0; i < 50; i++)
        {
            string? titular = _arbitro.Estado.Titular;
            titular.Should().Be("u" + i);
            await _arbitro.LiberarAsync(titular!);
        }

        _ptt.Should().HaveCount(50).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Liberar_TitularYSimultaneamenteOtrosPidenElTurno_SiempreHayUnSoloSiguiente()
    {
        await _arbitro.PedirAsync("ana");

        await Task.WhenAll(
            Task.Run(() => _arbitro.LiberarAsync("ana")),
            Task.Run(() => _arbitro.PedirAsync("beto")),
            Task.Run(() => _arbitro.PedirAsync("carla")));

        Enumerable.Range(0, 1).Count(_ => _arbitro.EsTitular("beto") ^ _arbitro.EsTitular("carla")).Should().Be(1);
    }
}
