using System.Text;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Firma ADIF para LoTW invocando la herramienta oficial TQSL como proceso externo.
/// </summary>
/// <remarks>
/// <para>NO reimplementa la criptografía de firma. Lanza TQSL sin shell, con <c>ArgumentList</c>, sin entrada
/// interactiva, con tiempo máximo y mata el proceso al expirar. Los ficheros temporales (ADIF de entrada y .tq8
/// de salida) viven en una carpeta privada por operación que se borra siempre, incluso ante errores.</para>
/// <para>NO VERIFICADO: las banderas de la plantilla por defecto (ver
/// <see cref="ConfiguracionLoTW.PlantillaArgumentosTqslPorDefecto"/>), los códigos de salida de TQSL
/// (se asume 0 = correcto y 8 = correcto con contactos omitidos) y los textos de error que se usan para
/// distinguir un certificado caducado. TQSL no está instalado en el equipo de desarrollo; la prueba real
/// está anotada en PENDIENTES.md.</para>
/// </remarks>
public sealed class FirmadorTqsl : IFirmadorLoTW
{
    private const int CodigoSalidaCorrecto = 0;
    private const int CodigoSalidaCorrectoConOmitidos = 8;

    private static readonly string[] _pistasCertificado =
    {
        "expired", "caduc", "no certificate", "no valid certificate", "certificate", "passphrase", "password", "no private key"
    };

    private readonly ConfiguracionLoTW _configuracion;
    private readonly IEjecutorProcesos _ejecutor;
    private readonly ILogger<FirmadorTqsl> _logger;
    private readonly string _carpetaBase;
    private readonly EntornoDeteccionTqsl? _entorno;

    /// <summary>
    /// Inicializa el firmador.
    /// </summary>
    /// <param name="configuracion">Configuración de LoTW (ruta de TQSL, plantilla y ubicaciones).</param>
    /// <param name="ejecutor">Ejecutor de procesos externos.</param>
    /// <param name="logger">Logger (nunca recibe contenido ADIF ni credenciales).</param>
    /// <param name="carpetaBase">Carpeta privada para temporales; por defecto una subcarpeta del directorio temporal del usuario.</param>
    /// <param name="entorno">Entorno de detección de TQSL; por defecto el del sistema.</param>
    public FirmadorTqsl(
        ConfiguracionLoTW configuracion,
        IEjecutorProcesos ejecutor,
        ILogger<FirmadorTqsl> logger,
        string? carpetaBase = null,
        EntornoDeteccionTqsl? entorno = null)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(ejecutor);
        ArgumentNullException.ThrowIfNull(logger);

