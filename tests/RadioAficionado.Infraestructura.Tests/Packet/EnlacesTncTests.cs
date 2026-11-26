using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Nativo.Packet;

namespace RadioAficionado.Infraestructura.Tests.Packet;

/// <summary>
/// Enlaces con el TNC (KISS por TCP y serie, AGW) con un TNC simulado en loopback: tramas, tramas partidas, reconexion con espera creciente y tope,
/// disyuntor, limites de tamano y frecuencia, puerto serie ocupado y protocolo AGW. Nunca se transmite nada de verdad.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EnlacesTncTests
{
    private static byte[] Ax25(string texto) => ConversorAx25.Codificar(ConversorAx25.DeTexto(texto)!);

    private static ConfiguracionTnc Config(int puerto, TipoEnlaceTnc tipo = TipoEnlaceTnc.KissTcp) => new() { Tipo = tipo, Puerto = puerto, Reconectar = false, TiempoEsperaSegundos = 3 };

    private static Func<TimeSpan, CancellationToken, Task> SinEspera => (t, ct) => Task.CompletedTask;

    // ---------------------------------------------------------------- KISS por TCP

    [Fact]
    public async Task KissTcp_AlConectar_PasaAConectadoYEntregaLasTramasQueLlegan()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteKissTcp cliente = new(NullLogger<ClienteKissTcp>.Instance, SinEspera);
        List<byte[]> recibidas = new();
        cliente.TramaRecibida += recibidas.Add;
        byte[] trama = Ax25("EA4ABC-9>APRS,WIDE1-1*:!4025.00N/00341.00W>Prueba");

        // Act
        bool conectado = await cliente.ConectarAsync(Config(tnc.Puerto));
        await tnc.EnviarAsync(CodificadorKiss.Codificar(trama));
        await tnc.EsperarAsync(() => recibidas.Count == 1);

        // Assert
        conectado.Should().BeTrue();
        cliente.Estado.Should().Be(EstadoEnlaceTnc.Conectado);
        recibidas.Should().ContainSingle().Which.Should().Equal(trama);
        cliente.Estadisticas.TramasRecibidas.Should().Be(1);
    }

    [Fact]
    public async Task KissTcp_ConUnaTramaPartidaEnDosEscrituras_LaEntregaUnaSolaVez()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteKissTcp cliente = new(NullLogger<ClienteKissTcp>.Instance, SinEspera);
        List<byte[]> recibidas = new();
        cliente.TramaRecibida += recibidas.Add;
        byte[] kiss = CodificadorKiss.Codificar(Ax25("EA4ABC>APRS:>estado"));
        await cliente.ConectarAsync(Config(tnc.Puerto));

        // Act
        await tnc.EnviarAsync(kiss[..10]);
        await Task.Delay(50);
        await tnc.EnviarAsync(kiss[10..]);
        await tnc.EsperarAsync(() => recibidas.Count == 1);

        // Assert
        recibidas.Should().HaveCount(1);
    }

    [Fact]
    public async Task KissTcp_AlEnviarUnaTrama_EsLlegaAlTncEncuadradaConKiss()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteKissTcp cliente = new(NullLogger<ClienteKissTcp>.Instance, SinEspera);
        await cliente.ConectarAsync(Config(tnc.Puerto) with { PuertoKiss = 2 });
        byte[] trama = Ax25("EA4ABC>APRS:>hola");

        // Act
        bool enviada = await cliente.EnviarTramaAsync(trama);
        await tnc.EsperarAsync(() => tnc.Recibido.Length > 0);

        // Assert
        enviada.Should().BeTrue();
        tnc.Recibido.Should().Equal(CodificadorKiss.Codificar(trama, 2));
        cliente.Estadisticas.TramasEnviadas.Should().Be(1);
    }

    [Fact]
    public async Task KissTcp_ConTramasDeOtroPuertoKissOComandosDeConfiguracion_NoLasEntrega()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteKissTcp cliente = new(NullLogger<ClienteKissTcp>.Instance, SinEspera);
        List<byte[]> recibidas = new();
        cliente.TramaRecibida += recibidas.Add;
        byte[] trama = Ax25("EA4ABC>APRS:>hola");
        await cliente.ConectarAsync(Config(tnc.Puerto));

        // Act
        await tnc.EnviarAsync(CodificadorKiss.Codificar(trama, puerto: 3).Concat(CodificadorKiss.Codificar(new byte[] { 5 }, 0, 1)).Concat(CodificadorKiss.Codificar(trama)).ToArray());
        await tnc.EsperarAsync(() => recibidas.Count >= 1);
        await Task.Delay(50);

        // Assert
        recibidas.Should().HaveCount(1);
    }

    [Fact]
    public async Task KissTcp_ConUnNadieEscuchando_ExplicaLaCausaYNoSeBloquea()
    {
        // Arrange
        int puertoCerrado;
        using (TcpListener temporal = new(System.Net.IPAddress.Loopback, 0))
        {
            temporal.Start();
            puertoCerrado = ((System.Net.IPEndPoint)temporal.LocalEndpoint).Port;
        }

        await using ClienteKissTcp cliente = new(NullLogger<ClienteKissTcp>.Instance, SinEspera);

        // Act
        bool conectado = await cliente.ConectarAsync(Config(puertoCerrado));

        // Assert
        conectado.Should().BeFalse();
        cliente.Estado.Should().Be(EstadoEnlaceTnc.Fallido);
        cliente.UltimaCausa.Should().BeOneOf(CausaFalloTnc.ConexionRechazada, CausaFalloTnc.SinRespuesta);
    }

    [Fact]
    public async Task KissTcp_ConUnaConfiguracionInvalida_LanzaAntesDeTocarLaRed()
    {
        // Arrange
        await using ClienteKissTcp cliente = new(NullLogger<ClienteKissTcp>.Instance, SinEspera);

        // Act
        Func<Task> accion = () => cliente.ConectarAsync(new ConfiguracionTnc { Puerto = 0 });

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    // ---------------------------------------------------------------- maquina de estados

    [Fact]
    public async Task Reconexion_TrasFallosSeguidos_EsperaCreceYSeQuedaEnElTopeYAlLimiteSeAbreElDisyuntor()
    {
        // Arrange
        EnlaceDePrueba enlace = new();
        for (int i = 0; i < 8; i++)
        {
            enlace.Guion.Enqueue(new SocketException((int)SocketError.ConnectionRefused));
        }

        ConfiguracionTnc c = new() { Reconectar = true, EsperaInicialSegundos = 1, EsperaMaximaSegundos = 15, MaximoIntentosSeguidos = 8 };

        // Act
        bool primero = await enlace.ConectarAsync(c);
        await Task.Delay(300);

        // Assert
        primero.Should().BeFalse();
        enlace.Esperas.Select(e => e.TotalSeconds).Should().Equal(1, 2, 4, 8, 15, 15, 15);
        enlace.Aperturas.Should().Be(8);
        enlace.Estado.Should().Be(EstadoEnlaceTnc.Fallido);
        enlace.UltimaCausa.Should().Be(CausaFalloTnc.LimiteDeReintentos);
        enlace.UltimoDetalle.Should().Contain("ConexionRechazada");
    }

    [Fact]
    public async Task Reconexion_LaEsperaTotalHastaAvisarNoSuperaElMargenDelCriterio()
    {
        // Arrange: con los valores por defecto la primera reconexion o el aviso llegan en menos de 30 s (1 + 2 + 4 + 8 = 15 s hasta el cuarto intento)
        ConfiguracionTnc c = new();

        // Act
        double acumulado = 0;
        double espera = c.EsperaInicialSegundos;
        for (int i = 0; i < 4; i++)
        {
            acumulado += espera;
            espera = Math.Min(espera * 2, c.EsperaMaximaSegundos);
        }

        // Assert
        acumulado.Should().BeLessThan(30);
        c.EsperaMaximaSegundos.Should().Be(15);
    }

    [Fact]
    public async Task Reconexion_TrasPerderLaConexion_VuelveASerConectadoYCuentaLaReconexion()
    {
        // Arrange
        EnlaceDePrueba enlace = new() { LecturasQueTerminan = 1 };
        List<EstadoEnlaceTnc> estados = new();
        enlace.EstadoCambiado += estados.Add;
        ConfiguracionTnc c = new() { Reconectar = true };

        // Act
        bool primero = await enlace.ConectarAsync(c);
        DateTime limite = DateTime.UtcNow.AddSeconds(5);
        while (enlace.Estadisticas.Reconexiones < 1 && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }

        // Assert
        primero.Should().BeTrue();
        enlace.Estadisticas.Reconexiones.Should().Be(1);
        enlace.Estado.Should().Be(EstadoEnlaceTnc.Conectado);
        estados.Should().ContainInOrder(EstadoEnlaceTnc.Conectando, EstadoEnlaceTnc.Conectado, EstadoEnlaceTnc.Reconectando, EstadoEnlaceTnc.Conectado);
        enlace.Esperas.Select(e => e.TotalSeconds).Should().Equal(1);
        await enlace.DesconectarAsync();
        enlace.Estado.Should().Be(EstadoEnlaceTnc.Desconectado);
    }

    [Fact]
    public async Task Reconexion_ConUnaDireccionQueNoSeEncuentra_NoReintentaYExplicaLaCausa()
    {
        // Arrange
        EnlaceDePrueba enlace = new();
        enlace.Guion.Enqueue(new SocketException((int)SocketError.HostNotFound));

        // Act
        bool conectado = await enlace.ConectarAsync(new ConfiguracionTnc { Reconectar = true });
        await Task.Delay(100);

        // Assert
        conectado.Should().BeFalse();
        enlace.Aperturas.Should().Be(1);
        enlace.Estado.Should().Be(EstadoEnlaceTnc.Fallido);
        enlace.UltimaCausa.Should().Be(CausaFalloTnc.DireccionInvalida);
    }

    [Fact]
    public async Task Entrada_ConTramasMayoresQueElMaximo_LasDescartaYLasCuenta()
    {
        // Arrange
        EnlaceDePrueba enlace = new() { LecturasQueTerminan = 0 };
        await enlace.ConectarAsync(new ConfiguracionTnc { MaximoBytesTrama = 64 });
        byte[] grande = ConversorAx25.Codificar(ConversorAx25.DeTexto("EA4ABC>APRS:" + new string('x', 200))!);
        byte[] normal = Ax25("EA4ABC>APRS:>ok");
        int recibidas = 0;
        enlace.TramaRecibida += _ => recibidas++;

        // Act
        enlace.Entregar(grande);
        enlace.Entregar(normal);

        // Assert
        recibidas.Should().Be(1);
        enlace.Estadisticas.TramasDescartadasTamano.Should().Be(1);
        await enlace.DesconectarAsync();
    }

    [Fact]
    public async Task Entrada_ConMasTramasPorSegundoQueElLimite_DescartaLasSobrantesYLasCuenta()
    {
        // Arrange
        RelojManual reloj = new();
        EnlaceDePrueba enlace = new(reloj) { LecturasQueTerminan = 0 };
        await enlace.ConectarAsync(new ConfiguracionTnc { MaximoTramasPorSegundo = 3 });
        int recibidas = 0;
        enlace.TramaRecibida += _ => recibidas++;
        byte[] trama = Ax25("EA4ABC>APRS:>ok");

        // Act
        for (int i = 0; i < 10; i++)
        {
            enlace.Entregar(trama);
        }

        int enElPrimerSegundo = recibidas;
        reloj.Milisegundos = 1500;
        enlace.Entregar(trama);

        // Assert
        enElPrimerSegundo.Should().Be(3);
        recibidas.Should().Be(4);
        enlace.Estadisticas.TramasDescartadasFrecuencia.Should().Be(7);
        await enlace.DesconectarAsync();
    }

    [Fact]
    public async Task Entrada_ConUnaTramaTruncada_LaDescartaYLaCuentaComoInvalida()
    {
        // Arrange
        EnlaceDePrueba enlace = new() { LecturasQueTerminan = 0 };
        await enlace.ConectarAsync(new ConfiguracionTnc());
        int recibidas = 0;
        enlace.TramaRecibida += _ => recibidas++;

        // Act
        enlace.Entregar(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 });

        // Assert
        recibidas.Should().Be(0);
        enlace.Estadisticas.TramasDescartadasInvalidas.Should().Be(1);
        await enlace.DesconectarAsync();
    }

    [Fact]
    public async Task EnviarTramaAsync_SinConexion_DevuelveFalse()
    {
        // Arrange
        EnlaceDePrueba enlace = new();

        // Act
        bool enviada = await enlace.EnviarTramaAsync(Ax25("EA4ABC>APRS:>x"));

        // Assert
        enviada.Should().BeFalse();
        enlace.Escritas.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- KISS serie

    [Fact]
    public async Task KissSerie_ConElPuertoOcupadoPorOtroPrograma_AvisaConLaCausaYNoSeBloquea()
    {
        // Arrange
        await using ClienteKissSerie cliente = new(NullLogger<ClienteKissSerie>.Instance, _ => throw new UnauthorizedAccessException("Access to the port 'COM3' is denied."), SinEspera);
        ConfiguracionTnc c = new() { Tipo = TipoEnlaceTnc.KissSerie, PuertoSerie = "COM3", Reconectar = false };

        // Act
        bool conectado = await cliente.ConectarAsync(c).WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        conectado.Should().BeFalse();
        cliente.UltimaCausa.Should().Be(CausaFalloTnc.PuertoSerieOcupado);
        cliente.Estado.Should().Be(EstadoEnlaceTnc.Fallido);
    }

    [Fact]
    public async Task KissSerie_ConUnPuertoQueNoExiste_AvisaConLaCausa()
    {
        // Arrange
        await using ClienteKissSerie cliente = new(NullLogger<ClienteKissSerie>.Instance, _ => throw new FileNotFoundException("no such port"), SinEspera);
        ConfiguracionTnc c = new() { Tipo = TipoEnlaceTnc.KissSerie, PuertoSerie = "COM99", Reconectar = false };

        // Act
        await cliente.ConectarAsync(c);

        // Assert
        cliente.UltimaCausa.Should().Be(CausaFalloTnc.PuertoSerieInexistente);
    }

    [Fact]
    public async Task KissSerie_ConUnFlujoSimulado_RecibeYEnviaTramasKiss()
    {
        // Arrange
        DuplexEnMemoria duplex = new();
        await using ClienteKissSerie cliente = new(NullLogger<ClienteKissSerie>.Instance, _ => duplex.ExtremoCliente, SinEspera);
        List<byte[]> recibidas = new();
        cliente.TramaRecibida += recibidas.Add;
        ConfiguracionTnc c = new() { Tipo = TipoEnlaceTnc.KissSerie, PuertoSerie = "COM3", Reconectar = false };
        byte[] entrante = Ax25("EA4ABC-9>APRS:!4025.00N/00341.00W>x");
        byte[] saliente = Ax25("EA4ABC>APRS:>hola");

        // Act
        bool conectado = await cliente.ConectarAsync(c);
        duplex.ExtremoTnc.Escribir(CodificadorKiss.Codificar(entrante));
        DateTime limite = DateTime.UtcNow.AddSeconds(5);
        while (recibidas.Count < 1 && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }

        bool enviada = await cliente.EnviarTramaAsync(saliente);

        // Assert
        conectado.Should().BeTrue();
        recibidas.Should().ContainSingle().Which.Should().Equal(entrante);
        enviada.Should().BeTrue();
        duplex.ExtremoTnc.LeerTodo().Should().Equal(CodificadorKiss.Codificar(saliente));
    }

    // ---------------------------------------------------------------- AGW

    [Fact]
    public void Agw_LaCabeceraDe36Bytes_SeConstruyeYSeLeeDeVuelta()
    {
        // Act
        byte[] trama = CodificadorAgw.Construir(2, 'C', 0xF0, "EA4ABC-9", "EB1OTR", new byte[] { 1, 2, 3 });
        CabeceraAgw? cabecera = CodificadorAgw.LeerCabecera(trama);

        // Assert
        trama.Length.Should().Be(39);
        cabecera.Should().Be(new CabeceraAgw(2, 'C', 0xF0, "EA4ABC-9", "EB1OTR", 3));
    }

    [Fact]
    public void Agw_ConUnaLongitudDeDatosAbsurda_LaCabeceraSeRechaza()
    {
        // Arrange
        byte[] trama = CodificadorAgw.Construir(0, 'K', 0, string.Empty, string.Empty, ReadOnlySpan<byte>.Empty);
        trama[28] = 0xFF;
        trama[29] = 0xFF;
        trama[30] = 0xFF;
        trama[31] = 0x7F;

        // Act / Assert
        CodificadorAgw.LeerCabecera(trama).Should().BeNull();
    }

    [Fact]
    public void Agw_InterpretarPuertos_LeeLaListaDeLaRespuesta()
    {
        // Act
        IReadOnlyList<string> puertos = ClienteAgw.InterpretarPuertos(Encoding.ASCII.GetBytes("2;Port1 with SoundCard 1200;Port2 with SoundCard 9600;\0"));

        // Assert
        puertos.Should().Equal("Port1 with SoundCard 1200", "Port2 with SoundCard 9600");
    }

    [Fact]
    public async Task Agw_AlConectar_ActivaLasTramasCrudasYEntregaLasQueLlegan()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteAgw cliente = new(NullLogger<ClienteAgw>.Instance, SinEspera);
        List<byte[]> recibidas = new();
        cliente.TramaRecibida += recibidas.Add;
        byte[] trama = Ax25("EA4ABC-9>APRS:!4025.00N/00341.00W>x");
        byte[] datos = new byte[] { 0 }.Concat(trama).ToArray();

        // Act
        bool conectado = await cliente.ConectarAsync(Config(tnc.Puerto, TipoEnlaceTnc.Agw) with { Puerto = tnc.Puerto });
        await tnc.EnviarAsync(CodificadorAgw.Construir(0, 'K', 0, "EA4ABC-9", "APRS", datos));
        await tnc.EsperarAsync(() => recibidas.Count == 1);
        await tnc.EsperarAsync(() => tnc.Recibido.Length >= 36);

        // Assert
        conectado.Should().BeTrue();
        CodificadorAgw.LeerCabecera(tnc.Recibido).Should().Be(new CabeceraAgw(0, 'k', 0, string.Empty, string.Empty, 0));
        recibidas.Should().ContainSingle().Which.Should().Equal(trama);
    }

    [Fact]
    public async Task Agw_AlEnviarUnaTrama_VaComoTramaCrudaPorElPuertoElegido()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteAgw cliente = new(NullLogger<ClienteAgw>.Instance, SinEspera);
        await cliente.ConectarAsync(Config(tnc.Puerto, TipoEnlaceTnc.Agw) with { PuertoAgw = 1 });
        byte[] trama = Ax25("EA4ABC>APRS:>hola");

        // Act
        bool enviada = await cliente.EnviarTramaAsync(trama);
        await tnc.EsperarAsync(() => tnc.Recibido.Length >= 36 + 36 + 1 + trama.Length);

        // Assert
        enviada.Should().BeTrue();
        byte[] recibido = tnc.Recibido.Skip(36).ToArray();
        CodificadorAgw.LeerCabecera(recibido).Should().Be(new CabeceraAgw(1, 'K', 0, string.Empty, string.Empty, trama.Length + 1));
        recibido.Skip(36).Should().Equal(new byte[] { 0 }.Concat(trama));
    }

    [Fact]
    public async Task Agw_ObtenerPuertos_ListaLosPuertosDelTnc()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteAgw cliente = new(NullLogger<ClienteAgw>.Instance, SinEspera);
        await cliente.ConectarAsync(Config(tnc.Puerto, TipoEnlaceTnc.Agw));

        // Act
        Task<IReadOnlyList<string>?> tarea = cliente.ObtenerPuertosAsync();
        await tnc.EsperarAsync(() => tnc.Recibido.Length >= 72);
        await tnc.EnviarAsync(CodificadorAgw.Construir(0, 'G', 0, string.Empty, string.Empty, Encoding.ASCII.GetBytes("1;Port1 with SoundCard 1200;")));
        IReadOnlyList<string>? puertos = await tarea;

        // Assert
        puertos.Should().Equal("Port1 with SoundCard 1200");
    }

    [Fact]
    public async Task Agw_SiElTncNoResponde_DevuelveNullYAvisaDeSinRespuesta()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteAgw cliente = new(NullLogger<ClienteAgw>.Instance, SinEspera);
        await cliente.ConectarAsync(Config(tnc.Puerto, TipoEnlaceTnc.Agw) with { TiempoEsperaSegundos = 1 });

        // Act
        IReadOnlyList<string>? puertos = await cliente.ObtenerPuertosAsync();

        // Assert
        puertos.Should().BeNull();
        cliente.UltimaCausa.Should().Be(CausaFalloTnc.SinRespuesta);
    }

    [Fact]
    public async Task Agw_ConUnaSesionConectada_EnviaLasOrdenesYAvisaDeLosEventosDelTnc()
    {
        // Arrange
        await using ServidorTncFalso tnc = new();
        await using ClienteAgw cliente = new(NullLogger<ClienteAgw>.Instance, SinEspera);
        List<EventoSesionAgw> eventos = new();
        cliente.SesionEvento += eventos.Add;
        await cliente.ConectarAsync(Config(tnc.Puerto, TipoEnlaceTnc.Agw));

        // Act
        bool registrado = await cliente.RegistrarIndicativoAsync("EA4ABC-9");
        bool conectar = await cliente.ConectarEstacionAsync("EA4ABC-9", "EB1BBS");
        await tnc.EnviarAsync(CodificadorAgw.Construir(0, 'C', 0, "EB1BBS", "EA4ABC-9", Encoding.ASCII.GetBytes("*** CONNECTED With Station EB1BBS\r")));
        await tnc.EnviarAsync(CodificadorAgw.Construir(0, 'D', 0xF0, "EB1BBS", "EA4ABC-9", Encoding.ASCII.GetBytes("Bienvenido\r")));
        await tnc.EsperarAsync(() => eventos.Count == 2);
        bool datos = await cliente.EnviarDatosSesionAsync("EA4ABC-9", "EB1BBS", Encoding.ASCII.GetBytes("L\r"));
        bool desconectar = await cliente.DesconectarEstacionAsync("EA4ABC-9", "EB1BBS");
        await tnc.EsperarAsync(() => tnc.Recibido.Length >= 36 * 5 + 2);

        // Assert
        registrado.Should().BeTrue();
        conectar.Should().BeTrue();
        datos.Should().BeTrue();
        desconectar.Should().BeTrue();
        eventos[0].Tipo.Should().Be('C');
        eventos[0].Texto.Should().Contain("CONNECTED");
        eventos[1].Tipo.Should().Be('D');
        Encoding.ASCII.GetString(eventos[1].Datos).Should().Be("Bienvenido\r");
        LeerTipos(tnc.Recibido).Should().Be("kXCDd");
        Encoding.ASCII.GetString(tnc.Recibido).Should().Contain("EB1BBS");
    }

    /// <summary>Tipos de las ordenes AGW que recibio el TNC simulado, en orden.</summary>
    private static string LeerTipos(byte[] recibido)
    {
        StringBuilder tipos = new();
        int posicion = 0;
        while (posicion + CodificadorAgw.TamanoCabecera <= recibido.Length)
        {
            CabeceraAgw cabecera = CodificadorAgw.LeerCabecera(recibido.AsSpan(posicion))!;
            tipos.Append(cabecera.Tipo);
            posicion += CodificadorAgw.TamanoCabecera + cabecera.LongitudDatos;
        }

        return tipos.ToString();
    }

    // ---------------------------------------------------------------- enlace conmutable

    [Fact]
    public async Task Conmutable_ElegidoElTipo_UsaElTransporteCorrespondienteYCambiaEnCaliente()
    {
        // Arrange
        await using ServidorTncFalso kiss = new();
        await using ServidorTncFalso agw = new();
        ClienteKissTcp tcp = new(NullLogger<ClienteKissTcp>.Instance, SinEspera);
        ClienteKissSerie serie = new(NullLogger<ClienteKissSerie>.Instance, null, SinEspera);
        ClienteAgw clienteAgw = new(NullLogger<ClienteAgw>.Instance, SinEspera);
        await using EnlaceTncConmutable enlace = new(tcp, serie, clienteAgw);

        // Act
        bool primero = await enlace.ConectarAsync(Config(kiss.Puerto));
        EstadoEnlaceTnc estadoTcp = tcp.Estado;
        bool segundo = await enlace.ConectarAsync(Config(agw.Puerto, TipoEnlaceTnc.Agw));

        // Assert
        primero.Should().BeTrue();
        estadoTcp.Should().Be(EstadoEnlaceTnc.Conectado);
        segundo.Should().BeTrue();
        tcp.Estado.Should().Be(EstadoEnlaceTnc.Desconectado);
        clienteAgw.Estado.Should().Be(EstadoEnlaceTnc.Conectado);
        enlace.Configuracion!.Tipo.Should().Be(TipoEnlaceTnc.Agw);
    }
}

