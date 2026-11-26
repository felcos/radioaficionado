using Microsoft.EntityFrameworkCore;

namespace RadioAficionado.Infraestructura.Emergencias.Persistencia;

/// <summary>Fila de <c>FormulariosEmergencia</c>.</summary>
public sealed class FilaFormularioEmergencia
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Codigo (indice unico).</summary>
    public string Codigo { get; set; } = string.Empty;

    /// <summary>Definicion validada en JSON.</summary>
    public string Definicion { get; set; } = string.Empty;

    /// <summary>Si viene de fabrica.</summary>
    public bool DeFabrica { get; set; }

    /// <summary>Origen y licencia.</summary>
    public string Fuente { get; set; } = string.Empty;
}

/// <summary>Fila de <c>SesionesRed</c>.</summary>
public sealed class FilaSesionRed
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Frecuencia o canal.</summary>
    public string Canal { get; set; } = string.Empty;

    /// <summary>Modo.</summary>
    public string Modo { get; set; } = string.Empty;

    /// <summary>Estacion de control.</summary>
    public string EstacionControl { get; set; } = string.Empty;

    /// <summary>Incidente.</summary>
    public string Incidente { get; set; } = string.Empty;

    /// <summary>Inicio ISO "O".</summary>
    public string Inicio { get; set; } = string.Empty;

    /// <summary>Fin ISO "O" (nulo si abierta).</summary>
    public string? Fin { get; set; }

    /// <summary>Marca de ejercicio.</summary>
    public bool Ejercicio { get; set; }
}

/// <summary>Fila de <c>CheckInsRed</c>. Los datos personales (nombre, lugar, notas) van en <see cref="Datos"/>, cifrados por defecto.</summary>
public sealed class FilaCheckInRed
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Sesion.</summary>
    public Guid SesionId { get; set; }

    /// <summary>Indicativo (en claro: es publico y lo necesita el indice unico).</summary>
    public string Indicativo { get; set; } = string.Empty;

    /// <summary>Nombre, lugar y notas en JSON (cifrado o en claro segun <see cref="Cifrado"/>).</summary>
    public byte[] Datos { get; set; } = [];

    /// <summary>Si <see cref="Datos"/> esta cifrado.</summary>
    public bool Cifrado { get; set; }

    /// <summary>Estado (texto del enumerado).</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Si trae trafico.</summary>
    public bool TraeTrafico { get; set; }

    /// <summary>Hora del ultimo registro ISO "O".</summary>
    public string Hora { get; set; } = string.Empty;

    /// <summary>Horas de todos los registros ISO "O" separadas por punto y coma.</summary>
    public string HistorialHoras { get; set; } = string.Empty;
}

/// <summary>Fila de <c>EntradasTrafico</c>.</summary>
public sealed class FilaEntradaTrafico
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Sesion.</summary>
    public Guid SesionId { get; set; }

    /// <summary>Hora ISO "O".</summary>
    public string Hora { get; set; } = string.Empty;

    /// <summary>Descripcion (cifrada o en claro segun <see cref="Cifrado"/>).</summary>
    public byte[] Descripcion { get; set; } = [];

    /// <summary>Si la descripcion esta cifrada.</summary>
    public bool Cifrado { get; set; }

    /// <summary>Mensaje relacionado.</summary>
    public Guid? MensajeId { get; set; }
}

/// <summary>Fila de <c>MensajesEmergencia</c>. El contenido es un blob (cifrado por defecto).</summary>
public sealed class FilaMensajeEmergencia
{
    /// <summary>Identificador unico (deduplicacion).</summary>
    public Guid Id { get; set; }

    /// <summary>Incidente.</summary>
    public string Incidente { get; set; } = string.Empty;

    /// <summary>Numero legible (unico por incidente y sentido).</summary>
    public string Numero { get; set; } = string.Empty;

    /// <summary>Sesion.</summary>
    public Guid? SesionId { get; set; }

    /// <summary>Formulario.</summary>
    public string FormularioCodigo { get; set; } = string.Empty;

    /// <summary>Campos en JSON (cifrado o en claro).</summary>
    public byte[] Contenido { get; set; } = [];

    /// <summary>Si el contenido esta cifrado.</summary>
    public bool Cifrado { get; set; }

