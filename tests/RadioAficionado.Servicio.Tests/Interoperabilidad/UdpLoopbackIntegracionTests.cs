using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Protocolo;

namespace RadioAficionado.Servicio.Tests.Interoperabilidad;

/// <summary>Emisor y receptor UDP sobre sockets reales en el bucle local.</summary>
[Trait("Category", "Integration")]
public sealed class UdpLoopbackIntegracionTests
{
    private static Qso CrearQso()
    {
        Qso qso = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddMinutes(-3), Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, "-10", 5, new Localizador("JO31"), "prueba");
        qso.Completar(DateTimeOffset.UtcNow.AddMinutes(-2), "-12");
        return qso;
    }

    private static async Task<List<MensajeWsjtxRecibido>> RecibirVariosAsync(UdpClient cliente, int cantidad, int milisegundos = 4000)
    {
        List<MensajeWsjtxRecibido> lista = new();
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (lista.Count < cantidad && DateTime.UtcNow < limite)
        {
            byte[]? datos = await ApoyoRed.RecibirAsync(cliente, 500);
            if (datos is null)
            {
                continue;
            }

            ResultadoAnalisisWsjtx analisis = AnalizadorMensajesWsjtx.Analizar(datos);
            if (analisis.Mensaje is not null)
            {
                lista.Add(analisis.Mensaje);
            }
        }

        return lista;
    }

    [Fact]
    public async Task Emisor_AlArrancar_EmiteLatidoYEstadoConCamposCorrectosDesdeUnPuertoEfimero()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puertoDestino = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puertoDestino}" });
        await banco.ConfigurarEstacionAsync("EA4TST", "IN80");
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();

        // Act
        await emisor.StartAsync(CancellationToken.None);
        List<MensajeWsjtxRecibido> mensajes = await RecibirVariosAsync(destino, 2);
        int puertoLocal = emisor.PuertoLocal;
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        mensajes.Select(m => m.Tipo).Should().Contain(new[] { TipoMensajeWsjtx.Heartbeat, TipoMensajeWsjtx.Status });
        MensajeHeartbeat latido = (MensajeHeartbeat)mensajes.First(m => m.Tipo == TipoMensajeWsjtx.Heartbeat).Carga;
        latido.MaxSchemaVersion.Should().Be(3);
        latido.Id.Should().Be("RadioAficionado");
        MensajeStatus estado = (MensajeStatus)mensajes.First(m => m.Tipo == TipoMensajeWsjtx.Status).Carga;
        estado.DeCall.Should().Be("EA4TST");
        estado.DeGrid.Should().Be("IN80");
        estado.Modo.Should().Be("FT8");
        puertoLocal.Should().BeGreaterThan(0).And.NotBe(2237).And.NotBe(puertoDestino, "el emisor usa un puerto efimero y no ocupa el puerto de los destinos");
    }

    [Fact]
    public async Task Emisor_AlGuardarUnContacto_EmiteElAvisoDeContactoRegistradoYElAdifEnMenosDeUnSegundo()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();
        await emisor.StartAsync(CancellationToken.None);
        await RecibirVariosAsync(destino, 2);
        Qso qso = CrearQso();

        // Act
        DateTime inicio = DateTime.UtcNow;
        banco.Publicador.NotificarGuardado(qso, "local");
        List<MensajeWsjtxRecibido> mensajes = await RecibirVariosAsync(destino, 2, 1000);
        TimeSpan tardanza = DateTime.UtcNow - inicio;
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        mensajes.Select(m => m.Tipo).Should().Contain(new[] { TipoMensajeWsjtx.QSOLogged, TipoMensajeWsjtx.LoggedADIF });
        MensajeQsoLogged logged = (MensajeQsoLogged)mensajes.First(m => m.Tipo == TipoMensajeWsjtx.QSOLogged).Carga;
        logged.DxCall.Should().Be("DL1ABC");
        logged.TxFrequencyHz.Should().Be(14_074_000);
        logged.Mode.Should().Be("FT8");
        MensajeLoggedAdif adif = (MensajeLoggedAdif)mensajes.First(m => m.Tipo == TipoMensajeWsjtx.LoggedADIF).Carga;
        adif.Adif.Should().Contain("DL1ABC").And.Contain("<EOR>");
        tardanza.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Emisor_ContactoQueEntroPorUdp_NoSeDevuelveComoEco()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();
        await emisor.StartAsync(CancellationToken.None);
        await RecibirVariosAsync(destino, 2);

        // Act
        banco.Publicador.NotificarGuardado(CrearQso(), "udp");
        List<MensajeWsjtxRecibido> mensajes = await RecibirVariosAsync(destino, 1, 800);
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        mensajes.Should().NotContain(m => m.Tipo == TipoMensajeWsjtx.QSOLogged);
    }

    [Fact]
    public async Task Emisor_AlApagarse_EmiteElMensajeDeCierre()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();
        await emisor.StartAsync(CancellationToken.None);
        await RecibirVariosAsync(destino, 2);

        // Act
        await emisor.StopAsync(CancellationToken.None);
        List<MensajeWsjtxRecibido> mensajes = await RecibirVariosAsync(destino, 1, 2000);

        // Assert
        mensajes.Should().Contain(m => m.Tipo == TipoMensajeWsjtx.Close);
    }

    [Fact]
    public async Task Emisor_VariosDestinos_CadaMensajeLlegaATodos()
    {
        // Arrange
        using UdpClient uno = new(new IPEndPoint(IPAddress.Loopback, 0));
        using UdpClient dos = new(new IPEndPoint(IPAddress.Loopback, 0));
        int p1 = ((IPEndPoint)uno.Client.LocalEndPoint!).Port;
        int p2 = ((IPEndPoint)dos.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{p1}", $"127.0.0.1:{p2}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();

        // Act
        await emisor.StartAsync(CancellationToken.None);
        List<MensajeWsjtxRecibido> aUno = await RecibirVariosAsync(uno, 2);
        List<MensajeWsjtxRecibido> aDos = await RecibirVariosAsync(dos, 2);
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        aUno.Select(m => m.Tipo).Should().Contain(TipoMensajeWsjtx.Heartbeat);
        aDos.Select(m => m.Tipo).Should().Contain(TipoMensajeWsjtx.Heartbeat);
    }

    [Fact]
    public async Task Emisor_DestinoSinNadieEscuchando_SigueFuncionandoSinCaerse()
    {
        // Arrange
        int puertoCerrado = ApoyoRed.PuertoLibre();
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puertoCerrado}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();

        // Act
        await emisor.StartAsync(CancellationToken.None);
        await ApoyoRed.EsperarAsync(() => banco.Monitor.Estadisticas().Emitidos >= 2);
        banco.Publicador.NotificarGuardado(CrearQso(), "local");
        bool emitio = await ApoyoRed.EsperarAsync(() => banco.Monitor.Estadisticas().Emitidos >= 4);
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        emitio.Should().BeTrue("el emisor sigue emitiendo aunque nadie escuche en el destino");
    }

    [Fact]
    public async Task Emisor_DestinoQueResponde_ConEsquemaMenor_SeEmiteConEseEsquema()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();
        await emisor.StartAsync(CancellationToken.None);
        byte[]? primero = await ApoyoRed.RecibirAsync(destino);
        primero.Should().NotBeNull();
        AnalizadorMensajesWsjtx.Analizar(primero!).Mensaje!.Esquema.Should().Be(3);

        // Act: el destino contesta con un latido de esquema 2 (el servidor no soporta el 3)
        byte[] respuesta = EscritorMensajeWsjtx.SerializarHeartbeat(new MensajeHeartbeat("GridTracker", 2, "1", ""), 2);
        await destino.SendAsync(respuesta, respuesta.Length, new IPEndPoint(IPAddress.Loopback, emisor.PuertoLocal));
        await ApoyoRed.EsperarAsync(() => banco.Monitor.Obtener().Any(e => e.Direccion == "in" && e.Tipo == "Heartbeat"));
        banco.Publicador.NotificarGuardado(CrearQso(), "local");
        List<MensajeWsjtxRecibido> posteriores = await RecibirVariosAsync(destino, 6, 1500);
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        posteriores.Should().Contain(m => m.Tipo == TipoMensajeWsjtxLogged());
        posteriores.Where(m => m.Tipo == TipoMensajeWsjtx.QSOLogged).Should().OnlyContain(m => m.Esquema == 2);
    }

    private static TipoMensajeWsjtx TipoMensajeWsjtxLogged() => TipoMensajeWsjtx.QSOLogged;

    [Fact]
    public async Task Emisor_Decodificacion_SeEmiteConElCaracterDeModoYLaHoraUtc()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();
        await emisor.StartAsync(CancellationToken.None);
        await RecibirVariosAsync(destino, 2);
        DateTimeOffset hora = new(2026, 11, 24, 13, 45, 15, TimeSpan.FromHours(1));
        MensajeDecodificado decodificada = new(hora, 1234, -9, 0.3, ModoOperacion.FT8, "CQ DL1ABC JO31");

        // Act
        banco.Decodificador.Raise(d => d.MensajeDecodificadoRecibido += null, banco.Decodificador.Object, decodificada);
        List<MensajeWsjtxRecibido> mensajes = await RecibirVariosAsync(destino, 1, 1500);
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        MensajeDecode decode = (MensajeDecode)mensajes.Single(m => m.Tipo == TipoMensajeWsjtx.Decode).Carga;
        decode.Mode.Should().Be("~");
        decode.TimeMs.Should().Be((uint)(12 * 3600 + 45 * 60 + 15) * 1000, "la hora se emite en UTC (13:45 con desfase +1 son las 12:45 UTC)");
        decode.New.Should().BeTrue();
        decode.Message.Should().Be("CQ DL1ABC JO31");
    }

    [Fact]
    public async Task Emisor_ModoDemoActivo_NoEmiteDecodificacionesNiContactosYMarcaElId()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        banco.Demo.Establecer(true);
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();

        // Act
        await emisor.StartAsync(CancellationToken.None);
        List<MensajeWsjtxRecibido> iniciales = await RecibirVariosAsync(destino, 2);
        banco.Decodificador.Raise(d => d.MensajeDecodificadoRecibido += null, banco.Decodificador.Object, new MensajeDecodificado(DateTimeOffset.UtcNow, 1000, -5, 0.1, ModoOperacion.FT8, "CQ DL1ABC JO31"));
        banco.Publicador.NotificarGuardado(CrearQso(), "local");
        List<MensajeWsjtxRecibido> despues = await RecibirVariosAsync(destino, 1, 800);
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        iniciales.Should().OnlyContain(m => m.Id.EndsWith("-DEMO", StringComparison.Ordinal));
        despues.Should().NotContain(m => m.Tipo == TipoMensajeWsjtx.Decode || m.Tipo == TipoMensajeWsjtx.QSOLogged);
    }

    [Fact]
    public async Task Emisor_RecibeLaOrdenDeReplay_ReemiteLasDecodificacionesConNewFalso()
    {
        // Arrange
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" });
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();
        await emisor.StartAsync(CancellationToken.None);
        await RecibirVariosAsync(destino, 2);
        banco.Decodificador.Raise(d => d.MensajeDecodificadoRecibido += null, banco.Decodificador.Object, new MensajeDecodificado(DateTimeOffset.UtcNow, 1000, -5, 0.1, ModoOperacion.FT8, "CQ DL1ABC JO31"));
        await RecibirVariosAsync(destino, 1, 1000);

        // Act
        byte[] replay = EscritorMensajeWsjtx.SerializarReplay(new MensajeReplay("RadioAficionado"), 3);
        await destino.SendAsync(replay, replay.Length, new IPEndPoint(IPAddress.Loopback, emisor.PuertoLocal));
        List<MensajeWsjtxRecibido> mensajes = await RecibirVariosAsync(destino, 2, 2000);
        await emisor.StopAsync(CancellationToken.None);

        // Assert
        MensajeDecode repetida = (MensajeDecode)mensajes.First(m => m.Tipo == TipoMensajeWsjtx.Decode).Carga;
        repetida.New.Should().BeFalse();
        mensajes.Should().Contain(m => m.Tipo == TipoMensajeWsjtx.Status);
    }

    [Fact]
    public async Task Receptor_Desactivado_NoAbreNingunPuerto()
    {
        // Arrange
        int puerto = ApoyoRed.PuertoLibre();
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c => c.Udp.PuertoReceptor = puerto);
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();

        // Act
        await receptor.StartAsync(CancellationToken.None);
        await Task.Delay(300);
        Action ocupar = () => { using UdpClient prueba = new(new IPEndPoint(IPAddress.Loopback, puerto)); };
        await receptor.StopAsync(CancellationToken.None);

        // Assert
        ocupar.Should().NotThrow("con el receptor desactivado no se escucha en ningun puerto");
        receptor.PuertoEscuchando.Should().Be(0);
    }

    [Fact]
    public async Task Receptor_Activo_RecibeDecodificacionesEnElRosterDesdeUnSocketReal()
    {
        // Arrange
        int puerto = ApoyoRed.PuertoLibre();
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c =>
        {
            c.Udp.ReceptorActivo = true;
            c.Udp.PuertoReceptor = puerto;
        });
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        await receptor.StartAsync(CancellationToken.None);
        await ApoyoRed.EsperarAsync(() => receptor.PuertoEscuchando == puerto);
        using UdpClient wsjtx = new(new IPEndPoint(IPAddress.Loopback, 0));
        uint ahora = (uint)Math.Max(1000, DateTime.UtcNow.TimeOfDay.TotalMilliseconds - 1000);
        byte[] decode = EscritorMensajeWsjtx.SerializarDecode(new MensajeDecode("WSJT-X", true, ahora, -10, 0.2, 1500, "~", "CQ DL1ABC JO31", false, false), 3);

        // Act
        DateTime inicio = DateTime.UtcNow;
        await wsjtx.SendAsync(decode, decode.Length, new IPEndPoint(IPAddress.Loopback, puerto));
        bool aparecio = await ApoyoRed.EsperarAsync(() => banco.Roster.Total == 1, 2000);
        TimeSpan tardanza = DateTime.UtcNow - inicio;
        await receptor.StopAsync(CancellationToken.None);

        // Assert
        aparecio.Should().BeTrue();
        tardanza.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Receptor_200DatagramasHostilesPorElSocket_SeDescartanSinAfectarAlTraficoValido()
    {
        // Arrange
        int puerto = ApoyoRed.PuertoLibre();
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c =>
        {
            c.Udp.ReceptorActivo = true;
            c.Udp.PuertoReceptor = puerto;
            c.Udp.MaxDatagramasPorSegundo = 10_000;
        });
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        await receptor.StartAsync(CancellationToken.None);
        await ApoyoRed.EsperarAsync(() => receptor.PuertoEscuchando == puerto);
        using UdpClient emisor = new(new IPEndPoint(IPAddress.Loopback, 0));
        IPEndPoint destino = new(IPAddress.Loopback, puerto);
        Random azar = new(5);

        // Act
        // UDP no garantiza la entrega: 200 datagramas de hasta 4000 bytes enviados sin pausa desbordan el buffer de recepcion del sistema (64 KB)
        // y el sistema descarta en silencio, sobre todo con la maquina cargada (era el fallo intermitente de esta prueba). Se envian a
        // rafagas de 10 con una pausa para que el receptor las vaya vaciando, y la prueba no cuenta los datagramas que el SISTEMA pierde.
        for (int i = 0; i < 200; i++)
        {
            byte[] basura = new byte[azar.Next(1, i % 10 == 0 ? 4000 : 1500)];
            azar.NextBytes(basura);
            await emisor.SendAsync(basura, basura.Length, destino);
            if (i % 10 == 9)
            {
                await Task.Delay(5);
            }
        }

        await ApoyoRed.EsperarAsync(() =>
        {
            EstadisticasUdp parcial = banco.Monitor.Estadisticas();
            return parcial.DescartadosMalformados + parcial.DescartadosTamano + parcial.TiposDesconocidos + parcial.DescartadosFrecuencia > 150;
        }, 4000);

        uint ahora = (uint)Math.Max(1000, DateTime.UtcNow.TimeOfDay.TotalMilliseconds - 1000);
        byte[] valido = EscritorMensajeWsjtx.SerializarDecode(new MensajeDecode("WSJT-X", true, ahora, -10, 0.2, 1500, "~", "CQ DL1ABC JO31", false, false), 3);
        bool aparecio = false;
        for (int intento = 0; intento < 3 && !aparecio; intento++)
        {
            // El mismo mensaje valido repetido solo actualiza la misma estacion del roster (Total sigue en 1).
            await emisor.SendAsync(valido, valido.Length, destino);
            aparecio = await ApoyoRed.EsperarAsync(() => banco.Roster.Total == 1, 1500);
        }
        await receptor.StopAsync(CancellationToken.None);

        // Assert
        aparecio.Should().BeTrue("el trafico valido sigue funcionando tras los datagramas hostiles");
        EstadisticasUdp e = banco.Monitor.Estadisticas();
        (e.DescartadosMalformados + e.DescartadosTamano + e.TiposDesconocidos + e.DescartadosFrecuencia).Should().BeGreaterThan(150);
    }

    [Fact]
    public async Task Receptor_PuertoOcupadoPorOtraAplicacion_ExplicaElConflictoYProponeAlternativas()
    {
        // Arrange
        using UdpClient otraAplicacion = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)otraAplicacion.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c =>
        {
            c.Udp.ReceptorActivo = true;
            c.Udp.PuertoReceptor = puerto;
        });
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();

        // Act
        await receptor.StartAsync(CancellationToken.None);
        bool diagnostico = await ApoyoRed.EsperarAsync(() => banco.Monitor.ObtenerDiagnosticos().Any(d => d.Componente == "receptor" && d.Estado == "error"));
        await receptor.StopAsync(CancellationToken.None);

        // Assert
        diagnostico.Should().BeTrue();
        DiagnosticoUdp d1 = banco.Monitor.ObtenerDiagnosticos().First(d => d.Componente == "receptor");
        d1.Causa.Should().Contain("ocupado");
        d1.Accion.Should().Contain("puerto");
    }

    [Fact]
    public async Task Receptor_ConElPuertoOcupado_ElEmisorSigueFuncionando()
    {
        // Arrange: otra aplicacion (GridTracker) ocupa el puerto de entrada y escucha tambien como destino del emisor
        using UdpClient gridTracker = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)gridTracker.Client.LocalEndPoint!).Port;
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c =>
        {
            c.Udp.ReceptorActivo = true;
            c.Udp.PuertoReceptor = puerto;
            c.Udp.Destinos = new List<string> { $"127.0.0.1:{puerto}" };
        });
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        using EmisorUdpWsjtx emisor = banco.CrearEmisor();

        // Act
        await receptor.StartAsync(CancellationToken.None);
        await emisor.StartAsync(CancellationToken.None);
        List<MensajeWsjtxRecibido> mensajes = await RecibirVariosAsync(gridTracker, 2);
        await emisor.StopAsync(CancellationToken.None);
        await receptor.StopAsync(CancellationToken.None);

        // Assert
        mensajes.Select(m => m.Tipo).Should().Contain(TipoMensajeWsjtx.Heartbeat);
    }

    [Fact]
    public async Task Receptor_ResponderAUnaDecodificacion_EnviaElReplyAlClienteDeOrigenConSusDatos()
    {
        // Arrange
        int puerto = ApoyoRed.PuertoLibre();
        BancoInterop banco = new();
        await banco.ConfigurarAsync(c =>
        {
            c.Udp.ReceptorActivo = true;
            c.Udp.PuertoReceptor = puerto;
        });
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        await receptor.StartAsync(CancellationToken.None);
        await ApoyoRed.EsperarAsync(() => receptor.PuertoEscuchando == puerto);
        using UdpClient wsjtx = new(new IPEndPoint(IPAddress.Loopback, 0));
        uint ahora = (uint)Math.Max(1000, DateTime.UtcNow.TimeOfDay.TotalMilliseconds - 1000);
        byte[] decode = EscritorMensajeWsjtx.SerializarDecode(new MensajeDecode("WSJT-X", true, ahora, -10, 0.2, 1500, "~", "CQ DL1ABC JO31", false, false), 3);
        await wsjtx.SendAsync(decode, decode.Length, new IPEndPoint(IPAddress.Loopback, puerto));
        await ApoyoRed.EsperarAsync(() => banco.Roster.Total == 1);
        ServicioRespuestaRoster respuesta = new(banco.Roster, banco.Operacion.Object, receptor, banco.Monitor);

        // Act
        ServicioRespuestaRoster.Resultado? resultado = await respuesta.ResponderAsync(banco.Roster.ObtenerEstaciones().Single().Clave, CancellationToken.None);
        byte[]? recibido = await ApoyoRed.RecibirAsync(wsjtx);
        await receptor.StopAsync(CancellationToken.None);

        // Assert
        resultado!.Via.Should().Be("udp");
        resultado.Correcto.Should().BeTrue();
        MensajeReply reply = (MensajeReply)AnalizadorMensajesWsjtx.Analizar(recibido!).Mensaje!.Carga;
        reply.Id.Should().Be("WSJT-X");
        reply.Message.Should().Be("CQ DL1ABC JO31");
        reply.TimeMs.Should().Be(ahora);
        reply.Mode.Should().Be("~");
    }

    [Fact]
    public async Task Respuesta_ConLaDecodificacionPropia_PreparaLaRespuestaLocal()
    {
        // Arrange
        BancoInterop banco = new();
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        EstacionRoster estacion = banco.Roster.Registrar(new DecodificacionRoster("DL1ABC", null, DateTimeOffset.UtcNow, "CQ DL1ABC JO31", "JO31", -8, 0.1, 1500, BandaRadio.Banda20m, ModoOperacion.FT8, "local", AnalizadorMensajeCq.AnalizarCq("CQ DL1ABC JO31"), null));
        ServicioRespuestaRoster respuesta = new(banco.Roster, banco.Operacion.Object, receptor, banco.Monitor);

        // Act
        ServicioRespuestaRoster.Resultado? resultado = await respuesta.ResponderAsync(estacion.Clave, CancellationToken.None);

        // Assert
        resultado!.Via.Should().Be("local");
        banco.Operacion.Verify(o => o.SeleccionarEstacionAsync("DL1ABC", It.IsAny<string?>(), -8, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Respuesta_EstacionInexistente_DevuelveNulo()
    {
        // Arrange
        BancoInterop banco = new();
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        ServicioRespuestaRoster respuesta = new(banco.Roster, banco.Operacion.Object, receptor, banco.Monitor);

        // Act
        ServicioRespuestaRoster.Resultado? resultado = await respuesta.ResponderAsync("NOEXISTE|20m", CancellationToken.None);

        // Assert
        resultado.Should().BeNull();
    }

    [Fact]
    public void ResolverDestinos_InvalidosYRepetidos_SeIgnoran()
    {
        // Arrange
        RadioAficionado.Dominio.Configuracion.ConfiguracionUdpWsjtx config = new()
        {
            Destinos = new List<string> { "127.0.0.1:2237", "127.0.0.1:2237", "no valido", "localhost:2238", "256.1.1.1:99", "10.0.0.1:0" }
        };

        // Act
        List<IPEndPoint> destinos = EmisorUdpWsjtx.ResolverDestinos(config);

        // Assert
        destinos.Should().HaveCount(2);
        destinos.Select(d => d.Port).Should().BeEquivalentTo(new[] { 2237, 2238 });
    }

    [Fact]
    public void Texto_ElMonitorNoRegistraControlesPeligrosos()
    {
        // Arrange
        MonitorUdp monitor = new();

        // Act
        monitor.Registrar("in", "Decode", "127.0.0.1:1", 10, "linea\r\ncon\u0007control");
        string texto = monitor.ComoTexto();

        // Assert
        texto.Should().NotContain("\u0007");
        Encoding.UTF8.GetByteCount(texto).Should().BeGreaterThan(0);
    }
}
