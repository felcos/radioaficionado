using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Estaciones;

namespace RadioAficionado.Web.Data;

/// <summary>
/// Contexto de base de datos para ASP.NET Identity.
/// Separado del contexto principal para no romper la app de escritorio que comparte el DbContext base.
/// Usa la misma base de datos PostgreSQL pero gestiona solo las tablas de identidad.
/// </summary>
public class ContextoIdentidadRadioAficionado : IdentityDbContext<UsuarioRadio>
{
    /// <summary>
    /// Crea una nueva instancia del contexto de identidad.
    /// </summary>
    /// <param name="opciones">Opciones de configuración del contexto.</param>
    public ContextoIdentidadRadioAficionado(DbContextOptions<ContextoIdentidadRadioAficionado> opciones)
        : base(opciones)
    {
    }

    /// <summary>
    /// Hilos del foro de la comunidad.
    /// </summary>
    public DbSet<HiloForo> HilosForo { get; set; } = null!;

    /// <summary>
    /// Respuestas a los hilos del foro.
    /// </summary>
    public DbSet<RespuestaForo> RespuestasForo { get; set; } = null!;

    /// <summary>
    /// Claves de API para autenticacion del servicio local.
    /// </summary>
    public DbSet<ClaveApi> ClavesApi { get; set; } = null!;

    /// <summary>
    /// Telefonos autorizados a operar la radio del usuario (PRP movil-control-remoto).
    /// </summary>
    public DbSet<DispositivoMovil> DispositivosMovil { get; set; } = null!;

    /// <summary>Buzon de emergencias del movil (ADR-043): mensajes en transito hacia la estacion de casa. Tabla PREPARADA, NO APLICADA.</summary>
    public DbSet<MensajeEmergenciaMovil> MensajesEmergenciaMovil { get; set; } = null!;

    /// <summary>Estaciones compartidas (PRP estacion-compartida-roles): una por propietario.</summary>
    public DbSet<EstacionCompartida> EstacionesCompartidas { get; set; } = null!;

    /// <summary>Miembros de las estaciones compartidas.</summary>
    public DbSet<MiembroEstacion> MiembrosEstacion { get; set; } = null!;

    /// <summary>Plantillas de rol propias de cada estacion.</summary>
    public DbSet<PlantillaRol> PlantillasRol { get; set; } = null!;

    /// <summary>Tabla UNICA de invitaciones (la usan tambien las invitaciones de solo escucha del SDR).</summary>
    public DbSet<InvitacionEstacion> InvitacionesEstacion { get; set; } = null!;

    /// <summary>Reservas de franjas de operacion.</summary>
    public DbSet<ReservaEstacion> ReservasEstacion { get; set; } = null!;

    /// <summary>Registro de actividad encadenado por hash.</summary>
    public DbSet<EntradaRegistroEstacion> RegistroActividadEstacion { get; set; } = null!;

    /// <summary>
    /// Configura el modelo de identidad con convenciones específicas del proyecto.
    /// </summary>
    /// <param name="modelBuilder">Constructor del modelo.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Renombrar tablas de Identity a español con snake_case (convención PostgreSQL)
        modelBuilder.Entity<UsuarioRadio>(entidad =>
        {
            entidad.ToTable("usuarios");
            entidad.Property(u => u.Indicativo)
                .HasColumnName("indicativo")
                .HasMaxLength(20)
                .IsRequired();
            entidad.HasIndex(u => u.Indicativo)
                .IsUnique();
            entidad.Property(u => u.Localizador)
                .HasColumnName("localizador")
                .HasMaxLength(8);
            entidad.Property(u => u.Nombre)
                .HasColumnName("nombre")
                .HasMaxLength(200)
                .IsRequired();
            entidad.Property(u => u.FechaRegistro)
                .HasColumnName("fecha_registro")
                .HasDefaultValueSql("NOW()");
            entidad.Property(u => u.Biografia)
                .HasColumnName("biografia")
                .HasColumnType("text");
            entidad.Property(u => u.RegionItu)
                .HasColumnName("region_itu");
            entidad.HasCheckConstraint("ck_usuarios_region_itu", "region_itu IS NULL OR (region_itu >= 1 AND region_itu <= 3)");
        });