    /// <summary>Estado (texto del enumerado).</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Sentido (texto del enumerado).</summary>
    public string Direccion { get; set; } = string.Empty;

    /// <summary>Marca de ejercicio.</summary>
    public bool Ejercicio { get; set; }

    /// <summary>Confirmado por el operador.</summary>
    public bool ConfirmadoPorOperador { get; set; }

    /// <summary>Canal.</summary>
    public string? Canal { get; set; }

    /// <summary>Leido.</summary>
    public bool Leido { get; set; }

    /// <summary>Alta ISO "O".</summary>
    public string Creado { get; set; } = string.Empty;

    /// <summary>Ultima modificacion ISO "O".</summary>
    public string Actualizado { get; set; } = string.Empty;
}

/// <summary>Fila de <c>EntregasMensaje</c>.</summary>
public sealed class FilaEntregaMensaje
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Mensaje.</summary>
    public Guid MensajeId { get; set; }

    /// <summary>Canal.</summary>
    public string Canal { get; set; } = string.Empty;

    /// <summary>Estado.</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Intentos.</summary>
    public int Intentos { get; set; }

    /// <summary>Fecha ISO "O".</summary>
    public string FechaIntento { get; set; } = string.Empty;

    /// <summary>Motivo (nunca contenido).</summary>
    public string? Motivo { get; set; }

    /// <summary>Referencia del canal.</summary>
    public string? Referencia { get; set; }

    /// <summary>Orden de insercion (estrictamente creciente) para reconstruir la historia aunque haya fechas iguales.</summary>
    public long Orden { get; set; }
}

/// <summary>Fila de <c>DispositivosAutorizados</c>: nunca el PIN, solo su huella con sal.</summary>
public sealed class FilaDispositivoAutorizado
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Huella PBKDF2.</summary>
    public byte[] HuellaPin { get; set; } = [];

    /// <summary>Sal.</summary>
    public byte[] Sal { get; set; } = [];

    /// <summary>Iteraciones.</summary>
    public int Iteraciones { get; set; }

    /// <summary>Caducidad ISO "O".</summary>
    public string Caduca { get; set; } = string.Empty;

    /// <summary>Revocado.</summary>
    public bool Revocado { get; set; }

    /// <summary>Alta ISO "O".</summary>
    public string Creado { get; set; } = string.Empty;
}

/// <summary>
/// Contexto de emergencias. Es SOLO SQLite y esta separado del contexto compartido y del del buzon de Winlink a proposito: los datos de emergencia no pueden
/// llegar a PostgreSQL ni a la web publica (ADR-007). No se registra en la Web.
/// </summary>
public sealed class ContextoEmergencias : DbContext
{
    /// <summary>Crea el contexto.</summary>
    /// <param name="opciones">Opciones.</param>
    public ContextoEmergencias(DbContextOptions<ContextoEmergencias> opciones)
        : base(opciones)
    {
    }

    /// <summary>Formularios.</summary>
    public DbSet<FilaFormularioEmergencia> FormulariosEmergencia => Set<FilaFormularioEmergencia>();

    /// <summary>Sesiones de red.</summary>
    public DbSet<FilaSesionRed> SesionesRed => Set<FilaSesionRed>();

    /// <summary>Check-ins.</summary>
    public DbSet<FilaCheckInRed> CheckInsRed => Set<FilaCheckInRed>();

    /// <summary>Anotaciones de trafico.</summary>
    public DbSet<FilaEntradaTrafico> EntradasTrafico => Set<FilaEntradaTrafico>();

    /// <summary>Mensajes.</summary>
    public DbSet<FilaMensajeEmergencia> MensajesEmergencia => Set<FilaMensajeEmergencia>();

    /// <summary>Entregas.</summary>
    public DbSet<FilaEntregaMensaje> EntregasMensaje => Set<FilaEntregaMensaje>();

