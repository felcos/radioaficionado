using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Infraestructura.HerramientasExtra;

/// <summary>Diseno de antena que se envia al simulador.</summary>
/// <param name="Tipo"><c>dipolo</c>, <c>vertical</c> o <c>yagi</c>.</param>
/// <param name="FrecuenciaMhz">Frecuencia en MHz.</param>
/// <param name="AlturaMetros">Altura sobre el suelo (dipolo: del hilo; vertical: base; yagi: boom).</param>
/// <param name="RadioHiloMm">Radio del hilo en milimetros.</param>
/// <param name="Elementos">Elementos del yagi (2 a 6); ignorado en los demas.</param>
public sealed record DisenoNec(string Tipo, double FrecuenciaMhz, double AlturaMetros, double RadioHiloMm, int Elementos);

/// <summary>Resultado de una simulacion.</summary>
/// <param name="Estado">Estado de la ejecucion externa.</param>
/// <param name="Codigo">Codigo de error traducible (<c>Nec_Err_*</c>) o null.</param>
/// <param name="ResistenciaOhm">Parte real de la impedancia de entrada.</param>
/// <param name="ReactanciaOhm">Parte imaginaria de la impedancia de entrada.</param>
/// <param name="GananciaDbi">Ganancia maxima en dB.</param>
/// <param name="Roe50">ROE respecto a 50 ohmios.</param>
/// <param name="Salida">Salida del simulador (acotada).</param>
public sealed record ResultadoSimulacion(EstadoHerramienta Estado, string? Codigo, double? ResistenciaOhm, double? ReactanciaOhm, double? GananciaDbi, double? Roe50, string Salida);

/// <summary>Genera tarjetas NEC-2 (texto) para los disenos de las calculadoras. Formato de tarjetas contrastado solo con la documentacion recordada.</summary>
public static class GeneradorTarjetasNec
{
    /// <summary>Genera el fichero de entrada del simulador.</summary>
    /// <param name="d">Diseno.</param>
    /// <param name="error">Codigo de error si el diseno no es valido.</param>
    /// <returns>Texto de las tarjetas o null si el diseno es invalido.</returns>
    public static string? Generar(DisenoNec d, out string? error)
    {
        ArgumentNullException.ThrowIfNull(d);
        error = null;
        if (!ConstantesCalculo.EsPositivo(d.FrecuenciaMhz) || !double.IsFinite(d.AlturaMetros) || d.AlturaMetros < 0.5 || !ConstantesCalculo.EsPositivo(d.RadioHiloMm))
        {
            error = "Nec_Err_Parametros";
            return null;
        }

        double radio = d.RadioHiloMm / 1000.0;
        double h = d.AlturaMetros;
        StringBuilder sb = new();
        string tipo = (d.Tipo ?? string.Empty).Trim().ToLowerInvariant();
        sb.Append("CM ").Append(tipo).Append(' ').Append(F(d.FrecuenciaMhz)).Append(" MHz\n").Append("CE\n");
        switch (tipo)
        {
            case "dipolo":
            {
                ResultadoCalculo r = CalculadorAntenas.Dipolo(d.FrecuenciaMhz, 1.0);
                double l = r.Obtener("LongitudTotal") ?? 0;
                if (!r.Valido)
                {
                    error = "Nec_Err_Parametros";
                    return null;
                }

                int seg = Impar(l, d.FrecuenciaMhz);
                sb.Append("GW 1 ").Append(seg).Append(' ').Append(F(-l / 2)).Append(" 0 ").Append(F(h)).Append(' ').Append(F(l / 2)).Append(" 0 ").Append(F(h)).Append(' ').Append(F(radio)).Append('\n');
                Cierre(sb, d.FrecuenciaMhz, 1, (seg + 1) / 2);
                break;
            }

            case "vertical":
            {
                ResultadoCalculo r = CalculadorAntenas.Vertical(d.FrecuenciaMhz, 1.0);
                double l = r.Obtener("LongitudRadiador") ?? 0;
                if (!r.Valido)
                {
                    error = "Nec_Err_Parametros";
                    return null;
                }

                int seg = Impar(l, d.FrecuenciaMhz);
                sb.Append("GW 1 ").Append(seg).Append(" 0 0 ").Append(F(h)).Append(" 0 0 ").Append(F(h + l)).Append(' ').Append(F(radio)).Append('\n');
                Cierre(sb, d.FrecuenciaMhz, 1, 1);
                break;
            }

            case "yagi":
            {
                ResultadoYagi y = CalculadorAntenas.Yagi(d.FrecuenciaMhz, d.Elementos);
                if (!y.Resultado.Valido)
                {
                    error = "Nec_Err_Parametros";
                    return null;
                }

                int etiqueta = 1;
                int excitado = 1;
                foreach (ElementoYagi e in y.Elementos)
                {
                    int seg = Impar(e.LongitudMetros, d.FrecuenciaMhz);
                    sb.Append("GW ").Append(etiqueta).Append(' ').Append(seg).Append(' ').Append(F(e.PosicionMetros)).Append(' ').Append(F(-e.LongitudMetros / 2)).Append(' ').Append(F(h))
                        .Append(' ').Append(F(e.PosicionMetros)).Append(' ').Append(F(e.LongitudMetros / 2)).Append(' ').Append(F(h)).Append(' ').Append(F(radio)).Append('\n');
                    if (e.Nombre == "Excitado")
                    {
                        excitado = etiqueta;
                    }

                    etiqueta++;
                }

                int segExcitado = Impar(y.Elementos.First(e => e.Nombre == "Excitado").LongitudMetros, d.FrecuenciaMhz);
                Cierre(sb, d.FrecuenciaMhz, excitado, (segExcitado + 1) / 2);
                break;
            }

            default:
                error = "Nec_Err_Tipo";
                return null;
        }

        return sb.ToString();
    }

