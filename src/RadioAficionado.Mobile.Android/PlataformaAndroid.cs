using Android;
using Android.App;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;
using Android.Security.Keystore;
using Android.Views;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Mobile.Remoto;

[assembly: UsesPermission(Manifest.Permission.Internet)]
[assembly: UsesPermission(Manifest.Permission.Vibrate)]
[assembly: UsesPermission(Manifest.Permission.UseBiometric)]

namespace RadioAficionado.Mobile.Android;

/// <summary>
/// Servicios propios de Android para el control remoto (PRP movil-control-remoto): almacen seguro (Keystore con AES-GCM y clave no
/// exportable), biometria del sistema, vibracion y pantalla encendida. SIN VERIFICAR en un telefono real (ver PENDIENTES.md).
/// </summary>
public static class PlataformaAndroid
{
    /// <summary>Registra los servicios de la plataforma en el contenedor de la app.</summary>
    /// <param name="servicios">Servicios.</param>
    public static void Registrar(IServiceCollection servicios)
    {
        string carpeta = Path.Combine(Application.Context.FilesDir!.AbsolutePath, "seguro");
        // Sin Keystore con AES-GCM (Android 5) se usa el almacen no disponible: la app no guarda la sesion y avisa.
        servicios.AddSingleton<IAlmacenSeguroCredencial>(_ => OperatingSystem.IsAndroidVersionAtLeast(23)
            ? new AlmacenSeguroAndroid(carpeta)
            : new AlmacenSeguroNoDisponible());

        if (OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            servicios.AddSingleton<IConfirmacionBiometrica, ConfirmacionBiometricaAndroid>();
        }

        servicios.AddSingleton<IVibracion, VibracionAndroid>();
        servicios.AddSingleton<IPantallaEncendida, PantallaEncendidaAndroid>();
    }
}

/// <summary>
/// Almacen seguro: el valor se cifra con AES-GCM de 256 bits con una clave del Android Keystore (no exportable, no sale del
/// dispositivo) y se guarda cifrado en la carpeta privada de la app; nunca en preferencias legibles.
/// </summary>
[SupportedOSPlatform("android23.0")]
public sealed class AlmacenSeguroAndroid : IAlmacenSeguroCredencial
{
    private const string Alias = "radioaficionado_credencial_v1";
    private const int LongitudIv = 12;
    private readonly string _carpeta;

    /// <summary>Crea el almacen.</summary>
    /// <param name="carpeta">Carpeta privada de la app donde se guardan los valores cifrados.</param>
    public AlmacenSeguroAndroid(string carpeta)
    {
        _carpeta = carpeta;
    }

