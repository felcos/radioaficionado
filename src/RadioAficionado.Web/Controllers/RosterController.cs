using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Servicios.Paridad;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Pagina del roster: estaciones oidas con lo que aportan a la coleccion del visitante (entidad nueva, banda nueva o ya
/// trabajada). La Web no oye ninguna radio: sin sesion se ve la estacion simulada; con sesion hay un estado vacio que remite a la
/// aplicacion y al control remoto (nunca se sustituye por datos de demostracion).
/// </summary>
public sealed class RosterController(IServicioRosterWeb servicio, IProveedorDatosDemoWeb proveedorDemo, IStringLocalizer<RecursoParidadWeb> textos) : ControladorParidadBase
{
    private readonly IServicioRosterWeb _servicio = servicio;
    private readonly IProveedorDatosDemoWeb _proveedorDemo = proveedorDemo;
    private readonly IStringLocalizer<RecursoParidadWeb> _textos = textos;

    /// <summary>Muestra el roster.</summary>
    /// <param name="demo">True para que un usuario con sesion vea la demostracion.</param>
    /// <param name="escenario">Escenario simulado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista del roster.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(bool demo = false, string? escenario = null, CancellationToken ct = default)
    {
        ResultadoRosterWeb resultado = await _servicio.ObtenerAsync(User, demo, escenario, ct);

        RosterViewModel modelo = new()
        {
            Entradas = resultado.Entradas,
            Escenarios = _proveedorDemo.Escenarios,
            EscenarioId = resultado.Escenario
        };
        MarcarOrigen(modelo, resultado.Origen, null);

        string[] claves = { "Par_Roster_NuevaEntidad", "Par_Roster_NuevaBanda", "Par_Roster_Trabajada", "Par_Roster_Desconocida" };
        NecesidadRosterWeb[] orden = { NecesidadRosterWeb.NuevaEntidad, NecesidadRosterWeb.NuevaBanda, NecesidadRosterWeb.Trabajada, NecesidadRosterWeb.Desconocida };
        modelo.GraficoNecesidades = GraficoWeb.Serializar(
            "doughnut",
            claves.Select(c => _textos[c].Value).ToList(),
            new[] { new SerieGraficoWeb(_textos["Par_Roster_Estaciones"].Value, orden.Select(n => (double)resultado.Entradas.Count(e => e.Necesidad == n)).ToList()) },
            paleta: true);

        return View(modelo);
    }
}
