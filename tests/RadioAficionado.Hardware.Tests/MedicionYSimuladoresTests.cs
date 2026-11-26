using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Medicion;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.Hardware.Tests;

public class MedidorLatenciaTests
{
    private static List<double> Muestras(int n, double valor) => Enumerable.Repeat(valor, n).ToList();

    [Fact]
    public void Evaluar_ConCincuentaMuestrasBajoElUmbral_Cumple()
    {
        ResultadoLatencia r = MedidorLatencia.Evaluar(Muestras(50, 100), 50, 500);

        r.Veredicto.Should().Be(VeredictoLatencia.Cumple);
        r.P95Ms.Should().Be(100);
        r.MedianaMs.Should().Be(100);
    }

    [Fact]
    public void Evaluar_ConP95SobreElUmbral_NoCumpleConElValorMedido()
    {
        List<double> m = Muestras(45, 100);
        m.AddRange(Muestras(5, 900));

        ResultadoLatencia r = MedidorLatencia.Evaluar(m, 50, 500);

        r.Veredicto.Should().Be(VeredictoLatencia.NoCumple);
        r.P95Ms.Should().Be(900);
    }

    [Fact]
    public void Evaluar_ConMenosDeCincuentaMuestrasValidas_NoEsConcluyente()
    {
        ResultadoLatencia r = MedidorLatencia.Evaluar(Muestras(49, 10), 60, 500);

        r.Veredicto.Should().Be(VeredictoLatencia.NoConcluyente);
        r.Validas.Should().Be(49);
    }

    [Fact]
    public void Evaluar_ElP95EsElRangoMasCercano()
    {
        List<double> m = Enumerable.Range(1, 100).Select(x => (double)x).ToList();

        Estadistica.Percentil(m, 95).Should().Be(95);
        Estadistica.Mediana(m).Should().Be(50.5);
    }

    [Fact]
    public void Evaluar_SinMuestras_DevuelveNaNYNoConcluyente()
    {
        ResultadoLatencia r = MedidorLatencia.Evaluar(new List<double>(), 0, 500);

        double.IsNaN(r.P95Ms).Should().BeTrue();
        r.Veredicto.Should().Be(VeredictoLatencia.NoConcluyente);
    }

    [Fact]
    public async Task MedirAsync_SoloCuentaLasMuestrasValidas()
    {
        int n = 0;

        ResultadoLatencia r = await MedidorLatencia.MedirAsync(_ => Task.FromResult(n++ % 5 != 0), 50, 500, null, CancellationToken.None);

        r.Intentos.Should().Be(50);
        r.Validas.Should().Be(40);
        r.Veredicto.Should().Be(VeredictoLatencia.NoConcluyente);
    }

    [Fact]
    public async Task MedirAsync_ConUnaExcepcionEnUnCiclo_LaMuestraNoEsValida()
    {
        int n = 0;

        ResultadoLatencia r = await MedidorLatencia.MedirAsync(_ => n++ == 0 ? throw new IOException("x") : Task.FromResult(true), 5, 500, null, CancellationToken.None);

        r.Validas.Should().Be(4);
    }

    [Fact]
    public async Task MedirAsync_ConCondicionDeParada_NoSigue()
    {
        int ciclos = 0;

        ResultadoLatencia r = await MedidorLatencia.MedirAsync(_ => { ciclos++; return Task.FromResult(true); }, 50, 500, () => ciclos < 10, CancellationToken.None);

        r.Intentos.Should().Be(10);
    }

    [Fact]
    public void ComoMedidas_IncluyeP95YUmbral()
    {
        ResultadoLatencia r = MedidorLatencia.Evaluar(Muestras(50, 12.345), 50, 500);

        r.ComoMedidas("x").Select(m => m.Nombre).Should().Contain(new[] { "x_p95", "x_umbral_p95", "x_mediana", "x_muestras_validas" });
    }

    [Fact]
    public void Umbrales_SonLosDelPrp()
    {
        MedidorLatencia.UmbralFrecuenciaMs.Should().Be(500);
        MedidorLatencia.UmbralPttMs.Should().Be(200);
        MedidorLatencia.UmbralLiberacionCm108Ms.Should().Be(100);
        MedidorLatencia.MuestrasMinimas.Should().Be(50);
    }
}

