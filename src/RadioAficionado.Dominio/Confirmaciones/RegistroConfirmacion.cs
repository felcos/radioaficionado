using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.Confirmaciones;

/// <summary>
/// Estado persistente de la confirmación de un contacto en un servicio externo (o en QSL de papel).
/// Hay como máximo un registro por pareja (contacto, servicio). Las transiciones de estado están
/// validadas para que un registro nunca quede en un estado incoherente.
/// </summary>
/// <remarks>
/// No confundir con <c>RadioAficionado.Dominio.Dxcc.ConfirmacionQso</c> (confirmación para premios)
/// ni con <c>RadioAficionado.Dominio.Interfaces.ConfirmacionQso</c> (resultado de una descarga).
/// </remarks>
public sealed class RegistroConfirmacion
{
    /// <summary>Longitud máxima del motivo almacenado (se trunca si es mayor).</summary>
    public const int LongitudMaximaMotivo = 500;

    /// <summary>Identificador único del registro.</summary>
    public Guid Id { get; private set; }

    /// <summary>Identificador del contacto al que pertenece.</summary>
    public Guid QsoId { get; private set; }

    /// <summary>Servicio o medio (LoTW, eQSL, Club Log, QSL de papel).</summary>
    public ServicioExterno Servicio { get; private set; }

    /// <summary>Estado actual.</summary>
    public EstadoConfirmacion Estado { get; private set; }

    /// <summary>Fecha de envío al servicio. Obligatoria cuando el estado es <see cref="EstadoConfirmacion.Enviado"/>.</summary>
    public DateTimeOffset? FechaEnvio { get; private set; }

    /// <summary>Fecha de la confirmación. Obligatoria cuando el estado es <see cref="EstadoConfirmacion.Confirmado"/>.</summary>
    public DateTimeOffset? FechaConfirmacion { get; private set; }

    /// <summary>Motivo del rechazo. Obligatorio cuando el estado es <see cref="EstadoConfirmacion.Rechazado"/>.</summary>
    public string? Motivo { get; private set; }

    /// <summary>Constructor sin parámetros requerido por Entity Framework Core.</summary>
    private RegistroConfirmacion()
    {
    }

    /// <summary>
    /// Crea un registro nuevo en estado <see cref="EstadoConfirmacion.SinEnviar"/>.
    /// </summary>
    /// <param name="qsoId">Identificador del contacto.</param>
    /// <param name="servicio">Servicio o medio.</param>
    /// <returns>Nuevo registro.</returns>
    /// <exception cref="ArgumentException">Si el identificador está vacío o el servicio no es válido.</exception>
    public static RegistroConfirmacion Crear(Guid qsoId, ServicioExterno servicio)
    {
        if (qsoId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del contacto no puede estar vacío.", nameof(qsoId));
        }

        if (!Enum.IsDefined(servicio))
        {
            throw new ArgumentException($"Servicio no válido: {servicio}.", nameof(servicio));
        }

        return new RegistroConfirmacion
        {
            Id = Guid.NewGuid(),
            QsoId = qsoId,
            Servicio = servicio,
            Estado = EstadoConfirmacion.SinEnviar
        };
    }

    /// <summary>
    /// Marca el contacto como enviado. Permitido desde SinEnviar o Rechazado (reintento).
    /// </summary>
    /// <param name="fechaEnvio">Fecha del envío.</param>
    /// <exception cref="InvalidOperationException">Si el estado actual no admite el envío.</exception>
    public void MarcarEnviado(DateTimeOffset fechaEnvio)
    {
        if (Estado is not (EstadoConfirmacion.SinEnviar or EstadoConfirmacion.Rechazado))
        {
            throw new InvalidOperationException($"No se puede marcar como enviado un contacto en estado {Estado}.");
        }

        Estado = EstadoConfirmacion.Enviado;
        FechaEnvio = fechaEnvio;
        FechaConfirmacion = null;
        Motivo = null;
    }

    /// <summary>
    /// Marca el contacto como confirmado. Permitido desde SinEnviar (confirmación de un envío hecho por
    /// otro programa), Enviado o Rechazado.
    /// </summary>
    /// <param name="fechaConfirmacion">Fecha de la confirmación.</param>
    /// <exception cref="InvalidOperationException">Si ya estaba confirmado.</exception>
    public void MarcarConfirmado(DateTimeOffset fechaConfirmacion)
    {
        if (Estado == EstadoConfirmacion.Confirmado)
        {
            throw new InvalidOperationException("El contacto ya está confirmado.");
        }

        Estado = EstadoConfirmacion.Confirmado;
        FechaConfirmacion = fechaConfirmacion;
        Motivo = null;
    }

