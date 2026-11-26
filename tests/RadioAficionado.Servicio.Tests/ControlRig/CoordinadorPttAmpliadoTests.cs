using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>Historial en memoria.</summary>
public sealed class RegistroTransmisionesMemoria : IRegistroTransmisiones
{
    /// <summary>Transmisiones anotadas.</summary>
    public List<RegistroTransmision> Anotadas { get; } = new();

    /// <inheritdoc />
    public void Registrar(RegistroTransmision registro)
    {
        lock (Anotadas)
        {
            Anotadas.Add(registro);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RegistroTransmision> Ultimas(int maximo = 500) => Anotadas.AsEnumerable().Reverse().Take(maximo).ToList();

    /// <inheritdoc />
    public string ExportarCsv() => string.Empty;
}

/// <summary>Almacen de bloqueo en memoria.</summary>
public sealed class AlmacenBloqueoMemoria : IAlmacenBloqueoPtt
{
    /// <summary>Estado guardado.</summary>
    public bool Bloqueado { get; set; }

    /// <summary>Quien lo cambio por ultima vez.</summary>
    public string Origen { get; private set; } = string.Empty;

    /// <inheritdoc />
    public bool Cargar() => Bloqueado;

    /// <inheritdoc />
    public void Guardar(bool bloqueado, string origen)
    {
        Bloqueado = bloqueado;
        Origen = origen;
    }
}

/// <summary>
/// Pruebas de la ampliacion del coordinador de PTT (PRP ptt-gpio-cm108): limite configurable, aviso al 60 %, retardo y cola,
/// modo bloqueo persistente, comprobacion de arranque, liberacion por suspension o dispositivo desconectado, PTT pegado y registro.
/// </summary>
public sealed class CoordinadorPttAmpliadoTests : IDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly ControlRigFalso _radio = new() { Conectado = true };
    private readonly RegistroTransmisionesMemoria _registro = new();
    private readonly AlmacenBloqueoMemoria _almacen = new();
    private readonly List<CoordinadorPtt> _creados = new();
    private readonly List<LiberacionPtt> _liberaciones = new();
    private readonly List<AvisoPtt> _avisos = new();

    public void Dispose()
    {
        foreach (CoordinadorPtt c in _creados)
        {
            c.Dispose();
        }
    }

    private CoordinadorPtt Crear(TimeProvider? reloj = null, OpcionesCoordinadorPtt? opciones = null, ConfiguracionPtt? config = null, MetodoPttPerfil metodo = MetodoPttPerfil.TarjetaCm108)
    {
        CoordinadorPtt coordinador = new(reloj ?? _reloj, null, opciones, _registro, _almacen);
        _creados.Add(coordinador);
        coordinador.Vincular(_radio);
        coordinador.Configurar(config ?? ConfiguracionPtt.PorDefecto, metodo);
        coordinador.PttLiberado += (_, l) => _liberaciones.Add(l);
        coordinador.AvisoEmitido += (_, a) => _avisos.Add(a);
        return coordinador;
    }

    // ---------------------------------------------------------------- limite configurable y aviso

    [Fact]
    public async Task Limite_ConfigurableA30s_LiberaAlLlegarYRegistraLimiteDeTiempo()
    {
        // Arrange
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { LimiteSegundos = 30 });
        await c.ActivarAsync("local:a");

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(29));
        bool antes = await c.VigilarAsync();
        _reloj.Avanzar(TimeSpan.FromSeconds(2));
        bool despues = await c.VigilarAsync();

