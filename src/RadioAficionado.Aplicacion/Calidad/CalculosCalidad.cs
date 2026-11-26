using RadioAficionado.Dominio.Calidad;

namespace RadioAficionado.Aplicacion.Calidad;

/// <summary>Un intento de decodificar una senal sintetica de SNR conocida.</summary>
/// <param name="SnrDb">SNR de la senal.</param>
/// <param name="Decodificada">True si se decodifico correctamente.</param>
public sealed record IntentoSensibilidad(double SnrDb, bool Decodificada);

/// <summary>Un punto de la curva de sensibilidad.</summary>
/// <param name="SnrDb">Nivel de SNR.</param>
/// <param name="Intentos">Senales probadas en ese nivel.</param>
/// <param name="Decodificadas">Senales decodificadas.</param>
/// <param name="Probabilidad">Probabilidad de decodificar (0 a 1).</param>
public sealed record PuntoCurva(double SnrDb, int Intentos, int Decodificadas, double Probabilidad);

/// <summary>Curva de sensibilidad con sus umbrales.</summary>
/// <param name="Puntos">Puntos ordenados por SNR ascendente.</param>
/// <param name="Umbral50">SNR a partir del cual se decodifica al menos el 50 % (interpolado); nulo si no se alcanza.</param>
/// <param name="Umbral90">Igual para el 90 %.</param>
public sealed record CurvaSensibilidad(IReadOnlyList<PuntoCurva> Puntos, double? Umbral50, double? Umbral90);

/// <summary>Calcula la curva de sensibilidad (probabilidad de decodificar frente a SNR) y los umbrales del 50 % y del 90 %.</summary>
public static class CalculadorSensibilidad
{
    /// <summary>Calcula la curva.</summary>
    /// <param name="intentos">Intentos con su SNR conocida.</param>
    /// <returns>Curva y umbrales.</returns>
    public static CurvaSensibilidad Calcular(IEnumerable<IntentoSensibilidad> intentos)
    {
        ArgumentNullException.ThrowIfNull(intentos);

        List<PuntoCurva> puntos = intentos
            .GroupBy(i => i.SnrDb)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                int total = g.Count();
                int buenos = g.Count(i => i.Decodificada);
                return new PuntoCurva(g.Key, total, buenos, total == 0 ? 0 : (double)buenos / total);
            })
            .ToList();

        return new CurvaSensibilidad(puntos, Umbral(puntos, 0.5), Umbral(puntos, 0.9));
    }

    /// <summary>
    /// Umbral para un nivel de probabilidad: se recorre desde el SNR mas alto hacia abajo hasta el primer punto bajo el nivel y se interpola
    /// linealmente con el punto anterior. Si ningun punto alcanza el nivel devuelve nulo; si todos lo alcanzan, el SNR mas bajo.
    /// </summary>
    private static double? Umbral(IReadOnlyList<PuntoCurva> puntos, double nivel)
    {
        if (puntos.Count == 0 || puntos[^1].Probabilidad < nivel)
        {
            return null;
        }

        for (int i = puntos.Count - 1; i >= 0; i--)
        {
            if (puntos[i].Probabilidad < nivel)
            {
                PuntoCurva bajo = puntos[i];
                PuntoCurva alto = puntos[i + 1];
                double fraccion = (nivel - bajo.Probabilidad) / (alto.Probabilidad - bajo.Probabilidad);
                return Math.Round(bajo.SnrDb + (fraccion * (alto.SnrDb - bajo.SnrDb)), 2);
            }
        }

        return puntos[0].SnrDb;
    }
}

/// <summary>Mensaje fusionado con las fuentes que lo decodificaron.</summary>
/// <param name="Mensaje">Mensaje (el de la primera fuente en orden alfabetico de nombre).</param>
/// <param name="Fuentes">Fuentes que lo decodificaron, ordenadas.</param>
public sealed record MensajeFusionado(MensajeReferencia Mensaje, IReadOnlyList<string> Fuentes);

/// <summary>Fusiona los mensajes de varias fuentes sin duplicados (modo "ambos").</summary>
public static class FusionadorDecodificaciones
{
    /// <summary>Fusiona: un mismo mensaje del mismo periodo y frecuencia aproximada aparece una sola vez.</summary>
    /// <param name="porFuente">Mensajes por nombre de fuente (<c>propio</c>, <c>externo</c>).</param>
    /// <param name="toleranciaHz">Tolerancia de frecuencia.</param>
    /// <returns>Mensajes unicos con sus fuentes.</returns>
    public static IReadOnlyList<MensajeFusionado> Fusionar(IReadOnlyDictionary<string, IReadOnlyList<MensajeReferencia>> porFuente, int toleranciaHz = ComparadorDecodificaciones.ToleranciaHzPorDefecto)
    {
        ArgumentNullException.ThrowIfNull(porFuente);

        List<(MensajeReferencia Mensaje, List<string> Fuentes)> unicos = new();
        foreach (string fuente in porFuente.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            foreach (MensajeReferencia m in porFuente[fuente].OrderBy(x => x.IdPeriodo, StringComparer.Ordinal).ThenBy(x => x.FrecuenciaHz).ThenBy(x => x.Texto, StringComparer.Ordinal))
            {
                int indice = unicos.FindIndex(u =>
                    u.Mensaje.IdPeriodo == m.IdPeriodo
                    && !u.Fuentes.Contains(fuente)
                    && Math.Abs(u.Mensaje.FrecuenciaHz - m.FrecuenciaHz) <= toleranciaHz
                    && NormalizadorMensajes.Coinciden(u.Mensaje.Texto, m.Texto));
                if (indice >= 0)
                {
                    unicos[indice].Fuentes.Add(fuente);
                }
                else
                {
                    unicos.Add((m, new List<string> { fuente }));
                }
            }
        }

        return unicos.Select(u => new MensajeFusionado(u.Mensaje, u.Fuentes)).ToList();
    }
}