    /// <summary>
    /// Marca el contacto como rechazado con su motivo. Permitido desde SinEnviar, Enviado o Rechazado
    /// (en este último caso solo actualiza el motivo).
    /// </summary>
    /// <param name="motivo">Motivo visible para el usuario.</param>
    /// <exception cref="ArgumentException">Si el motivo está vacío.</exception>
    /// <exception cref="InvalidOperationException">Si el contacto ya está confirmado.</exception>
    public void MarcarRechazado(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new ArgumentException("El motivo del rechazo es obligatorio.", nameof(motivo));
        }

        if (Estado == EstadoConfirmacion.Confirmado)
        {
            throw new InvalidOperationException("No se puede rechazar un contacto ya confirmado.");
        }

        string recortado = motivo.Trim();
        Estado = EstadoConfirmacion.Rechazado;
        Motivo = recortado.Length > LongitudMaximaMotivo ? recortado[..LongitudMaximaMotivo] : recortado;
    }

    /// <summary>
    /// Devuelve un contacto rechazado al estado SinEnviar para reintentarlo.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si el contacto no está rechazado.</exception>
    public void Reintentar()
    {
        if (Estado != EstadoConfirmacion.Rechazado)
        {
            throw new InvalidOperationException($"Solo se puede reintentar un contacto rechazado (estado actual: {Estado}).");
        }

        Estado = EstadoConfirmacion.SinEnviar;
        Motivo = null;
        FechaEnvio = null;
    }

    /// <summary>
    /// Crea un registro a partir de una foto remota (copia exacta del estado de otra base de datos). Se usa en la Web, que solo refleja
    /// el estado que decide la app de casa; por eso valida la coherencia pero no aplica el grafo de transiciones.
    /// </summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="servicio">Servicio o medio.</param>
    /// <param name="estado">Estado a reflejar.</param>
    /// <param name="fechaEnvio">Fecha de envío (obligatoria si el estado es Enviado).</param>
    /// <param name="fechaConfirmacion">Fecha de confirmación (obligatoria si el estado es Confirmado).</param>
    /// <param name="motivo">Motivo (obligatorio si el estado es Rechazado).</param>
    /// <returns>Registro nuevo con ese estado.</returns>
    /// <exception cref="ArgumentException">Si los datos son incoherentes con el estado.</exception>
    public static RegistroConfirmacion CrearDesdeFotoRemota(
        Guid qsoId,
        ServicioExterno servicio,
        EstadoConfirmacion estado,
        DateTimeOffset? fechaEnvio,
        DateTimeOffset? fechaConfirmacion,
        string? motivo)
    {
        RegistroConfirmacion registro = Crear(qsoId, servicio);
        registro.AplicarFotoRemota(estado, fechaEnvio, fechaConfirmacion, motivo);
        return registro;
    }

    /// <summary>
    /// Sustituye el estado por el de una foto remota. Devuelve false si ya era idéntico (para no reescribir la fila).
    /// </summary>
    /// <param name="estado">Estado a reflejar.</param>
    /// <param name="fechaEnvio">Fecha de envío (obligatoria si el estado es Enviado).</param>
    /// <param name="fechaConfirmacion">Fecha de confirmación (obligatoria si el estado es Confirmado).</param>
    /// <param name="motivo">Motivo (obligatorio si el estado es Rechazado).</param>
    /// <returns>True si algo cambió.</returns>
    /// <exception cref="ArgumentException">Si los datos son incoherentes con el estado o el estado no existe.</exception>
    public bool AplicarFotoRemota(EstadoConfirmacion estado, DateTimeOffset? fechaEnvio, DateTimeOffset? fechaConfirmacion, string? motivo)
    {
        if (!Enum.IsDefined(estado))
        {
            throw new ArgumentException($"Estado no válido: {estado}.", nameof(estado));
        }

        if (estado == EstadoConfirmacion.Enviado && fechaEnvio is null)
        {
            throw new ArgumentException("Un contacto enviado necesita la fecha de envío.", nameof(fechaEnvio));
        }

        if (estado == EstadoConfirmacion.Confirmado && fechaConfirmacion is null)
        {
            throw new ArgumentException("Un contacto confirmado necesita la fecha de confirmación.", nameof(fechaConfirmacion));
        }

        if (estado == EstadoConfirmacion.Rechazado && string.IsNullOrWhiteSpace(motivo))
        {
            throw new ArgumentException("Un contacto rechazado necesita el motivo.", nameof(motivo));
        }

        string? motivoFinal = null;
        if (estado == EstadoConfirmacion.Rechazado)
        {
            string recortado = motivo!.Trim();
            motivoFinal = recortado.Length > LongitudMaximaMotivo ? recortado[..LongitudMaximaMotivo] : recortado;
        }

        if (Estado == estado && FechaEnvio == fechaEnvio && FechaConfirmacion == fechaConfirmacion && Motivo == motivoFinal)
        {
            return false;
        }

        Estado = estado;
        FechaEnvio = fechaEnvio;
        FechaConfirmacion = fechaConfirmacion;
        Motivo = motivoFinal;
        return true;
    }
}
