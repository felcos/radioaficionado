namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Tipo de estado que se comunica al usuario.
/// </summary>
public enum TipoEstado
{
    /// <summary>Informacion neutra.</summary>
    Info = 0,

    /// <summary>Todo correcto.</summary>
    Correcto = 1,

    /// <summary>Aviso: requiere atencion, no es un error.</summary>
    Aviso = 2,

    /// <summary>Error.</summary>
    Error = 3,

    /// <summary>Transmitiendo: estado critico (la radio emite).</summary>
    Transmitiendo = 4
}

/// <summary>
/// Representacion de un estado que nunca depende solo del color (WCAG 1.4.1): cada estado lleva un icono (simbolo textual) y un prefijo de texto
/// que el lector de pantalla pronuncia, ademas del token de color del tema. Lo usan las pantallas de Avalonia y movil, y el script web replica
/// la misma tabla en <c>RaAccesibilidad.describirEstado</c>.
/// </summary>
/// <param name="Tipo">Estado.</param>
/// <param name="Icono">Simbolo corto que acompana al texto (no es el unico portador del significado).</param>
/// <param name="ClaveTexto">Clave de recurso del prefijo hablado (<c>Acc_Estado_*</c>).</param>
/// <param name="TokenColor">Token de color del tema (<see cref="Temas.NombresToken"/>).</param>
/// <param name="Urgente">Si debe anunciarse con prioridad (aria-live asertivo).</param>
public sealed record DescriptorEstado(TipoEstado Tipo, string Icono, string ClaveTexto, string TokenColor, bool Urgente)
{
    private static readonly IReadOnlyList<DescriptorEstado> _todos = new[]
    {
        new DescriptorEstado(TipoEstado.Info, "i", "Acc_Estado_Info", Temas.NombresToken.Info, false),
        new DescriptorEstado(TipoEstado.Correcto, "✓", "Acc_Estado_Correcto", Temas.NombresToken.Correcto, false),
        new DescriptorEstado(TipoEstado.Aviso, "!", "Acc_Estado_Aviso", Temas.NombresToken.Aviso, false),
        new DescriptorEstado(TipoEstado.Error, "×", "Acc_Estado_Error", Temas.NombresToken.Error, true),
        new DescriptorEstado(TipoEstado.Transmitiendo, "●", "Acc_Estado_Transmitiendo", Temas.NombresToken.Error, true)
    };

    /// <summary>Todos los descriptores.</summary>
    public static IReadOnlyList<DescriptorEstado> Todos => _todos;

    /// <summary>
    /// Obtiene el descriptor de un estado.
    /// </summary>
    /// <param name="tipo">Estado.</param>
    /// <returns>El descriptor.</returns>
    public static DescriptorEstado De(TipoEstado tipo) => _todos.First(d => d.Tipo == tipo);

    /// <summary>
    /// Compone el texto accesible de un estado: prefijo hablado y mensaje, por ejemplo "Error: sin conexion con la radio".
    /// </summary>
    /// <param name="prefijoLocalizado">Texto localizado de <see cref="ClaveTexto"/>.</param>
    /// <param name="mensaje">Mensaje del estado.</param>
    /// <returns>Texto para el lector y para mostrar junto al icono.</returns>
    public string Componer(string prefijoLocalizado, string mensaje)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefijoLocalizado);
        ArgumentNullException.ThrowIfNull(mensaje);
        return string.IsNullOrWhiteSpace(mensaje) ? prefijoLocalizado : $"{prefijoLocalizado}: {mensaje}";
    }
}