    /// <summary>Lee la impedancia de entrada y la ganancia maxima del fichero de salida de un simulador NEC-2.</summary>
    /// <param name="salida">Texto del fichero de salida.</param>
    /// <returns>(resistencia, reactancia, ganancia maxima en dB); null en lo que no se pudo leer.</returns>
    public static (double? R, double? X, double? Ganancia) LeerSalida(string salida)
    {
        if (string.IsNullOrWhiteSpace(salida))
        {
            return (null, null, null);
        }

        string[] lineas = salida.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        double? r = null;
        double? x = null;
        double? gananciaMax = null;
        bool enEntrada = false;
        bool enPatron = false;
        foreach (string linea in lineas)
        {
            if (linea.Contains("ANTENNA INPUT PARAMETERS", StringComparison.OrdinalIgnoreCase))
            {
                enEntrada = true;
                enPatron = false;
                continue;
            }

            if (linea.Contains("RADIATION PATTERNS", StringComparison.OrdinalIgnoreCase))
            {
                enPatron = true;
                enEntrada = false;
                continue;
            }

            if (enEntrada && r is null)
            {
                double[] n = Numeros(linea, 11);
                if (n.Length >= 10)
                {
                    r = n[6];
                    x = n[7];
                }
            }
            else if (enPatron)
            {
                double[] n = Numeros(linea, 5);
                if (n.Length >= 5 && n[0] >= 0 && n[0] <= 360 && n[1] >= -360 && n[1] <= 360)
                {
                    double total = n[4];
                    if (total > -999 && (gananciaMax is null || total > gananciaMax))
                    {
                        gananciaMax = total;
                    }
                }
            }
        }

        return (r, x, gananciaMax);
    }

    private static void Cierre(StringBuilder sb, double mhz, int etiquetaExcitada, int segmento)
    {
        sb.Append("GE 1\n");
        sb.Append("GN 2 0 0 0 13 0.005\n");
        sb.Append("EX 0 ").Append(etiquetaExcitada).Append(' ').Append(segmento).Append(" 0 1 0\n");
        sb.Append("FR 0 1 0 0 ").Append(F(mhz)).Append(" 0\n");
        sb.Append("RP 0 19 37 1000 0 0 10 10\n");
        sb.Append("EN\n");
    }

