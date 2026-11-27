using Avalonia.Controls;
using Avalonia.Interactivity;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Vistas;

/// <summary>Vista de servicios en linea: consulta de indicativos, spots de POTA y SOTA y calendario de concursos.</summary>
public partial class PanelServiciosLineaMobile : UserControl
{
    /// <summary>Crea la vista.</summary>
    public PanelServiciosLineaMobile()
    {
        InitializeComponent();
    }

    private void AlSintonizar(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SpotItem spot } && DataContext is PanelServiciosLineaMobileViewModel vm)
        {
            _ = vm.SintonizarAsync(spot);
        }
    }
}