        _configuracion = configuracion;
        _ejecutor = ejecutor;
        _logger = logger;
        _carpetaBase = string.IsNullOrWhiteSpace(carpetaBase)
            ? Path.Combine(Path.GetTempPath(), "RadioAficionado", "tqsl")
            : carpetaBase;
        _entorno = entorno;
    }

    /// <inheritdoc />
    public async Task<ResultadoFirma> FirmarAsync(string contenidoAdif, string? indicativoPropio, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(contenidoAdif))
        {
            return Fallo(ErrorFirma.EntradaInvalida, "No hay contactos que firmar: el ADIF está vacío.");
        }

        string indicativo = string.IsNullOrWhiteSpace(indicativoPropio) ? _configuracion.IndicativoPropio : indicativoPropio;
        string? ubicacion = string.IsNullOrWhiteSpace(indicativo)
            ? _configuracion.NombreUbicacionTqsl
            : _configuracion.ObtenerUbicacion(indicativo);

        if (string.IsNullOrWhiteSpace(ubicacion))
        {
            string quien = string.IsNullOrWhiteSpace(indicativo) ? "tu indicativo" : indicativo;
            return Fallo(
                ErrorFirma.UbicacionNoConfigurada,
                $"No hay ubicación de estación de TQSL configurada para {quien}. Crea la ubicación en TQSL (Estaciones) e indica su nombre en la configuración de LoTW.");
        }

        string? ejecutable = DetectorTqsl.Detectar(_configuracion.RutaTqsl, _entorno ?? EntornoDeteccionTqsl.Actual());
        if (ejecutable is null)
        {
            return Fallo(
                ErrorFirma.HerramientaAusente,
                "No se encuentra TQSL, la herramienta oficial de firma de LoTW. Instálala desde https://lotw.arrl.org/lotw-help/installation/ e indica su ubicación en la configuración de LoTW si no está en la carpeta habitual.");
        }

        string carpetaOperacion = Path.Combine(_carpetaBase, Guid.NewGuid().ToString("N"));
        try
        {
            CrearCarpetaPrivada(carpetaOperacion);
            string rutaEntrada = Path.Combine(carpetaOperacion, "entrada.adi");
            string rutaSalida = Path.Combine(carpetaOperacion, "salida.tq8");
            await File.WriteAllTextAsync(rutaEntrada, contenidoAdif, new UTF8Encoding(false), ct).ConfigureAwait(false);

            IReadOnlyList<string>? argumentos = ConstruirArgumentos(_configuracion.PlantillaArgumentosTqsl, ubicacion, rutaSalida, rutaEntrada);
            if (argumentos is null)
            {
                return Fallo(
                    ErrorFirma.EntradaInvalida,
                    "La plantilla de argumentos de TQSL no es válida: debe contener {entrada} y {salida}. Restablece la plantilla por defecto en la configuración de LoTW.");
            }

            TimeSpan tiempoMaximo = TimeSpan.FromSeconds(Math.Max(5, _configuracion.TiempoEsperaTqslSegundos));
            _logger.LogInformation("Firmando contactos de {Indicativo} con TQSL (ubicación {Ubicacion}).", indicativo, ubicacion);

            ResultadoProceso resultado = await _ejecutor
                .EjecutarAsync(ejecutable, argumentos, carpetaOperacion, tiempoMaximo, ct)
                .ConfigureAwait(false);

            return await InterpretarAsync(resultado, rutaSalida, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo preparar o leer los ficheros temporales de firma.");
            return Fallo(
                ErrorFirma.SalidaConError,
                "No se pudieron preparar los ficheros temporales de firma. Comprueba que hay espacio en disco y permisos de escritura.");
        }
        finally
        {
            BorrarCarpeta(carpetaOperacion);
        }
    }

    /// <summary>
    /// Construye los argumentos a partir de la plantilla. Cada elemento es un argumento independiente
    /// (se respetan las comillas de la plantilla) y los marcadores se sustituyen después de separarlos,
    /// de modo que ningún valor puede inyectar argumentos adicionales.
    /// </summary>
    /// <param name="plantilla">Plantilla con los marcadores {ubicacion}, {salida} y {entrada}.</param>
    /// <param name="ubicacion">Nombre de la ubicación de estación.</param>
    /// <param name="rutaSalida">Ruta del fichero firmado.</param>
    /// <param name="rutaEntrada">Ruta del ADIF de entrada.</param>
    /// <returns>Lista de argumentos, o null si la plantilla no contiene {entrada} y {salida}.</returns>
    public static IReadOnlyList<string>? ConstruirArgumentos(string plantilla, string ubicacion, string rutaSalida, string rutaEntrada)
    {
        if (string.IsNullOrWhiteSpace(plantilla) ||
            !plantilla.Contains("{entrada}", StringComparison.Ordinal) ||
            !plantilla.Contains("{salida}", StringComparison.Ordinal))
        {
            return null;
        }

        List<string> argumentos = new();
        foreach (string ficha in Tokenizar(plantilla))
        {
            argumentos.Add(ficha
                .Replace("{ubicacion}", ubicacion, StringComparison.Ordinal)
                .Replace("{salida}", rutaSalida, StringComparison.Ordinal)
                .Replace("{entrada}", rutaEntrada, StringComparison.Ordinal));
        }

        return argumentos;
    }

    private async Task<ResultadoFirma> InterpretarAsync(ResultadoProceso resultado, string rutaSalida, CancellationToken ct)
    {
        if (resultado.NoSePudoIniciar)
        {
            return Fallo(
                ErrorFirma.HerramientaAusente,
                "No se pudo ejecutar TQSL. Comprueba la ruta indicada en la configuración de LoTW y que tienes permisos para ejecutarla.");
        }

        if (resultado.TiempoAgotado)
        {
            return Fallo(
                ErrorFirma.TiempoAgotado,
                "TQSL tardó demasiado y se canceló. Es posible que esté esperando la contraseña del certificado: quítale la contraseña o ábrelo manualmente una vez. Los contactos siguen sin enviar.");
        }

        bool codigoCorrecto = resultado.CodigoSalida is CodigoSalidaCorrecto or CodigoSalidaCorrectoConOmitidos;
        if (codigoCorrecto && File.Exists(rutaSalida))
        {
            byte[] contenido = await File.ReadAllBytesAsync(rutaSalida, ct).ConfigureAwait(false);
            if (contenido.Length > 0)
            {
                return new ResultadoFirma(true, contenido, ErrorFirma.Ninguno, "Contactos firmados correctamente.");
            }
        }

        string texto = (resultado.SalidaEstandar + "\n" + resultado.SalidaError).Trim();
        if (_pistasCertificado.Any(p => texto.Contains(p, StringComparison.OrdinalIgnoreCase)))
        {
            return Fallo(
                ErrorFirma.CertificadoNoValido,
                "TQSL no pudo usar el certificado: está caducado, ausente o protegido con contraseña. Renuévalo o instálalo desde TQSL (Certificados) y vuelve a intentarlo. Los contactos siguen sin enviar.");
        }

        string detalle = texto.Length > 300 ? texto[^300..] : texto;
        return Fallo(
            ErrorFirma.SalidaConError,
            $"TQSL terminó con error (código {resultado.CodigoSalida}) o no generó el fichero firmado. {detalle}".Trim());
    }

    private static ResultadoFirma Fallo(ErrorFirma error, string mensaje)
    {
        return new ResultadoFirma(false, null, error, mensaje);
    }

    private static IEnumerable<string> Tokenizar(string plantilla)
    {
        StringBuilder actual = new();
        bool entreComillas = false;
        bool hayFicha = false;

        foreach (char c in plantilla)
        {
            if (c == '"')
            {
                entreComillas = !entreComillas;
                hayFicha = true;
            }
            else if (char.IsWhiteSpace(c) && !entreComillas)
            {
                if (hayFicha)
                {
                    yield return actual.ToString();
                    actual.Clear();
                    hayFicha = false;
                }
            }
            else
            {
                actual.Append(c);
                hayFicha = true;
            }
        }

        if (hayFicha)
        {
            yield return actual.ToString();
        }
    }

    private static void CrearCarpetaPrivada(string carpeta)
    {
        Directory.CreateDirectory(carpeta);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(carpeta, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private void BorrarCarpeta(string carpeta)
    {
        try
        {
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo borrar la carpeta temporal de firma {Carpeta}.", carpeta);
        }
    }
}
