using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RadioAficionado.Infraestructura.Correo.Persistencia;

/// <summary>Fila de la tabla <c>MensajesCorreo</c>. El cuerpo es un blob (cifrado por defecto).</summary>
public sealed class FilaMensajeCorreo
{
    /// <summary>Identificador local.</summary>
    public Guid Id { get; set; }

    /// <summary>Identificador de Winlink (indice unico, nulo permitido).</summary>
    public string? Mid { get; set; }

    /// <summary>Carpeta (texto del enumerado).</summary>
    public string Carpeta { get; set; } = string.Empty;

    /// <summary>Estado (texto del enumerado).</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Remitente.</summary>
    public string Origen { get; set; } = string.Empty;

    /// <summary>Destinatarios separados por punto y coma.</summary>
    public string Destinos { get; set; } = string.Empty;

    /// <summary>En copia, separados por punto y coma.</summary>
    public string? Copia { get; set; }

    /// <summary>Asunto en claro.</summary>
    public string Asunto { get; set; } = string.Empty;

    /// <summary>Cuerpo (cifrado o en claro, segun <see cref="Cifrado"/>).</summary>
    public byte[] Cuerpo { get; set; } = [];

    /// <summary>Si cuerpo y adjuntos estan cifrados.</summary>
    public bool Cifrado { get; set; }

    /// <summary>Leido.</summary>
    public bool Leido { get; set; }

    /// <summary>Bytes totales (cuerpo y adjuntos en claro).</summary>
    public int Tamano { get; set; }

    /// <summary>Numero de adjuntos (para listar sin consultar la otra tabla).</summary>
    public int NumAdjuntos { get; set; }

    /// <summary>Fecha ISO "O".</summary>
    public string Fecha { get; set; } = string.Empty;

    /// <summary>Sesion que lo entrego o recibio.</summary>
    public Guid? SesionId { get; set; }

    /// <summary>Motivo del error.</summary>
    public string? Motivo { get; set; }

    /// <summary>Modulo que lo encolo.</summary>
    public string? OrigenModulo { get; set; }

    /// <summary>Adjuntos.</summary>
    public List<FilaAdjuntoCorreo> Adjuntos { get; set; } = [];
}

/// <summary>Fila de la tabla <c>AdjuntosCorreo</c>.</summary>
public sealed class FilaAdjuntoCorreo
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Mensaje al que pertenece.</summary>
    public Guid MensajeId { get; set; }

    /// <summary>Nombre del fichero.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Tamano en claro.</summary>
    public int Tamano { get; set; }

    /// <summary>Contenido (cifrado o en claro, segun el mensaje).</summary>
    public byte[] Contenido { get; set; } = [];

    /// <summary>SHA-256 del contenido en claro.</summary>
    public string Huella { get; set; } = string.Empty;
}

/// <summary>Fila de la tabla <c>SesionesCorreo</c>.</summary>
public sealed class FilaSesionCorreo
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Inicio ISO "O".</summary>
    public string Inicio { get; set; } = string.Empty;

    /// <summary>Fin ISO "O".</summary>
    public string? Fin { get; set; }

    /// <summary>Transporte.</summary>
    public string Transporte { get; set; } = string.Empty;

    /// <summary>Destino.</summary>
    public string Destino { get; set; } = string.Empty;

    /// <summary>Resultado.</summary>
    public string Resultado { get; set; } = string.Empty;

    /// <summary>Mensajes enviados.</summary>
    public int Enviados { get; set; }

    /// <summary>Mensajes recibidos.</summary>
    public int Recibidos { get; set; }

    /// <summary>Bytes enviados.</summary>
    public long BytesEnviados { get; set; }

    /// <summary>Bytes recibidos.</summary>
    public long BytesRecibidos { get; set; }

    /// <summary>Causa y accion (sin credenciales).</summary>
    public string? Resumen { get; set; }

    /// <summary>Codigo estable de la causa.</summary>
    public string? Causa { get; set; }
}

/// <summary>Fila de la tabla <c>PlantillasCorreo</c>.</summary>
public sealed class FilaPlantillaCorreo
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Categoria.</summary>
    public string Categoria { get; set; } = string.Empty;

    /// <summary>Asunto.</summary>
    public string Asunto { get; set; } = string.Empty;

    /// <summary>Cuerpo.</summary>
    public string Cuerpo { get; set; } = string.Empty;

    /// <summary>De fabrica.</summary>
    public bool DeFabrica { get; set; }

    /// <summary>Oculta.</summary>
    public bool Oculta { get; set; }
}

/// <summary>Fila de la tabla <c>ContactosCorreo</c>.</summary>
public sealed class FilaContactoCorreo
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; }

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Direccion (indice unico).</summary>
    public string Direccion { get; set; } = string.Empty;
}

/// <summary>
/// Contexto del buzon de correo de radio. Es SOLO SQLite y esta separado del contexto compartido a proposito: el buzon no puede llegar a PostgreSQL
/// ni a la web publica (ADR-007). No se registra en la Web.
/// </summary>
public sealed class ContextoCorreoRadio : DbContext
{
    /// <summary>Crea el contexto.</summary>
    /// <param name="opciones">Opciones.</param>
    public ContextoCorreoRadio(DbContextOptions<ContextoCorreoRadio> opciones)
        : base(opciones)
    {
    }

