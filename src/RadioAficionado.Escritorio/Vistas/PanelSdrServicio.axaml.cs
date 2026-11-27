using Avalonia.Controls;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Vistas;

/// <summary>
/// Code-behind del panel SDR del Servicio. Solo dispara la primera carga; toda la logica vive en <see cref="PanelSdrServicioViewModel"/>.
/// </summary>
public partial class PanelSdrServicio : UserControl
{
    /// <summary>Inicializa el componente visual y carga el panel la primera vez que se muestra.</summary>
    public PanelSdrServicio()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) => await CargarSiHaceFaltaAsync();
        DataContextChanged += async (_, _) => await CargarSiHaceFaltaAsync();
    }

    private async Task CargarSiHaceFaltaAsync()
    {
        if (DataContext is PanelSdrServicioViewModel vm && !vm.EstaCargado && !vm.EstaCargando && !vm.HayError)
        {
            await vm.CargarAsync(CancellationToken.None);
        }
    }
}