    private static int Impar(double longitudMetros, double mhz)
    {
        double lambda = ConstantesCalculo.OndaMetrosMhz / mhz;
        int n = (int)Math.Ceiling(longitudMetros / (lambda / 20.0));
        n = Math.Clamp(n, 11, 99);
        return n % 2 == 0 ? n + 1 : n;
    }

    private static string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

    private static double[] Numeros(string linea, int maximo)
    {
        List<double> lista = new();
        foreach (string t in linea.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (lista.Count >= maximo || !double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                break;
            }

            lista.Add(v);
        }

        return lista.ToArray();
    }
}

/// <summary>
/// Adaptador opcional del simulador NEC (por ejemplo <c>nec2c</c>): escribe el fichero de entrada en una carpeta temporal privada, lo ejecuta
/// con tiempo maximo y lee impedancia y ganancia. Se desactiva solo, con mensaje, si no esta configurado o la licencia no se acepto.
/// La linea de comandos <c>-i entrada -o salida</c> no esta verificada contra la version instalada (ver PENDIENTES.md).
/// </summary>
public sealed class AdaptadorSimuladorNec
{
    /// <summary>Identificador de la herramienta para el interruptor de circuito.</summary>
    public const string IdHerramienta = "nec";

    /// <summary>Texto de licencia mostrado al activar el simulador.</summary>
    public const string LicenciaTexto = "El codigo original de NEC-2 es de dominio publico; las implementaciones libres (como nec2c) tienen licencia propia (verificar la del programa que instales). RadioAficionado no incluye ningun simulador.";

    private readonly IEjecutorHerramientaExterna _ejecutor;
    private readonly RepositorioAjustesHerramientas _ajustes;
    private readonly string _carpetaTemporal;

    /// <summary>Crea el adaptador.</summary>
    /// <param name="ejecutor">Ejecutor de herramientas externas.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <param name="carpetaTemporal">Carpeta temporal privada de la aplicacion.</param>
    public AdaptadorSimuladorNec(IEjecutorHerramientaExterna ejecutor, RepositorioAjustesHerramientas ajustes, string carpetaTemporal)
    {
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _carpetaTemporal = carpetaTemporal ?? throw new ArgumentNullException(nameof(carpetaTemporal));
    }

    /// <summary>Guarda la ruta del simulador y si se acepto su licencia.</summary>
    /// <param name="ruta">Ruta absoluta (vacia para desactivar).</param>
    /// <param name="licenciaAceptada">True si el usuario acepta la licencia mostrada.</param>
    /// <returns>Codigo de error o null si se guardo.</returns>
    public string? Configurar(string? ruta, bool licenciaAceptada)
    {
        AjustesHerramientasExternas a = _ajustes.Actual;
        if (string.IsNullOrWhiteSpace(ruta))
        {
            a.RutaNec = null;
            a.LicenciaNecAceptada = false;
            _ajustes.Guardar(a);
            return null;
        }

        if (!Path.IsPathFullyQualified(ruta) || ruta.Contains('\0', StringComparison.Ordinal) || !EjecutorHerramientaExterna.NombreEjecutableEsperado(IdHerramienta, ruta.Trim()))
        {
            return "Nec_Err_RutaInvalida";
        }

        a.RutaNec = ruta.Trim();
        a.LicenciaNecAceptada = licenciaAceptada;
        _ajustes.Guardar(a);
        _ejecutor.Reactivar(IdHerramienta);
        return null;
    }

    /// <summary>Estado: configurado, licencia aceptada, circuito.</summary>
    /// <returns>(configurado, existe, licencia aceptada, circuito abierto, ruta).</returns>
    public (bool Configurado, bool Existe, bool Licencia, bool Circuito, string? Ruta) Estado()
    {
        AjustesHerramientasExternas a = _ajustes.Actual;
        bool configurado = !string.IsNullOrWhiteSpace(a.RutaNec);
        bool existe = configurado && Path.IsPathFullyQualified(a.RutaNec!) && File.Exists(a.RutaNec);
        return (configurado, existe, a.LicenciaNecAceptada, _ejecutor.CircuitoAbierto(IdHerramienta), a.RutaNec);
    }

