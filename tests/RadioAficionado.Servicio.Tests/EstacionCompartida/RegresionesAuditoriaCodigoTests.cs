using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Servicio.EstacionCompartida;
using Xunit;

namespace RadioAficionado.Servicio.Tests.Estaciones;

/// <summary>
/// Regresiones de la auditoria de codigo 2026-11-26: M-1 (la cuota de un tercero solo corre cuando el PTT se concede de verdad)
/// y M-4 (el turno terminado se notifica aunque se cancele durante la liberacion del PTT).
/// </summary>
public sealed class RegresionesAuditoriaCodigoTests
{
    private static readonly LimitesOperador _cuotaDeUnMinuto = LimitesOperador.SinRestricciones with { Cuotas = new CuotasOperador(TransmisionMinutosDia: 1) };

    // ------------------------------------------------------------------ M-1

    [Fact]
    public async Task Ptt_OrdenAceptadaPeroPttNoConcedido_NoConsumeCuotaNiAnotaInicioDeTransmision()
    {
        // Arrange
        using EscenarioCasa c = new();
        await c.InvitadoConTurnoAsync(limites: _cuotaDeUnMinuto);

        // Act: la orden se acepta (el guardia no ha hablado con el coordinador) y pasa mas de la cuota sin que nadie transmita.
        ResultadoGuardia r = await c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"));
        c.Reloj.Avanzar(TimeSpan.FromSeconds(90));

        // Assert
        r.Respuesta.Should().BeNull("la orden se acepta y sigue su camino hacia el coordinador");
        c.Contadores.PrimeraAgotada("ana", _cuotaDeUnMinuto.Cuotas, TimeZoneInfo.Utc).Should().BeNull();
        c.Registro.Eventos.Should().NotContain(e => e.Tipo == TipoEventoEstacion.TransmisionInicio);
    }

    [Fact]
    public async Task Ptt_ConcedidoDeVerdad_EmpiezaAContarLaCuotaYAnotaElInicioConLosDatosDeLaRadio()
    {
        // Arrange
        using EscenarioCasa c = new();
        await c.InvitadoConTurnoAsync(limites: _cuotaDeUnMinuto);
        await c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"));

        // Act
        c.Coordinador.Raise(x => x.PttConcedido += null, c.Coordinador.Object, new ConcesionPtt(GuardiaTerceros.ClientePtt("ana")));
        c.Reloj.Avanzar(TimeSpan.FromSeconds(61));

        // Assert
        c.Contadores.PrimeraAgotada("ana", _cuotaDeUnMinuto.Cuotas, TimeZoneInfo.Utc).Should().NotBeNull();
        EventoActividad e = c.Registro.Eventos.Single(x => x.Tipo == TipoEventoEstacion.TransmisionInicio);
        e.FrecuenciaHz.Should().Be(7_048_000);
        e.Modo.Should().Be("FT8");
        e.PotenciaW.Should().Be(10);
    }

    [Theory]
    [InlineData("interno")]
    [InlineData("local:pantalla")]
    [InlineData("movil:ana")]
    [InlineData("web:dueno")]
    [InlineData("web:")]
    public async Task Ptt_ConcedidoAUnClienteQueNoEsUnTercero_NoCuentaCuota(string cliente)
    {
        // Arrange
        using EscenarioCasa c = new();
        await c.InvitadoConTurnoAsync(limites: _cuotaDeUnMinuto);

        // Act
        c.Guardia.AlConcederseElPtt(null, new ConcesionPtt(cliente));
        c.Reloj.Avanzar(TimeSpan.FromSeconds(61));

        // Assert
        c.Contadores.PrimeraAgotada("ana", _cuotaDeUnMinuto.Cuotas, TimeZoneInfo.Utc).Should().BeNull();
        c.Registro.Eventos.Should().NotContain(e => e.Tipo == TipoEventoEstacion.TransmisionInicio);
    }

    [Fact]
    public async Task Ptt_LaMitigacionDe210sSigueSiendoRedDeSeguridadSiNadieCierraLaAnotacion()
    {
        // Arrange
        using EscenarioCasa c = new();
        CuotasOperador cuotas = new(TransmisionMinutosDia: 5);
        await c.InvitadoConTurnoAsync(limites: LimitesOperador.SinRestricciones with { Cuotas = cuotas });
        c.Guardia.AlConcederseElPtt(null, new ConcesionPtt(GuardiaTerceros.ClientePtt("ana")));

        // Act: nadie libera nunca (por ejemplo, se perdio el evento): pasada la duracion maxima viva deja de contar.
        c.Reloj.Avanzar(ContadoresCuotaEstacion.DuracionMaximaTransmisionViva + TimeSpan.FromSeconds(30));

        // Assert
        c.Contadores.PrimeraAgotada("ana", cuotas, TimeZoneInfo.Utc).Should().BeNull();
    }

    // ------------------------------------------------------------------ M-4

    [Fact]
    public async Task TerminarTurno_ElLlamanteCancelaDuranteLaLiberacionDelPtt_SeNotificaElTurnoTerminadoYSeReintentaLaLiberacion()
    {
        // Arrange
        RelojManual reloj = new();
        ElegibilidadFalsa eleg = new();
        List<CambioTurno> cambios = [];
        List<CancellationToken> liberaciones = [];
        using CancellationTokenSource llamante = new();
        ArbitroTurnosEstacion arbitro = new(
            () => "dueno",
            eleg,
            (actor, ct) =>
            {
                liberaciones.Add(ct);
                if (liberaciones.Count == 1)
                {
                    llamante.Cancel();
                    ct.ThrowIfCancellationRequested();
                }

                return Task.CompletedTask;
            },
            () => (TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(60)),
            reloj);
        arbitro.TurnoCambiado += (_, cambio) => cambios.Add(cambio);
        await arbitro.PedirAsync("ana");
        cambios.Clear();

        // Act
        await arbitro.ExpulsarAsync("ana", MotivoFinTurno.Voluntario, llamante.Token);

        // Assert
        cambios.Should().ContainSingle(x => x.ActorId == "ana" && !x.Concedido, "el turno terminado se notifica aunque se cancelara");
        liberaciones.Should().HaveCount(2);
        liberaciones[1].CanBeCanceled.Should().BeFalse("el segundo intento no usa el token cancelado del llamante");
        arbitro.EsTitular("ana").Should().BeFalse();
    }
}