public class HistorialMedidasTests
{
    [Fact]
    public void Comparar_ConEmpeoramientoDeMasDel20Porciento_AvisaDeRegresion()
    {
        HistorialMedidas h = new(Path.Combine(Fabrica.CarpetaTemporal(), "h.json"));
        h.Guardar("rig-frecuencia-p95", 100);

        RegresionLatencia? r = h.Comparar("rig-frecuencia-p95", 125);

        r.Should().NotBeNull();
        r!.Anterior.Should().Be(100);
        r.Nuevo.Should().Be(125);
        r.Porcentaje.Should().BeApproximately(25, 0.01);
    }

    [Fact]
    public void Comparar_ConEmpeoramientoDel20OMenos_NoAvisa()
    {
        HistorialMedidas h = new(Path.Combine(Fabrica.CarpetaTemporal(), "h.json"));
        h.Guardar("k", 100);

        h.Comparar("k", 120).Should().BeNull();
        h.Comparar("k", 80).Should().BeNull();
    }

    [Fact]
    public void Comparar_SinMedicionAnterior_NoAvisa()
    {
        new HistorialMedidas(Path.Combine(Fabrica.CarpetaTemporal(), "h.json")).Comparar("k", 999).Should().BeNull();
    }

    [Fact]
    public void Guardar_PersisteEntreInstancias()
    {
        string ruta = Path.Combine(Fabrica.CarpetaTemporal(), "h.json");
        new HistorialMedidas(ruta).Guardar("rig-frecuencia-p95", 42.5);

        new HistorialMedidas(ruta).Anterior("rig-frecuencia-p95").Should().Be(42.5);
    }

    [Fact]
    public void Constructor_ConFicheroCorrupto_EmpiezaVacio()
    {
        string ruta = Path.Combine(Fabrica.CarpetaTemporal(), "h.json");
        File.WriteAllText(ruta, "{ esto no es json");

        new HistorialMedidas(ruta).Anterior("k").Should().BeNull();
    }
}

public class SimuladorRigTests
{
    [Fact]
    public async Task CambiarFrecuencia_SeLeeDeVuelta()
    {
        SimuladorRig rig = new(new RelojReal(0.1));
        await rig.ConectarAsync();

        await rig.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_074_000));

        (await rig.ObtenerEstadoAsync()).Frecuencia.Hz.Should().Be(7_074_000);
    }

    [Fact]
    public async Task ObtenerEstado_ConFallo_LanzaIOException()
    {
        SimuladorRig rig = new(new RelojReal(0.1));
        await rig.ConectarAsync();
        rig.Fallando = true;

        Func<Task> accion = () => rig.ObtenerEstadoAsync();

        await accion.Should().ThrowAsync<IOException>();
        rig.EstaConectado.Should().BeFalse();
    }

    [Fact]
    public async Task FalloHasta_SeRecuperaSoloCuandoPasaElTiempoVirtual()
    {
        RelojReal reloj = new(0.05);
        SimuladorRig rig = new(reloj);
        await rig.ConectarAsync();
        rig.FalloHasta = reloj.Transcurrido + TimeSpan.FromSeconds(2);

        Func<Task> durante = () => rig.ObtenerEstadoAsync();
        await durante.Should().ThrowAsync<IOException>();
        await reloj.EsperarAsync(TimeSpan.FromSeconds(2.5));

        (await rig.ObtenerEstadoAsync()).Should().NotBeNull();
    }

    [Fact]
    public async Task Ptt_SoloTransmiteConLosDatosSimuladosPlausibles()
    {
        SimuladorRig rig = new(new RelojReal(0.1));
        await rig.ConectarAsync();
        await rig.CambiarPttAsync(true);

        EstadoRig e = await rig.ObtenerEstadoAsync();

        e.Transmitiendo.Should().BeTrue();
        e.Swr.Should().BeInRange(1.0, 10.0);
        rig.VecesPttActivado.Should().Be(1);
    }

    [Fact]
    public async Task Split_SeActivaYSeDesactiva()
    {
        SimuladorRig rig = new(new RelojReal(0.1));
        await rig.ConectarAsync();
        await rig.ActivarSplitAsync(true);
        await rig.CambiarFrecuenciaVfoBAsync(Frecuencia.DesdeHz(14_080_000));

        (await rig.ObtenerEstadoAsync()).FrecuenciaVfoB!.Value.Hz.Should().Be(14_080_000);
        await rig.ActivarSplitAsync(false);
        (await rig.ObtenerEstadoAsync()).SplitActivo.Should().BeFalse();
    }
}

