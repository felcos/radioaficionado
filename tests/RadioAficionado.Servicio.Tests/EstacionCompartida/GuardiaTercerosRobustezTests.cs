using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Servicio.EstacionCompartida;
using RadioAficionado.Servicio.Remoto;
using Xunit;

namespace RadioAficionado.Servicio.Tests.Estaciones;

/// <summary>Regresiones de la revision de codigo 2026-11-26: M-3 (indicativo ficticio) y M-1 (cuota consumida sin haber transmitido).</summary>
public sealed class GuardiaTercerosRobustezTests : IDisposable
{
    private readonly EscenarioCasa _c = new();

    public void Dispose() => _c.Dispose();

    [Fact]
    public async Task Ptt_MiembroSinIndicativo_FallaCerradoConLicenciaNoComprobada()
    {
        // Arrange
        await _c.InvitadoConTurnoAsync();
        _c.Aplicar(true, false, true, Politicas.Miembro("ana") with { Indicativo = string.Empty });

        // Act
        ResultadoGuardia r = await _c.EnviarAsync(TipoComandoRig.CambiarPtt, "ana", ("valor", "true"));

        // Assert
        r.Respuesta.Should().NotBeNull();
        r.Respuesta!.CodigoHttp.Should().Be(403);
        r.Respuesta.CodigoMensaje.Should().Be("licencia_no_comprobada");
    }

    [Fact]
    public void Contadores_UnaTransmisionHuerfanaQueNadieCerro_NoAgotaLaCuotaParaSiempre()
    {
        // Arrange
        RelojManual reloj = new();
        ContadoresCuotaEstacion c = new(null, reloj);
        c.IniciarTransmision("ana");

        // Act
        reloj.Avanzar(TimeSpan.FromMinutes(30));
        double consumido = c.SegundosTransmitidos("ana", PeriodoCuota.Dia, TimeZoneInfo.Utc);

        // Assert
        consumido.Should().Be(0, "el PTT nunca se concedio: la anotacion huerfana se descarta pasado el tope");
    }

    [Fact]
    public void Contadores_UnaTransmisionRealDentroDelTope_SigueContandoEnVivo()
    {
        // Arrange
        RelojManual reloj = new();
        ContadoresCuotaEstacion c = new(null, reloj);
        c.IniciarTransmision("ana");

        // Act
        reloj.Avanzar(TimeSpan.FromSeconds(120));

        // Assert
        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, TimeZoneInfo.Utc).Should().Be(120);
    }

    [Fact]
    public void Contadores_FinalizarUnaTransmisionMuyLarga_SoloSumaElTope()
    {
        // Arrange
        RelojManual reloj = new();
        ContadoresCuotaEstacion c = new(null, reloj);
        c.IniciarTransmision("ana");
        reloj.Avanzar(TimeSpan.FromHours(1));

        // Act
        c.FinalizarTransmision("ana", TimeZoneInfo.Utc);

        // Assert
        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, TimeZoneInfo.Utc).Should().Be(ContadoresCuotaEstacion.DuracionMaximaTransmisionViva.TotalSeconds);
    }

    [Fact]
    public void Contadores_UnaNuevaTransmisionSustituyeALaHuerfana()
    {
        // Arrange
        RelojManual reloj = new();
        ContadoresCuotaEstacion c = new(null, reloj);
        c.IniciarTransmision("ana");
        reloj.Avanzar(TimeSpan.FromMinutes(10));

        // Act
        c.IniciarTransmision("ana");
        reloj.Avanzar(TimeSpan.FromSeconds(30));

        // Assert
        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, TimeZoneInfo.Utc).Should().Be(30);
    }
}
