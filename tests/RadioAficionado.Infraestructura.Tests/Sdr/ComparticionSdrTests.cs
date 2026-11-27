using FluentAssertions;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Reloj controlado a mano para las pruebas de caducidad, cuotas y limite de comandos.</summary>
internal sealed class RelojFalso : TimeProvider
{
    private DateTimeOffset _ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Avanzar(TimeSpan t) => _ahora += t;
}

/// <summary>Invitaciones, politica, cuotas, revocacion y seguridad de la comparticion del receptor por la web.</summary>
public sealed class ComparticionSdrTests : IDisposable
{
    private const double Fc = 7_000_000.0;
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-sdrc-" + Guid.NewGuid().ToString("N"));
    private readonly RelojFalso _reloj = new();

    public ComparticionSdrTests()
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

    private ProveedorInvitacionesSdrMinimo NuevoProveedor()
        => new(Path.Combine(_carpeta, "invitaciones-sdr.json"), Path.Combine(_carpeta, "sdr.clave"), _reloj);

    private static PoliticaComparticionSdr Politica() => new(RegionItu.Region1);

    private (ServicioComparticionSdr Servicio, ProveedorInvitacionesSdrMinimo Proveedor, MotorReceptores Motor, FuenteIqSintetica Fuente) NuevoEscenario(int maximoOyentes = 3)
    {
        FuenteIqSintetica fuente = new(240_000, Fc);
        fuente.Anadir(new BandaLateralSintetica(Fc + 40_000, 0.4, 1000, false));
        MotorReceptores motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
        motor.AsignarFuente(fuente);
        ProveedorInvitacionesSdrMinimo proveedor = NuevoProveedor();
        ServicioComparticionSdr servicio = new(proveedor, motor, Politica(), maximoOyentes, _reloj);
        return (servicio, proveedor, motor, fuente);
    }

    private static LimitesComparticionSdr LimitesBanda40(int oyentes = 3, int minutos = 60, long bytes = 1_000_000, int cmd = 20)
        => new(oyentes, minutos, bytes, cmd, new[] { new RangoFrecuenciaHz(7_000_000, 7_200_000) });

    [Fact]
    public void Invitacion_ConTokenFirmado_SeValidaYUnTokenAlteradoOCaducadoSeRechaza()
    {
        // Arrange
        ProveedorInvitacionesSdrMinimo proveedor = NuevoProveedor();
        InvitacionCreadaSdr creada = proveedor.Crear("Pepe", TimeSpan.FromHours(1), LimitesBanda40());

        // Act
        ResultadoValidacionInvitacion buena = proveedor.Validar(creada.Token);
        string alterado = creada.Token[..^3] + (creada.Token.EndsWith("AAA", StringComparison.Ordinal) ? "BBB" : "AAA");
        ResultadoValidacionInvitacion mala = proveedor.Validar(alterado);
        _reloj.Avanzar(TimeSpan.FromHours(2));
        ResultadoValidacionInvitacion caducada = proveedor.Validar(creada.Token);

        // Assert
        buena.Valida.Should().BeTrue();
        buena.Invitacion!.Etiqueta.Should().Be("Pepe");
        buena.Invitacion.Limites.BandasPermitidas.Should().ContainSingle();
        mala.Valida.Should().BeFalse();
        caducada.Valida.Should().BeFalse();
        caducada.Motivo.Should().Contain("caducada");
        proveedor.Validar("basura").Valida.Should().BeFalse();
        proveedor.Validar(string.Empty).Valida.Should().BeFalse();
    }

