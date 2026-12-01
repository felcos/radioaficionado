// Porte a C# de ft8_lib (https://github.com/kgoba/ft8_lib), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md. Origen: ft8/decode.c (ftx_find_candidates, ft8_sync_score).

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Candidato a senal FT8: posicion en tiempo y frecuencia dentro del espectrograma y puntuacion de sincronismo.
/// </summary>
/// <param name="Puntuacion">Puntuacion de correlacion con los tres sincronismos de Costas.</param>
/// <param name="DesplazamientoBloques">Bloque (simbolo) donde empieza el mensaje; puede ser negativo.</param>
/// <param name="DesplazamientoBin">Bin de 6,25 Hz (relativo al bin minimo del espectrograma) del tono 0.</param>
/// <param name="SubTiempo">Subdivision temporal usada.</param>
/// <param name="SubFrecuencia">Subdivision de frecuencia usada.</param>
public readonly record struct CandidatoFt8(
    int Puntuacion,
    int DesplazamientoBloques,
    int DesplazamientoBin,
    int SubTiempo,
    int SubFrecuencia);

/// <summary>
/// Busca candidatos correlando el espectrograma con los tres bloques de sincronismo de Costas de FT8.
/// </summary>
public static class BuscadorCandidatosFt8
{
    /// <summary>Primer desplazamiento de bloque explorado (incluido).</summary>
    public const int DesplazamientoMinimo = -10;

    /// <summary>Ultimo desplazamiento de bloque explorado (excluido).</summary>
    public const int DesplazamientoMaximo = 20;

    /// <summary>Distancia en frecuencia (en bins de 6,25 Hz) por debajo de la cual dos candidatos se consideran el mismo.</summary>
    public const double SeparacionMinimaBins = 0.5;

    /// <summary>Distancia en tiempo (en simbolos) por debajo de la cual dos candidatos se consideran el mismo.</summary>
    public const double SeparacionMinimaSimbolos = 0.75;

    /// <summary>
    /// Posicion (indice en el array de magnitudes) del simbolo 0 de un candidato.
    /// </summary>
    /// <param name="wf">Espectrograma.</param>
    /// <param name="c">Candidato.</param>
    /// <returns>Indice de la primera magnitud.</returns>
    public static int IndiceDeCandidato(EspectrogramaFt8 wf, CandidatoFt8 c)
    {
        int offset = c.DesplazamientoBloques;
        offset = (offset * wf.SobremuestreoTiempo) + c.SubTiempo;
        offset = (offset * wf.SobremuestreoFrecuencia) + c.SubFrecuencia;
        offset = (offset * wf.NumeroDeBins) + c.DesplazamientoBin;
        return offset;
    }

    /// <summary>
    /// Puntuacion de sincronismo de un candidato (media de diferencias entre el tono esperado y sus vecinos).
    /// </summary>
    /// <param name="wf">Espectrograma.</param>
    /// <param name="c">Candidato.</param>
    /// <returns>Puntuacion (entera, en unidades de 0,5 dB).</returns>
    public static int PuntuacionDeSincronismo(EspectrogramaFt8 wf, CandidatoFt8 c)
    {
        int puntuacion = 0;
        int numeroPromediado = 0;
        byte[] mag = wf.Magnitudes;
        int baseIdx = IndiceDeCandidato(wf, c);

        for (int m = 0; m < ConstantesFt8.NumeroDeSincronismos; m++)
        {
            for (int k = 0; k < ConstantesFt8.LongitudSincronismo; k++)
            {
                int bloque = (ConstantesFt8.SeparacionSincronismo * m) + k;
                int bloqueAbs = c.DesplazamientoBloques + bloque;
                if (bloqueAbs < 0)
                {
                    continue;
                }

                if (bloqueAbs >= wf.NumeroDeBloques)
                {
                    break;
                }

                int p8 = baseIdx + (bloque * wf.SaltoDeBloque);
                int sm = ConstantesFt8.PatronCostas[k];
                int esperado = mag[p8 + sm];

                if (sm > 0)
                {
                    puntuacion += esperado - mag[p8 + sm - 1];
                    numeroPromediado++;
                }

                if (sm < 7)
                {
                    puntuacion += esperado - mag[p8 + sm + 1];
                    numeroPromediado++;
                }

                if (k > 0 && bloqueAbs > 0)
                {
                    puntuacion += esperado - mag[p8 + sm - wf.SaltoDeBloque];
                    numeroPromediado++;
                }

                if (k + 1 < ConstantesFt8.LongitudSincronismo && bloqueAbs + 1 < wf.NumeroDeBloques)
                {
                    puntuacion += esperado - mag[p8 + sm + wf.SaltoDeBloque];
                    numeroPromediado++;
                }
            }
        }

        if (numeroPromediado > 0)
        {
            puntuacion /= numeroPromediado;
        }

        return puntuacion;
    }

