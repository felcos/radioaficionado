using System.Globalization;
using System.Text;

namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Respuesta de una calculadora con los datos extra que algunas devuelven (elementos del yagi, curva de ROE).</summary>
/// <param name="Tipo">Calculadora pedida.</param>
/// <param name="Resultado">Valores, formulas, hipotesis y avisos.</param>
/// <param name="Elementos">Elementos del yagi, si aplica.</param>
/// <param name="Puntos">Puntos de la curva de ROE ordenados, si aplica.</param>
/// <param name="LineasRechazadas">Lineas ilegibles del texto de ROE, si aplica.</param>
public sealed record RespuestaCalculo(string Tipo, ResultadoCalculo Resultado, IReadOnlyList<ElementoYagi>? Elementos,
    IReadOnlyList<PuntoRoe>? Puntos, IReadOnlyList<int>? LineasRechazadas);

/// <summary>
/// Punto de entrada unico de las calculadoras: recibe el tipo y las entradas como texto (coma o punto decimal) y devuelve el resultado.
/// Lo usan la API del Servicio y la de la Web publica para que no haya formulas repetidas en los scripts.
/// </summary>
public static class DespachadorCalculos
{
    /// <summary>Tipos de calculadora admitidos.</summary>
    public static readonly IReadOnlyList<string> Tipos = new[]
    {
        "dipolo", "vertical", "yagi", "balun-relacion", "balun-cable", "perdida-linea", "roe", "roe-potencias", "comparar-cables",
        "acoplador-l", "bobina-carga", "radiales", "horizonte", "trazador-roe",
    };

