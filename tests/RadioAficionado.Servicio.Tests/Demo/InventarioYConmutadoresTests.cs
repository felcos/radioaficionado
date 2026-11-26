using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Demo;
using RadioAficionado.Servicio.Demo;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Demo;

/// <summary>
/// Inventario de salidas del mundo real: falla si aparece un cliente, servidor, emisor, receptor, enlace o dispositivo con salida al exterior
/// que no este inventariado (asi un servicio nuevo no puede olvidarse de cerrarlo en demo).
/// </summary>
public sealed class InventarioSalidasMundoRealTests
{
    private static readonly Regex _patronConSalida = new(
        @"^(Cliente|Emisor|Receptor|Servidor|Enlace)[A-Z]|^(ProveedorGpio|ProveedorHid|GestorProceso|PipelineAudioNAudio|RepositorioQso$)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Clases que casan con el patron pero no abren ninguna salida (con el motivo). Cada excepcion debe justificarse.</summary>
    private static readonly IReadOnlyDictionary<string, string> _exentas = new Dictionary<string, string>
    {
        ["ClienteHubDecodificaciones"] = "interfaz de cliente del hub local",
        ["EnlaceEstacionRelay"] = "cableado interno de la estacion compartida; sus ordenes y estado pasan por ClienteRelaySignalR, que respeta la demo",
        ["ClienteUdp"] = "registro (DTO) de un cliente en el monitor UDP, no abre ninguna conexion",
        ["ServidorMock"] = "doble de pruebas"
    };

    private static IEnumerable<Assembly> Ensamblados()
    {
        yield return typeof(RadioAficionado.Servicio.Remoto.ClienteRelaySignalR).Assembly;
        yield return typeof(RadioAficionado.Infraestructura.Confirmaciones.ClienteLoTW).Assembly;
        yield return typeof(RadioAficionado.Nativo.Rig.ClienteRigctld).Assembly;
        yield return typeof(RadioAficionado.Nativo.Packet.ClienteKissTcp).Assembly;
        yield return typeof(RadioAficionado.Nativo.Rotador.ClienteRotctld).Assembly;
        yield return typeof(RadioAficionado.Nativo.Audio.PipelineAudioNAudio).Assembly;
        yield return typeof(RadioAficionado.Nativo.Sdr.FuenteIqSintetica).Assembly;
    }

    private static IEnumerable<string> ClasesConPosibleSalida() =>
        Ensamblados()
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && !t.IsNested && t.IsPublic && !t.IsGenericTypeDefinition)
            .Select(t => t.Name)
            .Where(n => _patronConSalida.IsMatch(n))
            .Distinct()
            .OrderBy(n => n, StringComparer.Ordinal);

    [Fact]
    public void TodaClaseConSalidaAlExterior_EstaInventariadaOExentaConMotivo()
    {
        // Act
        List<string> sinInventariar = ClasesConPosibleSalida()
            .Where(n => InventarioSalidasMundoReal.Buscar(n) is null && !_exentas.ContainsKey(n))
            .ToList();

        // Assert
        sinInventariar.Should().BeEmpty("cada cliente, servidor, emisor, receptor o enlace nuevo debe registrarse en InventarioSalidasMundoReal con su cierre en demo");
    }

