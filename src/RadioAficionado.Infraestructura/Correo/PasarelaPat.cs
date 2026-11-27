using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>Codigos estables de causa de fallo de una sesion de pasarela.</summary>
public static class CausasCorreo
{
    /// <summary>La pasarela no esta instalada o la ruta no existe.</summary>
    public const string PasarelaAusente = "pasarela_ausente";

    /// <summary>La ruta no es el ejecutable esperado.</summary>
    public const string PasarelaNoEsperada = "pasarela_no_esperada";

    /// <summary>La huella del ejecutable cambio y falta confirmacion.</summary>
    public const string HuellaCambiada = "huella_cambiada";

    /// <summary>Winlink rechazo las credenciales.</summary>
    public const string CredencialesRechazadas = "credenciales_rechazadas";

    /// <summary>No hay conexion a Internet o al servidor.</summary>
    public const string SinConexion = "sin_conexion";

    /// <summary>El TNC no responde.</summary>
    public const string TncSinRespuesta = "tnc_sin_respuesta";

    /// <summary>El modem externo (ARDOP) no esta disponible.</summary>
    public const string ModemNoDisponible = "modem_no_disponible";

    /// <summary>Se supero el tiempo maximo.</summary>
    public const string TiempoAgotado = "tiempo_agotado";

    /// <summary>La sesion se cancelo (cierre de la aplicacion o accion del usuario).</summary>
    public const string Cancelada = "cancelada";

    /// <summary>Error de la pasarela sin causa reconocida.</summary>
    public const string ErrorPasarela = "pasarela_error";

    /// <summary>Falta la contrasena.</summary>
    public const string FaltaContrasena = "falta_contrasena";

    /// <summary>El transporte no esta disponible (dependencia ausente).</summary>
    public const string TransporteNoDisponible = "transporte_no_disponible";

    /// <summary>Falta aceptar el aviso legal.</summary>
    public const string AvisoLegalPendiente = "aviso_legal_pendiente";

    /// <summary>Ya hay una sesion en curso.</summary>
    public const string SesionEnCurso = "sesion_en_curso";

    /// <summary>No hay indicativo configurado.</summary>
    public const string SinIndicativo = "sin_indicativo";
}

