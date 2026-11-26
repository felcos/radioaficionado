using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Seguridad;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

/// <summary>Base de las pruebas de plataforma: una carpeta temporal por prueba que se borra al terminar.</summary>
public abstract class PlataformaBase : IDisposable
{
    protected PlataformaBase()
    {
        Raiz = Path.Combine(Path.GetTempPath(), "radio_plataforma_" + Guid.NewGuid().ToString("N")[..10]);
        Datos = Path.Combine(Raiz, "datos");
        Directory.CreateDirectory(Datos);
    }

    protected string Raiz { get; }

    protected string Datos { get; }

    protected string Escribir(string nombre, string contenido)
    {
        string ruta = Path.Combine(Datos, nombre.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, contenido);
        return ruta;
    }

    protected IProtectorDatosLocales CrearProtector() => new ProtectorDatosLocales(Path.Combine(Raiz, "seguridad"));

    public virtual void Dispose()
    {
        try
        {
            Directory.Delete(Raiz, recursive: true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }
}