    [Fact]
    public void Revocacion_SobrevivealReinicio_YElArchivoNoContieneTokens()
    {
        // Arrange
        ProveedorInvitacionesSdrMinimo antes = NuevoProveedor();
        InvitacionCreadaSdr creada = antes.Crear("Ana", TimeSpan.FromHours(5), LimitesBanda40());
        antes.Validar(creada.Token).Valida.Should().BeTrue();

        // Act: se revoca y se simula un reinicio del Servicio creando otro proveedor con los mismos archivos.
        antes.Revocar(creada.Invitacion.Id);
        ProveedorInvitacionesSdrMinimo despues = NuevoProveedor();

        // Assert
        despues.Validar(creada.Token).Valida.Should().BeFalse();
        despues.Validar(creada.Token).Motivo.Should().Contain("revocada");
        string contenido = File.ReadAllText(Path.Combine(_carpeta, "invitaciones-sdr.json"));
        contenido.Should().NotContain(creada.Token);
        contenido.Should().NotContain(creada.Token.Split('.')[0]);
        contenido.Should().Contain(creada.Invitacion.Id);
    }

    [Fact]
    public void Clave_SePersiste_YUnTokenDeUnaInstanciaValeEnLaSiguiente()
    {
        // Arrange
        InvitacionCreadaSdr creada = NuevoProveedor().Crear("X", TimeSpan.FromHours(1), LimitesBanda40());

        // Act
        ResultadoValidacionInvitacion otra = NuevoProveedor().Validar(creada.Token);

        // Assert
        otra.Valida.Should().BeTrue();
    }

    [Theory]
    [InlineData("frecuencia_central")]
    [InlineData("ganancia")]
    [InlineData("grabar")]
    [InlineData("cerrar")]
    [InlineData("fuente")]
    [InlineData("expulsar")]
    [InlineData("comando_inventado")]
    [InlineData("")]
    public void Politica_RechazaLosComandosProhibidosYLosDesconocidos(string comando)
    {
        // Arrange / Act
        ResultadoComparticionSdr r = Politica().EvaluarComando(comando);

        // Assert
        r.Codigo.Should().Be(403);
    }

    [Fact]
    public void Politica_PermiteSoloLosComandosDelReceptorPropio()
    {
        // Arrange / Act / Assert
        foreach (string c in PoliticaComparticionSdr.ComandosPermitidos)
        {
            Politica().EvaluarComando(c).Correcto.Should().BeTrue();
        }

        Politica().EvaluarComando(" SINTONIZAR ").Correcto.Should().BeTrue();
    }

    [Fact]
    public void Politica_AjustaLaFrecuenciaAlBordeDeLaBandaPermitidaMasCercana()
    {
        // Arrange
        LimitesComparticionSdr limites = new(3, 60, 1, 20, new[] { new RangoFrecuenciaHz(7_000_000, 7_200_000), new RangoFrecuenciaHz(14_000_000, 14_350_000) });

        // Act
        (double, bool)? dentro = Politica().AjustarFrecuencia(7_100_000, limites);
        (double, bool)? bajo = Politica().AjustarFrecuencia(6_900_000, limites);
        (double, bool)? entre = Politica().AjustarFrecuencia(13_000_000, limites);
        (double, bool)? sinBandas = Politica().AjustarFrecuencia(7_100_000, limites with { BandasPermitidas = Array.Empty<RangoFrecuenciaHz>() });

        // Assert
        dentro.Should().Be((7_100_000d, false));
        bajo.Should().Be((7_000_000d, true));
        entre.Should().Be((14_000_000d, true));
        sinBandas.Should().BeNull();
    }

