using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Servicio.Emergencias;

namespace RadioAficionado.Servicio.Tests.Emergencias;

/// <summary>Entrada en la estacion de casa de los mensajes de emergencia del movil que entrega la Web (ADR-043).</summary>
public sealed class RecepcionEmergenciasMovilTests
{
    private readonly Mock<IRepositorioEmergencias> _repositorio = new();
    private readonly Mock<IConfiguracionEmergencias> _configuracion = new();
    private readonly List<AcuseEmergenciaMovilDto> _acuses = new();
    private readonly List<MensajeEmergencia> _guardados = new();
    private readonly HashSet<Guid> _existentes = new();

    private RecepcionEmergenciasMovil Crear(FormularioGuardado? formulario = null, Func<AcuseEmergenciaMovilDto, Task>? envio = null)
    {
        _configuracion.SetupGet(c => c.Actual).Returns(new ConfiguracionEmergencias());
        _repositorio.Setup(r => r.ObtenerFormularioAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(formulario);
        _repositorio.Setup(r => r.ExisteMensajeAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) => _existentes.Contains(id));
        _repositorio.Setup(r => r.GuardarMensajeAsync(It.IsAny<MensajeEmergencia>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MensajeEmergencia m, bool _, CancellationToken _) =>
            {
                _guardados.Add(m);
                _existentes.Add(m.Id);
                return true;
            });
        ServicioMensajesEmergencia mensajes = new(_repositorio.Object, new ServicioFormularios(_repositorio.Object), _configuracion.Object);
        return new RecepcionEmergenciasMovil(mensajes, envio ?? (a => { _acuses.Add(a); return Task.CompletedTask; }));
    }

    private static EmergenciaMovilTunelDto Dto(Guid? id = null, string formulario = "CHECKIN")
        => new(id ?? Guid.NewGuid(), formulario, new Dictionary<string, string> { ["estado"] = "operativo", ["notas"] = "todo bien" }, DateTime.UtcNow);

    private static FormularioGuardado FormularioConCampos(params string[] ids) => new()
    {
        Codigo = "CHECKIN",
        Definicion = new DefinicionFormulario
        {
            Campos = ids.Select(i => new CampoFormulario { Id = i, Tipo = TipoCampoFormulario.Texto }).ToList()
        }
    };

    [Fact]
    public async Task Procesar_MensajeNuevo_LoMeteEnLaColaComoEntranteDelCanalMovilWebYAcusaEntregado()
    {
        // Arrange
        RecepcionEmergenciasMovil recepcion = Crear();
        EmergenciaMovilTunelDto dto = Dto();

        // Act
        AcuseEmergenciaMovilDto? acuse = await recepcion.ProcesarAsync(dto);

        // Assert
        acuse.Should().NotBeNull();
        acuse!.Resultado.Should().Be(AcuseEmergenciaMovilDto.Entregado);
        MensajeEmergencia guardado = _guardados.Should().ContainSingle().Subject;
        guardado.Id.Should().Be(dto.Id);
        guardado.Direccion.Should().Be(DireccionMensaje.Entrante);
        guardado.Estado.Should().Be(EstadoMensajeEmergencia.Recibido);
        guardado.Canal.Should().Be(RecepcionEmergenciasMovil.CanalMovilWeb);
        guardado.Campos["notas"].Should().Be("todo bien");
        _acuses.Should().ContainSingle().Which.Id.Should().Be(dto.Id);
    }

    [Fact]
    public async Task Procesar_ReenvioDelMismoMensaje_NoDuplicaYVuelveAAcusarEntregado()
    {
        // Arrange
        RecepcionEmergenciasMovil recepcion = Crear();
        EmergenciaMovilTunelDto dto = Dto();
        await recepcion.ProcesarAsync(dto);

        // Act
        AcuseEmergenciaMovilDto? segundo = await recepcion.ProcesarAsync(dto);

        // Assert
        _guardados.Should().ContainSingle("la cola deduplica por identificador");
        segundo!.Resultado.Should().Be(AcuseEmergenciaMovilDto.Entregado);
        _acuses.Should().HaveCount(2);
    }

    [Fact]
    public async Task Procesar_CamposQueNoEncajanConElFormulario_AcusaDescartadoConMotivoEstableYNoGuarda()
    {
        // Arrange
        RecepcionEmergenciasMovil recepcion = Crear(FormularioConCampos("solo_este_campo"));

        // Act
        AcuseEmergenciaMovilDto? acuse = await recepcion.ProcesarAsync(Dto());

        // Assert
        acuse!.Resultado.Should().Be(AcuseEmergenciaMovilDto.Descartado);
        acuse.Motivo.Should().Be("campos_invalidos");
        _guardados.Should().BeEmpty();
    }

    [Fact]
    public async Task Procesar_FalloInesperadoAlGuardar_NoAcusaParaQueLaWebLoReenvie()
    {
        // Arrange
        RecepcionEmergenciasMovil recepcion = Crear();
        _repositorio.Setup(r => r.GuardarMensajeAsync(It.IsAny<MensajeEmergencia>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("disco lleno"));

        // Act
        AcuseEmergenciaMovilDto? acuse = await recepcion.ProcesarAsync(Dto());

        // Assert
        acuse.Should().BeNull();
        _acuses.Should().BeEmpty();
    }

    [Fact]
    public async Task Procesar_FalloAlEnviarElAcuse_NoPierdeElMensajeGuardado()
    {
        // Arrange
        RecepcionEmergenciasMovil recepcion = Crear(envio: _ => throw new InvalidOperationException("tunel caido"));

        // Act
        AcuseEmergenciaMovilDto? acuse = await recepcion.ProcesarAsync(Dto());

        // Assert
        acuse!.Resultado.Should().Be(AcuseEmergenciaMovilDto.Entregado);
        _guardados.Should().ContainSingle();
    }

    [Fact]
    public async Task Procesar_IdentificadorVacioONulo_SeIgnora()
    {
        // Arrange
        RecepcionEmergenciasMovil recepcion = Crear();

        // Act
        AcuseEmergenciaMovilDto? vacio = await recepcion.ProcesarAsync(Dto(Guid.Empty));
        AcuseEmergenciaMovilDto? nulo = await recepcion.ProcesarAsync(null!);

        // Assert
        vacio.Should().BeNull();
        nulo.Should().BeNull();
        _guardados.Should().BeEmpty();
    }
}
