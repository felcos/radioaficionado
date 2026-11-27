using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Servicios.Paridad;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Pagina de pases previstos de satelites de radioaficion. Con sesion usa el localizador del perfil; sin sesion, una ubicacion de
/// demostracion. El calculo es el de la app (SGP4); con el servidor sin elementos orbitales se muestra un estado de error.
/// </summary>
public sealed class SatelitesController(IServicioSatelitesWeb servicio, IStringLocalizer<RecursoParidadWeb> textos) : ControladorParidadBase
{
    /// <summary>Tiempo maximo del calculo de pases (descarga de elementos orbitales incluida).</summary>
    public static readonly TimeSpan TiempoMaximoCalculo = TimeSpan.FromSeconds(25);

    private readonly IServicioSatelitesWeb _servicio = servicio;
    private readonly IStringLocalizer<RecursoParidadWeb> _textos = textos;

    /// <summary>Muestra los pases de las proximas 24 horas.</summary>
    /// <param name="demo">True para que un usuario con sesion vea la ubicacion de demostracion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista de pases.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(bool demo = false, CancellationToken ct = default)
    {
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TiempoMaximoCalculo);

        ResultadoSatelitesWeb resultado;
        try
        {
            resultado = await _servicio.ObtenerPasesAsync(User, demo, limite.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            resultado = new ResultadoSatelitesWeb(
                demo || User.Identity?.IsAuthenticated != true ? OrigenDatosWeb.Demo : OrigenDatosWeb.Propios,
                EstadoSatelitesWeb.Error,
                Array.Empty<PaseWeb>(),
                null,
                null,
                null,
                ServicioSatelitesWeb.HorasPrediccion);
        }

        SatelitesPasesViewModel modelo = new() { Resultado = resultado };
        MarcarOrigen(modelo, resultado.Origen, null);

        modelo.GraficoElevacion = GraficoWeb.Serializar(
            "bar",
            resultado.Pases.Select(p => $"{p.Satelite} {p.AosUtc:HH:mm}").ToList(),
            new[] { new SerieGraficoWeb(_textos["Par_Sat_ElevacionMaxima"].Value, resultado.Pases.Select(p => p.ElevacionMaxima).ToList()) },
            paleta: false);

        return View(modelo);
    }
}
