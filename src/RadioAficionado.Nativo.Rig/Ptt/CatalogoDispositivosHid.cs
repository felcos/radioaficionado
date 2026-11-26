using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Ptt;

/// <summary>
/// Detecta las tarjetas de sonido con salidas digitales (familia CM108) y distingue las compatibles conocidas, las no verificadas
/// y las que se detectan pero no se pueden abrir (con el motivo como codigo para que la interfaz lo traduzca).
/// </summary>
/// <remarks>
/// Cada llamada a <see cref="Detectar"/> vuelve a enumerar el sistema, de modo que "Actualizar" no exige reiniciar. Para saber si un
/// dispositivo es accesible se abre y se cierra sin escribir nada.
/// </remarks>
public sealed class CatalogoDispositivosHid : ICatalogoDispositivosPtt
{
    private readonly IProveedorHid _proveedor;
    private readonly Func<string> _sistema;

    /// <summary>Codigo de motivo: faltan permisos sobre el dispositivo.</summary>
    public const string MotivoSinPermisos = "sin_permisos";

    /// <summary>Codigo de motivo: otra aplicacion tiene el dispositivo.</summary>
    public const string MotivoOcupado = "ocupado";

    /// <summary>Codigo de motivo: el dispositivo ya no esta.</summary>
    public const string MotivoNoExiste = "no_existe";

    /// <summary>
    /// Crea el catalogo.
    /// </summary>
    /// <param name="proveedor">Acceso a los dispositivos HID.</param>
    /// <param name="sistema">Devuelve <c>windows</c>, <c>linux</c> o <c>macos</c> (para elegir la guia de permisos); por defecto el real.</param>
    public CatalogoDispositivosHid(IProveedorHid proveedor, Func<string>? sistema = null)
    {
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        _sistema = sistema ?? NombreSistema;
    }

    /// <summary>Nombre del sistema operativo actual para la guia de permisos.</summary>
    /// <returns><c>windows</c>, <c>linux</c> o <c>macos</c>.</returns>
    public static string NombreSistema()
    {
        if (OperatingSystem.IsWindows())
        {
            return "windows";
        }

        return OperatingSystem.IsMacOS() ? "macos" : "linux";
    }

    /// <inheritdoc />
    public ListaDispositivosPtt Detectar(bool incluirNoVerificados = false)
    {
        string? motivoNoDisponible = _proveedor.MotivoNoDisponible;
        if (motivoNoDisponible is not null)
        {
            return new ListaDispositivosPtt(Array.Empty<DispositivoPtt>(), motivoNoDisponible, string.Empty);
        }

        List<DispositivoPtt> resultado = new();
        bool hayInaccesibles = false;

        IReadOnlyList<InformacionHid> hids;
        try
        {
            hids = _proveedor.Listar();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new ListaDispositivosPtt(Array.Empty<DispositivoPtt>(), "no_se_puede_enumerar", GuiaPara(true));
        }

        foreach (InformacionHid hid in hids.OrderBy(h => h.Nombre, StringComparer.OrdinalIgnoreCase).ThenBy(h => h.Ruta, StringComparer.Ordinal))
        {
            (string Chip, int Pines)? conocido = InformeCm108.Reconocer(hid.IdFabricante, hid.IdProducto);
            if (conocido is null && !incluirNoVerificados)
            {
                continue;
            }

            string motivo = ProbarAcceso(hid.Ruta);
            EstadoDispositivoPtt estado = motivo.Length > 0
                ? EstadoDispositivoPtt.Inaccesible
                : (conocido is null ? EstadoDispositivoPtt.NoVerificado : EstadoDispositivoPtt.Compatible);
            hayInaccesibles |= motivo == MotivoSinPermisos;

            resultado.Add(new DispositivoPtt(
                hid.Ruta,
                string.IsNullOrWhiteSpace(hid.Nombre) ? "HID" : hid.Nombre,
                hid.IdFabricante,
                hid.IdProducto,
                conocido?.Chip ?? string.Empty,
                conocido?.Pines ?? 0,
                estado,
                motivo));
        }

        return new ListaDispositivosPtt(resultado, null, GuiaPara(hayInaccesibles));
    }

    /// <inheritdoc />
    public DispositivoPtt? Buscar(string ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return null;
        }

        return Detectar(incluirNoVerificados: true).Dispositivos.FirstOrDefault(d => string.Equals(d.Ruta, ruta, StringComparison.Ordinal));
    }

    private string ProbarAcceso(string ruta)
    {
        try
        {
            using IDispositivoHid abierto = _proveedor.Abrir(ruta);
            return string.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return MotivoSinPermisos;
        }
        catch (IOException)
        {
            // En Windows un dispositivo en uso por otra aplicacion falla igual que uno desenchufado; la lista acaba de enumerarlo,
            // asi que lo razonable es "ocupado".
            return MotivoOcupado;
        }
    }

    private string GuiaPara(bool hacenFaltaPermisos)
    {
        if (!hacenFaltaPermisos)
        {
            return string.Empty;
        }

        return _sistema() switch
        {
            "linux" => "linux_hid",
            "macos" => "macos_hid",
            _ => "windows_hid"
        };
    }
}
