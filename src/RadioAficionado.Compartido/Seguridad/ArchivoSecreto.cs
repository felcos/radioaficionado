using System.Security.AccessControl;
using System.Security.Principal;

namespace RadioAficionado.Compartido.Seguridad;

/// <summary>
/// Escritura de ficheros con secretos (claves, tokens, credenciales) con permisos restrictivos desde el primer byte: en Linux y macOS el fichero
/// se crea ya con 0600 (sin ventana de lectura por otros usuarios) y en Windows se le pone una ACL solo para el usuario actual antes de escribir.
/// Escritura atomica (temporal en la misma carpeta y movimiento).
/// </summary>
public static class ArchivoSecreto
{
    /// <summary>Escribe los bytes en la ruta con permisos solo para el usuario actual, sustituyendo el fichero si existe.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="contenido">Contenido.</param>
    public static void Escribir(string ruta, byte[] contenido)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            throw new ArgumentException("La ruta es obligatoria.", nameof(ruta));
        }

        ArgumentNullException.ThrowIfNull(contenido);
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(ruta));
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            CrearCarpetaPrivada(carpeta);
        }

        string temporal = ruta + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            FileStreamOptions opciones = new()
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None
            };
            if (OperatingSystem.IsWindows())
            {
                // Se crea vacio, se pone la ACL y solo despues se escribe el secreto.
                new FileStream(temporal, opciones).Dispose();
                RestringirAUsuarioActual(temporal);
                opciones.Mode = FileMode.Truncate;
            }
            else
            {
                opciones.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (FileStream flujo = new(temporal, opciones))
            {
                flujo.Write(contenido);
                flujo.Flush(true);
            }

            File.Move(temporal, ruta, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporal))
            {
                try
                {
                    File.Delete(temporal);
                }
                catch (IOException)
                {
                    // Un temporal huerfano solo contiene el secreto, con la misma ACL restrictiva.
                }
            }
        }
    }

    /// <summary>Escribe un texto (UTF-8 sin BOM) con permisos solo para el usuario actual.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="texto">Texto.</param>
    public static void EscribirTexto(string ruta, string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        Escribir(ruta, new System.Text.UTF8Encoding(false).GetBytes(texto));
    }

    /// <summary>Restringe un fichero ya existente (por ejemplo uno creado por una version anterior) al usuario actual.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <returns>True si se pudo restringir; false si no existe o no se pudo (nunca lanza: endurecer no debe impedir arrancar).</returns>
    public static bool Restringir(string ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
        {
            return false;
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                RestringirAUsuarioActual(ruta);
                return true;
            }

            File.SetUnixFileMode(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>True si el fichero solo es accesible para su propietario (0600 o ACL protegida sin otros usuarios).</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <returns>True si es privado.</returns>
    public static bool EsPrivado(string ruta)
    {
        if (!File.Exists(ruta))
        {
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            return (File.GetUnixFileMode(ruta) & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite)) == 0;
        }

        FileSecurity seguridad = new FileInfo(ruta).GetAccessControl();
        if (!seguridad.AreAccessRulesProtected)
        {
            return false;
        }

        SecurityIdentifier? usuario = WindowsIdentity.GetCurrent().User;
        foreach (FileSystemAccessRule regla in seguridad.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (regla.AccessControlType == AccessControlType.Allow
                && !Equals(regla.IdentityReference, usuario)
                && !EsIdentidadDeMantenimiento(regla.IdentityReference))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Crea la carpeta si no existe: en Linux y macOS con 0700 (solo se aplica a las carpetas que crea esta llamada; nunca cambia los permisos de una
    /// carpeta existente, que puede ser compartida). L9 de la revision 2026-11-27.
    /// </summary>
    /// <param name="carpeta">Ruta de la carpeta.</param>
    private static void CrearCarpetaPrivada(string carpeta)
    {
        if (Directory.Exists(carpeta))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(carpeta);
            return;
        }

        Directory.CreateDirectory(carpeta, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>SYSTEM y el grupo Administradores: las copias de seguridad y el mantenimiento del equipo necesitan poder leer el fichero.</summary>
    private static bool EsIdentidadDeMantenimiento(System.Security.Principal.IdentityReference identidad)
    {
        return identidad is SecurityIdentifier sid
            && (sid.IsWellKnown(WellKnownSidType.LocalSystemSid) || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
    }

    private static void RestringirAUsuarioActual(string ruta)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        SecurityIdentifier? usuario = WindowsIdentity.GetCurrent().User;
        if (usuario is null)
        {
            return;
        }

        try
        {
            FileSecurity seguridad = new();
            seguridad.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            seguridad.AddAccessRule(new FileSystemAccessRule(usuario, FileSystemRights.FullControl, AccessControlType.Allow));

            // L9 (revision 2026-11-27): SYSTEM y Administradores conservan el acceso (copias de seguridad, mantenimiento del equipo).
            seguridad.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
            seguridad.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
            new FileInfo(ruta).SetAccessControl(seguridad);
        }
        catch (Exception ex) when (ex is NotSupportedException or PlatformNotSupportedException)
        {
            // Sistema de ficheros sin ACL (FAT, algunas unidades de red): se escribe igualmente; guardar el secreto importa mas que la ACL.
        }
    }
}
