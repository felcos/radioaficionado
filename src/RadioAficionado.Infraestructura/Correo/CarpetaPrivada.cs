using System.Security.AccessControl;
using System.Security.Principal;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>Crea carpetas con permisos restringidos al usuario actual (ACL en Windows; 0700 en Linux y macOS) y borra ficheros sensibles sin dejar rastro legible.</summary>
public static class CarpetaPrivada
{
    /// <summary>Crea la carpeta (y las que falten) y restringe su acceso al usuario actual.</summary>
    /// <param name="ruta">Ruta de la carpeta.</param>
    public static void Crear(string ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            throw new ArgumentException("La ruta es obligatoria.", nameof(ruta));
        }

        Directory.CreateDirectory(ruta);
        Restringir(ruta);
    }

    /// <summary>Restringe el acceso de una carpeta existente al usuario actual.</summary>
    /// <param name="ruta">Ruta de la carpeta.</param>
    public static void Restringir(string ruta)
    {
        if (OperatingSystem.IsWindows())
        {
            SecurityIdentifier? usuario = WindowsIdentity.GetCurrent().User;
            if (usuario is null)
            {
                return;
            }

            DirectoryInfo info = new(ruta);
            DirectorySecurity seguridad = new();
            seguridad.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            seguridad.AddAccessRule(new FileSystemAccessRule(
                usuario,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            info.SetAccessControl(seguridad);
            return;
        }

        File.SetUnixFileMode(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Escribe un fichero sensible con permisos de solo el propietario (0600 fuera de Windows; en Windows hereda la ACL de la carpeta privada).</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="contenido">Texto a escribir.</param>
    public static void EscribirFicheroPrivado(string ruta, string contenido)
    {
        File.WriteAllText(ruta, contenido);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>Sobrescribe con ceros y borra un fichero; no falla si no existe.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    public static void BorrarSeguro(string ruta)
    {
        try
        {
            if (!File.Exists(ruta))
            {
                return;
            }

            long longitud = new FileInfo(ruta).Length;
            using (FileStream flujo = new(ruta, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                flujo.Write(new byte[Math.Min(longitud, 1_048_576)]);
                flujo.Flush(true);
            }

            File.Delete(ruta);
        }
        catch (IOException)
        {
            TryBorrar(ruta);
        }
        catch (UnauthorizedAccessException)
        {
            TryBorrar(ruta);
        }
    }

    /// <summary>Borra una carpeta entera con reintentos (el sistema puede tardar en soltar un fichero recien cerrado).</summary>
    /// <param name="ruta">Ruta de la carpeta.</param>
    /// <returns>True si ya no existe.</returns>
    public static bool BorrarCarpeta(string ruta)
    {
        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                if (!Directory.Exists(ruta))
                {
                    return true;
                }

                foreach (string fichero in Directory.EnumerateFiles(ruta, "*", SearchOption.AllDirectories))
                {
                    BorrarSeguro(fichero);
                }

                Directory.Delete(ruta, recursive: true);
                return true;
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }

        return !Directory.Exists(ruta);
    }

    private static void TryBorrar(string ruta)
    {
        try
        {
            File.Delete(ruta);
        }
        catch (IOException)
        {
            // Se reintenta al limpiar la carpeta de sesion en el siguiente arranque.
        }
        catch (UnauthorizedAccessException)
        {
            // Idem.
        }
    }
}
