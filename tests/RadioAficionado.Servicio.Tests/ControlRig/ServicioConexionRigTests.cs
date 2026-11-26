using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas de <see cref="ServicioConexionRig"/>, dueno unico del hardware: activacion de perfiles, respaldo nativo,
/// doble apertura de puerto, pruebas de CAT y PTT y supervision del motor. Todo con dobles, sin hardware.
/// </summary>
public sealed class ServicioConexionRigTests
{
    // ---------------------------------------------------------------- activar

    [Fact]
    public async Task ActivarPerfil_Hamlib_ArrancaElMotorYConectaPorLoopback()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.ModoRespaldo.Should().BeFalse();
        entorno.Motor.Arrancados.Should().ContainSingle();
        entorno.Fabrica.Creados.Should().ContainSingle().Which.Tipo.Should().Be("rigctld");
        entorno.Fabrica.Creados[0].Control.Llamadas.Should().Contain("CONECTAR 127.0.0.1:4600");
        entorno.Servicio.Conectado.Should().BeTrue();
        entorno.Servicio.PerfilActivo!.Id.Should().Be(perfil.Id);
        entorno.Servicio.ControlRig.Should().NotBeNull();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.ConectadoHamlib);
    }

    [Fact]
    public async Task ActivarPerfil_GuardaElPerfilActivoParaLaProximaVez()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        (await entorno.Repositorio.ObtenerActivoAsync()).Should().Be(perfil.Id);
    }

    [Fact]
    public async Task ActivarPerfil_CatNativo_UsaElControlDirectoYAvisaDelModoRespaldo()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilNativo());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.ModoRespaldo.Should().BeTrue();
        entorno.Servicio.ModoRespaldo.Should().BeTrue();
        entorno.Motor.Arrancados.Should().BeEmpty();
        entorno.Fabrica.Creados.Single().Tipo.Should().Be("nativo");
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.ConectadoRespaldo);
    }

    [Fact]
    public async Task ActivarPerfil_ElMotorNoArrancaYHayModeloNativo_CaeAutomaticamenteAlRespaldoConAviso()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Motor.Resultado = ResultadoArranqueMotor.Fallido("Hamlib no esta instalado en este equipo.");
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.ModoRespaldo.Should().BeTrue();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.ConectadoRespaldo);
        resultado.Mensaje.Texto.Should().Contain("Hamlib no esta instalado");
        entorno.Fabrica.Creados.Single().Tipo.Should().Be("nativo");
    }

    [Fact]
    public async Task ActivarPerfil_ElMotorNoArrancaYNoHayModeloNativo_FallaConMotorNoDisponible()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Motor.Resultado = ResultadoArranqueMotor.Fallido("Hamlib no esta instalado en este equipo.");
        PerfilRadio sinNativo = EntornoConexionRig.PerfilHamlib() with { ModeloNativo = null };
        await entorno.GuardarAsync(sinNativo);

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(sinNativo.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.MotorNoDisponible);
        entorno.Servicio.Estado.Should().Be(EstadoConexionRig.Error);
        entorno.Servicio.Conectado.Should().BeFalse();
        entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarPerfil_ClienteNoConecta_ParaElMotorYDevuelveElError()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Fabrica.Preparar = (_, control) => control.Fallos["CONECTAR"] = new IOException("rechazado");
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.ErrorConexion);
        entorno.Motor.Paradas.Should().BeGreaterThan(0);
        entorno.Fabrica.Creados.Single().Control.Liberado.Should().BeTrue();
    }

    [Fact]
    public async Task ActivarPerfil_ElMotorEscuchaPeroElRadioNoContesta_FallaConElMotivoYParaElMotor()
    {
        // Arrange: rigctld sigue escuchando aunque no abra el radio (puerto o velocidad mal, radio apagado).
        await using EntornoConexionRig entorno = new();
        entorno.Fabrica.Preparar = (_, control) => control.RetardoEstadoMs = 30_000;
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.RadioNoResponde);
        resultado.Mensaje.Texto.Should().Contain("timeout");
        entorno.Servicio.Conectado.Should().BeFalse();
        entorno.Servicio.PerfilActivo.Should().BeNull();
        entorno.Motor.Paradas.Should().BeGreaterThan(0);
        entorno.Fabrica.Creados.Single().Control.Liberado.Should().BeTrue();
    }

    [Fact]
    public async Task ActivarPerfil_LaPrimeraLecturaFalla_FallaConElMotivoDelError()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Fabrica.Preparar = (_, control) => control.Fallos["ESTADO"] = new IOException("rigctld cerro la conexion");
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Texto.Should().Contain("rigctld cerro la conexion");
        entorno.Servicio.Conectado.Should().BeFalse();
    }

    [Fact]
    public async Task ActivarPerfil_ElRadioContestaALaVerificacion_QuedaConectado()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        entorno.Fabrica.Creados[0].Control.Llamadas.Should().Contain("ESTADO");
    }

    [Fact]
    public async Task ActivarPerfil_Inexistente_DevuelveNoEncontrado()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(Guid.NewGuid());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Resultado.Should().Be(ResultadoOperacionPerfil.NoEncontrado);
    }

    [Fact]
    public async Task ActivarPerfil_Pendiente_NoSePuedeActivar()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio pendiente = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib() with { Estado = EstadoAprobacionPerfil.Pendiente, Origen = OrigenPerfil.Remoto });

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(pendiente.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Resultado.Should().Be(ResultadoOperacionPerfil.Pendiente);
        entorno.Motor.Arrancados.Should().BeEmpty();
        entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarPerfil_PerfilInvalido_NoLlegaAlHardware()
    {
        // Arrange: un perfil con baudios no permitidos que alguien metio directamente en el archivo.
        await using EntornoConexionRig entorno = new();
        PerfilRadio malo = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib() with { Baudios = 12345 });

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(malo.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PerfilInvalido);
        entorno.Comprobador.Comprobados.Should().BeEmpty();
        entorno.Motor.Arrancados.Should().BeEmpty();
        entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarPerfil_PuertoOcupadoPorOtraAplicacion_NoSeAbreNiSeReintenta()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Comprobador.Ocupados["COM3"] = "El puerto COM3 esta ocupado por otro programa.";
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PuertoOcupado);
        resultado.Mensaje.Texto.Should().Contain("ocupado");
        entorno.Comprobador.Comprobados.Should().ContainSingle();
        entorno.Motor.Arrancados.Should().BeEmpty();
        entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarPerfil_PttPorDtrConPuertoPropio_ComprobaQueAmbosPuertosEstenLibres()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Comprobador.Ocupados["COM4"] = "El puerto COM4 esta ocupado.";
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib() with { MetodoPtt = MetodoPttPerfil.Dtr, PuertoPtt = "COM4" });

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        entorno.Comprobador.Comprobados.Should().Equal("COM3", "COM4");
        resultado.Exito.Should().BeFalse();
    }

    [Fact]
    public async Task ActivarPerfil_ConOtroConectado_CierraPorCompletoLaConexionAnteriorAntesDeAbrirLaNueva()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio primero = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("Primero"));
        PerfilRadio segundo = await entorno.GuardarAsync(EntornoConexionRig.PerfilNativo("Segundo"));
        await entorno.Servicio.ActivarPerfilAsync(primero.Id);
        entorno.Bitacora.Clear();

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(segundo.Id);

        // Assert: se libera el primero y se para el motor ANTES de crear el nuevo cliente; el puerto se comprueba libre despues.
        resultado.Exito.Should().BeTrue();
        int disposePrimero = entorno.Bitacora.IndexOf("rigctld:Primero:DISPOSE");
        int pararMotor = entorno.Bitacora.IndexOf("motor:detener");
        int crearSegundo = entorno.Bitacora.IndexOf("fabrica:crear:nativo:Segundo");
        disposePrimero.Should().BeGreaterThanOrEqualTo(0);
        pararMotor.Should().BeGreaterThan(disposePrimero);
        crearSegundo.Should().BeGreaterThan(pararMotor);
        entorno.Servicio.PerfilActivo!.Id.Should().Be(segundo.Id);
        entorno.Fabrica.Creados[0].Control.Liberado.Should().BeTrue();
    }

    [Fact]
    public async Task ActivarPerfil_ElRadioTransmiteYNoSeConfirma_PideConfirmacionYNoCambia()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio primero = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("Primero"));
        PerfilRadio segundo = await entorno.GuardarAsync(EntornoConexionRig.PerfilNativo("Segundo"));
        await entorno.Servicio.ActivarPerfilAsync(primero.Id);
        ControlRigFalso control = entorno.Fabrica.Creados[0].Control;
        await entorno.Servicio.ControlRig!.CambiarPttAsync(true);

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(segundo.Id, confirmado: false);

        // Assert
        resultado.Resultado.Should().Be(ResultadoOperacionPerfil.RequiereConfirmacion);
        resultado.Exito.Should().BeFalse();
        entorno.Servicio.PerfilActivo!.Id.Should().Be(primero.Id);
        control.Liberado.Should().BeFalse();
    }

    [Fact]
    public async Task ActivarPerfil_ElRadioTransmiteYSeConfirma_LiberaElPttAntesDeCambiar()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio primero = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("Primero"));
        PerfilRadio segundo = await entorno.GuardarAsync(EntornoConexionRig.PerfilNativo("Segundo"));
        await entorno.Servicio.ActivarPerfilAsync(primero.Id);
        await entorno.Servicio.ControlRig!.CambiarPttAsync(true);
        entorno.Bitacora.Clear();

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(segundo.Id, confirmado: true);

        // Assert
        resultado.Exito.Should().BeTrue();
        int liberar = entorno.Bitacora.IndexOf("rigctld:Primero:PTT 0");
        int dispose = entorno.Bitacora.IndexOf("rigctld:Primero:DISPOSE");
        liberar.Should().BeGreaterThanOrEqualTo(0);
        dispose.Should().BeGreaterThan(liberar);
    }

    [Fact]
    public async Task ActivarPerfil_Cancelado_DejaElRadioDesconectado()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task> accion = async () => await entorno.Servicio.ActivarPerfilAsync(perfil.Id, false, cts.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
        entorno.Servicio.Conectado.Should().BeFalse();
    }

    [Fact]
    public async Task ActivarPerfil_RigctldExterno_ConectaAlHostIndicado()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio externo = await entorno.GuardarAsync(new PerfilRadio
        {
            Nombre = "Externo",
            TipoConexion = TipoConexionPerfil.RigctldExterno,
            HostRigctld = "localhost",
            PuertoRigctld = 4533
        });

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(externo.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        entorno.Motor.Arrancados.Should().BeEmpty();
        entorno.Fabrica.Creados.Single().Control.Llamadas.Should().Contain("CONECTAR localhost:4533");
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.ConectadoExterno);
    }

    // ---------------------------------------------------------------- cadena de control

    [Fact]
    public async Task ControlActivo_ConTransverter_EnviaLaFrecuenciaDeFi()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib() with { DesplazamientoTransverterHz = 116_000_000 });
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        await entorno.Servicio.ControlRig!.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(144_174_000));

        // Assert
        entorno.Fabrica.Creados[0].Control.Llamadas.Should().Contain("FREQ 28174000");
    }

    [Fact]
    public async Task ControlActivo_SplitSimulado_SeAplicaAlPtt()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib() with { Split = ModoSplit.Simulado, DesplazamientoSplitSimuladoHz = 1500 });
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        ControlRigFalso crudo = entorno.Fabrica.Creados[0].Control;

        // Act
        await entorno.Servicio.ControlRig!.CambiarPttAsync(true);
        await entorno.Servicio.ControlRig.CambiarPttAsync(false);

        // Assert
        crudo.Llamadas.Should().ContainInOrder("FREQ 14075500", "PTT 1", "PTT 0", "FREQ 14074000");
    }

    [Fact]
    public async Task ControlActivo_SplitDelRadio_SeActivaAlConectar()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib() with { Split = ModoSplit.Radio });

        // Act
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        entorno.Fabrica.Creados[0].Control.Llamadas.Should().Contain("SPLIT 1");
    }

    [Fact]
    public async Task ControlActivo_SinSplit_NoTocaElSplitDelRadio()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        entorno.Fabrica.Creados[0].Control.Llamadas.Should().NotContain(l => l.StartsWith("SPLIT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ControlActivo_PttPorDtrConCatNativo_ManejaLaLinea()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilNativo() with { MetodoPtt = MetodoPttPerfil.Dtr });
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        await entorno.Servicio.ControlRig!.CambiarPttAsync(true);

        // Assert
        entorno.Fabrica.Creados[0].Control.Llamadas.Should().Contain("PTTDTR 1");
    }

    [Fact]
    public async Task Diagnostico_LosIntercambiosDelClienteLlegaAlRegistro()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        entorno.Fabrica.Creados[0].Control.EmitirIntercambio("f", "14074000");

        // Assert
        entorno.Servicio.Diagnostico.Obtener().Should().ContainSingle(i => i.Orden == "f" && i.Respuesta == "14074000");
    }

    // ---------------------------------------------------------------- desconectar y eliminar

    [Fact]
    public async Task DesconectarAsync_Conectado_LiberaElControlYParaElMotor()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        await entorno.Servicio.DesconectarAsync();

        // Assert
        entorno.Servicio.Conectado.Should().BeFalse();
        entorno.Servicio.ControlRig.Should().BeNull();
        entorno.Servicio.PerfilActivo.Should().BeNull();
        entorno.Fabrica.Creados[0].Control.Liberado.Should().BeTrue();
        entorno.Motor.Paradas.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task EliminarPerfil_Activo_DesconectaElRadioAntesDeBorrar()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        ResultadoOperacionPerfil resultado = await entorno.Servicio.EliminarPerfilAsync(perfil.Id, confirmado: true);

        // Assert
        resultado.Should().Be(ResultadoOperacionPerfil.Hecho);
        entorno.Servicio.Conectado.Should().BeFalse();
        entorno.Fabrica.Creados[0].Control.Liberado.Should().BeTrue();
        (await entorno.Repositorio.ObtenerAsync(perfil.Id)).Should().BeNull();
    }

    [Fact]
    public async Task EliminarPerfil_SinConfirmar_NoHaceNada()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        ResultadoOperacionPerfil resultado = await entorno.Servicio.EliminarPerfilAsync(perfil.Id, confirmado: false);

        // Assert
        resultado.Should().Be(ResultadoOperacionPerfil.RequiereConfirmacion);
        entorno.Servicio.Conectado.Should().BeTrue();
    }

    // ---------------------------------------------------------------- pruebas de CAT

    [Fact]
    public async Task ProbarCat_NadaConectado_LeeLaFrecuenciaYLiberaLaConexionTemporal()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = EntornoConexionRig.PerfilHamlib();

        // Act
        ResultadoPruebaCat resultado = await entorno.Servicio.ProbarCatAsync(perfil);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.FrecuenciaHz.Should().Be(14_074_000);
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PruebaCatCorrecta);
        entorno.Fabrica.Creados.Single().Control.Liberado.Should().BeTrue();
        entorno.Servicio.Conectado.Should().BeFalse();
        entorno.Motor.Paradas.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task ProbarCat_ElPerfilYaEstaActivo_UsaLaConexionActualSinAbrirOtra()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        ResultadoPruebaCat resultado = await entorno.Servicio.ProbarCatAsync(perfil);

        // Assert
        resultado.Exito.Should().BeTrue();
        entorno.Fabrica.Creados.Should().ContainSingle();
        entorno.Servicio.Conectado.Should().BeTrue();
    }

    [Fact]
    public async Task ProbarCat_HayOtroRadioConectado_LoRechazaSinTocarlo()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio activo = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("Activo"));
        await entorno.Servicio.ActivarPerfilAsync(activo.Id);

        // Act
        ResultadoPruebaCat resultado = await entorno.Servicio.ProbarCatAsync(EntornoConexionRig.PerfilNativo("Otro"));

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.OtroRadioConectado);
        entorno.Servicio.Conectado.Should().BeTrue();
        entorno.Fabrica.Creados.Should().ContainSingle();
    }

    [Fact]
    public async Task ProbarCat_LaLecturaFalla_DevuelveElMotivo()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Fabrica.Preparar = (_, control) => control.Fallos["ESTADO"] = new IOException("la radio no responde");

        // Act
        ResultadoPruebaCat resultado = await entorno.Servicio.ProbarCatAsync(EntornoConexionRig.PerfilHamlib());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PruebaCatFallida);
        resultado.Mensaje.Texto.Should().Contain("la radio no responde");
        entorno.Fabrica.Creados.Single().Control.Liberado.Should().BeTrue();
    }

    [Fact]
    public async Task ProbarCat_LaRadioNoContesta_TerminaEnMenosDe6SegundosConTimeout()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Fabrica.Preparar = (_, control) => control.RetardoEstadoMs = 30_000;
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResultadoPruebaCat resultado = await entorno.Servicio.ProbarCatAsync(EntornoConexionRig.PerfilHamlib());

        // Assert
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(7));
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Texto.Should().Contain("timeout");
    }

    [Fact]
    public async Task ProbarCat_PerfilPendiente_NoSePrueba()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio pendiente = EntornoConexionRig.PerfilHamlib() with { Estado = EstadoAprobacionPerfil.Pendiente };

        // Act
        ResultadoPruebaCat resultado = await entorno.Servicio.ProbarCatAsync(pendiente);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PerfilPendiente);
        entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ProbarCat_PuertoOcupado_DiceElMotivo()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Comprobador.Ocupados["COM3"] = "El puerto COM3 esta ocupado por otro programa.";

        // Act
        ResultadoPruebaCat resultado = await entorno.Servicio.ProbarCatAsync(EntornoConexionRig.PerfilHamlib());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Texto.Should().Contain("ocupado");
        entorno.Fabrica.Creados.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- pruebas de PTT

    [Fact]
    public async Task ProbarPtt_Correcta_TransmiteYLiberaElPtt()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(EntornoConexionRig.PerfilHamlib(), 100);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.PttLiberado.Should().BeTrue();
        entorno.Fabrica.Creados.Single().Control.Llamadas.Should().ContainInOrder("PTT 1", "PTT 0");
        entorno.Fabrica.Creados[0].Control.Estado.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task ProbarPtt_DuracionMuyLarga_SeLimitaA2Segundos()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(EntornoConexionRig.PerfilHamlib(), 60_000);

        // Assert
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3.5));
        resultado.Exito.Should().BeTrue();
    }

    [Fact]
    public async Task ProbarPtt_FallaAlActivar_LiberaIgualmenteElPtt()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        entorno.Fabrica.Preparar = (_, control) => control.Fallos["PTT"] = new InvalidOperationException("sin respuesta");

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(EntornoConexionRig.PerfilHamlib(), 100);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.PttLiberado.Should().BeTrue();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PruebaPttFallida);
        entorno.Fabrica.Creados.Single().Control.Llamadas.Should().Contain("PTT 0");
    }

    [Fact]
    public async Task ProbarPtt_NoSeConfirmaLaLiberacion_DesconectaPorSeguridad()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        entorno.Fabrica.Creados[0].Control.Fallos["PTTOFF"] = new IOException("no libera");

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil, 100);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.PttLiberado.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PttNoLiberado);
        entorno.Servicio.Conectado.Should().BeFalse();
        entorno.Fabrica.Creados[0].Control.Liberado.Should().BeTrue();
    }

    [Fact]
    public async Task ProbarPtt_Vox_NoTocaElHardware()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(EntornoConexionRig.PerfilHamlib() with { MetodoPtt = MetodoPttPerfil.Vox });

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PruebaPttVox);
        entorno.Fabrica.Creados.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- supervision del motor

    [Fact]
    public async Task Motor_SeReiniciaSolo_ElClienteReconectaAlNuevoPuerto()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        ControlRigFalso control = entorno.Fabrica.Creados[0].Control;

        // Act
        entorno.Motor.SimularReinicio(4777);
        await EsperarAsync(() => control.Llamadas.Contains("CONECTAR 127.0.0.1:4777"));

        // Assert
        control.Llamadas.Should().Contain("CONECTAR 127.0.0.1:4777");
        entorno.Servicio.Estado.Should().Be(EstadoConexionRig.Conectado);
    }

    [Fact]
    public async Task Motor_FallaRepetidamente_MuestraMotorNoDisponibleYOfreceElRespaldo()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        List<CambioConexionRig> cambios = new();
        entorno.Servicio.ConexionCambiada += (_, c) => cambios.Add(c);

        // Act
        entorno.Motor.SimularNoDisponible("el motor fallo 5 veces seguidas en 60 s");

        // Assert
        entorno.Servicio.Estado.Should().Be(EstadoConexionRig.Error);
        entorno.Servicio.RespaldoDisponible.Should().BeTrue();
        cambios.Should().Contain(c => c.Mensaje.Codigo == TextosControlRig.Codigos.MotorFallido);
    }

    [Fact]
    public async Task ActivarRespaldo_TrasFallarElMotor_ConectaConElControlDirecto()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        entorno.Motor.SimularNoDisponible("fallo");

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarRespaldoAsync();

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.ModoRespaldo.Should().BeTrue();
        entorno.Fabrica.Creados.Last().Tipo.Should().Be("nativo");
        entorno.Servicio.Conectado.Should().BeTrue();
    }

    [Fact]
    public async Task ActivarRespaldo_SinPerfilActivo_Falla()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarRespaldoAsync();

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.SinRadio);
    }

    // ---------------------------------------------------------------- perfiles, importar y exportar

    [Fact]
    public async Task GuardarPerfil_DesdeFuera_QuedaPendienteYNoSePuedeActivar()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        ResultadoGuardadoPerfil guardado = await entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib(), esLocal: false);
        ResultadoActivacionRig activacion = await entorno.Servicio.ActivarPerfilAsync(guardado.Perfil!.Id);

        // Assert
        guardado.Perfil.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
        activacion.Resultado.Should().Be(ResultadoOperacionPerfil.Pendiente);
    }

    [Fact]
    public async Task AprobarPerfil_LuegoSePuedeActivar()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        ResultadoGuardadoPerfil guardado = await entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib(), esLocal: false);

        // Act
        ResultadoOperacionPerfil aprobacion = await entorno.Servicio.AprobarPerfilAsync(guardado.Perfil!.Id);
        ResultadoActivacionRig activacion = await entorno.Servicio.ActivarPerfilAsync(guardado.Perfil.Id);

        // Assert
        aprobacion.Should().Be(ResultadoOperacionPerfil.Hecho);
        activacion.Exito.Should().BeTrue();
    }

    [Fact]
    public async Task GuardarPerfil_PuertoMaliciosoDesdeFuera_SeRechazaSinLlegarAlHardware()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        ResultadoGuardadoPerfil guardado = await entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib() with { Puerto = "-m 1" }, esLocal: false);

        // Assert
        guardado.Exito.Should().BeFalse();
        entorno.Motor.Arrancados.Should().BeEmpty();
        entorno.Fabrica.Creados.Should().BeEmpty();
        (await entorno.Repositorio.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task ExportarEImportar_OtroEquipo_LosPerfilesQuedanPendientesYSinPuerto()
    {
        // Arrange
        await using EntornoConexionRig origen = new();
        await origen.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));
        string json = await origen.Servicio.ExportarPerfilesAsync();
        await using EntornoConexionRig destino = new();

        // Act
        (IReadOnlyList<PerfilRadio> guardados, IReadOnlyList<string> avisos, MensajeRig mensaje) = await destino.Servicio.ImportarPerfilesAsync(json);

        // Assert
        json.Should().NotContain("COM3");
        guardados.Should().ContainSingle();
        guardados[0].Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
        guardados[0].Puerto.Should().BeEmpty();
        mensaje.Codigo.Should().Be(TextosControlRig.Codigos.ImportacionCorrecta);
        avisos.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ImportarPerfiles_NombreYaExistente_SeRenombra()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));
        string json = await entorno.Servicio.ExportarPerfilesAsync();

        // Act
        (IReadOnlyList<PerfilRadio> guardados, _, _) = await entorno.Servicio.ImportarPerfilesAsync(json);

        // Assert
        guardados.Single().Nombre.Should().Be("HF (2)");
        (await entorno.Repositorio.ListarAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task ImportarPerfiles_ArchivoNoValido_DevuelveMensajeSinGuardarNada()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        (IReadOnlyList<PerfilRadio> guardados, _, MensajeRig mensaje) = await entorno.Servicio.ImportarPerfilesAsync("{ roto");

        // Assert
        guardados.Should().BeEmpty();
        mensaje.Codigo.Should().Be(TextosControlRig.Codigos.ImportacionInvalida);
    }

    [Fact]
    public async Task ProponerPerfil_Ft891_DerivaLosValoresDeSusCapacidades()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        PerfilRadio? perfil = await entorno.Servicio.ProponerPerfilAsync(1036, "HF - FT-891");

        // Assert
        perfil.Should().NotBeNull();
        perfil!.Baudios.Should().Be(38400);
        perfil.BitsDeParada.Should().Be(2);
        perfil.ControlFlujo.Should().Be(ControlFlujoSerie.Hardware);
    }

    [Fact]
    public async Task ProponerPerfil_ModeloSoloDelRespaldo_UsaCatNativo()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        PerfilRadio? perfil = await entorno.Servicio.ProponerPerfilAsync(0, "IC-7400", "IcomIc7400");

        // Assert
        perfil.Should().NotBeNull();
        perfil!.TipoConexion.Should().Be(TipoConexionPerfil.CatNativo);
    }

    [Fact]
    public async Task ProponerPerfil_ModeloInexistente_DevuelveNull()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act & Assert
        (await entorno.Servicio.ProponerPerfilAsync(999999, "X")).Should().BeNull();
    }

    [Fact]
    public async Task ObtenerCatalogo_ListarPuertos_DevuelvenLosDatosDeLosColaboradores()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        CatalogoRadios catalogo = await entorno.Servicio.ObtenerCatalogoAsync();
        IReadOnlyList<PuertoDisponible> puertos = await entorno.Servicio.ListarPuertosAsync();

        // Assert
        catalogo.Modelos.Should().HaveCount(5);
        puertos.Select(p => p.Nombre).Should().Equal("COM3", "COM4");
    }

    [Fact]
    public async Task ActivarUltimoPerfil_ConUnoGuardado_LoActiva()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Repositorio.EstablecerActivoAsync(perfil.Id);

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarUltimoPerfilAsync();

        // Assert
        resultado.Exito.Should().BeTrue();
        entorno.Servicio.PerfilActivo!.Id.Should().Be(perfil.Id);
    }

    [Fact]
    public async Task ActivarUltimoPerfil_SinPerfilActivoGuardado_NoEncontrado()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarUltimoPerfilAsync();

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Resultado.Should().Be(ResultadoOperacionPerfil.NoEncontrado);
    }

    [Fact]
    public async Task ConexionCambiada_AlActivarYDesconectar_NotificaLosCambios()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        List<EstadoConexionRig> estados = new();
        entorno.Servicio.ConexionCambiada += (_, c) => estados.Add(c.Estado);

        // Act
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        await entorno.Servicio.DesconectarAsync();

        // Assert
        estados.Should().ContainInOrder(EstadoConexionRig.Conectando, EstadoConexionRig.Conectado, EstadoConexionRig.Desconectado);
    }

    private static async Task EsperarAsync(Func<bool> condicion, int milisegundos = 3000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite && !condicion())
        {
            await Task.Delay(20);
        }
    }
}
