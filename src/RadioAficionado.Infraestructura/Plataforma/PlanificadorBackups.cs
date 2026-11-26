using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>Resultado de una pasada del planificador.</summary>
/// <param name="Codigo"><c>no_toca</c>, <c>desactivado</c>, <c>ocupado</c> (otro proceso la esta haciendo), <c>creada</c> o <c>fallo</c>.</param>
/// <param name="Ruta">Copia creada (si procede).</param>
/// <param name="Borradas">Copias borradas por la retencion.</param>
public sealed record ResultadoPlanificador(string Codigo, string? Ruta, int Borradas);

/// <summary>
/// Copias periodicas: crea una copia cuando pasa la frecuencia indicada, la verifica y aplica la retencion por antiguedad. Si la copia nueva falla
/// NO se aplica la retencion (la anterior se conserva) y se anota el fallo. Un bloqueo de fichero evita copias duplicadas cuando el Servicio y el
/// Escritorio corren a la vez sobre la misma carpeta.
/// </summary>
public sealed class PlanificadorBackups
{
    private readonly IRestauradorBackup _restaurador;
    private readonly ServicioAjustesPlataforma _ajustes;
    private readonly string _rutaBloqueo;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly IRegistroAuditoriaConfig? _auditoria;
    private readonly ILogger<PlanificadorBackups> _logger;

    /// <summary>Crea el planificador.</summary>
    /// <param name="restaurador">Creacion, verificacion y retencion de copias.</param>
    /// <param name="ajustes">Ajustes de la plataforma.</param>
    /// <param name="carpetaDatos">Carpeta de datos (alli vive el bloqueo).</param>
    /// <param name="logger">Registro.</param>
    /// <param name="reloj">Reloj (nulo: hora UTC).</param>
    /// <param name="auditoria">Registro de cambios (opcional).</param>
    public PlanificadorBackups(
        IRestauradorBackup restaurador,
        ServicioAjustesPlataforma ajustes,
        string carpetaDatos,
        ILogger<PlanificadorBackups> logger,
        Func<DateTimeOffset>? reloj = null,
        IRegistroAuditoriaConfig? auditoria = null)
    {
        _restaurador = restaurador ?? throw new ArgumentNullException(nameof(restaurador));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _rutaBloqueo = Path.Combine(carpetaDatos, "copias.lock");
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
        _auditoria = auditoria;
    }

    /// <summary>Indica si toca crear una copia.</summary>
    /// <param name="ultima">Fecha de la ultima copia (nulo si no hay ninguna).</param>
    /// <param name="ahora">Hora actual.</param>
    /// <param name="frecuenciaHoras">Frecuencia en horas.</param>
    /// <returns>True si ha pasado la frecuencia (o no hay copias).</returns>
    public static bool DebeCrear(DateTimeOffset? ultima, DateTimeOffset ahora, int frecuenciaHoras) =>
        ultima is null || ahora - ultima.Value >= TimeSpan.FromHours(Math.Max(1, frecuenciaHoras));

    /// <summary>Ejecuta una pasada: crea, verifica y retiene si procede.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoPlanificador> EjecutarSiProcedeAsync(CancellationToken ct = default)
    {
        AjustesCopias copias = _ajustes.Obtener().Copias;
        if (!copias.Automatica)
        {
            return new ResultadoPlanificador("desactivado", null, 0);
        }

        DateTimeOffset? ultima = _restaurador.ListarCopias().Select(c => (DateTimeOffset?)c.FechaUtc).FirstOrDefault();
        if (!DebeCrear(ultima, _reloj(), copias.FrecuenciaHoras))
        {
            return new ResultadoPlanificador("no_toca", null, 0);
        }

        FileStream? bloqueo = AdquirirBloqueo();
        if (bloqueo is null)
        {
            return new ResultadoPlanificador("ocupado", null, 0);
        }

        try
        {
            // Con el bloqueo ya en nuestra mano, otro proceso pudo crear la copia justo antes: se vuelve a mirar.
            ultima = _restaurador.ListarCopias().Select(c => (DateTimeOffset?)c.FechaUtc).FirstOrDefault();
            if (!DebeCrear(ultima, _reloj(), copias.FrecuenciaHoras))
            {
                return new ResultadoPlanificador("no_toca", null, 0);
            }

            ResultadoBackup resultado = await _restaurador.CrearCopiaAsync(ct).ConfigureAwait(false);
            ResultadoVerificacionCopia? verificacion = resultado.Exitoso ? await _restaurador.VerificarAsync(resultado.RutaArchivo, ct).ConfigureAwait(false) : null;
            if (!resultado.Exitoso || verificacion is null || !verificacion.Integra)
            {
                _logger.LogWarning("La copia automatica fallo ({Mensaje}); se conserva la anterior.", resultado.Mensaje);
                if (_auditoria is not null)
                {
                    await _auditoria.RegistrarAsync("copia", "La copia automatica fallo; se conserva la anterior", "sistema", ct).ConfigureAwait(false);
                }

                if (resultado.Exitoso && Directory.Exists(resultado.RutaArchivo))
                {
                    // Una copia danada no debe ocupar sitio en la retencion ni dar falsa seguridad.
                    TryBorrar(resultado.RutaArchivo);
                }

                return new ResultadoPlanificador("fallo", null, 0);
            }

            int borradas = await _restaurador.AplicarRetencionAsync(copias.Diarias, copias.Semanales, copias.Mensuales, ct).ConfigureAwait(false);
            return new ResultadoPlanificador("creada", resultado.RutaArchivo, borradas);
        }
        finally
        {
            bloqueo.Dispose();
        }
    }

    private FileStream? AdquirirBloqueo()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_rutaBloqueo)!);
            return new FileStream(_rutaBloqueo, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private void TryBorrar(string ruta)
    {
        try
        {
            Directory.Delete(ruta, recursive: true);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo borrar la copia danada {Ruta}.", ruta);
        }
    }
}
