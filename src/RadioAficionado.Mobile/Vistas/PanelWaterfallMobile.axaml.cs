using Avalonia;
using Avalonia.Controls;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Mobile.Controles;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Vistas;

/// <summary>Vista del espectro remoto: dibuja las lineas que llegan y sintoniza al tocar.</summary>
public partial class PanelWaterfallMobile : UserControl
{
    private PanelWaterfallMobileViewModel? _vm;

    /// <summary>Crea la vista.</summary>
    public PanelWaterfallMobile()
    {
        InitializeComponent();
        WaterfallMobileControl? espectro = this.FindControl<WaterfallMobileControl>("Espectro");
        if (espectro is not null)
        {
            espectro.Tocado += fraccion => _ = _vm?.SintonizarEnFraccionAsync(fraccion);
        }
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.LineaParaDibujar -= AlRecibirLinea;
        }

        _vm = DataContext as PanelWaterfallMobileViewModel;
        if (_vm is not null)
        {
            _vm.LineaParaDibujar += AlRecibirLinea;
        }
    }

    private void AlRecibirLinea(LineaEspectroRemotaDto linea) => this.FindControl<WaterfallMobileControl>("Espectro")?.PushLinea(linea);
}
