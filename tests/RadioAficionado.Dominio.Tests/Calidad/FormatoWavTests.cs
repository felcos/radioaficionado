using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Calidad;

namespace RadioAficionado.Dominio.Tests.Calidad;

/// <summary>Lectura y escritura de WAV PCM de 16 bits mono, y deteccion de audio truncado.</summary>
public sealed class FormatoWavTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-wav-" + Guid.NewGuid().ToString("N"));

    public FormatoWavTests() => Directory.CreateDirectory(_carpeta);

    public void Dispose() => Directory.Delete(_carpeta, true);

    [Fact]
    public void EscribirYLeer_IdaYVuelta_ConservaMuestrasYTasa()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "a.wav");
        short[] muestras = { 0, 1, -1, 32767, -32768, 1234 };

        // Act
        FormatoWav.Escribir(ruta, muestras, 12000);
        AudioWav leido = FormatoWav.Leer(ruta);

        // Assert
        leido.TasaHz.Should().Be(12000);
        leido.Muestras.Should().Equal(muestras);
    }

    [Fact]
    public void Interpretar_Estereo_LanzaInvalidDataException()
    {
        // Arrange
        byte[] cabecera = new byte[48];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(cabecera, 0);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(cabecera, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(cabecera, 12);
        BitConverter.GetBytes(16).CopyTo(cabecera, 16);
        BitConverter.GetBytes((short)1).CopyTo(cabecera, 20);
        BitConverter.GetBytes((short)2).CopyTo(cabecera, 22);
        BitConverter.GetBytes(12000).CopyTo(cabecera, 24);
        BitConverter.GetBytes((short)16).CopyTo(cabecera, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(cabecera, 36);
        BitConverter.GetBytes(4).CopyTo(cabecera, 40);

        // Act
        Action accion = () => FormatoWav.Interpretar(cabecera);

        // Assert
        accion.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Interpretar_NoEsRiff_LanzaInvalidDataException()
    {
        // Act
        Action accion = () => FormatoWav.Interpretar(new byte[100]);

        // Assert
        accion.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Interpretar_DataMasLargoQueElFichero_LeeLoDisponible()
    {
        // Arrange: un fichero cortado (cabecera dice mas datos de los que hay).
        string ruta = Path.Combine(_carpeta, "b.wav");
        FormatoWav.Escribir(ruta, new short[100], 12000);
        byte[] bytes = File.ReadAllBytes(ruta);
        byte[] cortado = bytes[..(bytes.Length - 50)];

        // Act
        AudioWav audio = FormatoWav.Interpretar(cortado);

        // Assert
        audio.Muestras.Length.Should().Be(75);
    }

    [Fact]
    public void SegundosConSenal_AudioSoloEnElPrimerSegundo_CuentaUno()
    {
        // Arrange
        short[] muestras = new short[12000 * 15];
        for (int i = 0; i < 12000; i++)
        {
            muestras[i] = 100;
        }

        // Act
        int segundos = new AudioWav(muestras, 12000).SegundosConSenal();

        // Assert
        segundos.Should().Be(1);
    }

    [Fact]
    public void SegundosConSenal_AudioCompleto_CuentaTodos()
    {
        // Arrange
        short[] muestras = Enumerable.Repeat((short)5, 12000 * 15).ToArray();

        // Act & Assert
        new AudioWav(muestras, 12000).SegundosConSenal().Should().Be(15);
    }

    [Fact]
    public void Leer_RutaVacia_Lanza()
    {
        // Act
        Action accion = () => FormatoWav.Leer(" ");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }
}
