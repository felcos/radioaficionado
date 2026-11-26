using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Infraestructura.Calidad;
using RadioAficionado.Infraestructura.Demo;

namespace RadioAficionado.Infraestructura.Tests.Demo;

/// <summary>Carpeta temporal de pruebas que se borra al terminar.</summary>
public abstract class CarpetaTemporalDemo : IDisposable
{
    protected CarpetaTemporalDemo()
    {
        Carpeta = Path.Combine(Path.GetTempPath(), "ra-test-demo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Carpeta);
    }

    protected string Carpeta { get; }

    protected static readonly DateTimeOffset Inicio = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Carpeta, true);
        }
        catch (IOException)
        {
            // Carpeta temporal de la prueba: la limpia el sistema.
        }
    }

    /// <summary>Graba una sesion completa (decodificaciones, contacto, marcador y 20 s de audio) y devuelve la ruta del archivo.</summary>
    protected async Task<string> GrabarSesionDeEjemploAsync(string indicativo = "EA4TST", string cuadricula = "IN80", bool conAudio = true)
    {
        RelojDemoManual reloj = new(Inicio);
        await using GrabadorSesionEnDisco grabador = new(Carpeta, reloj, "1.0.0", 1024, _ => long.MaxValue);
        await grabador.IniciarAsync(new ManifiestoSesion { Nombre = "Ejemplo", Origen = "real", Indicativo = indicativo, Cuadricula = cuadricula, Etiquetas = new List<string> { "prueba" } });
        grabador.Registrar("estado_rig", new { frecuenciaHz = 14074000, modo = "USB" });
        reloj.Avanzar(TimeSpan.FromSeconds(1));
        if (conAudio)
        {
            grabador.RegistrarAudio(new short[GrabadorSesionEnDisco.TasaAudioHz * 20]);
        }

        reloj.Avanzar(TimeSpan.FromSeconds(14));
        grabador.Registrar("decodificacion", new { texto = $"CQ {indicativo} {cuadricula}", snr = -10, hz = 1500, dt = 0.2, modo = "FT8", emisor = indicativo, localizador = cuadricula });
        reloj.Avanzar(TimeSpan.FromSeconds(1));
        grabador.Registrar("decodificacion", new { texto = $"{indicativo} K1ABC FN42", snr = -12, hz = 900, dt = 0.1, modo = "FT8", emisor = "K1ABC", destinatario = indicativo, localizador = "FN42" });
        grabador.Registrar("marcador", new { texto = $"Llamada de {indicativo}" });
        grabador.Registrar("nota", new { texto = $"Nota en {cuadricula}" });
        grabador.Registrar("contacto", new { indicativo = "K1ABC", localizador = "FN42", inicio = "2026-11-20T12:00:16Z", snrEnviado = -10, snrRecibido = -12, frecuenciaHz = 14074000, modo = "FT8" });
        reloj.Avanzar(TimeSpan.FromSeconds(5));
        return await grabador.DetenerAsync();
    }

    protected static SesionLeida Abrir(string ruta, out ContenidoZipSesion contenido)
    {
        contenido = new ContenidoZipSesion(ruta);
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido);
        resultado.Valida.Should().BeTrue(string.Join(",", resultado.Errores));
        return sesion!;
    }
}

/// <summary>Grabacion incremental: cero eventos perdidos, audio en segmentos, disco bajo y recuperacion.</summary>
public sealed class GrabadorSesionEnDiscoTests : CarpetaTemporalDemo
{
    [Fact]
    public async Task Grabar_MilEventos_ElContadorDelManifiestoCoincideConElDeLaSesionEnVivo()
    {
        // Arrange
        RelojDemoManual reloj = new(Inicio);
        await using GrabadorSesionEnDisco grabador = new(Carpeta, reloj, "1.0.0", 1024, _ => long.MaxValue);
        await grabador.IniciarAsync(new ManifiestoSesion { Nombre = "Carga" });

        // Act
        for (int i = 0; i < 1000; i++)
        {
            grabador.Registrar(i % 2 == 0 ? "decodificacion" : "estado_rig", new { i });
            reloj.Avanzar(TimeSpan.FromMilliseconds(10));
        }

        long enVivo = grabador.Eventos;
        string ruta = await grabador.DetenerAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        using (contenido)
        {
            // Assert
            enVivo.Should().Be(1000);
            sesion.Eventos.Should().HaveCount(1000);
            sesion.Manifiesto.Contadores.Values.Sum().Should().Be(1000);
            sesion.Eventos.Select(e => e.Orden).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        }
    }

