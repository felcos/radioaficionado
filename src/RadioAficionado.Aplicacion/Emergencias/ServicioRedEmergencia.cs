using System.Globalization;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>Datos para abrir una sesion de red.</summary>
/// <param name="Nombre">Nombre de la red.</param>
/// <param name="Canal">Frecuencia o canal.</param>
/// <param name="Modo">Modo.</param>
/// <param name="EstacionControl">Estacion de control.</param>
/// <param name="Incidente">Incidente (vacio: el nombre de la red).</param>
public sealed record DatosSesionRed(string Nombre, string Canal, string Modo, string EstacionControl, string? Incidente);

/// <summary>Datos de un check-in.</summary>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="Lugar">Lugar.</param>
/// <param name="Estado">Estado.</param>
/// <param name="TraeTrafico">Si trae trafico.</param>
/// <param name="Notas">Notas.</param>
public sealed record DatosCheckIn(string Indicativo, string? Nombre, string? Lugar, EstadoCheckInRed Estado, bool TraeTrafico, string? Notas);

/// <summary>Resultado de registrar un check-in.</summary>
/// <param name="CheckIn">Registro guardado.</param>
/// <param name="EsNuevo">True si la estacion no estaba ya en la sesion.</param>
/// <param name="PropuestaLogbook">Propuesta de contacto del logbook (solo si la opcion esta activa), pendiente de confirmar o descartar.</param>
public sealed record ResultadoCheckIn(CheckInRed CheckIn, bool EsNuevo, PropuestaContactoLogbook? PropuestaLogbook);

/// <summary>Resumen al cerrar una sesion.</summary>
/// <param name="Sesion">Sesion cerrada.</param>
/// <param name="Estadisticas">Numero de estaciones y mensajes.</param>
public sealed record ResumenSesionCerrada(SesionRed Sesion, EstadisticasSesionRed Estadisticas);

