using System.Globalization;

namespace RadioAficionado.PruebasHardware.Cli;

/// <summary>Argumentos de la linea de ordenes ya analizados (analisis propio, sin paquetes de terceros).</summary>
public sealed class ArgumentosPruebas
{
    /// <summary>Opciones que llevan valor.</summary>
    private static readonly HashSet<string> _conValor = new(StringComparer.OrdinalIgnoreCase)
    {
        "--idioma", "--muestras", "--referencia-hz", "--referencia-mhz", "--tasa-sdr", "--duracion-captura", "--reproducir", "--rig",
        "--resultados", "--pendientes", "--sesion", "--destino", "--adaptador", "--indicativo", "--horas", "--escala", "--grabar-en", "--web"
    };

    /// <summary>Opciones sin valor.</summary>
    private static readonly HashSet<string> _booleanas = new(StringComparer.OrdinalIgnoreCase)
    {
        "--simulado", "--solo-lectura", "--larga", "--transmitir", "--grabar", "--incluir-registros", "--incluir-capturas",
        "--incluir-indicativo", "--ayuda", "-h", "--help"
    };

    /// <summary>Opciones que NUNCA se aceptan porque llevarian credenciales al historial del terminal (Art. 6).</summary>
    private static readonly string[] _prohibidas =
    {
        "--clave", "--password", "--pass", "--passwd", "--pwd", "--contrasena", "--token", "--usuario", "--user", "--secret", "--secreto", "--apikey", "--api-key"
    };

    private readonly Dictionary<string, string> _valores = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _banderas = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Orden (entorno, rig, ptt, sdr, latencia, remoto, guiada...).</summary>
    public string Orden { get; private set; } = string.Empty;

    /// <summary>Argumentos posicionales tras la orden (por ejemplo el escenario de guiada).</summary>
    public List<string> Posicionales { get; } = new();

    /// <summary>Error de uso (null si todo es correcto).</summary>
    public string? Error { get; private set; }

    /// <summary>True si se intento pasar una credencial por argumento.</summary>
    public bool CredencialPorArgumento { get; private set; }

    /// <summary>Analiza los argumentos.</summary>
    /// <param name="args">Argumentos.</param>
    /// <returns>Argumentos analizados.</returns>
    public static ArgumentosPruebas Analizar(IReadOnlyList<string> args)
    {
        ArgumentosPruebas r = new();

        // El idioma se lee antes que nada para que hasta los errores de uso salgan en el idioma pedido.
        for (int k = 0; k + 1 < args.Count; k++)
        {
            if (string.Equals(args[k], "--idioma", StringComparison.OrdinalIgnoreCase))
            {
                r._valores["--idioma"] = args[k + 1];
            }
        }

        for (int i = 0; i < args.Count; i++)
        {
            string a = args[i];
            string nombre = a.Contains('=', StringComparison.Ordinal) && a.StartsWith("--", StringComparison.Ordinal) ? a[..a.IndexOf('=', StringComparison.Ordinal)] : a;

            if (_prohibidas.Contains(nombre, StringComparer.OrdinalIgnoreCase))
            {
                r.CredencialPorArgumento = true;
                r.Error = "credencial";
                return r;
            }

            if (_booleanas.Contains(nombre))
            {
                r._banderas.Add(nombre.ToLowerInvariant());
            }
            else if (_conValor.Contains(nombre))
            {
                if (a.Contains('=', StringComparison.Ordinal))
                {
                    r._valores[nombre] = a[(a.IndexOf('=', StringComparison.Ordinal) + 1)..];
                }
                else if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    r._valores[nombre] = args[++i];
                }
                else
                {
                    r.Error = "falta_valor:" + nombre;
                    return r;
                }
            }
            else if (a.StartsWith("--", StringComparison.Ordinal))
            {
                r.Error = "opcion_desconocida:" + a;
                return r;
            }
            else if (r.Orden.Length == 0)
            {
                r.Orden = a.ToLowerInvariant();
            }
            else
            {
                r.Posicionales.Add(a);
            }
        }

        return r;
    }

    /// <summary>True si la bandera esta presente.</summary>
    /// <param name="nombre">Nombre con guiones.</param>
    /// <returns>True si esta.</returns>
    public bool Tiene(string nombre) => _banderas.Contains(nombre);

    /// <summary>Valor de una opcion o null.</summary>
    /// <param name="nombre">Nombre con guiones.</param>
    /// <returns>Valor o null.</returns>
    public string? Valor(string nombre) => _valores.TryGetValue(nombre, out string? v) ? v : null;

    /// <summary>Valor numerico de una opcion (cultura invariante) o null si falta o no es valido.</summary>
    /// <param name="nombre">Nombre con guiones.</param>
    /// <returns>Valor o null.</returns>
    public double? Numero(string nombre)
        => Valor(nombre) is { } texto && double.TryParse(texto.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null;
}
