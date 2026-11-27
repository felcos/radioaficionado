using System.Text.RegularExpressions;
using System.Web;
using RadioAficionado.Compartido.Contratos;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Resultado de analizar el texto de una invitacion (codigo, enlace o contenido de un QR).</summary>
/// <param name="Valida">true si se obtuvo un codigo con formato correcto.</param>
/// <param name="Codigo">Codigo de la invitacion (vacio si no es valida).</param>
/// <param name="Servidor">Servidor del enlace, si el texto era un enlace (null si era el codigo solo).</param>
public sealed record InvitacionAnalizada(bool Valida, string Codigo, string? Servidor);

/// <summary>Analiza lo que el usuario pega o escanea: el codigo solo o el enlace de invitacion de la web (<c>.../EstacionCompartida/Unirse?codigo=...</c>).</summary>
public static partial class AnalizadorInvitacion
{
    /// <summary>Longitud maxima admitida del texto (un QR de invitacion cabe de sobra).</summary>
    public const int LongitudMaxima = 600;

    [GeneratedRegex("^[A-Za-z0-9_-]{8,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronCodigo();

    /// <summary>Extrae el codigo de una invitacion.</summary>
    /// <param name="texto">Codigo, enlace o contenido del QR.</param>
    /// <returns>Resultado del analisis.</returns>
    public static InvitacionAnalizada Analizar(string? texto)
    {
        InvitacionAnalizada invalida = new(false, string.Empty, null);
        string limpio = (texto ?? string.Empty).Trim();
        if (limpio.Length == 0 || limpio.Length > LongitudMaxima || limpio.Any(char.IsControl))
        {
            return invalida;
        }

        if (Uri.TryCreate(limpio, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            string? codigo = HttpUtility.ParseQueryString(uri.Query)["codigo"];
            return codigo is not null && PatronCodigo().IsMatch(codigo.Trim())
                ? new InvitacionAnalizada(true, codigo.Trim(), uri.Host.ToLowerInvariant())
                : invalida;
        }

        return PatronCodigo().IsMatch(limpio) ? new InvitacionAnalizada(true, limpio, null) : invalida;
    }
}

/// <summary>Estacion compartida a la que pertenece la cuenta, tal como la entrega el servidor al movil.</summary>
/// <param name="PropietarioId">Propietario de la estacion.</param>
/// <param name="IndicativoPropietario">Indicativo del propietario.</param>
/// <param name="Rol">Rol de la cuenta (Operador, Invitado, SoloEscucha, Personalizado).</param>
/// <param name="Estado">Estado del miembro (Pendiente, Activo, Suspendido...).</param>
/// <param name="Permisos">Permisos efectivos (nombres de PermisoEstacion).</param>
/// <param name="AvisoLegalVigente">false si falta aceptar la version vigente del aviso legal (sin ello no se puede transmitir).</param>
/// <param name="Disponible">true si la estacion de casa esta conectada.</param>
public sealed record EstacionMiembroDto(string PropietarioId, string IndicativoPropietario, string Rol, string Estado, IReadOnlyList<string> Permisos, bool AvisoLegalVigente, bool Disponible);

/// <summary>Solicitud para unirse con una invitacion.</summary>
/// <param name="Codigo">Codigo de la invitacion.</param>
/// <param name="AceptaAvisoLegal">true si acepta el aviso legal.</param>
/// <param name="AceptaReglas">true si acepta las reglas de la casa.</param>
/// <param name="Pais">Pais declarado (opcional).</param>
/// <param name="Nivel">Nivel de licencia declarado (opcional).</param>
public sealed record SolicitudUnirseEstacionDto(string Codigo, bool AceptaAvisoLegal, bool AceptaReglas, string? Pais = null, string? Nivel = null);

/// <summary>Resultado de unirse.</summary>
/// <param name="PropietarioId">Estacion a la que se unio.</param>
/// <param name="Rol">Rol concedido.</param>
/// <param name="Estado">Estado (Pendiente si el propietario debe aprobar).</param>
public sealed record ResultadoUnirseEstacionDto(string PropietarioId, string Rol, string Estado);

/// <summary>Operaciones del movil sobre la estacion compartida (API <c>api/movil/estacion/...</c>).</summary>
public interface IServicioEstacionMovil
{
    /// <summary>Lista las estaciones a las que pertenece la cuenta.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estaciones.</returns>
    Task<ResultadoApi<IReadOnlyList<EstacionMiembroDto>>> ListarMisAsync(CancellationToken ct = default);

    /// <summary>Se une a una estacion con una invitacion.</summary>
    /// <param name="solicitud">Solicitud.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoApi<ResultadoUnirseEstacionDto>> UnirseAsync(SolicitudUnirseEstacionDto solicitud, CancellationToken ct = default);

    /// <summary>Estado del turno y de la estacion.</summary>
    /// <param name="propietarioId">Estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    Task<ResultadoApi<EstadoEstacionDto>> ObtenerEstadoAsync(string propietarioId, CancellationToken ct = default);

    /// <summary>Pide el turno de transmision.</summary>
    /// <param name="propietarioId">Estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado tras la peticion.</returns>
    Task<ResultadoApi<EstadoEstacionDto>> PedirTurnoAsync(string propietarioId, CancellationToken ct = default);

    /// <summary>Libera el turno (o sale de la cola).</summary>
    /// <param name="propietarioId">Estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado tras la peticion.</returns>
    Task<ResultadoApi<EstadoEstacionDto>> LiberarTurnoAsync(string propietarioId, CancellationToken ct = default);
}

/// <summary>Implementacion sobre <see cref="IClienteApiMovil"/>.</summary>
public sealed class ServicioEstacionMovil : IServicioEstacionMovil
{
    private readonly IClienteApiMovil _api;

    /// <summary>Crea el servicio.</summary>
    /// <param name="api">Cliente de la API movil.</param>
    public ServicioEstacionMovil(IClienteApiMovil api) => _api = api ?? throw new ArgumentNullException(nameof(api));

    /// <inheritdoc />
    public Task<ResultadoApi<IReadOnlyList<EstacionMiembroDto>>> ListarMisAsync(CancellationToken ct = default)
        => _api.GetAsync<IReadOnlyList<EstacionMiembroDto>>("api/movil/estacion/mis", ct);

    /// <inheritdoc />
    public Task<ResultadoApi<ResultadoUnirseEstacionDto>> UnirseAsync(SolicitudUnirseEstacionDto solicitud, CancellationToken ct = default)
        => _api.PostAsync<ResultadoUnirseEstacionDto>("api/movil/estacion/unirse", solicitud, ct);

    /// <inheritdoc />
    public Task<ResultadoApi<EstadoEstacionDto>> ObtenerEstadoAsync(string propietarioId, CancellationToken ct = default)
        => _api.GetAsync<EstadoEstacionDto>(Ruta(propietarioId, "estado"), ct);

    /// <inheritdoc />
    public Task<ResultadoApi<EstadoEstacionDto>> PedirTurnoAsync(string propietarioId, CancellationToken ct = default)
        => _api.PostAsync<EstadoEstacionDto>(Ruta(propietarioId, "turno/pedir"), null, ct);

    /// <inheritdoc />
    public Task<ResultadoApi<EstadoEstacionDto>> LiberarTurnoAsync(string propietarioId, CancellationToken ct = default)
        => _api.PostAsync<EstadoEstacionDto>(Ruta(propietarioId, "turno/liberar"), null, ct);

    private static string Ruta(string propietarioId, string accion)
        => "api/movil/estacion/" + Uri.EscapeDataString(propietarioId ?? string.Empty) + "/" + accion;
}

/// <summary>Reglas puras de la estacion compartida para el movil (permisos y turno).</summary>
public static class ReglasEstacionMovil
{
    /// <summary>true si los permisos incluyen transmitir, el miembro esta activo y acepto el aviso legal vigente.</summary>
    /// <param name="estacion">Estacion.</param>
    /// <returns>true si puede pedir turno y transmitir.</returns>
    public static bool PuedeTransmitir(EstacionMiembroDto estacion)
    {
        ArgumentNullException.ThrowIfNull(estacion);
        return string.Equals(estacion.Estado, "Activo", StringComparison.OrdinalIgnoreCase)
            && estacion.AvisoLegalVigente
            && estacion.Permisos.Contains("Transmitir", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>true si la cuenta solo puede mirar (sin permiso de transmitir, de cambiar frecuencia ni de cambiar modo).</summary>
    /// <param name="estacion">Estacion.</param>
    /// <returns>true si es de solo lectura.</returns>
    public static bool SoloLectura(EstacionMiembroDto estacion)
    {
        ArgumentNullException.ThrowIfNull(estacion);
        return !PuedeTransmitir(estacion)
            && !estacion.Permisos.Contains("CambiarFrecuencia", StringComparer.OrdinalIgnoreCase)
            && !estacion.Permisos.Contains("CambiarModo", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Posicion de una persona respecto al turno.</summary>
    /// <param name="estado">Estado de la estacion.</param>
    /// <param name="usuarioId">Cuenta.</param>
    /// <returns>0 si tiene el turno, 1 o mas la posicion en la cola, -1 si no esta en el turno ni en la cola.</returns>
    public static int PosicionEnTurno(EstadoEstacionDto estado, string? usuarioId)
    {
        ArgumentNullException.ThrowIfNull(estado);
        if (string.IsNullOrEmpty(usuarioId))
        {
            return -1;
        }

        if (string.Equals(estado.Titular, usuarioId, StringComparison.Ordinal))
        {
            return 0;
        }

        for (int i = 0; i < estado.Cola.Count; i++)
        {
            if (string.Equals(estado.Cola[i], usuarioId, StringComparison.Ordinal))
            {
                return i + 1;
            }
        }

        return -1;
    }
}

/// <summary>Lector de codigos QR de la plataforma (camara). Sin camara el usuario pega el enlace o escribe el codigo.</summary>
public interface IEscanerQr
{
    /// <summary>true si la plataforma ofrece lectura de QR.</summary>
    bool Disponible { get; }

    /// <summary>Abre la camara y devuelve el texto del QR leido.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Texto o null si se cancelo.</returns>
    Task<string?> EscanearAsync(CancellationToken ct = default);
}

/// <summary>Lector de QR por defecto cuando el head de la plataforma no aporta uno.</summary>
public sealed class EscanerQrNoDisponible : IEscanerQr
{
    /// <inheritdoc />
    public bool Disponible => false;

    /// <inheritdoc />
    public Task<string?> EscanearAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
}

/// <summary>Textos de error de la API traducidos (compartidos por las pantallas que hablan con el servidor).</summary>
public static class ErroresApiMovil
{
    /// <summary>Texto de un estado de error de la API.</summary>
    /// <param name="textos">Textos.</param>
    /// <param name="estado">Estado.</param>
    /// <param name="espera">Espera sugerida (429).</param>
    /// <returns>Texto traducido.</returns>
    public static string Texto(TextosMovil textos, EstadoApi estado, int espera = 0) => estado switch
    {
        EstadoApi.SinSesion => textos["api.error.sinSesion"],
        EstadoApi.NoDisponible => textos["api.error.noDisponible"],
        EstadoApi.SinPermiso => textos["api.error.sinPermiso"],
        EstadoApi.NoEncontrado => textos["api.error.noEncontrado"],
        EstadoApi.Conflicto => textos["api.error.conflicto"],
        EstadoApi.Caducada => textos["api.error.caducada"],
        EstadoApi.Limitado => textos.Formato("api.error.limitado", Math.Max(1, espera)),
        EstadoApi.Red => textos["api.error.red"],
        _ => textos["api.error.generico"]
    };
}
