using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Interfaz.Temas;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.Controles;

/// <summary>
/// Waterfall del movil dibujado en un mapa de bits escribible de Avalonia (sin dependencias nuevas). Los colores salen de las paradas
/// <c>TemaWaterfall0..8</c> del tema activo y se recalculan en caliente al cambiar de tema. Un toque informa de la posicion
/// horizontal normalizada para sintonizar.
/// </summary>
public sealed class WaterfallMobileControl : Control
{
    /// <summary>Filas del historial que se dibujan.</summary>
    public const int Filas = 160;

    /// <summary>Ancho maximo del mapa de bits en pixeles (cada pixel agrupa varios bins si hace falta).</summary>
    public const int AnchoMaximo = 512;

    private readonly List<IDisposable> _suscripciones = new();
    private WriteableBitmap? _bitmap;
    private int[] _pixeles = Array.Empty<int>();
    private int _ancho;
    private uint[]? _paleta;
    private long _frecuenciaMinHz;
    private double _resolucionHz;
    private int _bins;

    /// <summary>Se produce al tocar el espectro, con la posicion horizontal normalizada (0 a 1).</summary>
    public event Action<double>? Tocado;

    /// <summary>Anade una linea de espectro en la parte superior y desplaza el historial.</summary>
    /// <param name="linea">Linea recibida.</param>
    public void PushLinea(LineaEspectroRemotaDto linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        byte[] datos = linea.MagnitudesComprimidas ?? Array.Empty<byte>();
        if (datos.Length == 0)
        {
            return;
        }

        int ancho = Math.Min(AnchoMaximo, datos.Length);
        if (ancho != _ancho || _bitmap is null)
        {
            _ancho = ancho;
            _pixeles = new int[ancho * Filas];
            _bitmap = new WriteableBitmap(new PixelSize(ancho, Filas), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }

        _paleta ??= ConstruirPaleta();
        _frecuenciaMinHz = linea.FrecuenciaMinHz;
        _resolucionHz = linea.ResolucionHz;
        _bins = datos.Length;

        Array.Copy(_pixeles, 0, _pixeles, ancho, ancho * (Filas - 1));
        for (int x = 0; x < ancho; x++)
        {
            int inicio = x * datos.Length / ancho;
            int fin = Math.Max(inicio + 1, (x + 1) * datos.Length / ancho);
            byte maximo = 0;
            for (int i = inicio; i < fin && i < datos.Length; i++)
            {
                maximo = Math.Max(maximo, datos[i]);
            }

            _pixeles[x] = unchecked((int)_paleta[maximo]);
        }

        using (ILockedFramebuffer fb = _bitmap.Lock())
        {
            for (int fila = 0; fila < Filas; fila++)
            {
                Marshal.Copy(_pixeles, fila * ancho, fb.Address + (fila * fb.RowBytes), ancho);
            }
        }

        InvalidateVisual();
    }

    /// <summary>Borra el historial (por ejemplo al perder la conexion).</summary>
    public void Limpiar()
    {
        Array.Clear(_pixeles);
        _bitmap = null;
        _ancho = 0;
        InvalidateVisual();
    }

    private uint[] ConstruirPaleta()
    {
        List<uint> paradas = new();
        for (int i = 0; i < PaletaDatos.MaximoParadasWaterfall; i++)
        {
            if (this.TryFindResource(ExportadorTemaAvalonia.ClaveWaterfall(i), ActualThemeVariant, out object? recurso) && recurso is ISolidColorBrush pincel)
            {
                Color c = pincel.Color;
                paradas.Add(((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B);
            }
            else
            {
                break;
            }
        }

        return PaletaWaterfall.Construir(paradas);
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        for (int i = 0; i < PaletaDatos.MaximoParadasWaterfall; i++)
        {
            _suscripciones.Add(this.GetResourceObservable(ExportadorTemaAvalonia.ClaveWaterfall(i)).Subscribe(new ObservadorRecurso(this)));
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        foreach (IDisposable s in _suscripciones)
        {
            s.Dispose();
        }

        _suscripciones.Clear();
    }

    private void TemaCambiado()
    {
        _paleta = null;
        InvalidateVisual();
    }

    private sealed class ObservadorRecurso(WaterfallMobileControl control) : IObserver<object?>
    {
        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(object? value) => control.TemaCambiado();
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        Rect area = new(Bounds.Size);
        if (_bitmap is not null)
        {
            context.DrawImage(_bitmap, new Rect(0, 0, _ancho, Filas), area);
        }

        if (_bins > 0 && this.TryFindResource("TemaTextoTenue", ActualThemeVariant, out object? recurso) && recurso is IBrush pincel)
        {
            for (int marca = 0; marca <= 4; marca++)
            {
                double fraccion = marca / 4.0;
                long hz = PaletaWaterfall.FrecuenciaDeFraccion(fraccion, _frecuenciaMinHz, _resolucionHz, _bins);
                FormattedText texto = new(
                    (hz / 1_000_000.0).ToString("0.000", CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, pincel);
                double x = Math.Clamp((fraccion * Bounds.Width) - (texto.Width / 2), 0, Math.Max(0, Bounds.Width - texto.Width));
                context.DrawText(texto, new Point(x, Bounds.Height - texto.Height - 2));
            }
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Bounds.Width > 0)
        {
            Tocado?.Invoke(Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0.0, 1.0));
        }
    }
}