    /// <summary>
    /// Elimina los candidatos que son simples vecinos (en tiempo y frecuencia) de otro con mejor puntuacion.
    /// Sin esto, las senales fuertes agotan el cupo de candidatos con copias de si mismas.
    /// </summary>
    /// <param name="wf">Espectrograma.</param>
    /// <param name="ordenados">Candidatos ordenados de mayor a menor puntuacion.</param>
    /// <param name="maximo">Numero maximo de candidatos a conservar.</param>
    /// <returns>Candidatos conservados.</returns>
    public static IReadOnlyList<CandidatoFt8> SuprimirNoMaximos(EspectrogramaFt8 wf, IReadOnlyList<CandidatoFt8> ordenados, int maximo)
    {
        List<CandidatoFt8> elegidos = new();
        List<(double Frecuencia, double Tiempo)> posiciones = new();
        foreach (CandidatoFt8 c in ordenados)
        {
            if (elegidos.Count >= maximo)
            {
                break;
            }

            double frecuencia = c.DesplazamientoBin + ((double)c.SubFrecuencia / wf.SobremuestreoFrecuencia);
            double tiempo = c.DesplazamientoBloques + ((double)c.SubTiempo / wf.SobremuestreoTiempo);
            bool vecino = false;
            foreach ((double f, double t) in posiciones)
            {
                if (Math.Abs(f - frecuencia) <= SeparacionMinimaBins && Math.Abs(t - tiempo) <= SeparacionMinimaSimbolos)
                {
                    vecino = true;
                    break;
                }
            }

            if (!vecino)
            {
                elegidos.Add(c);
                posiciones.Add((frecuencia, tiempo));
            }
        }

        return elegidos;
    }

    /// <summary>
    /// Localiza los mejores candidatos por puntuacion de sincronismo.
    /// </summary>
    /// <param name="wf">Espectrograma de la ranura.</param>
    /// <param name="maximoCandidatos">Numero maximo de candidatos a devolver.</param>
    /// <param name="puntuacionMinima">Puntuacion minima para considerar un candidato.</param>
    /// <returns>Candidatos ordenados de mayor a menor puntuacion.</returns>
    public static IReadOnlyList<CandidatoFt8> Buscar(EspectrogramaFt8 wf, int maximoCandidatos, int puntuacionMinima)
    {
        List<CandidatoFt8> todos = new();

        for (int subTiempo = 0; subTiempo < wf.SobremuestreoTiempo; subTiempo++)
        {
            for (int subFrec = 0; subFrec < wf.SobremuestreoFrecuencia; subFrec++)
            {
                for (int desp = DesplazamientoMinimo; desp < DesplazamientoMaximo; desp++)
                {
                    for (int bin = 0; bin + 7 < wf.NumeroDeBins; bin++)
                    {
                        CandidatoFt8 c = new(0, desp, bin, subTiempo, subFrec);
                        int puntuacion = PuntuacionDeSincronismo(wf, c);
                        if (puntuacion >= puntuacionMinima)
                        {
                            todos.Add(c with { Puntuacion = puntuacion });
                        }
                    }
                }
            }
        }

        todos.Sort((a, b) => b.Puntuacion.CompareTo(a.Puntuacion));
        return SuprimirNoMaximos(wf, todos, maximoCandidatos);
    }
}