    [Fact]
    public void Politica_PorDefectoComparteLasBandasDeAficionDeLaRegionYAmpliarExigeConfirmacionConAvisoLegal()
    {
        // Arrange
        PoliticaComparticionSdr politica = Politica();
        LimitesComparticionSdr limites = politica.LimitesPorDefecto();
        RangoFrecuenciaHz radiodifusion = new(88_000_000, 108_000_000);

        // Act
        ResultadoComparticionSdr sinConfirmar = politica.ValidarAmpliacion(new[] { radiodifusion }, false);
        ResultadoComparticionSdr confirmado = politica.ValidarAmpliacion(new[] { radiodifusion }, true);
        ResultadoComparticionSdr dentro = politica.ValidarAmpliacion(new[] { new RangoFrecuenciaHz(144_100_000, 145_000_000) }, false);

        // Assert
        limites.MaximoOyentes.Should().Be(3);
        limites.BandasPermitidas.Any(b => b.Contiene(7_100_000)).Should().BeTrue();
        limites.BandasPermitidas.Any(b => b.Contiene(144_500_000)).Should().BeTrue();
        limites.BandasPermitidas.Any(b => b.Contiene(98_000_000)).Should().BeFalse();
        sinConfirmar.Codigo.Should().Be(409);
        sinConfirmar.Mensaje.Should().Contain("Aviso legal").And.Contain("Region 1");
        confirmado.Correcto.Should().BeTrue();
        confirmado.Aviso.Should().Contain("Aviso legal");
        dentro.Correcto.Should().BeTrue();
    }

    [Fact]
    public void Politica_FiltraElEspectroFueraDeBandasYReduceEnBajaTasa()
    {
        // Arrange: 100 bins de 1 kHz desde 6,95 MHz; solo 7,00 a 7,01 MHz esta permitido.
        double[] db = Enumerable.Repeat(-50.0, 100).ToArray();
        LimitesComparticionSdr limites = new(3, 60, 1, 20, new[] { new RangoFrecuenciaHz(7_000_000, 7_010_000) });

        // Act
        double[] filtrado = PoliticaComparticionSdr.FiltrarEspectro(db, 6_950_000, 1_000, limites);
        (double[] reducido, int cada) = PoliticaComparticionSdr.ReducirEspectro(db, true);
        (double[] normal, int cadaNormal) = PoliticaComparticionSdr.ReducirEspectro(db, false);

        // Assert
        filtrado[10].Should().Be(-120.0);
        filtrado[60].Should().Be(-50.0);
        filtrado[70].Should().Be(-120.0);
        reducido.Length.Should().Be(25);
        cada.Should().Be(3);
        normal.Length.Should().Be(100);
        cadaNormal.Should().Be(1);
    }

    [Fact]
    public void Unirse_ConInvitacionValida_Conecta_YElCuartoOyenteSeRechazaPorElLimite()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        InvitacionCreadaSdr creada = proveedor.Crear("sala", TimeSpan.FromHours(1), LimitesBanda40());

        // Act
        List<ResultadoComparticionSdr> resultados = new();
        for (int i = 0; i < 4; i++)
        {
            resultados.Add(servicio.Unirse(creada.Token, $"c{i}").Resultado);
        }

