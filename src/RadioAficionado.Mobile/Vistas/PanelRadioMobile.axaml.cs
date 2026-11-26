using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Vistas;

/// <summary>
/// Vista del panel de radio remoto. El boton de PTT transmite SOLO mientras se mantiene pulsado: cualquier forma de perder el
/// puntero (soltar, salir del boton, perder la captura) lo suelta.
/// </summary>
public partial class PanelRadioMobile : UserControl
{
    /// <summary>Crea la vista y enlaza los eventos del boton de PTT.</summary>
    public PanelRadioMobile()
    {
        InitializeComponent();
        Button? boton = this.FindControl<Button>("BotonPtt");
        if (boton is not null)
        {
            boton.AddHandler(PointerPressedEvent, AlPulsarPtt, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            boton.AddHandler(PointerReleasedEvent, AlSoltarPtt, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            boton.AddHandler(PointerCaptureLostEvent, AlPerderCapturaPtt, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            boton.AddHandler(KeyDownEvent, AlPulsarTeclaPtt, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            boton.AddHandler(KeyUpEvent, AlSoltarTeclaPtt, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            boton.LostFocus += (_, _) => _ = Vm?.SoltarPttAsync();
        }
    }

    private PanelRadioMobileViewModel? Vm => DataContext as PanelRadioMobileViewModel;

    private void AlPulsarPtt(object? sender, PointerPressedEventArgs e)
    {
        e.Pointer.Capture(sender as IInputElement);
        _ = Vm?.PulsarPttAsync();
    }

    private void AlSoltarPtt(object? sender, PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        _ = Vm?.SoltarPttAsync();
    }

    private void AlPerderCapturaPtt(object? sender, PointerCaptureLostEventArgs e) => _ = Vm?.SoltarPttAsync();

    private void AlPulsarTeclaPtt(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && !e.Handled)
        {
            _ = Vm?.PulsarPttAsync();
        }
    }

    private void AlSoltarTeclaPtt(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            _ = Vm?.SoltarPttAsync();
        }
    }

    private void AlPulsarBanda(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: BandaRapida banda })
        {
            _ = Vm?.IrABandaAsync(banda.FrecuenciaHz);
        }
    }

    private void AlPulsarPerfil(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PerfilMovil perfil })
        {
            _ = Vm?.ActivarPerfilAsync(perfil);
        }
    }

    private void AlPulsarFavorita(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: FrecuenciaFavorita favorita })
        {
            _ = Vm?.SintonizarFavoritaAsync(favorita);
        }
    }

    private void AlQuitarFavorita(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: FrecuenciaFavorita favorita })
        {
            Vm?.QuitarFavorita(favorita);
        }
    }
}
