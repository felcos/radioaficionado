using RadioAficionado.Dominio.Alertas;
using RadioAficionado.Dominio.Movil;

namespace RadioAficionado.Dominio.ServiciosLinea;

/// <summary>Canales de entrega de una alerta.</summary>
[Flags]
public enum CanalAlerta
{
    /// <summary>Ninguno.</summary>
    Ninguno = 0,

    /// <summary>Aviso en pantalla.</summary>
    Pantalla = 1,

    /// <summary>Sonido.</summary>
    Sonido = 2,

    /// <summary>Notificacion del escritorio.</summary>
    Escritorio = 4,

    /// <summary>Push al movil.</summary>
    Movil = 8,

    /// <summary>Webhook generico.</summary>
    Webhook = 16
}

/// <summary>Regla de alerta ampliada (por entidad, banda, modo, indicativo, parque, cumbre, isla, prefijo o concurso proximo). Las reglas antiguas de <c>ReglaAlerta</c> siguen en su servicio.</summary>
public sealed class ReglaNotificacion
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Tipo de condicion.</summary>
    public TipoAlerta Tipo { get; set; }

    /// <summary>Banda (por ejemplo "20m"), opcional.</summary>
    public string? Banda { get; set; }

    /// <summary>Modo, opcional.</summary>
    public string? Modo { get; set; }

    /// <summary>Indicativo o fragmento, opcional.</summary>
    public string? Indicativo { get; set; }

    /// <summary>Referencia concreta (parque, cumbre o isla), opcional.</summary>
    public string? Referencia { get; set; }

    /// <summary>Prefijo, opcional.</summary>
    public string? Prefijo { get; set; }

    /// <summary>Canales de entrega.</summary>
    public CanalAlerta Canales { get; set; } = CanalAlerta.Pantalla | CanalAlerta.Sonido;

    /// <summary>Activa.</summary>
    public bool Activa { get; set; } = true;
}

/// <summary>Evento a notificar.</summary>
/// <param name="Regla">Regla que lo origina.</param>
/// <param name="Titulo">Titulo.</param>
/// <param name="Mensaje">Mensaje.</param>
/// <param name="Indicativo">Indicativo (no se envia en modo minimo).</param>
/// <param name="FrecuenciaHz">Frecuencia (no se envia en modo minimo).</param>
/// <param name="Hora">Hora UTC.</param>
public sealed record EventoNotificacion(ReglaNotificacion Regla, string Titulo, string Mensaje, string? Indicativo, long? FrecuenciaHz, DateTimeOffset Hora);

/// <summary>Un canal de entrega concreto.</summary>
public interface INotificador
{
    /// <summary>Canal que atiende.</summary>
    CanalAlerta Canal { get; }

    /// <summary>Entrega un evento.</summary>
    /// <param name="evento">Evento (ya reducido si procede).</param>
    /// <param name="contenidoMinimo">true si no debe incluir indicativos ni frecuencias.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si se entrego.</returns>
    Task<bool> NotificarAsync(EventoNotificacion evento, bool contenidoMinimo, CancellationToken ct = default);
}

/// <summary>Destino push de un dispositivo registrado.</summary>
/// <param name="Plataforma">android o ios.</param>
/// <param name="TokenPush">Identificador del proveedor en claro.</param>
public sealed record DestinoPush(string Plataforma, string TokenPush);

/// <summary>Origen de los dispositivos push registrados (en la Web: <c>dispositivos_movil</c>, definido por el PRP de movil).</summary>
public interface IOrigenDispositivosPush
{
    /// <summary>Destinos activos de un usuario (revocados excluidos).</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Destinos.</returns>
    Task<IReadOnlyList<DestinoPush>> ObtenerDestinosAsync(string usuarioId, CancellationToken ct = default);
}

/// <summary>Emisor de alertas hacia el movil desde la estacion (por el tunel a la Web).</summary>
public interface IEmisorAlertaMovil
{
    /// <summary>true si la estacion esta conectada a la Web y puede entregar.</summary>
    bool Conectado { get; }

    /// <summary>Entrega la alerta a la Web para que la envie al proveedor push.</summary>
    /// <param name="notificacion">Contenido ya reducido si procede.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos a los que se envio (0 si no hay ninguno registrado).</returns>
    Task<int> EnviarAsync(NotificacionPush notificacion, CancellationToken ct = default);
}
