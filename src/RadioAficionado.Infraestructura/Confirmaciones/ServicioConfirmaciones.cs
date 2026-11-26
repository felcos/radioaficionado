using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Adif;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Servicio orquestador que gestiona la subida y consulta de confirmaciones de QSOs
/// delegando al cliente externo correspondiente (LoTW, eQSL, Club Log).
/// Las dependencias de persistencia y credenciales son opcionales: sin ellas el servicio conserva el comportamiento
/// anterior (sin cruce ni persistencia de confirmaciones).
/// </summary>
public sealed class ServicioConfirmaciones : IServicioConfirmaciones
{
    private readonly IClienteLoTW _clienteLoTW;
    private readonly IClienteEQsl _clienteEQsl;
    private readonly IClienteClubLog _clienteClubLog;
    private readonly ConfiguracionLoTW _configuracionLoTW;
    private readonly ConfiguracionEQsl _configuracionEQsl;
    private readonly ConfiguracionClubLog _configuracionClubLog;
    private readonly ILogger<ServicioConfirmaciones> _logger;
    private readonly IRepositorioQso? _repositorioQso;
    private readonly IRepositorioConfirmaciones? _repositorioConfirmaciones;
    private readonly IUnidadDeTrabajo? _unidadDeTrabajo;
    private readonly IAlmacenCredenciales? _almacen;
    private readonly ConfiguracionConfirmaciones _ajustes;
    private readonly TimeProvider _tiempo;

