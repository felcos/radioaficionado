using Moq;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Tests.Packet;

/// <summary>TNC simulado: guarda lo que se le envia y permite simular tramas recibidas. Nunca transmite de verdad.</summary>
internal sealed class EnlaceFalso : IEnlaceTnc
{
    public EstadoEnlaceTnc Estado { get; set; } = EstadoEnlaceTnc.Conectado;

    public CausaFalloTnc UltimaCausa { get; set; }

    public string? UltimoDetalle { get; set; }

    public ConfiguracionTnc? Configuracion { get; set; } = new();

    public EstadisticasEnlace Estadisticas => new(0, Enviadas.Count, 0, 0, 0, 0);

    public List<byte[]> Enviadas { get; } = new();

    public bool AceptaTramas { get; set; } = true;

    public List<string> Orden { get; set; } = new();

    public event Action<EstadoEnlaceTnc>? EstadoCambiado;

    public event Action<byte[]>? TramaRecibida;

    public Task<bool> ConectarAsync(ConfiguracionTnc configuracion, CancellationToken ct = default)
    {
        Configuracion = configuracion;
        Estado = EstadoEnlaceTnc.Conectado;
        EstadoCambiado?.Invoke(Estado);
        return Task.FromResult(true);
    }

    public Task DesconectarAsync()
    {
        Estado = EstadoEnlaceTnc.Desconectado;
        return Task.CompletedTask;
    }

    public Task<bool> EnviarTramaAsync(byte[] trama, CancellationToken ct = default)
    {
        Orden.Add("enviar");
        if (AceptaTramas)
        {
            Enviadas.Add(trama);
        }

        return Task.FromResult(AceptaTramas);
    }

    public void Recibir(byte[] trama) => TramaRecibida?.Invoke(trama);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Datos de estacion simulados.</summary>
internal sealed class EstacionFalsa : IProveedorEstacionPacket
{
    public string Indicativo { get; set; } = "EA4ABC";

    public RegionItu Region { get; set; } = RegionItu.Region1;

    public NivelLicencia Nivel { get; set; } = NivelLicencia.Avanzado;

    public double PotenciaMaximaVatios { get; set; } = 50;

    public double? Latitud { get; set; } = 40.4168;

    public double? Longitud { get; set; } = -3.7038;

    public long? FrecuenciaRadioHz { get; set; }
}

/// <summary>Registro de tramas en memoria.</summary>
internal sealed class RegistroFalso : IRegistroTramas
{
    public List<RegistroTrama> Todas { get; } = new();

    public event Action<RegistroTrama>? Registrada;

    public void Registrar(RegistroTrama registro)
    {
        Todas.Add(registro);
        Registrada?.Invoke(registro);
    }

    public IReadOnlyList<RegistroTrama> Recientes(int maximo) => Todas.AsEnumerable().Reverse().Take(maximo).ToList();

    public IReadOnlyList<string> Ficheros() => Array.Empty<string>();
}

/// <summary>Emisor simulado: anota lo que se le pide y devuelve el resultado configurado.</summary>
internal sealed class EmisorFalso : IEmisorAprs
{
    public ResultadoTransmision Resultado { get; set; } = new(true, MotivoDenegacionTransmision.Ninguno);

    public List<(string Informacion, OrigenTransmision Origen, string Motivo, string? Destino, string? Ruta, int? Ssid)> Peticiones { get; } = new();

    public Task<ResultadoTransmision> EnviarAsync(string informacion, OrigenTransmision origen, string motivo, string? destino = null, string? ruta = null, int? ssid = null, IReservaTransmision? reserva = null, CancellationToken ct = default)
    {
        Peticiones.Add((informacion, origen, motivo, destino, ruta, ssid));
        return Task.FromResult(Resultado);
    }
}

/// <summary>Controlador de transmision simulado para probar baliza, digipeater e iGate sin radio.</summary>
internal sealed class ControladorFalso : IControladorTransmision
{
    public ResultadoTransmision Permiso { get; set; } = new(true, MotivoDenegacionTransmision.Ninguno);

    public List<SolicitudTransmision> Transmitidas { get; } = new();

    public EstadoTransmision Estado => new(true, true, null, 0, false);

    public event Action? EstadoCambiado;

    public IReservaTransmision? Reservar(string propietario, TimeSpan duracionMaxima, out string? ocupadoPor)
    {
        ocupadoPor = null;
        return null;
    }

    public ResultadoTransmision Comprobar(OrigenTransmision origen, IReservaTransmision? reserva = null) => Permiso;

    public Task<ResultadoTransmision> TransmitirAsync(SolicitudTransmision solicitud, IReservaTransmision? reserva = null, CancellationToken ct = default)
    {
        if (Permiso.Transmitida)
        {
            Transmitidas.Add(solicitud);
        }

        EstadoCambiado?.Invoke();
        return Task.FromResult(Permiso);
    }
}

/// <summary>Almacen de mensajes en memoria (sirve para comprobar la persistencia).</summary>
internal sealed class AlmacenMemoria : IAlmacenMensajesAprs
{
    public ContenidoMensajesAprs Guardado { get; private set; } = new();

    public int Guardados { get; private set; }

    public ContenidoMensajesAprs Cargar() => Guardado;

    public void Guardar(ContenidoMensajesAprs contenido)
    {
        Guardado = contenido;
        Guardados++;
    }
}

/// <summary>Interprete simulado: devuelve la interpretacion configurada por contenido.</summary>
internal sealed class InterpreteFalso : IInterpretePaqueteAprs
{
    public Dictionary<string, InterpretacionAprs> PorContenido { get; } = new();

    public InterpretacionAprs Interpretar(PaqueteAprs paquete) => PorContenido.TryGetValue(paquete.Contenido, out InterpretacionAprs? i) ? i : InterpretacionAprs.Vacia;
}

/// <summary>Construccion de dobles y tramas de prueba.</summary>
internal static class AyudantesPacket
{
    public static readonly DateTimeOffset Inicio = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    public static byte[] Trama(string texto)
    {
        TramaAx25 trama = ConversorAx25.DeTexto(texto) ?? throw new InvalidOperationException("Texto de prueba no valido: " + texto);
        return ConversorAx25.Codificar(trama);
    }

    public static TramaAx25 TramaAx(string texto) => ConversorAx25.DeTexto(texto) ?? throw new InvalidOperationException("Texto de prueba no valido: " + texto);

    public static ConfiguracionPacket ConfiguracionActiva()
    {
        ConfiguracionPacket c = new();
        c.Transmision.Activada = true;
        c.Transmision.AvisoLegalAceptado = true;
        c.Transmision.AvisoLegalRegion = "Region1";
        c.Transmision.RetardoPreviPttMs = 0;
        return c;
    }

    /// <summary>Coordinador de PTT simulado (Moq) que concede el PTT y anota el orden de las llamadas.</summary>
    public static Mock<ICoordinadorPtt> Ptt(List<string> orden, ResultadoPtt resultado = ResultadoPtt.Hecho, string? titular = null)
    {
        Mock<ICoordinadorPtt> ptt = new();
        ptt.Setup(p => p.ActivarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Callback(() => orden.Add("ptt-on"))
            .ReturnsAsync(new RespuestaPtt(resultado, titular ?? "interno:packet", string.Empty));
        ptt.Setup(p => p.LiberarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Callback(() => orden.Add("ptt-off"))
            .ReturnsAsync(new RespuestaPtt(ResultadoPtt.Hecho, null, string.Empty));
        return ptt;
    }
}
