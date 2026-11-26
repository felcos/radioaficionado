using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.Tests.Remoto;

/// <summary>Cliente SignalR del movil: conexion por ticket, reconexion con espera creciente, comandos, latido, version y suscripciones.</summary>
public sealed class ClienteRelayMovilTests
{
    private sealed class Entorno
    {
        public SesionFalsa Sesion { get; } = new();

        public FabricaFalsa Fabrica { get; } = new();

        public List<TimeSpan> Esperas { get; } = new();

        public ServicioConsumoDatos Consumo { get; }

        public ServicioAlertasMovil Alertas { get; }

        public ClienteRelayMovil Cliente { get; }

        public Entorno(TimeSpan? esperaRespuesta = null)
        {
            RelojManual reloj = new();
            ServicioAjustesMovil ajustes = new(new AlmacenLocalEnMemoria());
            Consumo = new ServicioConsumoDatos(ajustes, reloj);
            Alertas = new ServicioAlertasMovil(reloj, new VibracionNula(), ajustes);
            Cliente = new ClienteRelayMovil(
                Sesion, Fabrica, Consumo, Alertas, new TextosMovil(), NullLogger<ClienteRelayMovil>.Instance, reloj,
                (t, _) =>
                {
                    Esperas.Add(t);
                    return Task.CompletedTask;
                },
                esperaRespuesta ?? TimeSpan.FromSeconds(2));
        }

        public static async Task EsperarAsync(Func<bool> condicion, int milisegundos = 5000)
        {
            DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
            while (!condicion())
            {
                if (DateTime.UtcNow > limite)
                {
                    throw new TimeoutException("La condicion no se cumplio a tiempo.");
                }

                await Task.Delay(10);
            }
        }
    }

    private static void ResponderComandos(ConexionFalsa c) => c.AlRecibirComando = comando => c.Recibir("RecibirRespuestaComando", RespuestaRemotoRig.Exito(comando.Id));

    [Fact]
    public async Task Conectar_ConTicketValido_LlegaAConectadoYComprobaLaVersion()
    {
        // Arrange
        Entorno e = new();

        // Act
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Assert
        e.Cliente.VersionServidor.Should().NotBeNull();
        e.Cliente.Soporta("latido-ptt").Should().BeTrue();
        e.Fabrica.Conexiones[0].Invocaciones.Should().Contain(i => i.Metodo == "ObtenerVersion");
    }

    [Fact]
    public async Task Conectar_CadaIntentoUsaUnTicketDistinto()
    {
        // Arrange
        Entorno e = new();
        e.Fabrica.Configurar = c => c.FallarAlIniciar = e.Fabrica.Conexiones.Count < 2;

        // Act
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Assert
        e.Fabrica.Tickets.Distinct().Count().Should().Be(e.Fabrica.Tickets.Count).And.BeGreaterThan(2);
    }

    [Fact]
    public async Task Conectar_SiempreFalla_EsperaCrecienteConTopeDe30sYPausaTrasMasDe10Fallos()
    {
        // Arrange
        Entorno e = new();
        e.Fabrica.Configurar = c => c.FallarAlIniciar = true;

        // Act
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Pausado);