public class SimuladorSdrTests
{
    private static async Task<ResumenCaptura> Capturar(SimuladorSdr sdr, RelojReal reloj, double segundos, double centro)
    {
        await sdr.ConectarAsync("driver=sim");
        await sdr.ConfigurarFrecuenciaAsync(centro);
        ResumenCaptura r = await CapturadorIq.CapturarAsync(sdr, segundos, reloj, null, CancellationToken.None);
        await sdr.DesconectarAsync();
        return r;
    }

    [Fact]
    public async Task Capturar_SinPerdidas_RecibeLoEsperado()
    {
        RelojReal reloj = new(0.1);
        SimuladorSdr sdr = new(reloj, 145_500_000, 0, 0);
        sdr.FijarTasa(1_000_000);

        ResumenCaptura r = await Capturar(sdr, reloj, 1.0, 145_500_000);

        r.Recibidas.Should().BeGreaterThan(900_000);
        r.PerdidasEstimadas.Should().Be(0);
        r.DuracionSegundos.Should().BeGreaterThanOrEqualTo(1.0);
    }

    [Fact]
    public async Task Capturar_ConPerdidaDeUnBloqueDeCadaCuatro_LasEstima()
    {
        RelojReal reloj = new(0.1);
        SimuladorSdr sdr = new(reloj, 145_500_000, 0, cadaNPerdido: 4);
        sdr.FijarTasa(1_000_000);

        ResumenCaptura r = await Capturar(sdr, reloj, 2.0, 145_500_000);

        r.PerdidasEstimadas.Should().BeGreaterThan(0);
        ((double)r.PerdidasEstimadas / r.Esperadas).Should().BeInRange(0.15, 0.35);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(7.5)]
    [InlineData(-12.0)]
    public async Task Capturar_MideLaDesviacionEnPpmConPrecision(double errorPpm)
    {
        RelojReal reloj = new(0.1);
        SimuladorSdr sdr = new(reloj, 145_500_000, errorPpm, 0);
        sdr.FijarTasa(1_000_000);

        ResumenCaptura r = await Capturar(sdr, reloj, 1.0, 145_500_000);

        AcumuladorCaptura.APpm(145_500_000, r.DesviacionHz, 145_500_000).Should().BeApproximately(errorPpm, 0.3);
        r.Coherencia.Should().BeGreaterThan(0.9);
    }

    [Fact]
    public async Task Capturar_ConMasGanancia_AumentaLaPotencia()
    {
        RelojReal reloj = new(0.1);
        SimuladorSdr sdr = new(reloj, 145_500_000, 0, 0);
        sdr.FijarTasa(1_000_000);
        await sdr.ConectarAsync("driver=sim");
        await sdr.ConfigurarFrecuenciaAsync(145_500_000);
        ResumenCaptura baja = await CapturadorIq.CapturarAsync(sdr, 0.5, reloj, null, CancellationToken.None);
        await sdr.ConfigurarGananciaAsync(sdr.GananciaDb + 10);
        ResumenCaptura alta = await CapturadorIq.CapturarAsync(sdr, 0.5, reloj, null, CancellationToken.None);
        await sdr.DesconectarAsync();

        alta.PotenciaRms.Should().BeGreaterThan(baja.PotenciaRms * 2);
    }

    [Fact]
    public async Task Desenchufar_DejaDeEstarConectado()
    {
        SimuladorSdr sdr = new(new RelojReal(0.1));
        await sdr.ConectarAsync("driver=sim");

        sdr.Desenchufar();

        sdr.EstaConectado.Should().BeFalse();
        await sdr.DesconectarAsync();
    }

    [Fact]
    public async Task Grabador_YReceptorGrabado_RepitenLaMedidaSinReceptor()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        RelojReal reloj = new(0.1);
        SimuladorSdr origen = new(reloj, 145_500_000, 5.0, 0);
        origen.FijarTasa(1_000_000);
        await origen.ConectarAsync("driver=sim");
        await origen.ConfigurarFrecuenciaAsync(145_500_000);
        GrabadorCaptura grabador = new(carpeta, DateTimeOffset.UtcNow);
        await CapturadorIq.CapturarAsync(origen, 1.0, reloj, grabador, CancellationToken.None);
        grabador.Cerrar(origen.TasaDeMuestreoHz, origen.FrecuenciaCentralHz, DateTimeOffset.UtcNow);
        string ruta = grabador.RutaIq;
        grabador.Dispose();
        await origen.DesconectarAsync();

