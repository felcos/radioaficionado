using Avalonia.Controls;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Vistas;

/// <summary>
/// Code-behind del panel de correo de radio. Solo dispara la primera carga; toda la logica vive en <see cref="PanelCorreoViewModel"/>.
/// </summary>
public partial class PanelCorreo : UserControl
{
    /// <summary>Inicializa el componente visual y carga el panel la primera vez que se muestra.</summary>
    public PanelCorreo()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) => await CargarSiHaceFaltaAsync();
        DataContextChanged += async (_, _) => await CargarSiHaceFaltaAsync();
    }

    private async Task CargarSiHaceFaltaAsync()
    {
        if (DataContext is PanelCorreoViewModel vm && !vm.EstaCargado && !vm.EstaCargando && !vm.HayError)
        {
            await vm.CargarAsync(CancellationToken.None);
        }
    }
}
