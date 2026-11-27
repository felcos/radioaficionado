using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Paridad;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Pagina de activaciones POTA, SOTA, WWFF e IOTA. Sin sesion se ven activaciones de demostracion; con sesion, las propias
/// (las del indicativo del perfil). Es de solo lectura: la Web no crea ni inicia activaciones.
/// </summary>
public sealed class ActivacionesController(IServicioActivacionesWeb servicio, IStringLocalizer<RecursoParidadWeb> textos) : ControladorParidadBase
{
    private readonly IServicioActivacionesWeb _servicio = servicio;
    private readonly IStringLocalizer<RecursoParidadWeb> _textos = textos;

    /// <summary>Muestra las activaciones.</summary>
    /// <param name="demo">True para que un usuario con sesion vea la demostracion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista de activaciones.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(bool demo = false, CancellationToken ct = default)
    {
        ResultadoActivacionesWeb resultado = await _servicio.ObtenerAsync(User, demo, ct);

        ActivacionesViewModel modelo = new() { Activaciones = resultado.Activaciones, Error = resultado.Error };
        MarcarOrigen(modelo, resultado.Origen, resultado.Indicativo);

        List<IGrouping<TipoActivacion, ActivacionWeb>> porPrograma = resultado.Activaciones
            .GroupBy(a => a.Tipo)
            .OrderByDescending(g => g.Count())
            .ToList();
        modelo.GraficoProgramas = GraficoWeb.Serializar(
            "doughnut",
            porPrograma.Select(g => g.Key.ToString().ToUpperInvariant()).ToList(),
            new[] { new SerieGraficoWeb(_textos["Par_Act_Activaciones"].Value, porPrograma.Select(g => (double)g.Count()).ToList()) },
            paleta: true);

        List<ActivacionWeb> recientes = resultado.Activaciones.Take(12).Reverse().ToList();
        modelo.GraficoContactos = GraficoWeb.Serializar(
            "bar",
            recientes.Select(a => a.Referencia).ToList(),
            new[] { new SerieGraficoWeb(_textos["Par_Act_Contactos"].Value, recientes.Select(a => (double)a.Qsos).ToList()) },
            paleta: false);

        return View(modelo);
    }
}
