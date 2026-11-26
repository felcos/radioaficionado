using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Escritorio.Controles;

/// <summary>
/// Estado de pantalla comun (Art. 12): vacio con explicacion y accion, carga sin saltos de diseno (altura minima fija) y error con causa y boton de
/// reintento. Usa solo recursos del tema, comunica el estado tambien con icono y texto (nunca solo por color) y anuncia los cambios al lector de pantalla.
/// La tabla de estados (clase de estilo, icono, urgencia) vive en <see cref="DescriptorEstadoPantalla"/> (Compartido).
/// </summary>
public partial class ControlEstado : UserControl
{
    /// <summary>Estado que se muestra.</summary>
    public static readonly StyledProperty<EstadoPantalla> EstadoProperty =
        AvaloniaProperty.Register<ControlEstado, EstadoPantalla>(nameof(Estado), EstadoPantalla.Vacio);

    /// <summary>Titulo del estado.</summary>
    public static readonly StyledProperty<string?> TituloEstadoProperty =
        AvaloniaProperty.Register<ControlEstado, string?>(nameof(TituloEstado));

    /// <summary>Mensaje o causa.</summary>
    public static readonly StyledProperty<string?> MensajeEstadoProperty =
        AvaloniaProperty.Register<ControlEstado, string?>(nameof(MensajeEstado));

    /// <summary>Texto del boton de accion (reintentar, crear...). Vacio = sin boton.</summary>
    public static readonly StyledProperty<string?> TextoAccionProperty =
        AvaloniaProperty.Register<ControlEstado, string?>(nameof(TextoAccion));

    /// <summary>Comando del boton de accion.</summary>
    public static readonly StyledProperty<ICommand?> AccionProperty =
        AvaloniaProperty.Register<ControlEstado, ICommand?>(nameof(Accion));

    /// <summary>
    /// Crea el control.
    /// </summary>
    public ControlEstado()
    {
        AvaloniaXamlLoader.Load(this);
        Actualizar();
    }

    /// <summary>Estado que se muestra.</summary>
    public EstadoPantalla Estado
    {
        get => GetValue(EstadoProperty);
        set => SetValue(EstadoProperty, value);
    }

    /// <summary>Titulo del estado.</summary>
    public string? TituloEstado
    {
        get => GetValue(TituloEstadoProperty);
        set => SetValue(TituloEstadoProperty, value);
    }

    /// <summary>Mensaje o causa.</summary>
    public string? MensajeEstado
    {
        get => GetValue(MensajeEstadoProperty);
        set => SetValue(MensajeEstadoProperty, value);
    }

    /// <summary>Texto del boton de accion.</summary>
    public string? TextoAccion
    {
        get => GetValue(TextoAccionProperty);
        set => SetValue(TextoAccionProperty, value);
    }

    /// <summary>Comando del boton de accion.</summary>
    public ICommand? Accion
    {
        get => GetValue(AccionProperty);
        set => SetValue(AccionProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs cambio)
    {
        base.OnPropertyChanged(cambio);
        if (cambio.Property == EstadoProperty || cambio.Property == TituloEstadoProperty || cambio.Property == MensajeEstadoProperty
            || cambio.Property == TextoAccionProperty || cambio.Property == AccionProperty)
        {
            Actualizar();
        }
    }

    private void Actualizar()
    {
        TextBlock? icono = this.FindControl<TextBlock>("Icono");
        TextBlock? titulo = this.FindControl<TextBlock>("Titulo");
        TextBlock? mensaje = this.FindControl<TextBlock>("Mensaje");
        ProgressBar? progreso = this.FindControl<ProgressBar>("Progreso");
        Button? boton = this.FindControl<Button>("BotonAccion");
        if (icono is null || titulo is null || mensaje is null || progreso is null || boton is null)
        {
            return;
        }

        DescriptorEstadoPantalla descriptor = DescriptorEstadoPantalla.De(Estado);
        foreach (DescriptorEstadoPantalla otro in DescriptorEstadoPantalla.Todos)
        {
            Classes.Set(otro.ClaseEstilo, otro.Estado == Estado);
        }

        icono.Text = descriptor.Icono;
        titulo.Text = TituloEstado;
        titulo.IsVisible = !string.IsNullOrWhiteSpace(TituloEstado);
        mensaje.Text = MensajeEstado;
        mensaje.IsVisible = !string.IsNullOrWhiteSpace(MensajeEstado);
        progreso.IsVisible = Estado == EstadoPantalla.Carga;
        boton.IsVisible = !string.IsNullOrWhiteSpace(TextoAccion) && Accion is not null && Estado != EstadoPantalla.Carga;
        boton.Content = TextoAccion;
        boton.Command = Accion;
        AutomationProperties.SetName(boton, string.IsNullOrWhiteSpace(TextoAccion) ? "Acción" : TextoAccion);

        // Lector de pantalla: el error se anuncia de inmediato; el resto de forma educada. El nombre une titulo y mensaje.
        AutomationProperties.SetLiveSetting(this, descriptor.Urgente ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        string nombre = string.IsNullOrWhiteSpace(MensajeEstado) ? (TituloEstado ?? string.Empty) : $"{TituloEstado}. {MensajeEstado}";
        AutomationProperties.SetName(this, nombre);
    }
}