    [Fact]
    public async Task Detener_EscribeManifiestoConVersionHuellasYDuracion()
    {
        // Act
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        using (contenido)
        {
            // Assert
            sesion.Manifiesto.VersionEsquema.Should().Be("1.0");
            sesion.Manifiesto.VersionAplicacion.Should().Be("1.0.0");
            sesion.Manifiesto.InicioUtc.Should().Be(Inicio);
            sesion.Manifiesto.DuracionSegundos.Should().Be(21);
            sesion.Manifiesto.Huellas.Keys.Should().Contain(PartesSesion.Eventos);
            sesion.Manifiesto.Pistas.Should().Contain("audio");
        }
    }

    [Fact]
    public async Task RegistrarAudio_ParteEnSegmentosDe60SegundosConNombreUtc()
    {
        // Arrange
        RelojDemoManual reloj = new(Inicio);
        await using GrabadorSesionEnDisco grabador = new(Carpeta, reloj, "1.0.0", 1024, _ => long.MaxValue);
        await grabador.IniciarAsync(new ManifiestoSesion());

        // Act
        grabador.RegistrarAudio(new short[GrabadorSesionEnDisco.TasaAudioHz * 150]);
        string ruta = await grabador.DetenerAsync();
        using ContenidoZipSesion contenido = new(ruta);

        // Assert
        List<string> segmentos = contenido.Entradas.Where(e => e.Ruta.StartsWith("audio/", StringComparison.Ordinal)).Select(e => e.Ruta).OrderBy(r => r, StringComparer.Ordinal).ToList();
        segmentos.Should().HaveCount(3);
        segmentos[0].Should().Be("audio/20261120T120000Z.pcm");
        contenido.Entradas.Where(e => e.Ruta.StartsWith("audio/", StringComparison.Ordinal)).Sum(e => e.Tamano).Should().Be(150L * GrabadorSesionEnDisco.TasaAudioHz * 2);
    }

    [Fact]
    public async Task IniciarAsync_YaGrabando_Lanza()
    {
        // Arrange
        await using GrabadorSesionEnDisco grabador = new(Carpeta, new RelojDemoManual(Inicio), "1.0.0", 1024, _ => long.MaxValue);
        await grabador.IniciarAsync(new ManifiestoSesion());

        // Act
        Func<Task> otra = () => grabador.IniciarAsync(new ManifiestoSesion());

        // Assert
        await otra.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task IniciarAsync_SinEspacioMinimo_LanzaIoExceptionYNoCreaNada()
    {
        // Arrange
        await using GrabadorSesionEnDisco grabador = new(Carpeta, new RelojDemoManual(Inicio), "1.0.0", 1000, _ => 10);

        // Act
        Func<Task> iniciar = () => grabador.IniciarAsync(new ManifiestoSesion());

        // Assert
        await iniciar.Should().ThrowAsync<IOException>();
        Directory.EnumerateDirectories(Carpeta).Should().BeEmpty();
    }

    [Fact]
    public async Task DiscoBajoDuranteLaGrabacion_SeDetieneYLaSesionQuedaIntegra()
    {
        // Arrange
        long libre = long.MaxValue;
        await using GrabadorSesionEnDisco grabador = new(Carpeta, new RelojDemoManual(Inicio), "1.0.0", 1000, _ => libre);
        string? rutaAviso = null;
        grabador.GrabacionDetenida += (_, par) => rutaAviso = par.Ruta;
        await grabador.IniciarAsync(new ManifiestoSesion());
        for (int i = 0; i < 50; i++)
        {
            grabador.Registrar("decodificacion", new { i });
        }

        // Act: el disco se queda corto; la comprobacion se hace cada 100 eventos.
        libre = 10;
        for (int i = 0; i < 150; i++)
        {
            grabador.Registrar("decodificacion", new { i });
        }

        // Assert
        grabador.Grabando.Should().BeFalse();
        rutaAviso.Should().NotBeNull();
        SesionLeida sesion = Abrir(rutaAviso!, out ContenidoZipSesion contenido);
        using (contenido)
        {
            sesion.Eventos.Should().HaveCountGreaterThanOrEqualTo(100);
        }
    }

    [Fact]
    public async Task DiscoBajoAlAbrirUnSegmentoDeAudio_SeDetieneConIntegridad()
    {
        // Arrange
        long libre = long.MaxValue;
        await using GrabadorSesionEnDisco grabador = new(Carpeta, new RelojDemoManual(Inicio), "1.0.0", 1000, _ => libre);
        string? rutaAviso = null;
        grabador.GrabacionDetenida += (_, par) => rutaAviso = par.Ruta;
        await grabador.IniciarAsync(new ManifiestoSesion());
        grabador.Registrar("nota", new { texto = "antes" });
        grabador.RegistrarAudio(new short[GrabadorSesionEnDisco.TasaAudioHz * 60]);

        // Act: el segundo segmento ya no cabe.
        libre = 5;
        grabador.RegistrarAudio(new short[GrabadorSesionEnDisco.TasaAudioHz * 10]);

        // Assert
        grabador.Grabando.Should().BeFalse();
        SesionLeida sesion = Abrir(rutaAviso!, out ContenidoZipSesion contenido);
        using (contenido)
        {
            sesion.Eventos.Should().Contain(e => e.Tipo == "nota");
        }
    }

    [Fact]
    public async Task BufferCircular_GuardaSoloLosUltimosSegundosEnUnaSesionNueva()
    {
        // Arrange
        RelojDemoManual reloj = new(Inicio);
        BufferCircularSesion buffer = new(TimeSpan.FromSeconds(60), reloj);
        buffer.Registrar("nota", new { texto = "vieja" });
        reloj.Avanzar(TimeSpan.FromSeconds(90));
        buffer.Registrar("nota", new { texto = "reciente" });
        buffer.RegistrarAudio(new short[1200]);

        // Act
        string ruta = await buffer.GuardarAsync(Carpeta, new ManifiestoSesion { Nombre = "Ultimo minuto", Origen = "demo" });
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        using (contenido)
        {
            // Assert
            sesion.Eventos.Where(e => e.Tipo == "nota").Select(e => e.Texto("texto")).Should().Equal("reciente");
            sesion.Manifiesto.Pistas.Should().Contain("audio");
        }
    }
}

/// <summary>Biblioteca: busqueda, recuperacion, importacion de archivos no confiables, cuota y borrado.</summary>
public sealed class RepositorioSesionesEnDiscoTests : CarpetaTemporalDemo
{
    [Fact]
    public async Task Listar_ConBusquedaPorNombreEtiquetaYFecha()
    {
        // Arrange
        await GrabarSesionDeEjemploAsync();
        RepositorioSesionesEnDisco repo = new(Carpeta);

        // Act
        IReadOnlyList<ResumenSesion> todas = await repo.ListarAsync(null);
        IReadOnlyList<ResumenSesion> porEtiqueta = await repo.ListarAsync("prueba");
        IReadOnlyList<ResumenSesion> porFecha = await repo.ListarAsync("2026-11-20");
        IReadOnlyList<ResumenSesion> ninguna = await repo.ListarAsync("no-existe");

        // Assert
        todas.Should().ContainSingle();
        porEtiqueta.Should().ContainSingle();
        porFecha.Should().ContainSingle();
        ninguna.Should().BeEmpty();
    }