    /// <summary>
    /// Inicializa una nueva instancia de <see cref="ServicioConfirmaciones"/>.
    /// </summary>
    /// <param name="clienteLoTW">Cliente de LoTW.</param>
    /// <param name="clienteEQsl">Cliente de eQSL.</param>
    /// <param name="clienteClubLog">Cliente de Club Log.</param>
    /// <param name="configuracionLoTW">Configuración de LoTW.</param>
    /// <param name="configuracionEQsl">Configuración de eQSL.</param>
    /// <param name="configuracionClubLog">Configuración de Club Log.</param>
    /// <param name="logger">Logger para registrar operaciones.</param>
    /// <param name="repositorioQso">Repositorio de contactos (necesario para cruzar confirmaciones).</param>
    /// <param name="repositorioConfirmaciones">Repositorio de estado de confirmaciones.</param>
    /// <param name="unidadDeTrabajo">Unidad de trabajo para persistir.</param>
    /// <param name="almacen">Almacén protegido de credenciales.</param>
    /// <param name="ajustes">Ajustes de confirmaciones (tolerancia del cruce, etc.).</param>
    /// <param name="tiempo">Proveedor de hora.</param>
    public ServicioConfirmaciones(
        IClienteLoTW clienteLoTW,
        IClienteEQsl clienteEQsl,
        IClienteClubLog clienteClubLog,
        ConfiguracionLoTW configuracionLoTW,
        ConfiguracionEQsl configuracionEQsl,
        ConfiguracionClubLog configuracionClubLog,
        ILogger<ServicioConfirmaciones> logger,
        IRepositorioQso? repositorioQso = null,
        IRepositorioConfirmaciones? repositorioConfirmaciones = null,
        IUnidadDeTrabajo? unidadDeTrabajo = null,
        IAlmacenCredenciales? almacen = null,
        ConfiguracionConfirmaciones? ajustes = null,
        TimeProvider? tiempo = null)
    {
        ArgumentNullException.ThrowIfNull(clienteLoTW);
        ArgumentNullException.ThrowIfNull(clienteEQsl);
        ArgumentNullException.ThrowIfNull(clienteClubLog);
        ArgumentNullException.ThrowIfNull(configuracionLoTW);
        ArgumentNullException.ThrowIfNull(configuracionEQsl);
        ArgumentNullException.ThrowIfNull(configuracionClubLog);
        ArgumentNullException.ThrowIfNull(logger);

        _clienteLoTW = clienteLoTW;
        _clienteEQsl = clienteEQsl;
        _clienteClubLog = clienteClubLog;
        _configuracionLoTW = configuracionLoTW;
        _configuracionEQsl = configuracionEQsl;
        _configuracionClubLog = configuracionClubLog;
        _logger = logger;
        _repositorioQso = repositorioQso;
        _repositorioConfirmaciones = repositorioConfirmaciones;
        _unidadDeTrabajo = unidadDeTrabajo;
        _almacen = almacen;
        _ajustes = ajustes ?? new ConfiguracionConfirmaciones();
        _tiempo = tiempo ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public Task<ResultadoSubida> SubirQsosAsync(IReadOnlyList<Qso> qsos, ServicioExterno servicio, CancellationToken ct = default)
    {
        return SubirInternoAsync(qsos, servicio, null, ct);
    }

    /// <inheritdoc />
    public Task<ResultadoSubida> SubirQsosDeIndicativoAsync(IReadOnlyList<Qso> qsos, ServicioExterno servicio, string indicativoPropio, CancellationToken ct = default)
    {
        return SubirInternoAsync(qsos, servicio, indicativoPropio, ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ConfirmacionQso>> ConsultarConfirmacionesAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        ResultadoDescarga resultado = await DescargarYCruzarAsync(servicio, ct).ConfigureAwait(false);
        return resultado.Confirmaciones;
    }

    /// <inheritdoc />
    public async Task<ResultadoDescarga> DescargarYCruzarAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        _logger.LogInformation("Consultando confirmaciones en {Servicio}.", servicio);

        string? contenidoAdif = servicio switch
        {
            ServicioExterno.LoTW => await _clienteLoTW.DescargarConfirmacionesAsync(ct).ConfigureAwait(false),
            ServicioExterno.EQsl => await DescargarEQslAsync(ct).ConfigureAwait(false),
            _ => string.Empty
        };

        if (string.IsNullOrWhiteSpace(contenidoAdif))
        {
            _logger.LogInformation("No se obtuvieron confirmaciones de {Servicio}.", servicio);
            return ResultadoVacio(servicio, "No se obtuvieron confirmaciones.");
        }

        ResultadoParseoConfirmaciones lectura = ParserConfirmacionesAdif.Parsear(contenidoAdif);

        if (_repositorioQso is null || _repositorioConfirmaciones is null || _unidadDeTrabajo is null)
        {
            _logger.LogWarning("Sin repositorios configurados: se descargaron {Cantidad} confirmaciones pero no se cruzan.", lectura.Confirmaciones.Count);
            return ResultadoVacio(servicio, "Servicio sin persistencia configurada: las confirmaciones no se han cruzado.", lectura.Confirmaciones.Count);
        }

        IReadOnlyList<Qso> locales = await _repositorioQso.ObtenerTodosAsync(ct).ConfigureAwait(false);
        ResultadoCruce cruce = CruzadorConfirmaciones.Cruzar(
            locales,
            lectura.Confirmaciones,
            TimeSpan.FromMinutes(_ajustes.ToleranciaCruceMinutos));

        IReadOnlyList<RegistroConfirmacion> existentes = await _repositorioConfirmaciones
            .ObtenerPorServicioAsync(servicio, ct)
            .ConfigureAwait(false);
        Dictionary<Guid, RegistroConfirmacion> porQso = existentes.ToDictionary(r => r.QsoId);

        DateTimeOffset ahora = _tiempo.GetUtcNow();
        List<ConfirmacionQso> devueltas = new();
        int nuevas = 0;
        int yaConfirmadas = 0;

        foreach (CoincidenciaConfirmacion coincidencia in cruce.Coincidencias)
        {
            DateTimeOffset fecha = coincidencia.Confirmacion.FechaConfirmacion ?? ahora;

            if (!porQso.TryGetValue(coincidencia.QsoId, out RegistroConfirmacion? registro))
            {
                registro = RegistroConfirmacion.Crear(coincidencia.QsoId, servicio);
                await _repositorioConfirmaciones.AgregarAsync(registro, ct).ConfigureAwait(false);
                porQso[coincidencia.QsoId] = registro;
            }

            if (registro.Estado == EstadoConfirmacion.Confirmado)
            {
                yaConfirmadas++;
                fecha = registro.FechaConfirmacion ?? fecha;
            }
            else
            {
                registro.MarcarConfirmado(fecha);
                nuevas++;
            }

            devueltas.Add(new ConfirmacionQso(coincidencia.QsoId, servicio, fecha.UtcDateTime, EstadoConfirmacion.Confirmado.ToString()));
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        string mensaje =
            $"{nuevas} confirmados nuevos, {yaConfirmadas} ya confirmados, {cruce.Ignoradas} ignorados (sin contacto local), " +
            $"{cruce.Duplicadas} duplicados" + (cruce.Ambiguas > 0 ? $", {cruce.Ambiguas} ambiguos (se eligió el más cercano en tiempo)." : ".");

        _logger.LogInformation(
            "Confirmaciones de {Servicio}: {Nuevas} nuevas, {Ya} ya confirmadas, {Ignoradas} ignoradas, {Duplicadas} duplicadas, {Ambiguas} ambiguas.",
            servicio, nuevas, yaConfirmadas, cruce.Ignoradas, cruce.Duplicadas, cruce.Ambiguas);

        return new ResultadoDescarga(
            servicio,
            lectura.Confirmaciones.Count,
            devueltas,
            nuevas,
            yaConfirmadas,
            cruce.Ignoradas,
            cruce.Duplicadas,
            cruce.Ambiguas,
            mensaje);
    }

    /// <inheritdoc />
    public async Task<bool> ObtenerEstadoAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        switch (servicio)
        {
            case ServicioExterno.LoTW:
                return !string.IsNullOrWhiteSpace(_configuracionLoTW.Usuario) &&
                       !string.IsNullOrWhiteSpace(await ObtenerPasswordLoTWAsync(ct).ConfigureAwait(false));
            case ServicioExterno.EQsl:
                return !string.IsNullOrWhiteSpace(_configuracionEQsl.Usuario) &&
                       !string.IsNullOrWhiteSpace(await ObtenerPasswordEQslAsync(ct).ConfigureAwait(false));
            case ServicioExterno.ClubLog:
                return !string.IsNullOrWhiteSpace(_configuracionClubLog.Email) &&
                       !string.IsNullOrWhiteSpace(await ObtenerPasswordClubLogAsync(ct).ConfigureAwait(false)) &&
                       !string.IsNullOrWhiteSpace(_configuracionClubLog.Indicativo) &&
                       !string.IsNullOrWhiteSpace(_configuracionClubLog.ApiKey);
            default:
                return false;
        }
    }

    private async Task<ResultadoSubida> SubirInternoAsync(IReadOnlyList<Qso> qsos, ServicioExterno servicio, string? indicativoPropio, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(qsos);

        if (qsos.Count == 0)
        {
            return new ResultadoSubida(false, 0, 0, "No hay QSOs para subir.", servicio);
        }

        _logger.LogInformation("Preparando subida de {Cantidad} QSOs a {Servicio}.", qsos.Count, servicio);

        // Convertir QSOs a ADIF
        IReadOnlyList<RegistroAdif> registros = ConvertidorAdifQso.ConvertirListaAAdif(qsos);
        string contenidoAdif = GeneradorAdif.Generar(registros);

        switch (servicio)
        {
            case ServicioExterno.LoTW:
                return string.IsNullOrWhiteSpace(indicativoPropio)
                    ? await _clienteLoTW.SubirAdifAsync(contenidoAdif, ct).ConfigureAwait(false)
                    : await _clienteLoTW.SubirAdifAsync(contenidoAdif, indicativoPropio, ct).ConfigureAwait(false);
            case ServicioExterno.EQsl:
                return await _clienteEQsl.SubirAdifAsync(
                    contenidoAdif,
                    _configuracionEQsl.Usuario,
                    await ObtenerPasswordEQslAsync(ct).ConfigureAwait(false),
                    ct).ConfigureAwait(false);
            case ServicioExterno.ClubLog:
                return await _clienteClubLog.SubirAdifAsync(
                    contenidoAdif,
                    _configuracionClubLog.Email,
                    await ObtenerPasswordClubLogAsync(ct).ConfigureAwait(false),
                    _configuracionClubLog.Indicativo,
                    ct).ConfigureAwait(false);
            default:
                return new ResultadoSubida(false, 0, 0, $"Servicio externo no soportado: {servicio}.", servicio);
        }
    }

    private async Task<string?> DescargarEQslAsync(CancellationToken ct)
    {
        return await _clienteEQsl.DescargarConfirmacionesAsync(
            _configuracionEQsl.Usuario,
            await ObtenerPasswordEQslAsync(ct).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }

    private static ResultadoDescarga ResultadoVacio(ServicioExterno servicio, string mensaje, int descargadas = 0)
    {
        return new ResultadoDescarga(servicio, descargadas, Array.Empty<ConfirmacionQso>(), 0, 0, 0, 0, 0, mensaje);
    }

    private Task<string> ObtenerPasswordLoTWAsync(CancellationToken ct) =>
        ResolutorCredenciales.ObtenerPasswordAsync(
            _almacen, ServicioExterno.LoTW, _configuracionLoTW.Usuario, _configuracionLoTW.Password,
            () => _configuracionLoTW.Password = string.Empty, ct);

    private Task<string> ObtenerPasswordEQslAsync(CancellationToken ct) =>
        ResolutorCredenciales.ObtenerPasswordAsync(
            _almacen, ServicioExterno.EQsl, _configuracionEQsl.Usuario, _configuracionEQsl.Password,
            () => _configuracionEQsl.Password = string.Empty, ct);

    private Task<string> ObtenerPasswordClubLogAsync(CancellationToken ct) =>
        ResolutorCredenciales.ObtenerPasswordAsync(
            _almacen, ServicioExterno.ClubLog, _configuracionClubLog.Email, _configuracionClubLog.Password,
            () => _configuracionClubLog.Password = string.Empty, ct);
}
