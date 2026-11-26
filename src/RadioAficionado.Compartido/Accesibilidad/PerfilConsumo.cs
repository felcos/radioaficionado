namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Parametros de rendimiento de la interfaz segun el perfil elegido. El perfil de bajo consumo sirve a portatiles con bateria, equipos
/// modestos (Raspberry Pi, miniPC de estacion) y a quien opera mucho tiempo seguido: baja la tasa de dibujo de graficos, espacia las
/// consultas periodicas, quita las animaciones y los efectos de desenfoque. Los valores viven aqui (un solo origen); el script y las hojas
/// de estilo los aplican con el atributo <c>data-consumo</c> del elemento raiz y <c>RaAccesibilidad.parametros()</c>.
/// </summary>
/// <param name="Nombre">Identificador del perfil (<c>normal</c> o <c>bajo</c>).</param>
/// <param name="FotogramasMaximosGrafico">Tasa maxima de dibujo del waterfall y de los graficos en vivo (fotogramas por segundo).</param>
/// <param name="MultiplicadorIntervalos">Factor que se aplica a los intervalos de consulta periodica (1 = sin cambio).</param>
/// <param name="AnimacionesActivas">Si se permiten animaciones y transiciones.</param>
/// <param name="EfectosVisuales">Si se permiten sombras difusas y desenfoques.</param>
public sealed record PerfilConsumo(string Nombre, int FotogramasMaximosGrafico, double MultiplicadorIntervalos, bool AnimacionesActivas, bool EfectosVisuales)
{
    /// <summary>Perfil normal.</summary>
    public static readonly PerfilConsumo Normal = new("normal", 30, 1.0, true, true);

    /// <summary>Perfil de bajo consumo.</summary>
    public static readonly PerfilConsumo Bajo = new("bajo", 8, 3.0, false, false);

    /// <summary>
    /// Devuelve el perfil segun la preferencia del usuario.
    /// </summary>
    /// <param name="bajoConsumo">Si el usuario activo el bajo consumo.</param>
    /// <returns>El perfil.</returns>
    public static PerfilConsumo Para(bool bajoConsumo) => bajoConsumo ? Bajo : Normal;

    /// <summary>
    /// Ajusta un intervalo de consulta periodica al perfil.
    /// </summary>
    /// <param name="intervaloMs">Intervalo base en milisegundos (mayor que cero).</param>
    /// <returns>Intervalo ajustado, redondeado hacia arriba.</returns>
    public int AjustarIntervalo(int intervaloMs)
    {
        if (intervaloMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(intervaloMs));
        }

        return (int)Math.Ceiling(intervaloMs * MultiplicadorIntervalos);
    }

    /// <summary>
    /// Tiempo minimo entre dos fotogramas de dibujo.
    /// </summary>
    /// <returns>Milisegundos entre fotogramas.</returns>
    public int IntervaloEntreFotogramasMs() => (int)Math.Ceiling(1000.0 / FotogramasMaximosGrafico);
}
