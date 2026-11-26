using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using RadioAficionado.Dominio.Activaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Postgres;
using RadioAficionado.Infraestructura.Tests.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Postgres;

/// <summary>
/// Esquema de PostgreSQL verificado SIN base de datos (PRP saneamiento-tecnico, Fases 2 y 3): nomenclatura en minusculas con guiones bajos,
/// fechas nativas solo en Npgsql, SQLite sin cambios, migraciones coherentes con el modelo y la Web sin <c>Migrate()</c>.
/// </summary>
public sealed class EsquemaPostgresTests
{
    private static ContextoRadioAficionado CrearContextoPostgres()
    {
        DbContextOptionsBuilder<ContextoRadioAficionado> opciones = new();
        ConfiguracionPostgres.ConfigurarOpciones(opciones, "Host=localhost;Database=solo_modelo;Username=nadie");
        return new ContextoRadioAficionado(opciones.Options);
    }

    private static IEntityType Entidad<T>(ContextoRadioAficionado contexto)
    {
        IModel modelo = contexto.GetService<IDesignTimeModel>().Model;
        return modelo.FindEntityType(typeof(T))!;
    }

    private static readonly string[] _propiedadesDeFechaQso = ["FechaHoraInicio", "FechaHoraFin", "FechaCreacion", "FechaModificacion"];
    private static readonly string[] _propiedadesDeFechaActivacion = ["FechaInicio", "FechaFin", "FechaCreacion", "FechaModificacion"];

    [Fact]
    public void Postgres_UsaNombresEnMinusculasConGuionesBajos()
    {
        // Arrange
        using ContextoRadioAficionado contexto = CrearContextoPostgres();

        // Act
        IEntityType qsos = Entidad<Qso>(contexto);

        // Assert
        qsos.GetTableName().Should().Be("qsos");
        Entidad<Activacion>(contexto).GetTableName().Should().Be("activaciones");
        StoreObjectIdentifier tabla = StoreObjectIdentifier.Table("qsos");
        qsos.FindProperty("FechaHoraInicio")!.GetColumnName(tabla).Should().Be("fecha_hora_inicio");
        qsos.FindProperty("IndicativoContacto")!.GetColumnName(tabla).Should().Be("indicativo_contacto");
    }

    [Fact]
    public void Postgres_LasOchoFechasSonTimestamptz()
    {
        // Arrange
        using ContextoRadioAficionado contexto = CrearContextoPostgres();
        IEntityType qso = Entidad<Qso>(contexto);
        IEntityType activacion = Entidad<Activacion>(contexto);

        // Act
        IEnumerable<string?> tipos = _propiedadesDeFechaQso.Select(n => qso.FindProperty(n)!.GetColumnType())
            .Concat(_propiedadesDeFechaActivacion.Select(n => activacion.FindProperty(n)!.GetColumnType()));

        // Assert
        tipos.Should().HaveCount(8).And.OnlyContain(t => t == "timestamp with time zone");
    }

    [Fact]
    public void Postgres_ElConvertidorNormalizaAUtcYConservaElInstante()
    {
        // Arrange
        using ContextoRadioAficionado contexto = CrearContextoPostgres();
        ValueConverter convertidor = Entidad<Qso>(contexto).FindProperty("FechaHoraInicio")!.GetValueConverter()!;
        DateTimeOffset conDesfase = new(2026, 6, 1, 14, 30, 0, TimeSpan.FromHours(2));

        // Act
        DateTimeOffset guardada = (DateTimeOffset)convertidor.ConvertToProvider(conDesfase)!;

        // Assert
        guardada.Offset.Should().Be(TimeSpan.Zero, "Npgsql solo acepta timestamptz con desfase cero");
        guardada.UtcDateTime.Should().Be(conDesfase.UtcDateTime);
        guardada.Should().Be(conDesfase, "el instante no cambia");
    }

    [Fact]
    public void Sqlite_ConservaLasFechasComoTexto()
    {
        // Arrange
        using ContextoSqliteEnMemoria bd = new();
        IEntityType qso = bd.Contexto.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Qso))!;

        // Act
        IProperty propiedad = qso.FindProperty("FechaHoraInicio")!;

        // Assert
        propiedad.GetValueConverter()!.ProviderClrType.Should().Be(typeof(string));
        qso.GetTableName().Should().Be("Qsos", "SQLite conserva PascalCase (ADR-008)");
    }

    [Fact]
    public void Migraciones_LaLineaBaseYLasFechasEstanEnElEnsambladoDePostgres()
    {
        // Arrange
        using ContextoRadioAficionado contexto = CrearContextoPostgres();

        // Act
        IEnumerable<string> migraciones = contexto.Database.GetMigrations();

        // Assert
        migraciones.Should().HaveCount(2);
        migraciones.First().Should().EndWith("_LineaBaseContextoRadioAficionado");
        migraciones.Last().Should().EndWith("_FechasATimestamptz");
    }

    [Fact]
    public void Migraciones_ElSnapshotCoincideConElModeloActual()
    {
        // Arrange
        using ContextoRadioAficionado contexto = CrearContextoPostgres();

        // Act
        bool cambiosPendientes = contexto.Database.HasPendingModelChanges();

        // Assert
        cambiosPendientes.Should().BeFalse("si el modelo cambia hay que generar una migracion nueva (y revisarla, Art. 15)");
    }

    [Fact]
    public void Migraciones_UsaUnaTablaDeHistorialPropia()
    {
        // Arrange
        using ContextoRadioAficionado contexto = CrearContextoPostgres();

        // Act
        IHistoryRepository historial = contexto.GetService<IHistoryRepository>();

        // Assert
        historial.GetCreateScript().Should().Contain(ConfiguracionPostgres.TablaHistorial);
        ConfiguracionPostgres.TablaHistorial.Should().NotBe("__EFMigrationsHistory");
    }

    [Fact]
    public void ElMotorDeLaLineaBase_NoCreaQsosNiActivacionesEnElScriptDeRegistro()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();

        // Act
        string sql = File.ReadAllText(Path.Combine(raiz!, "docs", "migraciones", "postgres-baseline-ef-registrar.sql"));

        // Assert: registra la linea base como aplicada sin recrear las tablas existentes
        sql.Should().NotContain("CREATE TABLE qsos").And.NotContain("CREATE TABLE activaciones");
        sql.Should().Contain("INSERT INTO __ef_historial_radioaficionado");
        sql.Should().Contain("BEGIN;").And.Contain("COMMIT;");
    }

    [Fact]
    public void LaWeb_NoAplicaMigracionesAlArrancar()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();
        string web = Path.Combine(raiz!, "src", "RadioAficionado.Web");

        // Act
        List<string> conMigrate = Directory.GetFiles(web, "*.cs", SearchOption.TopDirectoryOnly)
            .Concat(Directory.GetFiles(Path.Combine(web, "Servicios"), "*.cs"))
            .Where(f => File.ReadAllText(f).Contains(".Migrate(", StringComparison.Ordinal) || File.ReadAllText(f).Contains("MigrateAsync(", StringComparison.Ordinal))
            .ToList();

        // Assert
        conMigrate.Should().BeEmpty("en produccion las migraciones se aplican a mano con scripts revisados (ADR-012)");
    }

    private static string? BuscarRaiz()
    {
        DirectoryInfo? carpeta = new(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "RadioAficionado.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        return carpeta?.FullName;
    }
}
