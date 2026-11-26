using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Nativo.Sdr;
using Xunit.Abstractions;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>
/// Demodulacion, varios receptores, espectro y limites del motor con IQ sintetico de potencia y frecuencia conocidas. Los umbrales son los
/// criterios de exito del PRP (SINAD de 30 dB o mas, CW con error menor de 1 Hz, imagen espejo por debajo de -40 dB).
/// </summary>
public sealed class MotorReceptoresTests(ITestOutputHelper salida)
{
    private const double Fc = 7_100_000.0;

    private static MotorReceptores NuevoMotor(int maximo = 8, bool hilo = false)
        => new(new OpcionesMotorReceptores(MaximoCanales: maximo, ProcesarEnHilo: hilo));

    private static ConfiguracionCanalReceptor Canal(double f, ModoDemodulacion modo, double ancho = 0, bool agc = false)
        => new(0, "t", f, modo, ancho, AgcActivo: agc);

    private static Dictionary<int, List<float>> Capturar(MotorReceptores motor, DestinoAudioSdr destino = DestinoAudioSdr.Altavoz)
    {
        Dictionary<int, List<float>> audios = new();
        object cerrojo = new();
        motor.AudioProducido += a =>
        {
            if ((a.Destino & destino) == 0)
            {
                return;
            }

            lock (cerrojo)
            {
                if (!audios.TryGetValue(a.CanalId, out List<float>? lista))
                {
                    lista = new List<float>();
                    audios[a.CanalId] = lista;
                }

                lista.AddRange(a.Muestras.ToArray());
            }
        };
        return audios;
    }

    private static void Ejecutar(FuenteIqSintetica fuente, double segundos)
    {
        int bloques = (int)Math.Ceiling(segundos * fuente.TasaHz / 8192.0);
        fuente.EmitirBloques(bloques);
    }

