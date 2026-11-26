using System.Text.Json;
using RadioAficionado.Dominio.Calidad;

namespace RadioAficionado.Aplicacion.Calidad;

/// <summary>Umbral de recuperacion minima para un modo, fuente, material y tipo de referencia.</summary>
/// <param name="Clave">Clave <c>modo|fuente|material|referencia</c>.</param>
/// <param name="RecuperacionMinima">Recuperacion minima (0 a 1).</param>
/// <param name="ExtrasMaximos">Extras maximos sobre decodificados (0 a 1); nulo si no se controla.</param>
public sealed record UmbralModo(string Clave, double RecuperacionMinima, double? ExtrasMaximos);

/// <summary>Caso dorado: un mensaje que debe decodificarse siempre en un periodo.</summary>
/// <param name="Modo">Modo.</param>
/// <param name="Fuente">Fuente que debe decodificarlo.</param>
/// <param name="IdPeriodo">Periodo.</param>
/// <param name="Texto">Texto del mensaje.</param>
public sealed record CasoDorado(string Modo, string Fuente, string IdPeriodo, string Texto);

/// <summary>Conjunto versionado de umbrales y casos dorados.</summary>
/// <param name="Version">Version del esquema.</param>
/// <param name="Umbrales">Umbrales por modo.</param>
/// <param name="CasosDorados">Casos dorados.</param>
public sealed record UmbralesCalidad(int Version, IReadOnlyList<UmbralModo> Umbrales, IReadOnlyList<CasoDorado> CasosDorados)
{
    /// <summary>Conjunto vacio.</summary>
    public static UmbralesCalidad Vacio { get; } = new(1, Array.Empty<UmbralModo>(), Array.Empty<CasoDorado>());

    /// <summary>Lee de JSON.</summary>
    /// <param name="json">JSON.</param>
    /// <returns>Umbrales, o el conjunto vacio si el JSON no es valido.</returns>
    public static UmbralesCalidad DeJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<UmbralesCalidad>(json, InformeCalidad.OpcionesJson) ?? Vacio;
        }
        catch (JsonException)
        {
            return Vacio;
        }
    }

    /// <summary>Serializa a JSON.</summary>
    /// <returns>JSON.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, InformeCalidad.OpcionesJson);
}

/// <summary>Incumplimiento de un umbral o de un caso dorado.</summary>
/// <param name="Clave">Modo/fuente/material o periodo afectado.</param>
/// <param name="Tipo">Codigo: <c>recuperacion</c>, <c>extras</c>, <c>caso_dorado</c> o <c>no_medido</c>.</param>
/// <param name="Detalle">Detalle con el modo, los periodos y la diferencia.</param>
public sealed record IncumplimientoUmbral(string Clave, string Tipo, string Detalle);

