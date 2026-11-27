using FluentAssertions;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Regresiones de la revision de codigo 2026-11-26 (M-7): fugas de flujo y limite de 2 GB en los grabadores IQ.</summary>
public sealed class GrabadoresIqRobustezTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-sdr-rob-" + Guid.NewGuid().ToString("N"));

    public GrabadoresIqRobustezTests()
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

    private static MetadatosGrabacionIq Meta() => new(7_100_000, 240_000, new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero), "prueba", "sintetica");

    private static BloqueIq Bloque(int muestras) => new(new float[muestras * 2], 7_100_000, 240_000, 0, DateTimeOffset.UnixEpoch);

    /// <summary>Grabador cuyo AlAbrir siempre falla (simula un error al escribir cabecera o metadatos).</summary>
    private sealed class GrabadorQueFallaAlAbrir : GrabadorIqBase
    {
        protected override int BytesPorMuestra => 8;

        protected override string RutaDeDatos(string rutaBase) => rutaBase + ".dat";

        protected override void AlAbrir() => throw new IOException("Fallo simulado al abrir.");

        protected override void EscribirBloque(BloqueIq bloque)
        {
        }

        protected override void AlCerrar()
        {
        }
    }

    [Fact]
    public void Iniciar_SiAlAbrirLanza_NoDejaElFlujoAbiertoNiElGrabadorOcupado()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "fallo");
        GrabadorQueFallaAlAbrir grabador = new();

        // Act
        Action iniciar = () => grabador.Iniciar(ruta, Meta());

        // Assert
        iniciar.Should().Throw<IOException>();
        grabador.Grabando.Should().BeFalse();
        Action borrar = () => File.Delete(ruta + ".dat");
        borrar.Should().NotThrow("el archivo no debe quedar bloqueado");
    }

    [Fact]
    public void Iniciar_TrasUnFalloAlAbrir_NoDiceYaHayUnaGrabacionEnCurso()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "fallo2");
        GrabadorQueFallaAlAbrir grabador = new();
        Action primero = () => grabador.Iniciar(ruta, Meta());
        primero.Should().Throw<IOException>();

        // Act
        Action segundo = () => grabador.Iniciar(ruta, Meta());

        // Assert
        segundo.Should().Throw<IOException>("vuelve a intentar abrir en vez de quedar bloqueado en InvalidOperationException");
    }

    [Fact]
    public void Wav_AlLlegarAlLimiteDeTamano_SeCierraConMotivoYCabeceraValida()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "limite");
        GrabadorIqWav grabador = new(false, _ => long.MaxValue, 0, limiteBytes: 4096);
        grabador.Iniciar(ruta, Meta());

        // Act
        for (int i = 0; i < 20; i++)
        {
            grabador.Escribir(Bloque(256));
        }

        ResultadoGrabacionIq resultado = grabador.Detener();

        // Assert
        grabador.Grabando.Should().BeFalse();
        resultado.MotivoParada.Should().Contain("2 GB");
        new FileInfo(ruta + ".wav").Length.Should().BeLessThanOrEqualTo(4096);
    }

    [Fact]
    public void AudioDemodulado_UnSegundoIniciarSinDetener_CierraElAnteriorConCabeceraCompleta()
    {
        // Arrange
        string primera = Path.Combine(_carpeta, "a.wav");
        string segunda = Path.Combine(_carpeta, "b.wav");
        GrabadorAudioDemodulado grabador = new();
        grabador.Iniciar(primera, 8000);
        grabador.Escribir(new float[100]);

        // Act
        grabador.Iniciar(segunda, 8000);

        // Assert
        using FileStream lectura = new(primera, FileMode.Open, FileAccess.Read, FileShare.None);
        byte[] cabecera = new byte[44];
        lectura.ReadExactly(cabecera);
        BitConverter.ToInt32(cabecera, 40).Should().Be(200);
        grabador.Detener();
    }
}
