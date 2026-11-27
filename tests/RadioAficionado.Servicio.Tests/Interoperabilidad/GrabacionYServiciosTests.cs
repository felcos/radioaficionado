using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Interoperabilidad;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Protocolo;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Tests.Interoperabilidad;

/// <summary>Grabar y reproducir trafico UDP, N1MM+, carpeta vigilada, validacion de ajustes y clases de necesidad.</summary>
public sealed class GrabacionYServiciosTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-interop-" + Guid.NewGuid().ToString("N"));

    public GrabacionYServiciosTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private static byte[] Decode(string texto, uint hora)
    {
        return EscritorMensajeWsjtx.SerializarDecode(new MensajeDecode("WSJT-X", true, hora, -10, 0.2, 1500, "~", texto, false, false), 3);
    }

    // ------------------------------------------------------------ Grabacion

    [Theory]
    [InlineData("../../Windows/system32/x", "x")]
    [InlineData("mi prueba!.rudp", "miprueba")]
    [InlineData("", "grabacion")]
    [InlineData("C:\\datos\\sesion-1_a", "sesion-1_a")]
    public void SanearNombre_NuncaDevuelveRutasNiCaracteresEspeciales(string pedido, string baseEsperada)
    {
        // Act
        string nombre = GrabadorUdp.SanearNombre(pedido);

        // Assert
        nombre.Should().EndWith(".rudp");
        nombre.Should().NotContain("/").And.NotContain("\\").And.NotContain("..");
        Path.GetFileNameWithoutExtension(nombre).Should().Contain(baseEsperada.Replace("system32", string.Empty).Length > 0 ? baseEsperada.Substring(0, 1) : "g");
    }

    [Fact]
    public void Grabador_GrabaLosDatagramasEntrantesYSalientesConSuTiempoRelativo()
    {
        // Arrange
        MonitorUdp monitor = new();
        using GrabadorUdp grabador = new(monitor, _carpeta);

        // Act
        string nombre = grabador.Iniciar("prueba");
        monitor.Registrar("in", "Decode", "127.0.0.1:50000", 10, "x", new byte[] { 1, 2, 3 });
        monitor.Registrar("out", "Heartbeat", "127.0.0.1:2237", 10, "y", new byte[] { 4, 5 });
        monitor.Registrar("info", "otro", "", 0, "no se graba", null);
        grabador.Detener();
        string[] lineas = File.ReadAllLines(Path.Combine(_carpeta, nombre));

        // Assert
        grabador.Registros.Should().Be(2);
        lineas.Should().HaveCount(3);
        lineas[0].Should().Contain("\"formato\":\"rudp\"");
        JsonDocument.Parse(lineas[1]).RootElement.GetProperty("d").GetString().Should().Be("in");
        grabador.Listar().Should().ContainSingle(f => f.Nombre == nombre);
    }

    [Fact]
    public void Grabador_IniciarDosVeces_Falla()
    {
        // Arrange
        using GrabadorUdp grabador = new(new MonitorUdp(), _carpeta);
        grabador.Iniciar("a");

        // Act
        Action segunda = () => grabador.Iniciar("b");

        // Assert
        segunda.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Reproductor_ReproduceLosMensajesEntrantesConLosTiemposRelativosYLlegaAlRoster()
    {
        // Arrange: se graba un trafico real de tres decodificaciones separadas en el tiempo
        BancoInterop banco = new();
        using GrabadorUdp grabador = new(banco.Monitor, _carpeta);
        string nombre = grabador.Iniciar("sesion");
        uint ahora = (uint)Math.Max(1000, DateTime.UtcNow.TimeOfDay.TotalMilliseconds - 1000);
        banco.Monitor.Registrar("in", "Decode", "127.0.0.1:50000", 1, "a", Decode("CQ DL1ABC JO31", ahora));
        await Task.Delay(120);
        banco.Monitor.Registrar("in", "Decode", "127.0.0.1:50000", 1, "b", Decode("CQ F5ABC JN18", ahora));
        await Task.Delay(120);
        banco.Monitor.Registrar("in", "Decode", "127.0.0.1:50000", 1, "c", Decode("CQ EA7YYY IM76", ahora));
        grabador.Detener();
        banco.Roster.Limpiar("prueba");

        List<TimeSpan> esperas = new();
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        ReproductorUdp reproductor = new(receptor, banco.Monitor, (espera, ct) =>
        {
            esperas.Add(espera);
            return Task.CompletedTask;
        });

        // Act
        (ResultadoLecturaGrabacion lectura, int reproducidos) = await reproductor.ReproducirAsync(Path.Combine(_carpeta, nombre), 2.0, CancellationToken.None);

        // Assert
        lectura.Correcta.Should().BeTrue();
        reproducidos.Should().Be(3);
        banco.Roster.Total.Should().Be(3, "la reproduccion llega al roster aunque el receptor este desactivado");
        esperas.Where(e => e > TimeSpan.Zero).Should().HaveCountGreaterThanOrEqualTo(2);
        esperas.Sum(e => e.TotalMilliseconds).Should().BeInRange(60, 400, "los tiempos originales se dividen por la velocidad");
    }

    [Theory]
    [InlineData(false, true, "127.0.0.1")]
    [InlineData(false, false, "127.0.0.1")]
    [InlineData(true, true, "0.0.0.0")]
    public void Receptor_DireccionDeEscucha_SoloEsTodaLaRedConEscucharEnRed(bool escucharEnRed, bool multicast, string esperada)
    {
        // Arrange
        RadioAficionado.Dominio.Configuracion.ConfiguracionUdpWsjtx config = new() { EscucharEnRed = escucharEnRed, ReceptorMulticast = multicast };

        // Act
        System.Net.IPAddress direccion = ReceptorUdpWsjtx.DireccionDeEscucha(config);

        // Assert
        direccion.ToString().Should().Be(esperada);
    }

    [Theory]
    [InlineData("")]
    [InlineData("basura sin formato")]
    [InlineData("{\"formato\":\"otro\",\"version\":1}")]
    [InlineData("{\"formato\":\"rudp\",\"version\":1}\n{\"t\":0,\"d\":\"in\",\"r\":\"127.0.0.1:1\",\"b\":\"!!!no-base64\"}")]
    [InlineData("{\"formato\":\"rudp\",\"version\":1}\n{\"t\":50,\"d\":\"in\",\"r\":\"127.0.0.1:1\",\"b\":\"AQID\"}\n{\"t\":10,\"d\":\"in\",\"r\":\"127.0.0.1:1\",\"b\":\"AQID\"}")]
    [InlineData("{\"formato\":\"rudp\",\"version\":1}\n{\"t\":0,\"d\":\"sideways\",\"r\":\"127.0.0.1:1\",\"b\":\"AQID\"}")]
    public async Task Reproductor_GrabacionDanada_ExplicaElMotivoYNoAlteraNingunDato(string contenido)
    {
        // Arrange
        BancoInterop banco = new();
        string ruta = Path.Combine(_carpeta, "mala.rudp");
        await File.WriteAllTextAsync(ruta, contenido);
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        ReproductorUdp reproductor = new(receptor, banco.Monitor, (_, _) => Task.CompletedTask);

        // Act
        (ResultadoLecturaGrabacion lectura, int reproducidos) = await reproductor.ReproducirAsync(ruta, 1, CancellationToken.None);

        // Assert
        lectura.Correcta.Should().BeFalse();
        lectura.Error.Should().NotBeNullOrWhiteSpace();
        reproducidos.Should().Be(0);
        banco.Roster.Total.Should().Be(0);
    }

    [Fact]
    public async Task Reproductor_Detener_CortaLaReproduccion()
    {
        // Arrange
        BancoInterop banco = new();
        using GrabadorUdp grabador = new(banco.Monitor, _carpeta);
        string nombre = grabador.Iniciar("larga");
        uint ahora = (uint)Math.Max(1000, DateTime.UtcNow.TimeOfDay.TotalMilliseconds - 1000);
        for (int i = 0; i < 5; i++)
        {
            banco.Monitor.Registrar("in", "Decode", "127.0.0.1:1", 1, "m", Decode("CQ DL" + (i + 1) + "ABC JO31", ahora));
            await Task.Delay(40);
        }

        grabador.Detener();
        using ReceptorUdpWsjtx receptor = banco.CrearReceptor();
        ReproductorUdp? reproductor = null;
        int pasos = 0;
        reproductor = new ReproductorUdp(receptor, banco.Monitor, (_, _) =>
        {
            if (++pasos == 2)
            {
                reproductor!.Detener();
            }

            return Task.CompletedTask;
        });

        // Act
        (_, int reproducidos) = await reproductor.ReproducirAsync(Path.Combine(_carpeta, nombre), 1, CancellationToken.None);

        // Assert
        reproducidos.Should().BeLessThan(5);
        reproductor.Reproduciendo.Should().BeFalse();
    }

    // ------------------------------------------------------------ N1MM+

    private sealed class EntornoN1mm
    {
        public BancoInterop Banco { get; } = new();

        public Mock<IRepositorioQso> Repositorio { get; } = new();

        public Mock<IUnidadDeTrabajo> Unidad { get; } = new();

        public Mock<IRepositorioEntregas> Entregas { get; } = new();

        public ServicioN1mm Servicio { get; }

        public EntornoN1mm()
        {
            Repositorio.Setup(r => r.ActualizarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            Unidad.Setup(u => u.GuardarCambiosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);
            Entregas.Setup(e => e.AgregarAsync(It.IsAny<EntregaQso>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            ServiceCollection servicios = new();
            servicios.AddScoped(_ => Banco.Importador.Object);
            servicios.AddScoped(_ => Repositorio.Object);
            servicios.AddScoped(_ => Unidad.Object);
            servicios.AddScoped(_ => Entregas.Object);
            IServiceScopeFactory ambitos = servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
            RegistradorEntregas registrador = new(ambitos, NullLogger<RegistradorEntregas>.Instance);
            Servicio = new ServicioN1mm(Banco.Ajustes, Banco.Publicador, Banco.Monitor, ambitos, Banco.Roster, registrador, Banco.Demo, NullLogger<ServicioN1mm>.Instance);
        }
    }

    private static string XmlContacto(string raiz = "contactinfo", string call = "W1AW", string marca = "2026-11-24 10:00:00", string extra = "")
    {
        return $"<?xml version=\"1.0\" encoding=\"utf-8\"?><{raiz}><app>N1MM</app><timestamp>{marca}</timestamp><mycall>W2XYZ</mycall><band>3.5</band><rxfreq>352519</rxfreq><mode>CW</mode><call>{call}</call><snt>599</snt><rcv>599</rcv><ID>abc</ID>{extra}</{raiz}>";
    }

    [Fact]
    public async Task N1mm_MensajeDeContacto_SeImportaConElOrigenN1mm()
    {
        // Arrange
        EntornoN1mm e = new();

        // Act
        await e.Servicio.ProcesarDatagramaAsync(Encoding.UTF8.GetBytes(XmlContacto()), new IPEndPoint(IPAddress.Loopback, 1), CancellationToken.None);

        // Assert
        e.Banco.Importador.Verify(i => i.ImportarContactoAsync(
            It.Is<ContactoEntrante>(c => c.Indicativo == "W1AW" && c.Origen == "n1mm" && c.FrecuenciaHz == 3_525_190 && c.Modo == "CW" && c.IndicativoPropio == "W2XYZ"),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task N1mm_MensajeDeBorrado_MarcaElContactoConUnaNotaYNoLoElimina()
    {
        // Arrange
        EntornoN1mm e = new();
        Qso existente = Qso.Crear(new Indicativo("W2XYZ"), new Indicativo("W1AW"), new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero), Frecuencia.DesdeHz(3_525_190), ModoOperacion.CW, "599", notas: "nota previa");
        e.Repositorio.Setup(r => r.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { existente });

        // Act
        await e.Servicio.ProcesarDatagramaAsync(Encoding.UTF8.GetBytes(XmlContacto("contactdelete")), new IPEndPoint(IPAddress.Loopback, 1), CancellationToken.None);

        // Assert
        existente.Notas.Should().Contain("nota previa").And.Contain("borrado en N1MM+");
        e.Repositorio.Verify(r => r.EliminarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()), Times.Never);
        e.Repositorio.Verify(r => r.ActualizarAsync(existente, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task N1mm_ReemplazoConOtroIndicativo_MarcaElAnteriorEImportaElNuevo()
    {
        // Arrange
        EntornoN1mm e = new();
        Qso existente = Qso.Crear(new Indicativo("W2XYZ"), new Indicativo("W1AW"), new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero), Frecuencia.DesdeHz(3_525_190), ModoOperacion.CW, "599");
        e.Repositorio.Setup(r => r.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { existente });
        string xml = XmlContacto("contactreplace", "W1AWX", extra: "<oldtimestamp>2026-11-24 10:00:00</oldtimestamp><oldcall>W1AW</oldcall>");

        // Act
        await e.Servicio.ProcesarDatagramaAsync(Encoding.UTF8.GetBytes(xml), new IPEndPoint(IPAddress.Loopback, 1), CancellationToken.None);

        // Assert
        existente.Notas.Should().Contain("reemplazado por W1AWX");
        e.Banco.Importador.Verify(i => i.ImportarContactoAsync(It.Is<ContactoEntrante>(c => c.Indicativo == "W1AWX"), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task N1mm_XmlConEntidadesExternasOHostil_SeDescartaYSeCuentaSinAfectarAlResto()
    {
        // Arrange
        EntornoN1mm e = new();
        byte[] xxe = Encoding.UTF8.GetBytes("<!DOCTYPE c [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><contactinfo><call>&x;</call></contactinfo>");
        IPEndPoint origen = new(IPAddress.Loopback, 1);

        // Act
        await e.Servicio.ProcesarDatagramaAsync(xxe, origen, CancellationToken.None);
        await e.Servicio.ProcesarDatagramaAsync(new byte[] { 0xFF, 0xFE, 0x00 }, origen, CancellationToken.None);
        await e.Servicio.ProcesarDatagramaAsync(Encoding.UTF8.GetBytes(XmlContacto()), origen, CancellationToken.None);

        // Assert
        e.Banco.Monitor.Estadisticas().DescartadosMalformados.Should().Be(2);
        e.Banco.Importador.Verify(i => i.ImportarContactoAsync(It.IsAny<ContactoEntrante>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task N1mm_ConsultaDeContacto_ResaltaLaEstacionEnElRoster()
    {
        // Arrange
        EntornoN1mm e = new();
        e.Banco.Roster.Registrar(AyudaDecodificacion("W1AW"));

        // Act
        await e.Servicio.ProcesarDatagramaAsync(Encoding.UTF8.GetBytes(XmlContacto("lookupinfo")), new IPEndPoint(IPAddress.Loopback, 1), CancellationToken.None);

        // Assert
        e.Banco.Roster.ObtenerEstaciones().Single().Resaltada.Should().BeTrue();
    }

    private static DecodificacionRoster AyudaDecodificacion(string indicativo)
    {
        return new DecodificacionRoster(indicativo, null, DateTimeOffset.UtcNow, "CQ " + indicativo, null, -5, 0.1, 1500, BandaRadio.Banda20m, ModoOperacion.FT8, "local", AnalizadorMensajeCq.AnalizarCq("CQ " + indicativo), null);
    }

    [Fact]
    public async Task N1mm_Emision_AlGuardarUnContactoSeEmiteElXmlYElOrigenN1mmNoHaceEco()
    {
        // Arrange
        EntornoN1mm e = new();
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        await e.Banco.ConfigurarAsync(c =>
        {
            c.N1mm.EmisionActiva = true;
            c.N1mm.DestinoEmision = $"127.0.0.1:{puerto}";
        });
        await e.Servicio.StartAsync(CancellationToken.None);
        await ApoyoRed.EsperarAsync(() => e.Banco.Monitor.ObtenerDiagnosticos().Any(d => d.Componente == "n1mm"));
        Qso qso = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddMinutes(-2), Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, "-10");

        // Act
        e.Banco.Publicador.NotificarGuardado(qso, "n1mm");
        byte[]? eco = await ApoyoRed.RecibirAsync(destino, 600);
        e.Banco.Publicador.NotificarGuardado(qso, "local");
        byte[]? emitido = await ApoyoRed.RecibirAsync(destino, 2000);
        await e.Servicio.StopAsync(CancellationToken.None);

        // Assert
        eco.Should().BeNull();
        emitido.Should().NotBeNull();
        ResultadoN1mm leido = ParserN1mmXml.Analizar(emitido!, 16384);
        leido.Valido.Should().BeTrue();
        leido.Contacto!.Indicativo.Should().Be("DL1ABC");
    }

    [Fact]
    public async Task N1mm_EmisionDesactivada_NoEmiteNada()
    {
        // Arrange
        EntornoN1mm e = new();
        using UdpClient destino = new(new IPEndPoint(IPAddress.Loopback, 0));
        int puerto = ((IPEndPoint)destino.Client.LocalEndPoint!).Port;
        await e.Banco.ConfigurarAsync(c => c.N1mm.DestinoEmision = $"127.0.0.1:{puerto}");
        await e.Servicio.StartAsync(CancellationToken.None);
        await ApoyoRed.EsperarAsync(() => e.Banco.Monitor.ObtenerDiagnosticos().Any(d => d.Componente == "n1mm"));

        // Act
        e.Banco.Publicador.NotificarGuardado(Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddMinutes(-2), Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, "-10"), "local");
        byte[]? recibido = await ApoyoRed.RecibirAsync(destino, 600);
        await e.Servicio.StopAsync(CancellationToken.None);

        // Assert
        recibido.Should().BeNull();
    }

    // ------------------------------------------------------------ Carpeta vigilada

    [Fact]
    public async Task Vigilante_FicheroNuevo_SeImportaUnaSolaVezYSeGuardaElResumen()
    {
        // Arrange
        BancoInterop banco = new();
        string carpetaAdif = Path.Combine(_carpeta, "adif");
        Directory.CreateDirectory(carpetaAdif);
        await banco.ConfigurarAsync(c =>
        {
            c.Adif.CarpetaVigilada = carpetaAdif;
            c.Adif.VigilanciaActiva = true;
        });
        await File.WriteAllTextAsync(Path.Combine(carpetaAdif, "log.adi"), "<eoh><call:6>DL1ABC<qso_date:8>20250302<time_on:6>183000<freq:9>14.074000<mode:3>FT8<eor>");
        ServiceCollection servicios = new();
        servicios.AddScoped(_ => banco.Importador.Object);
        VigilanteCarpetaAdif vigilante = new(banco.Ajustes, servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<VigilanteCarpetaAdif>.Instance, Path.Combine(_carpeta, "estado.json"));
        banco.Importador.Setup(i => i.ImportarAdifAsync(It.IsAny<string>(), "adif", It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ResumenImportacion(1, 2, 3, new List<string>()));

        // Act
        int primera = await vigilante.EscanearAsync(CancellationToken.None);
        int segunda = await vigilante.EscanearAsync(CancellationToken.None);
        int tercera = await vigilante.EscanearAsync(CancellationToken.None);

        // Assert
        primera.Should().Be(0, "la primera pasada solo anota el tamano para esperar a que el fichero termine de escribirse");
        segunda.Should().Be(1);
        tercera.Should().Be(0, "el mismo fichero no se importa dos veces");
        vigilante.Resumenes().Should().ContainSingle(r => r.Fichero == "log.adi" && r.Nuevos == 1 && r.Duplicados == 2 && r.Rechazados == 3);
        banco.Importador.Verify(i => i.ImportarAdifAsync(It.IsAny<string>(), "adif", It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Vigilante_Desactivado_NoHaceNada()
    {
        // Arrange
        BancoInterop banco = new();
        ServiceCollection servicios = new();
        servicios.AddScoped(_ => banco.Importador.Object);
        VigilanteCarpetaAdif vigilante = new(banco.Ajustes, servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<VigilanteCarpetaAdif>.Instance, Path.Combine(_carpeta, "e.json"));

        // Act
        int importados = await vigilante.EscanearAsync(CancellationToken.None);

        // Assert
        importados.Should().Be(0);
    }

    // ------------------------------------------------------------ Ajustes

    [Fact]
    public async Task Ajustes_GuardarNormalizaLosPresetsYLosPersiste()
    {
        // Arrange
        BancoInterop banco = new();

        // Act
        await banco.Ajustes.GuardarAsync(c =>
        {
            c.Roster.Presets.Add(new PresetRoster { Nombre = "  Uno  ", SoloCq = true });
            c.Roster.Presets.Add(new PresetRoster { Nombre = "uno", SoloDx = true });
            c.Roster.Presets.Add(new PresetRoster { Nombre = " " });
        });

        // Assert
        banco.Ajustes.Interop.Roster.Presets.Should().ContainSingle();
        banco.Ajustes.Interop.Roster.Presets[0].Nombre.Should().Be("uno");
        (await banco.Configuracion.CargarAsync()).Interoperabilidad.Roster.Presets.Should().ContainSingle();
    }

    [Fact]
    public void Ajustes_PorDefecto_SonValidosYTodoLoExternoEstaDesactivado()
    {
        // Act
        ConfiguracionInteroperabilidad ajustes = new();

        // Assert
        ProveedorAjustesInterop.Validar(ajustes).Should().BeNull();
        ajustes.Udp.ReceptorActivo.Should().BeFalse();
        ajustes.Udp.EscucharEnRed.Should().BeFalse();
        ajustes.Udp.Destinos.Should().Equal("127.0.0.1:2237");
        ajustes.Udp.PermitirOrdenesTransmisionDesdeRed.Should().BeFalse();
        ajustes.Udp.MulticastActivo.Should().BeFalse();
        ajustes.Wavelog.Activo.Should().BeFalse();
        ajustes.Wavelog.ModoAutomatico.Should().BeFalse();
        ajustes.N1mm.EmisionActiva.Should().BeFalse();
        ajustes.N1mm.RecepcionActiva.Should().BeFalse();
        ajustes.Adif.VigilanciaActiva.Should().BeFalse();
        ajustes.Mapa.TeselasEnLinea.Should().BeFalse();
        ajustes.Roster.CaducidadMin.Should().Be(15);
        ajustes.Mapa.EdadMaxMin.Should().Be(30);
        ajustes.Udp.ToleranciaDuplicadoMin.Should().Be(5);
        ajustes.Udp.MaxDatagramasPorSegundo.Should().Be(100);
        ajustes.Udp.MaxBytesDatagrama.Should().Be(2048);
        ajustes.Wavelog.EsperaInicialSeg.Should().Be(30);
        ajustes.Wavelog.EsperaMaximaSeg.Should().Be(900);
        ajustes.Wavelog.MaximoIntentos.Should().Be(8);
    }

    [Theory]
    [InlineData("127.0.0.1:2237", true)]
    [InlineData("localhost:2238", true)]
    [InlineData("192.168.1.255:2237", true)]
    [InlineData("127.0.0.1:0", false)]
    [InlineData("127.0.0.1:70000", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData(":2237", false)]
    [InlineData("::1:2237", false)]
    [InlineData("hostname.ejemplo:2237", false)]
    [InlineData("", false)]
    public void DestinoUdp_Analizar_ValidaDireccionYPuerto(string texto, bool valido)
    {
        // Act
        bool resultado = DestinoUdp.IntentarAnalizar(texto, out IPEndPoint _);

        // Assert
        resultado.Should().Be(valido);
    }

    // ------------------------------------------------------------ Clases, DTO y monitor

    [Fact]
    public void ClasesNecesidad_ElegiLaCategoriaDeMayorPrioridad()
    {
        // Arrange
        NecesidadIndicativo Con(params CategoriaNecesidad[] c) => new("X", null, false, null, true, null, null, c, true);

        // Act / Assert
        ClasesNecesidad.De(Con(CategoriaNecesidad.CuadriculaNueva, CategoriaNecesidad.EntidadNueva)).Should().Be("entidad-nueva");
        ClasesNecesidad.De(Con(CategoriaNecesidad.YaTrabajado, CategoriaNecesidad.YaConfirmado)).Should().Be("confirmado");
        ClasesNecesidad.De(Con(CategoriaNecesidad.YaTrabajado)).Should().Be("trabajado");
        ClasesNecesidad.De(Con()).Should().BeEmpty();
    }

    [Fact]
    public void Dto_Estacion_SeSerializaEnCamelCaseYConLasEtiquetasEnTexto()
    {
        // Arrange
        EstacionRoster estacion = new(
            "DL1ABC|Banda20m", "DL1ABC", null, BandaRadio.Banda20m, ModoOperacion.FT8, "local", -10, 0.1, 1500,
            DateTimeOffset.UtcNow.AddSeconds(-30), DateTimeOffset.UtcNow.AddSeconds(-30), 1, "CQ DL1ABC JO31", new InfoCq(true, ModificadorCq.Dx, null),
            new NecesidadIndicativo("DL1ABC", null, false, 14, true, "JO31", "EU", new[] { CategoriaNecesidad.CuadriculaNueva }, false),
            1400, 45, 51.5, 7, false, null);

        // Act
        string json = JsonSerializer.Serialize(EstacionRosterDto.Desde(estacion, DateTimeOffset.UtcNow), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // Assert
        json.Should().Contain("\"indicativo\":\"DL1ABC\"").And.Contain("\"banda\":\"20m\"").And.Contain("\"categorias\":[\"CuadriculaNueva\"]").And.Contain("\"modificadorCq\":\"Dx\"");
        JsonDocument.Parse(json).RootElement.GetProperty("edadSegundos").GetInt32().Should().BeInRange(29, 40);
    }

    [Fact]
    public void Monitor_NoPasaDeLaCapacidadYElTextoSeCopia()
    {
        // Arrange
        MonitorUdp monitor = new();

        // Act
        for (int i = 0; i < MonitorUdp.Capacidad + 100; i++)
        {
            monitor.Registrar("in", "Decode", "127.0.0.1:1", 1, "n" + i);
        }

        // Assert
        monitor.Obtener().Should().HaveCount(MonitorUdp.Capacidad);
        monitor.Obtener(3).Select(e => e.Resumen).Should().Equal("n" + (MonitorUdp.Capacidad + 97), "n" + (MonitorUdp.Capacidad + 98), "n" + (MonitorUdp.Capacidad + 99));
        monitor.ComoTexto(5).Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(5);
    }

    [Fact]
    public void Monitor_DiagnosticoQueNoCambia_NoDisparaElEvento()
    {
        // Arrange
        MonitorUdp monitor = new();
        int avisos = 0;
        monitor.DiagnosticoCambiado += (_, _) => avisos++;

        // Act
        monitor.FijarDiagnostico("emisor", "correcto", "bien");
        monitor.FijarDiagnostico("emisor", "correcto", "bien");
        monitor.FijarDiagnostico("emisor", "error", "mal", "haz algo");

        // Assert
        avisos.Should().Be(2);
        monitor.ObtenerDiagnosticos().Should().ContainSingle(d => d.Estado == "error" && d.Accion == "haz algo");
    }

    [Fact]
    public void Limitador_ElSegundoSiguienteReiniciaLaCuenta()
    {
        // Arrange
        FakeReloj reloj = new(DateTimeOffset.UtcNow);
        LimitadorFrecuencia limitador = new(reloj);

        // Act
        bool a = limitador.Permitir(2);
        bool b = limitador.Permitir(2);
        bool c = limitador.Permitir(2);
        reloj.Avanzar(TimeSpan.FromSeconds(1.1));
        bool d = limitador.Permitir(2);

        // Assert
        (a && b).Should().BeTrue();
        c.Should().BeFalse();
        d.Should().BeTrue();
    }

    private sealed class FakeReloj : TimeProvider
    {
        private DateTimeOffset _ahora;

        public FakeReloj(DateTimeOffset inicio)
        {
            _ahora = inicio;
        }

        public override DateTimeOffset GetUtcNow() => _ahora;

        public void Avanzar(TimeSpan t)
        {
            _ahora += t;
        }
    }

    // ------------------------------------------------------------ Linea base (Fase 0): colores y servidor UDP anterior

    [Fact]
    public void ColoreadorIndicativos_LineaBase_CqDirigidoYOtros()
    {
        // Arrange
        ColoreadorIndicativos coloreador = new(new Mock<IRepositorioQso>().Object, "EA4TST");

        // Act / Assert
        coloreador.DeterminarColor("CQ DL1ABC JO31", "DL1ABC", null, "20m").Should().Be(ColoreadorIndicativos.ColorCq);
        coloreador.DeterminarColor("EA4TST DL1ABC -10", "DL1ABC", "EA4TST", "20m").Should().Be(ColoreadorIndicativos.ColorDirigido);
        coloreador.DeterminarColor("W1AW DL1ABC -10", "DL1ABC", "W1AW", "20m").Should().Be(ColoreadorIndicativos.ColorPorDefecto);
    }

    [Fact]
    public void ColoreadorIndicativos_AlimentadoPorElEvaluador_ColoreaEntidadNuevaYTrabajadas()
    {
        // Arrange
        (IndiceLogbook indice, ProveedorResolutorEntidades resolutor) = IndiceDePrueba();
        ColoreadorIndicativos coloreador = new(new Mock<IRepositorioQso>().Object, "EA4TST", new EvaluadorNecesidades(indice, resolutor));

        // Act / Assert
        coloreador.DeterminarColor("CQ VK2ABC QF56", "VK2ABC", null, "20m").Should().Be(ColoreadorIndicativos.ColorNuevoDxcc);
        coloreador.DeterminarColor("CQ DL2XYZ JO31", "DL2XYZ", null, "40m").Should().Be(ColoreadorIndicativos.ColorNuevoBanda);
        coloreador.DeterminarColor("CQ DL1ABC JO31", "DL1ABC", null, "20m").Should().Be(ColoreadorIndicativos.ColorSinConfirmar);
        coloreador.DeterminarColor("CQ DL2XYZ JO31", "DL2XYZ", null, "20m").Should().Be(ColoreadorIndicativos.ColorCq);
    }

    private static (IndiceLogbook, ProveedorResolutorEntidades) IndiceDePrueba()
    {
        ProveedorResolutorEntidades resolutor = new();
        IndiceLogbook indice = new(resolutor);
        Qso qso = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddDays(-1), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10");
        indice.Reconstruir(new[] { qso }, new HashSet<Guid>(), false);
        return (indice, resolutor);
    }

    [Fact]
    public async Task ServidorUdpAnterior_LineaBase_AtiendeHaltTxConElEsquema2()
    {
        // Arrange: el servidor antiguo se conserva en el codigo; esta prueba fija lo que hace con una orden HaltTx.
        BancoInterop banco = new();
        int puerto = ApoyoRed.PuertoLibre();
        ServidorUdpWsjtx servidor = new(banco.Estado, banco.Operacion.Object, banco.Decodificadores.Object, NullLogger<ServidorUdpWsjtx>.Instance, puerto);
        await servidor.StartAsync(CancellationToken.None);
        await Task.Delay(300);
        using UdpClient cliente = new(new IPEndPoint(IPAddress.Loopback, 0));
        byte[] halt = EscritorMensajeWsjtx.SerializarHaltTx(new MensajeHaltTx("X", false), 2);
        // El servidor anterior solo entiende el esquema 2 y lee el tipo sin leer el Id: basta la cabecera.

        // Act
        await cliente.SendAsync(halt, halt.Length, new IPEndPoint(IPAddress.Loopback, puerto));
        bool detenida = await ApoyoRed.EsperarAsync(() => banco.Operacion.Invocations.Any(i => i.Method.Name == nameof(IServicioOperacionDigital.DetenerTxAsync)), 2000);
        await servidor.StopAsync(CancellationToken.None);

        // Assert
        detenida.Should().BeTrue();
    }
}
