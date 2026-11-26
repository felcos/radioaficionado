namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Gravedad de un hallazgo del auditor de accesibilidad.
/// </summary>
public enum GravedadAccesibilidad
{
    /// <summary>Incumple una regla: rompe el test.</summary>
    Error = 0,

    /// <summary>Mala practica o posible falso positivo: se informa, no rompe el test.</summary>
    Aviso = 1
}

/// <summary>
/// Un hallazgo del auditor estatico de accesibilidad.
/// </summary>
/// <param name="Regla">Identificador estable de la regla (por ejemplo <c>AX02</c>).</param>
/// <param name="Gravedad">Gravedad.</param>
/// <param name="Fichero">Nombre del fichero auditado.</param>
/// <param name="Linea">Linea (1 es la primera) donde empieza el elemento.</param>
/// <param name="Mensaje">Descripcion legible del problema.</param>
public sealed record HallazgoAccesibilidad(string Regla, GravedadAccesibilidad Gravedad, string Fichero, int Linea, string Mensaje)
{
    /// <inheritdoc />
    public override string ToString() => $"{Fichero}:{Linea}: [{Regla}] {Mensaje}";
}