    /// <summary>Mensajes.</summary>
    public DbSet<FilaMensajeCorreo> MensajesCorreo => Set<FilaMensajeCorreo>();

    /// <summary>Adjuntos.</summary>
    public DbSet<FilaAdjuntoCorreo> AdjuntosCorreo => Set<FilaAdjuntoCorreo>();

    /// <summary>Sesiones.</summary>
    public DbSet<FilaSesionCorreo> SesionesCorreo => Set<FilaSesionCorreo>();

    /// <summary>Plantillas.</summary>
    public DbSet<FilaPlantillaCorreo> PlantillasCorreo => Set<FilaPlantillaCorreo>();

    /// <summary>Contactos.</summary>
    public DbSet<FilaContactoCorreo> ContactosCorreo => Set<FilaContactoCorreo>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder constructor)
    {
        constructor.Entity<FilaMensajeCorreo>(m =>
        {
            m.ToTable("MensajesCorreo", t =>
            {
                t.HasCheckConstraint("CK_MensajesCorreo_Carpeta", "\"Carpeta\" IN ('Entrada','Salida','Enviados','Borradores','Archivo','Papelera')");
                t.HasCheckConstraint("CK_MensajesCorreo_Estado", "\"Estado\" IN ('Borrador','EnCola','Enviando','Enviado','Recibido','Error')");
            });
            m.HasKey(x => x.Id);
            m.Property(x => x.Mid).HasMaxLength(12);
            m.Property(x => x.Carpeta).HasMaxLength(20).IsRequired();
            m.Property(x => x.Estado).HasMaxLength(20).IsRequired();
            m.Property(x => x.Origen).IsRequired();
            m.Property(x => x.Destinos).IsRequired();
            m.Property(x => x.Asunto).IsRequired();
            m.Property(x => x.Fecha).HasMaxLength(40).IsRequired();
            m.HasIndex(x => x.Mid).IsUnique().HasFilter("\"Mid\" IS NOT NULL");
            m.HasIndex(x => new { x.Carpeta, x.Fecha });
            m.HasIndex(x => x.Estado);
            m.HasMany(x => x.Adjuntos).WithOne().HasForeignKey(a => a.MensajeId).OnDelete(DeleteBehavior.Cascade);
        });

        constructor.Entity<FilaAdjuntoCorreo>(a =>
        {
            a.ToTable("AdjuntosCorreo");
            a.HasKey(x => x.Id);
            a.Property(x => x.Nombre).IsRequired();
            a.Property(x => x.Huella).HasMaxLength(64).IsRequired();
        });

        constructor.Entity<FilaSesionCorreo>(s =>
        {
            s.ToTable("SesionesCorreo", t =>
            {
                t.HasCheckConstraint("CK_SesionesCorreo_Transporte", "\"Transporte\" IN ('Internet','Packet','Ardop')");
                t.HasCheckConstraint("CK_SesionesCorreo_Resultado", "\"Resultado\" IN ('Correcta','Parcial','Fallida')");
            });
            s.HasKey(x => x.Id);
            s.Property(x => x.Inicio).HasMaxLength(40).IsRequired();
            s.Property(x => x.Fin).HasMaxLength(40);
            s.Property(x => x.Transporte).HasMaxLength(20).IsRequired();
            s.Property(x => x.Resultado).HasMaxLength(20).IsRequired();
            s.HasIndex(x => x.Inicio);
        });

        constructor.Entity<FilaPlantillaCorreo>(p =>
        {
            p.ToTable("PlantillasCorreo");
            p.HasKey(x => x.Id);
            p.Property(x => x.Nombre).IsRequired();
        });

        constructor.Entity<FilaContactoCorreo>(c =>
        {
            c.ToTable("ContactosCorreo");
            c.HasKey(x => x.Id);
            c.Property(x => x.Direccion).IsRequired();
            c.HasIndex(x => x.Direccion).IsUnique();
        });
    }
}

/// <summary>
/// Fija el modo de diario (WAL) y la sincronizacion completa al abrir cada conexion, para que un corte brusco de la aplicacion no pierda
/// mensajes ya confirmados (criterio de exito de la Fase 1). Las ordenes solo existen en SQLite.
/// </summary>
public sealed class InterceptorDurabilidadSqlite : DbConnectionInterceptor
{
    /// <inheritdoc />
    public override void ConnectionOpened(DbConnection conexion, ConnectionEndEventData datos)
    {
        Aplicar(conexion);
    }

    /// <inheritdoc />
    public override Task ConnectionOpenedAsync(DbConnection conexion, ConnectionEndEventData datos, CancellationToken cancellationToken = default)
    {
        Aplicar(conexion);
        return Task.CompletedTask;
    }

    private static void Aplicar(DbConnection conexion)
    {
        using DbCommand orden = conexion.CreateCommand();
        orden.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;";
        orden.ExecuteNonQuery();
    }
}
