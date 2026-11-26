using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.HerramientasExtra;
using RadioAficionado.Dominio.Compliance;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Tests.HerramientasExtra;

/// <summary>Repositorio en memoria para probar los casos de uso sin base de datos.</summary>
internal sealed class RepositorioMemoriasEnMemoria : IRepositorioMemorias
{
    public List<MemoriaRadio> Datos { get; } = new();

    public Task<IReadOnlyList<MemoriaRadio>> ListarAsync(string? grupo, CancellationToken ct)
    {
        IEnumerable<MemoriaRadio> q = Datos.Where(m => grupo is null || m.Grupo == grupo);
        return Task.FromResult<IReadOnlyList<MemoriaRadio>>(q.OrderBy(m => m.Grupo).ThenBy(m => m.Orden).Select(m => m.Clonar()).ToList());
    }

    public Task<MemoriaRadio?> ObtenerAsync(Guid id, CancellationToken ct) => Task.FromResult(Datos.FirstOrDefault(m => m.Id == id)?.Clonar());

    public Task AgregarAsync(IReadOnlyList<MemoriaRadio> memorias, CancellationToken ct)
    {
        Datos.AddRange(memorias.Select(m => m.Clonar()));
        return Task.CompletedTask;
    }

    public Task<bool> ActualizarAsync(MemoriaRadio memoria, CancellationToken ct)
    {
        int i = Datos.FindIndex(m => m.Id == memoria.Id);
        if (i < 0)
        {
            return Task.FromResult(false);
        }

        Datos[i] = memoria.Clonar();
        return Task.FromResult(true);
    }

    public Task<bool> EliminarAsync(Guid id, CancellationToken ct) => Task.FromResult(Datos.RemoveAll(m => m.Id == id) > 0);

    public Task<int> ContarAsync(CancellationToken ct) => Task.FromResult(Datos.Count);
}

/// <summary>Lector falso que devuelve un resultado fijo.</summary>
internal sealed class LectorFalso : ILectorMemorias
{
    private readonly ResultadoLectura _resultado;
    private readonly Func<string, bool> _reconoce;

    public LectorFalso(FormatoMemorias formato, ResultadoLectura resultado, Func<string, bool>? reconoce = null)
    {
        Formato = formato;
        _resultado = resultado;
        _reconoce = reconoce ?? (_ => true);
    }

    public FormatoMemorias Formato { get; }

    public bool Reconoce(string contenido) => _reconoce(contenido);

    public ResultadoLectura Leer(string contenido) => _resultado;
}

/// <summary>Escritor falso que concatena los nombres.</summary>
internal sealed class EscritorFalso : IEscritorMemorias
{
    public FormatoMemorias Formato => FormatoMemorias.Propio;

    public IReadOnlyList<AvisoExportacion> AvisosDePerdida(IReadOnlyList<MemoriaRadio> memorias) => Array.Empty<AvisoExportacion>();

    public string Escribir(IReadOnlyList<MemoriaRadio> memorias) => string.Join(",", memorias.Select(m => m.Nombre));
}

/// <summary>Casos de uso de la libreta de memorias.</summary>
public sealed class ServicioMemoriasTests
{
    private static MemoriaRadio Mem(string nombre, long hz, string grupo = "General", string modo = "FM")
    {
        MemoriaRadio m = new() { Nombre = nombre, FrecuenciaHz = hz, Grupo = grupo, Modo = modo };
        ValidadorMemoria.Normalizar(m);
        return m;
    }

    private static (ServicioMemorias Servicio, RepositorioMemoriasEnMemoria Repo) Crear(ResultadoLectura? lectura = null)
    {
        RepositorioMemoriasEnMemoria repo = new();
        ResultadoLectura r = lectura ?? new ResultadoLectura(FormatoMemorias.Propio, Array.Empty<MemoriaRadio>(), Array.Empty<FilaRechazada>(), Array.Empty<string>(), 0);
        ServicioMemorias s = new(repo, new ILectorMemorias[] { new LectorFalso(FormatoMemorias.Propio, r) }, new IEscritorMemorias[] { new EscritorFalso() }, new EstadoLibretaMemorias());
        return (s, repo);
    }

