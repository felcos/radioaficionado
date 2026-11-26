using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadioAficionado.Dominio.Estaciones;

namespace RadioAficionado.Aplicacion.Estaciones;

/// <summary>Reserva de franjas de operacion por miembro, con aviso de solapes y prioridad en la cola para quien tiene la franja.</summary>
public sealed class ServicioReservas
{
    /// <summary>Duracion maxima de una reserva.</summary>
    public static readonly TimeSpan DuracionMaxima = TimeSpan.FromHours(4);

    /// <summary>Antelacion maxima con la que se puede reservar.</summary>
    public static readonly TimeSpan AntelacionMaxima = TimeSpan.FromDays(30);

    private readonly IRepositorioEstacionCompartida _repositorio;
    private readonly ServicioEstacionCompartida _estacion;
    private readonly IRegistroActividadEstacion _registro;
    private readonly TimeProvider _reloj;
    private static readonly SemaphoreSlim _bloqueo = new(1, 1);

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="estacion">Servicio de estacion (autorizacion y politica).</param>
    /// <param name="registro">Registro de actividad.</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    public ServicioReservas(IRepositorioEstacionCompartida repositorio, ServicioEstacionCompartida estacion, IRegistroActividadEstacion registro, TimeProvider? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Reserva una franja. Rechaza (409) si se solapa con otra e indica el conflicto.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="usuarioId">Persona que reserva (propietario o miembro activo que puede transmitir).</param>
    /// <param name="inicio">Inicio.</param>
    /// <param name="fin">Fin.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Reserva creada o el motivo del rechazo.</returns>
    public async Task<ResultadoEstacion<ReservaEstacion>> ReservarAsync(string propietarioId, string usuarioId, DateTimeOffset inicio, DateTimeOffset fin, CancellationToken ct = default)
    {
        AutorizacionEstacion? auth = await _estacion.AutorizarAsync(propietarioId, usuarioId, ct).ConfigureAwait(false);
        if (auth is null)
        {
            return ResultadoEstacion<ReservaEstacion>.Fallo(404, "no_encontrado");
        }

        if (!auth.EstacionDisponible || !auth.Puede(PermisoEstacion.Transmitir))
        {
            return ResultadoEstacion<ReservaEstacion>.Fallo(403, "no_autorizado");
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        if (fin <= inicio || fin - inicio > DuracionMaxima || inicio < ahora.AddMinutes(-1) || inicio > ahora + AntelacionMaxima)
        {
            return ResultadoEstacion<ReservaEstacion>.Fallo(400, "reserva_invalida");
        }

        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            IReadOnlyList<ReservaEstacion> solapadas = await _repositorio.ListarReservasAsync(auth.EstacionId, inicio, fin, ct).ConfigureAwait(false);
            ReservaEstacion? conflicto = solapadas.FirstOrDefault(r => r.SeSolapaCon(inicio, fin));
            if (conflicto is not null)
            {
                return ResultadoEstacion<ReservaEstacion>.Fallo(409, "reserva_solapada", $"{conflicto.Inicio:O}|{conflicto.Fin:O}");
            }

            ReservaEstacion reserva = new() { EstacionId = auth.EstacionId, UsuarioId = usuarioId, Inicio = inicio, Fin = fin };
            await _repositorio.AgregarReservaAsync(reserva, ct).ConfigureAwait(false);
            await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await _registro.AnotarAsync(auth.EstacionId, new EventoActividad(TipoEventoEstacion.ReservaCreada, usuarioId, ahora, Detalle: new Dictionary<string, string> { ["inicio"] = inicio.ToString("O"), ["fin"] = fin.ToString("O") }), ct).ConfigureAwait(false);
            await _estacion.SincronizarPoliticaAsync(propietarioId, ct).ConfigureAwait(false);
            return ResultadoEstacion<ReservaEstacion>.Ok(reserva);
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <summary>Cancela una reserva propia (el propietario puede cancelar cualquiera).</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="usuarioId">Persona que cancela.</param>
    /// <param name="reservaId">Reserva.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> CancelarAsync(string propietarioId, string usuarioId, Guid reservaId, CancellationToken ct = default)
    {
        AutorizacionEstacion? auth = await _estacion.AutorizarAsync(propietarioId, usuarioId, ct).ConfigureAwait(false);
        if (auth is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        IReadOnlyList<ReservaEstacion> todas = await _repositorio.ListarReservasAsync(auth.EstacionId, ahora.AddYears(-1), ahora + AntelacionMaxima, ct).ConfigureAwait(false);
        ReservaEstacion? reserva = todas.FirstOrDefault(r => r.Id == reservaId);
        if (reserva is null || (!auth.EsPropietario && !string.Equals(reserva.UsuarioId, usuarioId, StringComparison.Ordinal)))
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        await _repositorio.EliminarReservaAsync(reserva, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _registro.AnotarAsync(auth.EstacionId, new EventoActividad(TipoEventoEstacion.ReservaCancelada, usuarioId, ahora), ct).ConfigureAwait(false);
        await _estacion.SincronizarPoliticaAsync(propietarioId, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>Reservas proximas (el propietario ve todas; un miembro solo las suyas).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Reservas.</returns>
    public async Task<IReadOnlyList<ReservaEstacion>> ListarAsync(string propietarioId, string usuarioId, CancellationToken ct = default)
    {
        AutorizacionEstacion? auth = await _estacion.AutorizarAsync(propietarioId, usuarioId, ct).ConfigureAwait(false);
        if (auth is null)
        {
            return [];
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        IReadOnlyList<ReservaEstacion> todas = await _repositorio.ListarReservasAsync(auth.EstacionId, ahora.AddHours(-1), ahora + AntelacionMaxima, ct).ConfigureAwait(false);
        return auth.EsPropietario ? todas : todas.Where(r => string.Equals(r.UsuarioId, usuarioId, StringComparison.Ordinal)).ToList();
    }

    /// <summary>Reservas que empiezan en los proximos minutos (para recordar a la persona antes de empezar).</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="antelacion">Ventana de aviso.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Reservas que empiezan dentro de la ventana.</returns>
    public async Task<IReadOnlyList<ReservaEstacion>> ProximasAAvisarAsync(Guid estacionId, TimeSpan antelacion, CancellationToken ct = default)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        IReadOnlyList<ReservaEstacion> reservas = await _repositorio.ListarReservasAsync(estacionId, ahora, ahora + antelacion, ct).ConfigureAwait(false);
        return reservas.Where(r => r.Inicio >= ahora && r.Inicio <= ahora + antelacion).ToList();
    }
}

/// <summary>Registro en DI de los servicios de la estacion compartida de la capa de Aplicacion.</summary>
public static class ConfiguracionEstacionCompartida
{
    /// <summary>Registra los servicios de la estacion compartida (el repositorio, el notificador y el proveedor de usuarios los pone la Web).</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarEstacionCompartidaAplicacion(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.TryAddSingleton(TimeProvider.System);
        servicios.TryAddSingleton<INotificadorEstacion, NotificadorEstacionNulo>();
        servicios.TryAddScoped<ServicioRegistroActividad>();
        servicios.TryAddScoped<IRegistroActividadEstacion>(sp => sp.GetRequiredService<ServicioRegistroActividad>());
        servicios.TryAddScoped<ServicioEstacionCompartida>();
        servicios.TryAddScoped<ServicioReservas>();
        return servicios;
    }
}