    [Fact]
    public async Task BorrarAsync_EliminaLaSesion()
    {
        // Arrange
        await GrabarSesionDeEjemploAsync();
        RepositorioSesionesEnDisco repo = new(Carpeta);
        Guid id = (await repo.ListarAsync(null))[0].Id;

        // Act
        bool existia = await repo.BorrarAsync(id);
        bool otraVez = await repo.BorrarAsync(id);

        // Assert
        existia.Should().BeTrue();
        otraVez.Should().BeFalse();
        (await repo.ListarAsync(null)).Should().BeEmpty();
    }

    [Fact]
    public async Task Recuperar_CarpetaSinCerrarConUltimaLineaTruncada_RecuperaHastaElUltimoEventoValido()
    {
        // Arrange: carpeta de trabajo como la que deja un cierre brusco (sin huellas, con la ultima linea a medias).
        Guid id = Guid.NewGuid();
        string trabajo = Path.Combine(Carpeta, id.ToString("N") + GrabadorSesionEnDisco.SufijoTrabajo);
        Directory.CreateDirectory(Path.Combine(trabajo, "audio"));
        ManifiestoSesion manifiesto = new() { Id = id, Nombre = "Interrumpida", InicioUtc = Inicio, Origen = "real" };
        File.WriteAllText(Path.Combine(trabajo, PartesSesion.Manifiesto), JsonSerializer.Serialize(manifiesto, OpcionesJsonSesion.Opciones));
        StringBuilder eventos = new();
        for (int i = 1; i <= 30; i++)
        {
            EventoSesion e = EventoSesion.Crear("decodificacion", i, Inicio.AddSeconds(i), new { texto = "CQ K1ABC FN42", snr = -9, hz = 1000 });
            e.Orden = i;
            eventos.Append(JsonSerializer.Serialize(e, OpcionesJsonSesion.Opciones)).Append('\n');
        }

        eventos.Append("{\"n\":31,\"t\":31,\"tipo\":\"decod");
        File.WriteAllText(Path.Combine(trabajo, PartesSesion.Eventos), eventos.ToString());
        RepositorioSesionesEnDisco repo = new(Carpeta);

        // Act
        IReadOnlyList<ResumenSesion> antes = await repo.ListarAsync(null);
        string? ruta = await repo.RecuperarAsync(id);

        // Assert
        antes.Should().ContainSingle(s => s.Estado == "sin_cerrar");
        ruta.Should().NotBeNull();
        SesionLeida recuperada = Abrir(ruta!, out ContenidoZipSesion contenido);
        using (contenido)
        {
            recuperada.Eventos.Should().HaveCount(30);
            recuperada.Manifiesto.Notas.Should().Contain("ecuperada");
        }

        Directory.Exists(trabajo).Should().BeFalse();
    }

