using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.Apariencia;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Datos que necesita la pantalla de apariencia.
/// </summary>
/// <param name="Temas">Opciones de tema (catalogo base y propios).</param>
/// <param name="Propios">Temas propios importados.</param>
/// <param name="Programacion">Programacion actual del tema.</param>
/// <param name="TemaProgramadoAhora">Tema que toca ahora segun la programacion, o null.</param>
/// <param name="TemaActivo">Tema aplicado en este momento por el servidor.</param>
public sealed record ModeloApariencia(
    IReadOnlyList<OpcionTema> Temas,
    IReadOnlyList<DefinicionTema> Propios,
    ProgramacionTema Programacion,
    string? TemaProgramadoAhora,
    string TemaActivo);

/// <summary>
/// Pantallas de apariencia de la app de casa: vista previa de temas con deshacer, programacion por hora o puesta de sol, simulador de
/// daltonismo, temas propios (exportar e importar), informe de contraste, avisos de licencia y recorrido inicial, mas el muestrario de
/// componentes. El tamano de texto, la densidad y el movimiento se ajustan en Accesibilidad (un solo origen).
/// </summary>
public sealed class AparienciaController : Controller
{
    private readonly ServicioApariencia _apariencia;
    private readonly IServicioConfiguracion _configuracion;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="apariencia">Servicio de apariencia avanzada.</param>
    /// <param name="configuracion">Servicio de configuracion (tema actual y posicion de la estacion).</param>
    public AparienciaController(ServicioApariencia apariencia, IServicioConfiguracion configuracion)
    {
        _apariencia = apariencia ?? throw new ArgumentNullException(nameof(apariencia));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <summary>
    /// Pantalla principal de apariencia.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La vista.</returns>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ConfiguracionCompleta config = await _configuracion.CargarAsync(ct);
        ViewData["Seccion"] = "Apariencia";
        return View(new ModeloApariencia(
            OpcionTema.Construir(),
            RegistroTemasPropios.Todos,
            _apariencia.ObtenerProgramacion(),
            _apariencia.TemaProgramado(config.Estacion, DateTimeOffset.UtcNow),
            CatalogoTemas.Resolver(config.General.TemaElegidoPorUsuario ? config.General.Tema : null).Id));
    }

    /// <summary>
    /// Muestrario de todos los componentes comunes en el tema activo.
    /// </summary>
    /// <returns>La vista.</returns>
    public IActionResult Muestrario()
    {
        ViewData["Seccion"] = "Apariencia";
        return View();
    }
}
