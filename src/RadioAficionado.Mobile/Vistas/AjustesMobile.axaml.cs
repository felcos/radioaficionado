using Avalonia.Controls;
using Avalonia.Interactivity;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Vistas;

/// <summary>Vista de los ajustes del control remoto: sesion, dispositivos, datos, idioma, avisos y modos de operacion.</summary>
public partial class AjustesMobile : UserControl
{
    /// <summary>Crea la vista.</summary>
    public AjustesMobile()
    {
        InitializeComponent();
    }

    private void AlRevocar(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: DispositivoItem dispositivo } && DataContext is AjustesMobileViewModel vm)
        {
            _ = vm.RevocarAsync(dispositivo);
        }
    }
}