    [Fact]
    public async Task Importar_SesionValida_QuedaEnLaBiblioteca()
    {
        // Arrange
        string origen = await GrabarSesionDeEjemploAsync();
        string destino = Path.Combine(Carpeta, "destino");
        RepositorioSesionesEnDisco repo = new(destino);

        // Act
        ResultadoValidacionSesion resultado = await repo.ImportarAsync(origen);

        // Assert
        resultado.Valida.Should().BeTrue();
        (await repo.ListarAsync(null)).Should().ContainSingle();
    }

    [Fact]
    public async Task Importar_ArchivoConRutaFueraDeLaCarpeta_SeRechazaYNoSeEscribeNadaFuera()
    {
        // Arrange
        string malicioso = Path.Combine(Carpeta, "malicioso.rasesion");
        using (FileStream fs = File.Create(malicioso))
        using (ZipArchive zip = new(fs, ZipArchiveMode.Create))
        {
            Escribir(zip, "manifiesto.json", """{"versionEsquema":"1.0","inicioUtc":"2026-11-20T12:00:00Z"}""");
            Escribir(zip, "../../fuera.txt", "contenido hostil");
        }

        string destino = Path.Combine(Carpeta, "biblioteca");
        RepositorioSesionesEnDisco repo = new(destino);

        // Act
        ResultadoValidacionSesion resultado = await repo.ImportarAsync(malicioso);

        // Assert
        resultado.Valida.Should().BeFalse();
        resultado.Errores.Should().Contain("Demo_Err_RutaSospechosa");
        Directory.EnumerateFiles(destino).Should().BeEmpty();
        File.Exists(Path.Combine(Carpeta, "fuera.txt")).Should().BeFalse();
        File.Exists(Path.Combine(Path.GetDirectoryName(Carpeta)!, "fuera.txt")).Should().BeFalse();
    }

