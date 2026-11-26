using System.Text.RegularExpressions;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Datos fijos de la app movil.</summary>
public static class InformacionApp
{
    /// <summary>Version de la app que se envia al servidor (compatibilidad de protocolo).</summary>
    public const string Version = "1.0.0";

    /// <summary>Servidor por defecto: la web publica del proyecto.</summary>
    public const string ServidorPorDefecto = "https://ham.felcos.es";
}

/// <summary>
/// Almacen seguro del sistema operativo para la credencial del dispositivo (Android Keystore, iOS Keychain). La contrasena nunca
/// pasa por aqui. Si no esta disponible la app no guarda nada y pide iniciar sesion cada vez.
/// </summary>
public interface IAlmacenSeguroCredencial
{
    /// <summary>true si el almacen seguro del sistema esta disponible.</summary>
    bool Disponible { get; }

    /// <summary>Guarda un valor cifrado.</summary>
    /// <param name="clave">Nombre.</param>
    /// <param name="valor">Valor.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si se guardo.</returns>
    Task<bool> GuardarAsync(string clave, string valor, CancellationToken ct = default);

    /// <summary>Lee un valor.</summary>
    /// <param name="clave">Nombre.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Valor o null.</returns>
    Task<string?> LeerAsync(string clave, CancellationToken ct = default);

    /// <summary>Borra un valor.</summary>
    /// <param name="clave">Nombre.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task BorrarAsync(string clave, CancellationToken ct = default);
}

/// <summary>Almacen seguro por defecto cuando el head de la plataforma no aporta uno: no disponible, nunca guarda nada.</summary>
public sealed class AlmacenSeguroNoDisponible : IAlmacenSeguroCredencial
{
    /// <inheritdoc />
    public bool Disponible => false;

    /// <inheritdoc />
    public Task<bool> GuardarAsync(string clave, string valor, CancellationToken ct = default) => Task.FromResult(false);

