using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Vista de operación de solo lectura. La Web no controla ninguna radio ni transmite: sin sesión se ve una estación de demostración
/// simulada (frecuencia, modo, S-meter, waterfall, decodificaciones y DX Cluster); con sesión se ve el estado del túnel del usuario,
/// sus últimos contactos y los accesos al control remoto y a la estación compartida. Demostración y datos reales no se mezclan.
/// </summary>
public class OperacionController(
    IProveedorDatosDemoWeb proveedorDemo,
    IServicioDatosWeb servicioDatos,
    RegistroServiciosConectados registroServicios,
    UserManager<UsuarioRadio> gestorUsuarios,
    TimeProvider? reloj = null) : Controller
{
    private const int UltimosContactosMostrados = 10;
    private readonly IProveedorDatosDemoWeb _proveedorDemo = proveedorDemo;
    private readonly IServicioDatosWeb _servicioDatos = servicioDatos;
    private readonly RegistroServiciosConectados _registroServicios = registroServicios;
    private readonly UserManager<UsuarioRadio> _gestorUsuarios = gestorUsuarios;
    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;

    /// <summary>Muestra la vista de operación.</summary>
    /// <param name="demo">True para que un usuario con sesión vea la demostración (queda marcada con el banner).</param>
    /// <param name="escenario">Escenario de la demostración.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Vista de operación.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(bool demo = false, string? escenario = null, CancellationToken ct = default)
    {
        bool autenticado = User.Identity?.IsAuthenticated == true;
        ResultadoDatosWeb datos = await _servicioDatos.ObtenerQsosAsync(User, demo, ct);

        OperacionViewModel modelo = new()
        {
            Autenticado = autenticado,
            EsDemo = datos.EsDemo,
            DemoExplicita = autenticado && datos.EsDemo,
            SinIndicativo = datos.Origen == OrigenDatosWeb.SinIndicativo,
            Indicativo = datos.Indicativo,
            Escenarios = _proveedorDemo.Escenarios,
            EscenarioId = _proveedorDemo.ObtenerInstantanea(escenario, _reloj.GetUtcNow(), 1).Escenario.Id
        };

        if (autenticado && !datos.EsDemo)
        {
            string? idUsuario = _gestorUsuarios.GetUserId(User);
            modelo.EstacionConectada = !string.IsNullOrEmpty(idUsuario) && _registroServicios.EstaConectado(idUsuario);
            modelo.UltimosQsos = datos.Qsos
                .Take(UltimosContactosMostrados)
                .Select(q => new QsoResumenViewModel
                {
                    Id = q.Id,
                    IndicativoPropio = q.IndicativoPropio.Valor,
                    IndicativoContacto = q.IndicativoContacto.Valor,
                    FechaHora = q.FechaHoraInicio,
                    Frecuencia = q.Frecuencia.ToString(),
                    Modo = q.Modo.ToString(),
                    Banda = Servicios.Idiomas.EtiquetasRadioWeb.Banda(q.Frecuencia.ObtenerBanda())
                })
                .ToList();
        }

        ViewData["EsDemo"] = datos.EsDemo;
        ViewData["DemoExplicita"] = modelo.DemoExplicita;
        return View(modelo);
    }

    /// <summary>
    /// Datos simulados de la estación de demostración (los lee el script de la vista). Es determinista y de solo lectura:
    /// no consulta ni escribe en la base de datos y funciona igual con o sin sesión.
    /// </summary>
    /// <param name="escenario">Escenario del motor demo.</param>
    /// <param name="periodos">Número de periodos de 15 s recientes (1 a 40).</param>
    /// <returns>JSON con rig simulado, periodos y spots.</returns>
    [HttpGet]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult DatosDemo(string? escenario = null, int periodos = 1)
    {
        InstantaneaOperacionDemoWeb instantanea = _proveedorDemo.ObtenerInstantanea(escenario, _reloj.GetUtcNow(), periodos);
        return Json(new
        {
            simulado = true,
            escenario = instantanea.Escenario.Id,
            frecuenciaHz = instantanea.FrecuenciaHz,
            modo = instantanea.Escenario.Modo,
            banda = instantanea.Escenario.Banda,
            potenciaVatios = instantanea.PotenciaVatios,
            roe = instantanea.Roe,
            nivelSMeter = instantanea.NivelSMeter,
            textoSMeter = instantanea.TextoSMeter,
            utc = instantanea.UtcActual,
            periodos = instantanea.Periodos,
            spots = instantanea.Spots
        });
    }
}