/// <summary>
/// Pasarela hacia Pat (cliente de Winlink de codigo abierto) como proceso externo, con carpeta de trabajo privada por sesion.
/// </summary>
/// <remarks>
/// <para><b>Integracion (decision de la Fase 0, ADR-022):</b> carpeta de sesion privada con la estructura de buzon de Pat (<c>mbox/INDICATIVO/{in,out,sent,archive}</c>
/// con ficheros <c>.b2f</c>): se vuelca la cola en <c>out</c>, se lanza <c>pat --config ... --mbox ... connect ...</c>, se importa <c>in</c> y se borra todo.
/// El fichero de configuracion con la contrasena existe solo durante la sesion, en una carpeta con permisos restringidos, y nunca va en la linea de comandos.</para>
/// <para><b>Garantias:</b> un proceso por sesion con tiempo maximo y terminacion del arbol; al cancelar o cerrar la app el proceso termina; la carpeta se borra en
/// <c>finally</c> y las que queden de una ejecucion anterior se limpian al arrancar (<see cref="LimpiarSesionesAnteriores"/>); la salida se limpia de la contrasena antes de pasarla al progreso.</para>
/// <para><b>No verificado con Pat real</b> (ver PENDIENTES.md): nombres de opciones, esquema de las direcciones de conexion, formato exacto de configuracion, mensajes de error y codigos de salida.</para>
/// </remarks>
public sealed class PasarelaPat : IPasarelaCorreo
{
    private static readonly Regex _destinoValido = new(@"^[A-Za-z0-9\-_.:/]{1,64}$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private readonly Func<string> _rutaPasarela;
    private readonly IEjecutorProceso _ejecutor;
    private readonly ICodecMensajeB2f _codec;
    private readonly string _carpetaSesiones;
    private readonly string _carpetaCuarentena;
    private readonly VerificadorEjecutable _verificador;
    private readonly ILogger<PasarelaPat>? _logger;
    private readonly Func<string?> _huellaConfirmada;
    private readonly TimeProvider _reloj;

    /// <summary>Crea la pasarela.</summary>
    /// <param name="rutaPasarela">Proveedor de la ruta del ejecutable (se lee en cada sesion).</param>
    /// <param name="ejecutor">Ejecutor de procesos.</param>
    /// <param name="codec">Codec de mensajes B2F.</param>
    /// <param name="carpetaSesiones">Carpeta raiz de las carpetas de sesion (se crea privada).</param>
    /// <param name="verificador">Verificador del ejecutable.</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="huellaConfirmada">Proveedor de la huella SHA-256 que el usuario confirmo (nulo: ninguna confirmada, no se ejecuta nada).</param>
    /// <param name="carpetaCuarentena">Carpeta privada donde se guardan los mensajes recibidos que no se pueden leer (nulo: hermana <c>ilegibles</c> de la carpeta de sesiones; nunca dentro de ella, porque se limpia al arrancar).</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    public PasarelaPat(
        Func<string> rutaPasarela,
        IEjecutorProceso ejecutor,
        ICodecMensajeB2f codec,
        string carpetaSesiones,
        VerificadorEjecutable verificador,
        ILogger<PasarelaPat>? logger = null,
        string? carpetaCuarentena = null,
        Func<string?>? huellaConfirmada = null,
        TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _huellaConfirmada = huellaConfirmada ?? (() => null);
        _rutaPasarela = rutaPasarela ?? throw new ArgumentNullException(nameof(rutaPasarela));
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
        _carpetaSesiones = string.IsNullOrWhiteSpace(carpetaSesiones) ? throw new ArgumentException("Falta la carpeta de sesiones.", nameof(carpetaSesiones)) : carpetaSesiones;
        _verificador = verificador ?? throw new ArgumentNullException(nameof(verificador));
        _logger = logger;
        string raiz = Path.GetFullPath(_carpetaSesiones);
        _carpetaCuarentena = string.IsNullOrWhiteSpace(carpetaCuarentena)
            ? Path.Combine(Path.GetDirectoryName(raiz.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? raiz, "ilegibles")
            : carpetaCuarentena;
    }

    /// <inheritdoc />
    public string Nombre => "Pat";

    /// <inheritdoc />
    public async Task<(string Causa, string Detalle)> ProbarAsync(CancellationToken ct)
    {
        string ruta = _rutaPasarela();
        // Nunca se ejecuta (ni siquiera 'version') un binario cuya huella no haya confirmado el usuario (M2).
        ResultadoVerificacionEjecutable resultado = await _verificador.VerificarAsync(ruta, _huellaConfirmada(), obtenerVersion: false, ct).ConfigureAwait(false);
        switch (resultado.Estado)
        {
            case EstadoEjecutable.NoExiste:
                return (CausasCorreo.PasarelaAusente, "No se encuentra el ejecutable de la pasarela.");
            case EstadoEjecutable.NoEsperado:
                return (CausasCorreo.PasarelaNoEsperada, "El fichero indicado no es el ejecutable esperado de la pasarela.");
            case EstadoEjecutable.Confirmado:
                return (ResultadoPasarela.SinFallo, await ObtenerVersionConfirmadaAsync(ruta, ct).ConfigureAwait(false));
            default:
                return (CausasCorreo.HuellaCambiada, "Huella SHA-256 sin confirmar o distinta de la confirmada: " + resultado.Huella);
        }
    }

    private async Task<string> ObtenerVersionConfirmadaAsync(string ruta, CancellationToken ct)
    {
        try
        {
            ResultadoProceso r = await _ejecutor.EjecutarAsync(
                new SolicitudProceso(ruta, ["version"], Path.GetDirectoryName(ruta) ?? ".", TimeSpan.FromSeconds(5)), null, null, ct).ConfigureAwait(false);
            return r.Salida.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim() ?? string.Empty;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return string.Empty;
        }
    }

    /// <inheritdoc />
    public async Task<ResultadoPasarela> EjecutarSesionAsync(SolicitudSesionPasarela solicitud, IProgress<string>? progreso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        string ruta = _rutaPasarela();
        ResultadoVerificacionEjecutable verificacion = await _verificador.VerificarAsync(ruta, _huellaConfirmada(), obtenerVersion: false, ct).ConfigureAwait(false);
        if (verificacion.Estado == EstadoEjecutable.NoExiste)
        {
            return Fallo(CausasCorreo.PasarelaAusente, "No se encuentra la pasarela.");
        }

        if (verificacion.Estado == EstadoEjecutable.NoEsperado)
        {
            return Fallo(CausasCorreo.PasarelaNoEsperada, "La ruta no es el ejecutable esperado.");
        }

        if (verificacion.Estado != EstadoEjecutable.Confirmado)
        {
            return Fallo(CausasCorreo.HuellaCambiada, "La huella del ejecutable no esta confirmada o ha cambiado; confirmala de nuevo.");
        }

        if (!string.IsNullOrWhiteSpace(solicitud.Destino) && !_destinoValido.IsMatch(solicitud.Destino))
        {
            return Fallo(CausasCorreo.ErrorPasarela, "El destino contiene caracteres no permitidos.");
        }

        CarpetaPrivada.Crear(_carpetaSesiones);
        string carpeta = Path.Combine(_carpetaSesiones, Guid.NewGuid().ToString("N"));
        CarpetaPrivada.Crear(carpeta);
        string contrasena = solicitud.Contrasena ?? string.Empty;
        try
        {
            string indicativo = solicitud.Indicativo.Trim().ToUpperInvariant();
            string buzon = Path.Combine(carpeta, "mbox", indicativo);
            foreach (string sub in new[] { "in", "out", "sent", "archive" })
            {
                Directory.CreateDirectory(Path.Combine(buzon, sub));
            }

            string carpetaSalida = Path.GetFullPath(Path.Combine(buzon, "out")) + Path.DirectorySeparatorChar;
            foreach (MensajeCorreo mensaje in solicitud.Salida)
            {
                if (!CodecMensajeB2f.EsMidValido(mensaje.Mid))
                {
                    return Fallo(CausasCorreo.ErrorPasarela, "Un mensaje de salida tiene un identificador no valido.");
                }

                string destino = Path.GetFullPath(Path.Combine(buzon, "out", mensaje.Mid + ".b2f"));
                if (!destino.StartsWith(carpetaSalida, StringComparison.OrdinalIgnoreCase))
                {
                    return Fallo(CausasCorreo.ErrorPasarela, "Un mensaje de salida apunta fuera de la carpeta de sesion.");
                }

                File.WriteAllBytes(destino, _codec.Escribir(mensaje));
            }

            string rutaConfiguracion = Path.Combine(carpeta, "config.json");
            CarpetaPrivada.EscribirFicheroPrivado(rutaConfiguracion, CrearConfiguracion(indicativo, contrasena));

            string[] argumentos =
            [
                "--config", rutaConfiguracion,
                "--mbox", Path.Combine(carpeta, "mbox"),
                "connect", Conexion(solicitud)
            ];

            progreso?.Report("Lanzando la pasarela.");
            ResultadoProceso proceso = await _ejecutor.EjecutarAsync(
                new SolicitudProceso(ruta, argumentos, carpeta, solicitud.TiempoMaximo),
                linea => progreso?.Report(Limpiar(linea, contrasena)),
                pid => CarpetaPrivada.EscribirFicheroPrivado(Path.Combine(carpeta, "sesion.pid"), pid.ToString(CultureInfo.InvariantCulture)),
                ct).ConfigureAwait(false);

            return Interpretar(solicitud, proceso, buzon, contrasena);
        }
        finally
        {
            if (!CarpetaPrivada.BorrarCarpeta(carpeta))
            {
                _logger?.LogWarning("No se pudo borrar la carpeta de sesion; se limpiara al arrancar.");
            }
        }
    }

    /// <summary>Limpia las carpetas de sesion que quedaron de una ejecucion anterior (cierre forzado) y termina los procesos huerfanos que registraron.</summary>
    /// <param name="carpetaSesiones">Carpeta raiz de sesiones.</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <returns>Numero de carpetas limpiadas.</returns>
    public static int LimpiarSesionesAnteriores(string carpetaSesiones, ILogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(carpetaSesiones) || !Directory.Exists(carpetaSesiones))
        {
            return 0;
        }

        int limpiadas = 0;
        foreach (string carpeta in Directory.EnumerateDirectories(carpetaSesiones))
        {
            string rutaPid = Path.Combine(carpeta, "sesion.pid");
            if (File.Exists(rutaPid) && int.TryParse(File.ReadAllText(rutaPid).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int pid))
            {
                TerminarHuerfano(pid, logger);
            }

            if (CarpetaPrivada.BorrarCarpeta(carpeta))
            {
                limpiadas++;
            }
        }

        return limpiadas;
    }

