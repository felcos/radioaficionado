using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Tests.Estaciones;

/// <summary>Reloj controlable para las pruebas.</summary>
public sealed class RelojFalso : TimeProvider
{
    private DateTimeOffset _ahora;

    public RelojFalso(DateTimeOffset? inicio = null)
    {
        _ahora = inicio ?? new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
    }

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Avanzar(TimeSpan t) => _ahora += t;
}

/// <summary>Notificador que anota las llamadas.</summary>
public sealed class NotificadorGrabador : INotificadorEstacion
{
    public List<PoliticaEstacionDto> Politicas { get; } = new();

    public List<(string Propietario, string Usuario, string Codigo)> Expulsiones { get; } = new();

    public List<(string Propietario, bool Activo)> Cortes { get; } = new();

    public List<(string Propietario, string Codigo)> Avisos { get; } = new();

    public Task PoliticaCambiadaAsync(string propietarioId, PoliticaEstacionDto politica, CancellationToken ct = default)
    {
        lock (Politicas)
        {
            Politicas.Add(politica);
        }

        return Task.CompletedTask;
    }

    public Task ExpulsarAsync(string propietarioId, string usuarioId, string codigo, CancellationToken ct = default)
    {
        lock (Expulsiones)
        {
            Expulsiones.Add((propietarioId, usuarioId, codigo));
        }

        return Task.CompletedTask;
    }

    public Task CorteAsync(string propietarioId, bool activo, CancellationToken ct = default)
    {
        lock (Cortes)
        {
            Cortes.Add((propietarioId, activo));
        }

        return Task.CompletedTask;
    }

    public Task AvisarPropietarioAsync(string propietarioId, string codigo, IReadOnlyDictionary<string, string>? datos = null, CancellationToken ct = default)
    {
        lock (Avisos)
        {
            Avisos.Add((propietarioId, codigo));
        }

        return Task.CompletedTask;
    }
}

public sealed class UsuariosFalsos : IProveedorDatosUsuarioEstacion
{
    public Task<DatosUsuarioEstacion?> ObtenerAsync(string usuarioId, CancellationToken ct = default)
        => Task.FromResult<DatosUsuarioEstacion?>(new DatosUsuarioEstacion("EA" + Math.Abs(usuarioId.GetHashCode() % 9) + "ABC", 1));
}

/// <summary>Escenario completo con repositorio en memoria.</summary>
public sealed class EscenarioEstacion
{
    public EscenarioEstacion()
    {
        Repositorio = new RepositorioEstacionMemoria();
        Reloj = new RelojFalso();
        Registro = new ServicioRegistroActividad(Repositorio);
        Notificador = new NotificadorGrabador();
        Servicio = new ServicioEstacionCompartida(Repositorio, Registro, Notificador, new UsuariosFalsos(), Reloj);
        Reservas = new ServicioReservas(Repositorio, Servicio, Registro, Reloj);
    }

    public RepositorioEstacionMemoria Repositorio { get; }

    public RelojFalso Reloj { get; }

    public ServicioRegistroActividad Registro { get; }

    public NotificadorGrabador Notificador { get; }

    public ServicioEstacionCompartida Servicio { get; }

    public ServicioReservas Reservas { get; }

    public static DeclaracionMiembro Declaracion(NivelLicencia? nivel = NivelLicencia.Basico, DateOnly? caduca = null)
        => new("ES", nivel, caduca, true, true, AvisosLegales.VersionActual);

    /// <summary>Estacion habilitada de "dueno" lista para invitar.</summary>
    public async Task<string> HabilitadaAsync(string propietario = "dueno")
    {
        ResultadoEstacion r = await Servicio.HabilitarAsync(propietario, true, AvisosLegales.VersionActual);
        if (!r.Exito)
        {
            throw new InvalidOperationException(r.Codigo);
        }

        return propietario;
    }

    /// <summary>Crea una invitacion y devuelve el codigo.</summary>
    public async Task<(InvitacionEstacion Invitacion, string Codigo)> InvitacionAsync(string propietario, RolEstacion rol, int usos = 1, LimitesOperador? limites = null, TimeSpan? caducidad = null)
    {
        ResultadoEstacion<InvitacionCreada> r = await Servicio.CrearInvitacionAsync(propietario, new SolicitudInvitacion(rol, Usos: usos, Limites: limites, Caducidad: caducidad));
        if (!r.Exito)
        {
            throw new InvalidOperationException(r.Codigo);
        }

        return (r.Valor!.Invitacion, r.Valor.Codigo);
    }

    /// <summary>Un miembro ya dentro (acepta una invitacion nueva).</summary>
    public async Task<MiembroEstacion> MiembroAsync(string propietario, string usuario, RolEstacion rol, NivelLicencia? nivel = NivelLicencia.Basico)
    {
        (_, string codigo) = await InvitacionAsync(propietario, rol);
        ResultadoEstacion<MiembroEstacion> r = await Servicio.AceptarInvitacionAsync(usuario, codigo, Declaracion(nivel));
        if (!r.Exito)
        {
            throw new InvalidOperationException(r.Codigo);
        }

        return r.Valor!;
    }
}
