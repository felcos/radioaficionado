using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Infraestructura.Adif;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>Opciones de exportacion de una sesion.</summary>
/// <param name="Anonimizar">True para eliminar el indicativo y la cuadricula propios de toda parte de texto.</param>
/// <param name="Indicativo">Indicativo propio (necesario para anonimizar).</param>
/// <param name="Cuadricula">Cuadricula propia (opcional).</param>
/// <param name="IncluirAudio">True para incluir el audio. Con anonimizacion exige aceptar el aviso: la senal digital lleva el indicativo codificado.</param>
public sealed record OpcionesExportacion(bool Anonimizar, string? Indicativo = null, string? Cuadricula = null, bool IncluirAudio = true);

/// <summary>Exporta sesiones: archivo unico, ADIF de contactos y carpeta al estilo de WSJT-X (audio por periodo e historial de texto).</summary>
public static class ExportadorSesion
{
    /// <summary>Nombre del historial de texto exportado (como el de WSJT-X).</summary>
    public const string NombreHistorial = "ALL.TXT";

    /// <summary>Exporta la sesion completa en un archivo unico que otra instalacion puede abrir.</summary>
    /// <param name="sesion">Sesion leida.</param>
    /// <param name="origen">Contenido original (para copiar el audio).</param>
    /// <param name="rutaDestino">Ruta del <c>.rasesion</c> a crear.</param>
    /// <param name="opciones">Opciones (anonimizar, audio).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    /// <exception cref="InvalidOperationException">Si al anonimizar queda algun dato propio en una parte de texto (no se deja el archivo).</exception>
    public static async Task ExportarArchivoUnicoAsync(SesionLeida sesion, IContenidoSesion origen, string rutaDestino, OpcionesExportacion opciones, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(origen);
        ArgumentNullException.ThrowIfNull(opciones);
        if (opciones.Anonimizar && string.IsNullOrWhiteSpace(opciones.Indicativo))
        {
            throw new ArgumentException("Para anonimizar hace falta el indicativo propio.", nameof(opciones));
        }

        ManifiestoSesion manifiesto;
        IReadOnlyList<EventoSesion> eventos;
        bool conAudio = opciones.IncluirAudio;
        if (opciones.Anonimizar)
        {
            (manifiesto, eventos) = AnonimizadorSesion.Anonimizar(sesion, new OpcionesAnonimizacion(opciones.Indicativo!, opciones.Cuadricula, conAudio));
        }
        else
        {
            manifiesto = sesion.Manifiesto;
            eventos = sesion.Eventos;
        }

        Dictionary<string, byte[]> partes = new(StringComparer.Ordinal);
        StringBuilder lineas = new();
        foreach (EventoSesion e in eventos)
        {
            lineas.Append(JsonSerializer.Serialize(e, OpcionesJsonSesion.Opciones)).Append('\n');
        }

        partes[PartesSesion.Eventos] = new UTF8Encoding(false).GetBytes(lineas.ToString());
        if (conAudio)
        {
            foreach (EntradaContenido entrada in origen.Entradas.Where(x => x.Ruta.StartsWith(PartesSesion.CarpetaAudio, StringComparison.Ordinal) || x.Ruta == PartesSesion.Espectro))
            {
                await using Stream flujo = origen.Abrir(entrada.Ruta);
                using MemoryStream memoria = new();
                await flujo.CopyToAsync(memoria, ct).ConfigureAwait(false);
                partes[entrada.Ruta] = memoria.ToArray();
            }
        }

        if (!opciones.Anonimizar && origen.Entradas.Any(x => x.Ruta == PartesSesion.Udp))
        {
            await using Stream udp = origen.Abrir(PartesSesion.Udp);
            using MemoryStream memoria = new();
            await udp.CopyToAsync(memoria, ct).ConfigureAwait(false);
            partes[PartesSesion.Udp] = memoria.ToArray();
        }

        manifiesto.Huellas = partes.ToDictionary(p => p.Key, p => ValidadorSesion.Huella(p.Value), StringComparer.Ordinal);
        manifiesto.Pistas = new List<string> { "eventos" };
        if (partes.Keys.Any(k => k.StartsWith(PartesSesion.CarpetaAudio, StringComparison.Ordinal)))
        {
            manifiesto.Pistas.Add("audio");
        }

        manifiesto.Contadores = eventos.GroupBy(e => e.Tipo).ToDictionary(g => g.Key, g => (long)g.Count());
        byte[] manifiestoBytes = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(manifiesto, OpcionesJsonSesion.OpcionesLegibles));

