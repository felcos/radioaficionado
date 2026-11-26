using System.Globalization;

namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Punto medido de ROE.</summary>
/// <param name="FrecuenciaMhz">Frecuencia en MHz.</param>
/// <param name="Roe">ROE medida (mayor o igual que 1).</param>
public sealed record PuntoRoe(double FrecuenciaMhz, double Roe);

/// <summary>Resultado del trazador de ROE.</summary>
/// <param name="Resultado">Valores y avisos.</param>
/// <param name="Puntos">Puntos ordenados por frecuencia (para dibujar la curva).</param>
/// <param name="Rechazadas">Lineas del texto pegado que no se pudieron leer, con su numero (1 es la primera).</param>
public sealed record ResultadoTrazadoRoe(ResultadoCalculo Resultado, IReadOnlyList<PuntoRoe> Puntos, IReadOnlyList<int> Rechazadas);

/// <summary>
/// Calculadoras complementarias de formula cerrada: acoplador en L, bobina de carga, radiales, horizonte radioelectrico y trazador de ROE.
/// </summary>
public static class CalculadorComplementario
{
    /// <summary>Calcula un acoplador en L entre dos resistencias (paso bajo y paso alto).</summary>
    /// <param name="frecuenciaMhz">Frecuencia en MHz.</param>
    /// <param name="resistenciaOrigenOhm">Resistencia del origen.</param>
    /// <param name="resistenciaCargaOhm">Resistencia de la carga.</param>
    /// <returns>L y C de las dos variantes, Q y lado de la derivacion.</returns>
    public static ResultadoCalculo AcopladorL(double frecuenciaMhz, double resistenciaOrigenOhm, double resistenciaCargaOhm)
    {
        if (!ConstantesCalculo.EsPositivo(frecuenciaMhz))
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_FrecuenciaInvalida");
        }

        if (!ConstantesCalculo.EsPositivo(resistenciaOrigenOhm))
        {
            return ResultadoCalculo.Rechazado("resistenciaOrigenOhm", "Calc_Err_ImpedanciaInvalida");
        }

        if (!ConstantesCalculo.EsPositivo(resistenciaCargaOhm))
        {
            return ResultadoCalculo.Rechazado("resistenciaCargaOhm", "Calc_Err_ImpedanciaInvalida");
        }

        double alta = Math.Max(resistenciaOrigenOhm, resistenciaCargaOhm);
        double baja = Math.Min(resistenciaOrigenOhm, resistenciaCargaOhm);
        if (alta / baja < 1.0000001)
        {
            return ResultadoCalculo.Rechazado("resistenciaCargaOhm", "Calc_Err_NoHaceFaltaAcoplador");
        }