    [Fact]
    public void TodaEntradaDelInventario_TieneUnCierreValidoYUnaDescripcion()
    {
        // Assert
        InventarioSalidasMundoReal.Todas.Should().OnlyContain(s => InventarioSalidasMundoReal.CierresValidos.Contains(s.CierreEnDemo));
        InventarioSalidasMundoReal.Todas.Should().OnlyContain(s => !string.IsNullOrWhiteSpace(s.Descripcion));
        InventarioSalidasMundoReal.Todas.Select(s => s.Tipo).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void TodaEntradaDelInventario_ApuntaAUnaClaseQueExisteOEsConocida()
    {
        // Arrange
        HashSet<string> existentes = Ensamblados().Concat(new[] { typeof(RadioAficionado.Infraestructura.Persistencia.RepositorioQso).Assembly, typeof(RadioAficionado.Servicio.Servicios.ServidorUdpWsjtx).Assembly, typeof(RadioAficionado.Infraestructura.Correo.ServidorB2fSimulado).Assembly })
            .SelectMany(a => a.GetTypes()).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        HashSet<string> conocidas = new(StringComparer.Ordinal) { "ClienteDxCluster", "ClienteAprsRf", "EmisorAprsRf", "ClienteAprsIs", "ClienteSntpUdp", "ClienteDatosSolares", "ClientePskReporter", "ClienteWavelog" };

        // Act
        List<string> huerfanas = InventarioSalidasMundoReal.Todas.Select(s => s.Tipo).Where(t => !existentes.Contains(t) && !conocidas.Contains(t)).ToList();

        // Assert
        huerfanas.Should().BeEmpty();
    }

    [Fact]
    public void LasSalidasQueElServicioRespeta_ConsultanElConmutadorDeDemo()
    {
        // Arrange: los servicios marcados "servicio_lo_respeta" y que viven en el Servicio deben tener un campo o parametro de IServicioModoDemo
        // o de RegistroModoDemo (el gancho existente de la interoperabilidad).
        string[] esperados = { "ClienteRelaySignalR", "ClienteDxClusterTelnet", "EmisorUdpWsjtx", "ServicioN1mm", "ProcesadorMensajesUdp", "ServicioAutomatizacionWavelog", "ServicioPacket" };
        IEnumerable<Type> tipos = typeof(RadioAficionado.Servicio.Remoto.ClienteRelaySignalR).Assembly.GetTypes().Where(t => esperados.Contains(t.Name));

        // Act
        List<string> sinGancho = tipos
            .Where(t => !t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Any(f => f.FieldType == typeof(IServicioModoDemo) || f.FieldType.Name == "RegistroModoDemo"))
            .Select(t => t.Name)
            .ToList();

        // Assert
        sinGancho.Should().BeEmpty();
        tipos.Count().Should().Be(esperados.Length);
    }

    [Fact]
    public void TextosDelRecurso_EspanolEInglesTienenLasMismasClavesYMarcadores()
    {
        // Arrange
        Dictionary<string, string> es = Leer("RecursoDemo.es.resx");
        Dictionary<string, string> en = Leer("RecursoDemo.en.resx");

        // Assert
        en.Keys.Should().BeEquivalentTo(es.Keys);
        ClavesDemo.Todas.Should().BeSubsetOf(es.Keys);
        foreach (string clave in es.Keys)
        {
            Marcadores(en[clave]).Should().BeEquivalentTo(Marcadores(es[clave]), "la clave {0} debe llevar los mismos marcadores en los dos idiomas", clave);
            en[clave].Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void TextosDelRecurso_TodosLosCodigosDeErrorQueDevuelveLaApiTienenTraduccion()
    {
        // Arrange
        string[] codigos =
        {
            "Demo_Err_YaActiva", "Demo_Err_NoActiva", "Demo_Err_Transmitiendo", "Demo_Err_ContactoEnCurso", "Demo_Err_EscenarioNoEncontrado", "Demo_Err_ParametrosInvalidos",
            "Demo_Err_BloqueadoEnDemo", "Demo_Err_YaGrabando", "Demo_Err_NoGrabando", "Demo_Err_DiscoInsuficiente", "Demo_Err_SesionNoEncontrada", "Demo_Err_SinSesionAbierta",
            "Demo_Err_ArchivoCorrupto", "Demo_Err_VersionNoSoportada", "Demo_Err_HuellaNoCoincide", "Demo_Err_RutaSospechosa", "Demo_Err_TamanoDesproporcionado",
            "Demo_Err_DemasiadosFicheros", "Demo_Err_SesionSinManifiesto", "Demo_Err_ManifiestoInvalido", "Demo_Err_EventosInvalidos", "Demo_Err_FaltaConfirmacion",
            "Demo_Err_IndicativoNecesario", "Demo_Err_AvisoAudio", "Demo_Err_KioscoActivo", "Demo_Err_ClaveIncorrecta"
        };

        // Assert
        ClavesDemo.Todas.Should().Contain(codigos);
    }

    private static Dictionary<string, string> Leer(string nombre)
    {
        string directorio = AppContext.BaseDirectory;
        string? raiz = directorio;
        while (raiz is not null && !Directory.Exists(Path.Combine(raiz, "src", "RadioAficionado.Servicio", "Resources")))
        {
            raiz = Path.GetDirectoryName(raiz);
        }

        raiz.Should().NotBeNull("no se encontro la carpeta de recursos del Servicio");
        XDocument documento = XDocument.Load(Path.Combine(raiz!, "src", "RadioAficionado.Servicio", "Resources", nombre));
        return documento.Root!.Elements("data").ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty);
    }

    private static IEnumerable<string> Marcadores(string texto) => Regex.Matches(texto, @"\{\d+\}").Select(m => m.Value).Distinct().OrderBy(m => m, StringComparer.Ordinal);
}

/// <summary>Conmutadores de audio y libro: en demo ninguna orden ni contacto llega a lo real.</summary>
public sealed class ConmutadoresDemoTests
{
    private static Qso Contacto(string indicativo) =>
        Qso.Crear(new Indicativo("EA4TST"), new Indicativo(indicativo), DateTimeOffset.UtcNow.AddMinutes(-5), Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, "-10", 25, null, "x");

    [Fact]
    public async Task RepositorioQsoConmutable_EnDemo_ElContactoNuncaLlegaAlLibroReal()
    {
        // Arrange
        Mock<IRepositorioQso> real = new();
        RepositorioQsoDemo demo = new();
        EstadoModoDemo estado = new();
        RepositorioQsoConmutable conmutable = new(real.Object, demo, estado);
        estado.Establecer(ModoAplicacion.Demo, null);

        // Act
        await conmutable.AgregarAsync(Contacto("K1ABC"), default);
        int enDemo = await conmutable.ContarAsync(default);

        // Assert
        real.Verify(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()), Times.Never);
        real.Verify(r => r.ContarAsync(It.IsAny<CancellationToken>()), Times.Never);
        enDemo.Should().Be(1);
        (await demo.ContarAsync(default)).Should().Be(1);
    }

    [Fact]
    public async Task RepositorioQsoConmutable_EnReproduccionTambienUsaElLibroDePractica()
    {
        // Arrange
        Mock<IRepositorioQso> real = new();
        EstadoModoDemo estado = new();
        RepositorioQsoDemo demo = new();
        RepositorioQsoConmutable conmutable = new(real.Object, demo, estado);
        estado.Establecer(ModoAplicacion.Reproduccion, null);

        // Act
        await conmutable.AgregarAsync(Contacto("W9XYZ"), default);

        // Assert
        real.Verify(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()), Times.Never);
        (await demo.ContarAsync(default)).Should().Be(1);
    }

