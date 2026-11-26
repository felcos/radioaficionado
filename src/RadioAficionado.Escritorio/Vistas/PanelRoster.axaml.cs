using Avalonia.Controls;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Vistas;

/// <summary>
/// Code-behind del panel de roster (lista de llamadas con necesidades).
/// </summary>
public partial class PanelRoster : UserControl
{
    /// <summary>
    /// Inicializa el componente visual y carga el panel la primera vez que se muestra.
    /// </summary>
    public PanelRoster()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) => await CargarSiHaceFaltaAsync();
        DataContextChanged += async (_, _) => await CargarSiHaceFaltaAsync();
    }

    private async Task CargarSiHaceFaltaAsync()
    {
        if (DataContext is PanelRosterViewModel vm && !vm.EstaCargado && !vm.EstaCargando && !vm.HayError)
        {
            await vm.CargarAsync();
        }
    }
}
