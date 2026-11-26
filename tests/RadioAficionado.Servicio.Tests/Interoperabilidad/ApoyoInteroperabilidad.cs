using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Servicios;
using RadioAficionado.Servicio.Tests.Integracion;

namespace RadioAficionado.Servicio.Tests.Interoperabilidad;

/// <summary>Banco de pruebas con los servicios de interoperabilidad ya montados con dobles.</summary>
internal sealed class BancoInterop : IAsyncDisposable
{
    public ConfiguracionEnMemoriaServicio Configuracion { get; } = new();

    public ProveedorAjustesInterop Ajustes { get; }

    public MonitorUdp Monitor { get; } = new();

    public Mock<IEvaluadorNecesidades> Evaluador { get; } = new();

    public RosterEnVivo Roster { get; }

    public Mock<IServicioOperacionDigital> Operacion { get; } = new();

    public Mock<IServicioImportacionContactos> Importador { get; } = new();

    public ProcesadorMensajesUdp Procesador { get; }

    public PublicadorQsoGuardado Publicador { get; } = new();

    public RegistroModoDemo Demo { get; } = new();

    public Mock<IRegistroDecodificadores> Decodificadores { get; } = new();

    public Mock<IDecodificadorDigital> Decodificador { get; } = new();

    public ServicioEstadoOperacion Estado { get; }

    public BancoInterop()
    {
        Ajustes = new ProveedorAjustesInterop(Configuracion, NullLogger<ProveedorAjustesInterop>.Instance);

        Evaluador
            .Setup(e => e.Evaluar(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<RadioAficionado.Dominio.ObjetosDeValor.BandaRadio?>(), It.IsAny<RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion?>()))
            .Returns((string indicativo, string? grid, RadioAficionado.Dominio.ObjetosDeValor.BandaRadio? banda, RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion? modo) =>
                new NecesidadIndicativo(indicativo.ToUpperInvariant(), null, true, null, false, grid, null, new List<CategoriaNecesidad>(), false));
        Roster = new RosterEnVivo(Evaluador.Object);

        Operacion.Setup(o => o.EstadoActual).Returns(new EstadoSecuencia(FaseQsoFt8.Inactivo, null, null, null, null, null, false, false, false, true));
        Operacion.Setup(o => o.DetenerTxAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Operacion.Setup(o => o.SeleccionarEstacionAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Operacion.Setup(o => o.SeleccionarMensajeTxAsync(It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        Importador
            .Setup(i => i.ImportarContactoAsync(It.IsAny<ContactoEntrante>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DetalleContactoEntrante(ResultadoContactoEntrante.Guardado, null, Guid.NewGuid()));
        Importador
            .Setup(i => i.ImportarAdifAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResumenImportacion(1, 0, 0, new List<string>()));

        ServiceCollection servicios = new();
        servicios.AddScoped(_ => Importador.Object);
        IServiceScopeFactory ambitos = servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

        Procesador = new ProcesadorMensajesUdp(Roster, Operacion.Object, Monitor, Ajustes, ambitos, NullLogger<ProcesadorMensajesUdp>.Instance);

        Decodificador.Setup(d => d.Modo).Returns(RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion.FT8);
        Decodificadores.Setup(d => d.ObtenerTodos()).Returns(new List<IDecodificadorDigital> { Decodificador.Object });

        Mock<IAudioPipeline> audio = new();
        Mock<IServicioWaterfall> waterfall = new();
        Estado = new ServicioEstadoOperacion(audio.Object, waterfall.Object, NullLogger<ServicioEstadoOperacion>.Instance);
    }

    public async Task ConfigurarAsync(Action<ConfiguracionInteroperabilidad> cambio)
    {
        ConfiguracionCompleta completa = await Configuracion.CargarAsync();
        cambio(completa.Interoperabilidad);
        await Configuracion.GuardarAsync(completa);
        await Ajustes.RecargarAsync();
    }

    public async Task ConfigurarEstacionAsync(string indicativo, string localizador)
    {
        ConfiguracionCompleta completa = await Configuracion.CargarAsync();
        completa.Estacion.IndicativoPropio = indicativo;
        completa.Estacion.Localizador = localizador;
        await Configuracion.GuardarAsync(completa);
        await Ajustes.RecargarAsync();
    }

    public EmisorUdpWsjtx CrearEmisor(RegistradorEntregas? registrador = null)
    {
        return new EmisorUdpWsjtx(Ajustes, Estado, Operacion.Object, Decodificadores.Object, Publicador, Monitor, Procesador, Demo, NullLogger<EmisorUdpWsjtx>.Instance, registrador);
    }

    public ReceptorUdpWsjtx CrearReceptor()
    {
        return new ReceptorUdpWsjtx(Ajustes, Procesador, Monitor, NullLogger<ReceptorUdpWsjtx>.Instance);
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}

internal static class ApoyoRed
{
    private static readonly object _cerrojoPuertos = new();
    private static readonly HashSet<int> _puertosEntregados = new();

    /// <summary>
    /// Busca un puerto libre (UDP y TCP a la vez) en el bucle local. Causa raiz del test intermitente: el patron "abrir el puerto 0,
    /// leer el numero y cerrarlo" deja una ventana en la que otra clase de pruebas, que xUnit ejecuta en paralelo, recibe el mismo
    /// puerto efimero del sistema operativo. Aqui cada puerto se entrega UNA sola vez en todo el proceso de pruebas (cerrojo y registro)
    /// y solo se acepta si esta libre en los dos protocolos.
    /// </summary>
    public static int PuertoLibre()
    {
        string ultimoFallo = "ninguno";
        lock (_cerrojoPuertos)
        {
            for (int intento = 0; intento < 1000; intento++)
            {
                int puerto;
                try
                {
                    using UdpClient udp = new(new IPEndPoint(IPAddress.Loopback, 0));
                    puerto = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
                    if (_puertosEntregados.Contains(puerto))
                    {
                        continue;
                    }

                    TcpListener tcp = new(IPAddress.Loopback, puerto);
                    tcp.Start();
                    tcp.Stop();
                }
                catch (SocketException excepcion)
                {
                    ultimoFallo = excepcion.SocketErrorCode.ToString();
                    continue;
                }

                _puertosEntregados.Add(puerto);
                return puerto;
            }
        }

        throw new InvalidOperationException("No se encontro un puerto libre tras 1000 intentos (ultimo fallo de socket: " + ultimoFallo + ", puertos ya entregados: " + _puertosEntregados.Count + ").");
    }

    public static async Task<bool> EsperarAsync(Func<bool> condicion, int milisegundos = 4000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (condicion())
            {
                return true;
            }

            await Task.Delay(20);
        }

        return condicion();
    }

    public static async Task<byte[]?> RecibirAsync(UdpClient cliente, int milisegundos = 3000)
    {
        using CancellationTokenSource limite = new(milisegundos);
        try
        {
            UdpReceiveResult resultado = await cliente.ReceiveAsync(limite.Token);
            return resultado.Buffer;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
