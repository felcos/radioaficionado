using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Infraestructura.Correo.Persistencia;
using RadioAficionado.Infraestructura.Emergencias.Persistencia;

namespace RadioAficionado.Infraestructura.Sqlite;

/// <summary>
/// Registro del contexto de emergencias (solo SQLite, fichero propio). Se registra unicamente en el Servicio local y en Escritorio:
/// nunca en la Web publica (ADR-007).
/// </summary>
public static class ConfiguracionEmergenciasSqlite
{
    /// <summary>Nombre de la tabla de historial de migraciones de emergencias (separada de las de los demas contextos).</summary>
    public const string TablaHistorial = "__historial_emergencias";

    /// <summary>Registra la fabrica de contextos de emergencias sobre el fichero indicado, con WAL y sincronizacion completa.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="rutaBaseDatos">Ruta del fichero de base de datos.</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarEmergenciasSqlite(this IServiceCollection servicios, string rutaBaseDatos)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        if (string.IsNullOrWhiteSpace(rutaBaseDatos))
        {
            throw new ArgumentException("La ruta de la base de datos es obligatoria.", nameof(rutaBaseDatos));
        }

        servicios.AddDbContextFactory<ContextoEmergencias>(opciones => Configurar(opciones, rutaBaseDatos));
        return servicios;
    }

    /// <summary>Configura las opciones del contexto (tambien las usan las pruebas).</summary>
    /// <param name="opciones">Constructor de opciones.</param>
    /// <param name="rutaBaseDatos">Ruta del fichero.</param>
    /// <returns>El mismo constructor.</returns>
    public static DbContextOptionsBuilder Configurar(DbContextOptionsBuilder opciones, string rutaBaseDatos)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        return opciones
            .UseSqlite(
                "Data Source=" + rutaBaseDatos,
                sqlite => sqlite
                    .MigrationsAssembly("RadioAficionado.Infraestructura.Sqlite")
                    .MigrationsHistoryTable(TablaHistorial))
            .AddInterceptors(new InterceptorDurabilidadSqlite());
    }
}

/// <summary>Fabrica en tiempo de diseno del contexto de emergencias, para <c>dotnet ef migrations</c>.</summary>
public sealed class FabricaContextoEmergenciasEnDiseno : IDesignTimeDbContextFactory<ContextoEmergencias>
{
    /// <summary>Crea el contexto de diseno.</summary>
    /// <param name="args">Argumentos (no se usan).</param>
    /// <returns>Contexto.</returns>
    public ContextoEmergencias CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<ContextoEmergencias> opciones = new();
        ConfiguracionEmergenciasSqlite.Configurar(opciones, "emergencias-diseno.db");
        return new ContextoEmergencias(opciones.Options);
    }
}
