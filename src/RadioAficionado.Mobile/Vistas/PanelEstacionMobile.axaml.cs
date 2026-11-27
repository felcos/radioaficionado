using Avalonia.Controls;
using Avalonia;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Vistas;

/// <summary>Vista de la estacion compartida: invitacion, estaciones, turno y radio en vivo de solo lectura.</summary>
public partial class PanelEstacionMobile : UserControl
{
    /// <summary>Crea la vista.</summary>
    public PanelEstacionMobile()
    {
        InitializeComponent();
    }

    /// <summary>Al mostrarse la pantalla se actualiza el turno y empieza el refresco automatico.</summary>
    /// <param name="e">Datos del evento.</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is PanelEstacionMobileViewModel panel)
        {
            panel.IniciarRefresco();
            _ = panel.RefrescarTurnoSilenciosoAsync();
        }
    }

    /// <summary>Al ocultarse la pantalla se detiene el refresco (sin gastar datos ni bateria en segundo plano).</summary>
    /// <param name="e">Datos del evento.</param>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is PanelEstacionMobileViewModel panel)
        {
            panel.DetenerRefresco();
        }

        base.OnDetachedFromVisualTree(e);
    }
}
