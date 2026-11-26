using FluentAssertions;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Tests.Calidad;

/// <summary>Dobles de prueba del banco: decodificador, registro, motor externo, historial y generador.</summary>
internal static class DoblesBanco
{
    public sealed class DecodificadorFalso : IDecodificadorDigital, IDecodificadorAutodescrito
    {
        private readonly Func<IReadOnlyList<MensajeDecodificado>> _resultado;
        private int _bloques;

        public DecodificadorFalso(ModoOperacion modo, CapacidadDecodificacion capacidad, string? motivo, Func<IReadOnlyList<MensajeDecodificado>>? resultado = null)
        {
            Modo = modo;
            Capacidad = capacidad;
            MotivoCapacidad = motivo;
            _resultado = resultado ?? (() => Array.Empty<MensajeDecodificado>());
        }

        public ModoOperacion Modo { get; }

        public IReadOnlyList<SubModoOperacion> SubModosSoportados { get; } = Array.Empty<SubModoOperacion>();

        public bool EstaActivo { get; private set; }

        public int TasaDeMuestreoRequeridaHz => 12000;

        public CapacidadDecodificacion Capacidad { get; }

        public string? MotivoCapacidad { get; }

        public event EventHandler<MensajeDecodificado>? MensajeDecodificadoRecibido;

        public Task IniciarAsync(CancellationToken ct = default)
        {
            EstaActivo = true;
            _bloques = 0;
            return Task.CompletedTask;
        }

        public Task DetenerAsync(CancellationToken ct = default)
        {
            EstaActivo = false;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<MensajeDecodificado>> ProcesarAudioAsync(MuestraAudio muestra, CancellationToken ct = default)
        {
            _bloques++;

            // Entrega los mensajes al llegar al ultimo bloque de 15 s (30 bloques de 0,5 s).
            if (_bloques == 30)
            {
                IReadOnlyList<MensajeDecodificado> lista = _resultado();
                foreach (MensajeDecodificado m in lista)
                {
                    MensajeDecodificadoRecibido?.Invoke(this, m);
                }

                return Task.FromResult(lista);
            }

            return Task.FromResult<IReadOnlyList<MensajeDecodificado>>(Array.Empty<MensajeDecodificado>());
        }

        public void Dispose()
        {
        }
    }

    public sealed class RegistroFalso : IRegistroDecodificadores
    {
        private readonly List<IDecodificadorDigital> _lista;

        public RegistroFalso(params IDecodificadorDigital[] decodificadores) => _lista = decodificadores.ToList();

        public IReadOnlyList<IDecodificadorDigital> ObtenerTodos() => _lista;

        public IDecodificadorDigital? ObtenerPorModo(ModoOperacion modo) => _lista.FirstOrDefault(d => d.Modo == modo);

        public void Registrar(IDecodificadorDigital decodificador) => _lista.Add(decodificador);

        public IReadOnlyList<ModoOperacion> ObtenerModosDisponibles() => _lista.Select(d => d.Modo).ToList();
    }

    public sealed class MotorFalso : IMotorDecodificacionExterno
    {
        public Func<string, ResultadoMotorExterno> Respuesta { get; set; } = _ => new ResultadoMotorExterno(Array.Empty<MensajeReferencia>(), false, null, 0.01);

        public EstadoDisponibilidad Disponibilidad { get; set; } = EstadoDisponibilidad.Si;

        public string? VersionDetectada { get; set; } = "9.9.9";

        public IReadOnlyList<ModoOperacion> ModosSoportados { get; set; } = new[] { ModoOperacion.FT8 };

        public Task<ResultadoMotorExterno> DecodificarAsync(string rutaWav, ModoOperacion modo, int profundidad, CancellationToken ct = default) =>
            Task.FromResult(Respuesta(Path.GetFileNameWithoutExtension(rutaWav)));
    }

    public sealed class HistorialFalso : IAlmacenHistorialWsjtx
    {
        public List<LineaHistorial> Lineas { get; } = new();

        public Task<(int Nuevas, int Duplicadas)> AgregarAsync(IReadOnlyList<LineaHistorial> lineas, CancellationToken ct = default)
        {
            Lineas.AddRange(lineas);
            return Task.FromResult((lineas.Count, 0));
        }

