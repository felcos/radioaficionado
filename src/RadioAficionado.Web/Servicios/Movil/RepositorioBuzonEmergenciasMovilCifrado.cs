using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>
/// Decorador del buzon de emergencias que cifra en reposo el contenido (<see cref="MensajeEmergenciaMovil.CamposJson"/>) con Data Protection
/// (ADR-043, decision de privacidad). Hacia fuera el contenido siempre sale en claro; en la base solo se guarda con el prefijo <see cref="Prefijo"/>.
/// Las filas anteriores sin prefijo se leen tal cual (compatibilidad). Si la clave ya no existe, el mensaje se omite y se registra un aviso.
/// </summary>
public sealed class RepositorioBuzonEmergenciasMovilCifrado : IRepositorioBuzonEmergenciasMovil
{
    /// <summary>Proposito de Data Protection de este buzon (cambiarlo invalida los datos cifrados).</summary>
    public const string Proposito = "RadioAficionado.Web.BuzonEmergenciasMovil.v1";

    /// <summary>Prefijo que marca un valor cifrado.</summary>
    public const string Prefijo = "enc1:";

    private readonly IRepositorioBuzonEmergenciasMovil _interno;
    private readonly IDataProtector _protector;
    private readonly ILogger<RepositorioBuzonEmergenciasMovilCifrado> _logger;

    /// <summary>Crea el decorador.</summary>
    /// <param name="interno">Repositorio real.</param>
    /// <param name="proteccion">Proveedor de Data Protection.</param>
    /// <param name="logger">Registro.</param>
    public RepositorioBuzonEmergenciasMovilCifrado(
        IRepositorioBuzonEmergenciasMovil interno,
        IDataProtectionProvider proteccion,
        ILogger<RepositorioBuzonEmergenciasMovilCifrado> logger)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        ArgumentNullException.ThrowIfNull(proteccion);
        _protector = proteccion.CreateProtector(Proposito);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Cifra un contenido en claro (idempotente: lo ya cifrado se devuelve igual).</summary>
    /// <param name="claro">Contenido.</param>
    /// <returns>Valor con prefijo.</returns>
    public string Cifrar(string claro)
    {
        ArgumentNullException.ThrowIfNull(claro);
        return claro.StartsWith(Prefijo, StringComparison.Ordinal) ? claro : Prefijo + _protector.Protect(claro);
    }

    /// <summary>Descifra un valor; si no tiene prefijo lo devuelve tal cual. Devuelve null si no se puede descifrar.</summary>
    /// <param name="guardado">Valor guardado.</param>
    /// <returns>Contenido en claro o null.</returns>
    public string? Descifrar(string guardado)
    {
        ArgumentNullException.ThrowIfNull(guardado);
        if (!guardado.StartsWith(Prefijo, StringComparison.Ordinal))
        {
            return guardado;
        }

        try
        {
            return _protector.Unprotect(guardado[Prefijo.Length..]);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private MensajeEmergenciaMovil? EnClaro(MensajeEmergenciaMovil? mensaje)
    {
        if (mensaje is null)
        {
            return null;
        }

        string? claro = Descifrar(mensaje.CamposJson);
        if (claro is null)
        {
            _logger.LogWarning("Mensaje {Id} del buzon de emergencias ilegible: falta la clave de Data Protection.", mensaje.Id);
            return null;
        }

        mensaje.CamposJson = claro;
        return mensaje;
    }

    private IReadOnlyList<MensajeEmergenciaMovil> EnClaro(IReadOnlyList<MensajeEmergenciaMovil> mensajes)
    {
        List<MensajeEmergenciaMovil> resultado = new(mensajes.Count);
        foreach (MensajeEmergenciaMovil m in mensajes)
        {
            MensajeEmergenciaMovil? claro = EnClaro(m);
            if (claro is not null)
            {
                resultado.Add(claro);
            }
        }

        return resultado;
    }

    /// <inheritdoc />
    public async Task<(MensajeEmergenciaMovil Mensaje, bool Nuevo)> AgregarSiNoExisteAsync(MensajeEmergenciaMovil mensaje, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        MensajeEmergenciaMovil copia = new()
        {
            Id = mensaje.Id,
            UsuarioId = mensaje.UsuarioId,
            Formulario = mensaje.Formulario,
            CamposJson = Cifrar(mensaje.CamposJson),
            Estado = mensaje.Estado,
            CreadoEnCliente = mensaje.CreadoEnCliente,
            RecibidoEn = mensaje.RecibidoEn,
            ActualizadoEn = mensaje.ActualizadoEn,
            EntregadoEn = mensaje.EntregadoEn,
            MotivoDescarte = mensaje.MotivoDescarte,
            Intentos = mensaje.Intentos,
        };

        (MensajeEmergenciaMovil guardado, bool nuevo) = await _interno.AgregarSiNoExisteAsync(copia, ct).ConfigureAwait(false);
        string? claro = Descifrar(guardado.CamposJson);
        guardado.CamposJson = claro ?? "{}";
        return (guardado, nuevo);
    }

    /// <inheritdoc />
    public async Task<MensajeEmergenciaMovil?> ObtenerAsync(string usuarioId, Guid id, CancellationToken ct = default)
        => EnClaro(await _interno.ObtenerAsync(usuarioId, id, ct).ConfigureAwait(false));

    /// <inheritdoc />
    public async Task<IReadOnlyList<MensajeEmergenciaMovil>> ListarAsync(string usuarioId, int maximo, CancellationToken ct = default)
        => EnClaro(await _interno.ListarAsync(usuarioId, maximo, ct).ConfigureAwait(false));

    /// <inheritdoc />
    public async Task<IReadOnlyList<MensajeEmergenciaMovil>> ListarPendientesAsync(string usuarioId, int maximo, CancellationToken ct = default)
        => EnClaro(await _interno.ListarPendientesAsync(usuarioId, maximo, ct).ConfigureAwait(false));

    /// <inheritdoc />
    public Task<int> ContarPendientesAsync(string usuarioId, CancellationToken ct = default)
        => _interno.ContarPendientesAsync(usuarioId, ct);

    /// <inheritdoc />
    public Task AnotarIntentoAsync(string usuarioId, Guid id, CancellationToken ct = default)
        => _interno.AnotarIntentoAsync(usuarioId, id, ct);

    /// <inheritdoc />
    public Task<bool> CambiarEstadoAsync(string usuarioId, Guid id, EstadoMensajeEmergenciaMovil estado, string? motivo, DateTime ahora, CancellationToken ct = default)
        => _interno.CambiarEstadoAsync(usuarioId, id, estado, motivo, ahora, ct);

    /// <inheritdoc />
    public Task AplicarRetencionAsync(string usuarioId, DateTime recibidosAntesDe, DateTime finalesAntesDe, DateTime ahora, CancellationToken ct = default)
        => _interno.AplicarRetencionAsync(usuarioId, recibidosAntesDe, finalesAntesDe, ahora, ct);
}
