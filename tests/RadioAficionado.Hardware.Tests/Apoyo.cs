using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Entorno;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Pruebas;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.Hardware.Tests;

/// <summary>
/// Atributo de las pruebas que necesitan hardware real: se salta solo (nunca falla) si falta la variable de entorno del dispositivo
/// y, si la prueba transmite, tambien si falta <c>RA_HW_PERMITIR_TX=SI</c>. El motivo del salto lleva el identificador HW-*, de modo
/// que el resumen de <c>dotnet test</c> lista cada una como "no probada".
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactHardwareAttribute : FactAttribute
{
    /// <summary>Crea el atributo con el entorno real del proceso.</summary>
    /// <param name="idPrueba">Identificador HW-* de la prueba que cubre.</param>
    /// <param name="variable">Variable de entorno que indica que el dispositivo esta (RA_HW_RIG, RA_HW_SDR, RA_HW_ANDROID...).</param>
    /// <param name="requiereTransmision">True si la prueba transmite (exige ademas RA_HW_PERMITIR_TX=SI).</param>
    public FactHardwareAttribute(string idPrueba, string variable, bool requiereTransmision = false)
        : this(idPrueba, variable, requiereTransmision, nombre => Environment.GetEnvironmentVariable(nombre))
    {
    }

    /// <summary>Crea el atributo con un lector de entorno propio (para probar el propio atributo).</summary>
    /// <param name="idPrueba">Identificador HW-*.</param>
    /// <param name="variable">Variable del dispositivo.</param>
    /// <param name="requiereTransmision">True si transmite.</param>
    /// <param name="leerEntorno">Lector de variables.</param>
    public FactHardwareAttribute(string idPrueba, string variable, bool requiereTransmision, Func<string, string?> leerEntorno)
    {
        if (string.IsNullOrWhiteSpace(leerEntorno(variable)))
        {
            Skip = $"{idPrueba} no probada: falta la variable {variable} (hardware no disponible).";
        }
        else if (requiereTransmision && !string.Equals(leerEntorno("RA_HW_PERMITIR_TX"), "SI", StringComparison.OrdinalIgnoreCase))
        {
            Skip = $"{idPrueba} no probada: transmite y falta RA_HW_PERMITIR_TX=SI.";
        }
    }
}

/// <summary>Interactor con respuestas guionizadas: registra lo que se muestra y lo que se pregunta.</summary>
public sealed class InteractorGuionizado : IInteractor
{
    private readonly Queue<string?> _respuestas;

    /// <summary>Crea el interactor.</summary>
    /// <param name="respuestas">Respuestas en orden; al agotarse devuelve null (fin de entrada).</param>
    public InteractorGuionizado(params string?[] respuestas)
    {
        _respuestas = new Queue<string?>(respuestas);
    }

    /// <summary>Todo lo mostrado.</summary>
    public List<string> Mostrado { get; } = new();

    /// <summary>Todas las preguntas hechas.</summary>
    public List<string> Preguntas { get; } = new();

    /// <inheritdoc />
    public void Mostrar(string texto) => Mostrado.Add(texto);

    /// <inheritdoc />
    public string? Preguntar(string texto, TipoPregunta tipo, string? respuestaSugerida = null)
    {
        Preguntas.Add(texto);
        return _respuestas.Count == 0 ? null : _respuestas.Dequeue();
    }
}

/// <summary>Construye contextos de prueba contra dispositivos simulados.</summary>
public static class Fabrica
{
    /// <summary>Crea un contexto simulado.</summary>
    /// <param name="sim">Entorno simulado creado.</param>
    /// <param name="transmitir">True si el usuario da la orden de transmitir.</param>
    /// <param name="soloLectura">True para solo lectura.</param>
    /// <param name="interactor">Interactor (por defecto el simulado).</param>
    /// <param name="idioma">es o en.</param>
    /// <param name="escala">Escala del reloj virtual.</param>
    /// <param name="opciones">Opciones de la ejecucion.</param>
    /// <param name="simulado">False para ejecutar con interactor propio sin marcarlo como simulado (la variable de permiso se exige).</param>
    /// <param name="entorno">Lector de variables de entorno.</param>
    /// <returns>Contexto.</returns>
    public static ContextoPruebas Sim(
        out EntornoSimulado sim,
        bool transmitir = true,
        bool soloLectura = false,
        IInteractor? interactor = null,
        string idioma = "es",
        double escala = 0.1,
        OpcionesEjecucion? opciones = null,
        bool simulado = true,
        Func<string, string?>? entorno = null)
    {
        Traductor t = new(idioma);
        RelojReal reloj = new(escala);
        sim = new EntornoSimulado(reloj);
        return new ContextoPruebas
        {
            Simulado = simulado,
            SoloLectura = soloLectura,
            OrdenTransmitir = transmitir,
            Interactor = interactor ?? new InteractorSimulado(),
            Traductor = t,
            Reloj = reloj,
            Dispositivos = sim,
            Fallos = sim,
            VerificadorEntorno = new VerificadorEntornoSimulado(t),
            LeerEntorno = entorno ?? (_ => null),
            Opciones = opciones ?? new OpcionesEjecucion { TasaSdrHz = 1_000_000, DuracionCapturaSegundos = 1 },
            Web = new ComprobadorWebSimulado(true)
        };
    }

    /// <summary>Busca la raiz del repositorio subiendo desde la carpeta de pruebas.</summary>
    /// <returns>Ruta de la raiz.</returns>
    public static string Raiz()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    /// <summary>Crea una carpeta temporal unica.</summary>
    /// <returns>Ruta de la carpeta.</returns>
    public static string CarpetaTemporal()
    {
        string ruta = Path.Combine(Path.GetTempPath(), "ra-pruebas-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ruta);
        return ruta;
    }

    /// <summary>Resultado de prueba de ejemplo.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="estado">Estado.</param>
    /// <param name="simulado">True si simulado.</param>
    /// <param name="nota">Nota.</param>
    /// <returns>El resultado.</returns>
    public static ResultadoPrueba Resultado(string id, EstadoPrueba estado, bool simulado = false, string? nota = null)
        => new(id, estado, "2026-11-25T10:00:00.0000000+00:00", "ra-pruebas 1.0.0", "TestOS / X64",
            new List<Medida> { new("p95", 12.5, "ms") }, new Dictionary<string, string> { ["modelo_radio"] = "Dummy" }, nota, simulado);
}
