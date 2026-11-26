using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Resources;

namespace RadioAficionado.Web.Servicios.Idiomas;

/// <summary>
/// Registro de la localizacion de la Web publica: recursos por idioma con respaldo al espanol, validaciones
/// traducidas, deteccion por cookie y navegador, y correccion de cookies con un idioma no soportado.
/// </summary>
public static class ConfiguracionIdiomasWeb
{
    /// <summary>
    /// Registra localizacion (sin <c>ResourcesPath</c>: el marcador <see cref="RecursoWeb"/> ya vive en la carpeta
    /// <c>Resources</c> y su nombre coincide con el recurso incrustado), validaciones y mensajes de enlace de
    /// modelo traducidos.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="esDesarrollo">Si es entorno de desarrollo (habilita los modos de depuracion de idioma).</param>
    /// <param name="configuracion">Configuracion (claves <c>Idiomas:ClavesVisibles</c> e <c>Idiomas:Pseudo</c>).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarLocalizacionWeb(this IServiceCollection servicios, bool esDesarrollo, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        servicios.AddLocalization();
        servicios.RemoveAll<IStringLocalizerFactory>();
        servicios.TryAddSingleton<ResourceManagerStringLocalizerFactory>();
        servicios.AddSingleton(new OpcionesDepuracionIdioma(
            esDesarrollo && configuracion.GetValue<bool>("Idiomas:ClavesVisibles"),
            esDesarrollo && configuracion.GetValue<bool>("Idiomas:Pseudo")));
        servicios.AddSingleton(IdiomasDisponibles.Registro);
        servicios.AddSingleton<IStringLocalizerFactory>(proveedor => new FabricaLocalizadorConRespaldo(
            proveedor.GetRequiredService<ResourceManagerStringLocalizerFactory>(),
            proveedor.GetRequiredService<RegistroIdiomas>(),
            proveedor.GetRequiredService<OpcionesDepuracionIdioma>(),
            proveedor.GetRequiredService<ILogger<FabricaLocalizadorConRespaldo>>()));

        // Mensajes del enlace de modelo ("The value 'x' is not valid"): traducidos con las mismas claves.
        servicios.AddOptions<MvcOptions>().Configure<IStringLocalizerFactory>((opciones, fabrica) =>
        {
            IStringLocalizer l = fabrica.Create(typeof(RecursoWeb));
            Microsoft.AspNetCore.Mvc.ModelBinding.Metadata.DefaultModelBindingMessageProvider proveedor = opciones.ModelBindingMessageProvider;
            proveedor.SetValueMustNotBeNullAccessor(_ => l["Val_ValorObligatorio"].Value);
            proveedor.SetMissingBindRequiredValueAccessor(nombre => string.Format(System.Globalization.CultureInfo.CurrentCulture, l["Val_FaltaValor"].Value, nombre));
            proveedor.SetAttemptedValueIsInvalidAccessor((valor, nombre) => string.Format(System.Globalization.CultureInfo.CurrentCulture, l["Val_ValorNoValido"].Value, valor, nombre));
            proveedor.SetUnknownValueIsInvalidAccessor(nombre => string.Format(System.Globalization.CultureInfo.CurrentCulture, l["Val_ValorNoValidoCampo"].Value, nombre));
            proveedor.SetValueIsInvalidAccessor(valor => string.Format(System.Globalization.CultureInfo.CurrentCulture, l["Val_ValorNoValidoSolo"].Value, valor));
            proveedor.SetValueMustBeANumberAccessor(nombre => string.Format(System.Globalization.CultureInfo.CurrentCulture, l["Val_DebeSerNumero"].Value, nombre));
            proveedor.SetNonPropertyValueMustBeANumberAccessor(() => l["Val_DebeSerNumeroSimple"].Value);
        });

