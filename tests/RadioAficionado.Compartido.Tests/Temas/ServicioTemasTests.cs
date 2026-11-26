using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests del servicio de temas de Escritorio y Movil (logica independiente de Avalonia) y de sus reglas de arranque.
/// </summary>
[Collection("RegistroTemasPropios")]
public class ServicioTemasTests
{
    private sealed class AplicadorFalso : IAplicadorTema
    {
        public List<string> Aplicados { get; } = new();

        public void Aplicar(DefinicionTema tema) => Aplicados.Add(tema.Id);
    }

    private sealed class DetectorFalso : IDetectorPreferenciasSistema
    {
        public bool SistemaOscuro { get; set; }

        public bool SistemaPideAltoContraste { get; set; }
    }

    private sealed class AlmacenFalso : IAlmacenPreferenciaTema
    {
        public string Preferencia { get; set; } = CatalogoTemas.IdPorDefecto;

        public bool Elegida { get; set; }

        public bool FallaAlCargar { get; set; }

        public int Guardados { get; private set; }

        public Task<(string Preferencia, bool ElegidaPorUsuario)> CargarAsync(CancellationToken ct = default)
        {
            if (FallaAlCargar)
            {
                throw new IOException("disco");
            }

            return Task.FromResult((Preferencia, Elegida));
        }

        public Task GuardarAsync(string preferencia, bool elegidaPorUsuario, CancellationToken ct = default)
        {
            Preferencia = preferencia;
            Elegida = elegidaPorUsuario;
            Guardados++;
            return Task.CompletedTask;
        }
    }

    private static (ServicioTemas Servicio, AplicadorFalso Aplicador, DetectorFalso Detector, AlmacenFalso Almacen) Crear()
    {
        AplicadorFalso aplicador = new();
        DetectorFalso detector = new();
        AlmacenFalso almacen = new();
        return (new ServicioTemas(aplicador, detector, almacen), aplicador, detector, almacen);
    }

    // --- ResolutorTemaInicial ---

    [Fact]
    public void Resolver_SinEleccionYSistemaOscuro_DevuelveAzulClaro()
    {
        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver(null, false, true, false);

        // Assert
        tema.Id.Should().Be(CatalogoTemas.IdPorDefecto);
    }

    [Fact]
    public void Resolver_SinEleccionYContrasteClaro_DevuelveContrasteClaro()
    {
        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver(null, false, false, true);

        // Assert
        tema.Id.Should().Be(CatalogoTemas.IdContrasteClaro);
    }

    [Fact]
    public void Resolver_SinEleccionYContrasteOscuro_DevuelveContrasteOscuro()
    {
        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver(string.Empty, false, true, true);

        // Assert
        tema.Id.Should().Be(CatalogoTemas.IdContrasteOscuro);
    }

    [Fact]
    public void Resolver_EleccionExplicitaConContrasteDelSistema_MandaLaEleccion()
    {
        // Arrange
        string id = CatalogoTemas.Todos[2].Id;

        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver(id, true, true, true);

        // Assert
        tema.Id.Should().Be(id);
    }

    [Fact]
    public void Resolver_AutomaticoConSistemaOscuro_DevuelveOscuro()
    {
        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver(CatalogoTemas.IdAutomatico, true, true, false);

        // Assert
        tema.Id.Should().Be(CatalogoTemas.IdOscuro);
    }

    [Fact]
    public void Resolver_AutomaticoConSistemaClaro_DevuelveAzulClaro()
    {
        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver(CatalogoTemas.IdAutomatico, true, false, false);

        // Assert
        tema.Id.Should().Be(CatalogoTemas.IdPorDefecto);
    }

    [Fact]
    public void Resolver_AutomaticoConContrasteDelSistema_DevuelveContraste()
    {
        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver(CatalogoTemas.IdAutomatico, true, true, true);

        // Assert
        tema.Id.Should().Be(CatalogoTemas.IdContrasteOscuro);
    }

    [Fact]
    public void Resolver_TemaDesconocido_DevuelveAzulClaro()
    {
        // Act
        DefinicionTema tema = ResolutorTemaInicial.Resolver("inventado", true, false, false);

        // Assert
        tema.Id.Should().Be(CatalogoTemas.IdPorDefecto);
    }

    // --- ServicioTemas ---

    [Fact]
    public async Task InicializarAsync_PreferenciaGuardada_AplicaEsaPreferencia()
    {
        // Arrange
        (ServicioTemas servicio, AplicadorFalso aplicador, _, AlmacenFalso almacen) = Crear();
        almacen.Preferencia = CatalogoTemas.IdOscuro;
        almacen.Elegida = true;

        // Act
        await servicio.InicializarAsync();

        // Assert
        aplicador.Aplicados.Should().Equal(CatalogoTemas.IdOscuro);
    }

    [Fact]
    public async Task InicializarAsync_SinNadaGuardado_AplicaAzulClaro()
    {
        // Arrange
        (ServicioTemas servicio, AplicadorFalso aplicador, _, _) = Crear();

        // Act
        await servicio.InicializarAsync();

        // Assert
        aplicador.Aplicados.Should().Equal(CatalogoTemas.IdPorDefecto);
    }

    [Fact]
    public async Task InicializarAsync_PreferenciaInvalidaEnDisco_UsaAzulClaro()
    {
        // Arrange
        (ServicioTemas servicio, _, _, AlmacenFalso almacen) = Crear();
        almacen.Preferencia = "tema-borrado";
        almacen.Elegida = true;

        // Act
        await servicio.InicializarAsync();

        // Assert
        servicio.TemaActivo.Id.Should().Be(CatalogoTemas.IdPorDefecto);
    }

