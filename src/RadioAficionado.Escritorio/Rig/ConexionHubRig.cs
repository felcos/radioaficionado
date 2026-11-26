using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace RadioAficionado.Escritorio.Rig;

/// <summary>
/// Estado del radio tal como lo envia el hub del Servicio (<c>EstadoRigDto</c> del Servicio, mismas propiedades).
/// </summary>
/// <param name="FrecuenciaHz">Frecuencia del VFO activo en Hz.</param>
/// <param name="FrecuenciaDisplay">Frecuencia formateada.</param>
/// <param name="Modo">Modo (nombre del submodo o del modo).</param>
/// <param name="Banda">Banda actual.</param>
/// <param name="NivelSenal">Nivel del S-meter.</param>
/// <param name="NivelSenalPorcentaje">Porcentaje del S-meter.</param>
/// <param name="Transmitiendo">True si el PTT esta activo.</param>
/// <param name="VfoActivo">VFO activo.</param>
/// <param name="PotenciaVatios">Potencia en vatios.</param>
/// <param name="SplitActivo">True si el split esta activo.</param>
/// <param name="Swr">SWR (0 = no disponible).</param>
/// <param name="Alc">ALC (0 = no disponible).</param>
public sealed record EstadoRigServicioDto(
    long FrecuenciaHz,
    string FrecuenciaDisplay,
    string Modo,
    string Banda,
    int NivelSenal,
    double NivelSenalPorcentaje,
    bool Transmitiendo,
    char VfoActivo,
    double PotenciaVatios,
    bool SplitActivo,
    double Swr,
    double Alc);

/// <summary>Estado del control de radio del Servicio (<c>EstadoControlRigDto</c>).</summary>
/// <param name="Estado">Desconectado, Conectando, Conectado o Error.</param>
/// <param name="Conectado">True si hay un radio usable.</param>
/// <param name="ModoRespaldo">True si se trabaja con el control directo (respaldo).</param>
/// <param name="EstadoMotor">Estado del motor Hamlib.</param>
/// <param name="RespaldoDisponible">True si se puede ofrecer el respaldo.</param>
/// <param name="PerfilActivoId">Perfil activo.</param>
/// <param name="CodigoMensaje">Codigo estable del mensaje.</param>
/// <param name="Mensaje">Texto del Servicio.</param>
public sealed record EstadoControlRigServicioDto(
    string Estado,
    bool Conectado,
    bool ModoRespaldo,
    string EstadoMotor,
    bool RespaldoDisponible,
    Guid? PerfilActivoId,
    string CodigoMensaje,
    string Mensaje);

/// <summary>Resultado de activar un perfil (<c>ResultadoActivacionDto</c>).</summary>
/// <param name="Exito">True si el radio quedo conectado.</param>
/// <param name="Resultado">Hecho, NoEncontrado, RequiereConfirmacion, Pendiente o Invalido.</param>
/// <param name="CodigoMensaje">Codigo estable del mensaje.</param>
/// <param name="Mensaje">Texto en el idioma del Servicio.</param>
/// <param name="ModoRespaldo">True si se conecto con el control directo.</param>
public sealed record ResultadoActivacionServicioDto(bool Exito, string Resultado, string CodigoMensaje, string Mensaje, bool ModoRespaldo);

/// <summary>
/// Conexion con el hub de radio del Servicio. Existe para poder sustituir SignalR por un doble en las pruebas.
/// </summary>
public interface IConexionHubRig : IAsyncDisposable
{
    /// <summary>True si la conexion con el hub esta establecida.</summary>
    bool Conectada { get; }

    /// <summary>Llega un estado del radio.</summary>
    event Action<EstadoRigServicioDto>? EstadoRecibido;

    /// <summary>El Servicio informa de que el radio se conecto o desconecto (con su detalle).</summary>
    event Action<bool, string>? RadioCambiado;

    /// <summary>La conexion con el hub cambia (true = establecida o recuperada, false = perdida).</summary>
    event Action<bool>? HubCambiado;

    /// <summary>Establece la conexion con el hub (con reconexion automatica con espera creciente).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task IniciarAsync(CancellationToken ct = default);

    /// <summary>Cierra la conexion con el hub.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task DetenerAsync(CancellationToken ct = default);

    /// <summary>Invoca un metodo del hub sin resultado. Un <c>HubException</c> se convierte en <see cref="InvalidOperationException"/> con el motivo.</summary>
    /// <param name="metodo">Nombre del metodo.</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task InvocarAsync(string metodo, object?[] argumentos, CancellationToken ct = default);

    /// <summary>Invoca un metodo del hub con resultado.</summary>
    /// <typeparam name="T">Tipo del resultado.</typeparam>
    /// <param name="metodo">Nombre del metodo.</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<T> InvocarAsync<T>(string metodo, object?[] argumentos, CancellationToken ct = default);
}