        return servicios;
    }

    /// <summary>
    /// Anade la localizacion de MVC con los textos de validacion de <c>DataAnnotations</c> tomados de
    /// <see cref="RecursoWeb"/>. En los atributos, el <c>ErrorMessage</c> es la clave de recurso (el propio texto
    /// en espanol): si falta la traduccion, sale el espanol.
    /// </summary>
    /// <param name="constructor">Constructor de MVC.</param>
    /// <returns>El mismo constructor.</returns>
    public static IMvcBuilder AgregarLocalizacionDeVistas(this IMvcBuilder constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        return constructor
            .AddViewLocalization()
            .AddDataAnnotationsLocalization(opciones =>
            {
                opciones.DataAnnotationLocalizerProvider = (_, fabrica) => fabrica.Create(typeof(RecursoWeb));
            });
    }

    /// <summary>
    /// Configura la deteccion de idioma: cookie estandar y, si no hay, cabecera del navegador (solo idiomas
    /// visibles); sin ninguno, espanol. Una cookie con un idioma no soportado se corrige a espanol.
    /// </summary>
    /// <param name="aplicacion">Aplicacion web.</param>
    /// <returns>La misma aplicacion.</returns>
    public static WebApplication UsarLocalizacionWeb(this WebApplication aplicacion)
    {
        ArgumentNullException.ThrowIfNull(aplicacion);
        RegistroIdiomas registro = aplicacion.Services.GetRequiredService<RegistroIdiomas>();

        RequestLocalizationOptions opciones = new()
        {
            DefaultRequestCulture = new RequestCulture(registro.CodigoPorDefecto),
            SupportedCultures = registro.Culturas.ToList(),
            SupportedUICultures = registro.Culturas.ToList()
        };

        opciones.RequestCultureProviders.Clear();
        opciones.RequestCultureProviders.Add(new CookieRequestCultureProvider { CookieName = IdiomasDisponibles.NombreCookie });
        opciones.RequestCultureProviders.Add(new CustomRequestCultureProvider(contexto =>
        {
            string elegido = registro.ElegirDeCabecera(contexto.Request.Headers.AcceptLanguage.ToString());
            return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(elegido));
        }));

        // Cookie con un idioma no soportado: se usa espanol (la peticion sigue en 200) y se corrige la cookie.
        aplicacion.Use(async (contexto, siguiente) =>
        {
            string? bruto = contexto.Request.Cookies[IdiomasDisponibles.NombreCookie];
            if (!string.IsNullOrEmpty(bruto))
            {
                ProviderCultureResult? parseada = CookieRequestCultureProvider.ParseCookieValue(bruto);
                string? pedido = parseada?.UICultures.FirstOrDefault().Value ?? parseada?.Cultures.FirstOrDefault().Value;
                if (!registro.Soporta(pedido))
                {
                    CookieIdioma.Escribir(contexto.Response, registro.CodigoPorDefecto, contexto.Request.IsHttps);
                }
            }

            await siguiente();
        });

        aplicacion.UseRequestLocalization(opciones);
        return aplicacion;
    }
}

/// <summary>
/// Lee y escribe la cookie de idioma estandar de ASP.NET (<c>c=es|uic=es</c>).
/// </summary>
public static class CookieIdioma
{
    /// <summary>
    /// Escribe la cookie de idioma (365 dias). No contiene datos sensibles.
    /// </summary>
    /// <param name="respuesta">Respuesta HTTP.</param>
    /// <param name="codigo">Codigo de idioma ya validado.</param>
    /// <param name="https">Si la peticion es HTTPS (la cookie se marca Secure).</param>
    public static void Escribir(HttpResponse respuesta, string codigo, bool https)
    {
        ArgumentNullException.ThrowIfNull(respuesta);
        respuesta.Cookies.Append(
            IdiomasDisponibles.NombreCookie,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(codigo)),
            new CookieOptions
            {
                Path = "/",
                MaxAge = TimeSpan.FromDays(365),
                SameSite = SameSiteMode.Lax,
                Secure = https,
                HttpOnly = true,
                IsEssential = true
            });
    }

    /// <summary>
    /// Devuelve el idioma de la cookie si esta registrado; null si no hay cookie o no es valido.
    /// </summary>
    /// <param name="peticion">Peticion HTTP.</param>
    /// <param name="registro">Registro de idiomas.</param>
    /// <returns>Codigo registrado o null.</returns>
    public static string? Leer(HttpRequest peticion, RegistroIdiomas registro)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        ArgumentNullException.ThrowIfNull(registro);
        string? bruto = peticion.Cookies[IdiomasDisponibles.NombreCookie];
        if (string.IsNullOrEmpty(bruto))
        {
            return null;
        }

        ProviderCultureResult? parseada = CookieRequestCultureProvider.ParseCookieValue(bruto);
        string? pedido = parseada?.UICultures.FirstOrDefault().Value ?? parseada?.Cultures.FirstOrDefault().Value;
        return registro.Soporta(pedido) ? registro.Resolver(pedido) : null;
    }
}