    [Fact]
    public async Task Importar_ArchivoQueNoEsUnZip_SeRechazaComoCorrupto()
    {
        // Arrange
        string basura = Path.Combine(Carpeta, "basura.rasesion");
        File.WriteAllBytes(basura, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        RepositorioSesionesEnDisco repo = new(Path.Combine(Carpeta, "biblioteca"));

        // Act
        ResultadoValidacionSesion resultado = await repo.ImportarAsync(basura);

        // Assert
        resultado.Valida.Should().BeFalse();
        resultado.Errores.Should().Contain("Demo_Err_ArchivoCorrupto");
    }

    [Fact]
    public async Task Importar_SesionDeUnaVersionMayor_SeRechazaIndicandoLaVersionNecesaria()
    {
        // Arrange
        string futura = Path.Combine(Carpeta, "futura.rasesion");
        using (FileStream fs = File.Create(futura))
        using (ZipArchive zip = new(fs, ZipArchiveMode.Create))
        {
            Escribir(zip, "manifiesto.json", """{"versionEsquema":"3.0","versionAplicacion":"7.2.0"}""");
        }

        RepositorioSesionesEnDisco repo = new(Path.Combine(Carpeta, "biblioteca"));

        // Act
        ResultadoValidacionSesion resultado = await repo.ImportarAsync(futura);

        // Assert
        resultado.Errores.Should().Contain("Demo_Err_VersionNoSoportada");
        resultado.VersionAplicacionNecesaria.Should().Be("7.2.0");
    }

    [Fact]
    public void FlujoLimitado_SiLaParteTieneMasDatosDeLosDeclarados_Lanza()
    {
        // Arrange: simula una bomba de compresion cuyo tamano declarado miente.
        using FlujoLimitado flujo = new(new MemoryStream(new byte[5000]), 1000);
        byte[] buffer = new byte[4096];

        // Act
        Action leer = () => { while (flujo.Read(buffer, 0, buffer.Length) > 0) { } };

        // Assert
        leer.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public async Task Cuota_SeSuperaYSeProponeBorrarLasMasAntiguasSinBorrarNada()
    {
        // Arrange
        await GrabarSesionDeEjemploAsync();
        RepositorioSesionesEnDisco repo = new(Carpeta, cuotaBytes: 1);

        // Act
        bool superada = repo.CuotaSuperada;
        IReadOnlyList<Guid> propuesta = await repo.ProponerBorradoAsync();

        // Assert
        superada.Should().BeTrue();
        propuesta.Should().ContainSingle();
        (await repo.ListarAsync(null)).Should().ContainSingle();
    }

    [Fact]
    public async Task Abrir_ConHuellaAlteradaEnTolerante_AbreConAviso()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        string modificada = Path.Combine(Carpeta, "modificada.rasesion");
        using (ZipArchive origen = ZipFile.OpenRead(ruta))
        using (FileStream fs = File.Create(modificada))
        using (ZipArchive zip = new(fs, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entrada in origen.Entries)
            {
                using StreamReader lector = new(entrada.Open());
                string contenido = lector.ReadToEnd();
                Escribir(zip, entrada.FullName, entrada.FullName == "eventos.jsonl" ? contenido + "\n\n" : contenido);
            }
        }

        // Act
        using ContenidoZipSesion contenidoZip = new(modificada);
        (SesionLeida? estricta, ResultadoValidacionSesion rEstricta) = ValidadorSesion.Leer(contenidoZip);
        (SesionLeida? tolerante, ResultadoValidacionSesion rTolerante) = ValidadorSesion.Leer(contenidoZip, null, tolerante: true);

        // Assert
        estricta.Should().BeNull();
        rEstricta.Errores.Should().Contain("Demo_Err_HuellaNoCoincide");
        tolerante.Should().NotBeNull();
        rTolerante.Avisos.Should().Contain("Demo_Aviso_HuellaNoCoincide");
    }

    private static void Escribir(ZipArchive zip, string nombre, string contenido)
    {
        using StreamWriter escritor = new(zip.CreateEntry(nombre).Open(), new UTF8Encoding(false));
        escritor.Write(contenido);
    }
}

/// <summary>Reproduccion: orden, separacion de tiempo, velocidad, pausa, salto y bucle sin tocar el reloj del sistema.</summary>
public sealed class ReproductorSesionTests : CarpetaTemporalDemo
{
    private static SesionLeida SesionConEventos(params (double Tiempo, string Tipo)[] eventos)
    {
        ManifiestoSesion manifiesto = new() { InicioUtc = Inicio, DuracionSegundos = eventos.Max(e => e.Tiempo) + 1 };
        List<EventoSesion> lista = new();
        long n = 1;
        foreach ((double tiempo, string tipo) in eventos)
        {
            EventoSesion e = EventoSesion.Crear(tipo, tiempo, Inicio.AddSeconds(tiempo), new { texto = "ev" + n, frecuenciaHz = 14074000L + n });
            e.Orden = n++;
            lista.Add(e);
        }

        return new SesionLeida(manifiesto, lista, new ResultadoValidacionSesion(true, manifiesto, Array.Empty<string>(), Array.Empty<string>(), null));
    }

