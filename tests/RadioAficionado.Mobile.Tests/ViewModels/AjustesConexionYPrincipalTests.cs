using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Propagacion;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.Tests.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>Ajustes, pantalla de conexion y ventana principal con el control remoto.</summary>
public sealed class AjustesConexionYPrincipalTests
{
    private sealed class Mundo
    {
        public SesionFalsa Sesion { get; } = new();

        public RelayFalso Relay { get; } = new();

        public RelojManual Reloj { get; } = new();

        public AlmacenLocalEnMemoria Almacen { get; } = new();

        public AlmacenSeguroEnMemoria Seguro { get; } = new();

        public ServicioAjustesMovil Ajustes { get; }

        public ServicioConsumoDatos Consumo { get; }

        public RegistroTransmisionesLocal Registro { get; }

        public TextosMovil Textos { get; } = new();

        public Mock<IRegistroPushMovil> Push { get; } = new();

        public Mock<IConfirmacionBiometrica> Biometria { get; } = new();

        public AjustesMobileViewModel Ajustes_ { get; }

        public PantallaConexionMobileViewModel Conexion { get; }

        public Mundo()
        {
            Ajustes = new ServicioAjustesMovil(Almacen);
            Consumo = new ServicioConsumoDatos(Ajustes, Reloj);
            Registro = new RegistroTransmisionesLocal(Almacen);
            Push.SetupGet(p => p.Disponible).Returns(false);
            Ajustes_ = new AjustesMobileViewModel(Sesion, Ajustes, Consumo, Registro, Push.Object, Relay, Biometria.Object, Almacen, Textos, new HiloUiInmediato());
            Conexion = new PantallaConexionMobileViewModel(Sesion, Ajustes, Seguro, Textos, new HiloUiInmediato());
        }
    }

    // ------------------------------------------------------------------ Ajustes

    [Fact]
    public void Ajustes_CambiarUnValor_SeGuardaYSobreviveAlReinicio()
    {
        // Arrange
        Mundo m = new();

        // Act
        m.Ajustes_.UmbralSwr = 2.5;
        m.Ajustes_.Vibracion = false;
        m.Ajustes_.UnaMano = "derecha";
        m.Ajustes_.ModoPortatil = true;

        // Assert
        AjustesMovil recargados = new ServicioAjustesMovil(m.Almacen).Actuales;
        recargados.UmbralSwr.Should().Be(2.5);
        recargados.Vibracion.Should().BeFalse();
        recargados.UnaMano.Should().Be("derecha");
        recargados.ModoPortatil.Should().BeTrue();
    }

    [Fact]
    public void Ajustes_CambiarElIdioma_CambiaLosTextosEnCalienteYSeGuarda()
    {
        // Arrange
        Mundo m = new();
        string antes = m.Textos["nav.ajustes"];

        // Act
        m.Ajustes_.Idioma = "en";

        // Assert
        antes.Should().Be("Ajustes");
        m.Textos["nav.ajustes"].Should().Be("Settings");
        m.Ajustes.Actuales.Idioma.Should().Be("en");
    }

    [Fact]
    public void Ajustes_IdiomaCambiado_NotificaElIndexadorParaQueLasVistasSeActualicen()
    {
        // Arrange
        TextosMovil textos = new();
        List<string?> cambios = new();
        textos.PropertyChanged += (_, e) => cambios.Add(e.PropertyName);

        // Act
        textos.Idioma = "en";

        // Assert
        cambios.Should().Contain("Item[]");
    }

    [Fact]
    public async Task Ajustes_ActualizarDispositivos_MuestraLaListaConMarcas()
    {
        // Arrange
        Mundo m = new();
        Guid id = Guid.NewGuid();
        m.Sesion.Dispositivos = new List<DispositivoMovilDto> { new(id, "Pixel", "android", DateTime.UtcNow, null, false, true, true) };

        // Act
        await m.Ajustes_.ActualizarDispositivosAsync();

        // Assert
        DispositivoItem item = m.Ajustes_.Dispositivos.Should().ContainSingle().Subject;
        item.EsEste.Should().BeTrue();
        item.Nuevo.Should().BeTrue();
        item.EtiquetaNuevo.Should().Contain("Nuevo");
    }

    [Fact]
    public async Task Ajustes_ListaVaciaOError_MuestraMensajeDeAyuda()
    {
        // Arrange
        Mundo m = new();
        m.Sesion.Dispositivos = null;

        // Act
        await m.Ajustes_.ActualizarDispositivosAsync();

        // Assert
        m.Ajustes_.DispositivosMensaje.Should().Contain("No se pudo cargar");
        m.Ajustes_.DispositivosCargando.Should().BeFalse();
    }

