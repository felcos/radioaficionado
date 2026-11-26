using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Correo;

namespace RadioAficionado.Infraestructura.Tests.Correo;

/// <summary>Sesiones completas contra el servidor simulado, con el buzon real (SQLite y cifrado).</summary>
[Trait("Category", "Integration")]
public sealed class SesionCorreoIntegracionTests : IDisposable
{
    private readonly BuzonDePruebas _buzon = new();
    private readonly CodecMensajeB2f _codec = new();
    private readonly ServidorB2fSimulado _servidor;
    private readonly ConfiguracionCorreo _config = new() { Indicativo = "EA4ABC", ModoDemostracion = true };
    private readonly Mock<IAlmacenCredenciales> _credenciales = new();
    private readonly Mock<IVerificadorPasarela> _verificador = new();
    private readonly Mock<IControlTransporteRadio> _radio = new();
    private readonly ServicioBuzon _servicioBuzon;

    public SesionCorreoIntegracionTests()
    {
        _servidor = new ServidorB2fSimulado(_codec);
        _servicioBuzon = new ServicioBuzon(_buzon.Repositorio, _codec, new EstimadorEnvio(), () => _config);
        _credenciales.Setup(c => c.ObtenerAsync(ServicioExterno.Winlink, "EA4ABC", "password", It.IsAny<CancellationToken>())).ReturnsAsync("clave-guardada");
        _verificador.Setup(v => v.VerificarAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new VerificacionPasarela("Confirmado", "H", null));
    }

    public void Dispose() => _buzon.Dispose();

    private ServicioSesionCorreo Crear(IPasarelaCorreo? pasarela = null, Func<bool>? hayRed = null, CancellationToken parada = default)
    {
        Mock<IProveedorPasarela> proveedor = new();
        proveedor.Setup(p => p.Obtener(It.IsAny<bool>())).Returns(pasarela ?? new PasarelaSimulada(_servidor, _codec));
        return new ServicioSesionCorreo(() => _config, _buzon.Repositorio, _servicioBuzon, _credenciales.Object, proveedor.Object, _verificador.Object, _radio.Object, hayRed, parada);
    }

    private async Task<List<MensajeCorreo>> EncolarAsync(int cantidad)
    {
        List<MensajeCorreo> encolados = [];
        for (int i = 0; i < cantidad; i++)
        {
            MensajeCorreo mensaje = new() { Asunto = "Mensaje " + i, Cuerpo = "cuerpo " + i, Destinos = ["EA4DEF"] };
            ResultadoEncolado resultado = await _servicioBuzon.EncolarAsync(mensaje);
            resultado.Encolado.Should().BeTrue();
            encolados.Add(mensaje);
        }

        return encolados;
    }

    private void PublicarEntrantes(int cantidad, int desde = 0)
    {
        for (int i = desde; i < desde + cantidad; i++)
        {
            _servidor.Publicar(BuzonDePruebas.Mensaje("REMOTO" + i.ToString("D6"), CarpetaCorreo.Entrada, "Entrante " + i));
        }
    }