    /// <inheritdoc />
    public Task<string?> LeerAsync(string clave, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public Task BorrarAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>Almacen seguro en memoria para pruebas y para la demostracion (no persiste).</summary>
public sealed class AlmacenSeguroEnMemoria : IAlmacenSeguroCredencial
{
    private readonly Dictionary<string, string> _valores = new(StringComparer.Ordinal);

    /// <summary>Indica si el almacen simula estar disponible.</summary>
    public bool DisponibleSimulado { get; set; } = true;

    /// <inheritdoc />
    public bool Disponible => DisponibleSimulado;

    /// <summary>Contenido actual (solo para comprobar en pruebas).</summary>
    public IReadOnlyDictionary<string, string> Contenido => _valores;

    /// <inheritdoc />
    public Task<bool> GuardarAsync(string clave, string valor, CancellationToken ct = default)
    {
        if (!DisponibleSimulado)
        {
            return Task.FromResult(false);
        }

        _valores[clave] = valor;
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<string?> LeerAsync(string clave, CancellationToken ct = default)
        => Task.FromResult(DisponibleSimulado && _valores.TryGetValue(clave, out string? v) ? v : null);

    /// <inheritdoc />
    public Task BorrarAsync(string clave, CancellationToken ct = default)
    {
        _valores.Remove(clave);
        return Task.CompletedTask;
    }
}

/// <summary>Almacen local NO secreto (ajustes, favoritas, registro de transmisiones). Nunca guarda credenciales.</summary>
public interface IAlmacenLocal
{
    /// <summary>Lee un texto.</summary>
    /// <param name="clave">Nombre (minusculas, digitos y guiones).</param>
    /// <returns>Texto o null.</returns>
    string? Leer(string clave);

    /// <summary>Guarda un texto.</summary>
    /// <param name="clave">Nombre.</param>
    /// <param name="valor">Texto.</param>
    void Guardar(string clave, string valor);
}

/// <summary>Almacen local en memoria (pruebas).</summary>
public sealed class AlmacenLocalEnMemoria : IAlmacenLocal
{
    private readonly Dictionary<string, string> _valores = new(StringComparer.Ordinal);

    /// <summary>Contenido actual (para comprobar en pruebas).</summary>
    public IReadOnlyDictionary<string, string> Contenido => _valores;

    /// <inheritdoc />
    public string? Leer(string clave) => _valores.TryGetValue(clave, out string? v) ? v : null;

    /// <inheritdoc />
    public void Guardar(string clave, string valor) => _valores[clave] = valor;
}

/// <summary>Almacen local en archivos dentro de la carpeta de datos de la app (escritura atomica).</summary>
public sealed partial class AlmacenLocalArchivo : IAlmacenLocal
{
    private readonly string _carpeta;
    private readonly object _candado = new();

    /// <summary>Crea el almacen.</summary>
    /// <param name="carpeta">Carpeta; si es null se usa la carpeta de datos locales del usuario.</param>
    public AlmacenLocalArchivo(string? carpeta = null)
    {
        _carpeta = carpeta ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RadioAficionado", "Movil");
    }

    [GeneratedRegex("^[a-z0-9-]{1,40}$")]
    private static partial Regex ClaveValida();

    private string Ruta(string clave)
    {
        if (!ClaveValida().IsMatch(clave))
        {
            throw new ArgumentException("Clave de almacen no valida.", nameof(clave));
        }

        return Path.Combine(_carpeta, clave + ".json");
    }

    /// <inheritdoc />
    public string? Leer(string clave)
    {
        string ruta = Ruta(clave);
        try
        {
            lock (_candado)
            {
                return File.Exists(ruta) ? File.ReadAllText(ruta) : null;
            }
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Guardar(string clave, string valor)
    {
        string ruta = Ruta(clave);
        try
        {
            lock (_candado)
            {
                Directory.CreateDirectory(_carpeta);
                string temporal = ruta + ".tmp";
                File.WriteAllText(temporal, valor);
                File.Move(temporal, ruta, overwrite: true);
            }
        }
        catch (IOException)
        {
            // Degradacion elegante: sin disco no se persiste, la app sigue funcionando.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>Confirmacion biometrica del sistema (huella o rostro) para armar el PTT.</summary>
public interface IConfirmacionBiometrica
{
    /// <summary>true si el telefono ofrece biometria configurada.</summary>
    bool Disponible { get; }

    /// <summary>Pide la confirmacion al usuario.</summary>
    /// <param name="motivo">Texto que se muestra en el dialogo del sistema.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si el usuario se identifico.</returns>
    Task<bool> ConfirmarAsync(string motivo, CancellationToken ct = default);
}

/// <summary>Biometria no disponible (por defecto): nunca confirma.</summary>
public sealed class ConfirmacionBiometricaNoDisponible : IConfirmacionBiometrica
{
    /// <inheritdoc />
    public bool Disponible => false;

    /// <inheritdoc />
    public Task<bool> ConfirmarAsync(string motivo, CancellationToken ct = default) => Task.FromResult(false);
}

/// <summary>Vibracion del telefono (patrones distintos para transmitir y soltar).</summary>
public interface IVibracion
{
    /// <summary>Vibra con un patron de duraciones en milisegundos (vibracion, pausa, vibracion...).</summary>
    /// <param name="patronMs">Patron.</param>
    void Vibrar(IReadOnlyList<int> patronMs);
}

/// <summary>Sin vibracion (por defecto).</summary>
public sealed class VibracionNula : IVibracion
{
    /// <inheritdoc />
    public void Vibrar(IReadOnlyList<int> patronMs)
    {
    }
}

/// <summary>Mantiene la pantalla encendida (modo portatil). El head de la plataforma aporta la implementacion real.</summary>
public interface IPantallaEncendida
{
    /// <summary>Activa o desactiva el mantener la pantalla encendida.</summary>
    /// <param name="activa">true para mantenerla encendida.</param>
    void Establecer(bool activa);
}

/// <summary>Sin control de pantalla (por defecto).</summary>
public sealed class PantallaEncendidaNula : IPantallaEncendida
{
    /// <inheritdoc />
    public void Establecer(bool activa)
    {
    }
}

/// <summary>Ejecuta acciones en el hilo de la interfaz. En pruebas se ejecutan en el momento.</summary>
public interface IHiloUi
{
    /// <summary>Publica una accion en el hilo de la interfaz.</summary>
    /// <param name="accion">Accion.</param>
    void Publicar(Action accion);
}

/// <summary>Ejecucion inmediata (pruebas, demostracion sin interfaz).</summary>
public sealed class HiloUiInmediato : IHiloUi
{
    /// <inheritdoc />
    public void Publicar(Action accion) => accion();
}

/// <summary>Registro del identificador push del telefono con el proveedor (FCM, APNs). El envio real queda diferido.</summary>
public interface IRegistroPushMovil
{
    /// <summary>true si el telefono tiene un proveedor push configurado.</summary>
    bool Disponible { get; }

    /// <summary>Pide el permiso y obtiene el identificador del proveedor.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificador o null si no se concedio el permiso o no hay proveedor.</returns>
    Task<string?> ObtenerTokenAsync(CancellationToken ct = default);
}

/// <summary>Sin proveedor push (por defecto): cuentas de FCM y APNs pendientes del usuario.</summary>
public sealed class RegistroPushMovilNulo : IRegistroPushMovil
{
    /// <inheritdoc />
    public bool Disponible => false;

    /// <inheritdoc />
    public Task<string?> ObtenerTokenAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
}
