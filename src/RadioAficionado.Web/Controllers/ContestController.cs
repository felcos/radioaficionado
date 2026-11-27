using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Servicios.Paridad;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Pagina de contest: calendario de los grandes concursos (informativo, igual para todos) y estadisticas de ritmo sobre los
/// contactos del visitante (demostracion sin sesion, propios con sesion).
/// </summary>
public sealed class ContestController(
    IServicioDatosWeb servicioDatos,
    IStringLocalizer<RecursoParidadWeb> textos,
    TimeProvider? reloj = null) : ControladorParidadBase
{
    private readonly IServicioDatosWeb _servicioDatos = servicioDatos;
    private readonly IStringLocalizer<RecursoParidadWeb> _textos = textos;
    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;

    /// <summary>Muestra el calendario y las estadisticas de ritmo.</summary>
    /// <param name="demo">True para que un usuario con sesion vea la demostracion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista de contest.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(bool demo = false, CancellationToken ct = default)
    {
        ResultadoDatosWeb datos = await _servicioDatos.ObtenerQsosAsync(User, demo, ct);
        DateTimeOffset ahora = _reloj.GetUtcNow();

        ContestViewModel modelo = new()
        {
            Calendario = CalendarioConcursosWeb.Proximas(ahora),
            Ritmo = AnalizadorRitmoContestWeb.Analizar(datos.Qsos, ahora)
        };
        MarcarOrigen(modelo, datos.Origen, datos.Indicativo);

        modelo.GraficoHoras = GraficoWeb.Serializar(
            "bar",
            Enumerable.Range(0, 24).Select(h => h.ToString("00", CultureInfo.InvariantCulture)).ToList(),
            new[] { new SerieGraficoWeb(_textos["Par_Contest_QsosPorHora"].Value, modelo.Ritmo.PorHoraUtc.Select(n => (double)n).ToList()) },
            paleta: false);

        modelo.GraficoDias = GraficoWeb.Serializar(
            "line",
            modelo.Ritmo.UltimosDias.Select(d => d.Key.ToString("dd/MM", CultureInfo.InvariantCulture)).ToList(),
            new[] { new SerieGraficoWeb(_textos["Par_Contest_QsosPorDia"].Value, modelo.Ritmo.UltimosDias.Select(d => (double)d.Value).ToList()) },
            paleta: false);

        return View(modelo);
    }
}
