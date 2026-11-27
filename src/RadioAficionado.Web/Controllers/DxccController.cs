using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Servicios.Paridad;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Pagina de DXCC y premios (WAC, WAZ, WAS, VUCC). Sin sesion se calcula sobre el libro de demostracion; con sesion, sobre los
/// contactos propios. Nunca se mezclan.
/// </summary>
public sealed class DxccController(IServicioDatosWeb servicioDatos, IStringLocalizer<RecursoParidadWeb> textos) : ControladorParidadBase
{
    private readonly IServicioDatosWeb _servicioDatos = servicioDatos;
    private readonly IStringLocalizer<RecursoParidadWeb> _textos = textos;

    /// <summary>Muestra el progreso DXCC y de premios.</summary>
    /// <param name="demo">True para que un usuario con sesion vea la demostracion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista de DXCC y premios.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(bool demo = false, CancellationToken ct = default)
    {
        ResultadoDatosWeb datos = await _servicioDatos.ObtenerQsosAsync(User, demo, ct);
        string idioma = CultureInfo.CurrentUICulture.Name;

        DxccViewModel modelo = new() { Resumen = ConstructorResumenDxccWeb.Construir(datos.Qsos) };
        MarcarOrigen(modelo, datos.Origen, datos.Indicativo);

        modelo.GraficoBandas = GraficoWeb.Serializar(
            "bar",
            modelo.Resumen.PorBanda.Select(p => NombresRadio.Banda(p.Key.ToString(), idioma)).ToList(),
            new[] { new SerieGraficoWeb(_textos["Par_Dxcc_EntidadesPorBanda"].Value, modelo.Resumen.PorBanda.Select(p => (double)p.Value).ToList()) },
            paleta: true);

        modelo.GraficoContinentes = GraficoWeb.Serializar(
            "bar",
            modelo.Resumen.PorContinente.Select(c => NombresRadio.Continente(c.Continente, idioma)).ToList(),
            new[]
            {
                new SerieGraficoWeb(_textos["Par_Dxcc_Trabajadas"].Value, modelo.Resumen.PorContinente.Select(c => (double)c.Trabajadas).ToList()),
                new SerieGraficoWeb(_textos["Par_Dxcc_Pendientes"].Value, modelo.Resumen.PorContinente.Select(c => (double)(c.Total - c.Trabajadas)).ToList())
            },
            paleta: false,
            apilado: true);

        return View(modelo);
    }
}
