using RadioAficionado.Web.Servicios.Demo;

namespace RadioAficionado.Web.ViewModels;

/// <summary>
/// ViewModel de la vista de operación de solo lectura de la Web (PRP paridad web/app). Sin sesión, o con la demostración pedida
/// de forma explícita, muestra una estación simulada; con sesión muestra el estado del túnel y los contactos propios.
/// </summary>
public class OperacionViewModel
{
    /// <summary>True si lo que se muestra es la demostración simulada.</summary>
    public bool EsDemo { get; set; }

    /// <summary>True si el usuario con sesión pidió la demostración (no es un visitante anónimo).</summary>
    public bool DemoExplicita { get; set; }

    /// <summary>True si la petición tiene sesión iniciada.</summary>
    public bool Autenticado { get; set; }

    /// <summary>True si el usuario con sesión no tiene indicativo en su perfil.</summary>
    public bool SinIndicativo { get; set; }

    /// <summary>Indicativo propio del usuario con sesión.</summary>
    public string? Indicativo { get; set; }

    /// <summary>True si el servicio local del usuario está conectado al túnel.</summary>
    public bool EstacionConectada { get; set; }

    /// <summary>Últimos contactos propios (solo con sesión y sin demostración).</summary>
    public IReadOnlyList<QsoResumenViewModel> UltimosQsos { get; set; } = [];

    /// <summary>Escenarios de la demostración.</summary>
    public IReadOnlyList<EscenarioOperacionDemoWeb> Escenarios { get; set; } = [];

    /// <summary>Escenario seleccionado.</summary>
    public string EscenarioId { get; set; } = string.Empty;
}
