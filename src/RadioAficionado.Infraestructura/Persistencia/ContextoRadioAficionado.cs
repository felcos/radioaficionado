using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using RadioAficionado.Dominio.Activaciones;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Persistencia;

/// <summary>
/// Contexto de base de datos principal de RadioAficionado.
/// </summary>
public class ContextoRadioAficionado : DbContext
{
    /// <summary>
    /// Tabla de contactos de radio (QSOs).
    /// </summary>
    public DbSet<Qso> Qsos => Set<Qso>();

    /// <summary>
    /// Tabla de activaciones de radio (POTA, SOTA, WWFF, IOTA).
    /// </summary>
    public DbSet<Activacion> Activaciones => Set<Activacion>();

    /// <summary>
    /// Estado de confirmación por contacto y servicio (LoTW, eQSL, Club Log, QSL de papel).
    /// El nombre de la tabla deriva de este DbSet (ADR-008): no se fija con ToTable.
    /// </summary>
    public DbSet<RegistroConfirmacion> RegistrosConfirmacion => Set<RegistroConfirmacion>();

    /// <summary>Estado de entrega de contactos a destinos externos (Wavelog, N1MM+, ADIF por UDP).</summary>
    public DbSet<EntregaQso> EntregasQso => Set<EntregaQso>();

    /// <summary>Campos ADIF no interpretados de cada contacto.</summary>
    public DbSet<CamposAdifQso> CamposAdifQsos => Set<CamposAdifQso>();

    /// <summary>
    /// Libreta de memorias de radio (PRP herramientas-extra). Solo SQLite (Servicio, Escritorio, Movil): en Postgres la entidad se ignora.
    /// El nombre de la tabla deriva de este DbSet (ADR-008).
    /// </summary>
    public DbSet<Dominio.HerramientasExtra.MemoriaRadio> MemoriasRadio => Set<Dominio.HerramientasExtra.MemoriaRadio>();

    /// <summary>
    /// Crea una nueva instancia del contexto.
    /// </summary>
    /// <param name="opciones">Opciones de configuración del contexto.</param>
    public ContextoRadioAficionado(DbContextOptions<ContextoRadioAficionado> opciones)
        : base(opciones)
    {
    }

    /// <summary>
    /// Configura el modelo de entidades aplicando las configuraciones del ensamblado.
    /// </summary>
    /// <param name="modelBuilder">Constructor del modelo.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ContextoRadioAficionado).Assembly);

        // Solo PostgreSQL: fechas con tipo nativo (timestamptz). SQLite conserva el texto ISO "O" (ordena bien con ORDER BY) y no cambia.
        // La comprobacion por nombre de proveedor evita depender del paquete de Npgsql desde esta capa (ADR-008, actualizacion ADR-012).
        if (string.Equals(Database.ProviderName, ProveedorPostgres, StringComparison.Ordinal))
        {
            UsarFechasNativas(modelBuilder);

            // La libreta de memorias es local (SQLite): la linea base de Postgres no debe incluirla (PRP herramientas-extra).
            modelBuilder.Ignore<Dominio.HerramientasExtra.MemoriaRadio>();
        }

        base.OnModelCreating(modelBuilder);
    }

    /// <summary>Nombre del proveedor de EF Core para PostgreSQL (<c>Npgsql.EntityFrameworkCore.PostgreSQL</c>).</summary>
    internal const string ProveedorPostgres = "Npgsql.EntityFrameworkCore.PostgreSQL";

    /// <summary>
    /// Convierte las 8 columnas de fecha de <c>qsos</c> y <c>activaciones</c> a <c>timestamp with time zone</c>. Npgsql solo acepta
    /// <see cref="DateTimeOffset"/> con desfase cero, asi que se normaliza a UTC al escribir: se conserva el instante, no el desfase original.
    /// </summary>
    private static void UsarFechasNativas(ModelBuilder modelBuilder)
    {
        ValueConverter<DateTimeOffset, DateTimeOffset> aUtc = new(v => v.ToUniversalTime(), v => v);
        const string TipoColumna = "timestamp with time zone";

        EntityTypeBuilder<Qso> qso = modelBuilder.Entity<Qso>();
        qso.Property(q => q.FechaHoraInicio).HasConversion(aUtc).HasColumnType(TipoColumna);
        qso.Property(q => q.FechaHoraFin).HasConversion(aUtc).HasColumnType(TipoColumna);
        qso.Property(q => q.FechaCreacion).HasConversion(aUtc).HasColumnType(TipoColumna);
        qso.Property(q => q.FechaModificacion).HasConversion(aUtc).HasColumnType(TipoColumna);

        EntityTypeBuilder<Activacion> activacion = modelBuilder.Entity<Activacion>();
        activacion.Property(a => a.FechaInicio).HasConversion(aUtc).HasColumnType(TipoColumna);
        activacion.Property(a => a.FechaFin).HasConversion(aUtc).HasColumnType(TipoColumna);
        activacion.Property(a => a.FechaCreacion).HasConversion(aUtc).HasColumnType(TipoColumna);
        activacion.Property(a => a.FechaModificacion).HasConversion(aUtc).HasColumnType(TipoColumna);
    }
}