        // Configuración de HiloForo
        modelBuilder.Entity<HiloForo>(entidad =>
        {
            entidad.ToTable("hilos_foro");
            entidad.HasKey(h => h.Id);
            entidad.Property(h => h.Id)
                .HasColumnName("id")
                .HasDefaultValueSql("gen_random_uuid()");
            entidad.Property(h => h.Titulo)
                .HasColumnName("titulo")
                .HasMaxLength(200)
                .IsRequired();
            entidad.Property(h => h.Contenido)
                .HasColumnName("contenido")
                .HasColumnType("text")
                .IsRequired();
            entidad.Property(h => h.AutorId)
                .HasColumnName("autor_id")
                .IsRequired();
            entidad.Property(h => h.FechaCreacion)
                .HasColumnName("fecha_creacion")
                .HasColumnType("timestamptz")
                .HasDefaultValueSql("NOW()");
            entidad.Property(h => h.FechaUltimaRespuesta)
                .HasColumnName("fecha_ultima_respuesta")
                .HasColumnType("timestamptz")
                .HasDefaultValueSql("NOW()");
            entidad.Property(h => h.Categoria)
                .HasColumnName("categoria")
                .IsRequired();
            entidad.Property(h => h.Fijado)
                .HasColumnName("fijado")
                .HasDefaultValue(false);
            entidad.Property(h => h.Cerrado)
                .HasColumnName("cerrado")
                .HasDefaultValue(false);

            entidad.HasOne(h => h.Autor)
                .WithMany()
                .HasForeignKey(h => h.AutorId)
                .OnDelete(DeleteBehavior.Restrict);

            entidad.HasMany(h => h.Respuestas)
                .WithOne(r => r.Hilo)
                .HasForeignKey(r => r.HiloId)
                .OnDelete(DeleteBehavior.Cascade);

            entidad.HasIndex(h => h.Categoria);
            entidad.HasIndex(h => new { h.Fijado, h.FechaUltimaRespuesta });
        });

        // Configuración de RespuestaForo
        modelBuilder.Entity<RespuestaForo>(entidad =>
        {
            entidad.ToTable("respuestas_foro");
            entidad.HasKey(r => r.Id);
            entidad.Property(r => r.Id)
                .HasColumnName("id")
                .HasDefaultValueSql("gen_random_uuid()");
            entidad.Property(r => r.HiloId)
                .HasColumnName("hilo_id")
                .IsRequired();
            entidad.Property(r => r.Contenido)
                .HasColumnName("contenido")
                .HasColumnType("text")
                .IsRequired();
            entidad.Property(r => r.AutorId)
                .HasColumnName("autor_id")
                .IsRequired();
            entidad.Property(r => r.FechaCreacion)
                .HasColumnName("fecha_creacion")
                .HasColumnType("timestamptz")
                .HasDefaultValueSql("NOW()");
            entidad.Property(r => r.FechaEdicion)
                .HasColumnName("fecha_edicion")
                .HasColumnType("timestamptz");

            entidad.HasOne(r => r.Autor)
                .WithMany()
                .HasForeignKey(r => r.AutorId)
                .OnDelete(DeleteBehavior.Restrict);

            entidad.HasIndex(r => r.HiloId);
        });

        // Configuracion de ClaveApi
        modelBuilder.Entity<ClaveApi>(entidad =>
        {
            entidad.ToTable("claves_api", t =>
            {
                t.HasCheckConstraint("ck_claves_api_activa", "activa IN (TRUE, FALSE)");
            });
            entidad.HasKey(c => c.Id);
            entidad.Property(c => c.Id)
                .HasColumnName("id")
                .HasDefaultValueSql("gen_random_uuid()");
            entidad.Property(c => c.UsuarioId)
                .HasColumnName("usuario_id")
                .IsRequired();
            entidad.Property(c => c.Nombre)
                .HasColumnName("nombre")
                .HasMaxLength(200)
                .IsRequired();
            entidad.Property(c => c.HashClave)
                .HasColumnName("hash_clave")
                .HasColumnType("text")
                .IsRequired();
            entidad.Property(c => c.Salt)
                .HasColumnName("salt")
                .HasColumnType("text")
                .IsRequired();
            entidad.Property(c => c.Prefijo)
                .HasColumnName("prefijo")
                .HasMaxLength(8)
                .IsRequired();
            entidad.Property(c => c.Activa)
                .HasColumnName("activa")
                .HasDefaultValue(true);
            entidad.Property(c => c.FechaCreacion)
                .HasColumnName("fecha_creacion")
                .HasColumnType("timestamptz")
                .HasDefaultValueSql("NOW()");
            entidad.Property(c => c.FechaUltimoUso)
                .HasColumnName("fecha_ultimo_uso")
                .HasColumnType("timestamptz");
            entidad.Property(c => c.FechaExpiracion)
                .HasColumnName("fecha_expiracion")
                .HasColumnType("timestamptz");

            entidad.HasOne(c => c.Usuario)
                .WithMany()
                .HasForeignKey(c => c.UsuarioId)
                .OnDelete(DeleteBehavior.Cascade);

            entidad.HasIndex(c => c.UsuarioId)
                .HasDatabaseName("ix_claves_api_usuario_id");
            entidad.HasIndex(c => c.Prefijo)
                .HasDatabaseName("ix_claves_api_prefijo");
        });