        double q = Math.Sqrt((alta / baja) - 1);
        double xSerie = q * baja;
        double xParalelo = alta / q;
        double w = 2 * Math.PI * frecuenciaMhz * 1e6;
        double lSerieNh = xSerie / w * 1e9;
        double cParaleloPf = 1 / (w * xParalelo) * 1e12;
        double cSeriePf = 1 / (w * xSerie) * 1e12;
        double lParaleloNh = xParalelo / w * 1e9;
        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("FactorQ", q, string.Empty),
                new ValorCalculado("ReactanciaSerie", xSerie, "ohm"),
                new ValorCalculado("ReactanciaParalelo", xParalelo, "ohm"),
                new ValorCalculado("PasoBajoInductanciaSerie", lSerieNh, "nH"),
                new ValorCalculado("PasoBajoCondensadorParalelo", cParaleloPf, "pF"),
                new ValorCalculado("PasoAltoCondensadorSerie", cSeriePf, "pF"),
                new ValorCalculado("PasoAltoInductanciaParalelo", lParaleloNh, "nH"),
            },
            new[]
            {
                "Q = sqrt(R_alta / R_baja - 1)",
                "X_serie = Q x R_baja;  X_paralelo = R_alta / Q",
                "L = X / (2 pi f);  C = 1 / (2 pi f X)",
            },
            new[] { Hip("FrecuenciaMhz", frecuenciaMhz), Hip("R_alta", alta), Hip("R_baja", baja), "Derivacion=lado de la resistencia alta" },
            new[] { "Calc_Aviso_Orientativo", "Calc_Aviso_AcopladorIdeal" });
    }

    /// <summary>Calcula la bobina que anula una reactancia capacitiva (bobina de carga de una antena corta o resonancia L-C).</summary>
    /// <param name="frecuenciaMhz">Frecuencia en MHz.</param>
    /// <param name="reactanciaCapacitivaOhm">Valor absoluto de la reactancia capacitiva a compensar, en ohmios.</param>
    /// <returns>Inductancia en uH y condensador equivalente en pF.</returns>
    public static ResultadoCalculo BobinaDeCarga(double frecuenciaMhz, double reactanciaCapacitivaOhm)
    {
        if (!ConstantesCalculo.EsPositivo(frecuenciaMhz))
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_FrecuenciaInvalida");
        }

        if (!ConstantesCalculo.EsPositivo(reactanciaCapacitivaOhm))
        {
            return ResultadoCalculo.Rechazado("reactanciaCapacitivaOhm", "Calc_Err_ReactanciaInvalida");
        }

        double w = 2 * Math.PI * frecuenciaMhz * 1e6;
        double lUh = reactanciaCapacitivaOhm / w * 1e6;
        double cPf = 1 / (w * reactanciaCapacitivaOhm) * 1e12;
        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("Inductancia", lUh, "uH"),
                new ValorCalculado("CondensadorEquivalente", cPf, "pF"),
            },
            new[] { "X_L = |X_C|;  L = |X_C| / (2 pi f)", "C = 1 / (2 pi f |X_C|)" },
            new[] { Hip("FrecuenciaMhz", frecuenciaMhz), Hip("ReactanciaCapacitivaOhm", reactanciaCapacitivaOhm) },
            new[] { "Calc_Aviso_Orientativo", "Calc_Aviso_BobinaPerdidas" });
    }

    /// <summary>Recomienda numero y longitud de radiales para una vertical.</summary>
    /// <param name="frecuenciaMhz">Frecuencia en MHz.</param>
    /// <param name="elevados">True si los radiales estan elevados (4 bastan); false si estan sobre el suelo.</param>
    /// <returns>Numero minimo y recomendado, longitud de cada uno y hilo total.</returns>
    public static ResultadoCalculo Radiales(double frecuenciaMhz, bool elevados)
    {
        if (!ConstantesCalculo.EsPositivo(frecuenciaMhz))
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_FrecuenciaInvalida");
        }

        double longitud = ConstantesCalculo.MediaOndaMetrosMhz / 2 * 1.05 / frecuenciaMhz;
        if (longitud < ConstantesCalculo.LongitudMinimaMetros)
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_LongitudIrreal");
        }

        int minimo = elevados ? 2 : 8;
        int recomendado = elevados ? 4 : 16;
        int optimo = elevados ? 8 : 32;
        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("LongitudRadial", longitud, "m"),
                new ValorCalculado("RadialesMinimo", minimo, string.Empty),
                new ValorCalculado("RadialesRecomendado", recomendado, string.Empty),
                new ValorCalculado("RadialesOptimo", optimo, string.Empty),
                new ValorCalculado("HiloTotalRecomendado", longitud * recomendado, "m"),
            },
            new[] { "L_radial = 1.05 x 74.948 / f(MHz)  [m]" },
            new[] { Hip("FrecuenciaMhz", frecuenciaMhz), "Tipo=" + (elevados ? "elevados" : "sobre el suelo") },
            new[] { "Calc_Aviso_Orientativo" });
    }

    /// <summary>Calcula la distancia al horizonte geometrico y radioelectrico entre dos antenas.</summary>
    /// <param name="alturaAMetros">Altura de la primera antena (de 0 en adelante).</param>
    /// <param name="alturaBMetros">Altura de la segunda antena (de 0 en adelante).</param>
    /// <returns>Alcance en km con la formula geometrica y con refraccion estandar (k = 4/3).</returns>
    public static ResultadoCalculo Horizonte(double alturaAMetros, double alturaBMetros)
    {
        if (!double.IsFinite(alturaAMetros) || alturaAMetros < 0)
        {
            return ResultadoCalculo.Rechazado("alturaAMetros", "Calc_Err_AlturaInvalida");
        }

        if (!double.IsFinite(alturaBMetros) || alturaBMetros < 0)
        {
            return ResultadoCalculo.Rechazado("alturaBMetros", "Calc_Err_AlturaInvalida");
        }

        double geometrico = 3.57 * (Math.Sqrt(alturaAMetros) + Math.Sqrt(alturaBMetros));
        double radio = 4.12 * (Math.Sqrt(alturaAMetros) + Math.Sqrt(alturaBMetros));
        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("AlcanceGeometrico", geometrico, "km"),
                new ValorCalculado("AlcanceRadioelectrico", radio, "km"),
            },
            new[] { "d_geom = 3.57 x (sqrt(h1) + sqrt(h2))  [km, h en m]", "d_radio = 4.12 x (sqrt(h1) + sqrt(h2))  (k = 4/3)" },
            new[] { Hip("AlturaAMetros", alturaAMetros), Hip("AlturaBMetros", alturaBMetros), "FactorK=1.3333" },
            new[] { "Calc_Aviso_Orientativo", "Calc_Aviso_HorizonteSinObstaculos" });
    }

    /// <summary>Lee puntos de ROE de un texto pegado (frecuencia y ROE por linea, separados por espacio, tabulador, punto y coma o coma).</summary>
    /// <param name="texto">Texto pegado.</param>
    /// <param name="rechazadas">Numeros de las lineas ilegibles o con ROE menor de 1.</param>
    /// <returns>Los puntos validos en el orden del texto.</returns>
    public static IReadOnlyList<PuntoRoe> LeerPuntosRoe(string texto, out IReadOnlyList<int> rechazadas)
    {
        List<PuntoRoe> puntos = new();
        List<int> malas = new();
        rechazadas = malas;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return puntos;
        }

        string[] lineas = texto.Split('\n');
        for (int i = 0; i < lineas.Length; i++)
        {
            string linea = lineas[i].Trim();
            if (linea.Length == 0)
            {
                continue;
            }

            // Si hay punto y coma o tabulador, la coma es decimal; si no, la coma puede separar campos.
            string[] partes = linea.Contains(';') || linea.Contains('\t')
                ? linea.Split(new[] { ';', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                : linea.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length >= 2
                && CatalogoCables.TryLeerNumero(partes[0], out double f) && ConstantesCalculo.EsPositivo(f)
                && CatalogoCables.TryLeerNumero(partes[1], out double roe) && double.IsFinite(roe) && roe >= 1)
            {
                puntos.Add(new PuntoRoe(f, roe));
            }
            else
            {
                malas.Add(i + 1);
            }
        }

        return puntos;
    }

    /// <summary>Analiza puntos de ROE: frecuencia de mejor adaptacion y ancho de banda con ROE menor o igual al limite.</summary>
    /// <param name="puntos">Puntos medidos (al menos 2).</param>
    /// <param name="limiteRoe">ROE limite para el ancho de banda (mayor que 1).</param>
    /// <param name="rechazadas">Lineas rechazadas al leer el texto (se pasan al resultado).</param>
    /// <returns>Resultado con la curva ordenada.</returns>
    public static ResultadoTrazadoRoe TrazarRoe(IReadOnlyList<PuntoRoe> puntos, double limiteRoe, IReadOnlyList<int>? rechazadas = null)
    {
        IReadOnlyList<int> malas = rechazadas ?? Array.Empty<int>();
        if (!double.IsFinite(limiteRoe) || limiteRoe <= 1)
        {
            return new ResultadoTrazadoRoe(ResultadoCalculo.Rechazado("limiteRoe", "Calc_Err_RoeInvalida"), Array.Empty<PuntoRoe>(), malas);
        }

        List<PuntoRoe> ordenados = puntos.OrderBy(p => p.FrecuenciaMhz).ToList();
        if (ordenados.Count < 2)
        {
            return new ResultadoTrazadoRoe(ResultadoCalculo.Rechazado("puntos", "Calc_Err_PocosPuntos"), ordenados, malas);
        }

        PuntoRoe mejor = ordenados.OrderBy(p => p.Roe).First();
        double anchoTotal = 0;
        double? inicio = null;
        double? fin = null;
        for (int i = 0; i < ordenados.Count - 1; i++)
        {
            PuntoRoe a = ordenados[i];
            PuntoRoe b = ordenados[i + 1];
            double desde = a.FrecuenciaMhz;
            double hasta = b.FrecuenciaMhz;
            bool aDentro = a.Roe <= limiteRoe;
            bool bDentro = b.Roe <= limiteRoe;
            if (!aDentro && !bDentro)
            {
                continue;
            }

            double cruce = (limiteRoe - a.Roe) / (b.Roe - a.Roe);
            if (!aDentro)
            {
                desde = a.FrecuenciaMhz + (cruce * (b.FrecuenciaMhz - a.FrecuenciaMhz));
            }
            else if (!bDentro)
            {
                hasta = a.FrecuenciaMhz + (cruce * (b.FrecuenciaMhz - a.FrecuenciaMhz));
            }

            anchoTotal += hasta - desde;
            inicio ??= desde;
            fin = hasta;
        }

        List<ValorCalculado> valores = new()
        {
            new ValorCalculado("FrecuenciaMejorAdaptacion", mejor.FrecuenciaMhz, "MHz"),
            new ValorCalculado("RoeMinima", mejor.Roe, string.Empty),
            new ValorCalculado("AnchoDeBanda", anchoTotal, "MHz"),
        };
        if (inicio.HasValue && fin.HasValue)
        {
            valores.Add(new ValorCalculado("FrecuenciaInicioBanda", inicio.Value, "MHz"));
            valores.Add(new ValorCalculado("FrecuenciaFinBanda", fin.Value, "MHz"));
        }

        List<string> avisos = new();
        if (anchoTotal <= 0)
        {
            avisos.Add("Calc_Aviso_RoeSinBanda");
        }

        if (malas.Count > 0)
        {
            avisos.Add("Calc_Aviso_LineasRechazadas");
        }

        ResultadoCalculo r = ResultadoCalculo.Correcto(
            valores,
            new[] { "Ancho de banda = suma de tramos con ROE <= limite (interpolacion lineal en los cruces)" },
            new[] { Hip("LimiteRoe", limiteRoe), "Puntos=" + ordenados.Count.ToString(CultureInfo.InvariantCulture) },
            avisos);
        return new ResultadoTrazadoRoe(r, ordenados, malas);
    }

    private static string Hip(string nombre, double valor)
    {
        return nombre + "=" + valor.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
