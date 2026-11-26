using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Calidad;

/// <summary>
/// Motor de decodificacion externo basado en <c>jt9</c> y <c>wsprd</c> de la instalacion de WSJT-X del usuario.
/// </summary>
/// <remarks>
/// <para>Licencia: WSJT-X es GPL-3.0. Se usa solo como programa aparte (un proceso por fichero, sin shell, con carpeta temporal propia);
/// nunca se enlaza ni se incluye en el repositorio ni en el instalador. No se usa la memoria compartida interna de WSJT-X.</para>
/// <para>Cada llamada copia el WAV a una carpeta temporal propia (los programas escriben ficheros junto a su entrada), ejecuta con tiempo
/// maximo y borra la carpeta siempre. Si el proceso falla, se cuelga o devuelve una salida no valida, el resultado es un fallo (nunca una
/// excepcion) y el proceso queda terminado.</para>
/// </remarks>
public sealed class MotorExternoWsjtx : IMotorDecodificacionExterno, IDisposable
{
    /// <summary>Tiempo maximo por defecto de una ejecucion.</summary>
    public static readonly TimeSpan TiempoMaximoPorDefecto = TimeSpan.FromSeconds(90);

    private static readonly IReadOnlyDictionary<ModoOperacion, (string Opcion, int Periodo)> _modosJt9 = new Dictionary<ModoOperacion, (string, int)>
    {
        [ModoOperacion.FT8] = ("-8", 15),
        [ModoOperacion.FT4] = ("-5", 7),
        [ModoOperacion.JT65] = ("-6", 60),
        [ModoOperacion.JT9] = ("-9", 60),
        [ModoOperacion.Q65] = ("-3", 60),
        [ModoOperacion.JT4] = ("-4", 60),
        [ModoOperacion.FST4] = ("-7", 60),
        [ModoOperacion.MSK144] = ("-k", 15),
        [ModoOperacion.QRA64] = ("-q", 60)
    };

    private readonly IEjecutorProcesos _ejecutor;
    private readonly InstalacionWsjtx? _instalacion;
    private readonly string? _motivoNoDisponible;
    private readonly TimeSpan _tiempoMaximo;
    private readonly SemaphoreSlim _cupo;
    private readonly string _carpetaTemporal;
    private readonly ILogger<MotorExternoWsjtx>? _logger;

    /// <summary>Crea el motor.</summary>
    /// <param name="ejecutor">Ejecutor de procesos.</param>
    /// <param name="instalacion">Instalacion detectada (nulo si no hay).</param>
    /// <param name="tiempoMaximo">Tiempo maximo por ejecucion.</param>
    /// <param name="maximoSimultaneos">Procesos externos simultaneos como maximo.</param>
    /// <param name="carpetaTemporal">Carpeta base temporal (por defecto la del sistema).</param>
    /// <param name="logger">Registro (opcional).</param>
    public MotorExternoWsjtx(
        IEjecutorProcesos ejecutor,
        InstalacionWsjtx? instalacion,
        TimeSpan? tiempoMaximo = null,
        int maximoSimultaneos = 4,
        string? carpetaTemporal = null,
        ILogger<MotorExternoWsjtx>? logger = null)
    {
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _instalacion = instalacion;
        _tiempoMaximo = tiempoMaximo ?? TiempoMaximoPorDefecto;
        _cupo = new SemaphoreSlim(Math.Clamp(maximoSimultaneos, 1, 8));
        _carpetaTemporal = carpetaTemporal ?? Path.GetTempPath();
        _logger = logger;

        _motivoNoDisponible = instalacion is null
            ? "wsjtx_no_instalado"
            : ValidadorRutaMotor.Validar(instalacion.Jt9, "jt9").Motivo;
    }

    /// <inheritdoc />
    public EstadoDisponibilidad Disponibilidad => _motivoNoDisponible is null ? EstadoDisponibilidad.Si : EstadoDisponibilidad.No(_motivoNoDisponible);

    /// <inheritdoc />
    public string? VersionDetectada => _instalacion?.Version;

    /// <inheritdoc />
    public IReadOnlyList<ModoOperacion> ModosSoportados
    {
        get
        {
            if (_motivoNoDisponible is not null)
            {
                return Array.Empty<ModoOperacion>();
            }

            List<ModoOperacion> modos = _modosJt9.Keys.ToList();
            if (_instalacion?.Wsprd is not null)
            {
                modos.Add(ModoOperacion.WSPR);
            }

            return modos;
        }
    }

    /// <summary>Indica si un modo se decodifica con <c>jt9</c> y cual es su opcion y periodo.</summary>
    /// <param name="modo">Modo.</param>
    /// <returns>Opcion y periodo, o nulo.</returns>
    public static (string Opcion, int Periodo)? ParametrosJt9(ModoOperacion modo) =>
        _modosJt9.TryGetValue(modo, out (string Opcion, int Periodo) p) ? p : null;

