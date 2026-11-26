using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Aplicacion.Correo;

/// <summary>
/// Estima el tiempo de envio por modo a partir del tamano. Las velocidades son efectivas supuestas (incluyen la sobrecarga del protocolo, sin compresion)
/// y son orientativas: la compresion real y el estado del canal las cambian.
/// </summary>
public sealed class EstimadorEnvio : IEstimadorEnvio
{
    private static readonly (string Modo, int Bps)[] _modos =
    [
        ("Internet", 200_000),
        ("Packet 9600", 4_800),
        ("Packet 1200", 600),
        ("ARDOP 2000", 3_000),
        ("ARDOP 500", 800)
    ];

    /// <inheritdoc />
    public InformeEnvio Estimar(int bytes, int umbralAviso, int tamanoMaximo)
    {
        int total = Math.Max(0, bytes);
        List<EstimacionEnvio> estimaciones = _modos
            .Select(m => new EstimacionEnvio(m.Modo, m.Bps, TimeSpan.FromSeconds(Math.Ceiling(total * 8.0 / m.Bps))))
            .ToList();
        return new InformeEnvio(total, estimaciones, total > umbralAviso, total > tamanoMaximo);
    }
}

/// <summary>Calculos puros de las sesiones programadas: intervalo minimo y proxima ejecucion.</summary>
public static class PlanificadorSesiones
{
    /// <summary>Aplica el intervalo minimo.</summary>
    /// <param name="minutosElegidos">Intervalo elegido por el usuario.</param>
    /// <param name="ajustado">True si se subio al minimo (hay que avisar).</param>
    /// <returns>Intervalo efectivo en minutos.</returns>
    public static int AplicarMinimo(int minutosElegidos, out bool ajustado)
    {
        ajustado = minutosElegidos < ConfiguracionCorreo.IntervaloMinimoMinutos;
        return ajustado ? ConfiguracionCorreo.IntervaloMinimoMinutos : minutosElegidos;
    }

    /// <summary>Instante de la proxima sesion programada, o nulo si estan desactivadas.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="ultimaSesion">Fin de la ultima sesion (o arranque de la app si no hubo).</param>
    /// <returns>Instante o nulo.</returns>
    public static DateTimeOffset? Proxima(ConfiguracionCorreo configuracion, DateTimeOffset ultimaSesion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        if (!configuracion.SesionesProgramadas)
        {
            return null;
        }

        int minutos = AplicarMinimo(configuracion.IntervaloProgramadoMinutos, out _);
        return ultimaSesion.AddMinutes(minutos);
    }

    /// <summary>Indica si toca iniciar una sesion programada ahora.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="ultimaSesion">Fin de la ultima sesion.</param>
    /// <param name="ahora">Instante actual.</param>
    /// <returns>True si toca.</returns>
    public static bool Toca(ConfiguracionCorreo configuracion, DateTimeOffset ultimaSesion, DateTimeOffset ahora)
    {
        DateTimeOffset? proxima = Proxima(configuracion, ultimaSesion);
        return proxima is not null && ahora >= proxima.Value;
    }
}

/// <summary>Cola de salida para otros modulos (por ejemplo emergencias): encola con su origen y consulta el estado.</summary>
public sealed class EncoladorCorreo : IEncoladorCorreo
{
    private readonly ServicioBuzon _buzon;
    private readonly IRepositorioCorreo _repositorio;

    /// <summary>Crea el encolador.</summary>
    /// <param name="buzon">Servicio del buzon.</param>
    /// <param name="repositorio">Repositorio.</param>
    public EncoladorCorreo(ServicioBuzon buzon, IRepositorioCorreo repositorio)
    {
        _buzon = buzon ?? throw new ArgumentNullException(nameof(buzon));
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
    }

    /// <inheritdoc />
    public async Task<Guid> EncolarAsync(IReadOnlyList<string> destinos, string asunto, string cuerpo, string origenModulo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(destinos);
        if (string.IsNullOrWhiteSpace(origenModulo))
        {
            throw new ArgumentException("El modulo de origen es obligatorio.", nameof(origenModulo));
        }

        MensajeCorreo mensaje = new() { Asunto = asunto ?? string.Empty, Cuerpo = cuerpo ?? string.Empty, Destinos = destinos.ToList() };
        ResultadoEncolado resultado = await _buzon.EncolarAsync(mensaje, confirmadoAviso: true, origenModulo: origenModulo.Trim(), ct: ct).ConfigureAwait(false);
        return resultado.Encolado ? mensaje.Id : throw new ErrorCorreoException("no_encolado", "El mensaje no se pudo encolar.");
    }

    /// <inheritdoc />
    public async Task<EstadoEncolado> ConsultarAsync(Guid id, CancellationToken ct = default)
    {
        MensajeCorreo? mensaje = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        return mensaje is null
            ? new EstadoEncolado(EstadoMensajeCorreo.Error, null, false)
            : new EstadoEncolado(mensaje.Estado, mensaje.Motivo, true);
    }
}
