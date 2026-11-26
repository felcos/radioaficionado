using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Correo.Persistencia;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>
/// Incluye el buzon (mensajes, plantillas y libreta) en la copia de seguridad, solo si el usuario lo activo. Nunca copia la contrasena de Winlink ni la clave
/// de cifrado: la clave se guarda aparte y se avisa de que sin ella los datos cifrados no se pueden leer.
/// </summary>
public sealed class FuenteBackupCorreo : IFuenteBackup
{
    private readonly Func<IDbContextFactory<ContextoCorreoRadio>?> _fabrica;
    private readonly Func<ConfiguracionCorreo> _configuracion;

    /// <summary>Crea la fuente.</summary>
    /// <param name="fabrica">Fabrica de contextos del buzon.</param>
    /// <param name="configuracion">Proveedor de la configuracion vigente.</param>
    public FuenteBackupCorreo(IDbContextFactory<ContextoCorreoRadio> fabrica, Func<ConfiguracionCorreo> configuracion)
        : this(CrearProveedor(fabrica), configuracion)
    {
    }

    /// <summary>Crea la fuente con resolucion perezosa de la fabrica (nula si el buzon no esta registrado: la fuente queda inactiva).</summary>
    /// <param name="fabrica">Proveedor de la fabrica de contextos.</param>
    /// <param name="configuracion">Proveedor de la configuracion vigente.</param>
    public FuenteBackupCorreo(Func<IDbContextFactory<ContextoCorreoRadio>?> fabrica, Func<ConfiguracionCorreo> configuracion)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <inheritdoc />
    public string Nombre => "correo";

    /// <inheritdoc />
    public bool Habilitada() => _configuracion().IncluirBuzonEnBackup && _fabrica() is not null;

    /// <inheritdoc />
    public async Task<(int Ficheros, IReadOnlyList<string> Avisos)> CopiarAsync(string carpetaDestino, CancellationToken ct)
    {
        Directory.CreateDirectory(carpetaDestino);
        string destino = Path.Combine(carpetaDestino, "correo.db");
        IDbContextFactory<ContextoCorreoRadio> fabrica = _fabrica() ?? throw new InvalidOperationException("El buzon de correo no esta disponible.");
        await using ContextoCorreoRadio contexto = await fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);

        // VACUUM INTO produce una copia consistente aunque haya escrituras en curso (la base de datos va en modo WAL).
        await contexto.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", [destino], ct).ConfigureAwait(false);

        bool cifrado = _configuracion().CifrarBuzon;
        List<string> avisos = [];
        if (cifrado)
        {
            avisos.Add("clave_cifrado_aparte");
        }

        return (1, avisos);
    }

    private static Func<IDbContextFactory<ContextoCorreoRadio>?> CrearProveedor(IDbContextFactory<ContextoCorreoRadio> fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        return () => fabrica;
    }
}
