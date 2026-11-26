using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Interfaz.Temas;

/// <summary>
/// Adaptador de Avalonia del servicio de temas. Este fichero NO se compila en <c>RadioAficionado.Compartido</c>
/// (que no depende de Avalonia): lo enlazan Escritorio (Avalonia 11) y Movil (Avalonia 12), cada uno con su version.
/// Convierte los recursos de <see cref="ExportadorTemaAvalonia"/> en pinceles y colores de
/// <c>Application.Resources</c> (las vistas los leen con <c>{DynamicResource TemaFondo}</c>, de modo que el cambio
/// es en caliente) y fija la variante base de Fluent (clara u oscura) para que los controles estandar sigan al tema.
/// </summary>
public sealed class AplicadorTemaAvalonia : IAplicadorTema
{
    /// <inheritdoc />
    public void Aplicar(DefinicionTema tema)
    {
        ArgumentNullException.ThrowIfNull(tema);
        Application? aplicacion = Application.Current;
        if (aplicacion is null)
        {
            return;
        }

        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Invoke(() => Aplicar(tema));
            return;
        }

        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(tema);
        foreach (RecursoColorAvalonia recurso in recursos)
        {
            Color color = Color.Parse(recurso.Hex);
            aplicacion.Resources[recurso.ClaveBrush] = new SolidColorBrush(color);
            if (recurso.ClaveColor is not null)
            {
                aplicacion.Resources[recurso.ClaveColor] = color;
            }
        }

        // El acento de Fluent (seleccion, deslizadores, foco) sigue al acento del tema.
        aplicacion.Resources["SystemAccentColor"] = Color.Parse(tema.Valor(NombresToken.Acento));

        aplicacion.RequestedThemeVariant = tema.Esquema == EsquemaColor.Oscuro ? ThemeVariant.Dark : ThemeVariant.Light;
    }
}
