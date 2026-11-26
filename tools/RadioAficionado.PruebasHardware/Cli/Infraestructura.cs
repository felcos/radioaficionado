using System.Diagnostics;
using System.Globalization;

namespace RadioAficionado.PruebasHardware.Cli;

/// <summary>
/// Reloj de la herramienta. Permite ejecutar el mismo plan en modo simulado con el tiempo comprimido (escala menor que 1): una
/// espera de 10 s virtuales dura 10 s multiplicado por la escala. Todos los tiempos que se informan son virtuales.
/// </summary>
public interface IReloj
{
    /// <summary>Tiempo virtual transcurrido desde que se creo el reloj.</summary>
    TimeSpan Transcurrido { get; }

    /// <summary>Instante virtual actual.</summary>
    DateTimeOffset Ahora { get; }

    /// <summary>Espera un tiempo virtual.</summary>
    /// <param name="duracion">Duracion virtual.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task EsperarAsync(TimeSpan duracion, CancellationToken ct = default);
}

/// <summary>
/// Reloj real con escala opcional (1 = tiempo real). Con escala menor que 1 (modo simulado y pruebas) las esperas las sirve un hilo
/// de vigilancia con espera activa, porque los temporizadores del sistema (de unos 15 ms en Windows) no sirven para comprimir el tiempo.
/// </summary>
public sealed class RelojReal : IReloj
{
    private readonly Stopwatch _cronometro = Stopwatch.StartNew();
    private readonly DateTimeOffset _inicio = DateTimeOffset.UtcNow;
    private readonly double _escala;
    private readonly object _bloqueo = new();
    private readonly List<(long Vence, TaskCompletionSource Tcs)> _esperas = new();
    private Thread? _hilo;

    /// <summary>Crea el reloj.</summary>
    /// <param name="escala">Fraccion del tiempo real que dura un tiempo virtual (0,01 = cien veces mas rapido). Entre 0,001 y 1.</param>
    public RelojReal(double escala = 1.0)
    {
        _escala = Math.Clamp(escala, 0.001, 1.0);
    }

    /// <inheritdoc />
    public TimeSpan Transcurrido => TimeSpan.FromTicks(TicksVirtuales());

    /// <inheritdoc />
    public DateTimeOffset Ahora => _inicio + Transcurrido;

    /// <inheritdoc />
    public Task EsperarAsync(TimeSpan duracion, CancellationToken ct = default)
    {
        if (duracion <= TimeSpan.Zero)
        {
            return Task.CompletedTask;
        }

        if (_escala >= 1.0)
        {
            return Task.Delay(duracion, ct);
        }

        ct.ThrowIfCancellationRequested();
        TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (long Vence, TaskCompletionSource Tcs) espera = (TicksVirtuales() + duracion.Ticks, tcs);
        lock (_bloqueo)
        {
            _esperas.Add(espera);
            if (_hilo is null)
            {
                _hilo = new Thread(Vigilar) { IsBackground = true, Name = "ra-pruebas-reloj" };
                _hilo.Start();
            }
        }

        if (ct.CanBeCanceled)
        {
            ct.Register(() =>
            {
                lock (_bloqueo)
                {
                    _esperas.Remove(espera);
                }

                tcs.TrySetCanceled(ct);
            });
        }

        return tcs.Task;
    }

    private long TicksVirtuales() => (long)(_cronometro.Elapsed.Ticks / _escala);

    private void Vigilar()
    {
        SpinWait espera = default;
        int vaciosSeguidos = 0;
        while (true)
        {
            List<TaskCompletionSource>? vencidas = null;
            bool hay;
            lock (_bloqueo)
            {
                hay = _esperas.Count > 0;
                if (hay)
                {
                    long ahora = TicksVirtuales();
                    for (int i = _esperas.Count - 1; i >= 0; i--)
                    {
                        if (_esperas[i].Vence <= ahora)
                        {
                            (vencidas ??= new List<TaskCompletionSource>()).Add(_esperas[i].Tcs);
                            _esperas.RemoveAt(i);
                        }
                    }
                }
            }

            if (vencidas is not null)
            {
                foreach (TaskCompletionSource t in vencidas)
                {
                    t.TrySetResult();
                }
            }

            if (!hay)
            {
                vaciosSeguidos++;
                Thread.Sleep(vaciosSeguidos > 50 ? 5 : 1);
            }
            else
            {
                vaciosSeguidos = 0;
                espera.SpinOnce(-1);
            }
        }
    }
}

