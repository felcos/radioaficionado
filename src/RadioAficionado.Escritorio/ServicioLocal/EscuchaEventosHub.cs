using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;

namespace RadioAficionado.Escritorio.ServicioLocal;

/// <summary>
/// Escucha de los eventos de un hub del Servicio local (por ejemplo <c>/hubs/emergencias</c> o <c>/hubs/correo</c>). Solo avisa de que ocurrio
/// un evento (su nombre); el panel decide cuando y que recargar. Existe para sustituir SignalR por un doble en las pruebas.
/// </summary>
public interface IEscuchaEventosHub : IAsyncDisposable
{
    /// <summary>La conexion con el hub esta establecida.</summary>
    bool Conectada { get; }

    /// <summary>Llega un evento del hub (nombre del evento).</summary>
    event Action<string>? EventoRecibido;

    /// <summary>Conecta con el hub (con reconexion automatica). Si el Servicio no responde lanza una excepcion que quien llama debe tolerar.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task IniciarAsync(CancellationToken ct = default);

    /// <summary>Cierra la conexion.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task DetenerAsync(CancellationToken ct = default);
}

/// <summary>Crea escuchas de eventos de hubs del Servicio local.</summary>
public interface IFabricaEscuchasHub
{
    /// <summary>Crea una escucha (sin conectar).</summary>
    /// <param name="nombreHub">Nombre del hub (<c>emergencias</c>, <c>correo</c>...).</param>
    /// <param name="eventos">Eventos del hub que interesan (todos con un unico argumento).</param>
    /// <returns>La escucha.</returns>
    IEscuchaEventosHub Crear(string nombreHub, IReadOnlyList<string> eventos);
}

/// <summary>Fabrica real sobre SignalR: deriva la direccion del hub de la URL del hub de radio del Servicio local.</summary>
public sealed class FabricaEscuchasHubSignalR : IFabricaEscuchasHub
{
    private readonly string _urlBase;

    /// <summary>Crea la fabrica.</summary>
    /// <param name="urlHubReferencia">URL de cualquier hub del Servicio (por ejemplo <c>http://localhost:5200/hubs/rig</c>); de ella se toma el servidor.</param>
    public FabricaEscuchasHubSignalR(string urlHubReferencia)
    {
        if (string.IsNullOrWhiteSpace(urlHubReferencia))
        {
            throw new ArgumentException("La URL del hub es obligatoria.", nameof(urlHubReferencia));
        }

        Uri uri = new(urlHubReferencia, UriKind.Absolute);
        _urlBase = uri.GetLeftPart(UriPartial.Authority);
    }

    /// <summary>Direccion completa de un hub.</summary>
    /// <param name="nombreHub">Nombre del hub.</param>
    /// <returns>URL absoluta.</returns>
    public string UrlDe(string nombreHub) => _urlBase + "/hubs/" + Uri.EscapeDataString(nombreHub);

    /// <inheritdoc />
    public IEscuchaEventosHub Crear(string nombreHub, IReadOnlyList<string> eventos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nombreHub);
        ArgumentNullException.ThrowIfNull(eventos);
        return new EscuchaEventosHubSignalR(UrlDe(nombreHub), eventos);
    }
}

/// <summary>Escucha real de eventos de un hub con SignalR.</summary>
public sealed class EscuchaEventosHubSignalR : IEscuchaEventosHub
{
    private static readonly TimeSpan[] _esperas =
    [
        TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)
    ];

    private readonly string _url;
    private readonly IReadOnlyList<string> _eventos;
    private HubConnection? _conexion;
    private bool _liberada;

    /// <summary>Crea la escucha.</summary>
    /// <param name="url">URL del hub.</param>
    /// <param name="eventos">Eventos a escuchar.</param>
    public EscuchaEventosHubSignalR(string url, IReadOnlyList<string> eventos)
    {
        _url = url;
        _eventos = eventos;
    }

    /// <inheritdoc />
    public event Action<string>? EventoRecibido;

    /// <inheritdoc />
    public bool Conectada => _conexion?.State == HubConnectionState.Connected;

    /// <inheritdoc />
    public async Task IniciarAsync(CancellationToken ct = default)
    {
        if (Conectada || _liberada)
        {
            return;
        }

        if (_conexion is null)
        {
            HubConnection nueva = new HubConnectionBuilder()
                .WithUrl(_url)
                .WithAutomaticReconnect(_esperas)
                .Build();
            foreach (string evento in _eventos)
            {
                string nombre = evento;
                nueva.On(nombre, new[] { typeof(JsonElement) }, (_, _) =>
                {
                    EventoRecibido?.Invoke(nombre);
                    return Task.CompletedTask;
                }, new object());
            }

            _conexion = nueva;
        }

        await _conexion.StartAsync(ct).ConfigureAwait(false);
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
}