        public Task<IReadOnlyList<DiaHistorial>> ListarDiasAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DiaHistorial>>(Array.Empty<DiaHistorial>());

        public Task<IReadOnlyList<LineaHistorial>> ConsultarDiaAsync(DateOnly dia, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<LineaHistorial>>(Lineas);

        public Task<IReadOnlyList<LineaHistorial>> ConsultarRxPorModoAsync(string modo, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LineaHistorial>>(Lineas.Where(l => l.Direccion == DireccionHistorial.Rx && l.Modo == modo).ToList());
    }

    public sealed class GeneradorFalso : IGeneradorMaterialSintetico
    {
        public EstadoDisponibilidad Estado { get; set; } = EstadoDisponibilidad.Si;

        public EstadoDisponibilidad Disponibilidad(ModoOperacion modo) => Estado;

        public Task<IReadOnlyList<CasoSintetico>> GenerarAsync(ConfiguracionSintetico configuracion, string carpetaDestino, CancellationToken ct = default)
        {
            Directory.CreateDirectory(carpetaDestino);
            List<CasoSintetico> casos = new();
            int indice = 0;
            for (int snr = configuracion.SnrMinimo; snr <= configuracion.SnrMaximo; snr += configuracion.Paso)
            {
                for (int c = 0; c < configuracion.CasosPorNivel; c++)
                {
                    string id = $"251101_{indice / 4:D2}{indice % 4 * 15:D2}00";
                    string ruta = Path.Combine(carpetaDestino, id + ".wav");
                    FormatoWav.Escribir(ruta, new short[12000 * 15], 12000);
                    casos.Add(new CasoSintetico(ruta, id, configuracion.Modo, snr, configuracion.Densidad, new[] { new SenalSintetica("CQ K1ABC FN42", 1000 + (indice * 7), 0.2, snr) }));
                    indice++;
                }
            }

            return Task.FromResult<IReadOnlyList<CasoSintetico>>(casos);
        }
    }

    public static MensajeDecodificado Decodificado(string texto, int hz, int snr = -10) => new(DateTimeOffset.UtcNow, hz, snr, 0.1, ModoOperacion.FT8, texto);

    public static string CarpetaTemporal()
    {
        string carpeta = Path.Combine(Path.GetTempPath(), "ra-test-banco-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        return carpeta;
    }

    public static short[] AudioConSenal(int segundos = 15)
    {
        short[] datos = new short[12000 * segundos];
        for (int i = 0; i < datos.Length; i++)
        {
            datos[i] = (short)(1000 * Math.Sin(2 * Math.PI * 1000 * i / 12000.0) + 1);
        }

        return datos;
    }

    public static LineaHistorial Linea(string periodo, string texto, int hz, int snr = -8) =>
        new(periodo, 14.074, DireccionHistorial.Rx, "FT8", snr, 0.1, hz, texto, null);
}

/// <summary>El banco de pruebas: honestidad de estados, determinismo, material omitido y fallos del motor externo.</summary>
public sealed class BancoDePruebasTests : IDisposable
{
    private readonly string _carpeta = DoblesBanco.CarpetaTemporal();

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private static ConfiguracionMedicion Config(string? carpetaWav, bool sintetico = false, int casos = 2) =>
        new("prueba", carpetaWav, sintetico, new ConfiguracionSintetico(ModoOperacion.FT8, -24, -20, 2, casos, 1, 7), new[] { 1 }, new[] { ModoOperacion.FT8 }, true, 300, 3, 2);

    private string CrearWav(string id, bool truncado = false, int tasa = 12000)
    {
        string ruta = Path.Combine(_carpeta, id + ".wav");
        short[] datos = DoblesBanco.AudioConSenal();
        if (truncado)
        {
            Array.Clear(datos, 12000, datos.Length - 12000);
        }

        FormatoWav.Escribir(ruta, datos, tasa);
        return ruta;
    }

    [Fact]
    public async Task Medir_DecodificadorSinBibliotecaNativa_SeMarcaNoDisponibleYNoCuentaComoCero()
    {
        // Arrange
        CrearWav("251012_173230");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        DoblesBanco.DecodificadorFalso propio = new(ModoOperacion.FT8, CapacidadDecodificacion.NoDisponible, "biblioteca_nativa_ausente");
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(propio), null, null, historial);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta));

