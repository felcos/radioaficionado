using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Infraestructura.Persistencia.Configuraciones;

/// <summary>
/// Configuracion de EF Core de <see cref="MemoriaRadio"/>. Sin <c>ToTable</c> (ADR-008: el nombre deriva del DbSet) y con los CHECK escritos
/// con identificadores de una sola palabra. Las fechas se guardan como texto ISO "O", igual que el resto del modelo.
/// </summary>
public sealed class MemoriaRadioConfiguracion : IEntityTypeConfiguration<MemoriaRadio>
{
    /// <summary>Configura clave, conversiones, indice de duplicados y restricciones CHECK.</summary>
    /// <param name="builder">Constructor de la entidad.</param>
    public void Configure(EntityTypeBuilder<MemoriaRadio> builder)
    {
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Grupo).HasMaxLength(MemoriaRadio.LongitudMaximaGrupo).IsRequired();
        builder.Property(m => m.Nombre).HasMaxLength(MemoriaRadio.LongitudMaximaNombre).IsRequired();
        builder.Property(m => m.FrecuenciaHz).IsRequired();
        builder.Property(m => m.Duplex).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(m => m.Modo).HasMaxLength(12).IsRequired();
        builder.Property(m => m.TipoTono).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(m => m.Notas).HasMaxLength(MemoriaRadio.LongitudMaximaNotas);
        builder.Property(m => m.FechaCreacion)
            .HasConversion(v => v.ToString("O"), v => DateTimeOffset.Parse(v));

        builder.HasIndex(m => new { m.Grupo, m.Nombre, m.FrecuenciaHz, m.Modo });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_MemoriasRadio_Frecuencia", "FrecuenciaHz > 0");
            t.HasCheckConstraint("CK_MemoriasRadio_Duplex", "Duplex IN ('Ninguno','Mas','Menos','Split')");
            t.HasCheckConstraint("CK_MemoriasRadio_TipoTono", "TipoTono IN ('Ninguno','Tono','TSQL','DTCS','Cruzado')");
        });
    }
}
