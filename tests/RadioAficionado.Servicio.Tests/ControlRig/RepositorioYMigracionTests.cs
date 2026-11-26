using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas de <see cref="RepositorioPerfilesRadioJson"/>, del registro de diagnostico y de la migracion al arrancar.
/// </summary>
public sealed class RepositorioYMigracionTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-repo-" + Guid.NewGuid().ToString("N"));

    private string Ruta => Path.Combine(_carpeta, "perfiles-radio.json");

    private static PerfilRadio Perfil(string nombre = "HF") => new()
    {
        Nombre = nombre,
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        MetodoPtt = MetodoPttPerfil.Rts,
        Split = ModoSplit.Simulado
    };

    // ---------------------------------------------------------------- repositorio

    [Fact]
    public async Task Guardar_YListarEnOtraInstancia_ConservaElPerfil()
    {
        // Arrange
        PerfilRadio perfil = Perfil();
        await new RepositorioPerfilesRadioJson(Ruta).GuardarAsync(perfil);

        // Act
        IReadOnlyList<PerfilRadio> leidos = await new RepositorioPerfilesRadioJson(Ruta).ListarAsync();

        // Assert
        leidos.Should().ContainSingle();
        leidos[0].Should().BeEquivalentTo(perfil);
        leidos[0].MetodoPtt.Should().Be(MetodoPttPerfil.Rts);
    }

    [Fact]
    public async Task Guardar_ElMismoIdDosVeces_ReemplazaEnVezDeDuplicar()
    {
        // Arrange
        RepositorioPerfilesRadioJson repo = new(Ruta);
        PerfilRadio perfil = Perfil();
        await repo.GuardarAsync(perfil);

        // Act
        await repo.GuardarAsync(perfil with { Baudios = 9600 });

        // Assert
        IReadOnlyList<PerfilRadio> lista = await repo.ListarAsync();
        lista.Should().ContainSingle();
        lista[0].Baudios.Should().Be(9600);
    }

    [Fact]
    public async Task Eliminar_PerfilActivo_QuitaTambienElActivo()
    {
        // Arrange
        RepositorioPerfilesRadioJson repo = new(Ruta);
        PerfilRadio perfil = Perfil();
        await repo.GuardarAsync(perfil);
        await repo.EstablecerActivoAsync(perfil.Id);

        // Act
        bool eliminado = await repo.EliminarAsync(perfil.Id);

        // Assert
        eliminado.Should().BeTrue();
        (await repo.ObtenerActivoAsync()).Should().BeNull();
        (await repo.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Eliminar_Inexistente_DevuelveFalso()
    {
        // Act & Assert
        (await new RepositorioPerfilesRadioJson(Ruta).EliminarAsync(Guid.NewGuid())).Should().BeFalse();
    }

    [Fact]
    public async Task EstablecerActivo_PerfilInexistente_Lanza()
    {
        // Act
        Func<Task> accion = async () => await new RepositorioPerfilesRadioJson(Ruta).EstablecerActivoAsync(Guid.NewGuid());

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task EstablecerActivo_PersisteEntreInstancias()
    {
        // Arrange
        PerfilRadio perfil = Perfil();
        RepositorioPerfilesRadioJson repo = new(Ruta);
        await repo.GuardarAsync(perfil);
        await repo.EstablecerActivoAsync(perfil.Id);

        // Act
        Guid? activo = await new RepositorioPerfilesRadioJson(Ruta).ObtenerActivoAsync();

        // Assert
        activo.Should().Be(perfil.Id);
    }

    [Fact]
    public async Task ArchivoCorrupto_SeApartaYSeEmpiezaDeCero()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        await File.WriteAllTextAsync(Ruta, "{ esto no es json");
        RepositorioPerfilesRadioJson repo = new(Ruta, NullLogger<RepositorioPerfilesRadioJson>.Instance);

        // Act
        IReadOnlyList<PerfilRadio> perfiles = await repo.ListarAsync();

        // Assert
        perfiles.Should().BeEmpty();
        Directory.GetFiles(_carpeta, "perfiles-radio.json.corrupto-*").Should().ContainSingle();
    }

    [Fact]
    public async Task Guardar_NoDejaArchivoTemporal()
    {
        // Arrange
        RepositorioPerfilesRadioJson repo = new(Ruta);

        // Act
        await repo.GuardarAsync(Perfil());

        // Assert
        File.Exists(Ruta + ".tmp").Should().BeFalse();
        File.Exists(Ruta).Should().BeTrue();
    }

    [Fact]
    public async Task Guardar_ElArchivoNoContieneCredencialesNiClaves()
    {
        // Arrange
        RepositorioPerfilesRadioJson repo = new(Ruta);

        // Act
        await repo.GuardarAsync(Perfil());
        string contenido = await File.ReadAllTextAsync(Ruta);

        // Assert
        contenido.Should().NotContainEquivalentOf("password");
        contenido.Should().NotContainEquivalentOf("clave");
        contenido.Should().NotContainEquivalentOf("token");
    }

    [Fact]
    public async Task EscriturasConcurrentes_NoPierdenPerfiles()
    {
        // Arrange
        RepositorioPerfilesRadioJson repo = new(Ruta);

        // Act
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => repo.GuardarAsync(Perfil("P" + i))));

        // Assert
        (await new RepositorioPerfilesRadioJson(Ruta).ListarAsync()).Should().HaveCount(20);
    }

    [Fact]
    public async Task Listar_ConArchivoBloqueadoUnInstante_ReintentaYNoLoApartaComoCorrupto()
    {
        // Arrange: causa raiz del test fragil. Un bloqueo transitorio (antivirus, indexador) daba IOException,
        // el repositorio lo tomaba por "corrupto", apartaba el archivo y devolvia una lista vacia (perdida de perfiles).
        await new RepositorioPerfilesRadioJson(Ruta).GuardarAsync(Perfil("A"));
        using FileStream bloqueo = new(Ruta, FileMode.Open, FileAccess.Read, FileShare.None);
        Task liberar = Task.Run(async () =>
        {
            await Task.Delay(150);
            bloqueo.Dispose();
        });

        // Act
        IReadOnlyList<PerfilRadio> leidos = await new RepositorioPerfilesRadioJson(Ruta).ListarAsync();
        await liberar;

        // Assert
        leidos.Should().HaveCount(1);
        Directory.GetFiles(_carpeta, "perfiles-radio.json.corrupto-*").Should().BeEmpty();
    }

    [Fact]
    public async Task Migracion_NuevoRepositorio_NoEstaHechaYSeMarca()
    {
        // Arrange
        RepositorioPerfilesRadioJson repo = new(Ruta);

        // Act
        bool antes = await repo.MigracionRealizadaAsync();
        await repo.MarcarMigracionRealizadaAsync();
        bool despues = await new RepositorioPerfilesRadioJson(Ruta).MigracionRealizadaAsync();

        // Assert
        antes.Should().BeFalse();
        despues.Should().BeTrue();
    }

    // ---------------------------------------------------------------- migracion al arrancar

    private const string JsonAntiguo = @"{""UsarCatSerial"":true,""Puerto"":""COM3"",""Baudios"":38400,""Modelo"":""YaesuFt891"",""BitsDeDatos"":8,""BitsDeParada"":2,""Paridad"":""None"",""RtsEnable"":false,""DtrEnable"":false,""MetodoPtt"":""CAT"",""IntervaloPollingMs"":200,""HostRigctld"":""localhost"",""PuertoRigctld"":4532}";

    [Fact]
    public async Task Inicializador_ConConfiguracionAnterior_CreaElPerfilYNoActivaNinguno()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string antiguo = Path.Combine(_carpeta, "configuracion-rig.json");
        await File.WriteAllTextAsync(antiguo, JsonAntiguo);
        RepositorioPerfilesRadioJson repo = new(Ruta);
        InicializadorPerfilesRadio inicializador = new(repo, null, new[] { (antiguo, "Servicio") });

        // Act
        IReadOnlyList<PerfilRadio> creados = await inicializador.MigrarAsync();

        // Assert
        creados.Should().ContainSingle();
        creados[0].EsActivable.Should().BeTrue();
        (await repo.ListarAsync()).Should().ContainSingle();
        (await repo.ObtenerActivoAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Inicializador_DosConfiguracionesDistintas_CreaDosPerfilesSinActivarNinguno()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string servicio = Path.Combine(_carpeta, "servicio.json");
        string escritorio = Path.Combine(_carpeta, "escritorio.json");
        await File.WriteAllTextAsync(servicio, JsonAntiguo);
        await File.WriteAllTextAsync(escritorio, JsonAntiguo.Replace("COM3", "COM8", StringComparison.Ordinal).Replace("YaesuFt891", "IcomIc7300", StringComparison.Ordinal));
        RepositorioPerfilesRadioJson repo = new(Ruta);
        InicializadorPerfilesRadio inicializador = new(repo, null, new[] { (servicio, "Servicio"), (escritorio, "Escritorio") });

        // Act
        IReadOnlyList<PerfilRadio> creados = await inicializador.MigrarAsync();

        // Assert
        creados.Should().HaveCount(2);
        creados.Select(p => p.Nombre).Should().OnlyHaveUniqueItems();
        (await repo.ObtenerActivoAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Inicializador_SegundaVez_NoVuelveAMigrar()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string antiguo = Path.Combine(_carpeta, "configuracion-rig.json");
        await File.WriteAllTextAsync(antiguo, JsonAntiguo);
        RepositorioPerfilesRadioJson repo = new(Ruta);
        InicializadorPerfilesRadio inicializador = new(repo, null, new[] { (antiguo, "Servicio") });
        await inicializador.MigrarAsync();

        // Act
        IReadOnlyList<PerfilRadio> segunda = await new InicializadorPerfilesRadio(new RepositorioPerfilesRadioJson(Ruta), null, new[] { (antiguo, "Servicio") }).MigrarAsync();

        // Assert
        segunda.Should().BeEmpty();
        (await repo.ListarAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Inicializador_SinConfiguracionAnterior_MarcaLaMigracionYNoCreaNada()
    {
        // Arrange
        RepositorioPerfilesRadioJson repo = new(Ruta);
        InicializadorPerfilesRadio inicializador = new(repo, null, new[] { (Path.Combine(_carpeta, "no-existe.json"), "Servicio") });

        // Act
        IReadOnlyList<PerfilRadio> creados = await inicializador.MigrarAsync();

        // Assert
        creados.Should().BeEmpty();
        (await repo.MigracionRealizadaAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task Inicializador_YaHayPerfiles_NoMigraNada()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string antiguo = Path.Combine(_carpeta, "configuracion-rig.json");
        await File.WriteAllTextAsync(antiguo, JsonAntiguo);
        RepositorioPerfilesRadioJson repo = new(Ruta);
        await repo.GuardarAsync(Perfil("Existente"));
        InicializadorPerfilesRadio inicializador = new(repo, null, new[] { (antiguo, "Servicio") });

        // Act
        IReadOnlyList<PerfilRadio> creados = await inicializador.MigrarAsync();

        // Assert
        creados.Should().BeEmpty();
        (await repo.ListarAsync()).Should().ContainSingle().Which.Nombre.Should().Be("Existente");
    }

    [Fact]
    public async Task Inicializador_StartAsync_ConArchivoCorrupto_NoLanza()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string antiguo = Path.Combine(_carpeta, "configuracion-rig.json");
        await File.WriteAllTextAsync(antiguo, "{ roto");
        InicializadorPerfilesRadio inicializador = new(new RepositorioPerfilesRadioJson(Ruta), null, new[] { (antiguo, "Servicio") });

        // Act
        Func<Task> accion = async () => await inicializador.StartAsync(CancellationToken.None);

        // Assert
        await accion.Should().NotThrowAsync();
    }

    // ---------------------------------------------------------------- diagnostico

    [Fact]
    public void Diagnostico_ConservaSoloLosUltimos500()
    {
        // Arrange
        RegistroDiagnosticoCat registro = new();

        // Act
        for (int i = 0; i < 600; i++)
        {
            registro.Registrar(new IntercambioCat(DateTimeOffset.UtcNow, "rigctld", "f" + i, "ok", false));
        }

        // Assert
        IReadOnlyList<IntercambioCat> todos = registro.Obtener();
        todos.Should().HaveCount(RegistroDiagnosticoCat.Capacidad);
        todos[0].Orden.Should().Be("f100");
        todos[^1].Orden.Should().Be("f599");
    }

    [Fact]
    public void Diagnostico_ComoTexto_IncluyeHoraOrigenOrdenRespuestaYMarcaErrores()
    {
        // Arrange
        RegistroDiagnosticoCat registro = new();
        registro.Registrar(new IntercambioCat(new DateTimeOffset(2026, 11, 24, 10, 30, 15, 123, TimeSpan.Zero), "rigctld", "F 7074000", "RPRT -1", true));

        // Act
        string texto = registro.ComoTexto();

        // Assert
        texto.Should().Contain("10:30:15.123");
        texto.Should().Contain("rigctld > F 7074000 < RPRT -1");
        texto.Should().Contain("[ERROR]");
    }

    [Fact]
    public void Diagnostico_Limpiar_VaciaElHistorial()
    {
        // Arrange
        RegistroDiagnosticoCat registro = new();
        registro.Registrar(new IntercambioCat(DateTimeOffset.UtcNow, "CAT", "46", "ok", false));

        // Act
        registro.Limpiar();

        // Assert
        registro.Obtener().Should().BeEmpty();
    }

    [Fact]
    public void Diagnostico_NuevoIntercambio_DisparaElEventoParaLaVistaEnVivo()
    {
        // Arrange
        RegistroDiagnosticoCat registro = new();
        IntercambioCat? recibido = null;
        registro.IntercambioRegistrado += (_, i) => recibido = i;

        // Act
        registro.Registrar(new IntercambioCat(DateTimeOffset.UtcNow, "CAT", "46", "ok", false));

        // Assert
        recibido.Should().NotBeNull();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_carpeta))
            {
                Directory.Delete(_carpeta, true);
            }
        }
        catch (IOException)
        {
            // Limpieza de temporales: no es critico.
        }
    }
}