    private static void TerminarHuerfano(int pid, ILogger? logger)
    {
        try
        {
            using System.Diagnostics.Process proceso = System.Diagnostics.Process.GetProcessById(pid);
            if (proceso.ProcessName.StartsWith("pat", StringComparison.OrdinalIgnoreCase))
            {
                proceso.Kill(entireProcessTree: true);
                logger?.LogWarning("Terminado un proceso de la pasarela que quedo de una ejecucion anterior (PID {Pid}).", pid);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // El proceso ya no existe o no es nuestro: nada que hacer.
        }
    }

    private static string CrearConfiguracion(string indicativo, string contrasena)
    {
        Dictionary<string, object?> configuracion = new()
        {
            ["mycall"] = indicativo,
            ["secure_login_password"] = contrasena,
            ["locator"] = string.Empty,
            ["http_addr"] = string.Empty,
            ["listen"] = Array.Empty<string>()
        };
        return JsonSerializer.Serialize(configuracion, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string Conexion(SolicitudSesionPasarela solicitud)
    {
        string destino = solicitud.Destino?.Trim() ?? string.Empty;
        return solicitud.Transporte switch
        {
            TransporteCorreo.Packet => destino.Length == 0 ? "ax25" : "ax25:///" + destino.TrimStart('/'),
            TransporteCorreo.Ardop => destino.Length == 0 ? "ardop" : "ardop:///" + destino.TrimStart('/'),
            _ => "telnet"
        };
    }

    private ResultadoPasarela Interpretar(SolicitudSesionPasarela solicitud, ResultadoProceso proceso, string buzon, string contrasena)
    {
        HashSet<string> pendientes = Directory.EnumerateFiles(Path.Combine(buzon, "out"), "*.b2f")
            .Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> enviados = Directory.EnumerateFiles(Path.Combine(buzon, "sent"), "*.b2f")
            .Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool salidaCorrecta = proceso.CodigoSalida == 0 && !proceso.TiempoAgotado && !proceso.Cancelado;

        List<string> entregados = [];
        long bytesEnviados = 0;
        foreach (MensajeCorreo mensaje in solicitud.Salida)
        {
            string mid = mensaje.Mid ?? string.Empty;
            bool confirmado = enviados.Contains(mid) || (salidaCorrecta && !pendientes.Contains(mid));
            if (confirmado && !pendientes.Contains(mid))
            {
                entregados.Add(mid);
                bytesEnviados += mensaje.Tamano;
            }
        }

        List<MensajeCorreo> recibidos = [];
        long bytesRecibidos = 0;
        int ilegibles = 0;
        int enCuarentena = 0;
        foreach (string fichero in Directory.EnumerateFiles(Path.Combine(buzon, "in"), "*.b2f"))
        {
            try
            {
                byte[] datos = File.ReadAllBytes(fichero);
                recibidos.Add(_codec.Leer(datos));
                bytesRecibidos += datos.Length;
            }
            catch (Exception ex) when (ex is FormatException or InvalidDataException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                // Pat ya lo marco como recibido y el servidor Winlink lo borra del buzon: esta es la unica copia. Se guarda antes de borrar la sesion.
                ilegibles++;
                if (PonerEnCuarentena(fichero))
                {
                    enCuarentena++;
                }
            }
        }

        string causa = ResultadoPasarela.SinFallo;
        string? detalle = null;
        if (proceso.Cancelado)
        {
            causa = CausasCorreo.Cancelada;
            detalle = "Sesion cancelada.";
        }
        else if (proceso.TiempoAgotado)
        {
            causa = CausasCorreo.TiempoAgotado;
            detalle = "Se supero el tiempo maximo de la sesion.";
        }
        else if (proceso.CodigoSalida != 0)
        {
            causa = ClasificarSalida(proceso.Salida, solicitud.Transporte, contrasena);
            detalle = "La pasarela termino con un error (codigo " + proceso.CodigoSalida.ToString(CultureInfo.InvariantCulture) + ").";
        }

        if (ilegibles > 0)
        {
            detalle = (detalle is null ? string.Empty : detalle + " ") + ilegibles.ToString(CultureInfo.InvariantCulture) + " mensaje(s) recibidos no se pudieron leer";
            detalle += enCuarentena == ilegibles
                ? "; se guardaron en cuarentena para revisarlos."
                : "; " + (ilegibles - enCuarentena).ToString(CultureInfo.InvariantCulture) + " no se pudieron guardar en cuarentena.";
        }

        return new ResultadoPasarela(causa, entregados, recibidos, bytesEnviados, bytesRecibidos, detalle);
    }

    /// <summary>Copia un mensaje ilegible a la carpeta privada de cuarentena (mejor esfuerzo; nunca lanza).</summary>
    /// <param name="fichero">Fichero .b2f de la sesion.</param>
    /// <returns>True si quedo guardado.</returns>
    private bool PonerEnCuarentena(string fichero)
    {
        try
        {
            CarpetaPrivada.Crear(_carpetaCuarentena);
            string destino = Path.Combine(
                _carpetaCuarentena,
                _reloj.GetUtcNow().UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8] + "-" + Path.GetFileName(fichero));
            File.Copy(fichero, destino, overwrite: false);
            _logger?.LogWarning("Un mensaje recibido no se pudo leer y se guardo en la carpeta de cuarentena del buzon.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _logger?.LogError(ex, "No se pudo guardar en cuarentena un mensaje recibido ilegible.");
            return false;
        }
    }

    private static string ClasificarSalida(IReadOnlyList<string> salida, TransporteCorreo transporte, string contrasena)
    {
        string texto = string.Join('\n', salida.Select(l => Limpiar(l, contrasena))).ToLowerInvariant();
        if (texto.Contains("invalid password", StringComparison.Ordinal)
            || texto.Contains("authentication failed", StringComparison.Ordinal)
            || texto.Contains("secure login failed", StringComparison.Ordinal)
            || texto.Contains("password", StringComparison.Ordinal) && texto.Contains("reject", StringComparison.Ordinal))
        {
            return CausasCorreo.CredencialesRechazadas;
        }

        if (transporte == TransporteCorreo.Ardop && (texto.Contains("ardop", StringComparison.Ordinal) && texto.Contains("refused", StringComparison.Ordinal)))
        {
            return CausasCorreo.ModemNoDisponible;
        }

        if (transporte == TransporteCorreo.Packet && (texto.Contains("tnc", StringComparison.Ordinal) || texto.Contains("ax25", StringComparison.Ordinal) || texto.Contains("agw", StringComparison.Ordinal)))
        {
            return CausasCorreo.TncSinRespuesta;
        }

        if (texto.Contains("no such host", StringComparison.Ordinal)
            || texto.Contains("connection refused", StringComparison.Ordinal)
            || texto.Contains("network is unreachable", StringComparison.Ordinal)
            || texto.Contains("no route to host", StringComparison.Ordinal)
            || texto.Contains("dial tcp", StringComparison.Ordinal)
            || texto.Contains("i/o timeout", StringComparison.Ordinal))
        {
            return CausasCorreo.SinConexion;
        }

        return CausasCorreo.ErrorPasarela;
    }

    /// <summary>Quita la contrasena (y cualquier valor de secure_login_password) de una linea de salida.</summary>
    /// <param name="linea">Linea original.</param>
    /// <param name="contrasena">Contrasena a ocultar.</param>
    /// <returns>Linea sin credenciales.</returns>
    public static string Limpiar(string linea, string contrasena)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(linea))
        {
            return string.Empty;
        }

        string resultado = linea;
        // IsNullOrEmpty intencionado: una contrasena o secreto puede ser legitimamente solo espacios; se rechaza solo la cadena vacia.
        if (!string.IsNullOrEmpty(contrasena))
        {
            resultado = resultado.Replace(contrasena, "***", StringComparison.Ordinal);
        }

        return resultado.Length > 400 ? resultado[..400] : resultado;
    }

    private static ResultadoPasarela Fallo(string causa, string detalle) => new(causa, [], [], 0, 0, detalle);
}
