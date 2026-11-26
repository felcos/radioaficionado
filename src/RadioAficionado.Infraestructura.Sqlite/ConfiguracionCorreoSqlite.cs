using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Infraestructura.Correo.Persistencia;

namespace RadioAficionado.Infraestructura.Sqlite;

/// <summary>
/// Registro del contexto del buzon de correo de radio (solo SQLite, fichero propio). Se registra unicamente en el Servicio local y en Escritorio:
/// nunca en la Web publica (ADR-007, ADR-022).
/// </summary>
public static class ConfiguracionCorreoSqlite
{
    /// <summary>Nombre de la tabla de historial de migraciones del buzon (separada de la del contexto compartido).</summary>
    public const string TablaHistorial = "__historial_correo";

    /// <summary>Registra la fabrica de contextos del buzon sobre el fichero indicado, con WAL y sincronizacion completa.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="rutaBaseDatos">Ruta del fichero de base de datos del buzon.</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarCorreoSqlite(this IServiceCollection servicios, string rutaBaseDatos)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        if (string.IsNullOrWhiteSpace(rutaBaseDatos))
        {
            throw new ArgumentException("La ruta de la base de datos es obligatoria.", nameof(rutaBaseDatos));
        }

        servicios.AddDbContextFactory<ContextoCorreoRadio>(opciones => Configurar(opciones, rutaBaseDatos));
        return servicios;
    }

    /// <summary>Configura las opciones del contexto del buzon (tambien las usan las pruebas).</summary>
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

/// <summary>Fabrica en tiempo de diseno del contexto del buzon, para <c>dotnet ef migrations</c>.</summary>
public sealed class FabricaContextoCorreoEnDiseno : IDesignTimeDbContextFactory<ContextoCorreoRadio>
{
    /// <summary>Crea el contexto de diseno.</summary>
    /// <param name="args">Argumentos (no se usan).</param>
    /// <returns>Contexto.</returns>
    public ContextoCorreoRadio CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<ContextoCorreoRadio> opciones = new();
        ConfiguracionCorreoSqlite.Configurar(opciones, "correo-diseno.db");
        return new ContextoCorreoRadio(opciones.Options);
    }
}