        // Configuracion de DispositivoMovil (PRP movil-control-remoto)
        modelBuilder.Entity<DispositivoMovil>(entidad =>
        {
            entidad.ToTable("dispositivos_movil", t =>
            {
                t.HasCheckConstraint("ck_dispositivos_movil_plataforma", "plataforma IN ('android', 'ios')");
                t.HasCheckConstraint("ck_dispositivos_movil_nombre", "char_length(nombre) BETWEEN 1 AND 60");
            });
            entidad.HasKey(d => d.Id);
            entidad.Property(d => d.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
            entidad.Property(d => d.UsuarioId).HasColumnName("usuario_id").IsRequired();
            entidad.Property(d => d.Nombre).HasColumnName("nombre").HasColumnType("text").IsRequired();
            entidad.Property(d => d.Plataforma).HasColumnName("plataforma").HasColumnType("text").IsRequired();
            entidad.Property(d => d.HashRenovacion).HasColumnName("hash_renovacion").HasColumnType("text").IsRequired();
            entidad.Property(d => d.HashRenovacionAnterior).HasColumnName("hash_renovacion_anterior").HasColumnType("text");
            entidad.Property(d => d.RotadoEn).HasColumnName("rotado_en").HasColumnType("timestamptz");
            entidad.Property(d => d.CreadoEn).HasColumnName("creado_en").HasColumnType("timestamptz").HasDefaultValueSql("NOW()");
            entidad.Property(d => d.UltimoUso).HasColumnName("ultimo_uso").HasColumnType("timestamptz");
            entidad.Property(d => d.CaducaEn).HasColumnName("caduca_en").HasColumnType("timestamptz").IsRequired();
            entidad.Property(d => d.RevocadoEn).HasColumnName("revocado_en").HasColumnType("timestamptz");
            entidad.Property(d => d.VersionApp).HasColumnName("version_app").HasColumnType("text");
            entidad.Property(d => d.TokenPushCifrado).HasColumnName("token_push_cifrado").HasColumnType("text");
            entidad.Property(d => d.PrimerUsoAvisado).HasColumnName("primer_uso_avisado").HasDefaultValue(false);
            entidad.Property(d => d.SelloSeguridad).HasColumnName("sello_seguridad").HasColumnType("text");

            entidad.HasOne(d => d.Usuario)
                .WithMany()
                .HasForeignKey(d => d.UsuarioId)
                .OnDelete(DeleteBehavior.Cascade);

            entidad.HasIndex(d => d.UsuarioId).HasDatabaseName("ix_dispositivos_movil_usuario_id");
            entidad.HasIndex(d => d.HashRenovacion).IsUnique().HasDatabaseName("ux_dispositivos_movil_hash_renovacion");
            entidad.HasIndex(d => d.HashRenovacionAnterior).IsUnique()
                .HasFilter("hash_renovacion_anterior IS NOT NULL").HasDatabaseName("ux_dispositivos_movil_hash_renovacion_anterior");
        });

        // Buzon de emergencias del movil (ADR-043)
        modelBuilder.Entity<MensajeEmergenciaMovil>(entidad =>
        {
            entidad.ToTable("mensajes_emergencia_movil", t =>
            {
                t.HasCheckConstraint("ck_mensajes_emergencia_movil_estado", "estado IN (0, 1, 2)");
                t.HasCheckConstraint("ck_mensajes_emergencia_movil_formulario", "char_length(formulario) BETWEEN 1 AND 32");
                t.HasCheckConstraint("ck_mensajes_emergencia_movil_cuerpo", "octet_length(campos_json) <= 16384");
            });
            entidad.HasKey(m => new { m.UsuarioId, m.Id }).HasName("pk_mensajes_emergencia_movil");
            entidad.Property(m => m.Id).HasColumnName("id");
            entidad.Property(m => m.UsuarioId).HasColumnName("usuario_id").IsRequired();
            entidad.Property(m => m.Formulario).HasColumnName("formulario").HasColumnType("text").IsRequired();
            entidad.Property(m => m.CamposJson).HasColumnName("campos_json").HasColumnType("text").IsRequired();
            entidad.Property(m => m.Estado).HasColumnName("estado").HasConversion<int>();
            entidad.Property(m => m.CreadoEnCliente).HasColumnName("creado_en_cliente").HasColumnType("timestamptz");
            entidad.Property(m => m.RecibidoEn).HasColumnName("recibido_en").HasColumnType("timestamptz").HasDefaultValueSql("NOW()");
            entidad.Property(m => m.ActualizadoEn).HasColumnName("actualizado_en").HasColumnType("timestamptz").HasDefaultValueSql("NOW()");
            entidad.Property(m => m.EntregadoEn).HasColumnName("entregado_en").HasColumnType("timestamptz");
            entidad.Property(m => m.MotivoDescarte).HasColumnName("motivo_descarte").HasColumnType("text");
            entidad.Property(m => m.Intentos).HasColumnName("intentos").HasDefaultValue(0);

            entidad.HasOne(m => m.Usuario)
                .WithMany()
                .HasForeignKey(m => m.UsuarioId)
                .OnDelete(DeleteBehavior.Cascade);

            entidad.HasIndex(m => new { m.UsuarioId, m.Estado, m.RecibidoEn }).HasDatabaseName("ix_mensajes_emergencia_movil_usuario_estado");
        });

        // Estacion compartida con roles, cuotas y turnos (PRP estacion-compartida-roles)
        ConfiguracionEstacionCompartidaEf.Aplicar(modelBuilder);
    }
}
