using Avalonia.Controls;
using Avalonia.Interactivity;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Vistas;

/// <summary>Vista de emergencias: formularios, borrador automatico y cola de mensajes con modo sin conexion.</summary>
public partial class PanelEmergenciasMobile : UserControl
{
    /// <summary>Crea la vista.</summary>
    public PanelEmergenciasMobile()
    {
        InitializeComponent();
    }

    private void AlCancelar(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MensajeColaItem item } && DataContext is PanelEmergenciasMobileViewModel vm)
        {
            vm.Cancelar(item.Id);
        }
    }

    private void AlReintentar(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MensajeColaItem item } && DataContext is PanelEmergenciasMobileViewModel vm)
        {
            _ = vm.ReintentarAsync(item.Id);
        }
    }
}
