using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Postgres;

/// <summary>
/// Configuración del proveedor PostgreSQL para la aplicación web.
/// </summary>
public static class ConfiguracionPostgres
{
    /// <summary>
    /// Registra el contexto de base de datos con el proveedor PostgreSQL.
    /// </summary>
    /// <param name="servicios">Colección de servicios.</param>
    /// <param name="cadenaDeConexion">Cadena de conexión PostgreSQL (obligatoria).</param>
    /// <returns>La colección de servicios para encadenar llamadas.</returns>
    /// <exception cref="ArgumentException">Si la cadena de conexión es nula o vacía.</exception>
    public static IServiceCollection AgregarPostgres(
        this IServiceCollection servicios,
        string cadenaDeConexion)
    {
        if (string.IsNullOrWhiteSpace(cadenaDeConexion))
        {
            throw new ArgumentException(
                "La cadena de conexión PostgreSQL es obligatoria.",
                nameof(cadenaDeConexion));
        }

        servicios.AddDbContext<ContextoRadioAficionado>(opciones => ConfigurarOpciones(opciones, cadenaDeConexion));

        return servicios;
    }

    /// <summary>Nombre de la tabla de historial de migraciones del contexto principal (distinta de la de Identity).</summary>
    public const string TablaHistorial = "__ef_historial_radioaficionado";

    /// <summary>
    /// Aplica a unas opciones de contexto la configuracion de PostgreSQL: proveedor, ensamblado de migraciones, tabla de historial
    /// propia y nomenclatura en minusculas con guiones bajos. Compartido por <c>AgregarPostgres</c> y la fabrica de diseno.
    /// </summary>
    /// <param name="opciones">Constructor de opciones.</param>
    /// <param name="cadenaDeConexion">Cadena de conexion.</param>
    /// <returns>El mismo constructor para encadenar.</returns>
    public static DbContextOptionsBuilder ConfigurarOpciones(DbContextOptionsBuilder opciones, string cadenaDeConexion)
    {
        ArgumentNullException.ThrowIfNull(opciones);

        opciones.UseNpgsql(cadenaDeConexion, npgsql =>
        {
            // Migraciones del contexto principal en este ensamblado, con historial propio para no mezclarlo con el de Identity.
            // La Web NUNCA llama a Migrate(): se aplican a mano con scripts revisados (Art. 15, ADR-012).
            npgsql.MigrationsAssembly(typeof(ConfiguracionPostgres).Assembly.GetName().Name);
            npgsql.MigrationsHistoryTable(TablaHistorial);
        });
        // snake_case solo en PostgreSQL (Art. 23). SQLite de escritorio conserva
        // PascalCase porque comparte la configuración Fluent (ver ADR-008).
        opciones.UseSnakeCaseNamingConvention();
        return opciones;
    }
}