    /// <summary>Dispositivos autorizados.</summary>
    public DbSet<FilaDispositivoAutorizado> DispositivosAutorizados => Set<FilaDispositivoAutorizado>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder constructor)
    {
        constructor.Entity<FilaFormularioEmergencia>(f =>
        {
            f.ToTable("FormulariosEmergencia");
            f.HasKey(x => x.Id);
            f.Property(x => x.Codigo).HasMaxLength(32).IsRequired();
            f.Property(x => x.Definicion).IsRequired();
            f.Property(x => x.Fuente).IsRequired();
            f.HasIndex(x => x.Codigo).IsUnique();
        });

        constructor.Entity<FilaSesionRed>(s =>
        {
            s.ToTable("SesionesRed");
            s.HasKey(x => x.Id);
            s.Property(x => x.Nombre).IsRequired();
            s.Property(x => x.Incidente).IsRequired();
            s.Property(x => x.Inicio).HasMaxLength(40).IsRequired();
            s.Property(x => x.Fin).HasMaxLength(40);
            s.HasIndex(x => x.Inicio);
            s.HasIndex(x => x.Incidente);
        });

        constructor.Entity<FilaCheckInRed>(c =>
        {
            c.ToTable("CheckInsRed", t => t.HasCheckConstraint("CK_CheckInsRed_Estado", "\"Estado\" IN ('Ok','EnEspera','Prioridad','Otro')"));
            c.HasKey(x => x.Id);
            c.Property(x => x.Indicativo).HasMaxLength(20).IsRequired();
            c.Property(x => x.Estado).HasMaxLength(20).IsRequired();
            c.Property(x => x.Hora).HasMaxLength(40).IsRequired();
            c.HasOne<FilaSesionRed>().WithMany().HasForeignKey(x => x.SesionId).OnDelete(DeleteBehavior.Cascade);
            c.HasIndex(x => new { x.SesionId, x.Indicativo }).IsUnique();
        });

        constructor.Entity<FilaEntradaTrafico>(e =>
        {
            e.ToTable("EntradasTrafico");
            e.HasKey(x => x.Id);
            e.Property(x => x.Hora).HasMaxLength(40).IsRequired();
            e.HasOne<FilaSesionRed>().WithMany().HasForeignKey(x => x.SesionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.SesionId, x.Hora });
        });

        constructor.Entity<FilaMensajeEmergencia>(m =>
        {
            m.ToTable("MensajesEmergencia", t =>
            {
                t.HasCheckConstraint("CK_MensajesEmergencia_Estado", "\"Estado\" IN ('Borrador','Pendiente','Enviando','Entregado','Fallido','Cancelado','Recibido')");
                t.HasCheckConstraint("CK_MensajesEmergencia_Direccion", "\"Direccion\" IN ('Saliente','Entrante')");
            });
            m.HasKey(x => x.Id);
            m.Property(x => x.Incidente).HasMaxLength(120).IsRequired();
            m.Property(x => x.Numero).HasMaxLength(40).IsRequired();
            m.Property(x => x.FormularioCodigo).HasMaxLength(32).IsRequired();
            m.Property(x => x.Estado).HasMaxLength(20).IsRequired();
            m.Property(x => x.Direccion).HasMaxLength(20).IsRequired();
            m.Property(x => x.Creado).HasMaxLength(40).IsRequired();
            m.Property(x => x.Actualizado).HasMaxLength(40).IsRequired();
            m.HasOne<FilaSesionRed>().WithMany().HasForeignKey(x => x.SesionId).OnDelete(DeleteBehavior.SetNull);
            m.HasIndex(x => new { x.Incidente, x.Direccion, x.Numero }).IsUnique();
            m.HasIndex(x => x.Estado);
            m.HasIndex(x => x.Actualizado);
        });

        constructor.Entity<FilaEntregaMensaje>(e =>
        {
            e.ToTable("EntregasMensaje");
            e.HasKey(x => x.Id);
            e.Property(x => x.Canal).IsRequired();
            e.Property(x => x.Estado).HasMaxLength(30).IsRequired();
            e.Property(x => x.FechaIntento).HasMaxLength(40).IsRequired();
            e.HasOne<FilaMensajeEmergencia>().WithMany().HasForeignKey(x => x.MensajeId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.MensajeId, x.Orden });
        });

        constructor.Entity<FilaDispositivoAutorizado>(d =>
        {
            d.ToTable("DispositivosAutorizados");
            d.HasKey(x => x.Id);
            d.Property(x => x.Nombre).IsRequired();
            d.Property(x => x.Caduca).HasMaxLength(40).IsRequired();
            d.Property(x => x.Creado).HasMaxLength(40).IsRequired();
        });
    }
}
