using FluentAssertions;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Ft4;
using RadioAficionado.Nativo.ModosDigitales.Ft8;
using RadioAficionado.Nativo.ModosDigitales.Jt65;
using RadioAficionado.Nativo.ModosDigitales.Multiflujo;
using RadioAficionado.Nativo.ModosDigitales.Sintetico;

namespace RadioAficionado.Infraestructura.Tests.Calidad;

/// <summary>Codificador de tonos falso: tonos deterministas a partir del texto (sin WSJT-X).</summary>
internal sealed class CodificadorFalso : ICodificadorTonos
{
    public EstadoDisponibilidad Disponibilidad { get; set; } = EstadoDisponibilidad.Si;

    public int Llamadas { get; private set; }

    public Task<IReadOnlyList<int>?> CodificarAsync(ModoOperacion modo, string mensaje, CancellationToken ct = default)
    {
        Llamadas++;
        int semilla = mensaje.Aggregate(17, (a, c) => unchecked((a * 31) + c));
        AleatorioDeterminista azar = new(semilla);
        IReadOnlyList<int>? tonos = Enumerable.Range(0, 79).Select(_ => azar.Siguiente(0, 8)).ToList();
        return Task.FromResult<IReadOnlyList<int>?>(tonos);
    }
}

/// <summary>Generador de material sintetico, sintetizador de FT8 y canales de decodificacion (multiflujo).</summary>
public sealed class SinteticoYMultiflujoTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-sint-" + Guid.NewGuid().ToString("N"));

    public SinteticoYMultiflujoTests() => Directory.CreateDirectory(_carpeta);

    public void Dispose() => Directory.Delete(_carpeta, true);

    private static double Goertzel(double[] x, double f, int tasa)
    {
        double k = 2 * Math.Cos(2 * Math.PI * f / tasa);
        double s1 = 0;
        double s2 = 0;
        foreach (double v in x)
        {
            double s0 = v + (k * s1) - s2;
            s2 = s1;
            s1 = s0;
        }

        return (s1 * s1) + (s2 * s2) - (k * s1 * s2);
    }

    // ---------------------------------------------------------------- sintetizador

    [Fact]
    public void Erf_ValoresConocidos()
    {
        // Act & Assert
        SintetizadorFt8.Erf(0).Should().BeApproximately(0, 1e-7);
        SintetizadorFt8.Erf(1).Should().BeApproximately(0.8427007929, 2e-7);
        SintetizadorFt8.Erf(-1).Should().BeApproximately(-0.8427007929, 2e-7);
        SintetizadorFt8.Erf(3).Should().BeApproximately(0.9999779095, 2e-7);
    }

    [Fact]
    public void Generar_TodosLosTonosA3_LaEnergiaEstaEnLaFrecuenciaEsperada()
    {
        // Arrange
        int[] tonos = Enumerable.Repeat(3, 79).ToArray();

        // Act
        double[] senal = SintetizadorFt8.Generar(tonos, 1000, 1000);
        double[] centro = senal.Skip(1920 * 10).Take(1920 * 40).ToArray();

        // Assert
        senal.Should().HaveCount(79 * 1920);
        double esperada = 1000 + (3 * 6.25);
        Goertzel(centro, esperada, 12000).Should().BeGreaterThan(Goertzel(centro, esperada + 6.25, 12000) * 20);
        Goertzel(centro, esperada, 12000).Should().BeGreaterThan(Goertzel(centro, esperada - 6.25, 12000) * 20);
    }

    [Fact]
    public void Generar_AmplitudDePico_EsLaPedida()
    {
        // Act
        double[] senal = SintetizadorFt8.Generar(Enumerable.Repeat(0, 79).ToArray(), 1500, 500);

        // Assert
        senal.Max().Should().BeApproximately(500, 5);
    }

    [Fact]
    public void Generar_ConUnNumeroDeTonosIncorrecto_Lanza()
    {
        // Act
        Action accion = () => SintetizadorFt8.Generar(new[] { 1, 2, 3 }, 1000, 100);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AmplitudParaSnr_ConLaConvencionDeWsjtx_DaLaSnrPedidaEnDosMilQuinientosHertz()
    {
        // Arrange: potencia de senal A^2/2 frente a potencia de ruido en 2500 Hz (sigma^2 * 2500/6000).
        foreach (double snr in new[] { -26.0, -20.0, -10.0, 0.0 })
        {
            // Act
            double amplitud = GeneradorMaterialSintetico.AmplitudParaSnr(snr);
            double potenciaSenal = amplitud * amplitud / 2.0;
            double potenciaRuido2500 = GeneradorMaterialSintetico.SigmaRuido * GeneradorMaterialSintetico.SigmaRuido * 2500.0 / 6000.0;

            // Assert
            (10 * Math.Log10(potenciaSenal / potenciaRuido2500)).Should().BeApproximately(snr, 1e-9);
        }
    }

    // ---------------------------------------------------------------- generador

    [Fact]
    public async Task Generar_MismaSemilla_ProduceLosMismosWavByteAByte()
    {
        // Arrange
        CodificadorFalso codificador = new();
        ConfiguracionSintetico cfg = new(ModoOperacion.FT8, -22, -20, 2, 2, 1, 99);
        string a = Path.Combine(_carpeta, "a");
        string b = Path.Combine(_carpeta, "b");

        // Act
        IReadOnlyList<CasoSintetico> ca = await new GeneradorMaterialSintetico(codificador).GenerarAsync(cfg, a);
        IReadOnlyList<CasoSintetico> cb = await new GeneradorMaterialSintetico(new CodificadorFalso()).GenerarAsync(cfg, b);

        // Assert
        ca.Should().HaveCount(4);
        for (int i = 0; i < ca.Count; i++)
        {
            File.ReadAllBytes(ca[i].RutaWav).Should().Equal(File.ReadAllBytes(cb[i].RutaWav));
            ca[i].Senales.Should().BeEquivalentTo(cb[i].Senales);
        }
    }

    [Fact]
    public async Task Generar_ConPrecargaDeTonos_EsIdenticoAPedirlosUnoAUno()
    {
        // Arrange
        ConfiguracionSintetico cfg = new(ModoOperacion.FT8, -22, -20, 2, 2, 5, 31);

        // Act
        IReadOnlyList<CasoSintetico> con = await new GeneradorMaterialSintetico(new CodificadorFalso()) { Precarga = true }.GenerarAsync(cfg, Path.Combine(_carpeta, "con"));
        IReadOnlyList<CasoSintetico> sin = await new GeneradorMaterialSintetico(new CodificadorFalso()) { Precarga = false }.GenerarAsync(cfg, Path.Combine(_carpeta, "sin"));

        // Assert
        con.Should().HaveCount(sin.Count);
        for (int i = 0; i < con.Count; i++)
        {
            File.ReadAllBytes(con[i].RutaWav).Should().Equal(File.ReadAllBytes(sin[i].RutaWav));
            con[i].Senales.Should().BeEquivalentTo(sin[i].Senales);
        }
    }

    [Fact]
    public async Task Generar_ConPrecarga_PideLosTonosEnParalelo()
    {
        // Arrange
        CodificadorLento codificador = new();

        // Act
        await new GeneradorMaterialSintetico(codificador).GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -20, -20, 1, 12, 1, 6), _carpeta);

        // Assert
        codificador.MaximoSimultaneos.Should().BeGreaterThan(1);
        codificador.MaximoSimultaneos.Should().BeLessThanOrEqualTo(GeneradorMaterialSintetico.ParalelismoPrecarga);
    }

    private sealed class CodificadorLento : ICodificadorTonos
    {
        private int _simultaneos;

        public int MaximoSimultaneos { get; private set; }

        public EstadoDisponibilidad Disponibilidad => EstadoDisponibilidad.Si;

        public async Task<IReadOnlyList<int>?> CodificarAsync(ModoOperacion modo, string mensaje, CancellationToken ct = default)
        {
            int ahora = Interlocked.Increment(ref _simultaneos);
            lock (this)
            {
                MaximoSimultaneos = Math.Max(MaximoSimultaneos, ahora);
            }

            await Task.Delay(40, ct);
            Interlocked.Decrement(ref _simultaneos);
            AleatorioDeterminista azar = new(mensaje.GetHashCode(StringComparison.Ordinal));
            return Enumerable.Range(0, 79).Select(_ => azar.Siguiente(0, 8)).ToList();
        }
    }

    [Fact]
    public async Task Generar_SemillaDistinta_CambiaElMaterial()
    {
        // Act
        IReadOnlyList<CasoSintetico> a = await new GeneradorMaterialSintetico(new CodificadorFalso()).GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -20, -20, 1, 1, 1, 1), Path.Combine(_carpeta, "a"));
        IReadOnlyList<CasoSintetico> b = await new GeneradorMaterialSintetico(new CodificadorFalso()).GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -20, -20, 1, 1, 1, 2), Path.Combine(_carpeta, "b"));

        // Assert
        File.ReadAllBytes(a[0].RutaWav).Should().NotEqual(File.ReadAllBytes(b[0].RutaWav));
    }

    [Fact]
    public async Task Generar_CadaSenalLlevaSuVerdad_YElWavTieneFormatoWsjtx()
    {
        // Act
        IReadOnlyList<CasoSintetico> casos = await new GeneradorMaterialSintetico(new CodificadorFalso())
            .GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -24, -22, 1, 3, 5, 5), _carpeta);

        // Assert
        casos.Should().HaveCount(9);
        foreach (CasoSintetico caso in casos)
        {
            caso.Senales.Should().HaveCount(5);
            caso.Senales.Should().OnlyContain(s => s.FrecuenciaHz >= 200 && s.FrecuenciaHz <= 3000 && s.DeltaTiempo >= -0.5 && s.DeltaTiempo <= 1.0 && s.SnrDb == caso.SnrDb);
            caso.Senales.Select(s => s.FrecuenciaHz).Distinct().Should().HaveCount(5);
            AudioWav audio = FormatoWav.Leer(caso.RutaWav);
            audio.TasaHz.Should().Be(12000);
            audio.Muestras.Length.Should().Be(180000);
            Path.GetFileNameWithoutExtension(caso.RutaWav).Should().MatchRegex(@"^\d{6}_\d{6}$");
        }

        casos.Select(c => c.IdPeriodo).Distinct().Should().HaveCount(casos.Count, "cada periodo tiene un nombre unico");
    }

    [Fact]
    public async Task Generar_MensajesSonEstandarYValidos()
    {
        // Act
        IReadOnlyList<CasoSintetico> casos = await new GeneradorMaterialSintetico(new CodificadorFalso())
            .GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -20, -20, 1, 30, 1, 3), _carpeta);

        // Assert
        casos.SelectMany(c => c.Senales).Should().OnlyContain(s => RadioAficionado.Aplicacion.Calidad.ClasificadorExtras.EsPlausible(s.Texto) && s.Texto.Length <= 22);
    }

    [Fact]
    public async Task Generar_RuidoBlanco_TieneLaDesviacionCalibrada()
    {
        // Act: SNR muy bajo, la senal casi no aporta potencia.
        IReadOnlyList<CasoSintetico> casos = await new GeneradorMaterialSintetico(new CodificadorFalso())
            .GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -40, -40, 1, 1, 1, 8), _carpeta);
        AudioWav audio = FormatoWav.Leer(casos[0].RutaWav);
        double media = audio.Muestras.Average(m => (double)m);
        double sigma = Math.Sqrt(audio.Muestras.Average(m => Math.Pow(m - media, 2)));

        // Assert
        sigma.Should().BeApproximately(GeneradorMaterialSintetico.SigmaRuido, 25);
    }

    [Fact]
    public void Disponibilidad_SinCodificadorOModoDistintoDeFt8_NoDisponible()
    {
        // Arrange
        CodificadorFalso sin = new() { Disponibilidad = EstadoDisponibilidad.No("wsjtx_no_instalado") };

        // Act & Assert
        new GeneradorMaterialSintetico(sin).Disponibilidad(ModoOperacion.FT8).Motivo.Should().Be("wsjtx_no_instalado");
        new GeneradorMaterialSintetico(new CodificadorFalso()).Disponibilidad(ModoOperacion.FT4).Motivo.Should().Be("sin_codificador_para_el_modo");
        new GeneradorMaterialSintetico(new CodificadorFalso()).Disponibilidad(ModoOperacion.FT8).Disponible.Should().BeTrue();
    }

    [Fact]
    public async Task Generar_SinDisponibilidad_Lanza()
    {
        // Arrange
        GeneradorMaterialSintetico g = new(new CodificadorFalso { Disponibilidad = EstadoDisponibilidad.No("x") });

        // Act
        Func<Task> accion = () => g.GenerarAsync(new ConfiguracionSintetico(), _carpeta);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Generar_ReutilizaLosTonosDeMensajesRepetidos()
    {
        // Arrange
        CodificadorFalso codificador = new();

        // Act
        await new GeneradorMaterialSintetico(codificador).GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -20, -20, 1, 40, 1, 4), _carpeta);

        // Assert
        codificador.Llamadas.Should().BeLessThanOrEqualTo(40);
    }

    // ---------------------------------------------------------------- decodificadores autodescritos

    [Fact]
    public void DecodificadorFt8Ft4_SinBibliotecaNativa_DeclaranNoDisponibleConMotivo()
    {
        // Arrange
        bool hayBiblioteca = Ft8Nativo.EstaDisponible();
        DecodificadorFt8 ft8 = new(Serilog.Core.Logger.None);
        DecodificadorFt4 ft4 = new(Serilog.Core.Logger.None);

        // Act & Assert
        ft8.Capacidad.Should().Be(hayBiblioteca ? CapacidadDecodificacion.MensajesCompletos : CapacidadDecodificacion.NoDisponible);
        ft4.Capacidad.Should().Be(ft8.Capacidad);
        ft8.MotivoCapacidad.Should().Be(hayBiblioteca ? null : "biblioteca_nativa_ausente");
    }

    [Fact]
    public void DecodificadoresDeSimbolos_DeclaranSoloSimbolos()
    {
        // Arrange
        DecodificadorJt65 jt65 = new();

        // Act & Assert
        jt65.Capacidad.Should().Be(CapacidadDecodificacion.SoloSimbolos);
        jt65.MotivoCapacidad.Should().Be("decodifica_solo_simbolos");
    }

    // ---------------------------------------------------------------- canales de decodificacion

    private sealed class DecodificadorProbe : IDecodificadorDigital
    {
        private readonly int _milisegundos;
        private readonly bool _falla;

        public DecodificadorProbe(string etiqueta, int milisegundos = 0, bool falla = false)
        {
            Etiqueta = etiqueta;
            _milisegundos = milisegundos;
            _falla = falla;
        }

        public string Etiqueta { get; }

        public int Procesados { get; private set; }

        public ModoOperacion Modo => ModoOperacion.FT8;

        public IReadOnlyList<SubModoOperacion> SubModosSoportados { get; } = Array.Empty<SubModoOperacion>();

        public bool EstaActivo { get; private set; }

        public int TasaDeMuestreoRequeridaHz => 12000;

        public event EventHandler<MensajeDecodificado>? MensajeDecodificadoRecibido;

        public Task IniciarAsync(CancellationToken ct = default)
        {
            EstaActivo = true;
            return Task.CompletedTask;
        }

        public Task DetenerAsync(CancellationToken ct = default)
        {
            EstaActivo = false;
            return Task.CompletedTask;
        }

        public async Task<IReadOnlyList<MensajeDecodificado>> ProcesarAudioAsync(MuestraAudio muestra, CancellationToken ct = default)
        {
            if (_falla)
            {
                throw new InvalidOperationException("fallo simulado");
            }

            if (_milisegundos > 0)
            {
                await Task.Delay(_milisegundos, ct).ConfigureAwait(false);
            }

            Procesados++;
            MensajeDecodificado m = new(muestra.MarcaDeTiempo, 500 + Procesados, -10, 0.1, ModoOperacion.FT8, $"{Etiqueta} {Procesados}");
            MensajeDecodificadoRecibido?.Invoke(this, m);
            return new[] { m };
        }

        public void Dispose()
        {
        }
    }

    private static MuestraAudio Bloque() => new(new short[6000], 12000, DateTimeOffset.UtcNow);

    private static async Task Esperar(Func<bool> condicion, int milisegundos = 5000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (!condicion() && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Canal_CuatroFlujosSimultaneos_NingunoPierdeBloquesYCadaUnoTieneSuEstado()
    {
        // Arrange
        List<DecodificadorProbe> decodificadores = Enumerable.Range(0, 4).Select(i => new DecodificadorProbe("F" + i, 5)).ToList();
        // Cola mayor que los 40 bloques enviados: la prueba comprueba la independencia de los flujos, no el descarte (que tiene su propia prueba).
        List<CanalDecodificacion> canales = decodificadores.Select((d, i) => new CanalDecodificacion("flujo" + i, d, i, capacidadCola: 64)).ToList();
        Dictionary<string, List<string>> mensajes = canales.ToDictionary(c => c.Id, _ => new List<string>());
        foreach (CanalDecodificacion c in canales)
        {
            c.MensajeRecibido += (_, m) =>
            {
                lock (mensajes)
                {
                    mensajes[c.Id].Add(m.Texto);
                }
            };
            await c.IniciarAsync();
        }

        // Act: 40 bloques por flujo, alimentados desde cuatro hilos a la vez.
        await Task.WhenAll(canales.Select(c => Task.Run(() =>
        {
            for (int i = 0; i < 40; i++)
            {
                c.Encolar(Bloque());
                Thread.Sleep(2);
            }
        })));
        await Esperar(() => canales.All(c => c.Estadisticas().BloquesProcesados == 40));

        // Assert
        foreach (CanalDecodificacion c in canales)
        {
            EstadisticasCanal e = c.Estadisticas();
            e.BloquesProcesados.Should().Be(40);
            e.BloquesSaltados.Should().Be(0);
            e.Mensajes.Should().Be(40);
            string prefijo = "F" + c.Id[^1];
            mensajes[c.Id].Should().OnlyContain(t => t.StartsWith(prefijo, StringComparison.Ordinal), "ningun flujo recibe mensajes de otro");
        }

        foreach (CanalDecodificacion c in canales)
        {
            await c.DisposeAsync();
        }
    }

    [Fact]
    public async Task Canal_DecodificadorLento_DescartaBloquesAntiguosYLosCuenta()
    {
        // Arrange
        DecodificadorProbe lento = new("L", 80);
        await using CanalDecodificacion canal = new("lento", lento, 1, capacidadCola: 2);
        await canal.IniciarAsync();

        // Act
        for (int i = 0; i < 30; i++)
        {
            canal.Encolar(Bloque());
        }

        await Task.Delay(500);

        // Assert
        canal.Estadisticas().BloquesSaltados.Should().BeGreaterThan(10);
    }

    [Fact]
    public async Task Canal_FalloDelDecodificador_SeCuentaYElCanalSigueVivo()
    {
        // Arrange
        await using CanalDecodificacion canal = new("malo", new DecodificadorProbe("M", 0, true), 1);
        await canal.IniciarAsync();

        // Act
        for (int i = 0; i < 5; i++)
        {
            canal.Encolar(Bloque());
        }

        await Esperar(() => canal.Estadisticas().BloquesProcesados == 5);

        // Assert
        canal.Estadisticas().Errores.Should().Be(5);
        canal.Estadisticas().BloquesProcesados.Should().Be(5);
    }

    [Fact]
    public async Task Canal_Subbanda_DescartaLosMensajesFueraDeSuRango()
    {
        // Arrange
        DecodificadorProbe d = new("S");
        await using CanalDecodificacion canal = new("banda", d, 1, desdeHz: 502, hastaHz: 503);
        List<int> frecuencias = new();
        canal.MensajeRecibido += (_, m) => frecuencias.Add(m.FrecuenciaAudioHz);
        await canal.IniciarAsync();

        // Act
        for (int i = 0; i < 6; i++)
        {
            canal.Encolar(Bloque());
        }

        await Esperar(() => canal.Estadisticas().BloquesProcesados == 6);

        // Assert
        frecuencias.Should().BeEquivalentTo(new[] { 502, 503 });
    }

    [Fact]
    public async Task Canal_Profundidad_SeAplicaAlDecodificadorYSeAcota()
    {
        // Arrange
        int aplicada = 0;
        await using CanalDecodificacion canal = new("p", new DecodificadorProbe("P"), 1, aplicarProfundidad: p => aplicada = p);

        // Act
        canal.EstablecerProfundidad(9);

        // Assert
        canal.Profundidad.Should().Be(3);
        aplicada.Should().Be(3);
    }

    [Fact]
    public async Task Canal_AlLiberarse_DetieneElDecodificador()
    {
        // Arrange
        DecodificadorProbe d = new("D");
        CanalDecodificacion canal = new("x", d, 1);
        await canal.IniciarAsync();
        d.EstaActivo.Should().BeTrue();

        // Act
        await canal.DisposeAsync();

        // Assert
        d.EstaActivo.Should().BeFalse();
    }
}