        // Assert
        antes.Should().BeFalse();
        despues.Should().BeTrue();
        c.Transmitiendo.Should().BeFalse();
        _registro.Anotadas.Should().ContainSingle().Which.Causa.Should().Be(MotivoLiberacionPtt.LimiteDeTiempo);
        _liberaciones.Single().Motivo.Should().Be(MotivoLiberacionPtt.LimiteDeTiempo);
    }

    [Fact]
    public void Limite_SeAcotaA180sAunqueElPerfilPidaMas_NuncaSePuedeAmpliar()
    {
        // Act
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { LimiteSegundos = 5000 });

        // Assert
        c.LimiteTransmision.Should().Be(TimeSpan.FromSeconds(180));
    }

    [Fact]
    public void Limite_NuncaBajaDeLos10sConfigurables()
    {
        // Act
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { LimiteSegundos = 2 });

        // Assert
        c.LimiteTransmision.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Aviso_AlLlegarAl60PorCientoDelLimite_SeEmiteUnaVezConElTiempoRestante()
    {
        // Arrange
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { LimiteSegundos = 100 });
        await c.ActivarAsync("local:a");

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(59));
        await c.VigilarAsync();
        int antes = _avisos.Count;
        _reloj.Avanzar(TimeSpan.FromSeconds(2));
        await c.VigilarAsync();
        _reloj.Avanzar(TimeSpan.FromSeconds(10));
        await c.VigilarAsync();

        // Assert
        antes.Should().Be(0);
        _avisos.Should().ContainSingle();
        _avisos[0].Tipo.Should().Be(TipoAvisoPtt.LimiteProximo);
        _avisos[0].Restante!.Value.TotalSeconds.Should().BeApproximately(39, 0.01);
    }

    [Fact]
    public async Task Aviso_ConLimitePorDefecto_SaltaALos108s()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("local:a");

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(107));
        await c.VigilarAsync();
        int antes = _avisos.Count;
        _reloj.Avanzar(TimeSpan.FromSeconds(2));
        await c.VigilarAsync();

        // Assert
        antes.Should().Be(0);
        _avisos.Should().ContainSingle(a => a.Tipo == TipoAvisoPtt.LimiteProximo);
    }

    [Fact]
    public async Task Aviso_UnaNuevaTransmision_VuelveAAvisar()
    {
        // Arrange
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { LimiteSegundos = 10 });
        await c.ActivarAsync("local:a");
        _reloj.Avanzar(TimeSpan.FromSeconds(7));
        await c.VigilarAsync();
        await c.LiberarAsync("local:a");

        // Act
        await c.ActivarAsync("local:a");
        _reloj.Avanzar(TimeSpan.FromSeconds(7));
        await c.VigilarAsync();

        // Assert
        _avisos.Count(a => a.Tipo == TipoAvisoPtt.LimiteProximo).Should().Be(2);
    }

    // ---------------------------------------------------------------- retardo previo y cola

    [Fact]
    public async Task Retardo_ActivarEsperaElRetardoPrevioAntesDeDevolver_ConElPttYaActivo()
    {
        // Arrange
        CoordinadorPtt c = Crear(TimeProvider.System, config: new ConfiguracionPtt { RetardoPrevioMs = 120 });
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        RespuestaPtt r = await c.ActivarAsync("local:a");

        // Assert
        reloj.ElapsedMilliseconds.Should().BeGreaterThanOrEqualTo(100);
        r.Exito.Should().BeTrue();
        _radio.Llamadas.Should().Contain("PTT 1");
    }

    [Fact]
    public async Task Retardo_MientrasSeEspera_SoltarElPttNoQuedaBloqueado()
    {
        // Arrange
        CoordinadorPtt c = Crear(TimeProvider.System, config: new ConfiguracionPtt { RetardoPrevioMs = 600 });
        Task<RespuestaPtt> activacion = c.ActivarAsync("local:a");
        await Task.Delay(100);

        // Act
        Stopwatch reloj = Stopwatch.StartNew();
        RespuestaPtt libre = await c.LiberarAsync("local:a", forzar: true);
        long ms = reloj.ElapsedMilliseconds;
        await activacion;

        // Assert
        libre.Exito.Should().BeTrue();
        ms.Should().BeLessThan(300);
        c.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task Cola_ElPttSeSueltaPasadoElTiempoDeColaDesdeQueElTitularLoPide()
    {
        // Arrange
        CoordinadorPtt c = Crear(TimeProvider.System, config: new ConfiguracionPtt { ColaMs = 150 });
        await c.ActivarAsync("local:a");
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        await c.LiberarAsync("local:a");

        // Assert
        reloj.ElapsedMilliseconds.Should().BeGreaterThanOrEqualTo(120);
        _radio.Llamadas.Last().Should().Be("PTT 0");
    }

    [Fact]
    public async Task Cola_NoSeAplicaEnLiberacionesForzadas()
    {
        // Arrange
        CoordinadorPtt c = Crear(TimeProvider.System, config: new ConfiguracionPtt { ColaMs = 1500 });
        await c.ActivarAsync("local:a");
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        await c.LiberarAsync("interno", forzar: true);

        // Assert
        reloj.ElapsedMilliseconds.Should().BeLessThan(700);
    }

    // ---------------------------------------------------------------- modo bloqueo

    [Fact]
    public async Task Bloqueo_RechazaTodaPeticionDeTransmitirConElMotivo_SinActivarNingunaLinea()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.EstablecerBloqueoAsync(true, "local");

        // Act
        RespuestaPtt local = await c.ActivarAsync("local:a");
        RespuestaPtt web = await c.ActivarAsync("web:u", exigirLatido: true);
        RespuestaPtt proxy = await c.ActivarAsync("proxy:wsjtx");

        // Assert
        new[] { local, web, proxy }.Should().OnlyContain(r => r.Resultado == ResultadoPtt.Bloqueado && r.CodigoHttp == 423);
        local.Motivo.Should().Contain("bloqueado");
        _radio.Llamadas.Should().NotContain("PTT 1");
    }

    [Fact]
    public async Task Bloqueo_AlActivarlo_LiberaElPttActivoYRegistraLaCausa()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("local:a");

        // Act
        await c.EstablecerBloqueoAsync(true, "local");

        // Assert
        c.Transmitiendo.Should().BeFalse();
        _radio.Llamadas.Last().Should().Be("PTT 0");
        _registro.Anotadas.Should().ContainSingle().Which.Causa.Should().Be(MotivoLiberacionPtt.Bloqueo);
        _avisos.Should().Contain(a => a.Tipo == TipoAvisoPtt.Bloqueo);
    }

    [Fact]
    public async Task Bloqueo_LiberaElPttActivoEnMenosDe200ms()
    {
        // Arrange
        CoordinadorPtt c = Crear(TimeProvider.System);
        await c.ActivarAsync("local:a");

        // Act
        Stopwatch reloj = Stopwatch.StartNew();
        await c.EstablecerBloqueoAsync(true, "local");

        // Assert
        reloj.ElapsedMilliseconds.Should().BeLessThan(200);
    }

    [Fact]
    public async Task Bloqueo_AlDesactivarlo_SePuedeTransmitirSinReiniciar()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.EstablecerBloqueoAsync(true, "local");
        await c.EstablecerBloqueoAsync(false, "local");

        // Act
        RespuestaPtt r = await c.ActivarAsync("local:a");

        // Assert
        r.Exito.Should().BeTrue();
        c.Bloqueado.Should().BeFalse();
    }

    [Fact]
    public async Task Bloqueo_SePersisteYSeRestauraAlCrearUnCoordinadorNuevo()
    {
        // Arrange
        CoordinadorPtt primero = Crear();
        await primero.EstablecerBloqueoAsync(true, "local");

        // Act
        CoordinadorPtt reiniciado = Crear();
        RespuestaPtt r = await reiniciado.ActivarAsync("local:a");

        // Assert
        _almacen.Bloqueado.Should().BeTrue();
        _almacen.Origen.Should().Be("local");
        reiniciado.Bloqueado.Should().BeTrue();
        r.Resultado.Should().Be(ResultadoPtt.Bloqueado);
    }

    [Fact]
    public async Task Bloqueo_UnAlmacenQueFalla_NoImpideBloquear()
    {
        // Arrange
        CoordinadorPtt c = new(_reloj, null, null, _registro, new AlmacenQueFalla());
        _creados.Add(c);
        c.Vincular(_radio);

        // Act
        await c.EstablecerBloqueoAsync(true, "local");
        RespuestaPtt r = await c.ActivarAsync("local:a");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.Bloqueado);
    }

    private sealed class AlmacenQueFalla : IAlmacenBloqueoPtt
    {
        public bool Cargar() => throw new IOException("disco");

        public void Guardar(bool bloqueado, string origen) => throw new IOException("disco");
    }

    // ---------------------------------------------------------------- comprobacion de arranque

    [Fact]
    public async Task Arranque_ConLiberacionFallida_NoSeTransmiteHastaQueElUsuarioLoConfirma()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        c.RegistrarArranque(false, "sin permisos");

        // Act
        RespuestaPtt bloqueada = await c.ActivarAsync("local:a");
        c.ConfirmarArranque();
        RespuestaPtt permitida = await c.ActivarAsync("local:a");

        // Assert
        bloqueada.Resultado.Should().Be(ResultadoPtt.Bloqueado);
        c.EstadoArranque.Should().Be(EstadoArranquePtt.Listo);
        permitida.Exito.Should().BeTrue();
        _avisos.Should().Contain(a => a.Tipo == TipoAvisoPtt.ArranqueFallido);
    }

    [Fact]
    public async Task Arranque_ConLiberacionCorrecta_AceptaOrdenes()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        c.RegistrarArranque(true, string.Empty);

        // Act
        RespuestaPtt r = await c.ActivarAsync("local:a");

        // Assert
        r.Exito.Should().BeTrue();
        _avisos.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- caminos de salida

    [Fact]
    public async Task Salida_PorSuspensionDelSistema_LiberaYRegistraSuspension()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("local:a");

        // Act
        await c.LiberarTodoAsync(MotivoLiberacionPtt.Suspension);

        // Assert
        c.Transmitiendo.Should().BeFalse();
        _registro.Anotadas.Single().Causa.Should().Be(MotivoLiberacionPtt.Suspension);
        _liberaciones.Single().Motivo.Should().Be(MotivoLiberacionPtt.Suspension);
    }

    [Fact]
    public async Task Salida_LiberarTodoSinTitular_EnviaIgualmenteLaOrdenDeSoltar()
    {
        // Arrange
        CoordinadorPtt c = Crear();

        // Act
        await c.LiberarTodoAsync(MotivoLiberacionPtt.CierreAplicacion);

        // Assert
        _radio.Llamadas.Should().Contain("PTT 0");
        _registro.Anotadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Salida_SeDesconectaElDispositivoTransmitiendo_SeDaPorLiberadoYSeAvisa()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("local:a");

        // Act
        await c.DispositivoDesconectadoAsync("tarjeta");

        // Assert
        c.Transmitiendo.Should().BeFalse();
        _liberaciones.Single().Motivo.Should().Be(MotivoLiberacionPtt.DispositivoDesconectado);
        _avisos.Should().ContainSingle(a => a.Tipo == TipoAvisoPtt.DispositivoDesconectado);
        _registro.Anotadas.Single().Causa.Should().Be(MotivoLiberacionPtt.DispositivoDesconectado);
    }

    [Fact]
    public async Task Salida_DispositivoDesconectadoSinTransmitir_SoloAvisa()
    {
        // Arrange
        CoordinadorPtt c = Crear();

        // Act
        await c.DispositivoDesconectadoAsync("tarjeta");

        // Assert
        _liberaciones.Should().BeEmpty();
        _avisos.Should().ContainSingle();
    }

    [Fact]
    public async Task Salida_AlCerrarElCoordinadorTransmitiendo_SueltaElPttYRegistraElCierre()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("local:a");

        // Act
        c.Dispose();

        // Assert
        _radio.Llamadas.Last().Should().Be("PTT 0");
        _registro.Anotadas.Should().ContainSingle().Which.Causa.Should().Be(MotivoLiberacionPtt.CierreAplicacion);
    }

    [Fact]
    public async Task Salida_ErrorAlActivar_NoDejaTitularNiRegistra_YIntentaSoltar()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        _radio.Fallos["PTT"] = new IOException("rota");

        // Act
        RespuestaPtt r = await c.ActivarAsync("local:a");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.Error);
        c.Transmitiendo.Should().BeFalse();
        _radio.Llamadas.Should().Contain("PTT 0");
        _registro.Anotadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Salida_CambioDeRadioTransmitiendo_DescartaElTitular()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("local:a");

        // Act
        c.Vincular(null);

        // Assert
        c.Transmitiendo.Should().BeFalse();
        _liberaciones.Single().Motivo.Should().Be(MotivoLiberacionPtt.RadioDesconectado);
    }

    // ---------------------------------------------------------------- registro

    [Fact]
    public async Task Registro_CadaTransmisionAnotaInicioDuracionMetodoOrigenYCausa()
    {
        // Arrange
        CoordinadorPtt c = Crear(metodo: MetodoPttPerfil.PinGpio);
        await c.ActivarAsync("movil:u1", exigirLatido: true);
        _reloj.Avanzar(TimeSpan.FromMilliseconds(2500));

        // Act
        await c.LiberarAsync("movil:u1");

        // Assert
        RegistroTransmision r = _registro.Anotadas.Single();
        r.Inicio.Should().Be(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
        r.DuracionMs.Should().Be(2500);
        r.Metodo.Should().Be(MetodoPttPerfil.PinGpio);
        r.Origen.Should().Be("movil");
        r.Causa.Should().Be(MotivoLiberacionPtt.Solicitada);
    }

    [Fact]
    public async Task Registro_ElOrigenNuncaLlevaElIdentificadorDelUsuario()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("web:usuario-secreto-123", exigirLatido: true);

        // Act
        await c.LiberarAsync("web:usuario-secreto-123");

        // Assert
        _registro.Anotadas.Single().Origen.Should().Be("web");
    }

    [Fact]
    public async Task Registro_UnRegistroQueFalla_NoImpideSoltarElPtt()
    {
        // Arrange
        CoordinadorPtt c = new(_reloj, null, null, new RegistroQueFalla(), _almacen);
        _creados.Add(c);
        c.Vincular(_radio);
        await c.ActivarAsync("local:a");

        // Act
        RespuestaPtt r = await c.LiberarAsync("local:a");

        // Assert
        r.Exito.Should().BeTrue();
        c.Transmitiendo.Should().BeFalse();
        _radio.Llamadas.Last().Should().Be("PTT 0");
    }

    private sealed class RegistroQueFalla : IRegistroTransmisiones
    {
        public void Registrar(RegistroTransmision registro) => throw new IOException("disco lleno");

        public IReadOnlyList<RegistroTransmision> Ultimas(int maximo = 500) => Array.Empty<RegistroTransmision>();

        public string ExportarCsv() => string.Empty;
    }

    // ---------------------------------------------------------------- PTT pegado

    private static EstadoRig Transmitiendo(bool valor) => new() { Transmitiendo = valor };

    [Fact]
    public async Task Pegado_LaRadioTransmiteSinTitularMasDe1s_SeForzaLaLiberacionSeAvisaYSeRegistra()
    {
        // Arrange
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { DeteccionPttPegado = true });
        _radio.EmitirEstado(Transmitiendo(true));

        // Act
        _reloj.Avanzar(TimeSpan.FromMilliseconds(500));
        bool pronto = await c.VigilarAsync();
        _reloj.Avanzar(TimeSpan.FromMilliseconds(600));
        bool tarde = await c.VigilarAsync();

        // Assert
        pronto.Should().BeFalse();
        tarde.Should().BeTrue();
        _radio.Llamadas.Should().Contain("PTT 0");
        _avisos.Should().ContainSingle(a => a.Tipo == TipoAvisoPtt.PttPegado);
        _registro.Anotadas.Single().Causa.Should().Be(MotivoLiberacionPtt.PttPegado);
    }

    [Fact]
    public async Task Pegado_ConLaDeteccionApagadaPorDefecto_NoHaceNada_ParaNoPisarUnMicrofonoDeMano()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        _radio.EmitirEstado(Transmitiendo(true));

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(10));
        bool liberado = await c.VigilarAsync();

        // Assert
        liberado.Should().BeFalse();
        _radio.Llamadas.Should().NotContain("PTT 0");
    }

    [Fact]
    public async Task Pegado_SiLaRadioDejaDeTransmitirAntesDe1s_NoSeForzaNada()
    {
        // Arrange
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { DeteccionPttPegado = true });
        _radio.EmitirEstado(Transmitiendo(true));
        _reloj.Avanzar(TimeSpan.FromMilliseconds(400));
        _radio.EmitirEstado(Transmitiendo(false));

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(5));
        bool liberado = await c.VigilarAsync();

        // Assert
        liberado.Should().BeFalse();
        _avisos.Should().BeEmpty();
    }

    [Fact]
    public async Task Pegado_CuandoLaAplicacionSiHaPedidoTransmitir_NoEsUnPttPegado()
    {
        // Arrange
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { DeteccionPttPegado = true });
        await c.ActivarAsync("local:a");
        _radio.EmitirEstado(Transmitiendo(true));

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(5));
        await c.VigilarAsync();

        // Assert
        _avisos.Should().NotContain(a => a.Tipo == TipoAvisoPtt.PttPegado);
        c.Transmitiendo.Should().BeTrue();
    }

    [Fact]
    public async Task Pegado_ConVox_LaDeteccionQuedaDesactivada()
    {
        // Arrange
        CoordinadorPtt c = Crear(config: new ConfiguracionPtt { DeteccionPttPegado = true }, metodo: MetodoPttPerfil.Vox);
        _radio.EmitirEstado(Transmitiendo(true));

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(5));
        bool liberado = await c.VigilarAsync();

        // Assert
        liberado.Should().BeFalse();
    }

    // ---------------------------------------------------------------- latencia

    [Fact]
    public async Task Latencia_SoltarElPtt_ElPercentil95EstaPorDebajoDe200msConElCoordinadorCompleto()
    {
        // Arrange
        CoordinadorPtt c = Crear(TimeProvider.System);
        List<double> muestras = new();

        // Act
        for (int i = 0; i < 50; i++)
        {
            await c.ActivarAsync("local:a");
            long inicio = Stopwatch.GetTimestamp();
            await c.LiberarAsync("local:a");
            muestras.Add(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
        }

        // Assert
        muestras.Sort();
        muestras[(int)Math.Ceiling(muestras.Count * 0.95) - 1].Should().BeLessThan(200);
    }

    [Fact]
    public async Task Latencia_ElCoordinadorSigueSiendoUnicoPunto_ConDosClientesElSegundoRecibeOcupado()
    {
        // Arrange
        CoordinadorPtt c = Crear();
        await c.ActivarAsync("local:a");

        // Act
        RespuestaPtt r = await c.ActivarAsync("web:u", exigirLatido: true);

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.OcupadoPorOtro);
    }
}
