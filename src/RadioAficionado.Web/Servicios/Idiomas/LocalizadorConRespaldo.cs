using System.Globalization;
using Microsoft.Extensions.Localization;
using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Web.Servicios.Idiomas;

/// <summary>
/// Opciones de depuracion de idioma (solo desarrollo): mostrar claves o pseudo-localizar.
/// </summary>
/// <param name="ClavesVisibles">Muestra la clave en lugar del texto (para ver que falta).</param>
/// <param name="Pseudo">Pseudo-localiza el texto (alargado y acentuado) para detectar desbordes y literales fijos.</param>
public sealed record OpcionesDepuracionIdioma(bool ClavesVisibles, bool Pseudo);

/// <summary>
/// Fabrica de localizadores con respaldo al idioma por defecto: si un idioma no tiene la clave (o el idioma no
/// tiene fichero de textos), se devuelve el texto en espanol; nunca se muestra una clave tecnica al usuario.
/// </summary>
public sealed class FabricaLocalizadorConRespaldo : IStringLocalizerFactory
{
    private readonly IStringLocalizerFactory _interna;
    private readonly RegistroIdiomas _registro;
    private readonly OpcionesDepuracionIdioma _depuracion;
    private readonly ILogger<FabricaLocalizadorConRespaldo> _logger;

    /// <summary>
    /// Crea la fabrica.
    /// </summary>
    /// <param name="interna">Fabrica estandar de recursos.</param>
    /// <param name="registro">Registro de idiomas.</param>
    /// <param name="depuracion">Opciones de depuracion.</param>
    /// <param name="logger">Registro de desarrollo de traducciones que faltan.</param>
    public FabricaLocalizadorConRespaldo(IStringLocalizerFactory interna, RegistroIdiomas registro,
        OpcionesDepuracionIdioma depuracion, ILogger<FabricaLocalizadorConRespaldo> logger)
    {
        _interna = interna ?? throw new ArgumentNullException(nameof(interna));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _depuracion = depuracion ?? throw new ArgumentNullException(nameof(depuracion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public IStringLocalizer Create(Type resourceSource)
    {
        return new LocalizadorConRespaldo(_interna.Create(resourceSource), _registro, _depuracion, _logger);
    }

    /// <inheritdoc />
    public IStringLocalizer Create(string baseName, string location)
    {
        return new LocalizadorConRespaldo(_interna.Create(baseName, location), _registro, _depuracion, _logger);
    }
}

/// <summary>
/// Localizador con respaldo: pide el texto al idioma activo y, si falta, al idioma por defecto. Registra la
/// falta en el log de desarrollo.
/// </summary>
public sealed class LocalizadorConRespaldo : IStringLocalizer
{
    private readonly IStringLocalizer _interno;
    private readonly RegistroIdiomas _registro;
    private readonly OpcionesDepuracionIdioma _depuracion;
    private readonly ILogger _logger;

    /// <summary>
    /// Crea el localizador.
    /// </summary>
    /// <param name="interno">Localizador estandar.</param>
    /// <param name="registro">Registro de idiomas.</param>
    /// <param name="depuracion">Opciones de depuracion.</param>
    /// <param name="logger">Log de desarrollo.</param>
    public LocalizadorConRespaldo(IStringLocalizer interno, RegistroIdiomas registro,
        OpcionesDepuracionIdioma depuracion, ILogger logger)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _depuracion = depuracion ?? throw new ArgumentNullException(nameof(depuracion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public LocalizedString this[string name] => Resolver(name, null);

    /// <inheritdoc />
    public LocalizedString this[string name, params object[] arguments] => Resolver(name, arguments);

    /// <inheritdoc />
    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
    {
        return _interno.GetAllStrings(includeParentCultures);
    }

    private LocalizedString Resolver(string clave, object[]? argumentos)
    {
        if (_depuracion.ClavesVisibles)
        {
            return new LocalizedString(clave, clave, resourceNotFound: false);
        }

        string? texto = Buscar(clave);
        bool encontrado = texto is not null;
        if (!encontrado)
        {
            // Ultimo extremo (error de desarrollo, lo detecta el test de paridad): se devuelve la clave.
            texto = clave;
        }

        if (_depuracion.Pseudo)
        {
            texto = PseudoLocalizador.Transformar(texto);
        }

        if (argumentos is { Length: > 0 })
        {
            texto = string.Format(CultureInfo.CurrentCulture, texto!, argumentos);
        }

        return new LocalizedString(clave, texto!, resourceNotFound: !encontrado);
    }

    private string? Buscar(string clave)
    {
        LocalizedString propio = _interno[clave];
        if (!propio.ResourceNotFound && !string.IsNullOrWhiteSpace(propio.Value))
        {
            return propio.Value;
        }

        string actual = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (actual != _registro.CodigoPorDefecto)
        {
            _logger.LogDebug("Falta la traduccion de '{Clave}' en '{Idioma}'; se usa el idioma por defecto.", clave, actual);
        }

        CultureInfo anterior = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(_registro.CodigoPorDefecto);
            LocalizedString respaldo = _interno[clave];
            return respaldo.ResourceNotFound || string.IsNullOrWhiteSpace(respaldo.Value) ? null : respaldo.Value;
        }
        finally
        {
            CultureInfo.CurrentUICulture = anterior;
        }
    }
}