/// <summary>Sesiones de red de emergencia: check-ins, anotaciones de trafico, estadisticas, registro de comunicaciones derivado (ICS-309) y propuesta de contactos para el logbook.</summary>
public sealed class ServicioRedEmergencia
{
    private readonly IRepositorioEmergencias _repositorio;
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly IRegistradorContactoEmergencia? _registrador;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="registrador">Registrador de contactos del logbook (opcional).</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioRedEmergencia(IRepositorioEmergencias repositorio, IConfiguracionEmergencias configuracion, IRegistradorContactoEmergencia? registrador = null, TimeProvider? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _registrador = registrador;
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Abre una sesion de red. Solo puede haber una abierta a la vez por tipo (real o ejercicio).</summary>
    /// <param name="datos">Datos de la red.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion abierta.</returns>
    public async Task<SesionRed> AbrirAsync(DatosSesionRed datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (string.IsNullOrWhiteSpace(datos.Nombre) || datos.Nombre.Trim().Length > 120)
        {
            throw new ErrorEmergenciasException("nombre_invalido", "El nombre de la red es obligatorio (maximo 120 caracteres).");
        }

        bool ejercicio = _configuracion.Actual.ModoEjercicioActivo;
        if (await ObtenerAbiertaAsync(ejercicio, ct).ConfigureAwait(false) is not null)
        {
            throw new ErrorEmergenciasException("sesion_abierta", "Ya hay una sesion de red abierta: cierrela antes de abrir otra.");
        }

        SesionRed sesion = new()
        {
            Nombre = datos.Nombre.Trim(),
            Canal = Limitar(datos.Canal, 80),
            Modo = Limitar(datos.Modo, 40),
            EstacionControl = Limitar(datos.EstacionControl, 20).ToUpperInvariant(),
            Incidente = string.IsNullOrWhiteSpace(datos.Incidente) ? datos.Nombre.Trim() : Limitar(datos.Incidente, 120),
            Inicio = _reloj.GetUtcNow(),
            Ejercicio = ejercicio
        };
        await _repositorio.GuardarSesionAsync(sesion, ct).ConfigureAwait(false);
        return sesion;
    }

    /// <summary>Cierra la sesion: registra la hora de fin y devuelve el resumen.</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen.</returns>
    public async Task<ResumenSesionCerrada> CerrarAsync(Guid sesionId, CancellationToken ct = default)
    {
        SesionRed sesion = await ObtenerOFalloAsync(sesionId, ct).ConfigureAwait(false);
        if (sesion.Fin is not null)
        {
            throw new ErrorEmergenciasException("sesion_cerrada", "La sesion ya estaba cerrada.");
        }

        sesion.Fin = _reloj.GetUtcNow();
        await _repositorio.GuardarSesionAsync(sesion, ct).ConfigureAwait(false);
        return new ResumenSesionCerrada(sesion, await EstadisticasAsync(sesionId, ct).ConfigureAwait(false));
    }

    /// <summary>Sesion abierta del tipo indicado, si la hay.</summary>
    /// <param name="ejercicio">Ejercicio (true) o real (false).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion o nula.</returns>
    public async Task<SesionRed?> ObtenerAbiertaAsync(bool ejercicio, CancellationToken ct = default)
    {
        return (await _repositorio.ListarSesionesAsync(ejercicio, ct).ConfigureAwait(false)).FirstOrDefault(s => s.Fin is null);
    }

    /// <summary>Lista las sesiones.</summary>
    /// <param name="ejercicio">Filtro de ejercicio, o nulo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesiones.</returns>
    public Task<IReadOnlyList<SesionRed>> ListarAsync(bool? ejercicio, CancellationToken ct = default) => _repositorio.ListarSesionesAsync(ejercicio, ct);

    /// <summary>Obtiene una sesion.</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion o nula.</returns>
    public Task<SesionRed?> ObtenerAsync(Guid sesionId, CancellationToken ct = default) => _repositorio.ObtenerSesionAsync(sesionId, ct);

    /// <summary>Registra un check-in. Si el indicativo ya estaba en la sesion, actualiza su registro y conserva el historial de horas.</summary>
    /// <param name="sesionId">Sesion abierta.</param>
    /// <param name="datos">Datos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoCheckIn> RegistrarCheckInAsync(Guid sesionId, DatosCheckIn datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        SesionRed sesion = await ObtenerOFalloAsync(sesionId, ct).ConfigureAwait(false);
        if (sesion.Fin is not null)
        {
            throw new ErrorEmergenciasException("sesion_cerrada", "La sesion esta cerrada.");
        }

        string indicativo = (datos.Indicativo ?? string.Empty).Trim().ToUpperInvariant();
        if (!ValidadorMensajeEmergencia.EsIndicativo(indicativo))
        {
            throw new ErrorEmergenciasException("indicativo_invalido", "El indicativo no es valido.");
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        CheckInRed checkIn = new()
        {
            SesionId = sesionId,
            Indicativo = indicativo,
            Nombre = Limitar(datos.Nombre, 120),
            Lugar = Limitar(datos.Lugar, 200),
            Notas = Limitar(datos.Notas, 1000),
            Estado = datos.Estado,
            TraeTrafico = datos.TraeTrafico,
            Hora = ahora
        };
        (CheckInRed guardado, bool esNuevo) = await _repositorio.GuardarCheckInAsync(checkIn, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        PropuestaContactoLogbook? propuesta = _configuracion.Actual.CheckInsEnLogbook && !sesion.Ejercicio
            ? new PropuestaContactoLogbook(indicativo, sesion.Canal, sesion.Modo, ahora)
            : null;
        return new ResultadoCheckIn(guardado, esNuevo, propuesta);
    }

    /// <summary>Confirma una propuesta de contacto del logbook.</summary>
    /// <param name="propuesta">Propuesta confirmada.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Cadena vacia si se registro; si no, el codigo del motivo.</returns>
    public async Task<string> ConfirmarContactoLogbookAsync(PropuestaContactoLogbook propuesta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(propuesta);
        if (!_configuracion.Actual.CheckInsEnLogbook)
        {
            return "opcion_desactivada";
        }

        if (_registrador is null)
        {
            return "logbook_no_disponible";
        }

        return await _registrador.RegistrarAsync(propuesta, ct).ConfigureAwait(false);
    }

    /// <summary>Lista los check-ins de una sesion.</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Check-ins.</returns>
    public Task<IReadOnlyList<CheckInRed>> ListarCheckInsAsync(Guid sesionId, CancellationToken ct = default) => _repositorio.ListarCheckInsAsync(sesionId, ct);

    /// <summary>Anota trafico en la sesion.</summary>
    /// <param name="sesionId">Sesion abierta.</param>
    /// <param name="descripcion">Descripcion.</param>
    /// <param name="mensajeId">Mensaje relacionado, si lo hay.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Anotacion guardada.</returns>
    public async Task<EntradaTrafico> AnotarTraficoAsync(Guid sesionId, string descripcion, Guid? mensajeId = null, CancellationToken ct = default)
    {
        SesionRed sesion = await ObtenerOFalloAsync(sesionId, ct).ConfigureAwait(false);
        if (sesion.Fin is not null)
        {
            throw new ErrorEmergenciasException("sesion_cerrada", "La sesion esta cerrada.");
        }

        if (string.IsNullOrWhiteSpace(descripcion))
        {
            throw new ErrorEmergenciasException("descripcion_obligatoria", "La descripcion es obligatoria.");
        }

        EntradaTrafico entrada = new() { SesionId = sesionId, Descripcion = Limitar(descripcion, 2000), MensajeId = mensajeId, Hora = _reloj.GetUtcNow() };
        await _repositorio.AgregarTraficoAsync(entrada, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        return entrada;
    }

    /// <summary>Lista las anotaciones de una sesion.</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Anotaciones.</returns>
    public Task<IReadOnlyList<EntradaTrafico>> ListarTraficoAsync(Guid sesionId, CancellationToken ct = default) => _repositorio.ListarTraficoAsync(sesionId, ct);

    /// <summary>Estadisticas de una sesion (estaciones, mensajes, duracion).</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estadisticas.</returns>
    public async Task<EstadisticasSesionRed> EstadisticasAsync(Guid sesionId, CancellationToken ct = default)
    {
        SesionRed sesion = await ObtenerOFalloAsync(sesionId, ct).ConfigureAwait(false);
        IReadOnlyList<CheckInRed> checkIns = await _repositorio.ListarCheckInsAsync(sesionId, ct).ConfigureAwait(false);
        IReadOnlyList<EntradaTrafico> trafico = await _repositorio.ListarTraficoAsync(sesionId, ct).ConfigureAwait(false);
        IReadOnlyList<ResumenMensajeEmergencia> mensajes = await _repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia { SesionId = sesionId, Tomar = 500 }, ct).ConfigureAwait(false);
        DateTimeOffset fin = sesion.Fin ?? _reloj.GetUtcNow();
        return new EstadisticasSesionRed(
            checkIns.Count,
            checkIns.Count(c => c.TraeTrafico),
            mensajes.Count(m => m.Direccion == DireccionMensaje.Saliente),
            mensajes.Count(m => m.Direccion == DireccionMensaje.Entrante),
            mensajes.Count(m => m.Direccion == DireccionMensaje.Saliente && m.Estado == EstadoMensajeEmergencia.Entregado),
            trafico.Count,
            fin > sesion.Inicio ? fin - sesion.Inicio : TimeSpan.Zero);
    }

    /// <summary>Genera el registro de comunicaciones (ICS-309) de una sesion: mensajes, check-ins y anotaciones en orden de hora.</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="idioma">Idioma de las descripciones.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Lineas en orden de hora.</returns>
    public async Task<IReadOnlyList<LineaRegistroComunicaciones>> GenerarRegistroComunicacionesAsync(Guid sesionId, string idioma, CancellationToken ct = default)
    {
        await ObtenerOFalloAsync(sesionId, ct).ConfigureAwait(false);
        bool ingles = (idioma ?? "es").StartsWith("en", StringComparison.OrdinalIgnoreCase);
        List<LineaRegistroComunicaciones> lineas = new();
        foreach (CheckInRed c in await _repositorio.ListarCheckInsAsync(sesionId, ct).ConfigureAwait(false))
        {
            foreach (DateTimeOffset hora in c.HistorialHoras.Count > 0 ? c.HistorialHoras : new List<DateTimeOffset> { c.Hora })
            {
                lineas.Add(new LineaRegistroComunicaciones(hora, "checkin", (ingles ? "Check-in " : "Check-in ") + c.Indicativo + (c.TraeTrafico ? (ingles ? " (has traffic)" : " (trae trafico)") : string.Empty), c.Indicativo));
            }
        }

        foreach (EntradaTrafico t in await _repositorio.ListarTraficoAsync(sesionId, ct).ConfigureAwait(false))
        {
            lineas.Add(new LineaRegistroComunicaciones(t.Hora, "trafico", t.Descripcion, string.Empty));
        }

        IReadOnlyList<ResumenMensajeEmergencia> mensajes = await _repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia { SesionId = sesionId, Tomar = 500 }, ct).ConfigureAwait(false);
        foreach (ResumenMensajeEmergencia m in mensajes)
        {
            string sentido = m.Direccion == DireccionMensaje.Saliente ? (ingles ? "Sent" : "Enviado") : (ingles ? "Received" : "Recibido");
            lineas.Add(new LineaRegistroComunicaciones(m.Actualizado, "mensaje", $"{sentido} {m.FormularioCodigo} #{m.Numero} ({m.Estado})", m.Numero));
        }

        return lineas.OrderBy(l => l.Hora).ThenBy(l => l.Tipo, StringComparer.Ordinal).ToList();
    }

    private async Task<SesionRed> ObtenerOFalloAsync(Guid sesionId, CancellationToken ct)
    {
        return await _repositorio.ObtenerSesionAsync(sesionId, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Sesion no encontrada.");
    }

    private static string Limitar(string? texto, int maximo)
    {
        string limpio = (texto ?? string.Empty).Trim();
        return limpio.Length > maximo ? limpio[..maximo] : limpio;
    }

    /// <summary>Formatea una hora UTC para los registros (<c>yyyy-MM-dd HH:mm</c> UTC).</summary>
    /// <param name="hora">Hora.</param>
    /// <returns>Texto.</returns>
    public static string FormatearHora(DateTimeOffset hora) => hora.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
}
