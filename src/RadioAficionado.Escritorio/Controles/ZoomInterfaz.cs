using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Escritorio.Controles;

/// <summary>
/// Escala de la interfaz del Escritorio (tamano de texto de 100 a 200 % y tamano propio del tema proyector). Envuelve el contenido de cada ventana en un
/// <see cref="LayoutTransformControl"/>: la escala afecta al diseno (el contenido se redistribuye en el espacio que queda), de modo que tambien escala
/// los textos con tamano fijo. La regla del factor vive en <see cref="EscalaInterfaz"/> (Compartido).
/// </summary>
public static class ZoomInterfaz
{
    /// <summary>Nombre del contenedor de escala que se anade a cada ventana.</summary>
    public const string NombreContenedor = "RaZoom";

    private static int _porcentajeTexto = PreferenciasApariencia.TamanoTextoMinimo;
    private static double _escalaTema = 1.0;

    /// <summary>Factor de escala vigente.</summary>
    public static double FactorActual => EscalaInterfaz.Factor(_porcentajeTexto, _escalaTema);

    /// <summary>
    /// Fija el tamano de texto elegido por el usuario y lo aplica a las ventanas abiertas.
    /// </summary>
    /// <param name="porcentaje">Tamano de texto (100 a 200).</param>
    public static void EstablecerTexto(int porcentaje)
    {
        _porcentajeTexto = porcentaje;
        AplicarATodas();
    }

    /// <summary>
    /// Fija la escala propia del tema activo y la aplica a las ventanas abiertas.
    /// </summary>
    /// <param name="escalaTema">Escala del tema (1 = normal).</param>
    public static void EstablecerEscalaDeTema(double escalaTema)
    {
        _escalaTema = escalaTema;
        AplicarATodas();
    }

    /// <summary>
    /// Registra una ventana para que siga la escala (llamar al crearla). Aplica el factor vigente.
    /// </summary>
    /// <param name="ventana">Ventana a escalar.</param>
    public static void Registrar(Window ventana)
    {
        ArgumentNullException.ThrowIfNull(ventana);
        Aplicar(ventana, FactorActual);
    }

    private static void AplicarATodas()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(AplicarATodas);
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime escritorio)
        {
            foreach (Window ventana in escritorio.Windows)
            {
                Aplicar(ventana, FactorActual);
            }
        }
    }

    private static void Aplicar(Window ventana, double factor)
    {
        if (ventana.Content is LayoutTransformControl contenedor && contenedor.Name == NombreContenedor)
        {
            contenedor.LayoutTransform = new ScaleTransform(factor, factor);
            return;
        }

        if (Math.Abs(factor - 1.0) < 0.001 || ventana.Content is not Control contenido)
        {
            return;
        }

        ventana.Content = null;
        LayoutTransformControl nuevo = new()
        {
            Name = NombreContenedor,
            LayoutTransform = new ScaleTransform(factor, factor),
            Child = contenido
        };
        ventana.Content = nuevo;
    }
}