/// <summary>Estado de carga de un flujo de decodificacion.</summary>
/// <param name="Id">Identificador del flujo.</param>
/// <param name="Prioridad">Prioridad (mayor numero = mas importante).</param>
/// <param name="Profundidad">Profundidad actual (1 rapida, 2 normal, 3 profunda).</param>
/// <param name="CargaPorPeriodo">Tiempo de proceso entre duracion del periodo, a la profundidad actual (1,0 = justo a tiempo).</param>
public sealed record FlujoCarga(string Id, int Prioridad, int Profundidad, double CargaPorPeriodo);

/// <summary>Decision de la politica de carga para un flujo.</summary>
/// <param name="Id">Identificador del flujo.</param>
/// <param name="ProfundidadNueva">Profundidad a aplicar.</param>
/// <param name="CargaEstimada">Carga estimada tras el cambio.</param>
public sealed record DecisionCarga(string Id, int ProfundidadNueva, double CargaEstimada);

/// <summary>Resultado de la politica: decisiones y avisos.</summary>
/// <param name="Decisiones">Una decision por flujo.</param>
/// <param name="CargaTotalEstimada">Carga total estimada tras aplicar las decisiones.</param>
/// <param name="Avisos">Avisos para el usuario (codigos).</param>
public sealed record ResultadoPoliticaCarga(IReadOnlyList<DecisionCarga> Decisiones, double CargaTotalEstimada, IReadOnlyList<string> Avisos);

/// <summary>
/// Reduce la profundidad de decodificacion de los flujos menos prioritarios antes de saltar periodos cuando la carga de proceso
/// no permite decodificarlos todos a tiempo.
/// </summary>
public static class PoliticaCarga
{
    /// <summary>Factor de coste relativo de cada profundidad (la profunda cuesta 1,0).</summary>
    /// <param name="profundidad">Profundidad de 1 a 3.</param>
    /// <returns>Factor de coste.</returns>
    public static double FactorCoste(int profundidad) => profundidad switch
    {
        <= 1 => 0.5,
        2 => 0.75,
        _ => 1.0
    };

    /// <summary>Decide las profundidades para que la carga total no pase del limite.</summary>
    /// <param name="flujos">Flujos y su carga medida.</param>
    /// <param name="limite">Carga total maxima admitida (por ejemplo 0,8 de la capacidad).</param>
    /// <returns>Decisiones y avisos.</returns>
    public static ResultadoPoliticaCarga Decidir(IReadOnlyList<FlujoCarga> flujos, double limite)
    {
        ArgumentNullException.ThrowIfNull(flujos);

        Dictionary<string, int> profundidad = flujos.ToDictionary(f => f.Id, f => Math.Clamp(f.Profundidad, 1, 3));
        double Estimada(FlujoCarga f) => f.CargaPorPeriodo * FactorCoste(profundidad[f.Id]) / FactorCoste(Math.Clamp(f.Profundidad, 1, 3));
        double Total() => flujos.Sum(Estimada);

        List<string> avisos = new();
        IOrderedEnumerable<FlujoCarga> ordenados = flujos.OrderBy(f => f.Prioridad).ThenBy(f => f.Id, StringComparer.Ordinal);
        bool cambio = true;
        while (Total() > limite && cambio)
        {
            cambio = false;
            foreach (FlujoCarga f in ordenados)
            {
                if (profundidad[f.Id] > 1)
                {
                    profundidad[f.Id]--;
                    avisos.Add($"profundidad_reducida:{f.Id}:{profundidad[f.Id]}");
                    cambio = true;
                    break;
                }
            }
        }

        if (Total() > limite)
        {
            avisos.Add("carga_insuficiente_riesgo_de_saltar_periodos");
        }

        List<DecisionCarga> decisiones = flujos.Select(f => new DecisionCarga(f.Id, profundidad[f.Id], Math.Round(Estimada(f), 4))).ToList();
        return new ResultadoPoliticaCarga(decisiones, Math.Round(Total(), 4), avisos);
    }
}