    private static ResultadoLectura Lectura(params MemoriaRadio[] memorias) =>
        new(FormatoMemorias.Propio, memorias, new[] { new FilaRechazada(4, "Mem_Err_Frecuencia", "Frequency") }, new[] { "TStep" }, memorias.Count(m => !ClasificadorBandasAficion.EsRadioaficion(m.FrecuenciaHz)));

    [Fact]
    public async Task Crear_MemoriaValida_AparecerEnSuGrupoAlFinal()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        await s.CrearAsync(Mem("A", 145_500_000, "Local"), CancellationToken.None);

        // Act
        ErrorMemoria? error = await s.CrearAsync(Mem("B", 145_550_000, "Local"), CancellationToken.None);

        // Assert
        error.Should().BeNull();
        repo.Datos.Where(m => m.Grupo == "Local").Select(m => m.Orden).Should().Equal(0, 1);
    }

    [Fact]
    public async Task Crear_MemoriaInvalida_DevuelveErrorYNoGuarda()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();

        // Act
        ErrorMemoria? error = await s.CrearAsync(Mem("X", 0), CancellationToken.None);

        // Assert
        error!.Codigo.Should().Be("Mem_Err_Frecuencia");
        repo.Datos.Should().BeEmpty();
    }

    [Fact]
    public async Task Editar_CambiaDeGrupo_ConservaIdYFechaYVaAlFinalDelNuevoGrupo()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        await s.CrearAsync(Mem("A", 145_500_000, "Uno"), CancellationToken.None);
        await s.CrearAsync(Mem("B", 145_600_000, "Dos"), CancellationToken.None);
        MemoriaRadio original = repo.Datos.First(m => m.Nombre == "A");

        // Act
        (bool encontrada, ErrorMemoria? error) = await s.EditarAsync(original.Id, Mem("A2", 145_500_000, "Dos"), CancellationToken.None);

        // Assert
        encontrada.Should().BeTrue();
        error.Should().BeNull();
        MemoriaRadio editada = repo.Datos.Single(m => m.Id == original.Id);
        editada.Nombre.Should().Be("A2");
        editada.Orden.Should().Be(1);
        editada.FechaCreacion.Should().Be(original.FechaCreacion);
    }

    [Fact]
    public async Task Editar_Inexistente_DiceQueNoSeEncontro()
    {
        // Arrange
        (ServicioMemorias s, _) = Crear();

        // Act
        (bool encontrada, _) = await s.EditarAsync(Guid.NewGuid(), Mem("A", 145_500_000), CancellationToken.None);

        // Assert
        encontrada.Should().BeFalse();
    }

    [Fact]
    public async Task Borrar_YDeshacer_RestauraLaMemoriaConElMismoId()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        await s.CrearAsync(Mem("A", 145_500_000), CancellationToken.None);
        Guid id = repo.Datos[0].Id;

        // Act
        bool borrada = await s.BorrarAsync(id, CancellationToken.None);
        int pendientes = s.Estado.Pendientes;
        MemoriaRadio? restaurada = await s.DeshacerBorradoAsync(CancellationToken.None);

        // Assert
        borrada.Should().BeTrue();
        pendientes.Should().Be(1);
        restaurada!.Id.Should().Be(id);
        repo.Datos.Should().ContainSingle();
    }

    [Fact]
    public async Task Deshacer_SinNadaBorrado_DevuelveNull()
    {
        // Arrange
        (ServicioMemorias s, _) = Crear();

        // Act
        MemoriaRadio? m = await s.DeshacerBorradoAsync(CancellationToken.None);

        // Assert
        m.Should().BeNull();
    }

    [Theory]
    [InlineData("rep", 1)]
    [InlineData("145.5", 1)]
    [InlineData("145,6", 1)]
    [InlineData("fm", 3)]
    [InlineData("zzz", 0)]
    public async Task Listar_ConBusquedaPorNombreFrecuenciaOModo_SoloDevuelveLasCoincidentes(string busqueda, int esperadas)
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        repo.Datos.AddRange(new[] { Mem("Repetidor Madrid", 145_600_000), Mem("Simplex", 145_500_000), Mem("Otro", 430_000_000) });

        // Act
        IReadOnlyList<MemoriaRadio> r = await s.ListarAsync(null, busqueda, CancellationToken.None);

        // Assert
        r.Should().HaveCount(esperadas);
    }

    [Fact]
    public async Task ListarGrupos_CuentaLasMemoriasDeCadaGrupo()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        repo.Datos.AddRange(new[] { Mem("A", 1, "Zeta"), Mem("B", 2, "Alfa"), Mem("C", 3, "Alfa") });

        // Act
        IReadOnlyList<(string Grupo, int Cantidad)> g = await s.ListarGruposAsync(CancellationToken.None);

        // Assert
        g.Should().Equal(("Alfa", 2), ("Zeta", 1));
    }

    [Fact]
    public async Task OrdenarGrupo_PorFrecuencia_RenumeraElOrden()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        repo.Datos.AddRange(new[] { Mem("A", 300), Mem("B", 100), Mem("C", 200) });

        // Act
        bool ok = await s.OrdenarGrupoAsync("General", "frecuencia", CancellationToken.None);
        bool mal = await s.OrdenarGrupoAsync("General", "color", CancellationToken.None);

        // Assert
        ok.Should().BeTrue();
        mal.Should().BeFalse();
        repo.Datos.OrderBy(m => m.Orden).Select(m => m.Nombre).Should().Equal("B", "C", "A");
    }

    [Fact]
    public async Task Mover_UnaMemoriaAlPrincipio_RenumeraElGrupo()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        MemoriaRadio a = Mem("A", 1);
        MemoriaRadio b = Mem("B", 2);
        MemoriaRadio c = Mem("C", 3);
        a.Orden = 0;
        b.Orden = 1;
        c.Orden = 2;
        repo.Datos.AddRange(new[] { a, b, c });

        // Act
        await s.MoverAsync(c.Id, 0, CancellationToken.None);

        // Assert
        repo.Datos.OrderBy(m => m.Orden).Select(m => m.Nombre).Should().Equal("C", "A", "B");
    }

    [Fact]
    public async Task Importar_FilaInvalida_NoImpideImportarLasDemasEInformaDelMotivo()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(Mem("A", 145_500_000), Mem("B", 145_600_000)));

        // Act
        ResultadoImportacionMemorias r = await s.ImportarAsync("x", FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        r.Importadas.Should().Be(2);
        r.Rechazadas.Should().ContainSingle().Which.Linea.Should().Be(4);
        r.ColumnasIgnoradas.Should().Equal("TStep");
        repo.Datos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Importar_FrecuenciaFueraDeBandas_ImportaConAviso()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(Mem("PMR", 446_006_250), Mem("Marina", 156_800_000)));

        // Act
        ResultadoImportacionMemorias r = await s.ImportarAsync("x", FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        r.FueraDeBandas.Should().Be(1);
        r.Importadas.Should().Be(2);
        repo.Datos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Importar_ConDuplicadosYPoliticaOmitir_NoLosImporta()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(Mem("Nueva", 145_500_000), Mem("Otra", 145_700_000)));
        repo.Datos.Add(Mem("Existente", 145_500_000));

        // Act
        ResultadoImportacionMemorias r = await s.ImportarAsync("x", FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        r.Duplicadas.Should().Be(1);
        r.Omitidas.Should().Be(1);
        r.Importadas.Should().Be(1);
        repo.Datos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Importar_ConDuplicadosYPoliticaFusionar_ActualizaLaExistente()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(Mem("Nombre nuevo", 145_500_000)));
        MemoriaRadio existente = Mem("Existente", 145_500_000, "Mi grupo");
        repo.Datos.Add(existente);

        // Act
        ResultadoImportacionMemorias r = await s.ImportarAsync("x", FormatoMemorias.Auto, null, PoliticaDuplicados.Fusionar, CancellationToken.None);

        // Assert
        r.Fusionadas.Should().Be(1);
        repo.Datos.Should().ContainSingle();
        repo.Datos[0].Nombre.Should().Be("Nombre nuevo");
        repo.Datos[0].Id.Should().Be(existente.Id);
        repo.Datos[0].Grupo.Should().Be("Mi grupo");
    }

    [Fact]
    public async Task Importar_ConDuplicadosYPoliticaTodo_CreaElDuplicado()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(Mem("Copia", 145_500_000)));
        repo.Datos.Add(Mem("Existente", 145_500_000));

        // Act
        ResultadoImportacionMemorias r = await s.ImportarAsync("x", FormatoMemorias.Auto, null, PoliticaDuplicados.ImportarTodo, CancellationToken.None);

        // Assert
        r.Importadas.Should().Be(1);
        repo.Datos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Importar_ConGrupoDeDestino_LasMemoriasVanAEseGrupo()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(Mem("A", 145_500_000), Mem("B", 145_600_000)));

        // Act
        await s.ImportarAsync("x", FormatoMemorias.Auto, "Emergencias", PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        repo.Datos.Should().OnlyContain(m => m.Grupo == "Emergencias");
        repo.Datos.Select(m => m.Orden).Should().Equal(0, 1);
    }

    [Fact]
    public async Task Importar_IdYaExistente_AsignaUnoNuevoParaNoChocarConLaClavePrimaria()
    {
        // Arrange
        MemoriaRadio existente = Mem("Existente", 145_500_000);
        MemoriaRadio entrante = Mem("Entrante", 145_700_000);
        entrante.Id = existente.Id;
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(entrante));
        repo.Datos.Add(existente);

        // Act
        await s.ImportarAsync("x", FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        repo.Datos.Select(m => m.Id).Distinct().Should().HaveCount(2);
    }

    [Fact]
    public async Task Importar_FicheroDeMasDeCincoMegas_LanzaFicheroDemasiadoGrande()
    {
        // Arrange
        (ServicioMemorias s, _) = Crear();
        string enorme = new('a', ServicioMemorias.TamanoMaximoBytes + 10);

        // Act
        Func<Task> accion = () => s.ImportarAsync(enorme, FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<FicheroDemasiadoGrandeException>();
    }

    [Fact]
    public async Task Importar_ConOtraImportacionEnCurso_LanzaImportacionEnCurso()
    {
        // Arrange
        (ServicioMemorias s, _) = Crear();
        await s.Estado.Importacion.WaitAsync();

        // Act
        Func<Task> accion = () => s.ImportarAsync("x", FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<ImportacionEnCursoException>();
        s.Estado.Importacion.Release();
    }

    [Fact]
    public async Task Importar_FicheroVacio_DevuelveFilaRechazadaCeroSinGuardar()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();

        // Act
        ResultadoImportacionMemorias r = await s.ImportarAsync("   ", FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        r.Rechazadas.Should().ContainSingle().Which.Codigo.Should().Be("Mem_Err_FicheroVacio");
        repo.Datos.Should().BeEmpty();
    }

    [Fact]
    public async Task Previsualizar_CuentaLosDuplicadosSinGuardarNada()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear(Lectura(Mem("A", 145_500_000), Mem("B", 145_600_000)));
        repo.Datos.Add(Mem("Existente", 145_500_000));

        // Act
        (ResultadoLectura lectura, int duplicadas) = await s.PrevisualizarAsync("x", FormatoMemorias.Auto, CancellationToken.None);

        // Assert
        lectura.Memorias.Should().HaveCount(2);
        duplicadas.Should().Be(1);
        repo.Datos.Should().HaveCount(1);
    }

    [Fact]
    public async Task Exportar_DevuelveElContenidoDelEscritorYLaCantidad()
    {
        // Arrange
        (ServicioMemorias s, RepositorioMemoriasEnMemoria repo) = Crear();
        repo.Datos.AddRange(new[] { Mem("A", 1), Mem("B", 2) });

        // Act
        ExportacionMemorias e = await s.ExportarAsync(FormatoMemorias.Propio, null, CancellationToken.None);

        // Assert
        e.Contenido.Should().Be("A,B");
        e.Cantidad.Should().Be(2);
    }
}

