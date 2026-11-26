using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Grabacion, reproduccion, historial circular y cuota de disco de la senal IQ.</summary>
public sealed class GrabacionIqTests : IDisposable
{
    private const double Fc = 7_100_000.0;
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-sdr-" + Guid.NewGuid().ToString("N"));

    public GrabacionIqTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    private static MetadatosGrabacionIq Meta(double tasa = 240_000) => new(Fc, tasa, new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero), "prueba", "sintetica");

    private static FuenteIqSintetica Sintetica()
    {
        FuenteIqSintetica f = new(240_000, Fc) { SigmaRuido = 0.01 };
        f.Anadir(new AmSintetico(Fc + 10_000, 0.5, 1000, 0.5));
        f.Anadir(new BandaLateralSintetica(Fc - 30_000, 0.3, 1500, true));
        return f;
    }

    [Fact]
    public void SigMf_GrabaYMetadatos_ContienenFrecuenciaTasaFormatoYHora()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "grab");
        GrabadorIqSigMf grabador = new();
        FuenteIqSintetica fuente = Sintetica();
        grabador.Iniciar(ruta, Meta());
        fuente.BloqueRecibido += grabador.Escribir;

        // Act
        fuente.EmitirBloques(4);
        ResultadoGrabacionIq resultado = grabador.Detener();

        // Assert
        resultado.Muestras.Should().Be(4 * 8192);
        new FileInfo(ruta + ".sigmf-data").Length.Should().Be(4L * 8192 * 8);
        string meta = File.ReadAllText(ruta + ".sigmf-meta");
        meta.Should().Contain("cf32_le").And.Contain("\"core:sample_rate\": 240000").And.Contain("7100000").And.Contain("2026-11-25T12:00:00.000Z");
    }

    [Fact]
    public void Reproduccion_DeUnaGrabacionSigMf_DaElMismoEspectroYElMismoAudioQueEnDirecto()
    {
        // Arrange: en directo se graba y se procesa a la vez.
        string ruta = Path.Combine(_carpeta, "equiv");
        FuenteIqSintetica fuente = Sintetica();
        GrabadorIqSigMf grabador = new();
        grabador.Iniciar(ruta, Meta());
        fuente.BloqueRecibido += grabador.Escribir;
        (List<float> audioDirecto, List<double[]> espectroDirecto) = Procesar(fuente, () => fuente.EmitirBloques(30));
        grabador.Detener();

        // Act: se reproduce el archivo con los mismos bloques y el mismo motor.
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual);
        archivo.Abrir(ruta + ".sigmf-meta");
        (List<float> audioReproduccion, List<double[]> espectroReproduccion) = Procesar(archivo, () =>
        {
            while (archivo.EmitirSiguienteBloque())
            {
            }
        });

        // Assert
        audioReproduccion.Count.Should().Be(audioDirecto.Count);
        audioReproduccion.Should().Equal(audioDirecto);
        espectroReproduccion.Count.Should().Be(espectroDirecto.Count);
        for (int i = 0; i < espectroDirecto.Count; i++)
        {
            espectroReproduccion[i].Should().Equal(espectroDirecto[i]);
        }

        archivo.ArchivoIncompleto.Should().BeFalse();
    }

    private static (List<float> Audio, List<double[]> Espectro) Procesar(IFuenteIq fuente, Action emitir)
    {
        MotorReceptores motor = new(new OpcionesMotorReceptores(LineasPorSegundo: 40, ProcesarEnHilo: false, UmbralCargaReducirEspectro: double.MaxValue));
        motor.AsignarFuente(fuente);
        motor.CrearCanal(new ConfiguracionCanalReceptor(0, "a", Fc + 10_000, ModoDemodulacion.Am, AgcActivo: false));
        List<float> audio = new();
        List<double[]> espectro = new();
        motor.AudioProducido += a => audio.AddRange(a.Muestras.ToArray());
        motor.EspectroGenerado += (_, e) => espectro.Add(e.MagnitudesDb);
        emitir();
        return (audio, espectro);
    }

    [Fact]
    public void Wav_GrabaConAuxiYSeReproduceConLaMismaFrecuencia()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "wav");
        GrabadorIqWav grabador = new(esFlotante: true);
        FuenteIqSintetica fuente = Sintetica();
        grabador.Iniciar(ruta, Meta());
        fuente.BloqueRecibido += grabador.Escribir;
        fuente.EmitirBloques(3);
        grabador.Detener();

        // Act
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual);
        archivo.Abrir(ruta + ".wav");
        List<float> leidos = new();
        archivo.BloqueRecibido += b => leidos.AddRange(b.Datos.ToArray());
        while (archivo.EmitirSiguienteBloque())
        {
        }

        // Assert
        archivo.TasaHz.Should().Be(240_000);
        archivo.FrecuenciaCentralHz.Should().Be(Fc);
        leidos.Count.Should().Be(3 * 8192 * 2);
        archivo.ArchivoIncompleto.Should().BeFalse();
    }

    [Fact]
    public void Wav_Pcm16_PierdeSoloLaCuantizacion()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "w16");
        GrabadorIqWav grabador = new(esFlotante: false);
        float[] datos = new float[2 * 1000];
        for (int i = 0; i < datos.Length; i++)
        {
            datos[i] = (float)Math.Sin(i * 0.01) * 0.8f;
        }

        grabador.Iniciar(ruta, Meta());
        grabador.Escribir(new BloqueIq(datos, Fc, 240_000, 0, DateTimeOffset.UtcNow));
        grabador.Detener();

        // Act
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual, 1000);
        archivo.Abrir(ruta + ".wav");
        List<float> leidos = new();
        archivo.BloqueRecibido += b => leidos.AddRange(b.Datos.ToArray());
        archivo.EmitirSiguienteBloque();

        // Assert
        leidos.Count.Should().Be(datos.Length);
        for (int i = 0; i < datos.Length; i += 37)
        {
            leidos[i].Should().BeApproximately(datos[i], 1f / 16384f);
        }
    }

    [Fact]
    public void Archivo_Incompleto_SeReproduceHastaDondeEsValidoYSeIndica()
    {
        // Arrange: se graba y se corta el archivo de datos a mitad de una muestra.
        string ruta = Path.Combine(_carpeta, "corto");
        GrabadorIqSigMf grabador = new();
        grabador.Iniciar(ruta, Meta());
        grabador.Escribir(new BloqueIq(new float[2 * 4000], Fc, 240_000, 0, DateTimeOffset.UtcNow));
        grabador.Detener();
        using (FileStream f = new(ruta + ".sigmf-data", FileMode.Open, FileAccess.Write))
        {
            f.SetLength((3000L * 8) + 3);
        }

        // Act
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual, 1000);
        archivo.Abrir(ruta + ".sigmf-meta");
        int muestras = 0;
        archivo.BloqueRecibido += b => muestras += b.Muestras;
        while (archivo.EmitirSiguienteBloque())
        {
        }

        // Assert
        archivo.ArchivoIncompleto.Should().BeTrue();
        muestras.Should().Be(3000);
    }

    [Fact]
    public void Wav_ConCabeceraSinCompletar_SeReproduceHastaElFinalReal()
    {
        // Arrange: simula un cierre abrupto: la cabecera dice 0 bytes de datos.
        string ruta = Path.Combine(_carpeta, "abrupto");
        GrabadorIqWav grabador = new(esFlotante: true);
        grabador.Iniciar(ruta, Meta());
        grabador.Escribir(new BloqueIq(new float[2 * 2000], Fc, 240_000, 0, DateTimeOffset.UtcNow));
        grabador.Detener();
        using (FileStream f = new(ruta + ".wav", FileMode.Open, FileAccess.ReadWrite))
        {
            f.Position = 212;
            f.Write(new byte[4]);
        }

        // Act
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual, 500);
        archivo.Abrir(ruta + ".wav");
        int muestras = 0;
        archivo.BloqueRecibido += b => muestras += b.Muestras;
        while (archivo.EmitirSiguienteBloque())
        {
        }

        // Assert
        archivo.ArchivoIncompleto.Should().BeTrue();
        muestras.Should().Be(2000);
    }

    [Fact]
    public void Archivo_ConPausaYSalto_ControlaLaPosicion()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "salto");
        GrabadorIqSigMf grabador = new();
        grabador.Iniciar(ruta, Meta());
        grabador.Escribir(new BloqueIq(new float[2 * 240_000], Fc, 240_000, 0, DateTimeOffset.UtcNow));
        grabador.Detener();
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual, 1000);
        archivo.Abrir(ruta + ".sigmf-meta");

        // Act
        archivo.Saltar(TimeSpan.FromSeconds(0.5));
        archivo.EmitirSiguienteBloque();
        TimeSpan tras = archivo.Posicion;
        archivo.Saltar(TimeSpan.FromSeconds(0.1));
        archivo.Pausar();
        EstadoFuenteIq estadoPausa = archivo.Estado;
        archivo.Reanudar();

        // Assert
        archivo.Duracion.Should().Be(TimeSpan.FromSeconds(1));
        tras.TotalSeconds.Should().BeApproximately(0.5 + (1000.0 / 240_000), 1e-6);
        archivo.Posicion.TotalSeconds.Should().BeApproximately(0.1, 1e-6);
        estadoPausa.Should().Be(EstadoFuenteIq.Pausada);
        archivo.Estado.Should().Be(EstadoFuenteIq.Activa);
    }

    [Fact]
    public void Archivo_ConMetadatosInvalidos_ExplicaElMotivo()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "malo");
        File.WriteAllText(ruta + ".sigmf-meta", "{\"global\":{\"core:datatype\":\"cf64_le\",\"core:sample_rate\":1000},\"captures\":[]}", Encoding.UTF8);
        File.WriteAllBytes(ruta + ".sigmf-data", new byte[16]);
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual);

        // Act
        Action accion = () => archivo.Abrir(ruta + ".sigmf-meta");

        // Assert
        accion.Should().Throw<InvalidDataException>().WithMessage("*cf64_le*");
    }

    [Fact]
    public void Grabador_ConDiscoSinEspacio_SeDetieneSoloYDejaElArchivoIntegro()
    {
        // Arrange: el disco simulado pierde espacio a medida que se escribe y baja del minimo de 1 GB.
        long libre = 2L * 1024 * 1024 * 1024;
        string ruta = Path.Combine(_carpeta, "lleno");
        GrabadorIqSigMf grabador = new(_ => libre, 1L * 1024 * 1024 * 1024);
        grabador.Iniciar(ruta, Meta());
        float[] bloque = new float[2 * 262_144];
        int escritos = 0;

        // Act
        for (int i = 0; i < 20 && grabador.Grabando; i++)
        {
            libre -= 400L * 1024 * 1024;
            grabador.Escribir(new BloqueIq(bloque, Fc, 240_000, i, DateTimeOffset.UtcNow));
            escritos++;
        }

        ResultadoGrabacionIq resultado = grabador.Detener();

        // Assert
        grabador.Grabando.Should().BeFalse();
        escritos.Should().BeLessThan(20);
        resultado.MotivoParada.Should().Contain("Disco casi lleno");
        new FileInfo(ruta + ".sigmf-data").Length.Should().Be(resultado.Muestras * 8);
        File.ReadAllText(ruta + ".sigmf-meta").Should().Contain("cf32_le");
    }

    [Fact]
    public void Grabador_AlIniciarConElDiscoPorDebajoDelMinimo_Rechaza()
    {
        // Arrange
        GrabadorIqSigMf grabador = new(_ => 500L * 1024 * 1024);

        // Act
        Action accion = () => grabador.Iniciar(Path.Combine(_carpeta, "x"), Meta());

        // Assert
        accion.Should().Throw<IOException>().WithMessage("*Disco casi lleno*");
    }

    [Fact]
    public void Estimador_CalculaEspacioPorHoraYAvisaSiNoAlcanza()
    {
        // Arrange / Act
        EstimacionEspacioGrabacion alcanza = EstimadorEspacioGrabacion.Estimar(2_400_000, 8, 100L * 1024 * 1024 * 1024);
        EstimacionEspacioGrabacion noAlcanza = EstimadorEspacioGrabacion.Estimar(2_400_000, 8, 50L * 1024 * 1024 * 1024);

        // Assert
        alcanza.BytesPorHora.Should().Be(2_400_000L * 8 * 3600);
        alcanza.AlcanzaUnaHora.Should().BeTrue();
        noAlcanza.AlcanzaUnaHora.Should().BeFalse();
        noAlcanza.HorasDisponibles.Should().BeApproximately(50.0 * 1024 * 1024 * 1024 / (2_400_000.0 * 8 * 3600), 1e-6);
    }

    [Fact]
    public void Circular_GuardaLosUltimosSegundosConSuFrecuenciaYHora()
    {
        // Arrange: historial de 1 s a 240 kS/s; se alimentan 3 s y se guarda el ultimo medio segundo.
        GrabadorCircular circular = new(1.0, 240_000);
        FuenteIqSintetica fuente = Sintetica();
        fuente.BloqueRecibido += circular.Alimentar;
        fuente.EmitirBloques((int)Math.Ceiling(3.0 * 240_000 / 8192));
        string ruta = Path.Combine(_carpeta, "ultimo");

        // Act
        ResultadoGrabacionIq resultado = circular.Guardar(ruta, 0.5, "spot DX");

        // Assert
        circular.SegundosDisponibles.Should().BeApproximately(1.0, 0.001);
        resultado.Muestras.Should().Be(120_000);
        string meta = File.ReadAllText(ruta + ".sigmf-meta");
        meta.Should().Contain("spot DX").And.Contain("7100000");
        FuenteIqArchivo archivo = new(RitmoReproduccionIq.Manual);
        archivo.Abrir(ruta + ".sigmf-meta");
        archivo.Duracion.TotalSeconds.Should().BeApproximately(0.5, 1e-6);
    }

    [Fact]
    public void Circular_ConMuchaTasa_LimitaLaDuracionPorElTopeDeMemoria()
    {
        // Arrange / Act
        GrabadorCircular circular = new(60.0, 2_400_000, maximoBytes: 64L * 1024 * 1024);

        // Assert: 64 MB a 4 bytes por muestra son 16,7 M muestras = 7 s a 2,4 MS/s.
        circular.LimitadoPorMemoria.Should().BeTrue();
        circular.SegundosSolicitados.Should().Be(60.0);
    }

    [Fact]
    public void AudioDemodulado_GrabaWavMonoConCabeceraCorrecta()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "audio.wav");
        GrabadorAudioDemodulado grabador = new();
        float[] audio = new float[4800];
        for (int i = 0; i < audio.Length; i++)
        {
            audio[i] = (float)Math.Sin(2 * Math.PI * 1000 * i / 48_000.0) * 0.5f;
        }

        // Act
        grabador.Iniciar(ruta, 48_000);
        grabador.Escribir(audio);
        long muestras = grabador.Detener();

        // Assert
        muestras.Should().Be(4800);
        byte[] bytes = File.ReadAllBytes(ruta);
        Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("RIFF");
        BitConverter.ToInt32(bytes, 24).Should().Be(48_000);
        BitConverter.ToInt32(bytes, 40).Should().Be(9600);
        bytes.Length.Should().Be(44 + 9600);
    }

    [Fact]
    public void ConversorMuestras_Cu8Cs8Cs16Cf32_ConvierteALaEscalaCorrecta()
    {
        // Arrange
        float[] destino = new float[4];

        // Act / Assert
        ConversorMuestrasIq.Convertir(new byte[] { 0, 255, 128, 127 }, FormatoMuestraIq.Cu8, destino);
        destino[0].Should().BeApproximately(-1f, 1e-6f);
        destino[1].Should().BeApproximately(1f, 1e-6f);
        ConversorMuestrasIq.Convertir(new byte[] { 0x80, 0x7F }, FormatoMuestraIq.Cs8, destino);
        destino[0].Should().BeApproximately(-1f, 1e-6f);
        ConversorMuestrasIq.Convertir(new byte[] { 0x00, 0x80, 0xFF, 0x7F }, FormatoMuestraIq.Cs16, destino);
        destino[0].Should().BeApproximately(-1f, 1e-6f);
        destino[1].Should().BeApproximately(32767f / 32768f, 1e-6f);
        ConversorMuestrasIq.Convertir(BitConverter.GetBytes(0.25f), FormatoMuestraIq.Cf32, destino);
        destino[0].Should().Be(0.25f);
    }
}