    [Fact]
    public async Task Ajustes_RevocarOtroDispositivo_RecargaLaLista()
    {
        // Arrange
        Mundo m = new();
        Guid id = Guid.NewGuid();
        DispositivoItem otro = new(id, "Tablet", "android", false, false, false, null);

        // Act
        await m.Ajustes_.RevocarAsync(otro);

        // Assert
        m.Sesion.Revocados.Should().Equal(id);
    }

    [Fact]
    public async Task Ajustes_RevocarEsteTelefono_VuelveAlInicioDeSesion()
    {
        // Arrange
        Mundo m = new();
        int cierres = 0;
        m.Ajustes_.SesionCerrada += () => cierres++;

        // Act
        await m.Ajustes_.RevocarAsync(new DispositivoItem(Guid.NewGuid(), "Este", "android", true, false, false, null));

        // Assert
        cierres.Should().Be(1);
    }

    [Fact]
    public async Task Ajustes_CerrarSesionEnTodos_RevocaYVuelveAlInicio()
    {
        // Arrange
        Mundo m = new();
        int cierres = 0;
        m.Ajustes_.SesionCerrada += () => cierres++;

        // Act
        await m.Ajustes_.RevocarTodosAsync();

        // Assert
        m.Sesion.RevocacionesTotales.Should().Be(1);
        cierres.Should().Be(1);
    }

    [Fact]
    public async Task Ajustes_CerrarSesion_RevocaEnElServidor_PeroSalirDeLaDemoNoContactaConNadie()
    {
        // Arrange
        Mundo real = new();
        Mundo demo = new();
        demo.Relay.EsDemo = true;

        // Act
        await real.Ajustes_.CerrarSesionAsync();
        await demo.Ajustes_.CerrarSesionAsync();

        // Assert
        real.Sesion.Cierres.Should().Be(1);
        demo.Sesion.Cierres.Should().Be(0);
    }

    [Fact]
    public async Task Ajustes_PushNoDisponible_ExplicaQueEstaPendienteYNoRegistraNada()
    {
        // Arrange
        Mundo m = new();

        // Act
        await m.Ajustes_.AlternarPushAsync();

        // Assert
        m.Ajustes_.PushMensaje.Should().Contain("aún no están disponibles");
        m.Sesion.PushRegistrado.Should().Be("sin-registrar");
    }

    [Fact]
    public async Task Ajustes_PushDisponible_ActivaYDesactivaElRegistro()
    {
        // Arrange
        Mundo m = new();
        m.Push.SetupGet(p => p.Disponible).Returns(true);
        m.Push.Setup(p => p.ObtenerTokenAsync(It.IsAny<CancellationToken>())).ReturnsAsync("token-fcm");

        // Act
        await m.Ajustes_.AlternarPushAsync();
        string? activado = m.Sesion.PushRegistrado;
        await m.Ajustes_.AlternarPushAsync();

        // Assert
        activado.Should().Be("token-fcm");
        m.Sesion.PushRegistrado.Should().BeNull();
        m.Ajustes.Actuales.NotificacionesPush.Should().BeFalse();
    }

    [Fact]
    public void Ajustes_ConsumoDeDatos_MuestraSesionYDia()
    {
        // Arrange
        Mundo m = new();

        // Act
        m.Consumo.SumarRecibidos(1_572_864);
        m.Consumo.SumarEnviados(1024);

        // Assert
        m.Ajustes_.ConsumoSesionTexto.Should().Contain("1.5 MB").And.Contain("1.0 KB");
        m.Ajustes_.ConsumoDiaTexto.Should().Contain("1.5 MB");
    }

    [Fact]
    public void Ajustes_ExportarRegistro_NoIncluyeDatosDeAcceso()
    {
        // Arrange
        Mundo m = new();
        m.Registro.Anotar(new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc), 12.5, "usuario");

        // Act
        m.Ajustes_.ExportarRegistro();

