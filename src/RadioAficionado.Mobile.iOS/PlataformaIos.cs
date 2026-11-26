using AudioToolbox;
using Foundation;
using LocalAuthentication;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Mobile.Remoto;
using Security;

namespace RadioAficionado.Mobile.iOS;

/// <summary>
/// Servicios propios de iOS para el control remoto (PRP movil-control-remoto): Keychain, biometria del sistema y vibracion.
/// SIN COMPILAR NI PROBAR (requiere macOS y un iPhone; ver PENDIENTES.md).
/// </summary>
public static class PlataformaIos
{
    /// <summary>Registra los servicios de la plataforma en el contenedor de la app.</summary>
    /// <param name="servicios">Servicios.</param>
    public static void Registrar(IServiceCollection servicios)
    {
        servicios.AddSingleton<IAlmacenSeguroCredencial, AlmacenSeguroIos>();
        servicios.AddSingleton<IConfirmacionBiometrica, ConfirmacionBiometricaIos>();
        servicios.AddSingleton<IVibracion, VibracionIos>();
    }
}

/// <summary>
/// Almacen seguro en el Keychain: solo accesible con el dispositivo desbloqueado y sin copia a otros equipos
/// (<c>WhenUnlockedThisDeviceOnly</c>).
/// </summary>
public sealed class AlmacenSeguroIos : IAlmacenSeguroCredencial
{
    private const string Servicio = "com.radioaficionado.app.credencial";

    /// <inheritdoc />
    public bool Disponible => true;

    private static SecRecord Consulta(string clave) => new(SecKind.GenericPassword)
    {
        Service = Servicio,
        Account = clave
    };

    /// <inheritdoc />
    public Task<bool> GuardarAsync(string clave, string valor, CancellationToken ct = default)
    {
        SecKeyChain.Remove(Consulta(clave));
        SecRecord registro = new(SecKind.GenericPassword)
        {
            Service = Servicio,
            Account = clave,
            Accessible = SecAccessible.WhenUnlockedThisDeviceOnly,
            ValueData = NSData.FromString(valor)
        };
        return Task.FromResult(SecKeyChain.Add(registro) == SecStatusCode.Success);
    }

    /// <inheritdoc />
    public Task<string?> LeerAsync(string clave, CancellationToken ct = default)
    {
        SecRecord? encontrado = SecKeyChain.QueryAsRecord(Consulta(clave), out SecStatusCode estado);
        return Task.FromResult(estado == SecStatusCode.Success && encontrado?.ValueData is not null ? encontrado.ValueData.ToString() : null);
    }

    /// <inheritdoc />
    public Task BorrarAsync(string clave, CancellationToken ct = default)
    {
        SecKeyChain.Remove(Consulta(clave));
        return Task.CompletedTask;
    }
}

/// <summary>Face ID o Touch ID con LocalAuthentication.</summary>
public sealed class ConfirmacionBiometricaIos : IConfirmacionBiometrica
{
    /// <inheritdoc />
    public bool Disponible
    {
        get
        {
            using LAContext contexto = new();
            return contexto.CanEvaluatePolicy(LAPolicy.DeviceOwnerAuthenticationWithBiometrics, out NSError? _);
        }
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmarAsync(string motivo, CancellationToken ct = default)
    {
        using LAContext contexto = new();
        if (!contexto.CanEvaluatePolicy(LAPolicy.DeviceOwnerAuthenticationWithBiometrics, out NSError? _))
        {
            return false;
        }

        (bool correcto, NSError? _) = await contexto.EvaluatePolicyAsync(LAPolicy.DeviceOwnerAuthenticationWithBiometrics, motivo).ConfigureAwait(false);
        return correcto;
    }
}

/// <summary>Vibracion de iOS (el sistema no admite patrones: se emite una vibracion por cada tramo).</summary>
public sealed class VibracionIos : IVibracion
{
    /// <inheritdoc />
    public void Vibrar(IReadOnlyList<int> patronMs)
    {
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < patronMs.Count; i++)
            {
                if (i % 2 == 1)
                {
                    SystemSound.Vibrate.PlaySystemSound();
                }

                await Task.Delay(Math.Max(0, patronMs[i])).ConfigureAwait(false);
            }
        });
    }
}