    /// <summary>Entradas precargadas de cada calculadora (ejemplo de ayuda, Art. 12).</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Ejemplos =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["dipolo"] = new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1", ["factor"] = "0.95" },
            ["vertical"] = new Dictionary<string, string> { ["frecuenciaMhz"] = "14.2", ["factor"] = "0.95" },
            ["yagi"] = new Dictionary<string, string> { ["frecuenciaMhz"] = "144.3", ["elementos"] = "5" },
            ["balun-relacion"] = new Dictionary<string, string> { ["impedanciaOrigenOhm"] = "50", ["impedanciaCargaOhm"] = "200" },
            ["balun-cable"] = new Dictionary<string, string> { ["frecuenciaMhz"] = "14.2", ["factorVelocidadCable"] = "0.66" },
            ["perdida-linea"] = new Dictionary<string, string>
            {
                ["cable"] = "RG-213", ["longitudMetros"] = "30", ["frecuenciaMhz"] = "14.2", ["roe"] = "2", ["potenciaEntradaVatios"] = "100",
            },
            ["roe"] = new Dictionary<string, string> { ["roe"] = "1.5" },
            ["roe-potencias"] = new Dictionary<string, string> { ["potenciaDirecta"] = "100", ["potenciaReflejada"] = "4" },
            ["comparar-cables"] = new Dictionary<string, string>
            {
                ["cableA"] = "RG-58", ["cableB"] = "LMR-400", ["longitudMetros"] = "20", ["frecuenciaMhz"] = "144", ["roe"] = "1.5",
            },
            ["acoplador-l"] = new Dictionary<string, string>
            {
                ["frecuenciaMhz"] = "7.1", ["resistenciaOrigenOhm"] = "50", ["resistenciaCargaOhm"] = "200",
            },
            ["bobina-carga"] = new Dictionary<string, string> { ["frecuenciaMhz"] = "3.7", ["reactanciaCapacitivaOhm"] = "300" },
            ["radiales"] = new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1", ["elevados"] = "false" },
            ["horizonte"] = new Dictionary<string, string> { ["alturaAMetros"] = "10", ["alturaBMetros"] = "30" },
            ["trazador-roe"] = new Dictionary<string, string>
            {
                ["limiteRoe"] = "2",
                ["puntos"] = "7.0 2.8\n7.05 1.9\n7.1 1.3\n7.15 1.7\n7.2 2.4\n7.3 3.5",
            },
        };

    /// <summary>Ejecuta una calculadora.</summary>
    /// <param name="tipo">Tipo (uno de <see cref="Tipos"/>).</param>
    /// <param name="entradas">Entradas por nombre, en texto.</param>
    /// <param name="catalogo">Catalogo de cables (null: el de serie).</param>
    /// <returns>La respuesta; si el tipo no existe, un rechazo con codigo <c>Calc_Err_TipoDesconocido</c>.</returns>
    public static RespuestaCalculo Calcular(string tipo, IReadOnlyDictionary<string, string> entradas, CatalogoCables? catalogo = null)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        CatalogoCables cables = catalogo ?? CatalogoCables.PorDefecto;
        string t = (tipo ?? string.Empty).Trim().ToLowerInvariant();
        switch (t)
        {
            case "dipolo":
                return Con(t, Numero(entradas, "frecuenciaMhz", out double f1) ?? CalculadorAntenas.Dipolo(f1, Opcional(entradas, "factor", CalculadorAntenas.FactorAcortamientoPorDefecto)));
            case "vertical":
                return Con(t, Numero(entradas, "frecuenciaMhz", out double f2) ?? CalculadorAntenas.Vertical(f2, Opcional(entradas, "factor", CalculadorAntenas.FactorAcortamientoPorDefecto)));
            case "yagi":
                return Yagi(entradas);
            case "balun-relacion":
                return Con(t, Numero(entradas, "impedanciaOrigenOhm", out double zo) ?? Numero(entradas, "impedanciaCargaOhm", out double zc) ?? CalculadorAntenas.RelacionBalun(zo, zc));
            case "balun-cable":
                return Con(t, Numero(entradas, "frecuenciaMhz", out double f3) ?? CalculadorAntenas.LongitudBalunCable(f3, Opcional(entradas, "factorVelocidadCable", 0.66)));
            case "perdida-linea":
                return PerdidaLinea(entradas, cables);
            case "roe":
                return Con(t, Numero(entradas, "roe", out double roe) ?? CalculadorLineaTransmision.ConvertirRoe(roe));
            case "roe-potencias":
                return Con(t, Numero(entradas, "potenciaDirecta", out double pd) ?? Numero(entradas, "potenciaReflejada", out double pr) ?? CalculadorLineaTransmision.RoeDesdePotencias(pd, pr));
            case "comparar-cables":
                return Comparar(entradas, cables);
            case "acoplador-l":
                return Con(t, Numero(entradas, "frecuenciaMhz", out double f4) ?? Numero(entradas, "resistenciaOrigenOhm", out double ro) ?? Numero(entradas, "resistenciaCargaOhm", out double rc) ?? CalculadorComplementario.AcopladorL(f4, ro, rc));
            case "bobina-carga":
                return Con(t, Numero(entradas, "frecuenciaMhz", out double f5) ?? Numero(entradas, "reactanciaCapacitivaOhm", out double xc) ?? CalculadorComplementario.BobinaDeCarga(f5, xc));
            case "radiales":
                return Con(t, Numero(entradas, "frecuenciaMhz", out double f6) ?? CalculadorComplementario.Radiales(f6, Booleano(entradas, "elevados")));
            case "horizonte":
                return Con(t, Numero(entradas, "alturaAMetros", out double ha) ?? Numero(entradas, "alturaBMetros", out double hb) ?? CalculadorComplementario.Horizonte(ha, hb));
            case "trazador-roe":
                return Trazador(entradas);
            default:
                return Con(t, ResultadoCalculo.Rechazado("tipo", "Calc_Err_TipoDesconocido"));
        }
    }

    /// <summary>Exporta un calculo como texto plano: entradas, resultados, formulas, hipotesis y avisos.</summary>
    /// <param name="nombre">Nombre del calculo.</param>
    /// <param name="tipo">Calculadora.</param>
    /// <param name="entradas">Entradas usadas.</param>
    /// <param name="resultado">Resultado.</param>
    /// <param name="notas">Notas del usuario.</param>
    /// <returns>Texto del calculo.</returns>
    public static string ExportarTexto(string nombre, string tipo, IReadOnlyDictionary<string, string> entradas, ResultadoCalculo resultado, string? notas)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        StringBuilder sb = new();
        sb.Append("RadioAficionado - ").Append(string.IsNullOrWhiteSpace(nombre) ? tipo : nombre).Append('\n');
        sb.Append("Tipo: ").Append(tipo).Append('\n');
        sb.Append("\n[Entradas]\n");
        foreach (KeyValuePair<string, string> e in entradas)
        {
            sb.Append(e.Key).Append(" = ").Append(e.Value.Replace('\n', ';')).Append('\n');
        }

        sb.Append("\n[Resultados]\n");
        if (!resultado.Valido)
        {
            sb.Append("Error: ").Append(resultado.CodigoError).Append(" (").Append(resultado.Campo).Append(")\n");
        }

        foreach (ValorCalculado v in resultado.Valores)
        {
            sb.Append(v.Clave).Append(" = ").Append(v.Valor.ToString("0.####", CultureInfo.InvariantCulture)).Append(' ').Append(v.Unidad).Append('\n');
        }

        sb.Append("\n[Formulas]\n");
        foreach (string f in resultado.Formulas)
        {
            sb.Append(f).Append('\n');
        }

        sb.Append("\n[Hipotesis]\n");
        foreach (string h in resultado.Hipotesis)
        {
            sb.Append(h).Append('\n');
        }

        if (resultado.Avisos.Count > 0)
        {
            sb.Append("\n[Avisos]\n");
            foreach (string a in resultado.Avisos)
            {
                sb.Append(a).Append('\n');
            }
        }

        if (!string.IsNullOrWhiteSpace(notas))
        {
            sb.Append("\n[Notas]\n").Append(notas).Append('\n');
        }

        return sb.ToString();
    }

    private static RespuestaCalculo Con(string tipo, ResultadoCalculo r) => new(tipo, r, null, null, null);

    private static RespuestaCalculo Yagi(IReadOnlyDictionary<string, string> e)
    {
        ResultadoCalculo? falta = Numero(e, "frecuenciaMhz", out double f);
        if (falta is not null)
        {
            return Con("yagi", falta);
        }

        ResultadoCalculo? faltaN = Numero(e, "elementos", out double n);
        if (faltaN is not null)
        {
            return Con("yagi", faltaN);
        }

        ResultadoYagi y = CalculadorAntenas.Yagi(f, (int)Math.Round(n));
        return new RespuestaCalculo("yagi", y.Resultado, y.Elementos, null, null);
    }

    private static RespuestaCalculo PerdidaLinea(IReadOnlyDictionary<string, string> e, CatalogoCables cables)
    {
        TipoCable? cable = cables.Buscar(Texto(e, "cable"));
        if (cable is null)
        {
            return Con("perdida-linea", ResultadoCalculo.Rechazado("cable", "Calc_Err_CableDesconocido"));
        }

        ResultadoCalculo? error = Numero(e, "longitudMetros", out double l);
        double frecuencia = 0;
        error ??= Numero(e, "frecuenciaMhz", out frecuencia);
        if (error is not null)
        {
            return Con("perdida-linea", error);
        }

        double? roe = OpcionalNullable(e, "roe", out ResultadoCalculo? malRoe);
        double? potencia = OpcionalNullable(e, "potenciaEntradaVatios", out ResultadoCalculo? malPot);
        ResultadoCalculo? mal = malRoe ?? malPot;
        return Con("perdida-linea", mal ?? CalculadorLineaTransmision.PerdidaDeLinea(cable, l, frecuencia, roe, potencia));
    }

    private static RespuestaCalculo Comparar(IReadOnlyDictionary<string, string> e, CatalogoCables cables)
    {
        TipoCable? a = cables.Buscar(Texto(e, "cableA"));
        TipoCable? b = cables.Buscar(Texto(e, "cableB"));
        if (a is null || b is null)
        {
            return Con("comparar-cables", ResultadoCalculo.Rechazado(a is null ? "cableA" : "cableB", "Calc_Err_CableDesconocido"));
        }

        ResultadoCalculo? error = Numero(e, "longitudMetros", out double l);
        double f = 0;
        error ??= Numero(e, "frecuenciaMhz", out f);
        if (error is not null)
        {
            return Con("comparar-cables", error);
        }

        double? roe = OpcionalNullable(e, "roe", out ResultadoCalculo? malRoe);
        return Con("comparar-cables", malRoe ?? CalculadorLineaTransmision.CompararCables(a, b, l, f, roe));
    }

    private static RespuestaCalculo Trazador(IReadOnlyDictionary<string, string> e)
    {
        double limite = Opcional(e, "limiteRoe", 2.0);
        IReadOnlyList<PuntoRoe> puntos = CalculadorComplementario.LeerPuntosRoe(Texto(e, "puntos"), out IReadOnlyList<int> malas);
        ResultadoTrazadoRoe r = CalculadorComplementario.TrazarRoe(puntos, limite, malas);
        return new RespuestaCalculo("trazador-roe", r.Resultado, null, r.Puntos, r.Rechazadas);
    }

    private static string Texto(IReadOnlyDictionary<string, string> e, string clave)
    {
        return e.TryGetValue(clave, out string? v) ? v ?? string.Empty : string.Empty;
    }

    /// <summary>Lee un numero obligatorio; devuelve un rechazo si falta o no es un numero.</summary>
    private static ResultadoCalculo? Numero(IReadOnlyDictionary<string, string> e, string clave, out double valor)
    {
        valor = 0;
        string texto = Texto(e, clave);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return ResultadoCalculo.Rechazado(clave, "Calc_Err_Falta");
        }

        if (!CatalogoCables.TryLeerNumero(texto, out valor) || !double.IsFinite(valor))
        {
            return ResultadoCalculo.Rechazado(clave, "Calc_Err_NoNumerico");
        }

        return null;
    }

    private static double Opcional(IReadOnlyDictionary<string, string> e, string clave, double porDefecto)
    {
        string texto = Texto(e, clave);
        return !string.IsNullOrWhiteSpace(texto) && CatalogoCables.TryLeerNumero(texto, out double v) ? v : porDefecto;
    }

    private static double? OpcionalNullable(IReadOnlyDictionary<string, string> e, string clave, out ResultadoCalculo? error)
    {
        error = null;
        string texto = Texto(e, clave);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        if (!CatalogoCables.TryLeerNumero(texto, out double v) || !double.IsFinite(v))
        {
            error = ResultadoCalculo.Rechazado(clave, "Calc_Err_NoNumerico");
            return null;
        }

        return v;
    }

    private static bool Booleano(IReadOnlyDictionary<string, string> e, string clave)
    {
        string t = Texto(e, clave).Trim().ToLowerInvariant();
        return t is "true" or "1" or "si" or "yes" or "on";
    }
}
