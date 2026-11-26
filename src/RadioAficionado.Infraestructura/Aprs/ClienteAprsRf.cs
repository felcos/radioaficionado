using Microsoft.Extensions.Logging;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Infraestructura.Aprs;

/// <summary>Una trama oida por radio ya decodificada.</summary>
/// <param name="Trama">Trama AX.25.</param>
/// <param name="Texto">Forma de texto de APRS (TNC2) con la ruta y las marcas de repetido.</param>
/// <param name="Paquete">Paquete APRS interpretado (marcado como Radio), o null si el origen no es un nombre valido de APRS.</param>
/// <param name="Bytes">Tamano de la trama en bytes.</param>
public sealed record TramaRadioOida(TramaAx25 Trama, string Texto, PaqueteAprs? Paquete, int Bytes);

/// <summary>
/// Fuente de APRS por radio: convierte las tramas AX.25 que entrega un TNC (<see cref="IEnlaceTnc"/>) al texto de APRS, las interpreta con
/// <see cref="ParserAprs"/> y las entrega como <see cref="PaqueteAprs"/> con <see cref="FuentePaquete.Radio"/>. Implementa la misma interfaz que el
/// APRS por Internet, de modo que el resto de la app trata las dos fuentes igual. La transmision siempre pasa por <see cref="IEmisorAprs"/>.
/// </summary>
/// <remarks>
/// <see cref="ConectarAsync"/> ignora los datos de APRS-IS de <see cref="ConfiguracionAprs"/>: conecta el enlace con el TNC con la configuracion
/// que el enlace ya tenga. El APRS por Internet (<see cref="ClienteAprsIs"/>) sigue funcionando como antes.
/// </remarks>
public sealed class ClienteAprsRf : IServicioAprs, IDisposable
{
    private readonly IEnlaceTnc _enlace;
    private readonly IEmisorAprs _emisor;
    private readonly ILogger<ClienteAprsRf>? _logger;
    private long _descartadasOrigenInvalido;
    private long _recibidas;

    /// <summary>Crea la fuente de APRS por radio.</summary>
    /// <param name="enlace">Enlace con el TNC.</param>
    /// <param name="emisor">Emisor por radio (controlado).</param>
    /// <param name="logger">Registro opcional.</param>
    public ClienteAprsRf(IEnlaceTnc enlace, IEmisorAprs emisor, ILogger<ClienteAprsRf>? logger = null)
    {
        _enlace = enlace ?? throw new ArgumentNullException(nameof(enlace));
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
        _logger = logger;
        _enlace.TramaRecibida += AlRecibirTrama;
    }

    /// <inheritdoc />
    public event Action<PaqueteAprs>? PaqueteRecibido;

    /// <summary>Se dispara por cada trama oida, interpretada o no (el monitor muestra tambien las que no son APRS).</summary>
    public event Action<TramaRadioOida>? TramaOida;

    /// <inheritdoc />
    public bool EstaConectado => _enlace.Estado == EstadoEnlaceTnc.Conectado;

    /// <summary>Tramas oidas por radio con origen que no es un nombre valido de APRS (descartadas y contadas).</summary>
    public long DescartadasOrigenInvalido => Interlocked.Read(ref _descartadasOrigenInvalido);

    /// <summary>Paquetes APRS entregados.</summary>
    public long Recibidas => Interlocked.Read(ref _recibidas);

    /// <inheritdoc />
    public async Task ConectarAsync(ConfiguracionAprs configuracion, CancellationToken tokenCancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ConfiguracionTnc? tnc = _enlace.Configuracion ?? throw new InvalidOperationException("Configura primero el enlace con el TNC (tipo, direccion o puerto).");
        await _enlace.ConectarAsync(tnc, tokenCancelacion).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task DesconectarAsync()
    {
        return _enlace.DesconectarAsync();
    }

    /// <inheritdoc />
    public async Task EnviarPosicionAsync(Coordenadas coordenadas, string comentario, CancellationToken tokenCancelacion = default)
    {
        string informacion = ConstructorPaquetesAprs.Posicion(coordenadas, '-', '/', string.IsNullOrWhiteSpace(comentario) ? "RadioAficionado" : comentario);
        ResultadoTransmision resultado = await _emisor.EnviarAsync(informacion, OrigenTransmision.Manual, "posicion manual", ct: tokenCancelacion).ConfigureAwait(false);
        ExigirTransmitida(resultado);
    }

    /// <inheritdoc />
    public async Task EnviarMensajeAsync(Indicativo destinatario, string texto, CancellationToken tokenCancelacion = default)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            throw new ArgumentException("El texto del mensaje no puede estar vacio.", nameof(texto));
        }

        string informacion = ConstructorPaquetesAprs.Mensaje(new IdentificadorAprs(destinatario.Valor), texto, null);
        ResultadoTransmision resultado = await _emisor.EnviarAsync(informacion, OrigenTransmision.Mensaje, "mensaje a " + destinatario.Valor, ct: tokenCancelacion).ConfigureAwait(false);
        ExigirTransmitida(resultado);
    }

    /// <summary>
    /// Procesa una trama AX.25 cruda como si la hubiera oido el TNC (reproduccion de capturas y pruebas).
    /// </summary>
    /// <param name="ax25">Trama AX.25 cruda.</param>
    public void InyectarTrama(byte[] ax25)
    {
        AlRecibirTrama(ax25);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _enlace.TramaRecibida -= AlRecibirTrama;
    }

    private static void ExigirTransmitida(ResultadoTransmision resultado)
    {
        if (!resultado.Transmitida)
        {
            throw new InvalidOperationException(resultado.Detalle ?? ("No se transmitio: " + resultado.Motivo));
        }
    }

    private void AlRecibirTrama(byte[] ax25)
    {
        TramaAx25? trama = ConversorAx25.Decodificar(ax25);
        if (trama is null)
        {
            return;
        }

        string texto = ConversorAx25.ATexto(trama);
        PaqueteAprs? paquete = trama.EsUi && trama.Pid == TramaAx25.PidSinCapa3 ? ParserAprs.ParsearPaquete(texto) : null;
        if (paquete is not null)
        {
            paquete = paquete with { Fuente = FuentePaquete.Radio };
        }
        else if (trama.EsUi)
        {
            Interlocked.Increment(ref _descartadasOrigenInvalido);
        }

        try
        {
            TramaOida?.Invoke(new TramaRadioOida(trama, texto, paquete, ax25.Length));
            if (paquete is not null)
            {
                Interlocked.Increment(ref _recibidas);
                PaqueteRecibido?.Invoke(paquete);
            }
        }
        catch (Exception excepcion)
        {
            _logger?.LogError(excepcion, "Error en un suscriptor de la fuente de APRS por radio");
        }
    }
}
