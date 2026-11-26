namespace RadioAficionado.Web.Models;

/// <summary>
/// Modelo de la vista de error de la Web publica.
/// </summary>
public class ErrorViewModel
{
    /// <summary>Identificador de traza de la peticion que fallo (para buscarla en el registro).</summary>
    public string? RequestId { get; set; }

    /// <summary>Indica si hay que mostrar el identificador de traza.</summary>
    public bool ShowRequestId => !string.IsNullOrWhiteSpace(RequestId);
}
