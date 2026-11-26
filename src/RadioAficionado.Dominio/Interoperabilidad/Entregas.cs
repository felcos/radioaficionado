namespace RadioAficionado.Dominio.Interoperabilidad;

/// <summary>Destino externo de entrega de contactos.</summary>
public enum DestinoEntrega
{
    /// <summary>Instancia de Wavelog o Cloudlog.</summary>
    Wavelog,

    /// <summary>Mensaje UDP de N1MM Logger+.</summary>
    N1mm,

    /// <summary>ADIF por UDP (mensaje de contacto en ADIF de WSJT-X).</summary>
    AdifUdp
}

/// <summary>Estado de entrega de un contacto a un destino.</summary>
public enum EstadoEntrega
{
    /// <summary>Pendiente de enviar o de reintentar.</summary>
    Pendiente,

    /// <summary>Entregado.</summary>
    Enviado,

    /// <summary>Rechazado por el destino (el motivo explica por que).</summary>
    Rechazado,

    /// <summary>El destino ya lo tenia (no es un error ni se reintenta).</summary>
    Duplicado
}

/// <summary>Estado de entrega de un contacto a un destino externo (un registro por contacto y destino).</summary>
public sealed class EntregaQso
{
    /// <summary>Longitud maxima del motivo.</summary>
    public const int LongitudMaximaMotivo = 500;

    /// <summary>Identificador.</summary>
    public Guid Id { get; private set; }

    /// <summary>Contacto.</summary>
    public Guid QsoId { get; private set; }

    /// <summary>Destino.</summary>
    public DestinoEntrega Destino { get; private set; }

    /// <summary>Estado.</summary>
    public EstadoEntrega Estado { get; private set; }

    /// <summary>Fecha del ultimo envio correcto o del rechazo.</summary>
    public DateTimeOffset? FechaEnvio { get; private set; }

    /// <summary>Motivo del rechazo o del ultimo fallo.</summary>
    public string? Motivo { get; private set; }

    /// <summary>Numero de intentos.</summary>
    public int Intentos { get; private set; }

    private EntregaQso()
    {
    }

    /// <summary>Crea una entrega pendiente.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="destino">Destino.</param>
    public static EntregaQso Crear(Guid qsoId, DestinoEntrega destino)
    {
        if (qsoId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del contacto no puede estar vacio.", nameof(qsoId));
        }

        if (!Enum.IsDefined(destino))
        {
            throw new ArgumentException($"Destino no valido: {destino}.", nameof(destino));
        }

        return new EntregaQso { Id = Guid.NewGuid(), QsoId = qsoId, Destino = destino, Estado = EstadoEntrega.Pendiente };
    }

    /// <summary>Marca la entrega como enviada.</summary>
    /// <param name="fecha">Fecha del envio.</param>
    public void MarcarEnviado(DateTimeOffset fecha)
    {
        Estado = EstadoEntrega.Enviado;
        FechaEnvio = fecha;
        Motivo = null;
        Intentos++;
    }

    /// <summary>Marca la entrega como duplicada (sin error ni reintento).</summary>
    /// <param name="fecha">Fecha.</param>
    public void MarcarDuplicado(DateTimeOffset fecha)
    {
        Estado = EstadoEntrega.Duplicado;
        FechaEnvio = fecha;
        Motivo = null;
        Intentos++;
    }

    /// <summary>Marca la entrega como rechazada por el destino.</summary>
    /// <param name="fecha">Fecha.</param>
    /// <param name="motivo">Motivo visible para el usuario.</param>
    public void MarcarRechazado(DateTimeOffset fecha, string motivo)
    {
        Estado = EstadoEntrega.Rechazado;
        FechaEnvio = fecha;
        Motivo = Recortar(motivo);
        Intentos++;
    }

    /// <summary>Registra un fallo transitorio: sigue pendiente y se reintentara.</summary>
    /// <param name="motivo">Causa del fallo.</param>
    public void RegistrarFalloTransitorio(string motivo)
    {
        Estado = EstadoEntrega.Pendiente;
        Motivo = Recortar(motivo);
        Intentos++;
    }

    /// <summary>Vuelve a dejar la entrega pendiente (reenvio forzado).</summary>
    public void Reabrir()
    {
        Estado = EstadoEntrega.Pendiente;
        Motivo = null;
    }

    private static string? Recortar(string? motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            return null;
        }

        string limpio = motivo.Trim();
        return limpio.Length <= LongitudMaximaMotivo ? limpio : limpio[..LongitudMaximaMotivo];
    }
}

/// <summary>Repositorio del estado de entrega de contactos.</summary>
public interface IRepositorioEntregas
{
    /// <summary>Obtiene la entrega de un contacto a un destino.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="destino">Destino.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<EntregaQso?> ObtenerAsync(Guid qsoId, DestinoEntrega destino, CancellationToken ct);

    /// <summary>Obtiene todas las entregas de un destino.</summary>
    /// <param name="destino">Destino.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<IReadOnlyList<EntregaQso>> ObtenerPorDestinoAsync(DestinoEntrega destino, CancellationToken ct);

    /// <summary>Cuenta las entregas de un destino por estado.</summary>
    /// <param name="destino">Destino.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<IReadOnlyDictionary<EstadoEntrega, int>> ContarPorEstadoAsync(DestinoEntrega destino, CancellationToken ct);

    /// <summary>Anade una entrega (el indice unico de contacto y destino garantiza la idempotencia).</summary>
    /// <param name="entrega">Entrega nueva.</param>
    /// <param name="ct">Cancelacion.</param>
    Task AgregarAsync(EntregaQso entrega, CancellationToken ct);
}
