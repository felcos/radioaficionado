using Android.App;
using Android.Content.PM;
using Android.OS;
using Avalonia.Android;

namespace RadioAficionado.Mobile.Android;

/// <summary>
/// Actividad principal de Android que hospeda la aplicación Avalonia.
/// </summary>
[Activity(
    Label = "RadioAficionado",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation |
                           ConfigChanges.ScreenSize |
                           ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
    /// <summary>Actividad en curso (la usan la biometria y la pantalla encendida).</summary>
    public static Activity? Actual { get; private set; }

    /// <summary>
    /// Registra los servicios de la plataforma (almacen seguro, biometria, vibracion) antes de que arranque la app de Avalonia.
    /// </summary>
    /// <param name="savedInstanceState">Estado guardado de la instancia.</param>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Actual = this;
        RadioAficionado.Mobile.App.RegistrarPlataforma = PlataformaAndroid.Registrar;
        base.OnCreate(savedInstanceState);
    }
}