    [Fact]
    public async Task Sesion_VeinteEnviadosYVeinteRecibidos_SinPerdidasNiDuplicadosAunqueSeRepita()
    {
        // Arrange
        await EncolarAsync(20);
        PublicarEntrantes(20);
        _servidor.ReentregarTodo = true;
        ServicioSesionCorreo servicio = Crear();

        // Act
        SesionCorreo primera = await servicio.IniciarAsync(null);
        SesionCorreo segunda = await servicio.IniciarAsync(null);
        IReadOnlyList<ResumenMensajeCorreo> entrada = await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 100);
        IReadOnlyList<ResumenMensajeCorreo> enviados = await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Enviados, 0, 100);

        // Assert
        primera.Resultado.Should().Be(ResultadoSesionCorreo.Correcta);
        primera.Enviados.Should().Be(20);
        primera.Recibidos.Should().Be(20);
        segunda.Recibidos.Should().Be(0, "la repeticion no duplica");
        entrada.Should().HaveCount(20);
        entrada.Select(m => m.Mid).Distinct().Should().HaveCount(20);
        enviados.Should().HaveCount(20);
        _servidor.Aceptados.Should().HaveCount(20);
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Sesion_CredencialesRechazadas_TerminaConElMotivoYLosMensajesSiguenEnCola()
    {
        // Arrange
        await EncolarAsync(3);
        _servidor.ContrasenaEsperada = "otra";
        _config.ModoDemostracion = true;

        // Act
        SesionCorreo sesion = await Crear().IniciarAsync(null);

        // Assert
        sesion.Resultado.Should().Be(ResultadoSesionCorreo.Fallida);
        sesion.Causa.Should().Be(CausasCorreo.CredencialesRechazadas);
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().HaveCount(3);
    }

    [Fact]
    public async Task Sesion_CortadaAMedias_EntregaLoParcialYLaSiguienteCompletaSinRepetir()
    {
        // Arrange
        await EncolarAsync(5);
        _servidor.CortarTrasSubir = 2;
        ServicioSesionCorreo servicio = Crear();

        // Act
        SesionCorreo primera = await servicio.IniciarAsync(null);
        int pendientesTrasCorte = (await _buzon.Repositorio.ObtenerColaAsync()).Count;
        _servidor.CortarTrasSubir = null;
        SesionCorreo segunda = await servicio.IniciarAsync(null);

        // Assert
        primera.Resultado.Should().Be(ResultadoSesionCorreo.Parcial);
        primera.Enviados.Should().Be(2);
        pendientesTrasCorte.Should().Be(3);
        segunda.Enviados.Should().Be(3);
        _servidor.Aceptados.Should().HaveCount(5);
    }

    [Fact]
    public async Task Sesion_SinConexionDelServidor_FallaYNoPierdeNada()
    {
        // Arrange
        await EncolarAsync(2);
        _servidor.SinConexion = true;

        // Act
        SesionCorreo sesion = await Crear().IniciarAsync(null);

        // Assert
        sesion.Causa.Should().Be(CausasCorreo.SinConexion);
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task Sesion_TerminaRegistradaEnLaBitacora()
    {
        // Arrange
        await EncolarAsync(1);

        // Act
        SesionCorreo sesion = await Crear().IniciarAsync(null);
        IReadOnlyList<SesionCorreo> bitacora = await _buzon.Repositorio.ListarSesionesAsync(10);

        // Assert
        bitacora.Should().ContainSingle().Which.Id.Should().Be(sesion.Id);
        bitacora[0].Fin.Should().NotBeNull();
    }

    [Fact]
    public async Task Sesion_SinIndicativo_NoEmpiezaYNoToca()
    {
        // Arrange
        _config.Indicativo = string.Empty;
        await EncolarAsync(1);

        // Act
        Func<Task> accion = () => Crear().IniciarAsync(null);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("sin_indicativo");
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().HaveCount(1);
        (await _buzon.Repositorio.ListarSesionesAsync(10)).Should().BeEmpty();
    }

    [Fact]
    public async Task Sesion_FaltaContrasena_NoEmpieza()
    {
        // Arrange
        _config.ModoDemostracion = false;
        _config.GuardarContrasena = false;

        // Act
        Func<Task> accion = () => Crear().IniciarAsync(null);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("falta_contrasena");
    }

    [Fact]
    public async Task Sesion_ContrasenaNoGuardada_SeUsaLaTemporalYNuncaSeLeeElAlmacen()
    {
        // Arrange
        _config.ModoDemostracion = false;
        _config.GuardarContrasena = false;
        Mock<IPasarelaCorreo> pasarela = new();
        pasarela.Setup(p => p.EjecutarSesionAsync(It.IsAny<SolicitudSesionPasarela>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoPasarela(ResultadoPasarela.SinFallo, [], [], 0, 0, null));

        // Act
        await Crear(pasarela.Object).IniciarAsync("temporal-1");

        // Assert
        pasarela.Verify(p => p.EjecutarSesionAsync(It.Is<SolicitudSesionPasarela>(s => s.Contrasena == "temporal-1"), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
        _credenciales.Verify(c => c.ObtenerAsync(It.IsAny<ServicioExterno>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("NoExiste", "pasarela_ausente")]
    [InlineData("NoEsperado", "pasarela_no_esperada")]
    [InlineData("PrimerUso", "huella_cambiada")]
    [InlineData("Cambiado", "huella_cambiada")]
    public async Task Sesion_PasarelaNoVerificada_NoEmpiezaConLaCausa(string estado, string causa)
    {
        // Arrange
        _config.ModoDemostracion = false;
        _verificador.Setup(v => v.VerificarAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new VerificacionPasarela(estado, "H", null));
        await EncolarAsync(1);

        // Act
        Func<Task> accion = () => Crear().IniciarAsync(null);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be(causa);
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().HaveCount(1);
    }

    [Fact]
    public async Task Sesion_InternetSinRed_NoEmpiezaYExplicaLaCausa()
    {
        // Arrange
        _config.ModoDemostracion = false;

        // Act
        Func<Task> accion = () => Crear(hayRed: () => false).IniciarAsync(null);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("sin_conexion");
    }

    [Fact]
    public async Task Sesion_RadioSinAvisoLegal_NoTransmite()
    {
        // Arrange
        _config.ModoDemostracion = false;
        _config.Transporte = TransporteCorreo.Packet;
        _config.AvisoLegalAceptado = false;

        // Act
        Func<Task> accion = () => Crear().IniciarAsync(null);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("aviso_legal_pendiente");
        _radio.Verify(r => r.Reservar(It.IsAny<TransporteCorreo>(), It.IsAny<TimeSpan>(), out It.Ref<string?>.IsAny), Times.Never);
    }

    [Fact]
    public async Task Sesion_TransporteNoDisponible_ExplicaLaCausaDelTransporte()
    {
        // Arrange
        _config.ModoDemostracion = false;
        _config.Transporte = TransporteCorreo.Packet;
        _config.AvisoLegalAceptado = true;
        _radio.Setup(r => r.ConsultarAsync(TransporteCorreo.Packet, It.IsAny<CancellationToken>())).ReturnsAsync(new DisponibilidadTransporte(false, "tnc_sin_respuesta"));

        // Act
        Func<Task> accion = () => Crear().IniciarAsync(null);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("tnc_sin_respuesta");
    }

    [Fact]
    public async Task Sesion_RadioConReserva_SeLiberaAlTerminarAunqueFalle()
    {
        // Arrange
        _config.ModoDemostracion = false;
        _config.Transporte = TransporteCorreo.Packet;
        _config.AvisoLegalAceptado = true;
        _radio.Setup(r => r.ConsultarAsync(TransporteCorreo.Packet, It.IsAny<CancellationToken>())).ReturnsAsync(new DisponibilidadTransporte(true, null));
        Mock<IDisposable> reserva = new();
        string? ocupado = null;
        _radio.Setup(r => r.Reservar(TransporteCorreo.Packet, It.IsAny<TimeSpan>(), out ocupado)).Returns(reserva.Object);
        Mock<IPasarelaCorreo> pasarela = new();
        pasarela.Setup(p => p.EjecutarSesionAsync(It.IsAny<SolicitudSesionPasarela>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("fallo inesperado"));
        await EncolarAsync(2);

        // Act
        Func<Task> accion = () => Crear(pasarela.Object).IniciarAsync(null);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
        reserva.Verify(r => r.Dispose(), Times.Once);
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().HaveCount(2, "lo que quedo enviando vuelve a la cola");
    }

    [Fact]
    public async Task Sesion_RadioReservadaPorOtraFuncion_NoEmpieza()
    {
        // Arrange
        _config.ModoDemostracion = false;
        _config.Transporte = TransporteCorreo.Packet;
        _config.AvisoLegalAceptado = true;
        _radio.Setup(r => r.ConsultarAsync(TransporteCorreo.Packet, It.IsAny<CancellationToken>())).ReturnsAsync(new DisponibilidadTransporte(true, null));
        string? ocupadoPor = "aprs";
        _radio.Setup(r => r.Reservar(TransporteCorreo.Packet, It.IsAny<TimeSpan>(), out ocupadoPor)).Returns((IDisposable?)null);

        // Act
        Func<Task> accion = () => Crear().IniciarAsync(null);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("radio_ocupada");
    }

    [Fact]
    public async Task Sesion_ModoDemostracion_NoPideCredencialesNiPasarelaNiRadio()
    {
        // Arrange
        _config.ModoDemostracion = true;
        _config.Transporte = TransporteCorreo.Packet;

        // Act
        SesionCorreo sesion = await Crear().IniciarAsync(null);

        // Assert
        sesion.Resultado.Should().Be(ResultadoSesionCorreo.Correcta);
        _credenciales.VerifyNoOtherCalls();
        _verificador.VerifyNoOtherCalls();
        _radio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Sesion_Segunda_ConUnaEnCurso_Devuelve409Logico()
    {
        // Arrange
        TaskCompletionSource liberar = new();
        Mock<IPasarelaCorreo> lenta = new();
        lenta.Setup(p => p.EjecutarSesionAsync(It.IsAny<SolicitudSesionPasarela>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await liberar.Task;
                return new ResultadoPasarela(ResultadoPasarela.SinFallo, [], [], 0, 0, null);
            });
        ServicioSesionCorreo servicio = Crear(lenta.Object);
        Task<SesionCorreo> primera = servicio.IniciarAsync(null);
        await Task.Delay(300);

        // Act
        Func<Task> segunda = () => servicio.IniciarAsync(null);

        // Assert
        (await segunda.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("sesion_en_curso");
        servicio.EnCurso.Should().BeTrue();
        liberar.SetResult();
        await primera;
        servicio.EnCurso.Should().BeFalse();
    }

    [Fact]
    public async Task Sesion_AlCerrarLaApp_TerminaCanceladaYLosMensajesSiguenEnCola()
    {
        // Arrange
        await EncolarAsync(2);
        using CancellationTokenSource cierre = new();
        Mock<IPasarelaCorreo> bloqueada = new();
        bloqueada.Setup(p => p.EjecutarSesionAsync(It.IsAny<SolicitudSesionPasarela>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .Returns(async (SolicitudSesionPasarela _, IProgress<string>? _, CancellationToken ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return null!;
            });
        ServicioSesionCorreo servicio = Crear(bloqueada.Object, parada: cierre.Token);
        Task<SesionCorreo> tarea = servicio.IniciarAsync(null);
        await Task.Delay(300);

        // Act
        await cierre.CancelAsync();
        SesionCorreo sesion = await tarea.WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        sesion.Causa.Should().Be(CausasCorreo.Cancelada);
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task Sesion_ConMensajesNuevos_LanzaElEventoParaNotificar()
    {
        // Arrange
        PublicarEntrantes(3);
        ServicioSesionCorreo servicio = Crear();
        List<MensajeCorreo> avisados = [];
        servicio.MensajesNuevos += nuevos => avisados.AddRange(nuevos);

        // Act
        await servicio.IniciarAsync(null);

        // Assert
        avisados.Should().HaveCount(3);
    }

    [Fact]
    public async Task Sesion_ProgresoSeEmiteConInicioYFin()
    {
        // Arrange
        await EncolarAsync(1);
        ServicioSesionCorreo servicio = Crear();
        List<string> fases = [];
        servicio.Progreso += e => fases.Add(e.Fase);

        // Act
        await servicio.IniciarAsync(null);

        // Assert
        fases.First().Should().Be("inicio");
        fases.Last().Should().Be("fin");
    }
}