        string temporal = rutaDestino + ".tmp";
        if (File.Exists(temporal))
        {
            File.Delete(temporal);
        }

        await using (FileStream destino = new(temporal, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (ZipArchive zip = new(destino, ZipArchiveMode.Create))
        {
            EscribirEntrada(zip, PartesSesion.Manifiesto, manifiestoBytes);
            foreach (KeyValuePair<string, byte[]> parte in partes.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                EscribirEntrada(zip, parte.Key, parte.Value);
            }
        }

        if (opciones.Anonimizar && ContieneDatosPropios(temporal, opciones.Indicativo!, opciones.Cuadricula, incluirAudio: false))
        {
            File.Delete(temporal);
            throw new InvalidOperationException("La anonimizacion dejo datos propios en el archivo; no se exporta.");
        }

        File.Move(temporal, rutaDestino, overwrite: true);
    }

    /// <summary>Busca el indicativo o la cuadricula propios en todas las partes de texto y en los nombres de un archivo de sesion.</summary>
    /// <param name="rutaArchivo">Archivo <c>.rasesion</c>.</param>
    /// <param name="indicativo">Indicativo propio.</param>
    /// <param name="cuadricula">Cuadricula propia.</param>
    /// <param name="incluirAudio">True para buscar tambien en las partes binarias (no es una garantia).</param>
    /// <returns>True si aparece en algun sitio.</returns>
    public static bool ContieneDatosPropios(string rutaArchivo, string indicativo, string? cuadricula, bool incluirAudio)
    {
        using ZipArchive zip = ZipFile.OpenRead(rutaArchivo);
        string baseIndicativo = indicativo.Trim().Split('/').OrderByDescending(p => p.Length).First();
        string? cuatro = !string.IsNullOrWhiteSpace(cuadricula) && cuadricula.Trim().Length >= 4 ? cuadricula.Trim()[..4] : null;
        foreach (ZipArchiveEntry entrada in zip.Entries)
        {
            if (Contiene(entrada.FullName, baseIndicativo, cuatro))
            {
                return true;
            }

            bool esTexto = entrada.FullName.EndsWith(".json", StringComparison.Ordinal) || entrada.FullName.EndsWith(".jsonl", StringComparison.Ordinal);
            if (!esTexto && !incluirAudio)
            {
                continue;
            }

            using Stream flujo = entrada.Open();
            using StreamReader lector = new(flujo, Encoding.UTF8);
            // Las huellas SHA-256 (64 caracteres hexadecimales) no son datos propios y podrian coincidir por azar con una cuadricula.
            string contenido = System.Text.RegularExpressions.Regex.Replace(lector.ReadToEnd(), "\"[0-9a-fA-F]{64}\"", "\"\"");
            if (Contiene(contenido, baseIndicativo, cuatro))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Genera el ADIF de los contactos de la sesion (estandar de intercambio de contactos).</summary>
    /// <param name="sesion">Sesion leida.</param>
    /// <param name="opciones">Opciones (con anonimizar, no se escribe el indicativo propio).</param>
    /// <returns>Texto ADIF.</returns>
    public static string ExportarAdif(SesionLeida sesion, OpcionesExportacion opciones)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(opciones);
        List<RegistroAdif> registros = new();
        foreach (EventoSesion e in sesion.Eventos.Where(x => x.Tipo == UtilidadesSesion.TipoContacto))
        {
            string? indicativo = e.Texto("indicativo");
            if (string.IsNullOrWhiteSpace(indicativo))
            {
                continue;
            }

            DateTimeOffset inicio = e.Texto("inicio") is { Length: > 0 } t && DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset p) ? p : e.Utc;
            RegistroAdif registro = new();
            registro["CALL"] = indicativo;
            registro["QSO_DATE"] = inicio.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            registro["TIME_ON"] = inicio.UtcDateTime.ToString("HHmmss", CultureInfo.InvariantCulture);
            if (e.Entero("frecuenciaHz") is long hz)
            {
                registro["FREQ"] = (hz / 1_000_000.0).ToString("0.000000", CultureInfo.InvariantCulture);
            }

            registro["MODE"] = e.Texto("modo") ?? "FT8";
            if (e.Entero("snrEnviado") is long enviado)
            {
                registro["RST_SENT"] = enviado.ToString(CultureInfo.InvariantCulture);
            }

            if (e.Entero("snrRecibido") is long recibido)
            {
                registro["RST_RCVD"] = recibido.ToString(CultureInfo.InvariantCulture);
            }

            if (e.Texto("localizador") is { Length: > 0 } grid)
            {
                registro["GRIDSQUARE"] = grid;
            }

            if (!opciones.Anonimizar && !string.IsNullOrWhiteSpace(sesion.Manifiesto.Indicativo))
            {
                registro["STATION_CALLSIGN"] = sesion.Manifiesto.Indicativo;
            }

            registro["COMMENT"] = "Contacto de practica (modo demo)";
            registros.Add(registro);
        }

        string adif = GeneradorAdif.Generar(registros);
        return opciones.Anonimizar && !string.IsNullOrWhiteSpace(opciones.Indicativo)
            ? AnonimizadorSesion.AnonimizarTexto(adif, opciones.Indicativo, opciones.Cuadricula)
            : adif;
    }

    /// <summary>
    /// Exporta al estilo de WSJT-X: un historial de texto (<c>ALL.TXT</c>) con las decodificaciones y, si hay audio y las opciones lo
    /// permiten, un WAV de 12 000 Hz, 16 bits, mono y 15 s por periodo con nombre <c>yyMMdd_HHmmss.wav</c>.
    /// </summary>
    /// <param name="sesion">Sesion leida.</param>
    /// <param name="origen">Contenido original (audio).</param>
    /// <param name="carpetaDestino">Carpeta de destino (se crea).</param>
    /// <param name="opciones">Opciones.</param>
    /// <returns>Rutas de los ficheros escritos.</returns>
    public static IReadOnlyList<string> ExportarEstiloWsjtx(SesionLeida sesion, IContenidoSesion origen, string carpetaDestino, OpcionesExportacion opciones)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(origen);
        ArgumentNullException.ThrowIfNull(opciones);
        Directory.CreateDirectory(carpetaDestino);
        List<string> escritos = new();

        long dialPorDefecto = sesion.Eventos.Where(e => e.Tipo == UtilidadesSesion.TipoEstadoRig).Select(e => e.Entero("frecuenciaHz")).FirstOrDefault(f => f is not null) ?? 14_074_000;
        IReadOnlyList<string> lineas = UtilidadesSesion.LineasHistorialWsjtx(sesion.Eventos, dialPorDefecto);
        string texto = string.Join(Environment.NewLine, lineas) + (lineas.Count > 0 ? Environment.NewLine : string.Empty);
        if (opciones.Anonimizar && !string.IsNullOrWhiteSpace(opciones.Indicativo))
        {
            texto = AnonimizadorSesion.AnonimizarTexto(texto, opciones.Indicativo, opciones.Cuadricula);
        }

        string rutaHistorial = Path.Combine(carpetaDestino, NombreHistorial);
        File.WriteAllText(rutaHistorial, texto, new UTF8Encoding(false));
        escritos.Add(rutaHistorial);

        bool audioPermitido = opciones.IncluirAudio;
        if (audioPermitido && origen.Entradas.Any(x => x.Ruta.StartsWith(PartesSesion.CarpetaAudio, StringComparison.Ordinal)))
        {
            string carpetaAudio = Path.Combine(carpetaDestino, "audio");
            Directory.CreateDirectory(carpetaAudio);
            ExtractorAudioSesion extractor = new(sesion, origen);
            foreach (string periodo in sesion.Eventos.Where(e => e.Tipo == UtilidadesSesion.TipoDecodificacion).Select(e => UtilidadesSesion.IdPeriodo(e.Utc)).Distinct().OrderBy(p => p, StringComparer.Ordinal))
            {
                DateTimeOffset inicio = DateTimeOffset.ParseExact(periodo, "yyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                short[] pcm = extractor.Cortar(inicio, TimeSpan.FromSeconds(15));
                string ruta = Path.Combine(carpetaAudio, periodo + ".wav");
                FormatoWav.Escribir(ruta, pcm, GrabadorSesionEnDisco.TasaAudioHz);
                escritos.Add(ruta);
            }
        }

        return escritos;
    }

    private static bool Contiene(string texto, string indicativo, string? cuadricula) =>
        texto.Contains(indicativo, StringComparison.OrdinalIgnoreCase)
        || (cuadricula is not null && texto.Contains(cuadricula, StringComparison.OrdinalIgnoreCase));

    private static void EscribirEntrada(ZipArchive zip, string nombre, byte[] datos)
    {
        ZipArchiveEntry entrada = zip.CreateEntry(nombre, CompressionLevel.Fastest);
        using Stream salida = entrada.Open();
        salida.Write(datos, 0, datos.Length);
    }

    /// <summary>Calcula la huella SHA-256 de un archivo (para comprobar copias identicas).</summary>
    /// <param name="ruta">Ruta del archivo.</param>
    /// <returns>Huella hexadecimal en minusculas.</returns>
    public static string HuellaArchivo(string ruta)
    {
        using FileStream flujo = File.OpenRead(ruta);
        return Convert.ToHexString(SHA256.HashData(flujo)).ToLowerInvariant();
    }
}

/// <summary>Corta audio de una sesion por instante absoluto a partir de sus segmentos PCM (16 bits, mono, 12 000 Hz).</summary>
public sealed class ExtractorAudioSesion
{
    private readonly IContenidoSesion _origen;
    private readonly List<(DateTimeOffset Inicio, string Archivo)> _segmentos;
    private readonly Dictionary<string, short[]> _cache = new(StringComparer.Ordinal);

