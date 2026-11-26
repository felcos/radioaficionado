using System.Globalization;
using System.Reflection;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Textos de las vistas de Escritorio (PRP i18n-web, Fase 7). Los datos viven en ficheros embebidos
/// <c>textos-escritorio-{idioma}.json</c> (clave a texto); el idioma se resuelve con el registro unico de
/// <see cref="IdiomasDisponibles"/> y su cadena de respaldo (idioma pedido, luego espanol). Una clave sin texto devuelve
/// la propia clave para que se vea.
/// </summary>
/// <remarks>
/// Se usa en AXAML como <c>{Binding [Esc_Guardar], Source={x:Static txt:TextosEscritorio.Instancia}}</c>: no depende del
/// <c>DataContext</c>, asi que funciona tambien dentro de plantillas de listas. Al cambiar el idioma se notifica el
/// indexador y todas las vistas se actualizan en caliente.
/// </remarks>
public sealed class TextosEscritorio : ObservableObject
{
    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> _tablas = new(Cargar);

    private IReadOnlyList<string> _cadena = IdiomasDisponibles.Registro.CadenaRespaldo(IdiomasDisponibles.CodigoPorDefecto);

    /// <summary>Instancia compartida por todas las vistas.</summary>
    public static TextosEscritorio Instancia { get; } = new();

    /// <summary>Idiomas con fichero de textos (por ahora es y en; el resto cae al espanol).</summary>
    public static IReadOnlyCollection<string> IdiomasConTextos => _tablas.Value.Keys.ToList();

    /// <summary>Idioma resuelto actualmente.</summary>
    public string Idioma => _cadena[0];

    /// <summary>Claves del idioma de referencia (espanol).</summary>
    public static IReadOnlyCollection<string> Claves => _tablas.Value[IdiomasDisponibles.CodigoPorDefecto].Keys.ToList();

    /// <summary>Texto de una clave en un idioma concreto (para pruebas de paridad), o null si no existe.</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="idioma">Codigo de idioma.</param>
    /// <returns>Texto o null.</returns>
    public static string? De(string clave, string idioma) =>
        _tablas.Value.TryGetValue(idioma, out IReadOnlyDictionary<string, string>? tabla) && tabla.TryGetValue(clave, out string? texto) ? texto : null;

    /// <summary>Texto de la clave en el idioma actual, con respaldo en espanol; si no existe, la propia clave.</summary>
    /// <param name="clave">Clave, por ejemplo <c>Esc_Guardar</c>.</param>
    /// <returns>Texto.</returns>
    public string this[string clave]
    {
        get
        {
            foreach (string codigo in _cadena)
            {
                if (_tablas.Value.TryGetValue(codigo, out IReadOnlyDictionary<string, string>? tabla) && tabla.TryGetValue(clave, out string? texto))
                {
                    return texto;
                }
            }

            return clave;
        }
    }

    /// <summary>Cambia el idioma en caliente (cualquier codigo no registrado usa espanol) y avisa a los enlaces.</summary>
    /// <param name="codigoIdioma">Codigo de idioma de la configuracion.</param>
    public void EstablecerIdioma(string? codigoIdioma)
    {
        _cadena = IdiomasDisponibles.Registro.CadenaRespaldo(codigoIdioma);
        OnPropertyChanged(nameof(Idioma));
        OnPropertyChanged("Item[]");
    }

    /// <summary>Texto con marcadores <c>{0}</c>, <c>{1}</c>... sustituidos.</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="argumentos">Valores.</param>
    /// <returns>Texto formateado.</returns>
    public string Formatear(string clave, params object[] argumentos)
    {
        string plantilla = this[clave];
        for (int i = 0; i < argumentos.Length; i++)
        {
            plantilla = plantilla.Replace("{" + i.ToString(CultureInfo.InvariantCulture) + "}",
                Convert.ToString(argumentos[i], CultureInfo.CurrentCulture) ?? string.Empty, StringComparison.Ordinal);
        }

        return plantilla;
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Cargar()
    {
        Dictionary<string, IReadOnlyDictionary<string, string>> resultado = new(StringComparer.Ordinal);
        Assembly ensamblado = typeof(TextosEscritorio).Assembly;
        foreach (string codigo in new[] { "es", "en" })
        {
            using Stream? flujo = ensamblado.GetManifestResourceStream($"RadioAficionado.Escritorio.Recursos.textos-escritorio-{codigo}.json");
            if (flujo is null)
            {
                continue;
            }

            Dictionary<string, string>? tabla = JsonSerializer.Deserialize<Dictionary<string, string>>(flujo);
            resultado[codigo] = tabla ?? new Dictionary<string, string>();
        }

        return resultado;
    }
}
