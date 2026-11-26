using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Correo;
using RadioAficionado.Infraestructura.Correo.Persistencia;
using RadioAficionado.Infraestructura.Seguridad;
using RadioAficionado.Infraestructura.Sqlite;

namespace RadioAficionado.Infraestructura.Tests.Correo;

/// <summary>Buzon real sobre SQLite en una carpeta temporal (con las migraciones aplicadas y el cifrado local), para las pruebas.</summary>
public sealed class BuzonDePruebas : IDisposable
{
    private readonly ServiceProvider _servicios;

    /// <summary>Crea el buzon en una carpeta temporal nueva.</summary>
    public BuzonDePruebas()
    {
        Carpeta = Path.Combine(Path.GetTempPath(), "ra-correo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Carpeta);
        RutaBaseDatos = Path.Combine(Carpeta, "correo.db");
        Protector = new ProtectorDatosLocales(Path.Combine(Carpeta, "seguridad"));
        ServiceCollection coleccion = new();
        coleccion.AgregarCorreoSqlite(RutaBaseDatos);
        _servicios = coleccion.BuildServiceProvider();
        Fabrica = _servicios.GetRequiredService<IDbContextFactory<ContextoCorreoRadio>>();
        using (ContextoCorreoRadio contexto = Fabrica.CreateDbContext())
        {
            contexto.Database.Migrate();
        }

        Repositorio = new RepositorioCorreo(Fabrica, new CifradorBuzon(Protector));
    }

    /// <summary>Carpeta temporal.</summary>
    public string Carpeta { get; }

    /// <summary>Ruta del fichero de base de datos.</summary>
    public string RutaBaseDatos { get; }

    /// <summary>Protector local.</summary>
    public ProtectorDatosLocales Protector { get; }

    /// <summary>Fabrica de contextos.</summary>
    public IDbContextFactory<ContextoCorreoRadio> Fabrica { get; }

    /// <summary>Repositorio.</summary>
    public RepositorioCorreo Repositorio { get; }

    /// <summary>Crea un mensaje de prueba.</summary>
    /// <param name="mid">Identificador de Winlink.</param>
    /// <param name="carpeta">Carpeta.</param>
    /// <param name="asunto">Asunto.</param>
    /// <returns>Mensaje.</returns>
    public static MensajeCorreo Mensaje(string? mid, CarpetaCorreo carpeta = CarpetaCorreo.Entrada, string asunto = "Hola")
    {
        return new MensajeCorreo
        {
            Mid = mid,
            Carpeta = carpeta,
            Estado = carpeta == CarpetaCorreo.Salida ? EstadoMensajeCorreo.EnCola : EstadoMensajeCorreo.Recibido,
            Origen = "EA4ABC",
            Destinos = ["EA4DEF"],
            Asunto = asunto,
            Cuerpo = "Cuerpo secreto de prueba " + mid,
            Fecha = DateTimeOffset.UtcNow
        };
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _servicios.Dispose();
        Protector.Dispose();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Carpeta, true);
        }
        catch (IOException)
        {
            // Una prueba posterior puede limpiar la carpeta temporal.
        }
    }
}