/// <summary>Dos extremos de un flujo en memoria (el programa y el TNC simulado).</summary>
internal sealed class DuplexEnMemoria
{
    private readonly ColaBytes _haciaCliente = new();
    private readonly ColaBytes _haciaTnc = new();

    public DuplexEnMemoria()
    {
        ExtremoCliente = new FlujoCola(_haciaCliente, _haciaTnc);
        ExtremoTnc = new ExtremoTnc(_haciaCliente, _haciaTnc);
    }

    public Stream ExtremoCliente { get; }

    public ExtremoTnc ExtremoTnc { get; }
}

internal sealed class ColaBytes
{
    private readonly Queue<byte> _datos = new();
    private readonly SemaphoreSlim _senal = new(0);

    public void Poner(byte[] bytes)
    {
        lock (_datos)
        {
            foreach (byte b in bytes)
            {
                _datos.Enqueue(b);
            }
        }

        _senal.Release();
    }

    public async Task<int> TomarAsync(byte[] destino, CancellationToken ct)
    {
        while (true)
        {
            lock (_datos)
            {
                if (_datos.Count > 0)
                {
                    int n = 0;
                    while (n < destino.Length && _datos.Count > 0)
                    {
                        destino[n++] = _datos.Dequeue();
                    }

                    return n;
                }
            }

            await _senal.WaitAsync(ct).ConfigureAwait(false);
        }
    }

    public byte[] Volcar()
    {
        lock (_datos)
        {
            return _datos.ToArray();
        }
    }
}

internal sealed class ExtremoTnc
{
    private readonly ColaBytes _haciaCliente;
    private readonly ColaBytes _haciaTnc;

    public ExtremoTnc(ColaBytes haciaCliente, ColaBytes haciaTnc)
    {
        _haciaCliente = haciaCliente;
        _haciaTnc = haciaTnc;
    }

    public void Escribir(byte[] bytes) => _haciaCliente.Poner(bytes);

    public byte[] LeerTodo() => _haciaTnc.Volcar();
}

internal sealed class FlujoCola : Stream
{
    private readonly ColaBytes _entrada;
    private readonly ColaBytes _salida;

    public FlujoCola(ColaBytes entrada, ColaBytes salida)
    {
        _entrada = entrada;
        _salida = salida;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        byte[] temporal = new byte[buffer.Length];
        int n = await _entrada.TomarAsync(temporal, cancellationToken).ConfigureAwait(false);
        temporal.AsMemory(0, n).CopyTo(buffer);
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => _salida.Poner(buffer.AsSpan(offset, count).ToArray());

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _salida.Poner(buffer.ToArray());
        return ValueTask.CompletedTask;
    }
}