        // Assert
        ResumenModo fila = r.Informe.Modos.Single(m => m.Fuente == FuentesMedicion.Propio);
        fila.Estado.Should().Be(EstadosMedicion.NoDisponible);
        fila.Motivo.Should().Be("biblioteca_nativa_ausente");
        fila.Recuperacion.Should().BeNull("no disponible nunca es una recuperacion del 0 %");
    }

    [Fact]
    public async Task Medir_DecodificadorSoloSimbolos_SeMarcaSoloSimbolos()
    {
        // Arrange
        CrearWav("251012_173230");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        DoblesBanco.DecodificadorFalso propio = new(ModoOperacion.FT8, CapacidadDecodificacion.SoloSimbolos, "decodifica_solo_simbolos");
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(propio), null, null, historial);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta));

        // Assert
        r.Informe.Modos.Single(m => m.Fuente == FuentesMedicion.Propio).Estado.Should().Be(EstadosMedicion.SoloSimbolos);
    }

    [Fact]
    public async Task Medir_PropioYExterno_CalculaRecuperacionPerdidosYExtras()
    {
        // Arrange
        CrearWav("251012_173230");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "K1ABC W9XYZ -10", 1200));
        DoblesBanco.DecodificadorFalso propio = new(ModoOperacion.FT8, CapacidadDecodificacion.MensajesCompletos, null,
            () => new[] { DoblesBanco.Decodificado("CQ DL1ABC JO31", 801), DoblesBanco.Decodificado("QRM QRM QRM", 2000) });
        DoblesBanco.MotorFalso motor = new()
        {
            Respuesta = id => new ResultadoMotorExterno(new[]
            {
                new MensajeReferencia(id, ModoOperacion.FT8, "CQ DL1ABC JO31", 800, -8, 0.1, "jt9"),
                new MensajeReferencia(id, ModoOperacion.FT8, "K1ABC W9XYZ -10", 1200, -8, 0.1, "jt9")
            }, false, null, 0.5)
        };
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(propio), motor, null, historial);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta));

        // Assert
        ResumenModo p = r.Informe.Modos.Single(m => m.Fuente == FuentesMedicion.Propio && m.TipoReferencia == TiposReferencia.Historial);
        p.Estado.Should().Be(EstadosMedicion.Medido);
        p.Referencia.Should().Be(2);
        p.Coincidentes.Should().Be(1);
        p.Perdidos.Should().Be(1);
        p.Extras.Should().Be(1);
        p.ExtrasSospechosos.Should().Be(1);
        p.Recuperacion.Should().Be(0.5);
        ResumenModo e = r.Informe.Modos.Single(m => m.Fuente == FuentesMedicion.Externo);
        e.Recuperacion.Should().Be(1.0);
        r.Informe.Modos.Should().Contain(m => m.Fuente == FuentesMedicion.Propio && m.TipoReferencia == TiposReferencia.Viva);
    }

    [Fact]
    public async Task Medir_DosEjecucionesSobreElMismoMaterial_TienenLaMismaHuellaFuncional()
    {
        // Arrange
        CrearWav("251012_173230");
        CrearWav("251012_173245");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        historial.Lineas.Add(DoblesBanco.Linea("251012_173245", "K1ABC W9XYZ -10", 1200));
        DoblesBanco.MotorFalso motor = new()
        {
            Respuesta = id => new ResultadoMotorExterno(new[] { new MensajeReferencia(id, ModoOperacion.FT8, "CQ DL1ABC JO31", 800, -8, 0.1, "jt9") }, false, null, Random.Shared.NextDouble())
        };
        DoblesBanco.DecodificadorFalso propio = new(ModoOperacion.FT8, CapacidadDecodificacion.NoDisponible, "biblioteca_nativa_ausente");

        // Act
        ResultadoBanco a = await new BancoDePruebas(new DoblesBanco.RegistroFalso(propio), motor, null, historial).MedirAsync(Config(_carpeta));
        await Task.Delay(1100);
        ResultadoBanco b = await new BancoDePruebas(new DoblesBanco.RegistroFalso(propio), motor, null, historial).MedirAsync(Config(_carpeta));

        // Assert
        a.Informe.HuellaFuncional().Should().Be(b.Informe.HuellaFuncional());
        a.Informe.Id.Should().NotBe(b.Informe.Id, "el identificador lleva la fecha y no cuenta como funcional");
        a.Informe.Costes.Should().NotBeEquivalentTo(b.Informe.Costes, "el coste depende de la maquina y se guarda aparte");
    }

    [Fact]
    public async Task Medir_WavTruncadoOSinWavOTasaDistinta_SeOmitenConMotivoYNoInvalidanElInforme()
    {
        // Arrange
        CrearWav("251012_173230");
        CrearWav("251012_173245", truncado: true);
        CrearWav("251012_173300", tasa: 8000);
        DoblesBanco.HistorialFalso historial = new();
        foreach (string id in new[] { "251012_173230", "251012_173245", "251012_173300", "251012_173315" })
        {
            historial.Lineas.Add(DoblesBanco.Linea(id, "CQ DL1ABC JO31", 800));
        }

        DoblesBanco.MotorFalso motor = new()
        {
            Respuesta = id => new ResultadoMotorExterno(new[] { new MensajeReferencia(id, ModoOperacion.FT8, "CQ DL1ABC JO31", 800, -8, 0.1, "jt9") }, false, null, 0.1)
        };
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), motor, null, historial);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta));

        // Assert
        r.Informe.Omitidos.Select(o => o.Motivo).Should().BeEquivalentTo(new[] { "wav_truncado", "tasa_no_esperada", "sin_wav" });
        r.Informe.Modos.Single(m => m.Fuente == FuentesMedicion.Externo).Periodos.Should().Be(1);
        r.Manifiesto.Should().ContainSingle().Which.Sha256.Should().HaveLength(64);
    }

    [Fact]
    public async Task Medir_MotorExternoFalla_SeAvisaYElPeriodoNoSeCuentaComoDecodificado()
    {
        // Arrange
        CrearWav("251012_173230");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        DoblesBanco.MotorFalso motor = new() { Respuesta = _ => new ResultadoMotorExterno(Array.Empty<MensajeReferencia>(), true, "tiempo_agotado", 90) };
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), motor, null, historial);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta));

        // Assert
        r.Informe.Avisos.Should().Contain(a => a.StartsWith("motor_externo_fallo:251012_173230:tiempo_agotado", StringComparison.Ordinal));
        r.Informe.Avisos.Should().Contain("motor_externo_fallos:FT8:1");
    }

    [Fact]
    public async Task Medir_SinMotorExterno_ElExternoSeMarcaNoDisponibleConMotivo()
    {
        // Arrange
        CrearWav("251012_173230");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        DoblesBanco.MotorFalso motor = new() { Disponibilidad = EstadoDisponibilidad.No("wsjtx_no_instalado") };
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), motor, null, historial);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta));

        // Assert
        ResumenModo e = r.Informe.Modos.Single(m => m.Fuente == FuentesMedicion.Externo);
        e.Estado.Should().Be(EstadosMedicion.NoDisponible);
        e.Motivo.Should().Be("wsjtx_no_instalado");
    }

    [Fact]
    public async Task Medir_ModoSinHistorialDeRecepcion_EsSinReferencia()
    {
        // Arrange
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), null, null, new DoblesBanco.HistorialFalso());

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta));

        // Assert
        r.Informe.Modos.Should().OnlyContain(m => m.Estado == EstadosMedicion.SinReferencia);
    }

    [Fact]
    public async Task Medir_Sintetico_ObtieneCurvaDeSensibilidadConVerdadConocida()
    {
        // Arrange: el motor falso decodifica solo las senales con SNR >= -22.
        DoblesBanco.GeneradorFalso generador = new();
        DoblesBanco.MotorFalso motor = new();
        ConfiguracionMedicion cfg = Config(null, sintetico: true, casos: 4) with { CarpetaTrabajo = _carpeta };
        Dictionary<string, double> snrPorId = new();
        IReadOnlyList<CasoSintetico> casosPrevios = await generador.GenerarAsync(cfg.Sintetico, Path.Combine(_carpeta, "previo"));
        foreach (CasoSintetico c in casosPrevios)
        {
            snrPorId[c.IdPeriodo] = c.SnrDb;
        }

        motor.Respuesta = id => snrPorId.TryGetValue(id, out double snr) && snr >= -22
            ? new ResultadoMotorExterno(new[] { new MensajeReferencia(id, ModoOperacion.FT8, "CQ K1ABC FN42", 1000 + (Array.IndexOf(snrPorId.Keys.ToArray(), id) * 7), (int)snr, 0.2, "jt9") }, false, null, 0.1)
            : new ResultadoMotorExterno(Array.Empty<MensajeReferencia>(), false, null, 0.1);
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), motor, generador, null);

        // Act
        ResultadoBanco r = await banco.MedirAsync(cfg);

        // Assert
        CurvaModo curva = r.Informe.Curvas.Single(c => c.Fuente == FuentesMedicion.Externo);
        curva.Puntos.Should().HaveCount(3);
        curva.Puntos.Single(p => p.SnrDb == -24).Probabilidad.Should().Be(0);
        curva.Puntos.Single(p => p.SnrDb == -20).Probabilidad.Should().Be(1);
        curva.Umbral50.Should().NotBeNull();
        Directory.GetDirectories(_carpeta, "ra-calidad-*").Should().BeEmpty("el material sintetico temporal se borra siempre");
    }

    [Fact]
    public async Task Medir_GeneradorNoDisponible_SeMarcaNoDisponibleConElMotivoDelGenerador()
    {
        // Arrange
        DoblesBanco.GeneradorFalso generador = new() { Estado = EstadoDisponibilidad.No("wsjtx_no_instalado") };
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), null, generador, null);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(null, sintetico: true));

        // Assert
        r.Informe.Modos.Should().OnlyContain(m => m.Estado == EstadosMedicion.NoDisponible && m.Motivo == "generador:wsjtx_no_instalado");
    }

    [Fact]
    public async Task Medir_CarpetaInexistente_AvisaYNoLanza()
    {
        // Arrange
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), null, null, new DoblesBanco.HistorialFalso());

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(Path.Combine(_carpeta, "no-existe")));

        // Assert
        r.Informe.Avisos.Should().Contain(a => a.StartsWith("carpeta_no_encontrada", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Medir_Cancelado_LanzaOperationCanceledException()
    {
        // Arrange
        CrearWav("251012_173230");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), new DoblesBanco.MotorFalso(), null, historial);

        // Act
        Func<Task> accion = () => banco.MedirAsync(Config(_carpeta), null, cts.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Medir_DosVecesEnUnDiaFiltrado_SoloMideLosPeriodosDeEseDia()
    {
        // Arrange
        CrearWav("251012_173230");
        CrearWav("251013_173230");
        DoblesBanco.HistorialFalso historial = new();
        historial.Lineas.Add(DoblesBanco.Linea("251012_173230", "CQ DL1ABC JO31", 800));
        historial.Lineas.Add(DoblesBanco.Linea("251013_173230", "CQ DL1ABC JO31", 800));
        DoblesBanco.MotorFalso motor = new() { Respuesta = id => new ResultadoMotorExterno(Array.Empty<MensajeReferencia>(), false, null, 0.1) };
        BancoDePruebas banco = new(new DoblesBanco.RegistroFalso(), motor, null, historial);

        // Act
        ResultadoBanco r = await banco.MedirAsync(Config(_carpeta) with { Dia = new DateOnly(2025, 10, 12) });

        // Assert
        r.Informe.Modos.Single(m => m.Fuente == FuentesMedicion.Externo).Periodos.Should().Be(1);
    }

    [Fact]
    public void SelectorMaterial_MasPeriodosQueElMaximo_RepartePorTramosDeMensajes()
    {
        // Arrange: 90 periodos con 1 a 90 mensajes.
        Dictionary<string, int> periodos = Enumerable.Range(1, 90).ToDictionary(i => $"251012_{i:D6}", i => i);

        // Act
        IReadOnlyList<string> elegidos = SelectorMaterial.Seleccionar(periodos, 30);

        // Assert
        elegidos.Should().HaveCount(30);
        elegidos.Count(p => periodos[p] <= 30).Should().Be(10);
        elegidos.Count(p => periodos[p] > 60).Should().Be(10);
    }

    [Fact]
    public void SelectorMaterial_PocosPeriodos_UsaTodos()
    {
        // Act
        IReadOnlyList<string> elegidos = SelectorMaterial.Seleccionar(new Dictionary<string, int> { ["a"] = 3, ["b"] = 1 }, 300);

        // Assert
        elegidos.Should().BeEquivalentTo(new[] { "a", "b" });
    }
}
