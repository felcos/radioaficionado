using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Web.Data;

/// <summary>
/// Mapeo EF de la estacion compartida en el contexto de identidad (tablas en snake_case con nombres explicitos, como <c>claves_api</c>).
/// No toca el contexto principal compartido con SQLite.
/// </summary>
public static class ConfiguracionEstacionCompartidaEf
{
    private static string Lista<T>(IEnumerable<T> valores) where T : struct, Enum
        => string.Join(", ", valores.Select(v => "'" + v + "'"));

    /// <summary>Aplica el mapeo al modelo.</summary>
    /// <param name="modelBuilder">Constructor del modelo.</param>
    public static void Aplicar(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        string roles = Lista(new[] { RolEstacion.Operador, RolEstacion.Invitado, RolEstacion.SoloEscucha, RolEstacion.Personalizado });
        string estados = Lista(Enum.GetValues<EstadoMiembro>());
        string niveles = Lista(Enum.GetValues<NivelLicencia>());
        string tipos = Lista(Enum.GetValues<TipoEventoEstacion>());

        modelBuilder.Entity<EstacionCompartida>(e =>
        {
            e.ToTable("estaciones_compartidas", t => t.HasCheckConstraint("ck_estaciones_compartidas_max_oyentes_audio", "max_oyentes_audio >= 0 AND max_oyentes_audio <= 20"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.PropietarioId).HasColumnName("propietario_id").IsRequired();
            e.Property(x => x.Habilitada).HasColumnName("habilitada").HasDefaultValue(false);
            e.Property(x => x.ModoEstricto).HasColumnName("modo_estricto").HasDefaultValue(true);
            e.Property(x => x.CorteActivo).HasColumnName("corte_activo").HasDefaultValue(false);
            e.Property(x => x.ZonaHoraria).HasColumnName("zona_horaria").HasColumnType("text").IsRequired();
            e.Property(x => x.MaxOyentesAudio).HasColumnName("max_oyentes_audio").HasDefaultValue(3);
            e.Property(x => x.TextoLegalVersion).HasColumnName("texto_legal_version").HasColumnType("text");
            e.Property(x => x.TextoLegalAceptadoEn).HasColumnName("texto_legal_aceptado_en").HasColumnType("timestamptz");
            e.Property(x => x.ReglasDeLaCasa).HasColumnName("reglas_de_la_casa").HasColumnType("text").IsRequired();
            e.Property(x => x.RetencionDias).HasColumnName("retencion_dias").HasDefaultValue(365);
            e.Property(x => x.UmbralSwr).HasColumnName("umbral_swr").HasDefaultValue(3.0);
            e.Property(x => x.TurnoMaximoSegundos).HasColumnName("turno_maximo_segundos").HasDefaultValue(600);
            e.Property(x => x.InactividadMaximaSegundos).HasColumnName("inactividad_maxima_segundos").HasDefaultValue(60);
            e.Property(x => x.PermiteSinLicenciaComprobada).HasColumnName("permite_sin_licencia_comprobada").HasDefaultValue(false);
            e.Property(x => x.CreadaEn).HasColumnName("creada_en").HasColumnType("timestamptz");
            e.HasIndex(x => x.PropietarioId).IsUnique().HasDatabaseName("ux_estaciones_compartidas_propietario_id");
            e.HasOne<UsuarioRadio>().WithMany().HasForeignKey(x => x.PropietarioId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlantillaRol>(e =>
        {
            e.ToTable("plantillas_rol");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.EstacionId).HasColumnName("estacion_id");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(60).IsRequired();
            e.Property(x => x.PermisosJson).HasColumnName("permisos").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.LimitesJson).HasColumnName("limites").HasColumnType("jsonb").IsRequired();
            e.HasOne<EstacionCompartida>().WithMany().HasForeignKey(x => x.EstacionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.EstacionId).HasDatabaseName("ix_plantillas_rol_estacion_id");
        });

        modelBuilder.Entity<MiembroEstacion>(e =>
        {
            e.ToTable("miembros_estacion", t =>
            {
                t.HasCheckConstraint("ck_miembros_estacion_rol", $"rol IN ({roles})");
                t.HasCheckConstraint("ck_miembros_estacion_estado", $"estado IN ({estados})");
                t.HasCheckConstraint("ck_miembros_estacion_nivel_licencia", $"nivel_licencia_declarado IS NULL OR nivel_licencia_declarado IN ({niveles})");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.EstacionId).HasColumnName("estacion_id");
            e.Property(x => x.UsuarioId).HasColumnName("usuario_id").IsRequired();
            e.Property(x => x.Indicativo).HasColumnName("indicativo").HasColumnType("text").IsRequired();
            e.Property(x => x.Rol).HasColumnName("rol").HasColumnType("text").HasConversion<string>();
            e.Property(x => x.PlantillaId).HasColumnName("plantilla_id");
            e.Property(x => x.InvitacionId).HasColumnName("invitacion_id");
            e.Property(x => x.Estado).HasColumnName("estado").HasColumnType("text").HasConversion<string>();
            e.Property(x => x.LimitesJson).HasColumnName("limites").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.NivelLicenciaDeclarado).HasColumnName("nivel_licencia_declarado").HasColumnType("text").HasConversion<string>();
            e.Property(x => x.PaisDeclarado).HasColumnName("pais_declarado").HasColumnType("text");
            e.Property(x => x.LicenciaCaducaEn).HasColumnName("licencia_caduca_en").HasColumnType("date");
            e.Property(x => x.LicenciaComprobadaEn).HasColumnName("licencia_comprobada_en").HasColumnType("timestamptz");
            e.Property(x => x.TextoLegalVersion).HasColumnName("texto_legal_version").HasColumnType("text");
            e.Property(x => x.ReglasAceptadasEn).HasColumnName("reglas_aceptadas_en").HasColumnType("timestamptz");
            e.Property(x => x.AltaEn).HasColumnName("alta_en").HasColumnType("timestamptz");
            e.Property(x => x.CaducaEn).HasColumnName("caduca_en").HasColumnType("timestamptz");
            e.Property(x => x.RevocadoEn).HasColumnName("revocado_en").HasColumnType("timestamptz");
            e.HasOne<EstacionCompartida>().WithMany().HasForeignKey(x => x.EstacionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UsuarioRadio>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<PlantillaRol>().WithMany().HasForeignKey(x => x.PlantillaId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.EstacionId, x.UsuarioId }).IsUnique().HasDatabaseName("ux_miembros_estacion_estacion_usuario");
            e.HasIndex(x => x.UsuarioId).HasDatabaseName("ix_miembros_estacion_usuario_id");
        });

        modelBuilder.Entity<InvitacionEstacion>(e =>
        {
            e.ToTable("invitaciones_estacion", t =>
            {
                t.HasCheckConstraint("ck_invitaciones_estacion_usos", "usos_realizados <= usos_maximos AND usos_maximos >= 1 AND usos_realizados >= 0");
                t.HasCheckConstraint("ck_invitaciones_estacion_rol", $"rol IN ({roles})");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.EstacionId).HasColumnName("estacion_id");
            e.Property(x => x.HashCodigo).HasColumnName("hash_codigo").HasColumnType("text").IsRequired();
            e.Property(x => x.Salt).HasColumnName("salt").HasColumnType("text").IsRequired();
            e.Property(x => x.Prefijo).HasColumnName("prefijo").HasMaxLength(8).IsRequired();
            e.Property(x => x.Rol).HasColumnName("rol").HasColumnType("text").HasConversion<string>();
            e.Property(x => x.PlantillaId).HasColumnName("plantilla_id");
            e.Property(x => x.LimitesJson).HasColumnName("limites").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.LimitesSdrJson).HasColumnName("limites_sdr").HasColumnType("jsonb");
            e.Property(x => x.MensajeBienvenida).HasColumnName("mensaje_bienvenida").HasColumnType("text").IsRequired();
            e.Property(x => x.UsosMaximos).HasColumnName("usos_maximos");
            e.Property(x => x.UsosRealizados).HasColumnName("usos_realizados");
            e.Property(x => x.CaducaEn).HasColumnName("caduca_en").HasColumnType("timestamptz");
            e.Property(x => x.Revocada).HasColumnName("revocada").HasDefaultValue(false);
            e.Property(x => x.CreadaEn).HasColumnName("creada_en").HasColumnType("timestamptz");
            e.Property(x => x.Emergencia).HasColumnName("emergencia").HasDefaultValue(false);
            e.Property(x => x.Etiqueta).HasColumnName("etiqueta").HasMaxLength(60).IsRequired();
            e.HasOne<EstacionCompartida>().WithMany().HasForeignKey(x => x.EstacionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Prefijo).HasDatabaseName("ix_invitaciones_estacion_prefijo");
            e.HasIndex(x => x.EstacionId).HasDatabaseName("ix_invitaciones_estacion_estacion_id");
        });

        modelBuilder.Entity<ReservaEstacion>(e =>
        {
            e.ToTable("reservas_estacion", t => t.HasCheckConstraint("ck_reservas_estacion_fin", "fin > inicio"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.EstacionId).HasColumnName("estacion_id");
            e.Property(x => x.UsuarioId).HasColumnName("usuario_id").IsRequired();
            e.Property(x => x.Inicio).HasColumnName("inicio").HasColumnType("timestamptz");
            e.Property(x => x.Fin).HasColumnName("fin").HasColumnType("timestamptz");
            e.HasOne<EstacionCompartida>().WithMany().HasForeignKey(x => x.EstacionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UsuarioRadio>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.EstacionId, x.Inicio }).HasDatabaseName("ix_reservas_estacion_estacion_inicio");
        });

        modelBuilder.Entity<EntradaRegistroEstacion>(e =>
        {
            e.ToTable("registro_actividad_estacion", t => t.HasCheckConstraint("ck_registro_actividad_estacion_tipo", $"tipo IN ({tipos})"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Secuencia).HasColumnName("secuencia").ValueGeneratedNever();
            e.Property(x => x.EstacionId).HasColumnName("estacion_id");
            e.Property(x => x.UsuarioId).HasColumnName("usuario_id").HasColumnType("text");
            e.Property(x => x.ActorHuella).HasColumnName("actor_huella").HasColumnType("text").IsRequired();
            e.Property(x => x.Tipo).HasColumnName("tipo").HasColumnType("text").HasConversion<string>();
            e.Property(x => x.Fecha).HasColumnName("fecha").HasColumnType("timestamptz");
            e.Property(x => x.Banda).HasColumnName("banda").HasColumnType("text");
            e.Property(x => x.Modo).HasColumnName("modo").HasColumnType("text");
            e.Property(x => x.FrecuenciaHz).HasColumnName("frecuencia_hz").HasColumnType("bigint");
            e.Property(x => x.PotenciaW).HasColumnName("potencia_w").HasColumnType("numeric");
            e.Property(x => x.DuracionS).HasColumnName("duracion_s");
            e.Property(x => x.Detalle).HasColumnName("detalle").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.HashPrevio).HasColumnName("hash_previo").HasColumnType("text").IsRequired();
            e.Property(x => x.Hash).HasColumnName("hash").HasColumnType("text").IsRequired();
            e.HasOne<EstacionCompartida>().WithMany().HasForeignKey(x => x.EstacionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.EstacionId, x.Secuencia }).IsUnique().HasDatabaseName("ux_registro_actividad_estacion_estacion_secuencia");
            e.HasIndex(x => new { x.EstacionId, x.Fecha }).HasDatabaseName("ix_registro_actividad_estacion_estacion_fecha");
            e.HasIndex(x => new { x.UsuarioId, x.Fecha }).HasDatabaseName("ix_registro_actividad_estacion_usuario_fecha");
        });
    }
}
