using Avalonia.Controls;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Vistas;

/// <summary>
/// Code-behind del panel de red de emergencia (sesiones y check-ins). Solo dispara la primera carga; toda la logica vive en <see cref="PanelEmergenciasRedViewModel"/>.
/// </summary>
public partial class PanelEmergenciasRed : UserControl
{
    /// <summary>Inicializa el componente visual y carga el panel la primera vez que se muestra.</summary>
    public PanelEmergenciasRed()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) => await CargarSiHaceFaltaAsync();
        DataContextChanged += async (_, _) => await CargarSiHaceFaltaAsync();
    }

    private async Task CargarSiHaceFaltaAsync()
    {
        if (DataContext is PanelEmergenciasRedViewModel vm && !vm.EstaCargado && !vm.EstaCargando && !vm.HayError)
        {
            await vm.CargarAsync(CancellationToken.None);
        }
    }
}