/// <summary>Comprueba que la calidad no retrocede: umbrales de recuperacion, extras y casos dorados.</summary>
public static class VerificadorUmbrales
{
    /// <summary>Verifica un informe contra los umbrales.</summary>
    /// <param name="informe">Informe nuevo.</param>
    /// <param name="umbrales">Umbrales guardados.</param>
    /// <returns>Incumplimientos (vacio si todo esta bien).</returns>
    public static IReadOnlyList<IncumplimientoUmbral> Verificar(InformeCalidad informe, UmbralesCalidad umbrales)
    {
        ArgumentNullException.ThrowIfNull(informe);
        ArgumentNullException.ThrowIfNull(umbrales);

        List<IncumplimientoUmbral> fallos = new();
        Dictionary<string, ResumenModo> porClave = informe.Modos.GroupBy(ComparadorInformes.Clave).ToDictionary(g => g.Key, g => g.First());

        foreach (UmbralModo u in umbrales.Umbrales)
        {
            if (!porClave.TryGetValue(u.Clave, out ResumenModo? r) || r.Estado != EstadosMedicion.Medido || r.Recuperacion is null)
            {
                fallos.Add(new IncumplimientoUmbral(u.Clave, "no_medido", "El modo no se midio en este informe: el umbral no se puede comprobar."));
                continue;
            }

            if (r.Recuperacion.Value + 1e-9 < u.RecuperacionMinima)
            {
                string periodos = string.Join(",", informe.Periodos
                    .Where(p => ComparadorInformes.Clave(r).StartsWith($"{p.Modo}|{p.Fuente}|", StringComparison.Ordinal) && p.Perdidos.Count > 0)
                    .Take(10).Select(p => p.IdPeriodo));
                fallos.Add(new IncumplimientoUmbral(
                    u.Clave,
                    "recuperacion",
                    $"Recuperacion {r.Recuperacion.Value:P1} por debajo del umbral {u.RecuperacionMinima:P1} (diferencia {(r.Recuperacion.Value - u.RecuperacionMinima):P1}). Periodos con perdidos: {periodos}"));
            }

            if (u.ExtrasMaximos is not null && r.PorcentajeExtras is not null && r.PorcentajeExtras.Value > u.ExtrasMaximos.Value + 1e-9)
            {
                fallos.Add(new IncumplimientoUmbral(u.Clave, "extras", $"Extras {r.PorcentajeExtras.Value:P1} por encima del maximo {u.ExtrasMaximos.Value:P1}."));
            }
        }

        foreach (CasoDorado c in umbrales.CasosDorados)
        {
            bool medido = informe.Modos.Any(m => m.Modo == c.Modo && m.Fuente == c.Fuente && m.Estado == EstadosMedicion.Medido);
            if (!medido)
            {
                fallos.Add(new IncumplimientoUmbral($"{c.Modo}|{c.Fuente}|{c.IdPeriodo}", "no_medido", "El caso dorado no se pudo comprobar: el modo no se midio."));
                continue;
            }

            bool perdido = informe.Periodos.Any(p => p.Modo == c.Modo && p.Fuente == c.Fuente && p.IdPeriodo == c.IdPeriodo
                && p.Perdidos.Any(texto => NormalizadorMensajes.Coinciden(QuitarFrecuencia(texto), c.Texto)));
            if (perdido)
            {
                fallos.Add(new IncumplimientoUmbral($"{c.Modo}|{c.Fuente}|{c.IdPeriodo}", "caso_dorado", $"El caso dorado dejo de decodificarse: {c.Texto}"));
            }
        }

        return fallos;
    }

    /// <summary>Quita el sufijo de frecuencia (<c> @ 1234 Hz</c>) con el que se listan los mensajes de un detalle.</summary>
    /// <param name="linea">Linea del detalle.</param>
    /// <returns>Solo el texto del mensaje.</returns>
    public static string QuitarFrecuencia(string linea)
    {
        int indice = linea.LastIndexOf(" @ ", StringComparison.Ordinal);
        return indice > 0 ? linea[..indice] : linea;
    }

    /// <summary>
    /// Sube los umbrales a lo que consiguio el informe (orden explicita del usuario): nunca baja uno existente. Los modos medidos sin
    /// umbral previo se anaden con la recuperacion obtenida.
    /// </summary>
    /// <param name="informe">Informe de referencia.</param>
    /// <param name="actuales">Umbrales actuales.</param>
    /// <returns>Umbrales nuevos.</returns>
    public static UmbralesCalidad Subir(InformeCalidad informe, UmbralesCalidad actuales)
    {
        ArgumentNullException.ThrowIfNull(informe);
        ArgumentNullException.ThrowIfNull(actuales);

        Dictionary<string, UmbralModo> mapa = actuales.Umbrales.ToDictionary(u => u.Clave);
        foreach (ResumenModo r in informe.Modos.Where(m => m.Estado == EstadosMedicion.Medido && m.Recuperacion is not null && m.Referencia > 0))
        {
            string clave = ComparadorInformes.Clave(r);
            double nuevo = Math.Round(r.Recuperacion!.Value, 4);
            if (!mapa.TryGetValue(clave, out UmbralModo? previo) || nuevo > previo.RecuperacionMinima)
            {
                mapa[clave] = new UmbralModo(clave, nuevo, previo?.ExtrasMaximos);
            }
        }

        return actuales with { Umbrales = mapa.Values.OrderBy(u => u.Clave, StringComparer.Ordinal).ToList() };
    }
}