    /// <inheritdoc />
    public bool Disponible
    {
        get
        {
            try
            {
                return ObtenerOCrearClave() is not null;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    private static IKey ObtenerOCrearClave()
    {
        KeyStore almacen = KeyStore.GetInstance("AndroidKeyStore")!;
        almacen.Load(null);
        if (almacen.ContainsAlias(Alias))
        {
            return almacen.GetKey(Alias, null)!;
        }

        KeyGenerator generador = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
        KeyGenParameterSpec especificacion = new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)!
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!
            .SetKeySize(256)!
            .SetRandomizedEncryptionRequired(true)!
            .Build()!;
        generador.Init(especificacion);
        return generador.GenerateKey()!;
    }

    private string Ruta(string clave) => Path.Combine(_carpeta, new string(clave.Where(char.IsLetterOrDigit).ToArray()) + ".bin");

    /// <inheritdoc />
    public Task<bool> GuardarAsync(string clave, string valor, CancellationToken ct = default)
    {
        try
        {
            Cipher cifrador = Cipher.GetInstance("AES/GCM/NoPadding")!;
            cifrador.Init(CipherMode.EncryptMode, ObtenerOCrearClave());
            byte[] iv = cifrador.GetIV()!;
            byte[] cifrado = cifrador.DoFinal(System.Text.Encoding.UTF8.GetBytes(valor))!;
            Directory.CreateDirectory(_carpeta);
            File.WriteAllBytes(Ruta(clave), iv.Concat(cifrado).ToArray());
            return Task.FromResult(true);
        }
        catch (Exception)
        {
            return Task.FromResult(false);
        }
    }

    /// <inheritdoc />
    public Task<string?> LeerAsync(string clave, CancellationToken ct = default)
    {
        try
        {
            string ruta = Ruta(clave);
            if (!File.Exists(ruta))
            {
                return Task.FromResult<string?>(null);
            }

            byte[] datos = File.ReadAllBytes(ruta);
            Cipher cifrador = Cipher.GetInstance("AES/GCM/NoPadding")!;
            cifrador.Init(CipherMode.DecryptMode, ObtenerOCrearClave(), new GCMParameterSpec(128, datos, 0, LongitudIv));
            byte[] claro = cifrador.DoFinal(datos, LongitudIv, datos.Length - LongitudIv)!;
            return Task.FromResult<string?>(System.Text.Encoding.UTF8.GetString(claro));
        }
        catch (Exception)
        {
            // Datos danados o clave invalidada (por ejemplo tras cambiar la biometria del telefono): se pedira iniciar sesion.
            return Task.FromResult<string?>(null);
        }
    }

    /// <inheritdoc />
    public Task BorrarAsync(string clave, CancellationToken ct = default)
    {
        string ruta = Ruta(clave);
        if (File.Exists(ruta))
        {
            File.Delete(ruta);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Confirmacion biometrica con la API de BiometricPrompt del sistema (Android 10 o superior).</summary>
[SupportedOSPlatform("android28.0")]
public sealed class ConfirmacionBiometricaAndroid : IConfirmacionBiometrica
{
    /// <inheritdoc />
    public bool Disponible
    {
        get
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(29) || MainActivity.Actual is null)
            {
                return false;
            }

            BiometricManager? gestor = MainActivity.Actual.GetSystemService(Context.BiometricService) as BiometricManager;
#pragma warning disable CA1422 // La alternativa (CanAuthenticate con autenticadores) exige Android 11; este metodo sirve desde Android 10.
            return gestor?.CanAuthenticate() == (int)BiometricCode.Success;
#pragma warning restore CA1422
        }
    }

    /// <inheritdoc />
    public Task<bool> ConfirmarAsync(string motivo, CancellationToken ct = default)
    {
        Activity? actividad = MainActivity.Actual;
        if (!OperatingSystem.IsAndroidVersionAtLeast(28) || actividad is null)
        {
            return Task.FromResult(false);
        }

        TaskCompletionSource<bool> resultado = new();
        actividad.RunOnUiThread(() =>
        {
            CancellationSignal senal = new();
            ct.Register(() => senal.Cancel());
            BiometricPrompt dialogo = new BiometricPrompt.Builder(actividad)
                .SetTitle(motivo)!
                .SetNegativeButton(actividad.GetString(global::Android.Resource.String.Cancel)!, actividad.MainExecutor!, new ClicNegativo(resultado))!
                .Build()!;
            dialogo.Authenticate(senal, actividad.MainExecutor!, new Respuesta(resultado));
        });
        return resultado.Task;
    }

    private sealed class Respuesta(TaskCompletionSource<bool> resultado) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) => resultado.TrySetResult(true);

        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) => resultado.TrySetResult(false);
    }

    private sealed class ClicNegativo(TaskCompletionSource<bool> resultado) : Java.Lang.Object, IDialogInterfaceOnClickListener
    {
        public void OnClick(IDialogInterface? dialog, int which) => resultado.TrySetResult(false);
    }
}

/// <summary>Vibracion con patrones (transmitir y soltar se distinguen por el patron).</summary>
public sealed class VibracionAndroid : IVibracion
{
    /// <inheritdoc />
    public void Vibrar(IReadOnlyList<int> patronMs)
    {
#pragma warning disable CA1422 // VibratorManager exige Android 12; el servicio clasico sigue funcionando en todas las versiones.
        if (Application.Context.GetSystemService(Context.VibratorService) is not Vibrator vibrador || !vibrador.HasVibrator)
#pragma warning restore CA1422
        {
            return;
        }

        long[] patron = patronMs.Select(p => (long)p).ToArray();
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            vibrador.Vibrate(VibrationEffect.CreateWaveform(patron, -1));
        }
    }
}

/// <summary>Mantiene la pantalla encendida mientras la app esta en primer plano (modo portatil).</summary>
public sealed class PantallaEncendidaAndroid : IPantallaEncendida
{
    /// <inheritdoc />
    public void Establecer(bool activa)
    {
        Activity? actividad = MainActivity.Actual;
        actividad?.RunOnUiThread(() =>
        {
            if (activa)
            {
                actividad.Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
            }
            else
            {
                actividad.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
            }
        });
    }
}
