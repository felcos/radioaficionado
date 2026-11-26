using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.Satelites;

namespace RadioAficionado.Servicio.Tests.Satelites;

/// <summary>
/// Servicio de seguimiento: maquina de estados, preparacion y restauracion del radio, Doppler y relacion del transpondedor, rotor con
/// limites, fallos, pausas, parada de emergencia, modo solo mostrar, simulacion y convivencia con otras funciones (con dobles; sin red
/// ni hardware).
/// </summary>
public sealed class ServicioSeguimientoSateliteTests
{
    private const int Rs44 = 44909;

    private static SolicitudSeguimiento Solicitud(string transpondedor = "Lineal V/U", bool soloMostrar = false, bool simulacion = false, bool automatico = false)
        => new(Rs44, transpondedor, null, soloMostrar, simulacion, 60.0, false, false, automatico);

    private static async Task<(EntornoSeguimiento Entorno, ServicioSeguimientoSatelite Servicio)> Iniciado(
        string transpondedor = "Lineal V/U", bool conRotor = true, bool soloMostrar = false)
    {
        EntornoSeguimiento e = new(conRotor);
        ServicioSeguimientoSatelite s = e.Crear();
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud(transpondedor, soloMostrar));
        r.Exito.Should().BeTrue(r.Codigo);
        return (e, s);
    }

    private static async Task CicloEn(ServicioSeguimientoSatelite s, DateTime t)
    {
        await s.EjecutarCicloAsync(t);
    }

    // ---------------------------------------------------------------- inicio y validaciones

    [Fact]
    public async Task Iniciar_SinUbicacionConfigurada_Rechaza400YNoUsaUnaDeEjemplo()
    {
        // Arrange
        EntornoSeguimiento e = new() { SinUbicacion = true };
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Exito.Should().BeFalse();
        r.Codigo.Should().Be("sin_ubicacion");
        r.CodigoHttp.Should().Be(400);
        s.Estado.Should().Be(EstadoSeguimiento.Inactivo);
    }

    [Fact]
    public async Task Iniciar_ConSateliteODesconocido_Devuelve404()
    {
        // Arrange
        EntornoSeguimiento e = new();
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento sat = await s.IniciarAsync(new SolicitudSeguimiento(1));
        ResultadoOrdenSeguimiento tr = await s.IniciarAsync(Solicitud("No existe"));

        // Assert
        sat.CodigoHttp.Should().Be(404);
        sat.Codigo.Should().Be("satelite_no_encontrado");
        tr.CodigoHttp.Should().Be(404);
        tr.Codigo.Should().Be("transpondedor_no_encontrado");
        s.Estado.Should().Be(EstadoSeguimiento.Inactivo);
    }

    [Fact]
    public async Task Iniciar_SinElementosOrbitales_Devuelve503()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Fuente.Nivel = NivelAntiguedadTle.Desconocido;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.CodigoHttp.Should().Be(503);
        r.Codigo.Should().Be("sin_elementos_orbitales");
    }

    [Fact]
    public async Task Iniciar_ConElementosDeMasDe30DiasSinConfirmar_ExigeConfirmacionExplicita()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Fuente.Nivel = NivelAntiguedadTle.Caducado;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento sin = await s.IniciarAsync(Solicitud());
        ResultadoOrdenSeguimiento con = await s.IniciarAsync(Solicitud() with { ConfirmoElementosAntiguos = true });

        // Assert
        sin.Codigo.Should().Be("elementos_caducados");
        sin.CodigoHttp.Should().Be(503);
        con.Exito.Should().BeTrue();
        s.Instantanea.Avisos.Should().Contain("elementos_antiguos");
    }

    [Fact]
    public async Task Iniciar_ConElementosDeMasDe7Dias_AvisaPeroPermite()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Fuente.Nivel = NivelAntiguedadTle.Antiguo;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Exito.Should().BeTrue();
        s.Instantanea.Avisos.Should().Contain("elementos_antiguos");
    }

    [Fact]
    public async Task Iniciar_ConRotorActivadoSinLimitesConfirmados_NoSePuedeActivar()
    {
        // Arrange
        EntornoSeguimiento e = new(conRotor: true, configurarRotor: false);
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Exito.Should().BeFalse();
        r.Codigo.Should().Be("rotor_sin_limites");
        s.Estado.Should().Be(EstadoSeguimiento.Inactivo);
        e.ConexionRotor.Conexiones.Should().Be(0, "el rotor no se toca sin limites");
        e.Rotor.Movimientos.Should().BeEmpty();
    }

    [Fact]
    public async Task Iniciar_ConUnSeguimientoEnCurso_Devuelve409()
    {
        // Arrange
        (_, ServicioSeguimientoSatelite s) = await Iniciado();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.CodigoHttp.Should().Be(409);
        r.Codigo.Should().Be("seguimiento_en_curso");
    }

    [Fact]
    public async Task Iniciar_ConPasoQueCruzaElNorteSinRecorridoExtendido_EsImposible()
    {
        // Arrange
        EntornoSeguimiento e = new(azInicial: 340.0, azFinal: 380.0);
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Codigo.Should().Be("paso_imposible");
        r.CodigoHttp.Should().Be(409);
        s.Estado.Should().Be(EstadoSeguimiento.Inactivo);
        e.ConexionRotor.Desconexiones.Should().Be(1, "al no poder hacer el paso se cierra la conexion del rotor");
    }

    [Fact]
    public async Task Iniciar_ConPasoQueCruzaElNorteYRecorridoExtendido_EsPosible()
    {
        // Arrange
        EntornoSeguimiento e = new(azInicial: 340.0, azFinal: 380.0);
        e.Ajustes.Actual.Rotor.Limites.AzimutMaximo = 450.0;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Exito.Should().BeTrue();
    }

    [Fact]
    public async Task Iniciar_ConElRotorNoDisponible_DegradaAlSoloDopplerYAvisa()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.ConexionRotor.Resultado = RadioAficionado.Nativo.Rotador.EstadoMotorRotor.NoDisponible;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Exito.Should().BeTrue();
        s.Instantanea.Rotor.Should().Be(EstadoEquipoSeguimiento.NoDisponible);
        s.Instantanea.Avisos.Should().Contain("rotor_no_disponible");
        s.Instantanea.Radio.Should().Be(EstadoEquipoSeguimiento.Correcto);
    }

    [Fact]
    public async Task Iniciar_SinRadioConectado_AvisaYSigueSoloConElRotor()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Contexto.Conectado = false;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());
        await CicloEn(s, e.Aos.AddSeconds(-60));

        // Assert
        r.Exito.Should().BeTrue();
        s.Instantanea.Avisos.Should().Contain("radio_no_conectado");
        e.Rig.Llamadas.Should().BeEmpty();
        e.Rotor.Movimientos.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Iniciar_SinRadioNiRotor_PasaAlModoSoloMostrar()
    {
        // Arrange
        EntornoSeguimiento e = new(conRotor: false);
        e.Contexto.Conectado = false;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Exito.Should().BeTrue();
        s.Instantanea.SoloMostrar.Should().BeTrue();
        s.Instantanea.Avisos.Should().Contain("solo_mostrar_forzado");
    }

    // ---------------------------------------------------------------- seguimiento automatico

    [Fact]
    public async Task Iniciar_AutomaticoConRotorSinConfirmacionVigente_ExigeConfirmarLaZonaDeGiro()
    {
        // Arrange
        EntornoSeguimiento e = new();
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud(automatico: true));

        // Assert
        r.Codigo.Should().Be("confirmacion_zona_requerida");
        r.CodigoHttp.Should().Be(409);
        e.Rotor.Movimientos.Should().BeEmpty();
    }

    [Fact]
    public async Task Iniciar_AutomaticoConConfirmacionDeHace25Horas_LaVuelveAPedir()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Ajustes.Actual.ConfirmacionZonaDespejadaUtc = EntornoSeguimiento.Inicio.AddHours(-25);
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud(automatico: true));

        // Assert
        r.Codigo.Should().Be("confirmacion_zona_requerida");
    }

    [Fact]
    public async Task Iniciar_AutomaticoConConfirmacionVigente_Empieza()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Ajustes.Actual.ConfirmacionZonaDespejadaUtc = EntornoSeguimiento.Inicio.AddHours(-3);
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud(automatico: true));

        // Assert
        r.Exito.Should().BeTrue();
    }

    [Fact]
    public async Task Iniciar_ConLaConfirmacionDeZonaDespejada_LaGuardaParaLas24Horas()
    {
        // Arrange
        EntornoSeguimiento e = new();
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        await s.IniciarAsync(Solicitud() with { ConfirmoZonaDespejada = true });

        // Assert
        e.Ajustes.Actual.ConfirmacionVigente(EntornoSeguimiento.Inicio.AddHours(23)).Should().BeTrue();
    }

    [Fact]
    public async Task Iniciar_AutomaticoConRelojDesfasadoMasDe2Segundos_NoEmpieza()
    {
        // Arrange
        EntornoSeguimiento e = new(conRotor: false);
        e.Ajustes.Actual.ServidorHora = "hora.invalid";
        e.RelojSistema.Resultado = new ResultadoReloj(true, TimeSpan.FromSeconds(3.5), "hora.invalid", null);
        ServicioSeguimientoSatelite s = e.Crear(conReloj: true);

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud(automatico: true));

        // Assert
        r.Codigo.Should().Be("reloj_desfasado");
        r.CodigoHttp.Should().Be(503);
    }

    [Fact]
    public async Task Iniciar_ManualConRelojDesfasado_AvisaPeroNoBloquea()
    {
        // Arrange
        EntornoSeguimiento e = new(conRotor: false);
        e.Ajustes.Actual.ServidorHora = "hora.invalid";
        e.RelojSistema.Resultado = new ResultadoReloj(true, TimeSpan.FromSeconds(3.5), "hora.invalid", null);
        ServicioSeguimientoSatelite s = e.Crear(conReloj: true);

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud());

        // Assert
        r.Exito.Should().BeTrue();
        s.Instantanea.Avisos.Should().Contain("reloj_desfasado");
    }

    [Fact]
    public async Task Iniciar_SinHoraFiable_ElManualAvisaYElAutomaticoNoEmpieza()
    {
        // Arrange
        EntornoSeguimiento e = new(conRotor: false);
        e.Ajustes.Actual.ServidorHora = "hora.invalid";
        e.RelojSistema.Resultado = new ResultadoReloj(false, null, "hora.invalid", "sin_respuesta");
        ServicioSeguimientoSatelite s = e.Crear(conReloj: true);

        // Act
        ResultadoOrdenSeguimiento auto = await s.IniciarAsync(Solicitud(automatico: true));
        ResultadoOrdenSeguimiento manual = await s.IniciarAsync(Solicitud());

        // Assert
        auto.Codigo.Should().Be("reloj_sin_verificar");
        manual.Exito.Should().BeTrue();
        s.Instantanea.Avisos.Should().Contain("reloj_sin_verificar");
    }

    // ---------------------------------------------------------------- preparacion, seguimiento y fin

    [Fact]
    public async Task Ciclo_AntesDeLaPreparacion_NoEnviaNadaAlRadioNiAlRotor()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();

        // Act
        await CicloEn(s, e.Aos.AddMinutes(-8));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Preparando);
        e.Rig.Llamadas.Should().BeEmpty();
        e.Rotor.Movimientos.Should().BeEmpty();
        s.Instantanea.SegundosParaInicio.Should().BeApproximately(480.0, 1.0);
    }

    [Fact]
    public async Task Ciclo_AlEntrarEnLaVentanaDePreparacion_PreparaElRadioEnLosModosDelLinealInvertidoYColocaElRotor()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();

        // Act
        await CicloEn(s, e.Aos.AddSeconds(-90));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Preparando);
        e.Rig.Llamadas.Should().ContainInOrder("modo:SSB/USB@A", "vfo:B", "modo:SSB/LSB@B", "vfo:A", "split:True");
        e.Rotor.Movimientos.Should().ContainSingle();
        e.Rotor.Movimientos[0].Azimut.Should().BeApproximately(196.6, 1.0, "el rotor espera donde empieza el seguimiento (elevacion minima), no en el punto de salida");
        e.Rotor.Movimientos[0].Elevacion.Should().BeApproximately(5.0, 1.0);
    }

    [Fact]
    public async Task Ciclo_AlLlegarElSatelite_EmpiezaElSeguimientoConDopplerEnAmbosSentidos()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));

        // Act
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Siguiendo);
        long bajada = e.Rig.EnviadasA.Last();
        long subida = e.Rig.EnviadasB.Last();
        bajada.Should().BeGreaterThan(435_610_000, "el satelite se acerca: la frecuencia recibida es mayor");
        subida.Should().BeLessThan(145_965_000, "al acercarse se transmite por debajo de la nominal");
        s.Instantanea.DopplerBajadaHz.Should().BeGreaterThan(0);
        s.Instantanea.DopplerSubidaHz.Should().BeLessThan(0);
        s.Instantanea.Elevacion.Should().BeGreaterThan(5.0);
    }

    [Fact]
    public async Task Ciclo_ConLaMismaGeometria_NoReenviaOrdenesInutiles()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));
        int ordenesA = e.Rig.EnviadasA.Count();
        int movimientos = e.Rotor.Movimientos.Count;

        // Act
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Assert
        e.Rig.EnviadasA.Count().Should().Be(ordenesA);
        e.Rotor.Movimientos.Count.Should().Be(movimientos);
    }

    [Fact]
    public async Task Ciclo_ElRotorRecibeLaPosicionObjetivoYSoloLaMasReciente()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Act
        await CicloEn(s, e.Aos.AddMinutes(5));

        // Assert
        ObjetivoRotor ultimo = e.Rotor.Movimientos.Last();
        ultimo.Azimut.Should().BeApproximately(120.0, 0.5, "a mitad del paso el azimut es 120 grados");
        ultimo.Elevacion.Should().BeApproximately(60.0, 0.5);
    }

    [Fact]
    public async Task Ciclo_AlPonerseElSatelite_LlevaElRotorAReposoRestauraElRadioYGuardaElResumen()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        Frecuencia inicial = e.Rig.FrecuenciaA;
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(5));

        // Act
        await CicloEn(s, e.Aos.AddMinutes(9.8));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Finalizado);
        e.Rotor.Movimientos.Last().Should().Be(new ObjetivoRotor(180.0, 0.0));
        e.Rig.FrecuenciaA.Should().Be(inicial);
        e.Rig.Modo.Should().Be(ModoOperacion.FT8);
        e.Rig.Split.Should().BeFalse();
        e.ConexionRotor.Desconexiones.Should().Be(1);
        e.Registro.Resumenes.Should().ContainSingle();
        e.Registro.Resumenes[0].Resultado.Should().Be("completado");
        e.Registro.Resumenes[0].Satelite.Should().Be("RS-44");
        e.Registro.Resumenes[0].ElevacionMaxima.Should().BeGreaterThan(50.0);
        e.Registro.Resumenes[0].OrdenesFrecuencia.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Ciclo_ConUnTranspondedorFm_UsaElModoFmYNoTocaElVfoBMasAllaDeLaSubida()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado("FM Voz");

        // Act
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Assert
        e.Rig.Llamadas.Should().Contain("modo:FM/@A");
        e.Rig.Llamadas.Should().Contain("modo:FM/@B");
        s.Instantanea.TonoAccesoHz.Should().Be(67.0);
        e.Rig.EnviadasB.Last().Should().BeLessThan(145_850_000);
    }

    // ---------------------------------------------------------------- mando del radio

    [Fact]
    public async Task GirarElMando_EnUnLinealInvertido_AjustaLaSubidaManteniendoLaRelacion()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(1));
        long bajadaAntes = s.Instantanea.BajadaHz;
        long subidaNominalAntes = s.Instantanea.SubidaNominalHz;

        // Act
        e.Rig.GirarMando(bajadaAntes + 5000);
        await CicloEn(s, e.Aos.AddMinutes(1).AddSeconds(1));

        // Assert
        (s.Instantanea.BajadaNominalHz - 435_610_000).Should().BeInRange(4000, 5200, "la bajada nominal sigue al mando");
        (subidaNominalAntes - s.Instantanea.SubidaNominalHz).Should().BeInRange(4000, 5200, "en un lineal invertido la subida baja lo mismo que sube la bajada");
    }

    [Fact]
    public async Task GirarMando_CuandoElCambioEsNuestraPropiaOrden_NoSeTomaPorUnAjusteManual()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(1));
        long nominalAntes = s.Instantanea.BajadaNominalHz;

        // Act
        e.Rig.GirarMando(e.Rig.EnviadasA.Last() + 20);
        await CicloEn(s, e.Aos.AddMinutes(1).AddSeconds(1));

        // Assert
        s.Instantanea.BajadaNominalHz.Should().Be(nominalAntes);
    }

    [Fact]
    public async Task AjustarBajada_ConFrecuenciaInvalida_Devuelve400()
    {
        // Arrange
        (_, ServicioSeguimientoSatelite s) = await Iniciado();

        // Act
        ResultadoOrdenSeguimiento r = await s.AjustarBajadaAsync(5);

        // Assert
        r.CodigoHttp.Should().Be(400);
    }

    // ---------------------------------------------------------------- pausa, reanudacion y parada de emergencia

    [Fact]
    public async Task Pausar_DetieneElRotorYNoEnviaMasOrdenesHastaReanudar()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(1));
        int ordenes = e.Rig.Llamadas.Count;

        // Act
        ResultadoOrdenSeguimiento pausa = await s.PausarAsync();
        await CicloEn(s, e.Aos.AddMinutes(2));
        int tras = e.Rig.Llamadas.Count;
        ResultadoOrdenSeguimiento reanuda = await s.ReanudarAsync();
        await CicloEn(s, e.Aos.AddMinutes(3));

        // Assert
        pausa.Exito.Should().BeTrue();
        e.Rotor.Paradas.Should().BeGreaterThanOrEqualTo(1);
        tras.Should().Be(ordenes, "en pausa no se mandan ordenes");
        reanuda.Exito.Should().BeTrue();
        s.Estado.Should().Be(EstadoSeguimiento.Siguiendo);
        e.Rig.Llamadas.Count.Should().BeGreaterThan(ordenes, "al reanudar se reenvia todo");
    }

    [Fact]
    public async Task Pausar_SinSeguimientoActivo_Devuelve409()
    {
        // Arrange
        EntornoSeguimiento e = new();
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.PausarAsync();

        // Assert
        r.CodigoHttp.Should().Be(409);
    }

    [Fact]
    public async Task ParadaDeEmergencia_DetieneElRotorLiberaElPttYPausaElSeguimiento()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(1));

        // Act
        ResultadoOrdenSeguimiento r = await s.ParadaEmergenciaAsync("local");
        await CicloEn(s, e.Aos.AddMinutes(2));

        // Assert
        r.Exito.Should().BeTrue();
        s.Estado.Should().Be(EstadoSeguimiento.Emergencia);
        s.Instantanea.Motivo.Should().Be(MotivoPausaSeguimiento.Emergencia);
        e.Rotor.ParadasConfirmadas.Should().Be(1);
        e.Coordinador.Liberaciones.Should().ContainSingle(l => l.Forzar);
        e.Rotor.Movimientos.Count.Should().BeLessThanOrEqualTo(2, "tras la emergencia no se envia ninguna orden de movimiento");
    }

    [Fact]
    public async Task ParadaDeEmergencia_ConRotorYPttLentos_TerminaEnMenosDeUnSegundoEnParalelo()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        e.Rotor.RetardoParada = TimeSpan.FromMilliseconds(300);
        e.Coordinador.Retardo = TimeSpan.FromMilliseconds(300);
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        await s.ParadaEmergenciaAsync("local");
        reloj.Stop();

        // Assert
        reloj.ElapsedMilliseconds.Should().BeLessThan(1000);
        e.Coordinador.Liberaciones.Should().HaveCount(1);
        e.Rotor.ParadasConfirmadas.Should().Be(1);
    }

    [Fact]
    public async Task ParadaDeEmergencia_ConElRotorSinResponder_NoSeQuedaColgadaMasDeUnSegundo()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        e.Rotor.ParadaNoResponde = true;
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResultadoOrdenSeguimiento r = await s.ParadaEmergenciaAsync("local");
        reloj.Stop();

        // Assert
        r.Exito.Should().BeTrue();
        reloj.ElapsedMilliseconds.Should().BeLessThan(1000);
        e.Coordinador.Liberaciones.Should().HaveCount(1, "el PTT se libera aunque el rotor no conteste");
    }

    [Fact]
    public async Task ParadaDeEmergencia_ConElCoordinadorSinResponder_LiberaPorElRadioDirectamente()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        e.Coordinador.NoResponde = true;
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        await s.ParadaEmergenciaAsync("local");
        reloj.Stop();

        // Assert
        reloj.ElapsedMilliseconds.Should().BeLessThan(1000);
        e.Rotor.ParadasConfirmadas.Should().Be(1);
        e.Rig.Llamadas.Should().Contain("ptt:False", "segunda barrera: PTT directo en el radio");
    }

    [Fact]
    public async Task ParadaDeEmergencia_SinSeguimientoActivo_AunAsiLiberaElPtt()
    {
        // Arrange
        EntornoSeguimiento e = new();
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.ParadaEmergenciaAsync("remoto:propietario");

        // Assert
        r.Exito.Should().BeTrue();
        e.Coordinador.Liberaciones.Should().HaveCount(1);
        s.Estado.Should().Be(EstadoSeguimiento.Inactivo);
    }

    [Fact]
    public async Task Reanudar_TrasLaEmergencia_VuelveAEnviarLasOrdenes()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(1));
        await s.ParadaEmergenciaAsync("local");
        int ordenes = e.Rig.Llamadas.Count;

        // Act
        ResultadoOrdenSeguimiento r = await s.ReanudarAsync();
        await CicloEn(s, e.Aos.AddMinutes(2));

        // Assert
        r.Exito.Should().BeTrue();
        s.Estado.Should().Be(EstadoSeguimiento.Siguiendo);
        e.Rig.Llamadas.Count.Should().BeGreaterThan(ordenes);
    }

    // ---------------------------------------------------------------- fallos

    [Fact]
    public async Task Fallo_DelRadioEnPlenoPaso_PausaDetieneElRotorYAvisa()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        e.Rig.FallaFrecuencia = true;

        // Act
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Pausado);
        s.Instantanea.Motivo.Should().Be(MotivoPausaSeguimiento.FalloRadio);
        s.Instantanea.Radio.Should().Be(EstadoEquipoSeguimiento.Fallo);
        e.Rotor.Paradas.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Fallo_DelRotorEnPlenoPaso_PausaYNoMandaMasOrdenesDeMovimiento()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));
        e.Rotor.FallaMovimiento = true;
        int movimientos = e.Rotor.Movimientos.Count;

        // Act
        await CicloEn(s, e.Aos.AddMinutes(3));
        await CicloEn(s, e.Aos.AddMinutes(4));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Pausado);
        s.Instantanea.Motivo.Should().Be(MotivoPausaSeguimiento.FalloRotor);
        s.Instantanea.Rotor.Should().Be(EstadoEquipoSeguimiento.Fallo);
        e.Rotor.Movimientos.Count.Should().Be(movimientos);
        e.Rotor.Paradas.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Fallo_DelCalculoOrbital_PausaYDetieneElRotor()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        e.Fuente.Falla = true;

        // Act
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Pausado);
        s.Instantanea.Motivo.Should().Be(MotivoPausaSeguimiento.FalloCalculo);
        e.Rotor.Paradas.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task CambioDePerfilDeRadio_DuranteElSeguimiento_PausaYPideConfirmar()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Act
        e.Contexto.CambiarPerfil();
        for (int i = 0; i < 50 && s.Estado != EstadoSeguimiento.Pausado; i++)
        {
            await Task.Delay(20);
        }

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Pausado);
        s.Instantanea.Motivo.Should().Be(MotivoPausaSeguimiento.CambioDePerfil);
    }

    // ---------------------------------------------------------------- modo demo, solo mostrar y simulacion

    [Fact]
    public async Task ModoDemo_ActivadoDuranteElSeguimiento_PausaSinEnviarOrdenesReales()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));
        int ordenes = e.Rig.Llamadas.Count;

        // Act
        e.Demo.Establecer(true);
        await CicloEn(s, e.Aos.AddMinutes(4));

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Pausado);
        s.Instantanea.Motivo.Should().Be(MotivoPausaSeguimiento.ModoDemo);
        e.Rig.Llamadas.Count.Should().Be(ordenes);
    }

    [Fact]
    public async Task ModoDemo_NoPermiteIniciarUnSeguimientoRealPeroSiSoloMostrarOSimulacion()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Demo.Establecer(true);
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento real = await s.IniciarAsync(Solicitud());
        ResultadoOrdenSeguimiento mostrar = await s.IniciarAsync(Solicitud(soloMostrar: true));

        // Assert
        real.Codigo.Should().Be("modo_demo");
        real.CodigoHttp.Should().Be(409);
        mostrar.Exito.Should().BeTrue();
    }

    [Fact]
    public async Task SoloMostrar_CalculaYMuestraSinEnviarNingunaOrdenAlRadioNiAlRotor()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado(soloMostrar: true);

        // Act
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));
        await CicloEn(s, e.Aos.AddMinutes(2));

        // Assert
        e.Rig.Llamadas.Should().BeEmpty();
        e.Rotor.Movimientos.Should().BeEmpty();
        e.ConexionRotor.Conexiones.Should().Be(0);
        s.Instantanea.SoloMostrar.Should().BeTrue();
        s.Instantanea.BajadaHz.Should().BeGreaterThan(0);
        s.Instantanea.DopplerBajadaHz.Should().NotBe(0);
    }

    [Fact]
    public async Task Simulacion_UsaRadioYRotorSimuladosSinTocarLosReales()
    {
        // Arrange
        EntornoSeguimiento e = new();
        ServicioSeguimientoSatelite s = e.Crear();
        await s.IniciarAsync(Solicitud(simulacion: true));

        // Act
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(5));
        await CicloEn(s, e.Aos.AddMinutes(9.8));

        // Assert
        e.Rig.Llamadas.Should().BeEmpty();
        e.Rotor.Movimientos.Should().BeEmpty();
        e.ConexionRotor.Conexiones.Should().Be(0);
        s.Estado.Should().Be(EstadoSeguimiento.Finalizado);
        e.Registro.Resumenes.Should().ContainSingle();
    }

    [Fact]
    public async Task Simulacion_FuncionaConElModoDemoActivoYSinRadioConectado()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Demo.Establecer(true);
        e.Contexto.Conectado = false;
        ServicioSeguimientoSatelite s = e.Crear();

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud(simulacion: true));
        await CicloEn(s, e.Aos.AddSeconds(30));

        // Assert
        r.Exito.Should().BeTrue();
        s.Instantanea.Simulacion.Should().BeTrue();
        s.Instantanea.Radio.Should().Be(EstadoEquipoSeguimiento.Correcto);
    }

    // ---------------------------------------------------------------- convivencia

    [Fact]
    public async Task OrdenesDeFrecuenciaBloqueadas_SoloMientrasElSeguimientoControlaElRadio()
    {
        // Arrange
        EntornoSeguimiento e = new();
        ServicioSeguimientoSatelite s = e.Crear();
        bool inactivo = s.OrdenesDeFrecuenciaBloqueadas;

        // Act
        await s.IniciarAsync(Solicitud());
        bool preparando = s.OrdenesDeFrecuenciaBloqueadas;
        await s.PausarAsync();
        bool pausado = s.OrdenesDeFrecuenciaBloqueadas;

        // Assert
        inactivo.Should().BeFalse();
        preparando.Should().BeTrue();
        pausado.Should().BeFalse();
    }

    [Fact]
    public async Task OrdenesDeFrecuenciaBloqueadas_EnSoloMostrar_NoBloqueanNada()
    {
        // Arrange
        (_, ServicioSeguimientoSatelite s) = await Iniciado(soloMostrar: true);

        // Act & Assert
        s.OrdenesDeFrecuenciaBloqueadas.Should().BeFalse();
    }

    [Fact]
    public async Task Detener_AlTerminarElSeguimientoManual_RestauraYQuedaFinalizado()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(1));

        // Act
        ResultadoOrdenSeguimiento r = await s.DetenerAsync();

        // Assert
        r.Exito.Should().BeTrue();
        s.Estado.Should().Be(EstadoSeguimiento.Finalizado);
        e.Registro.Resumenes[0].Resultado.Should().Be("detenido");
        e.Rig.Split.Should().BeFalse();
    }

    [Fact]
    public async Task Cierre_DuranteUnSeguimiento_DejaElRotorDetenidoYLaTransmisionLiberada()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddMinutes(1));

        // Act
        await s.StopAsync(CancellationToken.None);

        // Assert
        e.Rotor.Paradas.Should().BeGreaterThanOrEqualTo(1);
        e.Coordinador.Liberaciones.Should().NotBeEmpty();
        s.Estado.Should().Be(EstadoSeguimiento.Finalizado);
    }

    [Fact]
    public async Task Ciclo_ConSubidaMuyDistintaMientrasSeTransmite_LaDifiereHastaSoltarElPtt()
    {
        // Arrange
        (EntornoSeguimiento e, ServicioSeguimientoSatelite s) = await Iniciado();
        await CicloEn(s, e.Aos.AddSeconds(-90));
        await CicloEn(s, e.Aos.AddSeconds(30));
        int subidas = e.Rig.EnviadasB.Count();
        e.Coordinador.Transmitiendo = true;

        // Act (salto grande de Doppler en 4 minutos)
        await CicloEn(s, e.Aos.AddMinutes(5));
        int durante = e.Rig.EnviadasB.Count();
        e.Coordinador.Transmitiendo = false;
        await CicloEn(s, e.Aos.AddMinutes(5).AddSeconds(1));
        int despues = e.Rig.EnviadasB.Count();

        // Assert
        durante.Should().Be(subidas, "transmitiendo no se salta la subida mas de 300 Hz");
        s.Instantanea.Avisos.Should().NotBeNull();
        despues.Should().BeGreaterThan(durante);
    }

    // ---------------------------------------------------------------- desfase y offset

    [Fact]
    public async Task Ciclo_ConDesfaseDeTiempoDelRotor_ApuntaAdelantadoEsosSegundos()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Ajustes.Actual.DesfaseTiempoRotorSegundos = 20.0;
        ServicioSeguimientoSatelite s = e.Crear();
        await s.IniciarAsync(Solicitud());
        await CicloEn(s, e.Aos.AddSeconds(-90));

        // Act
        await CicloEn(s, e.Aos.AddMinutes(5));

        // Assert
        double esperado = e.Fuente.Estado(e.Aos.AddMinutes(5).AddSeconds(20)).Posicion.Azimut;
        e.Rotor.Movimientos.Last().Azimut.Should().BeApproximately(esperado, 0.6);
        esperado.Should().BeLessThan(120.0);
    }

    [Fact]
    public async Task Ciclo_ConOffsetDeCalibracion_DesplazaLasFrecuenciasEnviadas()
    {
        // Arrange
        EntornoSeguimiento a = new(conRotor: false);
        EntornoSeguimiento b = new(conRotor: false);
        b.Ajustes.Actual.OffsetDopplerHz = 400;
        ServicioSeguimientoSatelite sa = a.Crear();
        ServicioSeguimientoSatelite sb = b.Crear();
        await sa.IniciarAsync(Solicitud());
        await sb.IniciarAsync(Solicitud());

        // Act
        foreach (ServicioSeguimientoSatelite s in new[] { sa, sb })
        {
            await s.EjecutarCicloAsync(a.Aos.AddSeconds(-90));
            await s.EjecutarCicloAsync(a.Aos.AddSeconds(30));
        }

        // Assert
        (b.Rig.EnviadasA.Last() - a.Rig.EnviadasA.Last()).Should().Be(400);
        (b.Rig.EnviadasB.Last() - a.Rig.EnviadasB.Last()).Should().Be(400);
    }

    // ---------------------------------------------------------------- bucle y vigilante

    [Fact]
    public async Task Bucle_ConSimulacionAcelerada_RecorreElPasoCompletoYTermina()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Ajustes.Actual.IntervaloSegundos = 0.2;
        ServicioSeguimientoSatelite s = e.Crear(bucle: true);

        // Act
        ResultadoOrdenSeguimiento r = await s.IniciarAsync(Solicitud(simulacion: true) with { FactorSimulacion = 600.0 });
        for (int i = 0; i < 150 && s.Estado != EstadoSeguimiento.Finalizado; i++)
        {
            await Task.Delay(100);
        }

        // Assert
        r.Exito.Should().BeTrue();
        s.Estado.Should().Be(EstadoSeguimiento.Finalizado, "el reloj acelerado 600x recorre el paso en pocos segundos");
        e.Registro.Resumenes.Should().ContainSingle();
        e.Rig.Llamadas.Should().BeEmpty("la simulacion no toca el radio real");
    }

    [Fact]
    public async Task Vigilante_SiElBucleDejaDeDarLatido_DetieneElRotorYPausa()
    {
        // Arrange
        EntornoSeguimiento e = new();
        e.Ajustes.Actual.IntervaloSegundos = 0.2;
        ServicioSeguimientoSatelite s = e.Crear(bucle: true);
        s.TiempoMaximoSinLatido = TimeSpan.FromSeconds(1);

        // Act
        await s.IniciarAsync(Solicitud());
        e.Fuente.Bloquea = true;
        for (int i = 0; i < 80 && s.Estado != EstadoSeguimiento.Pausado; i++)
        {
            await Task.Delay(100);
        }

        // Assert
        s.Estado.Should().Be(EstadoSeguimiento.Pausado);
        s.Instantanea.Motivo.Should().Be(MotivoPausaSeguimiento.SinLatido);
        e.Rotor.Paradas.Should().BeGreaterThanOrEqualTo(1);
        await s.StopAsync(CancellationToken.None);
    }
}
