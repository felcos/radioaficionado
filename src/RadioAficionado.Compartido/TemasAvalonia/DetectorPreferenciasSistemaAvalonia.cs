using Avalonia;
using Avalonia.Platform;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Interfaz.Temas;

/// <summary>
/// Lee del sistema operativo (via <c>IPlatformSettings</c> de Avalonia) si esta en modo oscuro y si pide mas contraste.
/// Si la plataforma no informa, devuelve claro y sin contraste (degradacion elegante, Art. 19).
/// </summary>
public sealed class DetectorPreferenciasSistemaAvalonia : IDetectorPreferenciasSistema
{
    /// <inheritdoc />
    public bool SistemaOscuro
    {
        get
        {
            try
            {
                PlatformColorValues? valores = Application.Current?.PlatformSettings?.GetColorValues();
                return valores?.ThemeVariant == PlatformThemeVariant.Dark;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public bool SistemaPideAltoContraste
    {
        get
        {
            try
            {
                PlatformColorValues? valores = Application.Current?.PlatformSettings?.GetColorValues();
                return valores?.ContrastPreference == ColorContrastPreference.High;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Se suscribe a los cambios de modo oscuro o contraste del sistema.
    /// </summary>
    /// <param name="alCambiar">Accion que se ejecuta cuando el sistema cambia.</param>
    /// <returns>Accion que cancela la suscripcion, o null si la plataforma no ofrece el evento.</returns>
    public static Action? Suscribir(Action alCambiar)
    {
        ArgumentNullException.ThrowIfNull(alCambiar);
        IPlatformSettings? ajustes = Application.Current?.PlatformSettings;
        if (ajustes is null)
        {
            return null;
        }

        EventHandler<PlatformColorValues> manejador = (_, _) => alCambiar();
        ajustes.ColorValuesChanged += manejador;
        return () => ajustes.ColorValuesChanged -= manejador;
    }
}