    [Fact]
    public void AvanzarHasta_EntregaTodosLosEventosEnOrdenSinRepetirNiSaltarse()
    {
        // Arrange
        ReproductorSesion r = new(SesionConEventos((0.5, "a"), (1.0, "b"), (1.5, "c"), (4.0, "d")), new RelojDemoManual(Inicio));
        List<long> orden = new();
        r.EventoReproducido += (_, e) => orden.Add(e.Orden);

        // Act
        int primeros = r.AvanzarHasta(1.2);
        int ninguno = r.AvanzarHasta(1.2);
        int resto = r.AvanzarHasta(100);

        // Assert
        primeros.Should().Be(2);
        ninguno.Should().Be(0);
        resto.Should().Be(2);
        orden.Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public async Task Reproducir_ConElRelojDeSesion_ElHilosoloAvanzaCuandoElRelojAvanza()
    {
        // Arrange
        RelojDemoManual baseManual = new(Inicio);
        ReproductorSesion r = new(SesionConEventos((1.0, "a"), (3.0, "b")), baseManual);
        List<long> orden = new();
        r.EventoReproducido += (_, e) => orden.Add(e.Orden);
        Task bucle = r.IniciarAsync();

        // Act
        await Task.Delay(120);
        int sinAvanzar = orden.Count;
        // El bucle espera con el reloj manual: un avance dado antes de que programe su siguiente espera se pierde, asi que se avanza
        // en pasos pequenos mientras se espera (si no, bajo carga el test se queda esperando un tick que nunca llega).
        await EsperarAsync(() =>
        {
            baseManual.Avanzar(TimeSpan.FromMilliseconds(100));
            return orden.Count == 1;
        });
        await EsperarAsync(() =>
        {
            baseManual.Avanzar(TimeSpan.FromMilliseconds(100));
            return orden.Count == 2;
        });
        await r.DetenerAsync();

        // Assert
        sinAvanzar.Should().Be(0);
        orden.Should().Equal(1, 2);
    }

    [Fact]
    public async Task Reproducir_AVelocidadX4_LosEventosSeAdelantan()
    {
        // Arrange
        RelojDemoManual baseManual = new(Inicio);
        ReproductorSesion r = new(SesionConEventos((4.0, "a")), baseManual);
        int recibidos = 0;
        r.EventoReproducido += (_, _) => recibidos++;
        r.FijarVelocidad(4);
        _ = r.IniciarAsync();

        // Act: 1,2 s de reloj base son 4,8 s de sesion a velocidad x4.
        baseManual.Avanzar(TimeSpan.FromSeconds(1.2));
        await EsperarAsync(() => recibidos == 1);
        await r.DetenerAsync();

        // Assert
        recibidos.Should().Be(1);
    }

    [Fact]
    public void Pausar_YReanudar_ElRelojDeSesionNoAvanzaEnPausa()
    {
        // Arrange
        RelojDemoManual baseManual = new(Inicio);
        ReproductorSesion r = new(SesionConEventos((1.0, "a"), (30.0, "b")), baseManual);
        _ = r.IniciarAsync();
        baseManual.Avanzar(TimeSpan.FromSeconds(2));

        // Act
        r.Pausar();
        double enPausa = r.PosicionSegundos;
        baseManual.Avanzar(TimeSpan.FromSeconds(10));
        double despues = r.PosicionSegundos;
        r.Reanudar();
        baseManual.Avanzar(TimeSpan.FromSeconds(1));

        // Assert
        r.Estado.Should().Be(EstadoReproduccion.Reproduciendo);
        despues.Should().Be(enPausa);
        r.PosicionSegundos.Should().BeApproximately(enPausa + 1, 0.01);
        r.DetenerAsync().GetAwaiter().GetResult();
    }

    [Fact]
    public void SaltarA_ReentregaElUltimoEstadoDelRadioParaMantenerLaCoherencia()
    {
        // Arrange
        ReproductorSesion r = new(SesionConEventos((1.0, "estado_rig"), (2.0, "decodificacion"), (5.0, "estado_rig"), (8.0, "decodificacion")), new RelojDemoManual(Inicio));
        List<EventoSesion> recibidos = new();
        r.EventoReproducido += (_, e) => recibidos.Add(e);

        // Act
        r.SaltarA(6.0);
        r.AvanzarHasta(6.0);
        r.AvanzarHasta(9.0);

        // Assert
        recibidos.First().Orden.Should().Be(3);
        recibidos.Select(e => e.Orden).Should().Equal(3, 4);
        r.PosicionSegundos.Should().BeApproximately(6.0, 0.01);
    }

    [Fact]
    public void SaltarAlSiguienteMarcador_ColocaLaPosicionEnElMarcador()
    {
        // Arrange
        ReproductorSesion r = new(SesionConEventos((1.0, "marcador"), (10.0, "marcador"), (20.0, "decodificacion")), new RelojDemoManual(Inicio));

        // Act
        bool primero = r.SaltarAlSiguienteMarcador();
        double posicion1 = r.PosicionSegundos;
        bool segundo = r.SaltarAlSiguienteMarcador();
        double posicion2 = r.PosicionSegundos;
        bool tercero = r.SaltarAlSiguienteMarcador();

        // Assert
        primero.Should().BeTrue();
        posicion1.Should().BeApproximately(1.0, 0.01);
        segundo.Should().BeTrue();
        posicion2.Should().BeApproximately(10.0, 0.01);
        tercero.Should().BeFalse();
        r.Marcadores.Should().HaveCount(2);
    }

    [Fact]
    public void AvanzarPeriodo_SaltaAlSiguienteMultiploDe15Segundos()
    {
        // Arrange
        ReproductorSesion r = new(SesionConEventos((1.0, "a"), (100.0, "b")), new RelojDemoManual(Inicio));
        r.SaltarA(17);

        // Act
        r.AvanzarPeriodo();

        // Assert
        r.PosicionSegundos.Should().BeApproximately(30.0, 0.01);
    }

    [Fact]
    public async Task Bucle_AlLlegarAlFinDelTramoVuelveAlInicio()
    {
        // Arrange
        RelojDemoManual baseManual = new(Inicio);
        ReproductorSesion r = new(SesionConEventos((1.0, "a"), (2.0, "b"), (50.0, "c")), baseManual);
        r.FijarBucle(0.5, 3.0);
        r.SaltarA(0.5);
        r.Reloj.Reanudar();
        _ = r.IniciarAsync();

        // Act
        baseManual.Avanzar(TimeSpan.FromSeconds(3.2));
        await EsperarAsync(() => r.PosicionSegundos < 2.5);
        await r.DetenerAsync();

        // Assert
        r.PosicionSegundos.Should().BeLessThan(3.0);
    }

    [Fact]
    public async Task Reproducir_NoModificaElRelojDelSistema()
    {
        // Arrange
        DateTimeOffset antes = DateTimeOffset.UtcNow;
        ReproductorSesion r = new(SesionConEventos((0.1, "a")), TimeProvider.System);
        r.FijarVelocidad(16);

        // Act
        Task bucle = r.IniciarAsync();
        await Task.WhenAny(bucle, Task.Delay(3000));
        await r.DetenerAsync();

        // Assert
        (DateTimeOffset.UtcNow - antes).Should().BeLessThan(TimeSpan.FromSeconds(10));
        r.Reloj.GetUtcNow().Year.Should().BeLessThanOrEqualTo(2026);
    }

    [Fact]
    public async Task Reproducir_EnTiempoReal_LaSeparacionEntreEventosSeConserva()
    {
        // Arrange: tolerancia holgada de 300 ms para no depender de la carga de la maquina de pruebas (el objetivo de 50 ms se mide en el equipo de referencia, ver DEUDA.md).
        ReproductorSesion r = new(SesionConEventos((0.2, "a"), (0.6, "b"), (1.0, "c")), TimeProvider.System);
        List<double> llegadas = new();
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();
        r.EventoReproducido += (_, _) => llegadas.Add(reloj.Elapsed.TotalSeconds);

        // Act
        Task bucle = r.IniciarAsync();
        await EsperarAsync(() => llegadas.Count == 3, 5000);
        await r.DetenerAsync();

        // Assert
        (llegadas[1] - llegadas[0]).Should().BeApproximately(0.4, 0.3);
        (llegadas[2] - llegadas[1]).Should().BeApproximately(0.4, 0.3);
    }

    private static async Task EsperarAsync(Func<bool> condicion, int milisegundos = 3000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (!condicion() && DateTime.UtcNow < limite)
        {
            await Task.Delay(5);
        }

        condicion().Should().BeTrue("la condicion debia cumplirse antes de {0} ms", milisegundos);
    }
}

/// <summary>Exportacion: archivo unico, ADIF, estilo WSJT-X con ida y vuelta y anonimizacion sin rastro.</summary>
public sealed class ExportadorSesionTests : CarpetaTemporalDemo
{
    [Fact]
    public async Task ExportarArchivoUnico_OtraInstalacionLoPuedeAbrirConLosMismosEventos()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        string destino = Path.Combine(Carpeta, "export.rasesion");