    [Fact]
    public void Am_ConPortadoraModulada_DemodulaConSinadMayorDe30Db()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new AmSintetico(Fc + 10_000, 0.5, 1000, 0.5));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 10_000, ModoDemodulacion.Am));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        Ejecutar(fuente, 1.5);

        // Assert
        double sinad = AnalisisSenal.SinadDb(audios[canal.Id], 48_000, 1000, 24_000);
        double amplitud = AnalisisSenal.Amplitud(audios[canal.Id], 48_000, 1000, 24_000);
        salida.WriteLine($"AM: SINAD {sinad:F1} dB, amplitud {amplitud:F3} (esperada 0,5)");
        sinad.Should().BeGreaterThan(30.0);
        amplitud.Should().BeApproximately(0.5, 0.03);
    }

    [Fact]
    public void FmEstrecha_ConDesviacionConocida_DemodulaConSinadMayorDe30Db()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new FmSintetico(Fc - 20_000, 0.5, 1000, 3000));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc - 20_000, ModoDemodulacion.FmEstrecha));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        Ejecutar(fuente, 1.5);

        // Assert
        double sinad = AnalisisSenal.SinadDb(audios[canal.Id], 48_000, 1000, 24_000);
        double amplitud = AnalisisSenal.Amplitud(audios[canal.Id], 48_000, 1000, 24_000);
        salida.WriteLine($"FM estrecha: SINAD {sinad:F1} dB, amplitud {amplitud:F3} (esperada 0,6)");
        sinad.Should().BeGreaterThan(30.0);
        amplitud.Should().BeApproximately(0.6, 0.03);
    }

    [Fact]
    public void FmAncha_ConDesviacionDe50Khz_DemodulaConSinadMayorDe30Db()
    {
        // Arrange
        FuenteIqSintetica fuente = new(960_000, Fc);
        fuente.Anadir(new FmSintetico(Fc + 100_000, 0.5, 1000, 50_000));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 100_000, ModoDemodulacion.FmAncha));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        Ejecutar(fuente, 1.5);

        // Assert
        double sinad = AnalisisSenal.SinadDb(audios[canal.Id], 48_000, 1000, 24_000);
        salida.WriteLine($"FM ancha: SINAD {sinad:F1} dB");
        sinad.Should().BeGreaterThan(30.0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BandaLateral_ConTonoDeAudio_DemodulaConSinadMayorDe30Db(bool superior)
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new BandaLateralSintetica(Fc + 5_000, 0.5, 1000, superior));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 5_000, superior ? ModoDemodulacion.Usb : ModoDemodulacion.Lsb));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        Ejecutar(fuente, 1.5);

        // Assert
        double sinad = AnalisisSenal.SinadDb(audios[canal.Id], 48_000, 1000, 24_000);
        salida.WriteLine($"{(superior ? "USB" : "LSB")}: SINAD {sinad:F1} dB");
        sinad.Should().BeGreaterThan(30.0);
    }

    [Fact]
    public void Usb_ConLaBandaOpuesta_LaRechazaPorDebajoDe40Db()
    {
        // Arrange: un tono en la banda lateral inferior no debe oirse con el receptor en USB.
        FuenteIqSintetica propia = new(240_000, Fc);
        propia.Anadir(new BandaLateralSintetica(Fc + 5_000, 0.5, 1000, true));
        FuenteIqSintetica opuesta = new(240_000, Fc);
        opuesta.Anadir(new BandaLateralSintetica(Fc + 5_000, 0.5, 1000, false));
        double potenciaPropia = PotenciaConCanal(propia, Canal(Fc + 5_000, ModoDemodulacion.Usb));

        // Act
        double potenciaOpuesta = PotenciaConCanal(opuesta, Canal(Fc + 5_000, ModoDemodulacion.Usb));

        // Assert
        salida.WriteLine($"Rechazo de banda opuesta: {potenciaPropia - potenciaOpuesta:F1} dB");
        (potenciaPropia - potenciaOpuesta).Should().BeGreaterThan(40.0);
    }

    private static double PotenciaConCanal(FuenteIqSintetica fuente, ConfiguracionCanalReceptor configuracion)
    {
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(configuracion);
        Dictionary<int, List<float>> audios = Capturar(motor);
        Ejecutar(fuente, 1.0);
        return AnalisisSenal.PotenciaDb(audios[canal.Id], 12_000);
    }

    [Fact]
    public void Cw_ConFiltroEstrecho_RecuperaElTonoDe700HzConErrorMenorDe1Hz()
    {
        // Arrange: portadora de CW exactamente en la frecuencia del receptor.
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new TonoSintetico(Fc + 8_000, 0.5));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 8_000, ModoDemodulacion.Cw, 500));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        Ejecutar(fuente, 1.5);

        // Assert
        double estimada = AnalisisSenal.EstimarFrecuenciaHz(audios[canal.Id], 48_000, 700, 20, 24_000);
        double sinad = AnalisisSenal.SinadDb(audios[canal.Id], 48_000, estimada, 24_000);
        salida.WriteLine($"CW: frecuencia {estimada:F3} Hz (error {Math.Abs(estimada - 700):F3} Hz), SINAD {sinad:F1} dB");
        Math.Abs(estimada - 700.0).Should().BeLessThan(1.0);
        sinad.Should().BeGreaterThan(30.0);
    }

    [Fact]
    public void Cw_ConUnaPortadoraDesplazada300Hz_ElTonoSeOyeEn1000HzOAtenuado()
    {
        // Arrange: portadora 300 Hz por encima del dial: cae fuera del filtro de 500 Hz centrado en 700 Hz (450 a 950 Hz).
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new TonoSintetico(Fc + 8_300, 0.5));
        double potenciaFuera = PotenciaConCanal(fuente, Canal(Fc + 8_000, ModoDemodulacion.Cw, 500));
        FuenteIqSintetica dentro = new(240_000, Fc);
        dentro.Anadir(new TonoSintetico(Fc + 8_000, 0.5));

        // Act
        double potenciaDentro = PotenciaConCanal(dentro, Canal(Fc + 8_000, ModoDemodulacion.Cw, 500));

        // Assert
        (potenciaDentro - potenciaFuera).Should().BeGreaterThan(30.0);
    }

    [Fact]
    public void Espectro_ConUnTonoConocido_SeVeUnaSolaVezEnSuFrecuenciaAbsolutaSinImagenEspejo()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new TonoSintetico(Fc + 37_500, 0.5));
        MotorReceptores motor = new(new OpcionesMotorReceptores(TamanoFft: 2048, LineasPorSegundo: 40, ProcesarEnHilo: false));
        motor.AsignarFuente(fuente);
        LineaEspectroEventArgs? ultima = null;
        motor.EspectroGenerado += (_, e) => ultima = e;

        // Act
        Ejecutar(fuente, 1.0);

        // Assert
        ultima.Should().NotBeNull();
        double[] db = ultima!.MagnitudesDb;
        int bin = Array.IndexOf(db, db.Max());
        double frecuenciaPico = ultima.FrecuenciaMinHz + (bin * ultima.ResolucionHz);
        int binEspejo = (int)Math.Round((Fc - 37_500 - ultima.FrecuenciaMinHz) / ultima.ResolucionHz);
        double espejo = db.Skip(binEspejo - 3).Take(7).Max() - db.Max();
        salida.WriteLine($"Espectro: pico {frecuenciaPico:F1} Hz (esperado {Fc + 37_500:F1}), casilla {ultima.ResolucionHz:F1} Hz, imagen {espejo:F1} dB");
        Math.Abs(frecuenciaPico - (Fc + 37_500)).Should().BeLessThan(ultima.ResolucionHz);
        espejo.Should().BeLessThan(-40.0);
    }

    [Fact]
    public async Task Espectro_AlRecentrarLaFuente_ElPicoSigueEnLaMismaFrecuenciaAbsoluta_YElCanalLaConserva()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new AmSintetico(Fc + 10_000, 0.5, 1000, 0.5));
        MotorReceptores motor = new(new OpcionesMotorReceptores(LineasPorSegundo: 40, ProcesarEnHilo: false));
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 10_000, ModoDemodulacion.Am));
        Dictionary<int, List<float>> audios = Capturar(motor);
        LineaEspectroEventArgs? ultima = null;
        motor.EspectroGenerado += (_, e) => ultima = e;
        Ejecutar(fuente, 0.7);

        // Act
        await fuente.CambiarFrecuenciaAsync(Fc + 30_000);
        int antes = audios[canal.Id].Count;
        Ejecutar(fuente, 1.5);

        // Assert
        double[] db = ultima!.MagnitudesDb;
        double pico = ultima.FrecuenciaMinHz + (Array.IndexOf(db, db.Max()) * ultima.ResolucionHz);
        Math.Abs(pico - (Fc + 10_000)).Should().BeLessThan(ultima.ResolucionHz * 3);
        List<float> tras = audios[canal.Id];
        AnalisisSenal.SinadDb(tras.Skip(antes + 24_000).ToList(), 48_000, 1000, 0).Should().BeGreaterThan(30.0);
    }

    [Fact]
    public void VariosReceptores_ConSenalesDistintas_NoSeInterfieren()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new AmSintetico(Fc + 10_000, 0.4, 1000, 0.5));
        fuente.Anadir(new BandaLateralSintetica(Fc - 30_000, 0.4, 1500, true));
        fuente.Anadir(new FmSintetico(Fc + 60_000, 0.4, 800, 3000));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor am = motor.CrearCanal(Canal(Fc + 10_000, ModoDemodulacion.Am));
        ICanalReceptor usb = motor.CrearCanal(Canal(Fc - 30_000, ModoDemodulacion.Usb));
        ICanalReceptor fm = motor.CrearCanal(Canal(Fc + 60_000, ModoDemodulacion.FmEstrecha));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        Ejecutar(fuente, 1.5);

        // Assert
        double sAm = AnalisisSenal.SinadDb(audios[am.Id], 48_000, 1000, 24_000);
        double sUsb = AnalisisSenal.SinadDb(audios[usb.Id], 48_000, 1500, 24_000);
        double sFm = AnalisisSenal.SinadDb(audios[fm.Id], 48_000, 800, 24_000);
        salida.WriteLine($"3 receptores: AM {sAm:F1} dB, USB {sUsb:F1} dB, FM {sFm:F1} dB");
        sAm.Should().BeGreaterThan(30.0);
        sUsb.Should().BeGreaterThan(30.0);
        sFm.Should().BeGreaterThan(30.0);
        new[] { am.Id, usb.Id, fm.Id }.Distinct().Should().HaveCount(3);
    }

    [Fact]
    public void EliminarCanal_LiberaElCanalYDejaDeProducirAudio()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new AmSintetico(Fc + 10_000, 0.5, 1000, 0.5));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 10_000, ModoDemodulacion.Am));
        Dictionary<int, List<float>> audios = Capturar(motor);
        Ejecutar(fuente, 0.3);
        int antes = audios[canal.Id].Count;

        // Act
        bool eliminado = motor.EliminarCanal(canal.Id);
        Ejecutar(fuente, 0.3);

        // Assert
        eliminado.Should().BeTrue();
        audios[canal.Id].Count.Should().Be(antes);
        motor.Canales.Should().BeEmpty();
        motor.EliminarCanal(canal.Id).Should().BeFalse();
    }

    [Fact]
    public void CrearCanal_FueraDelAnchoCapturado_LanzaConMotivoYSinConflicto()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);

        // Act
        Action accion = () => motor.CrearCanal(Canal(Fc + 200_000, ModoDemodulacion.Am));

        // Assert
        MotorSdrException ex = accion.Should().Throw<MotorSdrException>().Which;
        ex.EsConflicto.Should().BeFalse();
        ex.Message.Should().Contain("recentre");
    }

    [Fact]
    public void CrearCanal_ConMasDelLimite_LanzaConflictoSinAfectarALosExistentes()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new AmSintetico(Fc + 10_000, 0.5, 1000, 0.5));
        MotorReceptores motor = NuevoMotor(maximo: 2);
        motor.AsignarFuente(fuente);
        ICanalReceptor primero = motor.CrearCanal(Canal(Fc + 10_000, ModoDemodulacion.Am));
        motor.CrearCanal(Canal(Fc - 10_000, ModoDemodulacion.Am));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        Action accion = () => motor.CrearCanal(Canal(Fc + 50_000, ModoDemodulacion.Am));
        Ejecutar(fuente, 1.5);

        // Assert
        accion.Should().Throw<MotorSdrException>().Which.EsConflicto.Should().BeTrue();
        AnalisisSenal.SinadDb(audios[primero.Id], 48_000, 1000, 24_000).Should().BeGreaterThan(30.0);
    }

    [Fact]
    public void CrearCanal_ConConfiguracionInvalida_LanzaConElCampo()
    {
        // Arrange
        MotorReceptores motor = NuevoMotor();

        // Act
        Action accion = () => motor.CrearCanal(Canal(0, ModoDemodulacion.Am));

        // Assert
        accion.Should().Throw<MotorSdrException>().WithMessage("FrecuenciaHz*");
    }

    [Fact]
    public void Estadisticas_ConSaltoDeSecuencia_ContabilizaLasMuestrasPerdidas()
    {
        // Arrange
        FuenteIqFalsa fuente = new();
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        float[] bloque = new float[2 * 4096];

        // Act
        fuente.Emitir(bloque, 0);
        fuente.Emitir(bloque, 1);
        fuente.Emitir(bloque, 5);

        // Assert
        EstadisticasMotorSdr e = motor.Estadisticas();
        e.MuestrasPerdidas.Should().Be(3L * 4096);
        e.MuestrasProcesadas.Should().Be(3L * 4096);
    }

    [Fact]
    public async Task ModoHilo_ProcesaEnSegundoPlanoYEntregaAudio()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new AmSintetico(Fc + 10_000, 0.5, 1000, 0.5));
        await using MotorReceptores motor = NuevoMotor(hilo: true);
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 10_000, ModoDemodulacion.Am));
        Dictionary<int, List<float>> audios = Capturar(motor);

        // Act
        fuente.EmitirBloques(10);
        await motor.EsperarVaciadoAsync();

        // Assert
        audios[canal.Id].Count.Should().BeGreaterThan(8 * 8192 / 5 - 2000);
        motor.Estadisticas().MuestrasPerdidas.Should().Be(0);
    }

    [Fact]
    public void Silenciador_ConSenalDebil_SilenciaElAudioYConFuerteLoDeja()
    {
        // Arrange
        double potenciaFuerte = PotenciaConSilenciador(0.5);

        // Act
        double potenciaDebil = PotenciaConSilenciador(0.0005);

        // Assert: la portadora de 0,5 (-6 dBFS) pasa; la de 0,0005 (-66 dBFS) queda bajo el umbral de -40 dBFS.
        salida.WriteLine($"Silenciador: abierto {potenciaFuerte:F1} dB, cerrado {potenciaDebil:F1} dB");
        potenciaFuerte.Should().BeGreaterThan(-25.0);
        potenciaDebil.Should().BeLessThan(-70.0);
    }

    private static double PotenciaConSilenciador(double amplitud)
    {
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new AmSintetico(Fc + 10_000, amplitud, 1000, 0.5));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(new ConfiguracionCanalReceptor(0, "t", Fc + 10_000, ModoDemodulacion.Am, 0, 0, true, -40.0, false));
        Dictionary<int, List<float>> audios = Capturar(motor);
        Ejecutar(fuente, 1.5);
        return AnalisisSenal.PotenciaDb(audios[canal.Id], 24_000);
    }

    [Fact]
    public void ActualizarCanal_CambiandoElAnchoEnCaliente_NoCortaElAudio()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new BandaLateralSintetica(Fc + 5_000, 0.5, 1000, true));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(Canal(Fc + 5_000, ModoDemodulacion.Usb, 2400));
        Dictionary<int, List<float>> audios = Capturar(motor);
        Ejecutar(fuente, 0.8);
        int antes = audios[canal.Id].Count;

        // Act
        motor.ActualizarCanal(canal.Id, Canal(Fc + 5_000, ModoDemodulacion.Usb, 1800));
        Ejecutar(fuente, 1.2);

        // Assert
        List<float> despues = audios[canal.Id].Skip(antes + 12_000).ToList();
        despues.Count.Should().BeGreaterThan(40_000);
        AnalisisSenal.SinadDb(despues, 48_000, 1000, 0).Should().BeGreaterThan(30.0);
        despues.Any(float.IsNaN).Should().BeFalse();
    }

    [Fact]
    public void Destinos_ConAltavozYDecodificador_EntregaAudioA48000YA12000SinDuplicarElCalculo()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new BandaLateralSintetica(Fc + 5_000, 0.5, 1000, true));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(new ConfiguracionCanalReceptor(0, "ft8", Fc + 5_000, ModoDemodulacion.Usb, 3000, 0, false, -80, false, Destinos: DestinoAudioSdr.Altavoz | DestinoAudioSdr.Decodificador));
        List<AudioCanalSdr> eventos = new();
        List<float> altavoz = new();
        List<float> decodificador = new();
        motor.AudioProducido += a =>
        {
            eventos.Add(a);
            (a.Destino == DestinoAudioSdr.Decodificador ? decodificador : altavoz).AddRange(a.Muestras.ToArray());
        };

        // Act
        Ejecutar(fuente, 1.5);

        // Assert
        eventos.Where(e => e.Destino == DestinoAudioSdr.Decodificador).Should().OnlyContain(e => e.TasaHz == 12_000);
        eventos.Where(e => e.Destino == DestinoAudioSdr.Altavoz).Should().OnlyContain(e => e.TasaHz == 48_000);
        ((double)altavoz.Count / decodificador.Count).Should().BeApproximately(4.0, 0.1);
        AnalisisSenal.SinadDb(decodificador, 12_000, 1000, 6_000).Should().BeGreaterThan(30.0);
        canal.Configuracion.Destinos.HasFlag(DestinoAudioSdr.Decodificador).Should().BeTrue();
    }

    [Fact]
    public void Notch_EnElCanal_AtenuaElTonoNoDeseado()
    {
        // Arrange
        double sinNotch = PotenciaConNotch(0);

        // Act
        double conNotch = PotenciaConNotch(1000);

        // Assert
        salida.WriteLine($"Notch en canal: {sinNotch - conNotch:F1} dB de atenuacion");
        (sinNotch - conNotch).Should().BeGreaterThan(30.0);
    }

    private static double PotenciaConNotch(double notchHz)
    {
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new BandaLateralSintetica(Fc + 5_000, 0.5, 1000, true));
        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(new ConfiguracionCanalReceptor(0, "t", Fc + 5_000, ModoDemodulacion.Usb, 0, 0, false, -80, false, NotchHz: notchHz));
        Dictionary<int, List<float>> audios = Capturar(motor);
        Ejecutar(fuente, 1.2);
        return AnalisisSenal.PotenciaDb(audios[canal.Id], 24_000);
    }

    [Fact]
    public void ReductorRuido_EnElCanal_MejoraElSinadConRuidoBlanco()
    {
        // Arrange
        double sinadSin = SinadConAjustes(10.0, false, 0, false, false);

        // Act
        double sinadNr = SinadConAjustes(10.0, false, 0, true, false);

        // Assert
        salida.WriteLine($"NR en canal: SINAD {sinadSin:F1} dB -> {sinadNr:F1} dB");
        (sinadNr - sinadSin).Should().BeGreaterThan(3.0);
    }

    [Fact]
    public void SupresorImpulsos_EnElCanal_MejoraElSinadConImpulsosFuertes()
    {
        // Arrange: SNR de ruido de fondo de 30 dB y 300 impulsos por segundo de amplitud 30.
        double sinadSin = SinadConAjustes(30.0, true, 300, false, false);

        // Act
        double sinadNb = SinadConAjustes(30.0, true, 300, false, true);

        // Assert
        salida.WriteLine($"NB en canal: SINAD {sinadSin:F1} dB -> {sinadNb:F1} dB");
        (sinadNb - sinadSin).Should().BeGreaterThan(3.0);
    }

    private static double SinadConAjustes(double snrDb, bool impulsos, double porSegundo, bool nr, bool nb)
    {
        FuenteIqSintetica fuente = new(240_000, Fc)
        {
            SigmaRuido = FuenteIqSintetica.SigmaParaSnr(0.25, snrDb, 2400.0, 240_000)
        };
        fuente.Anadir(new BandaLateralSintetica(Fc + 5_000, 0.5, 1000, true));
        if (impulsos)
        {
            fuente.Anadir(new ImpulsosSinteticos(porSegundo, 30.0, 3));
        }

        MotorReceptores motor = NuevoMotor();
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(new ConfiguracionCanalReceptor(0, "t", Fc + 5_000, ModoDemodulacion.Usb, 0, 0, false, -80, false, ReductorRuido: nr, SupresorImpulsos: nb));
        Dictionary<int, List<float>> audios = Capturar(motor);
        Ejecutar(fuente, 2.5);
        return AnalisisSenal.SinadDb(audios[canal.Id], 48_000, 1000, 36_000);
    }

    [Fact]
    [Trait("Category", "Rendimiento")]
    public void Rendimiento_CuatroReceptoresA2400000_VaMasRapidoQueElTiempoReal()
    {
        // Arrange: 2,4 MS/s, 4 receptores (AM, NFM, USB, CW) y espectro, 3 s de senal.
        FuenteIqSintetica fuente = new(2_400_000, Fc, muestrasPorBloque: 16384);
        fuente.Anadir(new AmSintetico(Fc + 100_000, 0.3, 1000, 0.5));
        fuente.Anadir(new FmSintetico(Fc - 200_000, 0.3, 1000, 3000));
        fuente.Anadir(new BandaLateralSintetica(Fc + 300_000, 0.3, 1000, true));
        fuente.Anadir(new TonoSintetico(Fc - 400_000, 0.3));
        MotorReceptores motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
        motor.AsignarFuente(fuente);
        motor.CrearCanal(Canal(Fc + 100_000, ModoDemodulacion.Am));
        motor.CrearCanal(Canal(Fc - 200_000, ModoDemodulacion.FmEstrecha));
        motor.CrearCanal(Canal(Fc + 300_000, ModoDemodulacion.Usb));
        motor.CrearCanal(Canal(Fc - 400_000, ModoDemodulacion.Cw, 500));
        int bloques = (int)(3.0 * 2_400_000 / 16384);
        float[][] pre = new float[bloques][];
        for (int i = 0; i < bloques; i++)
        {
            pre[i] = fuente.Generar(16384);
        }

        FuenteIqFalsa pista = new() { TasaHz = 2_400_000, FrecuenciaCentralHz = Fc };
        motor.AsignarFuente(pista);

        // Act: se mide hasta 3 veces y se toma la mejor (la maquina puede estar cargada por otras pruebas en paralelo).
        double segundosSenal = bloques * 16384.0 / 2_400_000;
        double factor = double.MaxValue;
        double segundosReales = 0.0;
        for (int intento = 0; intento < 3 && factor >= 1.0; intento++)
        {
            Stopwatch reloj = Stopwatch.StartNew();
            for (int i = 0; i < bloques; i++)
            {
                pista.Emitir(pre[i], (intento * (long)bloques) + i);
            }

            reloj.Stop();
            if (reloj.Elapsed.TotalSeconds / segundosSenal < factor)
            {
                factor = reloj.Elapsed.TotalSeconds / segundosSenal;
                segundosReales = reloj.Elapsed.TotalSeconds;
            }
        }

        // Assert
        EstadisticasMotorSdr e = motor.Estadisticas();
        salida.WriteLine($"Rendimiento: {segundosSenal:F2} s de senal procesados en {segundosReales:F2} s (carga {factor:P0}); perdidas {e.MuestrasPerdidas}; carga motor {e.Carga:P0}");
        factor.Should().BeLessThan(1.0);
        e.MuestrasPerdidas.Should().Be(0);
    }

    [Fact]
    public void Configuracion_Validar_RechazaValoresFueraDeRango()
    {
        // Arrange
        ConfiguracionCanalReceptor valida = Canal(7_100_000, ModoDemodulacion.Usb);

        // Act / Assert
        valida.Validar().Should().BeNull();
        (valida with { TonoCwHz = 50 }).Validar().Should().StartWith("TonoCwHz");
        (valida with { AnchoFiltroHz = 900_000 }).Validar().Should().StartWith("AnchoFiltroHz");
        (valida with { TasaDecodificadorHz = 96_000 }).Validar().Should().StartWith("TasaDecodificadorHz");
        (valida with { Modo = (ModoDemodulacion)99 }).Validar().Should().StartWith("Modo");
        ConfiguracionCanalReceptor.AnchoRecomendado(ModoDemodulacion.Cw).Should().Be(500);
        valida.AnchoEfectivoHz.Should().Be(2400);
    }
}
