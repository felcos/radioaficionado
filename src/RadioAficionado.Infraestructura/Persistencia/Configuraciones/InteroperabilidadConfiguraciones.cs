using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Persistencia.Configuraciones;

/// <summary>Mapeo EF de <see cref="EntregaQso"/>. Sin nombre de tabla fijo: se deriva del DbSet (ADR-008).</summary>
public sealed class EntregaQsoConfiguracion : IEntityTypeConfiguration<EntregaQso>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<EntregaQso> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.QsoId).IsRequired();

        builder.Property(e => e.Destino).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20).IsRequired();

        // Fechas como texto ISO "O" (ADR-008 y deuda de fechas).
        builder.Property(e => e.FechaEnvio).HasConversion(
            v => v.HasValue ? v.Value.ToString("O") : null,
            v => v != null ? DateTimeOffset.Parse(v) : (DateTimeOffset?)null);

        builder.Property(e => e.Motivo).HasMaxLength(EntregaQso.LongitudMaximaMotivo);
        builder.Property(e => e.Intentos).IsRequired();

        // Un registro por contacto y destino: idempotencia de la entrega.
        builder.HasIndex(e => new { e.QsoId, e.Destino }).IsUnique();
        builder.HasIndex(e => new { e.Destino, e.Estado });

        builder.HasOne<Qso>().WithMany().HasForeignKey(e => e.QsoId).OnDelete(DeleteBehavior.Cascade);

        string destinos = string.Join(",", Enum.GetNames<DestinoEntrega>().Select(n => $"'{n}'"));
        string estados = string.Join(",", Enum.GetNames<EstadoEntrega>().Select(n => $"'{n}'"));
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_EntregasQso_Destino", $"Destino IN ({destinos})");
            t.HasCheckConstraint("CK_EntregasQso_Estado", $"Estado IN ({estados})");
            t.HasCheckConstraint("CK_EntregasQso_Motivo", "Estado <> 'Rechazado' OR Motivo IS NOT NULL");
        });
    }
}

/// <summary>Mapeo EF de <see cref="CamposAdifQso"/>.</summary>
public sealed class CamposAdifQsoConfiguracion : IEntityTypeConfiguration<CamposAdifQso>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CamposAdifQso> builder)
    {
        builder.HasKey(c => c.QsoId);
        builder.Property(c => c.QsoId).ValueGeneratedNever();
        builder.Property(c => c.CamposJson).HasMaxLength(CamposAdifQso.LongitudMaximaJson).IsRequired();
        builder.HasOne<Qso>().WithMany().HasForeignKey(c => c.QsoId).OnDelete(DeleteBehavior.Cascade);
    }
}
