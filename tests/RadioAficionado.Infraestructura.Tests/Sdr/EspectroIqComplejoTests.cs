using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Nativo.Dsp;
using RadioAficionado.Nativo.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>
/// El espectro del SDR se calcula con una FFT sobre la senal IQ compleja (de -fs/2 a +fs/2), no sobre la magnitud.
/// Con la magnitud una senal a +f y otra a -f daban el mismo espectro plegado y aparecian imagenes falsas.
/// </summary>
public sealed class EspectroIqComplejoTests
{
    private const int Tamano = 256;
    private const double TasaHz = 256_000.0;

    private static (double[] I, double[] Q) Tono(double frecuenciaHz, int muestras = Tamano)
    {
        double[] i = new double[muestras];
        double[] q = new double[muestras];
        for (int n = 0; n < muestras; n++)
        {
            double fase = 2.0 * Math.PI * frecuenciaHz * n / TasaHz;
            i[n] = Math.Cos(fase);
            q[n] = Math.Sin(fase);
        }

        return (i, q);
    }

    private static int BinMaximo(double[] db)
    {
        int mejor = 0;
        for (int k = 1; k < db.Length; k++)
        {
            if (db[k] > db[mejor])
            {
                mejor = k;
            }
        }

        return mejor;
    }

    [Fact]
    public void Procesar_TonoEnFrecuenciaPositiva_PicoEnLaMitadSuperiorDelEspectro()
    {
        // Arrange
        using ProcesadorEspectroIq procesador = new(TasaHz, Tamano);
        (double[] i, double[] q) = Tono(+32_000.0);

        // Act
        LineaEspectro linea = procesador.Procesar(i, q);

        // Assert
        int bin = BinMaximo(linea.MagnitudesDb);
        double frecuenciaPico = linea.FrecuenciaMinHz + bin * linea.ResolucionHz;
        frecuenciaPico.Should().BeApproximately(32_000.0, linea.ResolucionHz);
    }

    [Fact]
    public void Procesar_TonoEnFrecuenciaNegativa_PicoEnLaMitadInferiorDelEspectro()
    {
        // Arrange
        using ProcesadorEspectroIq procesador = new(TasaHz, Tamano);
        (double[] i, double[] q) = Tono(-32_000.0);

        // Act
        LineaEspectro linea = procesador.Procesar(i, q);

        // Assert
        int bin = BinMaximo(linea.MagnitudesDb);
        double frecuenciaPico = linea.FrecuenciaMinHz + bin * linea.ResolucionHz;
        frecuenciaPico.Should().BeApproximately(-32_000.0, linea.ResolucionHz);
    }

    [Fact]
    public void Procesar_TonoPositivo_NoDejaImagenEnLaFrecuenciaNegativa()
    {
        // Arrange
        using ProcesadorEspectroIq procesador = new(TasaHz, Tamano);
        (double[] i, double[] q) = Tono(+32_000.0);

        // Act
        LineaEspectro linea = procesador.Procesar(i, q);

        // Assert: la imagen espejo (-32 kHz) debe estar muy por debajo del pico
        int binPico = BinMaximo(linea.MagnitudesDb);
        int binImagen = (int)Math.Round((-32_000.0 - linea.FrecuenciaMinHz) / linea.ResolucionHz);
        (linea.MagnitudesDb[binPico] - linea.MagnitudesDb[binImagen]).Should().BeGreaterThan(40.0);
    }

    [Fact]
    public void Procesar_CubreDeMenosAMasMediaTasaDeMuestreo()
    {
        // Arrange
        using ProcesadorEspectroIq procesador = new(TasaHz, Tamano);
        (double[] i, double[] q) = Tono(10_000.0);

        // Act
        LineaEspectro linea = procesador.Procesar(i, q);

        // Assert
        linea.MagnitudesDb.Should().HaveCount(Tamano);
        linea.FrecuenciaMinHz.Should().Be(-TasaHz / 2.0);
        linea.FrecuenciaMaxHz.Should().BeApproximately(TasaHz / 2.0, linea.ResolucionHz);
    }

    [Fact]
    public void Procesar_TamanoDeMuestrasIncorrecto_LanzaExcepcion()
    {
        // Arrange
        using ProcesadorEspectroIq procesador = new(TasaHz, Tamano);
        (double[] i, double[] q) = Tono(10_000.0, 100);

        // Act
        Action accion = () => procesador.Procesar(i, q);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task ServicioWaterfall_ConTonoPositivo_EmiteLineaConPicoEnLaFrecuenciaAbsolutaCorrecta()
    {
        // Arrange
        Mock<IReceptorSdr> receptor = new();
        receptor.Setup(r => r.TasaDeMuestreoHz).Returns(TasaHz);
        ServicioWaterfallSdr servicio = new(new ConvertidorIqAAudio(), NullLogger<ServicioWaterfallSdr>.Instance);
        LineaEspectroEventArgs? recibida = null;
        servicio.LineaEspectroGenerada += (_, e) => recibida ??= e;
        await servicio.IniciarConSdrAsync(receptor.Object, Tamano);
        (double[] i, double[] q) = Tono(+32_000.0);

        // Act
        receptor.Raise(r => r.MuestrasRecibidas += null, receptor.Object,
            new MuestrasSdrEventArgs { MuestrasI = i, MuestrasQ = q, FrecuenciaCentralHz = 14_100_000.0 });

        // Assert
        recibida.Should().NotBeNull();
        double frecuenciaPico = recibida!.FrecuenciaMinHz + BinMaximo(recibida.MagnitudesDb) * recibida.ResolucionHz;
        frecuenciaPico.Should().BeApproximately(14_132_000.0, recibida.ResolucionHz);
        await servicio.DisposeAsync();
    }
}