    /// <summary>Simula un diseno.</summary>
    /// <param name="diseno">Diseno.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado; nunca lanza por fallos del simulador.</returns>
    public async Task<ResultadoSimulacion> SimularAsync(DisenoNec diseno, CancellationToken ct)
    {
        (bool configurado, bool existe, bool licencia, bool circuito, string? ruta) = Estado();
        if (!configurado || !licencia)
        {
            return new ResultadoSimulacion(EstadoHerramienta.NoConfigurada, configurado ? "Nec_Err_LicenciaPendiente" : "Nec_Err_NoConfigurado", null, null, null, null, string.Empty);
        }

        if (!existe)
        {
            return new ResultadoSimulacion(EstadoHerramienta.NoEncontrada, "Nec_Err_NoEncontrado", null, null, null, null, string.Empty);
        }

        if (circuito)
        {
            return new ResultadoSimulacion(EstadoHerramienta.CircuitoAbierto, "Nec_Err_CircuitoAbierto", null, null, null, null, string.Empty);
        }

        string? tarjetas = GeneradorTarjetasNec.Generar(diseno, out string? error);
        if (tarjetas is null)
        {
            return new ResultadoSimulacion(EstadoHerramienta.ErrorEjecucion, error, null, null, null, null, string.Empty);
        }

        string carpeta = Path.Combine(_carpetaTemporal, "nec", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            string entrada = Path.Combine(carpeta, "entrada.nec");
            string salida = Path.Combine(carpeta, "salida.out");
            await File.WriteAllTextAsync(entrada, tarjetas, ct).ConfigureAwait(false);
            int segundos = Math.Clamp(_ajustes.Actual.TiempoMaximoNecSegundos, 5, 600);
            SolicitudHerramientaExterna solicitud = new(ruta!, new[] { "-i", entrada, "-o", salida }, carpeta, TimeSpan.FromSeconds(segundos));
            ResultadoHerramientaExterna r = await _ejecutor.EjecutarAsync(IdHerramienta, solicitud, ct).ConfigureAwait(false);
            if (r.Estado != EstadoHerramienta.Correcto)
            {
                string codigo = r.Estado == EstadoHerramienta.TiempoAgotado ? "Nec_Err_Tiempo" : "Nec_Err_Ejecucion";
                return new ResultadoSimulacion(r.Estado, codigo, null, null, null, null, string.IsNullOrWhiteSpace(r.SalidaError) ? r.Salida : r.SalidaError);
            }

            string texto = File.Exists(salida) ? await File.ReadAllTextAsync(salida, ct).ConfigureAwait(false) : r.Salida;
            (double? res, double? rea, double? gan) = GeneradorTarjetasNec.LeerSalida(texto);
            if (res is null)
            {
                return new ResultadoSimulacion(EstadoHerramienta.ErrorEjecucion, "Nec_Err_SalidaIlegible", null, null, null, null, texto.Length > 4000 ? texto[..4000] : texto);
            }

            double gamma = Math.Sqrt((Math.Pow(res.Value - 50, 2) + Math.Pow(rea ?? 0, 2)) / (Math.Pow(res.Value + 50, 2) + Math.Pow(rea ?? 0, 2)));
            double roe = gamma >= 1 ? double.PositiveInfinity : (1 + gamma) / (1 - gamma);
            return new ResultadoSimulacion(EstadoHerramienta.Correcto, null, res, rea, gan, double.IsInfinity(roe) ? null : roe, string.Empty);
        }
        finally
        {
            try
            {
                Directory.Delete(carpeta, true);
            }
            catch (IOException)
            {
                // Carpeta temporal propia: si no se puede borrar ahora, queda para la siguiente limpieza del sistema.
            }
        }
    }
}