        using ReceptorGrabado reproduccion = new(reloj, ruta);
        await reproduccion.ConectarAsync("driver=grabado");
        ResumenCaptura r = await CapturadorIq.CapturarAsync(reproduccion, 0.5, reloj, null, CancellationToken.None);
        await reproduccion.DesconectarAsync();

        File.Exists(grabador.RutaMetadatos).Should().BeTrue();
        AcumuladorCaptura.APpm(reproduccion.FrecuenciaCentralHz, r.DesviacionHz, 145_500_000).Should().BeApproximately(5.0, 0.5);
    }

    [Fact]
    public void Acumulador_SinBloques_DevuelveResumenVacio()
    {
        new AcumuladorCaptura().Resumen(1_000_000).Recibidas.Should().Be(0);
    }

    [Fact]
    public void APpm_ConReferenciaNoValida_DevuelveNaN()
    {
        double.IsNaN(AcumuladorCaptura.APpm(1e6, 0, 0)).Should().BeTrue();
    }
}

public class KissTests
{
    [Fact]
    public void Codificar_YDecodificar_RecuperanLosDatosConEscapes()
    {
        byte[] datos = { 0x01, CodecKiss.Fend, 0x02, CodecKiss.Fesc, 0x03 };

        IReadOnlyList<TramaKiss> tramas = CodecKiss.Decodificar(CodecKiss.Codificar(datos, 3, 0));

        tramas.Should().HaveCount(1);
        tramas[0].Datos.Should().Equal(datos);
        tramas[0].Puerto.Should().Be(3);
        tramas[0].Comando.Should().Be(0);
    }

    [Fact]
    public void Codificar_NoDejaUnFendDentroDeLosDatos()
    {
        byte[] bytes = CodecKiss.Codificar(new byte[] { CodecKiss.Fend, CodecKiss.Fend }, 0, 0);

        bytes.Count(b => b == CodecKiss.Fend).Should().Be(2);
    }

    [Fact]
    public void Decodificar_ConTramaIncompleta_LaDescarta()
    {
        byte[] flujo = { CodecKiss.Fend, 0x00, 0x01, 0x02 };

        CodecKiss.Decodificar(flujo).Should().BeEmpty();
    }

    [Fact]
    public void Decodificar_ConVariasTramas_LasSepara()
    {
        byte[] flujo = CodecKiss.Codificar(new byte[] { 1 }).Concat(CodecKiss.Codificar(new byte[] { 2, 3 })).ToArray();

        CodecKiss.Decodificar(flujo).Select(t => t.Datos.Length).Should().Equal(1, 2);
    }

    [Fact]
    public void SimuladorTnc_DevuelveLaTramaDeDatosYCuentaLasProcesadas()
    {
        SimuladorTncKiss tnc = new();
        byte[] datos = { 0xAA, CodecKiss.Fesc, 0x55 };

        byte[] respuesta = tnc.Procesar(CodecKiss.Codificar(datos));

        CodecKiss.Decodificar(respuesta)[0].Datos.Should().Equal(datos);
        tnc.TramasProcesadas.Should().Be(1);
    }

    [Fact]
    public void SimuladorTnc_IgnoraLosComandosQueNoSonDatos()
    {
        SimuladorTncKiss tnc = new();

        tnc.Procesar(CodecKiss.Codificar(new byte[] { 0x10 }, 0, 1)).Should().BeEmpty();
    }

    [Fact]
    public async Task TncSimulado_BucleDevuelveLaMismaTrama()
    {
        TncKissSimulado tnc = new(new SimuladorTncKiss());
        byte[] trama = { 1, 2, CodecKiss.Fend, 4 };

        (await tnc.BucleAsync(trama, CancellationToken.None)).Should().Equal(trama);
        tnc.EsReal.Should().BeFalse();
    }

    [Fact]
    public async Task TncReal_ConPuertoCerrado_DevuelveUnErrorSinLanzar()
    {
        TncKissTcp tnc = new("127.0.0.1", 1);

        string? error = await tnc.EscucharAsync(TimeSpan.FromMilliseconds(100), new RelojReal(), CancellationToken.None);

        error.Should().NotBeNull();
        tnc.EsReal.Should().BeTrue();
        (await tnc.BucleAsync(new byte[] { 1 }, CancellationToken.None)).Should().BeNull("un TNC real nunca recibe tramas de prueba");
    }
}