        // Act
        using (contenido)
        {
            await ExportadorSesion.ExportarArchivoUnicoAsync(sesion, contenido, destino, new OpcionesExportacion(false));
        }

        SesionLeida reabierta = Abrir(destino, out ContenidoZipSesion contenido2);
        using (contenido2)
        {
            // Assert
            reabierta.Eventos.Select(e => e.Tipo).Should().Equal(sesion.Eventos.Select(e => e.Tipo));
            reabierta.Manifiesto.Indicativo.Should().Be("EA4TST");
        }
    }

    [Fact]
    public async Task ExportarAnonimizada_NoHayNingunaAparicionDelIndicativoNiDeLaCuadriculaEnNingunaParteDeTexto()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync("EA4TST", "IN80");
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        string destino = Path.Combine(Carpeta, "anonima.rasesion");

        // Act
        using (contenido)
        {
            await ExportadorSesion.ExportarArchivoUnicoAsync(sesion, contenido, destino, new OpcionesExportacion(true, "EA4TST", "IN80", false));
        }

        // Assert
        ExportadorSesion.ContieneDatosPropios(destino, "EA4TST", "IN80", incluirAudio: false).Should().BeFalse();
        using ZipArchive zip = ZipFile.OpenRead(destino);
        zip.Entries.Select(e => e.FullName).Should().NotContain(n => n.StartsWith("audio/", StringComparison.Ordinal));
        zip.Entries.Select(e => e.FullName).Should().NotContain(n => n.Contains("EA4TST", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ExportarAnonimizada_ConAudioExplicito_ElTextoSigueLimpioYElAudioVa()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        string destino = Path.Combine(Carpeta, "anonima-audio.rasesion");

        // Act
        using (contenido)
        {
            await ExportadorSesion.ExportarArchivoUnicoAsync(sesion, contenido, destino, new OpcionesExportacion(true, "EA4TST", "IN80", true));
        }

        // Assert
        using ZipArchive zip = ZipFile.OpenRead(destino);
        zip.Entries.Should().Contain(e => e.FullName.StartsWith("audio/", StringComparison.Ordinal));
        ExportadorSesion.ContieneDatosPropios(destino, "EA4TST", "IN80", incluirAudio: false).Should().BeFalse();
    }

    [Fact]
    public async Task ExportarAnonimizada_SinIndicativo_Lanza()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);

