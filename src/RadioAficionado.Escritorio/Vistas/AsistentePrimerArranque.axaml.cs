using Avalonia.Controls;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Vistas;

/// <summary>
/// Ventana del asistente de primer arranque. Se cierra sola cuando el ViewModel indica que ha terminado.
/// </summary>
public partial class AsistentePrimerArranque : Window
{
    /// <summary>Inicializa el componente visual del asistente.</summary>
    public AsistentePrimerArranque()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is AsistentePrimerArranqueViewModel vm)
            {
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(AsistentePrimerArranqueViewModel.Terminado) && vm.Terminado)
                    {
                        Close();
                    }
                };
            }
        };
    }
}
