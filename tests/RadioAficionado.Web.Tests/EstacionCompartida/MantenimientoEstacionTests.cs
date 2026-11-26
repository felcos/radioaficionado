using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Servicios;
using Xunit;

namespace RadioAficionado.Web.Tests.Estaciones;

public sealed class MantenimientoEstacionTests : IAsyncDisposable
{
    private readonly EscenarioEstacionWeb _e = new();

    public ValueTask DisposeAsync() => _e.DisposeAsync();

    private ServicioMantenimientoEstacion Crear()
    {
        ServiceCollection servicios = new();
        servicios.AddScoped<IRepositorioEstacionCompartida>(_ => _e.Repositorio);
        servicios.AddScoped(_ => _e.Servicio);
        servicios.AddScoped(_ => _e.Registro);
        return new ServicioMantenimientoEstacion(servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _e.Reloj, NullLogger<ServicioMantenimientoEstacion>.Instance);
    }

    [Fact]
    public async Task Ejecutar_UnaLicenciaDeclaradaCaducadaSuspendeAlMiembro()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));
        await _e.Servicio.AceptarInvitacionAsync("ana", inv.Valor!.Codigo, new DeclaracionMiembro("ES", NivelLicencia.Basico, new DateOnly(2026, 11, 26), true, true, AvisosLegales.VersionActual));
        _e.Reloj.Avanzar(TimeSpan.FromDays(3));

        int cambios = await Crear().EjecutarAsync();

        cambios.Should().Be(1);
        (await _e.Servicio.AutorizarAsync("dueno", "ana"))!.Estado.Should().Be(EstadoMiembro.Suspendido);
        _e.Notificador.Expulsiones.Should().Contain(x => x.Usuario == "ana" && x.Codigo == "licencia_caducada");
    }

    [Fact]
    public async Task Ejecutar_AplicaLaRetencionDelRegistroSinRomperLaCadena()
    {
        Guid id = (await _e.Servicio.ObtenerOCrearAsync("dueno")).Id;
        for (int i = 0; i < 6; i++)
        {
            await _e.Registro.AnotarAsync(id, new EventoActividad(TipoEventoEstacion.OrdenAceptada, "dueno", _e.Reloj.GetUtcNow().AddDays(-700 + (i * 10))));
        }

        await _e.HabilitadaAsync();
        await Crear().EjecutarAsync();

        (await _e.Registro.VerificarIntegridadAsync(id)).Integra.Should().BeTrue();
        (await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Should().NotContain(x => x.Fecha < _e.Reloj.GetUtcNow().AddDays(-365) && x.Tipo == TipoEventoEstacion.OrdenAceptada);
    }

    [Fact]
    public async Task Ejecutar_SinEstaciones_NoHaceNada()
    {
        (await Crear().EjecutarAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Ejecutar_UnaEstacionNoImpideElMantenimientoDeLasDemas()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno2", new SolicitudInvitacion(RolEstacion.SoloEscucha));
        await _e.Servicio.AceptarInvitacionAsync("ana", inv.Valor!.Codigo, new DeclaracionMiembro("ES", NivelLicencia.Basico, new DateOnly(2026, 11, 26), true, true, AvisosLegales.VersionActual));
        _e.Reloj.Avanzar(TimeSpan.FromDays(2));

        (await Crear().EjecutarAsync()).Should().Be(1);
    }
}
