namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Estados de una pantalla o zona de datos (Art. 12): sin datos, cargando o con un fallo.
/// </summary>
public enum EstadoPantalla
{
    /// <summary>Hay datos que mostrar (no se pinta ningun estado).</summary>
    Normal = 0,

    /// <summary>No hay datos: se explica por que y se ofrece una accion.</summary>
    Vacio = 1,

    /// <summary>Se estan cargando datos: altura minima fija, sin saltos de diseno.</summary>
    Carga = 2,

    /// <summary>Fallo: se muestra la causa y un boton de reintento.</summary>
    Error = 3
}

/// <summary>
/// Descripcion de como se pinta cada estado de pantalla en las aplicaciones Avalonia (<c>ControlEstado</c>): clase de estilo, icono y si se anuncia
/// con prioridad. El estado nunca depende solo del color: el icono y el texto lo comunican tambien (misma tabla que <c>RaEstados</c> en la web).
/// </summary>
/// <param name="Estado">Estado descrito.</param>
/// <param name="ClaseEstilo">Clase de estilo que activa los colores del estado en el control.</param>
/// <param name="Icono">Simbolo corto que acompana al texto.</param>
/// <param name="Urgente">Si el lector de pantalla debe anunciarlo de inmediato (errores).</param>
public sealed record DescriptorEstadoPantalla(EstadoPantalla Estado, string ClaseEstilo, string Icono, bool Urgente)
{
    private static readonly IReadOnlyList<DescriptorEstadoPantalla> _todos = new[]
    {
        new DescriptorEstadoPantalla(EstadoPantalla.Normal, "normal", string.Empty, false),
        new DescriptorEstadoPantalla(EstadoPantalla.Vacio, "vacio", "i", false),
        new DescriptorEstadoPantalla(EstadoPantalla.Carga, "carga", "…", false),
        new DescriptorEstadoPantalla(EstadoPantalla.Error, "error", "×", true)
    };

    /// <summary>Todos los descriptores.</summary>
    public static IReadOnlyList<DescriptorEstadoPantalla> Todos => _todos;

    /// <summary>
    /// Obtiene el descriptor de un estado.
    /// </summary>
    /// <param name="estado">Estado.</param>
    /// <returns>El descriptor.</returns>
    public static DescriptorEstadoPantalla De(EstadoPantalla estado) => _todos.First(d => d.Estado == estado);
}