/// <summary>Tipo de pregunta que la herramienta hace al usuario.</summary>
public enum TipoPregunta
{
    /// <summary>Texto libre.</summary>
    Libre = 0,

    /// <summary>Comprobacion si/no/no se.</summary>
    Comprobacion = 1,

    /// <summary>Confirmacion escrita (transmision).</summary>
    Confirmacion = 2,

    /// <summary>Pulsar Intro para seguir.</summary>
    Continuar = 3,

    /// <summary>Dato secreto: no se muestra ni se registra.</summary>
    Secreto = 4
}

/// <summary>Respuesta interpretada a una comprobacion manual.</summary>
public enum RespuestaManual
{
    /// <summary>Si, cumple.</summary>
    Si = 0,

    /// <summary>No cumple.</summary>
    No = 1,

    /// <summary>No lo se u omitir: la prueba queda no probada.</summary>
    Omitir = 2,

    /// <summary>El usuario interrumpio (fin de entrada o cancelacion).</summary>
    Interrumpido = 3
}

/// <summary>Entrada y salida con el usuario (consola real, simulada o de pruebas).</summary>
public interface IInteractor
{
    /// <summary>Muestra un texto.</summary>
    /// <param name="texto">Texto.</param>
    void Mostrar(string texto);

    /// <summary>Hace una pregunta y devuelve lo escrito (null si se acabo la entrada).</summary>
    /// <param name="texto">Pregunta.</param>
    /// <param name="tipo">Tipo.</param>
    /// <param name="respuestaSugerida">Respuesta correcta esperada (solo la usa el interactor simulado).</param>
    /// <returns>Texto escrito o null.</returns>
    string? Preguntar(string texto, TipoPregunta tipo, string? respuestaSugerida = null);
}

/// <summary>Interpreta respuestas escritas a una comprobacion manual (es y en).</summary>
public static class InterpreteRespuestas
{
    /// <summary>Interpreta una respuesta.</summary>
    /// <param name="texto">Lo que escribio el usuario (null si se acabo la entrada).</param>
    /// <returns>Respuesta interpretada; lo no reconocido es <see cref="RespuestaManual.Omitir"/> (nunca se da por superado).</returns>
    public static RespuestaManual Interpretar(string? texto)
    {
        if (texto is null)
        {
            return RespuestaManual.Interrumpido;
        }

        string t = texto.Trim().ToLowerInvariant();
        if (t is "s" or "si" or "sí" or "y" or "yes" or "ok")
        {
            return RespuestaManual.Si;
        }

        if (t is "n" or "no")
        {
            return RespuestaManual.No;
        }

        return RespuestaManual.Omitir;
    }
}

/// <summary>Interactor de consola (entrada y salida estandar).</summary>
public sealed class InteractorConsola : IInteractor
{
    private readonly TextReader _entrada;
    private readonly TextWriter _salida;

    /// <summary>Crea el interactor.</summary>
    /// <param name="entrada">Entrada.</param>
    /// <param name="salida">Salida.</param>
    public InteractorConsola(TextReader entrada, TextWriter salida)
    {
        _entrada = entrada;
        _salida = salida;
    }

    /// <inheritdoc />
    public void Mostrar(string texto) => _salida.WriteLine(texto);

    /// <inheritdoc />
    public string? Preguntar(string texto, TipoPregunta tipo, string? respuestaSugerida = null)
    {
        _salida.Write(texto + " ");
        _salida.Flush();

        if (tipo == TipoPregunta.Secreto && ReferenceEquals(_entrada, Console.In) && !Console.IsInputRedirected)
        {
            return LeerSinEco();
        }

        string? linea = _entrada.ReadLine();
        return linea;
    }

