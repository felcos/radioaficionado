using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Tests.ControlRig;

namespace RadioAficionado.Servicio.Tests.Satelites;

/// <summary>Convivencia del seguimiento con los comandos remotos: ordenes de frecuencia rechazadas y parada solo del propietario.</summary>
public sealed class SeguimientoRemotoTests : IAsyncDisposable
{
    private const string Propietario = "usuario-propietario";

    private readonly TiempoFalsoPtt _reloj = new();
    private readonly CoordinadorPtt _coordinador;
    private readonly EntornoConexionRig _entorno;
    private readonly RegistroAuditoriaRemota _auditoria;
    private readonly SeguimientoDeControl _seguimiento = new();

    public SeguimientoRemotoTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _entorno = new EntornoConexionRig(_coordinador);
        _auditoria = new RegistroAuditoriaRemota(null, _reloj);
    }

    public async ValueTask DisposeAsync()
    {
        _coordinador.Dispose();
        await _entorno.DisposeAsync();
    }

    private ServicioComandosRemotosRig Crear(IControlSeguimientoRemoto? seguimiento)
    {
        return new ServicioComandosRemotosRig(
            _entorno.Servicio,
            new ControlRigActivo(_entorno.Servicio),
            _coordinador,
            _auditoria,
            new LimitadorComandosRemotos(_reloj, 20),
            new PropietarioEstacion(Propietario, fijadoPorConfiguracion: true),
            null,
            seguimiento);
    }

    private static ComandoRemotoRig Comando(TipoComandoRig tipo, string usuario = Propietario, params (string Clave, string Valor)[] datos)
        => ComandoRemotoRig.Crear(tipo, usuario, datos.ToDictionary(d => d.Clave, d => d.Valor));

    [Theory]
    [InlineData(TipoComandoRig.CambiarFrecuencia)]
    [InlineData(TipoComandoRig.CambiarBanda)]
    [InlineData(TipoComandoRig.CambiarModo)]
    [InlineData(TipoComandoRig.CambiarVfo)]
    [InlineData(TipoComandoRig.CambiarSplit)]
    public async Task EjecutarAsync_ConElSeguimientoControlandoElRadio_RechazaLasOrdenesDeFrecuenciaConElMotivoYLasAudita(TipoComandoRig tipo)
    {
        // Arrange
        _seguimiento.Bloqueadas = true;
        ServicioComandosRemotosRig comandos = Crear(_seguimiento);

        // Act
        RespuestaRemotoRig r = await comandos.EjecutarAsync(Comando(tipo, Propietario, ("valor", "14074000")));

        // Assert
        r.Exitoso.Should().BeFalse();
        r.CodigoHttp.Should().Be(409);
        r.CodigoMensaje.Should().Be("seguimiento_activo");
        EntradaAuditoriaRemota entrada = _auditoria.Ultimas(1).Single();
        entrada.Resultado.Should().Be("rechazado");
        entrada.CodigoHttp.Should().Be(409);
    }

    [Fact]
    public async Task EjecutarAsync_SinSeguimientoActivo_NoRechazaPorSeguimiento()
    {
        // Arrange
        _seguimiento.Bloqueadas = false;
        ServicioComandosRemotosRig comandos = Crear(_seguimiento);

        // Act
        RespuestaRemotoRig r = await comandos.EjecutarAsync(Comando(TipoComandoRig.CambiarFrecuencia, Propietario, ("valor", "14074000")));

        // Assert
        r.CodigoMensaje.Should().NotBe("seguimiento_activo");
    }

    [Fact]
    public async Task DetenerSeguimiento_DelPropietario_PideLaParadaDeEmergencia()
    {
        // Arrange
        ServicioComandosRemotosRig comandos = Crear(_seguimiento);

        // Act
        RespuestaRemotoRig r = await comandos.EjecutarAsync(Comando(TipoComandoRig.DetenerSeguimiento));

        // Assert
        r.Exitoso.Should().BeTrue();
        _seguimiento.Paradas.Should().ContainSingle().Which.Should().Be("remoto:" + Propietario);
    }

    [Fact]
    public async Task DetenerSeguimiento_DeUnUsuarioQueNoEsElPropietario_SeRechazaConCodigo403()
    {
        // Arrange
        ServicioComandosRemotosRig comandos = Crear(_seguimiento);

        // Act
        RespuestaRemotoRig r = await comandos.EjecutarAsync(Comando(TipoComandoRig.DetenerSeguimiento, "invitado"));

        // Assert
        r.CodigoHttp.Should().Be(403);
        _seguimiento.Paradas.Should().BeEmpty();
    }

    [Fact]
    public async Task DetenerSeguimiento_SinElServicioDeSeguimiento_Devuelve503()
    {
        // Arrange
        ServicioComandosRemotosRig comandos = Crear(null);

        // Act
        RespuestaRemotoRig r = await comandos.EjecutarAsync(Comando(TipoComandoRig.DetenerSeguimiento));

        // Assert
        r.CodigoHttp.Should().Be(503);
    }

    [Fact]
    public void ElContratoRemoto_SoloAdmiteDetenerElSeguimiento_NoIniciarPausarNiMoverElRotor()
    {
        // Act
        string[] relacionados = Enum.GetNames<TipoComandoRig>().Where(n => n.Contains("Seguimiento", StringComparison.Ordinal) || n.Contains("Rotor", StringComparison.Ordinal)).ToArray();

        // Assert
        relacionados.Should().Equal("DetenerSeguimiento");
    }

    private sealed class SeguimientoDeControl : IControlSeguimientoRemoto
    {
        public bool Bloqueadas { get; set; }

        public List<string> Paradas { get; } = new();

        public bool OrdenesDeFrecuenciaBloqueadas => Bloqueadas;

        public Task DetenerAsync(string origen, CancellationToken ct = default)
        {
            Paradas.Add(origen);
            return Task.CompletedTask;
        }
    }
}
