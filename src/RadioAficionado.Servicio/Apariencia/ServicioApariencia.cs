using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;

namespace RadioAficionado.Servicio.Apariencia;

/// <summary>
/// Apariencia avanzada de la app de casa (PRP sistema-temas-ux, Fase 7): programacion del tema por hora o puesta de sol y temas propios
/// importados. Los ajustes de texto, densidad y movimiento NO viven aqui (los gestiona la pantalla de Accesibilidad y la API de preferencias
/// que ya existia). Persistencia en la carpeta de datos: <c>apariencia.json</c> (programacion) y <c>temas-propios/*.json</c> (un fichero por
/// tema, en el mismo formato de intercambio, con su suma de control). Todo se vuelve a validar al leer: un fichero editado a mano o corrupto
/// se ignora, nunca rompe el arranque ni llega a la hoja de estilo.
/// </summary>
public sealed class ServicioApariencia
{
    /// <summary>Nombre del fichero de programacion dentro de la carpeta de datos.</summary>
    public const string NombreFichero = "apariencia.json";

    /// <summary>Nombre de la carpeta de temas propios dentro de la carpeta de datos.</summary>
    public const string CarpetaTemasPropios = "temas-propios";

    private readonly string _rutaProgramacion;
    private readonly string _carpetaPropios;
    private readonly ILogger<ServicioApariencia> _logger;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);
    private ProgramacionTema? _programacion;

    /// <summary>
    /// Crea el servicio y carga del disco los temas propios.
    /// </summary>
    /// <param name="carpetaDatos">Carpeta de datos de la aplicacion.</param>
    /// <param name="logger">Registro.</param>
    public ServicioApariencia(string carpetaDatos, ILogger<ServicioApariencia> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _rutaProgramacion = Path.Combine(carpetaDatos, NombreFichero);
        _carpetaPropios = Path.Combine(carpetaDatos, CarpetaTemasPropios);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        CargarTemasPropios();
    }

    /// <summary>
    /// Programacion actual del tema.
    /// </summary>
    /// <returns>La programacion (desactivada si no hay fichero valido).</returns>
    public ProgramacionTema ObtenerProgramacion()
    {
        ProgramacionTema? enCache = _programacion;
        if (enCache is not null)
        {
            return enCache;
        }

        _cerrojo.Wait();
        try
        {
            _programacion ??= LeerProgramacion();
            return _programacion;
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <summary>
    /// Valida y guarda la programacion de forma atomica.
    /// </summary>
    /// <param name="nueva">Programacion nueva.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Errores de validacion ("campo: motivo"); vacia si se guardo.</returns>
    public async Task<IReadOnlyList<string>> GuardarProgramacionAsync(ProgramacionTema nueva, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nueva);
        IReadOnlyList<string> errores = nueva.Validar();
        if (errores.Count > 0)
        {
            return errores;
        }

        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EscribirAtomicoAsync(_rutaProgramacion, nueva.Escribir(), ct).ConfigureAwait(false);
            _programacion = nueva;
            return Array.Empty<string>();
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <summary>
    /// Decide el tema programado para un instante, usando la posicion de la estacion (coordenadas exactas o localizador).
    /// </summary>
    /// <param name="estacion">Configuracion de la estacion.</param>
    /// <param name="ahora">Instante.</param>
    /// <returns>Id del tema que toca, o null si no hay programacion activa.</returns>
    public string? TemaProgramado(ConfiguracionEstacion estacion, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(estacion);
        ProgramacionTema programacion = ObtenerProgramacion();
        if (!programacion.Activa)
        {
            return null;
        }

        double? latitud = estacion.LatitudEstacion;
        double? longitud = estacion.LongitudEstacion;
        if ((!latitud.HasValue || !longitud.HasValue) && ConversorLocalizador.TryConvertir(estacion.Localizador, out double lat, out double lon))
        {
            latitud = lat;
            longitud = lon;
        }

        string? tema = programacion.TemaEn(ahora, TimeZoneInfo.Local, latitud, longitud);
        return tema is not null && CatalogoTemas.EsTemaConcreto(tema) ? tema : null;
    }

    /// <summary>
    /// Importa un tema propio desde el contenido de un fichero: lo valida, lo registra y lo guarda en disco.
    /// </summary>
    /// <param name="contenido">Contenido del fichero.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con el tema o la lista de motivos del rechazo.</returns>
    public async Task<ResultadoImportacionTema> ImportarAsync(string contenido, CancellationToken ct = default)
    {
        ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(contenido);
        if (!resultado.Correcta)
        {
            return resultado;
        }

        // Un tema propio nunca puede llevar el identificador de uno base (el prefijo lo garantiza) ni exceder el maximo.
        if (!RegistroTemasPropios.Registrar(resultado.Tema!))
        {
            return new ResultadoImportacionTema(null, new[] { $"registro: se alcanzo el maximo de {RegistroTemasPropios.MaximoTemas} temas propios" });
        }

        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EscribirAtomicoAsync(Path.Combine(_carpetaPropios, resultado.Tema!.Id + ".json"), contenido, ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "El tema propio {Tema} se aplica en esta sesion pero no se pudo guardar en disco.", resultado.Tema!.Id);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Sin permiso para guardar el tema propio {Tema}; se aplica solo en esta sesion.", resultado.Tema!.Id);
        }
        finally
        {
            _cerrojo.Release();
        }

        return resultado;
    }

    /// <summary>
    /// Quita un tema propio (del registro y del disco). Los temas del catalogo no se pueden quitar.
    /// </summary>
    /// <param name="id">Identificador del tema propio.</param>
    /// <returns>true si existia y se quito.</returns>
    public bool Quitar(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || RegistroTemasPropios.Buscar(id) is null)
        {
            return false;
        }

        string normalizado = id.Trim().ToLowerInvariant();
        bool quitado = RegistroTemasPropios.Quitar(normalizado);
        try
        {
            string ruta = Path.Combine(_carpetaPropios, normalizado + ".json");
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo borrar el fichero del tema propio {Tema}.", normalizado);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Sin permiso para borrar el fichero del tema propio {Tema}.", normalizado);
        }

        return quitado;
    }

    /// <summary>
    /// Atributo de la etiqueta raiz que activa la consulta periodica del tema programado en el navegador.
    /// </summary>
    /// <returns>Texto <c> data-tema-programado="/api/apariencia/programacion/ahora"</c> o cadena vacia.</returns>
    public string AtributoRaiz()
    {
        return ObtenerProgramacion().Activa ? " data-tema-programado=\"/api/apariencia/programacion/ahora\"" : string.Empty;
    }

    private void CargarTemasPropios()
    {
        try
        {
            if (!Directory.Exists(_carpetaPropios))
            {
                return;
            }

            foreach (string ruta in Directory.EnumerateFiles(_carpetaPropios, "*.json").Take(RegistroTemasPropios.MaximoTemas))
            {
                FileInfo info = new(ruta);
                if (info.Length > ValidadorColor.TamanoMaximoTemaBytes)
                {
                    _logger.LogWarning("El tema propio {Fichero} supera el tamano maximo y se ignora.", info.Name);
                    continue;
                }

                ResultadoImportacionTema resultado = ArchivoTemaPropio.Importar(File.ReadAllText(ruta));
                if (resultado.Correcta)
                {
                    RegistroTemasPropios.Registrar(resultado.Tema!);
                }
                else
                {
                    _logger.LogWarning("El tema propio {Fichero} no es valido y se ignora: {Motivo}", info.Name, resultado.Errores.FirstOrDefault());
                }
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudieron leer los temas propios; se usa solo el catalogo.");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Sin permiso para leer los temas propios; se usa solo el catalogo.");
        }
    }

    private ProgramacionTema LeerProgramacion()
    {
        try
        {
            if (!File.Exists(_rutaProgramacion) || new FileInfo(_rutaProgramacion).Length > 8192)
            {
                return new ProgramacionTema();
            }

            return ProgramacionTema.Leer(File.ReadAllText(_rutaProgramacion));
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo leer apariencia.json; la programacion queda desactivada.");
            return new ProgramacionTema();
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Sin permiso para leer apariencia.json; la programacion queda desactivada.");
            return new ProgramacionTema();
        }
    }

    private static async Task EscribirAtomicoAsync(string ruta, string contenido, CancellationToken ct)
    {
        string? carpeta = Path.GetDirectoryName(ruta);
        if (!string.IsNullOrEmpty(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        string temporal = ruta + ".tmp";
        await File.WriteAllTextAsync(temporal, contenido, ct).ConfigureAwait(false);
        File.Move(temporal, ruta, overwrite: true);
    }
}

/// <summary>Registro en DI de la apariencia avanzada.</summary>
public static class ConfiguracionAparienciaServicio
{
    /// <summary>
    /// Registra <see cref="ServicioApariencia"/> como singleton.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> fija la carpeta de datos, como el resto de servicios).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarApariencia(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

        servicios.AddSingleton(sp => new ServicioApariencia(carpeta, sp.GetRequiredService<ILogger<ServicioApariencia>>()));
        // Los temas propios se cargan al arrancar (no con la primera pagina), para que la hoja de temas ya los incluya.
        servicios.AddHostedService<CargaTemasPropiosAlArrancar>();
        return servicios;
    }
}

/// <summary>
/// Servicio de arranque que fuerza la creacion de <see cref="ServicioApariencia"/> (y con ella la carga de los temas propios desde disco).
/// </summary>
/// <param name="apariencia">Servicio de apariencia (su constructor carga los temas).</param>
public sealed class CargaTemasPropiosAlArrancar(ServicioApariencia apariencia) : IHostedService
{
    private readonly ServicioApariencia _apariencia = apariencia;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = _apariencia.ObtenerProgramacion();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