    /// <inheritdoc />
    public async Task<ResultadoMotorExterno> DecodificarAsync(string rutaWav, ModoOperacion modo, int profundidad, CancellationToken ct = default)
    {
        if (_motivoNoDisponible is not null || _instalacion is null)
        {
            return Fallo(_motivoNoDisponible ?? "wsjtx_no_instalado", 0);
        }

        string nombre = Path.GetFileNameWithoutExtension(rutaWav);
        string extension = Path.GetExtension(rutaWav).ToLowerInvariant();
        string? idPeriodo = NormalizarIdPeriodo(nombre);
        if (idPeriodo is null || extension is not (".wav" or ".c2"))
        {
            return Fallo("nombre_de_fichero_no_valido", 0);
        }

        if (!File.Exists(rutaWav))
        {
            return Fallo("fichero_no_encontrado", 0);
        }

        await _cupo.WaitAsync(ct).ConfigureAwait(false);
        string carpeta = Path.Combine(_carpetaTemporal, "ra-motor-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(carpeta);
            string copia = Path.Combine(carpeta, nombre + extension);
            File.Copy(rutaWav, copia, true);

            if (modo == ModoOperacion.WSPR)
            {
                return await EjecutarWsprdAsync(copia, idPeriodo, profundidad, carpeta, ct).ConfigureAwait(false);
            }

            if (!_modosJt9.TryGetValue(modo, out (string Opcion, int Periodo) p))
            {
                return Fallo("modo_no_soportado", 0);
            }

            List<string> argumentos = new()
            {
                p.Opcion,
                "-p", p.Periodo.ToString(CultureInfo.InvariantCulture),
                "-d", Math.Clamp(profundidad, 1, 3).ToString(CultureInfo.InvariantCulture),
                "-a", carpeta,
                "-t", carpeta,
                copia
            };

            ResultadoProceso r = await _ejecutor.EjecutarAsync(_instalacion.Jt9!, argumentos, carpeta, _tiempoMaximo, ct).ConfigureAwait(false);
            if (r.NoSePudoLanzar)
            {
                return Fallo("no_se_pudo_lanzar", r.Segundos);
            }

            if (r.TiempoAgotado)
            {
                _logger?.LogWarning("jt9 supero el tiempo maximo sobre {Fichero}; proceso terminado.", nombre);
                return Fallo("tiempo_agotado", r.Segundos);
            }

            if (r.CodigoSalida != 0)
            {
                return Fallo("codigo_de_salida_" + r.CodigoSalida.ToString(CultureInfo.InvariantCulture), r.Segundos);
            }

            ParserSalidaWsjtx.Resultado parseo = ParserSalidaWsjtx.ParsearJt9(r.Salida, idPeriodo, modo);
            if (!parseo.Terminado)
            {
                return Fallo("salida_no_valida", r.Segundos);
            }

            return new ResultadoMotorExterno(parseo.Mensajes, false, null, r.Segundos);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "No se pudo preparar la carpeta temporal del motor externo.");
            return Fallo("error_de_carpeta_temporal", 0);
        }
        finally
        {
            _cupo.Release();
            BorrarCarpeta(carpeta);
        }
    }

    private async Task<ResultadoMotorExterno> EjecutarWsprdAsync(string copia, string idPeriodo, int profundidad, string carpeta, CancellationToken ct)
    {
        if (_instalacion?.Wsprd is null)
        {
            return Fallo("wsprd_no_disponible", 0);
        }

        const double dialMHz = 0.0;
        List<string> argumentos = new() { "-a", carpeta, "-f", dialMHz.ToString("0.0", CultureInfo.InvariantCulture) };
        if (profundidad >= 3)
        {
            argumentos.Add("-d");
        }

        argumentos.Add(copia);
        ResultadoProceso r = await _ejecutor.EjecutarAsync(_instalacion.Wsprd, argumentos, carpeta, _tiempoMaximo, ct).ConfigureAwait(false);
        if (r.NoSePudoLanzar)
        {
            return Fallo("no_se_pudo_lanzar", r.Segundos);
        }

        if (r.TiempoAgotado)
        {
            return Fallo("tiempo_agotado", r.Segundos);
        }

        if (r.CodigoSalida != 0)
        {
            return Fallo("codigo_de_salida_" + r.CodigoSalida.ToString(CultureInfo.InvariantCulture), r.Segundos);
        }

        ParserSalidaWsjtx.Resultado parseo = ParserSalidaWsjtx.ParsearWsprd(r.Salida, idPeriodo, dialMHz);
        if (!parseo.Terminado)
        {
            return Fallo("salida_no_valida", r.Segundos);
        }

        return new ResultadoMotorExterno(parseo.Mensajes, false, null, r.Segundos);
    }

    /// <summary>
    /// Normaliza el nombre de un fichero a un periodo <c>YYMMDD_HHMMSS</c>: acepta <c>YYMMDD_HHMMSS</c> (FT8, FT4...) y <c>YYMMDD_HHMM</c>
    /// (WSPR, al que anade los segundos 00).
    /// </summary>
    /// <param name="nombre">Nombre sin extension.</param>
    /// <returns>Periodo, o nulo si el nombre no sigue el patron.</returns>
    public static string? NormalizarIdPeriodo(string nombre)
    {
        if (nombre.Length is not (11 or 13) || nombre[6] != '_' || !nombre.Where((c, i) => i != 6).All(char.IsAsciiDigit))
        {
            return null;
        }

        return nombre.Length == 11 ? nombre + "00" : nombre;
    }

    private static ResultadoMotorExterno Fallo(string motivo, double segundos) => new(Array.Empty<MensajeReferencia>(), true, motivo, segundos);

    private static void BorrarCarpeta(string carpeta)
    {
        for (int intento = 0; intento < 3; intento++)
        {
            try
            {
                if (Directory.Exists(carpeta))
                {
                    Directory.Delete(carpeta, true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>Libera el motor: termina los procesos externos vivos (si el ejecutor es el real).</summary>
    public void Dispose()
    {
        if (_ejecutor is IDisposable disposable)
        {
            disposable.Dispose();
        }

        _cupo.Dispose();
    }
}

/// <summary>Obtiene los tonos de FT8 con <c>ft8code</c> de la instalacion de WSJT-X del usuario (programa aparte, opcional).</summary>
public sealed class CodificadorTonosFt8Externo : ICodificadorTonos
{
    private static readonly System.Text.RegularExpressions.Regex _lineaMensaje = new(@"^\s*1\.\s+(?<m>.*?)\s{2,}(?<d>.*?)\s{2,}", System.Text.RegularExpressions.RegexOptions.Compiled);

    private readonly IEjecutorProcesos _ejecutor;
    private readonly InstalacionWsjtx? _instalacion;

    /// <summary>Crea el codificador.</summary>
    /// <param name="ejecutor">Ejecutor de procesos.</param>
    /// <param name="instalacion">Instalacion detectada (nulo si no hay).</param>
    public CodificadorTonosFt8Externo(IEjecutorProcesos ejecutor, InstalacionWsjtx? instalacion)
    {
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _instalacion = instalacion;
    }

    /// <inheritdoc />
    public EstadoDisponibilidad Disponibilidad =>
        _instalacion?.Ft8code is null
            ? EstadoDisponibilidad.No(_instalacion is null ? "wsjtx_no_instalado" : "ft8code_no_encontrado")
            : ValidadorRutaMotor.Validar(_instalacion.Ft8code, "ft8code");

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>?> CodificarAsync(ModoOperacion modo, string mensaje, CancellationToken ct = default)
    {
        if (modo != ModoOperacion.FT8 || !Disponibilidad.Disponible || string.IsNullOrWhiteSpace(mensaje) || mensaje.Length > 37)
        {
            return null;
        }

        string carpeta = Path.Combine(Path.GetTempPath(), "ra-ft8code-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(carpeta);
            ResultadoProceso r = await _ejecutor.EjecutarAsync(_instalacion!.Ft8code!, new[] { mensaje }, carpeta, TimeSpan.FromSeconds(20), ct).ConfigureAwait(false);
            return r.CodigoSalida == 0 && !r.TiempoAgotado && !r.NoSePudoLanzar ? ParsearTonos(r.Salida, mensaje) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            try
            {
                if (Directory.Exists(carpeta))
                {
                    Directory.Delete(carpeta, true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Carpeta temporal propia: un fallo al borrar no cambia el resultado.
            }
        }
    }

    /// <summary>
    /// Interpreta la salida de <c>ft8code</c>: comprueba que el mensaje se decodifica igual (columna "Decoded") y devuelve los 79 tonos
    /// de la linea posterior a "Channel symbols".
    /// </summary>
    /// <param name="salida">Salida del programa.</param>
    /// <param name="mensaje">Mensaje enviado.</param>
    /// <returns>79 tonos o nulo si la salida no es valida.</returns>
    public static IReadOnlyList<int>? ParsearTonos(string salida, string mensaje)
    {
        string[] lineas = salida.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        int indice = Array.FindIndex(lineas, l => l.Contains("Channel symbols", StringComparison.Ordinal));
        if (indice < 0 || indice + 2 >= lineas.Length)
        {
            return null;
        }

        bool coincide = false;
        foreach (string linea in lineas)
        {
            System.Text.RegularExpressions.Match m = _lineaMensaje.Match(linea);
            if (m.Success)
            {
                string pedido = string.Join(' ', mensaje.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
                coincide = string.Equals(m.Groups["m"].Value.Trim(), pedido, StringComparison.Ordinal)
                    && string.Equals(m.Groups["d"].Value.Trim(), pedido, StringComparison.Ordinal);
                break;
            }
        }

        if (!coincide)
        {
            return null;
        }

        string digitos = new(lineas[indice + 2].Where(char.IsAsciiDigit).ToArray());
        if (digitos.Length != 79)
        {
            return null;
        }

        return digitos.Select(c => c - '0').ToList();
    }
}
