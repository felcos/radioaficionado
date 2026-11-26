using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RadioAficionado.Aplicacion.HerramientasExtra;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Infraestructura.HerramientasExtra;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Postgres;

namespace RadioAficionado.Infraestructura.Tests.HerramientasExtra;

/// <summary>Migracion de SQLite, restricciones CHECK, repositorio, entidad ignorada en Postgres y casos de uso de extremo a extremo.</summary>
public sealed class PersistenciaMemoriasTests : IDisposable
{
    private readonly SqliteConnection _conexion;

    public PersistenciaMemoriasTests()
    {
        _conexion = new SqliteConnection("DataSource=:memory:");
        _conexion.Open();
        using ContextoRadioAficionado c = Nuevo();
        c.Database.Migrate();
    }

    public void Dispose() => _conexion.Dispose();

    private ContextoRadioAficionado Nuevo()
    {
        DbContextOptions<ContextoRadioAficionado> opciones = new DbContextOptionsBuilder<ContextoRadioAficionado>()
            .UseSqlite(_conexion, s => s.MigrationsAssembly("RadioAficionado.Infraestructura.Sqlite"))
            // Otros PRP pueden tener cambios de modelo pendientes de su propia migracion: aqui solo se prueba la de MemoriasRadio.
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
        return new ContextoRadioAficionado(opciones);
    }

    private static MemoriaRadio Mem(string nombre, long hz, string grupo = "General", int orden = 0)
    {
        MemoriaRadio m = new() { Nombre = nombre, FrecuenciaHz = hz, Grupo = grupo, Orden = orden, Modo = "FM", PotenciaVatios = 5.0, Notas = "n" };
        ValidadorMemoria.Normalizar(m);
        return m;
    }

    [Fact]
    public void Migracion_CreaLaTablaMemoriasRadioConSuIndice()
    {
        // Arrange
        using ContextoRadioAficionado c = Nuevo();

        // Act
        List<string> tablas = c.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type='table'").ToList();
        List<string> indices = c.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type='index'").ToList();

        // Assert
        tablas.Should().Contain("MemoriasRadio");
        indices.Should().Contain("IX_MemoriasRadio_Grupo_Nombre_FrecuenciaHz_Modo");
    }

    [Fact]
    public void Snapshot_IncluyeLaEntidadMemoriaRadioConSuTablaSinToTableExplicito()
    {
        // Arrange
        using ContextoRadioAficionado c = Nuevo();

        // Act
        IModel? snapshot = c.GetService<IMigrationsAssembly>().ModelSnapshot?.Model;
        IEntityType? entidad = snapshot?.FindEntityType(typeof(MemoriaRadio));

        // Assert
        entidad.Should().NotBeNull("la migracion AgregarMemoriasRadio debe estar en el snapshot (Art. 15)");
        entidad!.GetTableName().Should().Be("MemoriasRadio");
    }

    [Theory]
    [InlineData("INSERT INTO MemoriasRadio (Id,Grupo,Nombre,FrecuenciaHz,Duplex,Modo,TipoTono,Orden,FechaCreacion) VALUES ('11111111-1111-1111-1111-111111111111','G','N',0,'Ninguno','FM','Ninguno',0,'x')")]
    [InlineData("INSERT INTO MemoriasRadio (Id,Grupo,Nombre,FrecuenciaHz,Duplex,Modo,TipoTono,Orden,FechaCreacion) VALUES ('11111111-1111-1111-1111-111111111111','G','N',100,'Raro','FM','Ninguno',0,'x')")]
    [InlineData("INSERT INTO MemoriasRadio (Id,Grupo,Nombre,FrecuenciaHz,Duplex,Modo,TipoTono,Orden,FechaCreacion) VALUES ('11111111-1111-1111-1111-111111111111','G','N',100,'Ninguno','FM','Raro',0,'x')")]
    public void Check_FilaConValoresImposibles_LaBaseDeDatosLaRechaza(string sql)
    {
        // Arrange
        using ContextoRadioAficionado c = Nuevo();

        // Act
        Action accion = () => c.Database.ExecuteSqlRaw(sql);

        // Assert
        accion.Should().Throw<Exception>().Which.Message.Should().Contain("CHECK");
    }

    [Fact]
    public async Task Repositorio_AgregarListarActualizarYEliminar_FuncionaConFechasDeOffset()
    {
        // Arrange
        using ContextoRadioAficionado c = Nuevo();
        RepositorioMemorias repo = new(c);
        MemoriaRadio a = Mem("B", 145_600_000, "Dos", 1);
        MemoriaRadio b = Mem("A", 145_500_000, "Dos", 0);
        MemoriaRadio otro = Mem("C", 7_100_000, "Uno");
        a.FechaCreacion = new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.FromHours(2));