    [Fact]
    public async Task RepositorioQsoConmutable_EnModoReal_UsaElLibroReal()
    {
        // Arrange
        Mock<IRepositorioQso> real = new();
        RepositorioQsoDemo demo = new();
        RepositorioQsoConmutable conmutable = new(real.Object, demo, new EstadoModoDemo());

        // Act
        await conmutable.AgregarAsync(Contacto("K1ABC"), default);

        // Assert
        real.Verify(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()), Times.Once);
        (await demo.ContarAsync(default)).Should().Be(0);
    }

    [Fact]
    public async Task PipelineAudioConmutable_EnDemo_NingunaOrdenLlegaAlDispositivoReal()
    {
        // Arrange
        Mock<IAudioPipeline> real = new();
        PipelineAudioSimulado simulado = new();
        EstadoModoDemo estado = new();
        PipelineAudioConmutable audio = new(real.Object, simulado, estado);
        estado.Establecer(ModoAplicacion.Demo, null);

        // Act
        await audio.IniciarCapturaAsync("tarjeta-real", 12000);
        await audio.TransmitirAudioAsync(new short[1000]);
        await audio.DetenerCapturaAsync();

        // Assert
        real.Verify(r => r.IniciarCapturaAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        real.Verify(r => r.TransmitirAudioAsync(It.IsAny<ReadOnlyMemory<short>>(), It.IsAny<CancellationToken>()), Times.Never);
        simulado.MuestrasTransmitidas.Should().Be(1000);
    }

    [Fact]
    public async Task PipelineAudioConmutable_EnModoReal_DelegaEnElDispositivoReal()
    {
        // Arrange
        Mock<IAudioPipeline> real = new();
        PipelineAudioConmutable audio = new(real.Object, new PipelineAudioSimulado(), new EstadoModoDemo());

        // Act
        await audio.IniciarCapturaAsync("tarjeta", 12000);
        await audio.TransmitirAudioAsync(new short[10]);

        // Assert
        real.Verify(r => r.IniciarCapturaAsync("tarjeta", 12000, It.IsAny<CancellationToken>()), Times.Once);
        real.Verify(r => r.TransmitirAudioAsync(It.IsAny<ReadOnlyMemory<short>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PipelineAudioConmutable_LosConsumidoresSoloRecibenLaFuenteActiva()
    {
        // Arrange
        Action<MuestraAudio>? consumidorEnLaFuenteReal = null;
        Mock<IAudioPipeline> real = new();
        real.Setup(r => r.Suscribir(It.IsAny<Action<MuestraAudio>>())).Callback<Action<MuestraAudio>>(a => consumidorEnLaFuenteReal = a).Returns(Guid.NewGuid());
        PipelineAudioSimulado simulado = new();
        await simulado.IniciarCapturaAsync("x");
        EstadoModoDemo estado = new();
        PipelineAudioConmutable audio = new(real.Object, simulado, estado);
        List<string> recibidos = new();
        audio.Suscribir(m => recibidos.Add(m.Datos.Length.ToString()));
        MuestraAudio muestra = new(new short[10], 12000, DateTimeOffset.UtcNow);

        // Act: en demo, el audio real no llega y el simulado si; en modo real, al reves.
        estado.Establecer(ModoAplicacion.Demo, null);
        consumidorEnLaFuenteReal!(muestra);
        simulado.Publicar(new short[1200]);
        estado.Establecer(ModoAplicacion.Real, null);
        simulado.Publicar(new short[1200]);
        consumidorEnLaFuenteReal(muestra);

        // Assert
        recibidos.Should().Equal("1200", "10");
    }

    [Fact]
    public void EstadoModoDemo_DemostracionRemotaSoloCuentaSiHaySimulacionYSeApagaAlSalir()
    {
        // Arrange
        EstadoModoDemo estado = new();
        estado.FijarDemostracionRemota(true);

        // Act
        bool enReal = estado.DemostracionRemotaActiva;
        estado.Establecer(ModoAplicacion.Demo, null);
        bool enDemo = estado.DemostracionRemotaActiva;
        estado.Establecer(ModoAplicacion.Real, null);
        estado.Establecer(ModoAplicacion.Demo, null);
        bool trasSalir = estado.DemostracionRemotaActiva;

        // Assert
        enReal.Should().BeFalse();
        enDemo.Should().BeTrue();
        trasSalir.Should().BeFalse();
    }

    [Fact]
    public void EstadoModoDemo_ModoCambiadoSeDisparaYEsSimuladoCoincideConElModo()
    {
        // Arrange
        EstadoModoDemo estado = new();
        List<ModoAplicacion> cambios = new();
        estado.ModoCambiado += (_, m) => cambios.Add(m);

        // Act
        estado.Establecer(ModoAplicacion.Demo, null);
        estado.Establecer(ModoAplicacion.Reproduccion, null);
        estado.Establecer(ModoAplicacion.Real, null);

        // Assert
        cambios.Should().Equal(ModoAplicacion.Demo, ModoAplicacion.Reproduccion, ModoAplicacion.Real);
        estado.EsSimulado.Should().BeFalse();
    }
}
