using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>Diferencia entre lo grabado y lo que decodifican los decodificadores actuales sobre el mismo audio.</summary>
/// <param name="Periodos">Numero de periodos reprocesados.</param>
/// <param name="Coincidencias">Mensajes iguales (mismo periodo, texto y frecuencia dentro de la tolerancia).</param>
/// <param name="Perdidos">Mensajes grabados que los decodificadores actuales ya no sacan (regresion).</param>
/// <param name="Extras">Mensajes nuevos que los decodificadores actuales sacan y la grabacion no tenia (mejora o falso positivo).</param>
public sealed record DiferenciaReprocesado(int Periodos, int Coincidencias, IReadOnlyList<MensajeReferencia> Perdidos, IReadOnlyList<MensajeReferencia> Extras)
{
    /// <summary>True si no hay ni perdidos ni extras: la sesion se comporta igual en esta version (sesion dorada).</summary>
    public bool Identica => Perdidos.Count == 0 && Extras.Count == 0;
}

/// <summary>
/// Reprocesa el audio grabado de una sesion con los decodificadores actuales (modo "reprocesando" del reproductor) y muestra la diferencia
/// con lo grabado, usando el comparador unico de decodificaciones del PRP de calidad (no se reimplementa). Es tambien la base de las
/// sesiones doradas: una sesion de ejemplo se reproduce en la comprobacion automatica y la prueba falla indicando la diferencia.
/// </summary>
public static class ReprocesadorSesion
{
    /// <summary>Decodifica el audio de un periodo (el decodificador real o uno de pruebas).</summary>
    /// <param name="Pcm">Muestras de 15 s a 12 000 Hz.</param>
    /// <param name="Modo">Modo digital.</param>
    /// <param name="IdPeriodo">Identificador <c>yyMMdd_HHmmss</c> del periodo.</param>
    public sealed record SolicitudDecodificacion(short[] Pcm, ModoOperacion Modo, string IdPeriodo);

    /// <summary>Reprocesa todos los periodos con decodificaciones de la sesion.</summary>
    /// <param name="sesion">Sesion leida.</param>
    /// <param name="origen">Contenido con el audio.</param>
    /// <param name="decodificar">Funcion que decodifica el audio de un periodo.</param>
    /// <param name="toleranciaHz">Tolerancia de frecuencia para emparejar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Diferencia entre lo grabado y lo reprocesado.</returns>
    public static async Task<DiferenciaReprocesado> ReprocesarAsync(
        SesionLeida sesion,
        IContenidoSesion origen,
        Func<SolicitudDecodificacion, CancellationToken, Task<IReadOnlyList<MensajeReferencia>>> decodificar,
        int toleranciaHz = ComparadorDecodificaciones.ToleranciaHzPorDefecto,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(origen);
        ArgumentNullException.ThrowIfNull(decodificar);

        IReadOnlyList<MensajeReferencia> grabadas = UtilidadesSesion.DecodificacionesComoReferencia(sesion.Eventos);
        ExtractorAudioSesion extractor = new(sesion, origen);
        List<MensajeReferencia> obtenidas = new();
        List<string> periodos = grabadas.Select(m => m.IdPeriodo).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
        foreach (string periodo in periodos)
        {
            ct.ThrowIfCancellationRequested();
            DateTimeOffset inicio = DateTimeOffset.ParseExact(periodo, "yyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            ModoOperacion modo = grabadas.First(m => m.IdPeriodo == periodo).Modo;
            short[] pcm = extractor.Cortar(inicio, TimeSpan.FromSeconds(15));
            obtenidas.AddRange(await decodificar(new SolicitudDecodificacion(pcm, modo, periodo), ct).ConfigureAwait(false));
        }

        ResultadoEmparejado resultado = ComparadorDecodificaciones.Comparar(grabadas, obtenidas, toleranciaHz);
        return new DiferenciaReprocesado(periodos.Count, resultado.Coincidencias.Count, resultado.Perdidos, resultado.Extras);
    }

    /// <summary>
    /// Compara las decodificaciones de dos sesiones (por ejemplo la dorada y su reproduccion con la version actual) sin audio.
    /// </summary>
    /// <param name="dorada">Sesion de referencia.</param>
    /// <param name="actual">Sesion obtenida con la version actual.</param>
    /// <param name="toleranciaHz">Tolerancia de frecuencia.</param>
    /// <returns>Perdidos y extras.</returns>
    public static DiferenciaReprocesado Comparar(SesionLeida dorada, SesionLeida actual, int toleranciaHz = ComparadorDecodificaciones.ToleranciaHzPorDefecto)
    {
        ArgumentNullException.ThrowIfNull(dorada);
        ArgumentNullException.ThrowIfNull(actual);
        IReadOnlyList<MensajeReferencia> a = UtilidadesSesion.DecodificacionesComoReferencia(dorada.Eventos);
        IReadOnlyList<MensajeReferencia> b = UtilidadesSesion.DecodificacionesComoReferencia(actual.Eventos);
        ResultadoEmparejado resultado = ComparadorDecodificaciones.Comparar(a, b, toleranciaHz);
        return new DiferenciaReprocesado(a.Select(m => m.IdPeriodo).Distinct().Count(), resultado.Coincidencias.Count, resultado.Perdidos, resultado.Extras);
    }
}
