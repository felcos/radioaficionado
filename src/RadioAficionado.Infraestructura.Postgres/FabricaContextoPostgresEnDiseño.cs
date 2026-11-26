using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Postgres;

/// <summary>
/// Fabrica de contexto en tiempo de diseno para PostgreSQL (<c>dotnet ef migrations add / script</c>).
/// NO se conecta a ninguna base de datos: generar migraciones y scripts no necesita conexion.
/// </summary>
/// <remarks>
/// Cómo se usa: <c>dotnet ef migrations add Nombre --project src/RadioAficionado.Infraestructura.Postgres --context ContextoRadioAficionado</c>.
/// La cadena de conexion es solo un marcador (sin contrasena); no se aplica nunca nada a produccion desde aqui (Art. 15).
/// </remarks>
public sealed class FabricaContextoPostgresEnDiseño : IDesignTimeDbContextFactory<ContextoRadioAficionado>
{
    /// <summary>Marcador de conexion de diseno (sin credenciales).</summary>
    private const string ConexionDeDiseno = "Host=localhost;Database=radioaficionado_diseno;Username=diseno";

    /// <summary>
    /// Crea el contexto configurado igual que <c>AgregarPostgres</c> (nomenclatura en minusculas con guiones bajos y tabla de historial propia).
    /// </summary>
    /// <param name="args">Argumentos de la linea de comandos (no utilizados).</param>
    /// <returns>Instancia de <see cref="ContextoRadioAficionado"/> para PostgreSQL.</returns>
    public ContextoRadioAficionado CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<ContextoRadioAficionado> constructor = new();
        ConfiguracionPostgres.ConfigurarOpciones(constructor, ConexionDeDiseno);
        return new ContextoRadioAficionado(constructor.Options);
    }
}