    /// <summary>Crea el extractor.</summary>
    /// <param name="sesion">Sesion con los eventos de audio.</param>
    /// <param name="origen">Contenido con los segmentos.</param>
    public ExtractorAudioSesion(SesionLeida sesion, IContenidoSesion origen)
    {
        _origen = origen;
        _segmentos = sesion.Eventos
            .Where(e => e.Tipo == "audio" && e.Texto("archivo") is not null)
            .Select(e => (e.Utc, e.Texto("archivo")!))
            .Where(s => ValidadorSesion.RutaSegura(s.Item2) && s.Item2.StartsWith(PartesSesion.CarpetaAudio, StringComparison.Ordinal))
            .OrderBy(s => s.Utc)
            .ToList();
    }

    /// <summary>True si la sesion tiene audio.</summary>
    public bool TieneAudio => _segmentos.Count > 0;

    /// <summary>Devuelve las muestras de un tramo; lo que no esta grabado sale como silencio.</summary>
    /// <param name="inicio">Instante UTC de inicio.</param>
    /// <param name="duracion">Duracion del tramo.</param>
    /// <returns>Muestras PCM.</returns>
    public short[] Cortar(DateTimeOffset inicio, TimeSpan duracion)
    {
        int total = (int)(duracion.TotalSeconds * GrabadorSesionEnDisco.TasaAudioHz);
        short[] salida = new short[total];
        foreach ((DateTimeOffset segInicio, string archivo) in _segmentos)
        {
            short[] datos = Cargar(archivo);
            long desplazamiento = (long)Math.Round((segInicio - inicio).TotalSeconds * GrabadorSesionEnDisco.TasaAudioHz);
            for (int i = 0; i < datos.Length; i++)
            {
                long destino = desplazamiento + i;
                if (destino >= 0 && destino < total)
                {
                    salida[destino] = datos[i];
                }
            }
        }

        return salida;
    }

    private short[] Cargar(string archivo)
    {
        if (_cache.TryGetValue(archivo, out short[]? ya))
        {
            return ya;
        }

        short[] muestras;
        if (_origen.Entradas.All(e => e.Ruta != archivo))
        {
            muestras = Array.Empty<short>();
        }
        else
        {
            using Stream flujo = _origen.Abrir(archivo);
            using MemoryStream memoria = new();
            flujo.CopyTo(memoria);
            byte[] bytes = memoria.ToArray();
            muestras = new short[bytes.Length / 2];
            Buffer.BlockCopy(bytes, 0, muestras, 0, muestras.Length * 2);
        }

        _cache[archivo] = muestras;
        return muestras;
    }
}
