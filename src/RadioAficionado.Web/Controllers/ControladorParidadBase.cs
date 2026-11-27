using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Base de las paginas de paridad Web / app: aplica de forma uniforme la regla "sin sesion = demostracion con banner; con sesion =
/// datos propios; nunca se mezclan".
/// </summary>
public abstract class ControladorParidadBase : Controller
{
    /// <summary>Marca el modelo y los datos de la vista con el origen de los datos (banner de demostracion, aviso de falta de indicativo).</summary>
    /// <param name="modelo">Modelo de la pagina.</param>
    /// <param name="origen">Origen de los datos.</param>
    /// <param name="indicativo">Indicativo propio o ficticio de la demostracion.</param>
    protected void MarcarOrigen(PaginaParidadViewModel modelo, OrigenDatosWeb origen, string? indicativo)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        bool autenticado = User.Identity?.IsAuthenticated == true;
        modelo.Autenticado = autenticado;
        modelo.EsDemo = origen == OrigenDatosWeb.Demo;
        modelo.DemoExplicita = autenticado && modelo.EsDemo;
        modelo.SinIndicativo = origen == OrigenDatosWeb.SinIndicativo;
        modelo.Indicativo = indicativo;
        ViewData["EsDemo"] = modelo.EsDemo;
        ViewData["DemoExplicita"] = modelo.DemoExplicita;
    }
}