    private string LeerSinEco()
    {
        System.Text.StringBuilder acumulado = new();
        while (true)
        {
            ConsoleKeyInfo tecla = Console.ReadKey(intercept: true);
            if (tecla.Key == ConsoleKey.Enter)
            {
                _salida.WriteLine();
                return acumulado.ToString();
            }

            if (tecla.Key == ConsoleKey.Backspace)
            {
                if (acumulado.Length > 0)
                {
                    acumulado.Length--;
                }
            }
            else if (!char.IsControl(tecla.KeyChar))
            {
                acumulado.Append(tecla.KeyChar);
            }
        }
    }
}

/// <summary>
/// Interactor del modo simulado: responde solo (si a las comprobaciones, la frase correcta a la confirmacion) para recorrer todo el
/// circuito sin intervencion. Nunca se usa con hardware real.
/// </summary>
public sealed class InteractorSimulado : IInteractor
{
    private readonly TextWriter? _salida;

    /// <summary>Crea el interactor simulado.</summary>
    /// <param name="salida">Salida opcional para mostrar lo que se pregunta.</param>
    public InteractorSimulado(TextWriter? salida = null)
    {
        _salida = salida;
    }

    /// <summary>Respuestas dadas (para pruebas y trazas).</summary>
    public List<string> Respuestas { get; } = new();

    /// <inheritdoc />
    public void Mostrar(string texto) => _salida?.WriteLine(texto);

    /// <inheritdoc />
    public string? Preguntar(string texto, TipoPregunta tipo, string? respuestaSugerida = null)
    {
        string respuesta = tipo switch
        {
            TipoPregunta.Confirmacion => respuestaSugerida ?? string.Empty,
            TipoPregunta.Libre => respuestaSugerida ?? string.Empty,
            TipoPregunta.Comprobacion => "s",
            TipoPregunta.Continuar => string.Empty,
            TipoPregunta.Secreto => string.Empty,
            _ => string.Empty
        };

        Respuestas.Add(respuesta);
        _salida?.WriteLine(texto + " [simulado: " + (tipo == TipoPregunta.Secreto ? "(oculto)" : respuesta) + "]");
        return respuesta;
    }
}

/// <summary>Estadistica sencilla (mediana y percentiles por rango mas cercano).</summary>
public static class Estadistica
{
    /// <summary>Percentil por rango mas cercano.</summary>
    /// <param name="valores">Valores (no hace falta que esten ordenados).</param>
    /// <param name="percentil">Percentil de 0 a 100.</param>
    /// <returns>El valor o NaN si no hay valores.</returns>
    public static double Percentil(IReadOnlyList<double> valores, double percentil)
    {
        if (valores.Count == 0)
        {
            return double.NaN;
        }

        double[] ordenados = valores.OrderBy(v => v).ToArray();
        int rango = (int)Math.Ceiling(percentil / 100.0 * ordenados.Length);
        rango = Math.Clamp(rango, 1, ordenados.Length);
        return ordenados[rango - 1];
    }

    /// <summary>Mediana.</summary>
    /// <param name="valores">Valores.</param>
    /// <returns>Mediana o NaN.</returns>
    public static double Mediana(IReadOnlyList<double> valores)
    {
        if (valores.Count == 0)
        {
            return double.NaN;
        }

        double[] o = valores.OrderBy(v => v).ToArray();
        int m = o.Length / 2;
        return o.Length % 2 == 1 ? o[m] : (o[m - 1] + o[m]) / 2.0;
    }

    /// <summary>Formatea un numero con cultura invariante.</summary>
    /// <param name="valor">Valor.</param>
    /// <param name="decimales">Decimales.</param>
    /// <returns>Texto.</returns>
    public static string Formato(double valor, int decimales = 1)
        => valor.ToString("F" + decimales, CultureInfo.InvariantCulture);
}