/// <summary>
/// Implementacion real de <see cref="IConexionHubRig"/> sobre SignalR (<c>/hubs/rig</c> del Servicio local).
/// </summary>
public sealed class ConexionHubRigSignalR : IConexionHubRig
{
    private static readonly TimeSpan[] _esperas =
    [
        TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)
    ];

    private readonly string _url;
    private HubConnection? _conexion;
    private bool _liberada;

    /// <inheritdoc />
    public event Action<EstadoRigServicioDto>? EstadoRecibido;

    /// <inheritdoc />
    public event Action<bool, string>? RadioCambiado;

    /// <inheritdoc />
    public event Action<bool>? HubCambiado;

    /// <summary>Crea la conexion.</summary>
    /// <param name="urlHub">URL del hub (por defecto <c>http://localhost:5200/hubs/rig</c>).</param>
    public ConexionHubRigSignalR(string urlHub = "http://localhost:5200/hubs/rig")
    {
        if (string.IsNullOrWhiteSpace(urlHub))
        {
            throw new ArgumentException("La URL del hub es obligatoria.", nameof(urlHub));
        }

        _url = urlHub;
    }

    /// <inheritdoc />
    public bool Conectada => _conexion?.State == HubConnectionState.Connected;

    /// <inheritdoc />
    public async Task IniciarAsync(CancellationToken ct = default)
    {
        if (Conectada)
        {
            return;
        }

        if (_conexion is null)
        {
            HubConnection nueva = new HubConnectionBuilder()
                .WithUrl(_url)
                .WithAutomaticReconnect(new PoliticaReconexionCreciente())
                .AddJsonProtocol(opciones =>
                {
                    opciones.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                    opciones.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                })
                .Build();

            nueva.On<EstadoRigServicioDto>("RecibirEstadoRig", estado => EstadoRecibido?.Invoke(estado));
            nueva.On<bool, string>("RecibirConexionCambiada", (conectado, detalle) => RadioCambiado?.Invoke(conectado, detalle));
            nueva.Reconnected += _ =>
            {
                HubCambiado?.Invoke(true);
                return Task.CompletedTask;
            };
            nueva.Closed += _ =>
            {
                HubCambiado?.Invoke(false);
                return Task.CompletedTask;
            };
            nueva.Reconnecting += _ =>
            {
                HubCambiado?.Invoke(false);
                return Task.CompletedTask;
            };
            _conexion = nueva;
        }

        await _conexion.StartAsync(ct).ConfigureAwait(false);
        HubCambiado?.Invoke(true);
    }

    /// <inheritdoc />
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        if (_conexion is not null && _conexion.State != HubConnectionState.Disconnected)
        {
            await _conexion.StopAsync(ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task InvocarAsync(string metodo, object?[] argumentos, CancellationToken ct = default)
    {
        HubConnection conexion = ObtenerConectada();
        try
        {
            await conexion.InvokeCoreAsync(metodo, argumentos, ct).ConfigureAwait(false);
        }
        catch (HubException ex)
        {
            throw new InvalidOperationException(LimpiarMensaje(ex.Message), ex);
        }
    }

    /// <inheritdoc />
    public async Task<T> InvocarAsync<T>(string metodo, object?[] argumentos, CancellationToken ct = default)
    {
        HubConnection conexion = ObtenerConectada();
        try
        {
            return await conexion.InvokeCoreAsync<T>(metodo, argumentos, ct).ConfigureAwait(false);
        }
        catch (HubException ex)
        {
            throw new InvalidOperationException(LimpiarMensaje(ex.Message), ex);
        }
    }

    private HubConnection ObtenerConectada()
    {
        if (_conexion is null || _conexion.State != HubConnectionState.Connected)
        {
            throw new InvalidOperationException("No hay conexion con el Servicio local.");
        }

        return _conexion;
    }

    /// <summary>Quita el prefijo tecnico que SignalR antepone a los errores no controlados del hub.</summary>
    /// <param name="mensaje">Mensaje recibido.</param>
    /// <returns>Mensaje para el usuario.</returns>
    public static string LimpiarMensaje(string mensaje)
    {
        const string marca = "HubException: ";
        int indice = mensaje.IndexOf(marca, StringComparison.Ordinal);
        return indice >= 0 ? mensaje[(indice + marca.Length)..] : mensaje;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_liberada)
        {
            return;
        }

        _liberada = true;
        if (_conexion is not null)
        {
            await _conexion.DisposeAsync().ConfigureAwait(false);
            _conexion = null;
        }
    }

    private sealed class PoliticaReconexionCreciente : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext contexto)
        {
            int indice = Math.Min((int)contexto.PreviousRetryCount, _esperas.Length - 1);
            return _esperas[indice];
        }
    }
}