        // Act
        using (contenido)
        {
            Func<Task> exportar = () => ExportadorSesion.ExportarArchivoUnicoAsync(sesion, contenido, Path.Combine(Carpeta, "x.rasesion"), new OpcionesExportacion(true));

            // Assert
            await exportar.Should().ThrowAsync<ArgumentException>();
        }
    }

    [Fact]
    public async Task ExportarAdif_ContieneLosContactosYAnonimizadoNoLlevaElIndicativoPropio()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        using (contenido)
        {
            // Act
            string normal = ExportadorSesion.ExportarAdif(sesion, new OpcionesExportacion(false));
            string anonimo = ExportadorSesion.ExportarAdif(sesion, new OpcionesExportacion(true, "EA4TST", "IN80"));

            // Assert
            normal.Should().Contain("<CALL:5>K1ABC").And.Contain("STATION_CALLSIGN").And.Contain("EA4TST");
            normal.Should().Contain("<EOR>");
            anonimo.Should().NotContain("EA4TST");
            anonimo.Should().Contain("K1ABC");
        }
    }

    [Fact]
    public async Task ExportarEstiloWsjtx_IdaYVueltaConElParserDeHistorialReproduceLasMismasLineas()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        string carpeta = Path.Combine(Carpeta, "wsjtx");

        // Act
        IReadOnlyList<string> escritos;
        using (contenido)
        {
            escritos = ExportadorSesion.ExportarEstiloWsjtx(sesion, contenido, carpeta, new OpcionesExportacion(false));
        }

        ResultadoParseoHistorial parseo = ParserHistorialWsjtx.Parsear(File.ReadAllLines(Path.Combine(carpeta, ExportadorSesion.NombreHistorial)));

        // Assert
        parseo.Descartadas.Should().Be(0);
        parseo.Validas.Should().HaveCount(2);
        parseo.Validas[0].Texto.Should().Be("CQ EA4TST IN80");
        parseo.Validas[0].Snr.Should().Be(-10);
        parseo.Validas[0].FrecuenciaAudioHz.Should().Be(1500);
        parseo.Validas[0].FrecuenciaDialMHz.Should().BeApproximately(14.074, 0.0001);
        parseo.Validas[1].IdPeriodo.Should().Be("261120_120015");
        escritos.Should().Contain(r => r.EndsWith("261120_120015.wav", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExportarEstiloWsjtx_ElWavEsDe12000HzMono16BitsYDe15Segundos()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        string carpeta = Path.Combine(Carpeta, "wsjtx-wav");

        // Act
        using (contenido)
        {
            ExportadorSesion.ExportarEstiloWsjtx(sesion, contenido, carpeta, new OpcionesExportacion(false));
        }

        AudioWav wav = FormatoWav.Leer(Path.Combine(carpeta, "audio", "261120_120015.wav"));

        // Assert
        wav.TasaHz.Should().Be(12000);
        wav.Muestras.Length.Should().Be(15 * 12000);
    }

    [Fact]
    public async Task ExportarEstiloWsjtx_AnonimizadoSinAudio_NoEscribeWavYElHistorialVaLimpio()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        string carpeta = Path.Combine(Carpeta, "wsjtx-anon");

        // Act
        using (contenido)
        {
            ExportadorSesion.ExportarEstiloWsjtx(sesion, contenido, carpeta, new OpcionesExportacion(true, "EA4TST", "IN80", false));
        }

        // Assert
        Directory.Exists(Path.Combine(carpeta, "audio")).Should().BeFalse();
        File.ReadAllText(Path.Combine(carpeta, ExportadorSesion.NombreHistorial)).Should().NotContainEquivalentOf("EA4TST").And.NotContainEquivalentOf("IN80");
    }

    [Fact]
    public async Task ContieneDatosPropios_DetectaUnaSesionSinAnonimizar()
    {
        // Arrange
        string ruta = await GrabarSesionDeEjemploAsync();

        // Assert
        ExportadorSesion.ContieneDatosPropios(ruta, "EA4TST", "IN80", false).Should().BeTrue();
    }
}
