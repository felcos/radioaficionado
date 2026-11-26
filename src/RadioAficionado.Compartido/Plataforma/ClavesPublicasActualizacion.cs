namespace RadioAficionado.Compartido.Plataforma;

/// <summary>
/// Ancla de confianza del actualizador: claves publicas SPKI (base64, ECDSA P-256) del mantenedor, incrustadas en tiempo de compilacion.
/// El ajuste <c>Actualizaciones.ClavePublica</c> de <c>plataforma.json</c> solo actua como clave ADICIONAL (un manifiesto es valido si lo
/// firma cualquiera de las claves). Ese ajuste no se puede cambiar por la API ni por un paquete de configuracion importado.
/// </summary>
/// <remarks>
/// Pendiente del mantenedor: pegar aqui la clave publica real de publicacion (ver <c>PENDIENTES.md</c>). Mientras la lista este vacia, solo
/// valen las claves adicionales que el usuario ponga a mano en <c>plataforma.json</c> (acceso presencial al fichero).
/// </remarks>
public static class ClavesPublicasActualizacion
{
    /// <summary>Claves del mantenedor incrustadas (vacia hasta que se publique la clave real).</summary>
    public static readonly IReadOnlyList<string> Incrustadas = [];

    /// <summary>Claves efectivas: las incrustadas mas la adicional del ajuste (si la hay y no esta repetida).</summary>
    /// <param name="adicional">Clave del ajuste local (puede ser nula o vacia).</param>
    /// <returns>Lista de claves SPKI utiles, sin vacias ni duplicadas.</returns>
    public static IReadOnlyList<string> Efectivas(string? adicional) => Efectivas(Incrustadas, adicional);

    /// <summary>Combina una lista de claves base con la adicional (sobrecarga para pruebas).</summary>
    /// <param name="baseIncrustada">Claves base.</param>
    /// <param name="adicional">Clave adicional del ajuste.</param>
    /// <returns>Lista de claves SPKI utiles, sin vacias ni duplicadas.</returns>
    public static IReadOnlyList<string> Efectivas(IReadOnlyList<string> baseIncrustada, string? adicional)
    {
        ArgumentNullException.ThrowIfNull(baseIncrustada);
        List<string> lista = baseIncrustada.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList();
        if (!string.IsNullOrWhiteSpace(adicional) && !lista.Contains(adicional.Trim(), StringComparer.Ordinal))
        {
            lista.Add(adicional.Trim());
        }

        return lista;
    }
}
