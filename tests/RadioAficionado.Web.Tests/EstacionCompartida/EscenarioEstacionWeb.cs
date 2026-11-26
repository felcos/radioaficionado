using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Data;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Estaciones;

/// <summary>Reloj controlado a mano.</summary>
public sealed class RelojEstacion : TimeProvider
{
    private DateTimeOffset _ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Avanzar(TimeSpan t) => _ahora += t;
}

/// <summary>Notificador que anota las llamadas.</summary>
public sealed class NotificadorAnotador : INotificadorEstacion
{
    public List<PoliticaEstacionDto> Politicas { get; } = new();

    public List<(string Usuario, string Codigo)> Expulsiones { get; } = new();

    public List<bool> Cortes { get; } = new();

    public List<string> Avisos { get; } = new();

    public Task PoliticaCambiadaAsync(string propietarioId, PoliticaEstacionDto politica, CancellationToken ct = default)
    {
        Politicas.Add(politica);
        return Task.CompletedTask;
    }

    public Task ExpulsarAsync(string propietarioId, string usuarioId, string codigo, CancellationToken ct = default)
    {
        Expulsiones.Add((usuarioId, codigo));
        return Task.CompletedTask;
    }

    public Task CorteAsync(string propietarioId, bool activo, CancellationToken ct = default)
    {
        Cortes.Add(activo);
        return Task.CompletedTask;
    }

    public Task AvisarPropietarioAsync(string propietarioId, string codigo, IReadOnlyDictionary<string, string>? datos = null, CancellationToken ct = default)
    {
        Avisos.Add(codigo);
        return Task.CompletedTask;
    }
}

/// <summary>Usuarios de pruebas con indicativo fijo por identificador.</summary>
public sealed class UsuariosEstacionFalsos : IProveedorDatosUsuarioEstacion
{
    public Task<DatosUsuarioEstacion?> ObtenerAsync(string usuarioId, CancellationToken ct = default)
        => Task.FromResult<DatosUsuarioEstacion?>(new DatosUsuarioEstacion("EA" + (Math.Abs(usuarioId.GetHashCode()) % 9) + "ABC", 1));
}

/// <summary>Escenario con la base de datos de identidad en memoria y los servicios reales de la estacion compartida.</summary>
public sealed class EscenarioEstacionWeb : IAsyncDisposable
{
    public EscenarioEstacionWeb()
    {
        DbContextOptions<ContextoIdentidadRadioAficionado> opciones = new DbContextOptionsBuilder<ContextoIdentidadRadioAficionado>()
            .UseInMemoryDatabase("estacion_" + Guid.NewGuid().ToString("N"))
            .Options;
        Contexto = new ContextoIdentidadRadioAficionado(opciones);
        Repositorio = new RepositorioEstacionCompartidaEf(Contexto);
        Reloj = new RelojEstacion();
        Registro = new ServicioRegistroActividad(Repositorio);
        Notificador = new NotificadorAnotador();
        Servicio = new ServicioEstacionCompartida(Repositorio, Registro, Notificador, new UsuariosEstacionFalsos(), Reloj);
        Reservas = new ServicioReservas(Repositorio, Servicio, Registro, Reloj);
    }

    public ContextoIdentidadRadioAficionado Contexto { get; }

    public RepositorioEstacionCompartidaEf Repositorio { get; }

    public RelojEstacion Reloj { get; }

    public ServicioRegistroActividad Registro { get; }

    public NotificadorAnotador Notificador { get; }

    public ServicioEstacionCompartida Servicio { get; }

    public ServicioReservas Reservas { get; }

    public static DeclaracionMiembro Declaracion(NivelLicencia? nivel = NivelLicencia.Basico)
        => new("ES", nivel, null, true, true, AvisosLegales.VersionActual);

    public async Task<string> HabilitadaAsync(string propietario = "dueno")
    {
        ResultadoEstacion r = await Servicio.HabilitarAsync(propietario, true, AvisosLegales.VersionActual);
        if (!r.Exito)
        {
            throw new InvalidOperationException(r.Codigo);
        }

        return propietario;
    }

    public async Task<MiembroEstacion> MiembroAsync(string propietario, string usuario, RolEstacion rol, bool aprobadoEnCasa = true)
    {
        ResultadoEstacion<InvitacionCreada> inv = await Servicio.CrearInvitacionAsync(propietario, new SolicitudInvitacion(rol, Usos: 5));
        ResultadoEstacion<MiembroEstacion> r = await Servicio.AceptarInvitacionAsync(usuario, inv.Valor!.Codigo, Declaracion());
        if (!r.Exito)
        {
            throw new InvalidOperationException(r.Codigo);
        }

        if (aprobadoEnCasa && r.Valor!.Estado == EstadoMiembro.Pendiente)
        {
            await Servicio.AprobarMiembroLocalAsync(propietario, usuario);
        }

        return r.Valor!;
    }

    public async ValueTask DisposeAsync() => await Contexto.DisposeAsync();
}
