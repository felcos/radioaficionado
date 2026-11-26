using Avalonia.Controls;
using Avalonia.Interactivity;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Vistas;

/// <summary>Vista de las decodificaciones remotas: filtros, exportacion, sintonizar y abrir la ficha del indicativo.</summary>
public partial class PanelDecodificacionesMobile : UserControl
{
    /// <summary>Crea la vista.</summary>
    public PanelDecodificacionesMobile()
    {
        InitializeComponent();
    }

    private void AlSintonizar(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: FilaDecodificacion fila } && DataContext is PanelDecodificacionesMobileViewModel vm)
        {
            _ = vm.SintonizarAsync(fila);
        }
    }

    private void AlAbrirFicha(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: FilaDecodificacion fila } && DataContext is PanelDecodificacionesMobileViewModel { ServidorSesion: Uri servidor })
        {
            Uri? ficha = PanelDecodificacionesMobileViewModel.FichaUrl(servidor, fila);
            if (ficha is not null)
            {
                TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(ficha);
            }
        }
    }
}
