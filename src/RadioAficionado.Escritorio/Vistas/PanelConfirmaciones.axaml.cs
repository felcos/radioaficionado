using Avalonia.Controls;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Vistas;

/// <summary>
/// Code-behind del panel de confirmaciones de QSO (LoTW, eQSL, Club Log y QSL en papel).
/// </summary>
public partial class PanelConfirmaciones : UserControl
{
    /// <summary>
    /// Inicializa el componente visual y carga el panel la primera vez que se muestra.
    /// </summary>
    public PanelConfirmaciones()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) => await CargarSiHaceFaltaAsync();
        DataContextChanged += async (_, _) => await CargarSiHaceFaltaAsync();
    }

    private async Task CargarSiHaceFaltaAsync()
    {
        if (DataContext is PanelConfirmacionesViewModel vm && !vm.EstaCargado && !vm.EstaCargando && !vm.HayError)
        {
            await vm.CargarAsync();
        }
    }
}