        // Act
        await repo.AgregarAsync(new[] { a, b, otro }, CancellationToken.None);
        IReadOnlyList<MemoriaRadio> todas = await repo.ListarAsync(null, CancellationToken.None);
        IReadOnlyList<MemoriaRadio> dos = await repo.ListarAsync("Dos", CancellationToken.None);
        MemoriaRadio? leida = await repo.ObtenerAsync(a.Id, CancellationToken.None);
        leida!.Nombre = "B2";
        bool actualizada = await repo.ActualizarAsync(leida, CancellationToken.None);
        bool borrada = await repo.EliminarAsync(otro.Id, CancellationToken.None);
        int total = await repo.ContarAsync(CancellationToken.None);

        // Assert
        todas.Select(m => m.Nombre).Should().Equal("A", "B", "C");
        dos.Select(m => m.Nombre).Should().Equal("A", "B");
        leida.FechaCreacion.Should().Be(a.FechaCreacion);
        actualizada.Should().BeTrue();
        borrada.Should().BeTrue();
        total.Should().Be(2);
        (await repo.ObtenerAsync(a.Id, CancellationToken.None))!.Nombre.Should().Be("B2");
    }

    [Fact]
    public async Task Repositorio_ActualizarYEliminarInexistentes_DevuelvenFalse()
    {
        // Arrange
        using ContextoRadioAficionado c = Nuevo();
        RepositorioMemorias repo = new(c);

        // Act
        bool actualizada = await repo.ActualizarAsync(Mem("X", 1), CancellationToken.None);
        bool borrada = await repo.EliminarAsync(Guid.NewGuid(), CancellationToken.None);

        // Assert
        actualizada.Should().BeFalse();
        borrada.Should().BeFalse();
    }

    [Fact]
    public void Postgres_LaEntidadMemoriaRadioQuedaFueraDelModelo()
    {
        // Arrange
        DbContextOptionsBuilder<ContextoRadioAficionado> opciones = new();
        ConfiguracionPostgres.ConfigurarOpciones(opciones, "Host=localhost;Database=solo_modelo;Username=nadie");
        using ContextoRadioAficionado c = new(opciones.Options);

        // Act
        IModel modelo = c.GetService<IDesignTimeModel>().Model;

        // Assert
        modelo.FindEntityType(typeof(MemoriaRadio)).Should().BeNull();
        modelo.FindEntityType(typeof(RadioAficionado.Dominio.Entidades.Qso)).Should().NotBeNull();
    }

    [Fact]
    public async Task ExtremoAExtremo_ImportarUnFicheroChirpDe500Canales_LosVeEnLaLibretaYVuelveAExportarse()
    {
        // Arrange
        using ContextoRadioAficionado c = Nuevo();
        ServicioMemorias servicio = new(new RepositorioMemorias(c),
            new ILectorMemorias[] { new LectorMemoriasChirp(), new LectorMemoriasPropio() },
            new IEscritorMemorias[] { new EscritorMemoriasChirp(), new EscritorMemoriasPropio() },
            new EstadoLibretaMemorias());
        List<MemoriaRadio> origen = Enumerable.Range(0, 500).Select(i => Mem("Canal " + i, 144_000_000 + (i * 12_500L), "General", i)).ToList();
        string fichero = new EscritorMemoriasChirp().Escribir(origen).Replace("\r\n", "\n", StringComparison.Ordinal) + "999,Malo,xx,,,,,,,,FM\n";

        // Act
        ResultadoImportacionMemorias r = await servicio.ImportarAsync(fichero, FormatoMemorias.Auto, "Importadas", PoliticaDuplicados.Omitir, CancellationToken.None);
        IReadOnlyList<MemoriaRadio> guardadas = await servicio.ListarAsync("Importadas", null, CancellationToken.None);
        ExportacionMemorias exportadas = await servicio.ExportarAsync(FormatoMemorias.Propio, null, CancellationToken.None);
        ResultadoImportacionMemorias segunda = await servicio.ImportarAsync(exportadas.Contenido, FormatoMemorias.Auto, null, PoliticaDuplicados.Omitir, CancellationToken.None);

        // Assert
        r.Formato.Should().Be(FormatoMemorias.Chirp);
        r.Importadas.Should().Be(500);
        r.Rechazadas.Should().ContainSingle();
        guardadas.Should().HaveCount(500);
        guardadas.Select(m => m.Orden).Should().BeInAscendingOrder();
        segunda.Importadas.Should().Be(0);
        segunda.Omitidas.Should().Be(500);
    }
}
