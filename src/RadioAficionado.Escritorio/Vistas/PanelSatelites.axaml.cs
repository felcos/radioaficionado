using Avalonia.Controls;

namespace RadioAficionado.Escritorio.Vistas;

/// <summary>
/// Vista del panel de satélites amateur con tracking y predicción de pasos.
/// </summary>
public partial class PanelSatelites : UserControl
{
    /// <summary>
    /// Inicializa el control del panel de satélites.
    /// </summary>
    public PanelSatelites()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (DataContext as ViewModels.PanelSatelitesViewModel)?.IniciarSondeo();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        (DataContext as ViewModels.PanelSatelitesViewModel)?.DetenerSondeo();
        base.OnDetachedFromVisualTree(e);
    }
}
