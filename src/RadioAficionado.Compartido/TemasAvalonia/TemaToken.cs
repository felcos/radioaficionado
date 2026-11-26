using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Interfaz.Temas;

/// <summary>
/// Propiedades adjuntas para enlazar un color de tema por NOMBRE desde un ViewModel
/// (por ejemplo <c>tema:TemaToken.PrimerPlano="{Binding ColorSfi}"</c> con el valor <c>"correcto"</c>).
/// El nombre se resuelve contra <c>Application.Resources</c> de forma observable, asi que el color sigue
/// al tema aunque cambie despues de enlazar (un convertidor dejaria el pincel viejo). Nombres validos:
/// los tokens de <see cref="NombresToken.Todos"/>, <c>serie-1</c> a <c>serie-8</c> y <c>wf-0</c> en adelante.
/// Este fichero se enlaza (no se copia) en Escritorio y Movil.
/// </summary>
public sealed class TemaToken : AvaloniaObject
{
    /// <summary>Opacidad del velo de fondo (<see cref="FondoVeloProperty"/>).</summary>
    public const double OpacidadVelo = 0.2;

    /// <summary>Token del color del texto o primer plano.</summary>
    public static readonly AttachedProperty<string?> PrimerPlanoProperty =
        AvaloniaProperty.RegisterAttached<TemaToken, Control, string?>("PrimerPlano");

    /// <summary>Token del color de fondo.</summary>
    public static readonly AttachedProperty<string?> FondoProperty =
        AvaloniaProperty.RegisterAttached<TemaToken, Control, string?>("Fondo");

    /// <summary>Token del color de fondo con velo (el color al 20 % de opacidad).</summary>
    public static readonly AttachedProperty<string?> FondoVeloProperty =
        AvaloniaProperty.RegisterAttached<TemaToken, Control, string?>("FondoVelo");

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, Dictionary<string, IDisposable>> _suscripciones = new();

    static TemaToken()
    {
        PrimerPlanoProperty.Changed.Subscribe(new Observador("PrimerPlano", false));
        FondoProperty.Changed.Subscribe(new Observador("Fondo", false));
        FondoVeloProperty.Changed.Subscribe(new Observador("Fondo", true));
    }

    private TemaToken()
    {
    }

    private sealed class Observador(string destino, bool velo) : IObserver<AvaloniaPropertyChangedEventArgs<string?>>
    {
        public void OnNext(AvaloniaPropertyChangedEventArgs<string?> argumentos)
        {
            AlCambiar(argumentos.Sender, destino, argumentos.NewValue.GetValueOrDefault(), velo);
        }

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }

    /// <summary>Lee el token de primer plano.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Token o null.</returns>
    public static string? GetPrimerPlano(Control control) => control.GetValue(PrimerPlanoProperty);

    /// <summary>Fija el token de primer plano.</summary>
    /// <param name="control">Control.</param>
    /// <param name="valor">Token.</param>
    public static void SetPrimerPlano(Control control, string? valor) => control.SetValue(PrimerPlanoProperty, valor);

    /// <summary>Lee el token de fondo.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Token o null.</returns>
    public static string? GetFondo(Control control) => control.GetValue(FondoProperty);

    /// <summary>Fija el token de fondo.</summary>
    /// <param name="control">Control.</param>
    /// <param name="valor">Token.</param>
    public static void SetFondo(Control control, string? valor) => control.SetValue(FondoProperty, valor);

    /// <summary>Lee el token de fondo con velo.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Token o null.</returns>
    public static string? GetFondoVelo(Control control) => control.GetValue(FondoVeloProperty);

    /// <summary>Fija el token de fondo con velo.</summary>
    /// <param name="control">Control.</param>
    /// <param name="valor">Token.</param>
    public static void SetFondoVelo(Control control, string? valor) => control.SetValue(FondoVeloProperty, valor);

    private static void AlCambiar(AvaloniaObject emisor, string destino, string? token, bool velo)
    {
        if (emisor is not Control control)
        {
            return;
        }

        Dictionary<string, IDisposable> propias = _suscripciones.GetOrCreateValue(control);
        string clave = destino + (velo ? "-velo" : string.Empty);
        if (propias.Remove(clave, out IDisposable? anterior))
        {
            anterior.Dispose();
        }

        string? recurso = ExportadorTemaAvalonia.ClaveRecurso(token);
        AvaloniaProperty? propiedad = destino == "PrimerPlano" ? PropiedadPrimerPlano(control) : PropiedadFondo(control);
        if (recurso is null || propiedad is null)
        {
            return;
        }

        Func<object?, object?>? conversor = velo
            ? valor => valor is ISolidColorBrush pincel ? new SolidColorBrush(pincel.Color, OpacidadVelo) : valor
            : null;
        IObservable<object?> observable = control.GetResourceObservable(recurso, conversor);
        propias[clave] = control.Bind(propiedad, observable);
    }

    private static AvaloniaProperty? PropiedadPrimerPlano(Control control)
    {
        return control switch
        {
            TextBlock => TextBlock.ForegroundProperty,
            TemplatedControl => TemplatedControl.ForegroundProperty,
            _ => null
        };
    }

    private static AvaloniaProperty? PropiedadFondo(Control control)
    {
        return control switch
        {
            Border => Border.BackgroundProperty,
            Panel => Panel.BackgroundProperty,
            TemplatedControl => TemplatedControl.BackgroundProperty,
            _ => null
        };
    }
}