    [Fact]
    public async Task InicializarAsync_FallaLaLectura_NoLanza()
    {
        // Arrange
        (ServicioTemas servicio, _, _, AlmacenFalso almacen) = Crear();
        almacen.FallaAlCargar = true;

        // Act
        Func<Task> accion = () => servicio.InicializarAsync();

        // Assert
        await accion.Should().NotThrowAsync();
    }

    [Fact]
    public async Task InicializarAsync_FallaLaLectura_ArrancaConAzulClaro()
    {
        // Arrange
        (ServicioTemas servicio, AplicadorFalso aplicador, _, AlmacenFalso almacen) = Crear();
        almacen.FallaAlCargar = true;

        // Act
        await servicio.InicializarAsync();

        // Assert
        aplicador.Aplicados.Should().Equal(CatalogoTemas.IdPorDefecto);
    }

    [Fact]
    public async Task CambiarTemaAsync_TemaValido_Aplica()
    {
        // Arrange
        (ServicioTemas servicio, AplicadorFalso aplicador, _, _) = Crear();

        // Act
        await servicio.CambiarTemaAsync(CatalogoTemas.IdContrasteOscuro);

        // Assert
        aplicador.Aplicados.Should().Equal(CatalogoTemas.IdContrasteOscuro);
    }

    [Fact]
    public async Task CambiarTemaAsync_TemaValido_GuardaComoEleccionExplicita()
    {
        // Arrange
        (ServicioTemas servicio, _, _, AlmacenFalso almacen) = Crear();

        // Act
        await servicio.CambiarTemaAsync(CatalogoTemas.IdContrasteOscuro);

        // Assert
        (almacen.Preferencia, almacen.Elegida).Should().Be((CatalogoTemas.IdContrasteOscuro, true));
    }

    [Fact]
    public async Task CambiarTemaAsync_TemaDesconocido_Lanza()
    {
        // Arrange
        (ServicioTemas servicio, _, _, _) = Crear();

        // Act
        Func<Task> accion = () => servicio.CambiarTemaAsync("no-existe");

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task CambiarTemaAsync_TemaDesconocido_NoAplicaNiGuarda()
    {
        // Arrange
        (ServicioTemas servicio, AplicadorFalso aplicador, _, AlmacenFalso almacen) = Crear();

        // Act
        try
        {
            await servicio.CambiarTemaAsync("no-existe");
        }
        catch (ArgumentException)
        {
            // Esperado.
        }

        // Assert
        (aplicador.Aplicados.Count + almacen.Guardados).Should().Be(0);
    }

    [Fact]
    public async Task CambiarTemaAsync_TemaValido_LanzaElEventoConElTemaNuevo()
    {
        // Arrange
        (ServicioTemas servicio, _, _, _) = Crear();
        List<string> recibidos = new();
        servicio.TemaCambiado += (_, tema) => recibidos.Add(tema.Id);
        string id = CatalogoTemas.Todos[^1].Id;

        // Act
        await servicio.CambiarTemaAsync(id);

        // Assert
        recibidos.Should().Equal(id);
    }

    [Fact]
    public async Task ReevaluarSistema_Automatico_SigueAlSistema()
    {
        // Arrange
        (ServicioTemas servicio, AplicadorFalso aplicador, DetectorFalso detector, _) = Crear();
        await servicio.CambiarTemaAsync(CatalogoTemas.IdAutomatico);

        // Act
        detector.SistemaOscuro = true;
        servicio.ReevaluarSistema();

        // Assert
        aplicador.Aplicados.Should().Equal(CatalogoTemas.IdPorDefecto, CatalogoTemas.IdOscuro);
    }

    [Fact]
    public async Task ReevaluarSistema_EleccionExplicita_NoCambiaConElSistema()
    {
        // Arrange
        (ServicioTemas servicio, _, DetectorFalso detector, _) = Crear();
        string id = CatalogoTemas.Todos[2].Id;
        await servicio.CambiarTemaAsync(id);

        // Act
        detector.SistemaPideAltoContraste = true;
        servicio.ReevaluarSistema();

        // Assert
        servicio.TemaActivo.Id.Should().Be(id);
    }

    [Fact]
    public void Temas_Servicio_ExponeTodoElCatalogo()
    {
        // Arrange
        (ServicioTemas servicio, _, _, _) = Crear();

        // Assert
        servicio.Temas.Should().HaveCount(CatalogoTemas.Todos.Count);
    }

    // --- OpcionTema ---

    [Fact]
    public void Construir_Opciones_AutomaticoVaPrimero()
    {
        // Act
        IReadOnlyList<OpcionTema> opciones = OpcionTema.Construir();

        // Assert
        opciones[0].Id.Should().Be(CatalogoTemas.IdAutomatico);
    }

    [Fact]
    public void Construir_Opciones_DespuesDelAutomaticoVaElCatalogoEnOrden()
    {
        // Act
        IReadOnlyList<OpcionTema> opciones = OpcionTema.Construir();

        // Assert
        opciones.Skip(1).Select(o => o.Id).Should().Equal(CatalogoTemas.Todos.Select(t => t.Id));
    }

    [Fact]
    public void Construir_Opciones_TodasTienenNombreYTextoDeAyuda()
    {
        // Act
        IReadOnlyList<OpcionTema> opciones = OpcionTema.Construir();

        // Assert
        opciones.Should().OnlyContain(o => !string.IsNullOrWhiteSpace(o.Descripcion) && !string.IsNullOrWhiteSpace(o.Nombre));
    }
}
