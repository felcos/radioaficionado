using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// <see cref="IControlRig"/> del Servicio: delega en el control del perfil activo de <see cref="ServicioConexionRig"/>.
/// Es lo que reciben el relay con la Web y el resto de servicios, de modo que no abren el hardware por su cuenta.
/// </summary>
/// <remarks>
/// <para>Sin radio conectado, las ordenes lanzan <see cref="InvalidOperationException"/> con un mensaje claro.</para>
/// <para><see cref="ConectarAsync"/> activa el ultimo perfil usado e ignora host y puerto (los datos de conexion viven en el perfil);
/// <see cref="DesconectarAsync"/> desconecta el radio y libera el puerto.</para>
/// </remarks>
public sealed class ControlRigActivo : IControlRig
{
    private readonly ServicioConexionRig _conexion;
    private IControlRig? _suscrito;

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado;

    /// <summary>
    /// Crea el proxy.
    /// </summary>
    /// <param name="conexion">Servicio dueno de la conexion con el radio.</param>
    public ControlRigActivo(ServicioConexionRig conexion)
    {
        _conexion = conexion ?? throw new ArgumentNullException(nameof(conexion));
        _conexion.ConexionCambiada += AlCambiarLaConexion;
        Resuscribir();
    }

    /// <inheritdoc />
    public bool EstaConectado => _conexion.ControlRig?.EstaConectado == true;

    /// <inheritdoc />
    public string? ModeloRadio => _conexion.PerfilActivo?.DescripcionModelo;

    private IControlRig Actual => _conexion.ControlRig
        ?? throw new InvalidOperationException("No hay ningun radio conectado. Active un perfil de radio primero.");

    private void AlCambiarLaConexion(object? remitente, CambioConexionRig cambio)
    {
        Resuscribir();
    }

    private void Resuscribir()
    {
        IControlRig? actual = _conexion.ControlRig;
        if (ReferenceEquals(actual, _suscrito))
        {
            return;
        }

        if (_suscrito is not null)
        {
            _suscrito.EstadoCambiado -= ReenviarEstado;
        }

        _suscrito = actual;
        if (_suscrito is not null)
        {
            _suscrito.EstadoCambiado += ReenviarEstado;
        }
    }

    private void ReenviarEstado(object? remitente, EstadoRig estado)
    {
        EstadoCambiado?.Invoke(this, estado);
    }

    /// <inheritdoc />
    public async Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default)
    {
        ResultadoActivacionRig resultado = await _conexion.ActivarUltimoPerfilAsync(ct).ConfigureAwait(false);
        if (!resultado.Exito)
        {
            throw new InvalidOperationException(resultado.Mensaje.Texto);
        }
    }

    /// <inheritdoc />
    public Task DesconectarAsync(CancellationToken ct = default) => _conexion.DesconectarAsync(ct);

    /// <inheritdoc />
    public Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default) => Actual.ObtenerEstadoAsync(ct);

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default) => Actual.CambiarFrecuenciaAsync(frecuencia, ct);

    /// <inheritdoc />
    public Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default) => Actual.CambiarModoAsync(modo, subModo, ct);

    /// <inheritdoc />
    public Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default) => Actual.CambiarPotenciaAsync(vatios, ct);

    /// <inheritdoc />
    public Task CambiarPttAsync(bool activar, CancellationToken ct = default) => Actual.CambiarPttAsync(activar, ct);

    /// <inheritdoc />
    public Task CambiarVfoAsync(char vfo, CancellationToken ct = default) => Actual.CambiarVfoAsync(vfo, ct);

    /// <inheritdoc />
    public Task ActivarSplitAsync(bool activar, CancellationToken ct = default) => Actual.ActivarSplitAsync(activar, ct);

    /// <inheritdoc />
    public Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default) => Actual.CambiarFrecuenciaVfoBAsync(frecuencia, ct);

    /// <inheritdoc />
    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default) => Actual.CambiarPttDtrAsync(activar, ct);

    /// <inheritdoc />
    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default) => Actual.CambiarPttRtsAsync(activar, ct);

    /// <summary>
    /// Deja de escuchar al servicio de conexion. No cierra el radio: el dueno del hardware es <see cref="ServicioConexionRig"/>.
    /// </summary>
    /// <returns>Tarea completada.</returns>
    public ValueTask DisposeAsync()
    {
        _conexion.ConexionCambiada -= AlCambiarLaConexion;
        if (_suscrito is not null)
        {
            _suscrito.EstadoCambiado -= ReenviarEstado;
            _suscrito = null;
        }

        return ValueTask.CompletedTask;
    }
}
