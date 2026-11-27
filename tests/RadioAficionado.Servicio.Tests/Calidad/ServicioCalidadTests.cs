using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Calidad;

namespace RadioAficionado.Servicio.Tests.Calidad;

/// <summary>Servicio de calidad: ajustes validados, una sola medicion a la vez, informes, casos dorados y WAV sueltos.</summary>
public sealed class ServicioCalidadTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-svc-" + Guid.NewGuid().ToString("N"));

    public ServicioCalidadTests() => Directory.CreateDirectory(_carpeta);

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private sealed class Registro : IRegistroDecodificadores
    {
        private readonly List<IDecodificadorDigital> _lista;

        public Registro(params IDecodificadorDigital[] d) => _lista = d.ToList();

        public IReadOnlyList<IDecodificadorDigital> ObtenerTodos() => _lista;

        public IDecodificadorDigital? ObtenerPorModo(ModoOperacion modo) => _lista.FirstOrDefault(x => x.Modo == modo);

        public void Registrar(IDecodificadorDigital decodificador) => _lista.Add(decodificador);

        public IReadOnlyList<ModoOperacion> ObtenerModosDisponibles() => _lista.Select(x => x.Modo).ToList();
    }

    private sealed class DecodificadorSimple : IDecodificadorDigital, IDecodificadorAutodescrito
    {
        private int _bloques;

        public DecodificadorSimple(CapacidadDecodificacion capacidad) => Capacidad = capacidad;

        public CapacidadDecodificacion Capacidad { get; }

        public string? MotivoCapacidad => Capacidad == CapacidadDecodificacion.MensajesCompletos ? null : "biblioteca_nativa_ausente";

        public ModoOperacion Modo => ModoOperacion.FT8;

        public IReadOnlyList<SubModoOperacion> SubModosSoportados { get; } = Array.Empty<SubModoOperacion>();

        public bool EstaActivo { get; private set; }

        public int TasaDeMuestreoRequeridaHz => 12000;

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
            if (_bloques == 30)
            {
                MensajeDecodificado m = new(muestra.MarcaDeTiempo, 1000, -5, 0.1, ModoOperacion.FT8, "CQ K1ABC FN42");
                MensajeDecodificadoRecibido?.Invoke(this, m);
                return Task.FromResult<IReadOnlyList<MensajeDecodificado>>(new[] { m });
            }

            return Task.FromResult<IReadOnlyList<MensajeDecodificado>>(Array.Empty<MensajeDecodificado>());
        }

        public void Dispose()
        {
        }
    }

    private ServicioCalidad Servicio(Func<ConfiguracionMedicion, IProgress<ProgresoMedicion>, CancellationToken, Task<ResultadoBanco>>? medicion = null, params IDecodificadorDigital[] decodificadores) =>
        new(new Registro(decodificadores), _carpeta, NullLogger<ServicioCalidad>.Instance, null, false, medicion);

    private static ResultadoBanco InformeVacio(string id = "informe-calidad-20261125-100000") =>
        new(new InformeCalidad(1, id, "t", "sintetico", Array.Empty<ResumenModo>(), Array.Empty<CurvaModo>(), Array.Empty<DetallePeriodo>(), Array.Empty<MaterialOmitido>(), Array.Empty<string>(),
            new EntornoInforme("2026-11-25 10:00:00", "1 CPU", "OS", null, "p", "h", 1), Array.Empty<CosteModo>()), Array.Empty<EntradaManifiesto>());

    private static byte[] WavDeSegundos(int segundos)
    {
        string ruta = Path.Combine(Path.GetTempPath(), "ra-test-wavbytes-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            FormatoWav.Escribir(ruta, new short[12000 * segundos], 12000);
            return File.ReadAllBytes(ruta);
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    // ---------------------------------------------------------------- ajustes

    [Fact]
    public void GuardarAjustes_RutaDeRedORelativa_SeRechaza()
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act & Assert
        s.GuardarAjustes(AjustesCalidad.PorDefecto with { CarpetaWsjtx = @"\\servidor\recurso" }, out string? e1).Should().BeFalse();
        e1.Should().Be("carpeta_wsjtx_no_valida");
        s.GuardarAjustes(AjustesCalidad.PorDefecto with { CarpetaWav = @"..\grabaciones" }, out string? e2).Should().BeFalse();
        e2.Should().Be("carpeta_wav_no_valida");
    }

    [Fact]
    public void GuardarAjustes_Validos_SePersistenYSeRecuperan()
    {
        // Arrange
        AjustesCalidad nuevos = new(new Dictionary<string, MotorDecodificacion> { ["FT8"] = MotorDecodificacion.ExternoWsjtx }, PerfilRendimiento.Maxima, 7.5, null, _carpeta);
        using (ServicioCalidad s = Servicio())
        {
            // Act
            s.GuardarAjustes(nuevos, out string? error).Should().BeTrue();
            error.Should().BeNull();
        }

        // Assert
        using ServicioCalidad otro = Servicio();
        otro.Ajustes.Perfil.Should().Be(PerfilRendimiento.Maxima);
        otro.Ajustes.MotorPorModo["FT8"].Should().Be(MotorDecodificacion.ExternoWsjtx);
        otro.Ajustes.UmbralSugerenciaPuntos.Should().Be(7.5);
        otro.Ajustes.Profundidad.Should().Be(3);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(101.0)]
    public void GuardarAjustes_UmbralFueraDeRango_SeRechaza(double umbral)
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act & Assert
        s.GuardarAjustes(AjustesCalidad.PorDefecto with { UmbralSugerenciaPuntos = umbral }, out string? error).Should().BeFalse();
        error.Should().Be("ajustes_fuera_de_rango");
    }

    [Fact]
    public void GuardarAjustes_ModoInexistente_SeRechaza()
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act & Assert
        s.GuardarAjustes(AjustesCalidad.PorDefecto with { MotorPorModo = new Dictionary<string, MotorDecodificacion> { ["NoExiste"] = MotorDecodificacion.Propio } }, out string? error).Should().BeFalse();
        error.Should().Be("modo_o_motor_no_valido");
    }

    [Theory]
    [InlineData(PerfilRendimiento.Ahorro, 1)]
    [InlineData(PerfilRendimiento.Normal, 2)]
    [InlineData(PerfilRendimiento.Maxima, 3)]
    public void Perfil_ProfundidadDelMotorSegunElPerfil(PerfilRendimiento perfil, int profundidad)
    {
        // Act & Assert
        (AjustesCalidad.PorDefecto with { Perfil = perfil }).Profundidad.Should().Be(profundidad);
    }

    [Theory]
    [InlineData(@"\\red\x", false)]
    [InlineData("//red/x", false)]
    [InlineData("relativa", false)]
    [InlineData("", false)]
    public void RutaCarpetaLocalValida_Rechaza(string ruta, bool esperado)
    {
        // Act & Assert
        ServicioCalidad.RutaCarpetaLocalValida(ruta).Should().Be(esperado);
    }

    [Fact]
    public void RutaCarpetaLocalValida_CarpetaExistenteAbsoluta_Acepta()
    {
        // Act & Assert
        ServicioCalidad.RutaCarpetaLocalValida(_carpeta).Should().BeTrue();
    }

    // ---------------------------------------------------------------- medicion

    [Theory]
    [InlineData("otro", "material_no_valido")]
    public void IniciarMedicion_MaterialNoValido_SeRechaza(string material, string codigo)
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act & Assert
        s.IniciarMedicion(new SolicitudMedicion(null, material, null, null, null, null, null, null, null, null, null, null), out string? error).Should().BeFalse();
        error.Should().Be(codigo);
    }

    [Fact]
    public void IniciarMedicion_ParametrosFueraDeRangoOModoInvalido_SeRechaza()
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act & Assert
        s.IniciarMedicion(new SolicitudMedicion(null, "sintetico", new[] { "NO_MODO" }, null, null, null, null, null, null, null, null, null), out string? e1).Should().BeFalse();
        e1.Should().Be("modo_no_valido");
        s.IniciarMedicion(new SolicitudMedicion(null, "sintetico", null, null, 1000, null, null, null, null, null, null, null), out string? e2).Should().BeFalse();
        e2.Should().Be("parametros_fuera_de_rango");
        s.IniciarMedicion(new SolicitudMedicion(null, "sintetico", null, null, null, -10, -20, null, null, null, null, null), out string? e3).Should().BeFalse();
        e3.Should().Be("parametros_fuera_de_rango");
        s.IniciarMedicion(new SolicitudMedicion(null, "real", null, null, null, null, null, null, null, null, null, @"\\servidor\x"), out string? e4).Should().BeFalse();
        e4.Should().Be("carpeta_wav_no_valida");
    }

    [Fact]
    public async Task IniciarMedicion_MientrasHayOtra_Responde409YLaCancelacionLaTermina()
    {
        // Arrange
        TaskCompletionSource<ResultadoBanco> abierta = new();
        using ServicioCalidad s = Servicio((cfg, progreso, ct) =>
        {
            progreso.Report(new ProgresoMedicion("sintetico", 3, 10, "FT8/externo"));
            ct.Register(() => abierta.TrySetCanceled(ct));
            return abierta.Task;
        });
        SolicitudMedicion solicitud = new("uno", "sintetico", null, null, null, null, null, null, null, null, null, null);

        // Act
        bool primera = s.IniciarMedicion(solicitud, out _);
        bool segunda = s.IniciarMedicion(solicitud, out string? error);

        // El progreso llega desde el pool de hilos: se espera con tope a que se refleje en vez de un retardo fijo (inestable bajo carga).
        DateTime limite = DateTime.UtcNow.AddSeconds(10);
        while (s.Medicion.Hecho != 3 && DateTime.UtcNow < limite)
        {
            await Task.Delay(20);
        }

        EstadoMedicion enCurso = s.Medicion;
        bool cancelada = s.CancelarMedicion();
        await s.EsperarMedicionAsync();

        // Assert
        primera.Should().BeTrue();
        segunda.Should().BeFalse();
        error.Should().Be("medicion_en_curso");
        enCurso.Estado.Should().Be("en_curso");
        enCurso.Hecho.Should().Be(3);
        cancelada.Should().BeTrue();
        s.Medicion.Estado.Should().Be("cancelada");
    }

    [Fact]
    public async Task IniciarMedicion_Termina_GuardaElInformeYPermiteOtraMedicion()
    {
        // Arrange
        using ServicioCalidad s = Servicio((cfg, progreso, ct) => Task.FromResult(InformeVacio()));
        SolicitudMedicion solicitud = new("uno", "sintetico", null, null, null, null, null, null, null, null, null, null);

        // Act
        s.IniciarMedicion(solicitud, out _).Should().BeTrue();
        await s.EsperarMedicionAsync();
        bool otra = s.IniciarMedicion(solicitud, out _);
        await s.EsperarMedicionAsync();

        // Assert
        s.Medicion.Estado.Should().Be("terminada");
        s.Medicion.IdInforme.Should().Be("informe-calidad-20261125-100000");
        s.Informes.Listar().Should().Contain("informe-calidad-20261125-100000");
        otra.Should().BeTrue();
    }

    [Fact]
    public async Task IniciarMedicion_ElBancoLanza_QuedaEnErrorGenericoSinDetalles()
    {
        // Arrange
        using ServicioCalidad s = Servicio((cfg, progreso, ct) => throw new InvalidOperationException("detalle interno secreto"));

        // Act
        s.IniciarMedicion(new SolicitudMedicion(null, "sintetico", null, null, null, null, null, null, null, null, null, null), out _);
        await s.EsperarMedicionAsync();

        // Assert
        s.Medicion.Estado.Should().Be("error");
        s.Medicion.Error.Should().Be("error_interno");
    }

    [Fact]
    public async Task IniciarMedicion_RecibeLosParametrosDeLaSolicitud()
    {
        // Arrange
        ConfiguracionMedicion? recibida = null;
        using ServicioCalidad s = Servicio((cfg, progreso, ct) =>
        {
            recibida = cfg;
            return Task.FromResult(InformeVacio());
        });

        // Act
        s.IniciarMedicion(new SolicitudMedicion("Mi prueba", "sintetico", new[] { "FT8" }, 10, 7, -24, -12, 3, new[] { 1, 5 }, 2, false, null), out _).Should().BeTrue();
        await s.EsperarMedicionAsync();

        // Assert
        recibida.Should().NotBeNull();
        recibida!.Titulo.Should().Be("Mi prueba");
        recibida.Sintetico.CasosPorNivel.Should().Be(7);
        recibida.Sintetico.SnrMinimo.Should().Be(-24);
        recibida.Densidades.Should().Equal(1, 5);
        recibida.Profundidad.Should().Be(2);
        recibida.ReferenciaViva.Should().BeFalse();
        recibida.CarpetaWavReal.Should().BeNull();
    }

    // ---------------------------------------------------------------- casos dorados

    [Fact]
    public void CasosDorados_AnadirValidoYNoDuplicar()
    {
        // Arrange
        using ServicioCalidad s = Servicio();
        CasoDorado caso = new("ft8", "externo", "251012_173230", "cq  dl1abc jo31");

        // Act
        s.AnadirCasoDorado(caso, out _).Should().BeTrue();
        s.AnadirCasoDorado(caso, out _).Should().BeTrue();

        // Assert
        s.CasosDorados().Should().ContainSingle().Which.Texto.Should().Be("CQ DL1ABC JO31");
        s.CasosDorados()[0].Modo.Should().Be("FT8");
    }

    [Theory]
    [InlineData("FT8", "externo", "no_es_periodo", "CQ X")]
    [InlineData("FT8", "externo", "251012_173230", "")]
    [InlineData("MODO_RARO", "externo", "251012_173230", "CQ X")]
    [InlineData("FT8", "otra", "251012_173230", "CQ X")]
    public void CasosDorados_NoValidos_SeRechazan(string modo, string fuente, string periodo, string texto)
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act & Assert
        s.AnadirCasoDorado(new CasoDorado(modo, fuente, periodo, texto), out string? error).Should().BeFalse();
        error.Should().Be("caso_dorado_no_valido");
    }

    [Fact]
    public void Verificar_CombinaCasosDoradosGuardadosConLosUmbrales()
    {
        // Arrange
        using ServicioCalidad s = Servicio();
        s.AnadirCasoDorado(new CasoDorado("FT8", "externo", "251012_173230", "CQ DL1ABC JO31"), out _);
        InformeCalidad informe = new(1, "i", "t", "real",
            new[] { new ResumenModo("FT8", "externo", "real", "historial", "medido", null, 1, 1, 1, 0, 1, 0, 0, 0, 0.0, null, null, null, null, null) },
            Array.Empty<CurvaModo>(),
            new[] { new DetallePeriodo("FT8", "externo", "historial", "251012_173230", new[] { "CQ DL1ABC JO31 @ 800 Hz" }, Array.Empty<string>()) },
            Array.Empty<MaterialOmitido>(), Array.Empty<string>(), InformeVacio().Informe.Entorno, Array.Empty<CosteModo>());

        // Act
        IReadOnlyList<IncumplimientoUmbral> fallos = s.Verificar(informe);

        // Assert
        fallos.Should().ContainSingle().Which.Tipo.Should().Be("caso_dorado");
    }

    // ---------------------------------------------------------------- WAV suelto

    [Fact]
    public async Task DecodificarWavSuelto_ConDecodificadorPropio_DevuelveLosMensajes()
    {
        // Arrange
        using ServicioCalidad s = Servicio(null, new DecodificadorSimple(CapacidadDecodificacion.MensajesCompletos));

        // Act
        ResultadoWavSuelto r = await s.DecodificarWavSueltoAsync(WavDeSegundos(15), ModoOperacion.FT8, MotorDecodificacion.Propio);

        // Assert
        r.Mensajes.Should().ContainSingle();
        r.Mensajes[0].Texto.Should().Be("CQ K1ABC FN42");
        r.Mensajes[0].Fuentes.Should().Equal("propio");
        r.Avisos.Should().BeEmpty();
    }

    [Fact]
    public async Task DecodificarWavSuelto_PropioNoDisponible_AvisaConMotivoYNoDevuelveCeroSilencioso()
    {
        // Arrange
        using ServicioCalidad s = Servicio(null, new DecodificadorSimple(CapacidadDecodificacion.NoDisponible));

        // Act
        ResultadoWavSuelto r = await s.DecodificarWavSueltoAsync(WavDeSegundos(15), ModoOperacion.FT8, MotorDecodificacion.Propio);

        // Assert
        r.Mensajes.Should().BeEmpty();
        r.Avisos.Should().ContainSingle().Which.Should().Be("propio_no_disponible:biblioteca_nativa_ausente");
    }

    [Fact]
    public async Task DecodificarWavSuelto_ExternoSinWsjtx_AvisaDelMotivo()
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act
        ResultadoWavSuelto r = await s.DecodificarWavSueltoAsync(WavDeSegundos(15), ModoOperacion.FT8, MotorDecodificacion.ExternoWsjtx);

        // Assert
        r.Mensajes.Should().BeEmpty();
        r.Avisos.Should().ContainSingle().Which.Should().StartWith("motor_externo_no_disponible:");
    }

    [Fact]
    public async Task DecodificarWavSuelto_NoEsWavPcm16Mono_Lanza()
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act
        Func<Task> accion = () => s.DecodificarWavSueltoAsync(new byte[200], ModoOperacion.FT8, MotorDecodificacion.Propio);

        // Assert
        await accion.Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task EstadoMotor_SinWsjtx_NoDisponibleConAvisoDeLicencia()
    {
        // Arrange
        using ServicioCalidad s = Servicio();

        // Act
        object estado = await s.EstadoMotorAsync();
        string json = System.Text.Json.JsonSerializer.Serialize(estado);

        // Assert
        json.Should().Contain("\"disponible\":false");
        json.Should().Contain("wsjtx_no_instalado");
        json.Should().Contain("GPL");
    }

    [Fact]
    public void CapacidadesPropias_ListaCadaDecodificadorConSuEstado()
    {
        // Arrange
        using ServicioCalidad s = Servicio(null, new DecodificadorSimple(CapacidadDecodificacion.NoDisponible));

        // Act
        string json = System.Text.Json.JsonSerializer.Serialize(s.CapacidadesPropias());

        // Assert
        json.Should().Contain("NoDisponible").And.Contain("biblioteca_nativa_ausente");
    }

    [Fact]
    public void RutaAudioDePeriodo_IdentificadorConRutaRelativa_NoSeResuelve()
    {
        // Arrange
        using ServicioCalidad s = Servicio();
        s.GuardarAjustes(AjustesCalidad.PorDefecto with { CarpetaWav = _carpeta }, out _);
        File.WriteAllBytes(Path.Combine(_carpeta, "251012_173230.wav"), WavDeSegundos(1));

        // Act & Assert
        s.RutaAudioDePeriodo("251012_173230").Should().NotBeNull();
        s.RutaAudioDePeriodo("..\\..\\secreto").Should().BeNull();
        s.RutaAudioDePeriodo("251012_173230.wav").Should().BeNull();
    }

    [Fact]
    public void Espectro_DeUnTonoPuro_TieneElMaximoEnSuFrecuencia()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "tono.wav");
        short[] datos = Enumerable.Range(0, 12000 * 3).Select(i => (short)(8000 * Math.Sin(2 * Math.PI * 1500 * i / 12000.0))).ToArray();
        FormatoWav.Escribir(ruta, datos, 12000);

        // Act
        IReadOnlyList<double> espectro = ServicioCalidad.Espectro(ruta, 300);

        // Assert
        int maximo = espectro.Select((v, i) => (v, i)).OrderByDescending(p => p.v).First().i;
        (maximo * 10.0).Should().BeApproximately(1500, 20);
        espectro.Should().OnlyContain(v => v >= 0 && v <= 1);
    }
}
