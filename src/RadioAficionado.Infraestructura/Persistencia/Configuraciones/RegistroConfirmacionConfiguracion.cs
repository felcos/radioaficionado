using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Persistencia.Configuraciones;

/// <summary>
/// Configuración de EF Core para <see cref="RegistroConfirmacion"/>.
/// Contexto compartido entre SQLite y Postgres (ADR-008): sin nombre de tabla fijado, columnas sin
/// nombres de BD explícitos y CHECK escritos con identificadores sin comillas de una sola palabra
/// (válidos tanto con el nombre PascalCase de SQLite como con el snake_case de Postgres).
/// </summary>
public sealed class RegistroConfirmacionConfiguracion : IEntityTypeConfiguration<RegistroConfirmacion>
{
    /// <summary>
    /// Configura claves, conversiones, índice único, relación con Qsos y restricciones CHECK.
    /// </summary>
    /// <param name="builder">Constructor de la configuración de la entidad.</param>
    public void Configure(EntityTypeBuilder<RegistroConfirmacion> builder)
    {
        // Sin ToTable(nombre): el nombre se deriva del DbSet ("RegistrosConfirmacion") para respetar ADR-008.
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id)
            .ValueGeneratedNever();

        builder.Property(r => r.QsoId)
            .IsRequired();

        builder.Property(r => r.Servicio)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(r => r.Estado)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        // DateTimeOffset -> string ISO 8601 "O", igual que el resto del modelo (ver DEUDA de fechas).
        builder.Property(r => r.FechaEnvio)
            .HasConversion(
                v => v.HasValue ? v.Value.ToString("O") : null,
                v => v != null ? DateTimeOffset.Parse(v) : (DateTimeOffset?)null);

        builder.Property(r => r.FechaConfirmacion)
            .HasConversion(
                v => v.HasValue ? v.Value.ToString("O") : null,
                v => v != null ? DateTimeOffset.Parse(v) : (DateTimeOffset?)null);

        builder.Property(r => r.Motivo)
            .HasMaxLength(RegistroConfirmacion.LongitudMaximaMotivo);

        // Un registro por contacto y servicio: garantiza la idempotencia del envío.
        builder.HasIndex(r => new { r.QsoId, r.Servicio })
            .IsUnique();

        builder.HasIndex(r => new { r.Servicio, r.Estado });

        builder.HasOne<Qso>()
            .WithMany()
            .HasForeignKey(r => r.QsoId)
            .OnDelete(DeleteBehavior.Cascade);

        // Winlink, Qrz, HamQth y Webhook tampoco son servicios de confirmacion: solo guardan credenciales (no cambian el modelo ya migrado).
        // RelayWeb y AprsIs solo existen para IAlmacenCredenciales (clave de la app de casa hacia la Web y codigo de APRS-IS): nunca se guarda un registro de confirmacion con ellos.
        // Se excluye para no cambiar la restriccion ya migrada en SQLite.
        string servicios = string.Join(",", Enum.GetNames<ServicioExterno>().Where(n => n != nameof(ServicioExterno.RelayWeb) && n != nameof(ServicioExterno.AprsIs) && n != nameof(ServicioExterno.Winlink) && n != nameof(ServicioExterno.Qrz) && n != nameof(ServicioExterno.HamQth) && n != nameof(ServicioExterno.Webhook)).Select(n => $"'{n}'"));
        string estados = string.Join(",", Enum.GetNames<EstadoConfirmacion>().Select(n => $"'{n}'"));

        // ToTable con lambda SIN nombre: solo añade las restricciones, no fija el nombre de la tabla.
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_RegistrosConfirmacion_Servicio", $"Servicio IN ({servicios})");
            t.HasCheckConstraint("CK_RegistrosConfirmacion_Estado", $"Estado IN ({estados})");
            t.HasCheckConstraint("CK_RegistrosConfirmacion_Motivo", "Estado <> 'Rechazado' OR Motivo IS NOT NULL");
        });
    }
}