        // Assert
        e.Esperas.Select(t => (int)t.TotalSeconds).Should().Equal(1, 2, 4, 8, 16, 30, 30, 30, 30, 30);
    }

    [Fact]
    public async Task Reintentar_TrasLaPausa_VuelveAConectar()
    {
        // Arrange
        Entorno e = new();
        bool fallar = true;
        e.Fabrica.Configurar = c => c.FallarAlIniciar = fallar;
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Pausado);
        fallar = false;

        // Act
        await e.Cliente.ReintentarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Assert
        e.Cliente.Estado.Should().Be(EstadoConexionRelay.Conectado);
    }

    [Fact]
    public async Task Conexion_SeCorta_ReconectaSolaAvisaYPideDeNuevoLasSuscripciones()
    {
        // Arrange
        Entorno e = new();
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);
        await e.Cliente.SuscribirEspectroAsync(true, 2);
        await e.Cliente.SuscribirDecodificacionesAsync(true);
        int perdidas = 0;
        e.Cliente.ConexionPerdida += () => perdidas++;

        // Act
        e.Fabrica.Conexiones[0].Cerrar(new IOException("red"));
        await Entorno.EsperarAsync(() => e.Fabrica.Conexiones.Count == 2 && e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Assert
        perdidas.Should().Be(1);
        e.Fabrica.Conexiones[1].Invocaciones.Select(i => i.Metodo).Should().Contain("SuscribirEspectro").And.Contain("SuscribirDecodificaciones");
        e.Alertas.Alertas.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Reconexion_NoReanudaNingunaTransmision()
    {
        // Arrange
        Entorno e = new();
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);
        e.Fabrica.Conexiones[0].Cerrar();
        await Entorno.EsperarAsync(() => e.Fabrica.Conexiones.Count == 2 && e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Act
        IEnumerable<ComandoRemotoRig> enviados = e.Fabrica.Conexiones[1].Invocaciones
            .Where(i => i.Metodo == "EnviarComando").Select(i => (ComandoRemotoRig)i.Argumentos[0]!);

        // Assert
        enviados.Should().OnlyContain(c => c.Tipo == TipoComandoRig.ObtenerEstado);
    }

    [Fact]
    public async Task EnviarComando_ConRespuesta_DevuelveLaRespuestaCorrelacionada()
    {
        // Arrange
        Entorno e = new();
        e.Fabrica.Configurar = ResponderComandos;
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Act
        RespuestaRemotoRig respuesta = await e.Cliente.EnviarComandoAsync(TipoComandoRig.CambiarFrecuencia, new Dictionary<string, string> { ["valor"] = "14074000" });

        // Assert
        respuesta.Exitoso.Should().BeTrue();
        ComandoRemotoRig enviado = e.Fabrica.Conexiones[0].Invocaciones.Where(i => i.Metodo == "EnviarComando").Select(i => (ComandoRemotoRig)i.Argumentos[0]!).Last();
        enviado.UsuarioId.Should().Be("u1");
        enviado.Payload["valor"].Should().Be("14074000");
        respuesta.ComandoId.Should().Be(enviado.Id);
    }

    [Fact]
    public async Task EnviarComando_SinRespuesta_DevuelveSinRespuestaTrasElTiempoMaximo()
    {
        // Arrange
        Entorno e = new(TimeSpan.FromMilliseconds(80));
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Act
        RespuestaRemotoRig respuesta = await e.Cliente.EnviarComandoAsync(TipoComandoRig.CambiarFrecuencia, new Dictionary<string, string> { ["valor"] = "14074000" });

        // Assert
        respuesta.Exitoso.Should().BeFalse();
        respuesta.CodigoMensaje.Should().Be("sin_respuesta");
    }

    [Fact]
    public async Task EnviarComando_SinConexion_DevuelveErrorSinLanzar()
    {
        // Arrange
        Entorno e = new();

        // Act
        RespuestaRemotoRig respuesta = await e.Cliente.EnviarComandoAsync(TipoComandoRig.CambiarPtt, new Dictionary<string, string> { ["valor"] = "true" });

        // Assert
        respuesta.Exitoso.Should().BeFalse();
        respuesta.CodigoMensaje.Should().Be("sin_conexion");
    }

    [Fact]
    public async Task Conectar_AppAntigua_NoEjecutaComandos()
    {
        // Arrange
        Entorno e = new();
        e.Fabrica.Configurar = c => c.Version = new VersionProtocoloRelay(1, "9.0.0", new[] { "latido-ptt" }, "https://ejemplo.test/app");

        // Act
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.VersionAntigua);
        RespuestaRemotoRig respuesta = await e.Cliente.EnviarComandoAsync(TipoComandoRig.CambiarPtt, new Dictionary<string, string> { ["valor"] = "true" });

        // Assert
        respuesta.CodigoMensaje.Should().Be("version_antigua");
        e.Fabrica.Conexiones[0].Invocaciones.Should().NotContain(i => i.Metodo == "EnviarComando");
    }

    [Fact]
    public async Task Conectar_SesionCaducada_NoIntentaConectar()
    {
        // Arrange
        Entorno e = new();
        e.Sesion.Estado = EstadoSesion.Caducada;

        // Act
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.SesionCaducada);

        // Assert
        e.Fabrica.Conexiones.Should().BeEmpty();
    }

    [Fact]
    public async Task SesionTerminada_PasaASesionCaducada()
    {
        // Arrange
        Entorno e = new();
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Act
        e.Sesion.Terminar();

        // Assert
        e.Cliente.Estado.Should().Be(EstadoConexionRelay.SesionCaducada);
    }

    [Fact]
    public async Task LatidoPtt_EnviaElComandoDeLatidoPorElHub()
    {
        // Arrange
        Entorno e = new();
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Act
        e.Cliente.EnviarLatidoPtt();

        // Assert
        e.Fabrica.Conexiones[0].Invocaciones.Where(i => i.Metodo == "EnviarComando")
            .Select(i => ((ComandoRemotoRig)i.Argumentos[0]!).Tipo).Should().Contain(TipoComandoRig.LatidoPtt);
    }

    [Fact]
    public async Task Eventos_EstadoEspectroDecodificacionYServicio_SeReemitenYContabilizanDatos()
    {
        // Arrange
        Entorno e = new();
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);
        ConexionFalsa conexion = e.Fabrica.Conexiones[0];
        EstadoRigRemotoDto? estado = null;
        LineaEspectroRemotaDto? linea = null;
        MensajeDecodificadoRemotoDto? mensaje = null;
        bool? servicio = null;
        e.Cliente.EstadoRigRecibido += x => estado = x;
        e.Cliente.LineaEspectroRecibida += x => linea = x;
        e.Cliente.MensajeRecibido += x => mensaje = x;
        e.Cliente.ServicioConectadoCambiado += x => servicio = x;

        // Act
        conexion.Recibir("RecibirEstadoRig", RelayFalso.EstadoRig(7_074_000));
        conexion.Recibir("RecibirLineaEspectro", new LineaEspectroRemotaDto(new byte[1000], 3, 7_000_000));
        conexion.Recibir("RecibirMensajeDecodificado", new MensajeDecodificadoRemotoDto(DateTime.UtcNow, 1000, -5, 0.1, "FT8", "CQ EA4ABC IN80", "EA4ABC", null, "IN80", null, "texto"));
        conexion.Recibir("RecibirConexionServicio", true);

        // Assert
        estado!.FrecuenciaHz.Should().Be(7_074_000);
        linea!.MagnitudesComprimidas.Length.Should().Be(1000);
        mensaje!.Texto.Should().Contain("CQ");
        servicio.Should().BeTrue();
        e.Cliente.UltimoEstadoRig!.FrecuenciaHz.Should().Be(7_074_000);
        e.Consumo.RecibidosSesion.Should().BeGreaterThan(1000);
    }

    [Fact]
    public async Task ServicioDeCasa_SeDesconecta_AvisaDentroDeLaApp()
    {
        // Arrange
        Entorno e = new();
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);
        ConexionFalsa conexion = e.Fabrica.Conexiones[0];
        conexion.Recibir("RecibirConexionServicio", true);

        // Act
        conexion.Recibir("RecibirConexionServicio", false);

        // Assert
        e.Cliente.ServicioDisponible.Should().BeFalse();
        e.Alertas.Alertas.Should().Contain(a => a.Texto.Contains("desconectado"));
    }

    [Fact]
    public async Task Desconectar_CierraLaConexionYDejaElEstadoDesconectado()
    {
        // Arrange
        Entorno e = new();
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);

        // Act
        await e.Cliente.DesconectarAsync();

        // Assert
        e.Cliente.Estado.Should().Be(EstadoConexionRelay.Desconectado);
        e.Fabrica.Conexiones[0].Detenciones.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Desconectar_ConUnComandoPendiente_LoCompletaConError()
    {
        // Arrange
        Entorno e = new(TimeSpan.FromSeconds(10));
        await e.Cliente.ConectarAsync();
        await Entorno.EsperarAsync(() => e.Cliente.Estado == EstadoConexionRelay.Conectado);
        Task<RespuestaRemotoRig> pendiente = e.Cliente.EnviarComandoAsync(TipoComandoRig.CambiarFrecuencia, new Dictionary<string, string> { ["valor"] = "14074000" });

        // Act
        await e.Cliente.DesconectarAsync();
        RespuestaRemotoRig respuesta = await pendiente.WaitAsync(TimeSpan.FromSeconds(3));

        // Assert
        respuesta.Exitoso.Should().BeFalse();
    }

    [Fact]
    public void FormatearFrecuencia_UsaPuntosDeMillares()
    {
        // Act
        string texto = ClienteRelayMovil.FormatearFrecuencia(14_074_000);

        // Assert
        texto.Should().Be("14.074.000");
    }
}