        // Assert
        resultados.Take(3).Should().OnlyContain(r => r.Correcto);
        resultados[3].Codigo.Should().Be(409);
        servicio.Sesiones.Should().HaveCount(3);
    }

    [Fact]
    public void Unirse_ConTokenInvalido_DaNoAutorizadoYSeAudita()
    {
        // Arrange
        (ServicioComparticionSdr servicio, _, _, _) = NuevoEscenario();

        // Act
        (ResultadoComparticionSdr r, SesionInvitadoSdr? sesion) = servicio.Unirse("token-falso", "c1");

        // Assert
        r.Codigo.Should().Be(401);
        sesion.Should().BeNull();
        servicio.Auditoria().Should().Contain(a => a.Evento == "rechazo");
    }

    [Fact]
    public void Invitado_Sintoniza_TieneSuPropioReceptorDentroDeBandasYElAudioVaAlInvitado()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, MotorReceptores motor, FuenteIqSintetica fuente) = NuevoEscenario();
        string token = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40()).Token;
        SesionInvitadoSdr sesion = servicio.Unirse(token, "c1").Sesion!;
        DestinoAudioSdr? destino = null;
        List<float> audio = new();
        motor.AudioProducido += a =>
        {
            destino = a.Destino;
            audio.AddRange(a.Muestras.ToArray());
        };

        // Act
        ResultadoComparticionSdr modo = servicio.EjecutarComando(sesion.Id, "modo", new ValorComandoSdr(Texto: "Lsb"));
        ResultadoComparticionSdr sintonia = servicio.EjecutarComando(sesion.Id, "sintonizar", new ValorComandoSdr(Numero: Fc + 40_000));
        fuente.EmitirBloques(40);

        // Assert
        modo.Correcto.Should().BeTrue();
        sintonia.Correcto.Should().BeTrue();
        motor.Canales.Should().ContainSingle();
        destino.Should().Be(DestinoAudioSdr.Invitado);
        AnalisisSenal.SinadDb(audio, 48_000, 1000, 24_000).Should().BeGreaterThan(30.0);
        servicio.Sesiones.Single().CanalId.Should().Be(motor.Canales.Single().Id);
    }

    [Fact]
    public void Invitado_QueSintonizaFueraDeLasBandas_QuedaLimitadoAlBordeYSeLeAvisa()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, MotorReceptores motor, _) = NuevoEscenario();
        LimitesComparticionSdr limites = new(3, 60, 1_000_000, 20, new[] { new RangoFrecuenciaHz(Fc - 50_000, Fc + 50_000) });
        SesionInvitadoSdr sesion = servicio.Unirse(proveedor.Crear("a", TimeSpan.FromHours(1), limites).Token, "c1").Sesion!;

        // Act
        ResultadoComparticionSdr r = servicio.EjecutarComando(sesion.Id, "sintonizar", new ValorComandoSdr(Numero: Fc + 90_000));

        // Assert
        r.Correcto.Should().BeTrue();
        r.Aviso.Should().Contain("limitado al borde");
        motor.Canales.Single().Configuracion.FrecuenciaHz.Should().Be(Fc + 50_000);
    }

    [Fact]
    public void Invitado_NuncaPuedeCambiarFrecuenciaCentralGananciaGrabarNiCerrar_Y0CasosCambianLaFuente()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, MotorReceptores motor, FuenteIqSintetica fuente) = NuevoEscenario();
        SesionInvitadoSdr sesion = servicio.Unirse(proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40(cmd: 100)).Token, "c1").Sesion!;
        double centroAntes = fuente.FrecuenciaCentralHz;

        // Act
        List<int> codigos = new();
        foreach (string comando in PoliticaComparticionSdr.ComandosProhibidos.Concat(new[] { "FRECUENCIA_CENTRAL", "otro" }))
        {
            codigos.Add(servicio.EjecutarComando(sesion.Id, comando, new ValorComandoSdr(Numero: 9_999_999)).Codigo);
        }

        // Assert
        codigos.Should().OnlyContain(c => c == 403);
        fuente.FrecuenciaCentralHz.Should().Be(centroAntes);
        motor.Canales.Should().BeEmpty();
        servicio.Sesiones.Should().ContainSingle();
        servicio.Auditoria().Count(a => a.Evento == "comando_rechazado").Should().Be(codigos.Count);
    }

    [Fact]
    public void Invitado_ConMasDe20ComandosPorSegundo_SeLimitaYSeRegistra()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        SesionInvitadoSdr sesion = servicio.Unirse(proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40()).Token, "c1").Sesion!;

        // Act
        List<int> codigos = new();
        for (int i = 0; i < 25; i++)
        {
            codigos.Add(servicio.EjecutarComando(sesion.Id, "volumen", new ValorComandoSdr(Numero: 0)).Codigo);
        }

        _reloj.Avanzar(TimeSpan.FromSeconds(1.1));
        int despues = servicio.EjecutarComando(sesion.Id, "volumen", new ValorComandoSdr(Numero: 0)).Codigo;

        // Assert
        codigos.Count(c => c == 200).Should().Be(20);
        codigos.Count(c => c == 429).Should().Be(5);
        despues.Should().Be(200);
        servicio.Auditoria().Should().Contain(a => a.Evento == "limite_comandos");
    }

    [Fact]
    public void Revocar_CortaAlInvitadoAlInstanteLiberaSuReceptorYAvisa()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, MotorReceptores motor, _) = NuevoEscenario();
        InvitacionCreadaSdr creada = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40());
        SesionInvitadoSdr sesion = servicio.Unirse(creada.Token, "c1").Sesion!;
        servicio.EjecutarComando(sesion.Id, "sintonizar", new ValorComandoSdr(Numero: Fc + 40_000));
        List<SesionCerradaSdr> cerradas = new();
        servicio.SesionCerrada += cerradas.Add;
        DateTime inicio = DateTime.UtcNow;

        // Act
        int cortadas = servicio.Revocar(creada.Invitacion.Id);
        TimeSpan tarda = DateTime.UtcNow - inicio;

        // Assert
        cortadas.Should().Be(1);
        tarda.Should().BeLessThan(TimeSpan.FromSeconds(5));
        cerradas.Should().ContainSingle().Which.Motivo.Should().Contain("revocada");
        cerradas[0].IdConexion.Should().Be("c1");
        motor.Canales.Should().BeEmpty();
        servicio.Sesiones.Should().BeEmpty();
        servicio.Unirse(creada.Token, "c2").Resultado.Codigo.Should().Be(401);
    }

    [Fact]
    public void Revocar_DirectamenteEnElProveedor_TambienCortaALosInvitados()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        InvitacionCreadaSdr creada = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40());
        servicio.Unirse(creada.Token, "c1");

        // Act
        proveedor.Revocar(creada.Invitacion.Id);
        servicio.Tick();

        // Assert
        servicio.Sesiones.Should().BeEmpty();
    }

    [Fact]
    public void Tick_CierraPorCaducidadDeLaInvitacionYPorCuotaDeTiempo()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        string cortaToken = proveedor.Crear("corta", TimeSpan.FromMinutes(10), LimitesBanda40()).Token;
        string cuotaToken = proveedor.Crear("cuota", TimeSpan.FromHours(5), LimitesBanda40(minutos: 5)).Token;
        servicio.Unirse(cortaToken, "c1");
        servicio.Unirse(cuotaToken, "c2");
        List<SesionCerradaSdr> cerradas = new();
        servicio.SesionCerrada += cerradas.Add;

        // Act
        _reloj.Avanzar(TimeSpan.FromMinutes(6));
        servicio.Tick();
        int tras6 = servicio.Sesiones.Count;
        _reloj.Avanzar(TimeSpan.FromMinutes(5));
        servicio.Tick();

        // Assert
        tras6.Should().Be(1);
        servicio.Sesiones.Should().BeEmpty();
        cerradas.Should().Contain(c => c.Motivo.Contains("Cuota de tiempo")).And.Contain(c => c.Motivo.Contains("caducado"));
    }

    [Fact]
    public void RegistrarBytes_AlSuperarLaCuotaDeDatos_CortaConAviso()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        SesionInvitadoSdr sesion = servicio.Unirse(proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40(bytes: 1000)).Token, "c1").Sesion!;
        List<SesionCerradaSdr> cerradas = new();
        servicio.SesionCerrada += cerradas.Add;

        // Act
        bool dentro = servicio.RegistrarBytes(sesion.Id, 600);
        bool fuera = servicio.RegistrarBytes(sesion.Id, 600);

        // Assert
        dentro.Should().BeTrue();
        fuera.Should().BeFalse();
        cerradas.Should().ContainSingle().Which.Motivo.Should().Contain("Cuota de datos");
    }

    [Fact]
    public void Unirse_DosVecesConLaMismaConexion_DejaUnaSolaSesion()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        string token = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40()).Token;

        // Act
        servicio.Unirse(token, "c1");
        servicio.Unirse(token, "c1");

        // Assert
        servicio.Sesiones.Should().HaveCount(1);
    }

    [Fact]
    public void Unirse_TopeDeUnaInvitacion_NoSeAgotaConSesionesDeOtraInvitacion()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario(maximoOyentes: 5);
        string ajena = proveedor.Crear("ajena", TimeSpan.FromHours(1), LimitesBanda40(oyentes: 5)).Token;
        string propia = proveedor.Crear("propia", TimeSpan.FromHours(1), LimitesBanda40(oyentes: 2)).Token;
        servicio.Unirse(ajena, "a1");
        servicio.Unirse(ajena, "a2");

        // Act
        ResultadoComparticionSdr r = servicio.Unirse(propia, "p1").Resultado;

        // Assert
        r.Correcto.Should().BeTrue();
    }

    [Fact]
    public void Unirse_MuchasVecesConLaMismaConexion_SeLimitaElRitmo()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        string token = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40()).Token;
        int rechazos = 0;

        // Act
        for (int i = 0; i < 30; i++)
        {
            if (servicio.Unirse(token, "c1").Resultado.Codigo == 429)
            {
                rechazos++;
            }
        }

        // Assert
        rechazos.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Expulsar_DesconectaAlInvitadoYLiberaElLugar()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario(maximoOyentes: 1);
        string token = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40(oyentes: 1)).Token;
        SesionInvitadoSdr sesion = servicio.Unirse(token, "c1").Sesion!;
        servicio.Unirse(token, "c2").Resultado.Codigo.Should().Be(409);

        // Act
        bool expulsado = servicio.Expulsar(sesion.Id);

        // Assert
        expulsado.Should().BeTrue();
        servicio.Unirse(token, "c3").Resultado.Correcto.Should().BeTrue();
        servicio.Expulsar("no-existe").Should().BeFalse();
    }

    [Fact]
    public void ModoDemo_AlDesactivarElReparto_CortaAInvitadosConEstacionNoDisponibleYRechazaNuevos()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        string token = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40()).Token;
        servicio.Unirse(token, "c1");
        List<SesionCerradaSdr> cerradas = new();
        servicio.SesionCerrada += cerradas.Add;

        // Act
        servicio.EstablecerDisponibilidad(false, "Estacion no disponible.");
        (ResultadoComparticionSdr r, _) = servicio.Unirse(token, "c2");
        servicio.EstablecerDisponibilidad(true);

        // Assert
        cerradas.Should().ContainSingle().Which.Motivo.Should().Be("Estacion no disponible.");
        r.Codigo.Should().Be(503);
        servicio.Unirse(token, "c3").Resultado.Correcto.Should().BeTrue();
    }

    [Fact]
    public void Auditoria_NoContieneTokensNiDireccionesDeRed()
    {
        // Arrange
        (ServicioComparticionSdr servicio, ProveedorInvitacionesSdrMinimo proveedor, _, _) = NuevoEscenario();
        InvitacionCreadaSdr creada = proveedor.Crear("a", TimeSpan.FromHours(1), LimitesBanda40());
        SesionInvitadoSdr sesion = servicio.Unirse(creada.Token, "conexion-192.168.1.50").Sesion!;
        servicio.EjecutarComando(sesion.Id, "grabar", new ValorComandoSdr());
        servicio.Unirse(creada.Token + "x", "conexion-10.0.0.7");
        servicio.Revocar(creada.Invitacion.Id);

        // Act
        string todo = string.Join('\n', servicio.Auditoria().Select(a => $"{a.Evento}|{a.IdInvitacion}|{a.Detalle}"));

        // Assert
        todo.Should().NotContain(creada.Token);
        todo.Should().NotContain(creada.Token.Split('.')[0]);
        todo.Should().NotContain("192.168").And.NotContain("10.0.0.7").And.NotContain("conexion-");
        todo.Should().Contain("revocacion");
    }
}