        // Assert
        string export = m.Almacen.Contenido["registro-tx-export"];
        export.Should().Contain("inicio_utc,duracion_s,causa").And.Contain("12.5").And.Contain("usuario");
        export.Should().NotContainAny("token", "cred", "contrasena", "password");
        m.Ajustes_.RegistroMensaje.Should().Contain("1");
    }

    // ------------------------------------------------------------------ Consumo, registro y alertas

    [Fact]
    public void Consumo_AlCambiarDeDia_ReiniciaElContadorDiario()
    {
        // Arrange
        RelojManual reloj = new();
        ServicioConsumoDatos consumo = new(new ServicioAjustesMovil(new AlmacenLocalEnMemoria()), reloj);
        consumo.SumarRecibidos(5000);

        // Act
        reloj.Avanzar(TimeSpan.FromHours(13));
        long hoy = consumo.RecibidosDia;

        // Assert
        hoy.Should().Be(0);
        consumo.RecibidosSesion.Should().Be(5000);
    }

    [Fact]
    public void Consumo_ReiniciarSesion_PoneALaCeroSoloLaSesion()
    {
        // Arrange
        ServicioConsumoDatos consumo = new(new ServicioAjustesMovil(new AlmacenLocalEnMemoria()), new RelojManual());
        consumo.SumarRecibidos(100);

        // Act
        consumo.ReiniciarSesion();

        // Assert
        consumo.RecibidosSesion.Should().Be(0);
        consumo.RecibidosDia.Should().Be(100);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5_242_880, "5.0 MB")]
    [InlineData(-5, "0 B")]
    public void FormatoDatos_Bytes_EsLegible(long bytes, string esperado)
    {
        // Act
        string texto = FormatoDatos.Bytes(bytes);

        // Assert
        texto.Should().Be(esperado);
    }

    [Fact]
    public void Alertas_Avisar_GuardaTextoConHoraYMaximoDe50()
    {
        // Arrange
        RelojManual reloj = new();
        ServicioAlertasMovil alertas = new(reloj, new VibracionNula(), new ServicioAjustesMovil(new AlmacenLocalEnMemoria()));

        // Act
        for (int i = 0; i < 60; i++)
        {
            alertas.Avisar("alerta " + i);
        }

        // Assert
        alertas.Alertas.Should().HaveCount(50);
        alertas.Alertas[0].Texto.Should().Be("alerta 59");
        alertas.Alertas[0].HoraUtc.Should().Be(reloj.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public void Alertas_Vibracion_SoloSiElUsuarioLaTieneActiva()
    {
        // Arrange
        Mock<IVibracion> vibracion = new();
        ServicioAjustesMovil ajustes = new(new AlmacenLocalEnMemoria());
        ServicioAlertasMovil alertas = new(new RelojManual(), vibracion.Object, ajustes);

        // Act
        alertas.Avisar("a", vibrar: true);
        ajustes.Actuales.Vibracion = false;
        alertas.Avisar("b", vibrar: true);

        // Assert
        vibracion.Verify(v => v.Vibrar(It.IsAny<IReadOnlyList<int>>()), Times.Once);
    }

    [Fact]
    public void Alertas_Borrar_LasVacia()
    {
        // Arrange
        ServicioAlertasMovil alertas = new(new RelojManual(), new VibracionNula(), new ServicioAjustesMovil(new AlmacenLocalEnMemoria()));
        alertas.Avisar("x");

        // Act
        alertas.Borrar();

        // Assert
        alertas.Alertas.Should().BeEmpty();
    }

    [Fact]
    public void RegistroTransmisiones_Persiste_YRecortaA500()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        RegistroTransmisionesLocal registro = new(almacen);

        // Act
        for (int i = 0; i < 510; i++)
        {
            registro.Anotar(DateTime.UtcNow, i, "usuario");
        }

        // Assert
        new RegistroTransmisionesLocal(almacen).Entradas.Should().HaveCount(500);
    }

    [Fact]
    public void RegistroTransmisiones_JsonDanado_ArrancaVacio()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        almacen.Guardar("registro-tx", "{{{");

        // Act
        RegistroTransmisionesLocal registro = new(almacen);

        // Assert
        registro.Entradas.Should().BeEmpty();
    }

    [Fact]
    public void Ajustes_JsonDanadoOFueraDeRango_SeNormaliza()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        almacen.Guardar("ajustes", """{"lineasPorSegundo":99,"umbralSwr":0,"unaMano":"arriba","idioma":"fr","servidor":""}""");

        // Act
        AjustesMovil a = new ServicioAjustesMovil(almacen).Actuales;

        // Assert
        a.LineasPorSegundo.Should().Be(10);
        a.UmbralSwr.Should().Be(3.0);
        a.UnaMano.Should().Be("ninguno");
        a.Idioma.Should().Be("es");
        a.Servidor.Should().Be(InformacionApp.ServidorPorDefecto);
        new ServicioAjustesMovil(new AlmacenLocalEnMemoria()).Actuales.BajoConsumo.Should().BeFalse();
        almacen.Guardar("ajustes", "no json");
        new ServicioAjustesMovil(almacen).Actuales.Servidor.Should().Be(InformacionApp.ServidorPorDefecto);
    }

    [Fact]
    public void AlmacenLocalArchivo_GuardaYLee_YRechazaClavesPeligrosas()
    {
        // Arrange
        string carpeta = Path.Combine(Path.GetTempPath(), "almacen_" + Guid.NewGuid().ToString("N"));
        AlmacenLocalArchivo almacen = new(carpeta);

        try
        {
            // Act
            almacen.Guardar("ajustes", "hola");
            string? leido = almacen.Leer("ajustes");
            Action traversal = () => almacen.Leer("../secreto");

            // Assert
            leido.Should().Be("hola");
            almacen.Leer("no-existe").Should().BeNull();
            traversal.Should().Throw<ArgumentException>();
        }
        finally
        {
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, true);
            }
        }
    }

    [Fact]
    public async Task AlmacenSeguroNoDisponible_NuncaGuardaNada()
    {
        // Arrange
        AlmacenSeguroNoDisponible almacen = new();

        // Act
        bool guardado = await almacen.GuardarAsync("sesion", "secreto");
        string? leido = await almacen.LeerAsync("sesion");

        // Assert
        almacen.Disponible.Should().BeFalse();
        guardado.Should().BeFalse();
        leido.Should().BeNull();
    }

    // ------------------------------------------------------------------ Pantalla de conexion

    [Fact]
    public async Task Conexion_LoginCorrecto_BorraLaContrasenaDeLaPantallaYAvisa()
    {
        // Arrange
        Mundo m = new();
        m.Conexion.Usuario = "ea4abc";
        m.Conexion.Contrasena = "Secreta1!";
        int inicios = 0;
        m.Conexion.SesionIniciada += () => inicios++;

        // Act
        await m.Conexion.IniciarSesionAsync();

        // Assert
        inicios.Should().Be(1);
        m.Conexion.Contrasena.Should().BeEmpty();
        m.Sesion.UltimoLogin!.Value.Contrasena.Should().Be("Secreta1!");
        m.Ajustes.Actuales.NombreDispositivo.Should().Be(m.Conexion.NombreDispositivo);
    }

    [Theory]
    [InlineData(MotivoSesion.Credenciales, "Usuario o contraseña incorrectos")]
    [InlineData(MotivoSesion.VersionAntigua, "Actualiza la app")]
    [InlineData(MotivoSesion.Red, "No se puede contactar")]
    [InlineData(MotivoSesion.Certificado, "certificado")]
    [InlineData(MotivoSesion.Servidor, "https://")]
    [InlineData(MotivoSesion.Datos, "Rellena")]
    public async Task Conexion_Fallos_MuestranUnErrorClaroYNoAvisan(MotivoSesion motivo, string fragmento)
    {
        // Arrange
        Mundo m = new();
        m.Sesion.ResultadoLogin = new ResultadoSesion(false, motivo);
        int inicios = 0;
        m.Conexion.SesionIniciada += () => inicios++;

        // Act
        await m.Conexion.IniciarSesionAsync();

        // Assert
        inicios.Should().Be(0);
        m.Conexion.Error.Should().Contain(fragmento);
        m.Conexion.Contrasena.Should().BeEmpty();
        m.Conexion.Cargando.Should().BeFalse();
    }

    [Fact]
    public async Task Conexion_Bloqueado_IndicaElTiempoDeEspera()
    {
        // Arrange
        Mundo m = new();
        m.Sesion.ResultadoLogin = new ResultadoSesion(false, MotivoSesion.Bloqueado, 300);

        // Act
        await m.Conexion.IniciarSesionAsync();

        // Assert
        m.Conexion.Error.Should().Contain("300");
    }

    [Fact]
    public void Conexion_SinAlmacenSeguro_AvisaDeQueHabraQueIniciarSesionCadaVez()
    {
        // Arrange
        Mundo m = new();
        m.Seguro.DisponibleSimulado = false;

        // Act
        PantallaConexionMobileViewModel pantalla = new(m.Sesion, m.Ajustes, m.Seguro, m.Textos, new HiloUiInmediato());

        // Assert
        pantalla.Aviso.Should().Contain("almacén seguro");
    }

    [Fact]
    public void Conexion_SesionCaducada_ExplicaElMotivo()
    {
        // Arrange
        Mundo m = new();

        // Act
        m.Conexion.MostrarSesionCaducada();

        // Assert
        m.Conexion.Error.Should().Contain("caducado").And.Contain("revocado").And.Contain("contraseña");
    }

    [Fact]
    public void Conexion_Demo_AvisaYNoContactaConElServidor()
    {
        // Arrange
        Mundo m = new();
        int demos = 0;
        m.Conexion.DemoElegida += () => demos++;

        // Act
        m.Conexion.UsarDemo();

        // Assert
        demos.Should().Be(1);
        m.Sesion.UltimoLogin.Should().BeNull();
    }

    // ------------------------------------------------------------------ Ventana principal

    private static VentanaPrincipalMobileViewModel CrearPrincipal(Mundo m, out PanelWaterfallMobileViewModel espectro, out RadioSimulada simulada)
    {
        HiloUiInmediato ui = new();
        simulada = new RadioSimulada(m.Reloj);
        ConmutadorRelay conmutador = new(m.Relay, simulada);
        ServicioAlertasMovil alertas = new(m.Reloj, new VibracionNula(), m.Ajustes);
        PanelRadioMobileViewModel radio = new(conmutador, m.Textos, m.Ajustes, m.Registro, alertas, m.Biometria.Object, new VibracionNula(), new PantallaEncendidaNula(), ui, m.Reloj);
        espectro = new PanelWaterfallMobileViewModel(conmutador, m.Textos, m.Ajustes, m.Consumo, ui);
        PanelDecodificacionesMobileViewModel decod = new(conmutador, m.Textos, m.Ajustes, m.Almacen, ui, m.Sesion);
        AjustesMobileViewModel ajustesVm = new(m.Sesion, m.Ajustes, m.Consumo, m.Registro, m.Push.Object, conmutador, m.Biometria.Object, m.Almacen, m.Textos, ui);
        RemotosMovil remotos = new(m.Conexion, radio, espectro, decod, ajustesVm, m.Textos, m.Sesion, conmutador, alertas);
        return new VentanaPrincipalMobileViewModel(
            NullLogger<VentanaPrincipalMobileViewModel>.Instance,
            new PanelLogbookMobileViewModel(new Mock<IRepositorioQso>().Object, new Mock<IServicioConfiguracion>().Object, NullLogger<PanelLogbookMobileViewModel>.Instance),
            new PanelMapaMobileViewModel(new Mock<IRepositorioQso>().Object, NullLogger<PanelMapaMobileViewModel>.Instance),
            new PanelPropagacionMobileViewModel(new Mock<IServicioPropagacion>().Object, NullLogger<PanelPropagacionMobileViewModel>.Instance),
            null,
            remotos);
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        DateTime limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicion())
        {
            if (DateTime.UtcNow > limite)
            {
                throw new TimeoutException();
            }

            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Principal_SinSesionGuardada_MuestraLaPantallaDeConexion()
    {
        // Arrange
        Mundo m = new();
        m.Sesion.Estado = EstadoSesion.SinSesion;
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out _, out _);

        // Act
        await vm.InicializarAsync();

        // Assert
        vm.MostrarConexion.Should().BeTrue();
    }

    [Fact]
    public async Task Principal_ConSesionGuardada_EntraDirectoAlPanelYSuscribeDecodificaciones()
    {
        // Arrange
        Mundo m = new();
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out _, out _);

        // Act
        await vm.InicializarAsync();

        // Assert
        vm.MostrarConexion.Should().BeFalse();
        m.Relay.SuscripcionesDecodificaciones.Should().Contain(true);
    }

    [Fact]
    public async Task Principal_SesionTerminadaPorElServidor_VuelveALaConexionExplicandoElMotivo()
    {
        // Arrange
        Mundo m = new();
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out _, out _);
        await vm.InicializarAsync();

        // Act
        m.Sesion.Terminar();
        await EsperarAsync(() => vm.MostrarConexion);

        // Assert
        m.Conexion.Error.Should().Contain("caducado");
    }

    [Fact]
    public async Task Principal_Demo_ArrancaLaRadioSimuladaYSeMarca()
    {
        // Arrange
        Mundo m = new();
        m.Sesion.Estado = EstadoSesion.SinSesion;
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out _, out RadioSimulada simulada);
        await vm.InicializarAsync();

        // Act
        m.Conexion.UsarDemo();
        await EsperarAsync(() => !vm.MostrarConexion);

        // Assert
        vm.Remotos!.Radio.EsDemo.Should().BeTrue();
        simulada.Estado.Should().Be(EstadoConexionRelay.Conectado);
        m.Sesion.UltimoLogin.Should().BeNull();
    }

    [Fact]
    public async Task Principal_SalirDeLaDemo_VuelveAlInicioYDesconectaLaSimulada()
    {
        // Arrange
        Mundo m = new();
        m.Sesion.Estado = EstadoSesion.SinSesion;
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out _, out RadioSimulada simulada);
        m.Conexion.UsarDemo();
        await EsperarAsync(() => !vm.MostrarConexion);

        // Act
        await vm.Remotos!.Ajustes.CerrarSesionAsync();
        await EsperarAsync(() => vm.MostrarConexion);

        // Assert
        simulada.Estado.Should().Be(EstadoConexionRelay.Desconectado);
        m.Sesion.Cierres.Should().Be(0);
    }

    [Fact]
    public async Task Principal_PestanaEspectro_PideEspectroSoloMientrasEstaAbierta()
    {
        // Arrange
        Mundo m = new();
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out PanelWaterfallMobileViewModel espectro, out _);
        await vm.InicializarAsync();

        // Act
        vm.PestanaSeleccionada = 1;
        await EsperarAsync(() => espectro.Activo);
        vm.PestanaSeleccionada = 4;
        await EsperarAsync(() => !espectro.Activo);

        // Assert
        m.Relay.SuscripcionesEspectro.Select(s => s.Activa).Should().EndWith(false);
        m.Relay.SuscripcionesEspectro.Should().Contain(s => s.Activa);
    }

    [Fact]
    public async Task Principal_SegundoPlano_LiberaElPttYDejaDeRecibir()
    {
        // Arrange
        Mundo m = new();
        m.Ajustes.Actuales.AvisoRemotoAceptado = true;
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out PanelWaterfallMobileViewModel espectro, out _);
        await vm.InicializarAsync();
        m.Relay.Responder = (tipo, _) => tipo == TipoComandoRig.CambiarPtt
            ? RespuestaRemotoRig.Exito(Guid.NewGuid(), new Dictionary<string, string> { ["limiteSegundos"] = "180" })
            : RespuestaRemotoRig.Exito(Guid.NewGuid());
        m.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000));
        await vm.Remotos!.Radio.ArmarPttAsync();
        await vm.Remotos.Radio.PulsarPttAsync();

        // Act
        await vm.AlPasarASegundoPlanoAsync();

        // Assert
        vm.Remotos.Radio.PttActivo.Should().BeFalse();
        m.Relay.Comandos.Where(c => c.Tipo == TipoComandoRig.CambiarPtt).Select(c => c.Payload!["valor"]).Should().Equal("true", "false");
        m.Relay.SuscripcionesDecodificaciones.Last().Should().BeFalse();
    }

    [Fact]
    public void Principal_SinRemotos_ConservaLasPestanasDeSiempre()
    {
        // Act
        VentanaPrincipalMobileViewModel vm = new(
            NullLogger<VentanaPrincipalMobileViewModel>.Instance,
            new PanelLogbookMobileViewModel(new Mock<IRepositorioQso>().Object, new Mock<IServicioConfiguracion>().Object, NullLogger<PanelLogbookMobileViewModel>.Instance),
            new PanelMapaMobileViewModel(new Mock<IRepositorioQso>().Object, NullLogger<PanelMapaMobileViewModel>.Instance),
            new PanelPropagacionMobileViewModel(new Mock<IServicioPropagacion>().Object, NullLogger<PanelPropagacionMobileViewModel>.Instance));

        // Assert
        vm.Remotos.Should().BeNull();
        vm.MostrarConexion.Should().BeFalse();
        vm.PanelLogbook.Should().NotBeNull();
    }

    [Fact]
    public async Task Principal_Alertas_ApareceLaUltimaEnLaCabecera()
    {
        // Arrange
        Mundo m = new();
        VentanaPrincipalMobileViewModel vm = CrearPrincipal(m, out _, out _);

        // Act
        vm.Remotos!.Alertas.Avisar("La radio de casa se ha desconectado.");

        // Assert
        vm.HayAlertas.Should().BeTrue();
        vm.UltimaAlerta.Should().Contain("desconectado");
        await Task.CompletedTask;
    }
}