/// <summary>Aplicar una memoria a la radio activa.</summary>
public sealed class ServicioAplicarMemoriaTests
{
    private static (ServicioAplicarMemoria Servicio, RepositorioMemoriasEnMemoria Repo, Mock<IControlRig> Radio, Guid Id) Crear(bool conectada, Mock<IServicioCompliance>? compliance = null)
    {
        RepositorioMemoriasEnMemoria repo = new();
        MemoriaRadio m = new() { Nombre = "R", FrecuenciaHz = 145_600_000, Modo = "NFM" };
        repo.Datos.Add(m);
        Mock<IControlRig> radio = new();
        radio.SetupGet(r => r.EstaConectado).Returns(conectada);
        Mock<IProveedorEstacionPacket> estacion = new();
        estacion.SetupGet(e => e.Indicativo).Returns("EA4XYZ");
        estacion.SetupGet(e => e.Region).Returns(RegionItu.Region1);
        estacion.SetupGet(e => e.Nivel).Returns(NivelLicencia.Basico);
        estacion.SetupGet(e => e.PotenciaMaximaVatios).Returns(100);
        return (new ServicioAplicarMemoria(repo, radio.Object, compliance?.Object, compliance is null ? null : estacion.Object), repo, radio, m.Id);
    }

    [Fact]
    public async Task Aplicar_SinRadioConectada_NoHaceNada()
    {
        // Arrange
        (ServicioAplicarMemoria s, _, Mock<IControlRig> radio, Guid id) = Crear(false);

        // Act
        ResultadoAplicarMemoria r = await s.AplicarAsync(id, false, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoAplicarMemoria.SinRadio);
        s.HayRadio.Should().BeFalse();
        radio.Verify(x => x.CambiarFrecuenciaAsync(It.IsAny<Frecuencia>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Aplicar_ConRadio_PoneFrecuenciaYModo()
    {
        // Arrange
        (ServicioAplicarMemoria s, _, Mock<IControlRig> radio, Guid id) = Crear(true);

        // Act
        ResultadoAplicarMemoria r = await s.AplicarAsync(id, false, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoAplicarMemoria.Aplicada);
        radio.Verify(x => x.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(145_600_000), It.IsAny<CancellationToken>()), Times.Once);
        radio.Verify(x => x.CambiarModoAsync(ModoOperacion.FM, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Aplicar_MemoriaInexistente_NoEncontrada()
    {
        // Arrange
        (ServicioAplicarMemoria s, _, _, _) = Crear(true);

        // Act
        ResultadoAplicarMemoria r = await s.AplicarAsync(Guid.NewGuid(), false, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoAplicarMemoria.NoEncontrada);
    }

    [Fact]
    public async Task Aplicar_FueraDeLimitesDeLicencia_PideConfirmacionAntesDeCambiarLaRadio()
    {
        // Arrange
        Mock<IServicioCompliance> compliance = new();
        compliance.Setup(c => c.Verificar(It.IsAny<Frecuencia>(), It.IsAny<ModoOperacion>(), It.IsAny<LicenciaOperador>(), It.IsAny<double?>()))
            .Returns(ResultadoCompliance.FueraDeBanda("fuera de banda"));
        (ServicioAplicarMemoria s, _, Mock<IControlRig> radio, Guid id) = Crear(true, compliance);

        // Act
        ResultadoAplicarMemoria sin = await s.AplicarAsync(id, false, CancellationToken.None);
        ResultadoAplicarMemoria con = await s.AplicarAsync(id, true, CancellationToken.None);

        // Assert
        sin.Estado.Should().Be(EstadoAplicarMemoria.RequiereConfirmacion);
        sin.MensajeCompliance.Should().Be("fuera de banda");
        con.Estado.Should().Be(EstadoAplicarMemoria.Aplicada);
        radio.Verify(x => x.CambiarFrecuenciaAsync(It.IsAny<Frecuencia>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("NFM", ModoOperacion.FM, null)]
    [InlineData("am", ModoOperacion.AM, null)]
    [InlineData("USB", ModoOperacion.SSB, SubModoOperacion.USB)]
    [InlineData("lsb", ModoOperacion.SSB, SubModoOperacion.LSB)]
    [InlineData("CWR", ModoOperacion.CW, null)]
    [InlineData("DIG", ModoOperacion.PKT, null)]
    [InlineData("raro", ModoOperacion.FM, null)]
    public void ConvertirModo_VocabularioDeChirp_DaElModoDeLaAplicacion(string modo, ModoOperacion esperado, SubModoOperacion? sub)
    {
        // Act
        (ModoOperacion m, SubModoOperacion? s) = ServicioAplicarMemoria.ConvertirModo(modo);

        // Assert
        m.Should().Be(esperado);
        s.Should().Be(sub);
    }
}
