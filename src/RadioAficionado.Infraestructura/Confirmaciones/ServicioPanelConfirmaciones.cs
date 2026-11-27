using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Fachada del panel de confirmaciones compartida por el Servicio web local y el Escritorio.
/// </summary>
/// <remarks>
/// <para><b>Seguridad:</b> las credenciales solo se guardan cifradas en el <see cref="IAlmacenCredenciales"/>; nunca se devuelven
/// ni se registran. La contraseña NO se mantiene en los objetos de configuración en memoria (el almacén es la fuente).</para>
/// <para><b>Rendimiento:</b> el filtrado por estado se hace en memoria sobre el log completo, igual que el cálculo del envío.</para>
/// </remarks>
public sealed class ServicioPanelConfirmaciones : IServicioPanelConfirmaciones
{
    /// <summary>Nombre del secreto de contraseña en el almacén (coincide con <c>ResolutorCredenciales</c>).</summary>
    public const string NombrePassword = "password";

    /// <summary>Nombre del secreto de la clave de API de Club Log.</summary>
    public const string NombreClaveApi = "apikey";

    private static readonly ServicioExterno[] _serviciosEnLinea =
    {
        ServicioExterno.LoTW, ServicioExterno.EQsl, ServicioExterno.ClubLog
    };

    private static readonly ServicioExterno[] _serviciosConDescarga =
    {
        ServicioExterno.LoTW, ServicioExterno.EQsl
    };

    private readonly IServicioConfiguracion _configuracion;
    private readonly ConfiguracionLoTW _lotw;
    private readonly ConfiguracionEQsl _eqsl;
    private readonly ConfiguracionClubLog _clubLog;
    private readonly IAlmacenCredenciales _almacen;
    private readonly IServicioEnvioConfirmaciones _envio;
    private readonly IServicioConfirmaciones _confirmaciones;
    private readonly IServicioQslPapel _papel;
    private readonly IRepositorioQso _repositorioQso;
    private readonly IRepositorioConfirmaciones _repositorioConfirmaciones;
    private readonly ControlEnviosConfirmaciones _control;
    private readonly EstadoAutomatizacionConfirmaciones _estado;
    private readonly ILogger<ServicioPanelConfirmaciones> _logger;
    private readonly EntornoDeteccionTqsl? _entorno;

    /// <summary>
    /// Crea la fachada del panel de confirmaciones.
    /// </summary>
    /// <param name="configuracion">Servicio de configuración persistida.</param>
    /// <param name="lotw">Configuración en memoria de LoTW.</param>
    /// <param name="eqsl">Configuración en memoria de eQSL.</param>
    /// <param name="clubLog">Configuración en memoria de Club Log.</param>
    /// <param name="almacen">Almacén de credenciales cifradas.</param>
    /// <param name="envio">Casos de uso de envío.</param>
    /// <param name="confirmaciones">Servicio de subida y descarga.</param>
    /// <param name="papel">Servicio de QSL en papel.</param>
    /// <param name="repositorioQso">Repositorio de contactos.</param>
    /// <param name="repositorioConfirmaciones">Repositorio del estado de confirmación.</param>
    /// <param name="control">Control de envíos en curso y disyuntor.</param>
    /// <param name="estado">Estado de la automatización (avisos).</param>
    /// <param name="logger">Registro.</param>
    /// <param name="entorno">Entorno de detección de TQSL (null usa el real; para pruebas).</param>
    public ServicioPanelConfirmaciones(
        IServicioConfiguracion configuracion,
        ConfiguracionLoTW lotw,
        ConfiguracionEQsl eqsl,
        ConfiguracionClubLog clubLog,
        IAlmacenCredenciales almacen,
        IServicioEnvioConfirmaciones envio,
        IServicioConfirmaciones confirmaciones,
        IServicioQslPapel papel,
        IRepositorioQso repositorioQso,
        IRepositorioConfirmaciones repositorioConfirmaciones,
        ControlEnviosConfirmaciones control,
        EstadoAutomatizacionConfirmaciones estado,
        ILogger<ServicioPanelConfirmaciones> logger,
        EntornoDeteccionTqsl? entorno = null)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(lotw);
        ArgumentNullException.ThrowIfNull(eqsl);
        ArgumentNullException.ThrowIfNull(clubLog);
        ArgumentNullException.ThrowIfNull(almacen);
        ArgumentNullException.ThrowIfNull(envio);
        ArgumentNullException.ThrowIfNull(confirmaciones);
        ArgumentNullException.ThrowIfNull(papel);
        ArgumentNullException.ThrowIfNull(repositorioQso);
        ArgumentNullException.ThrowIfNull(repositorioConfirmaciones);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(estado);
        ArgumentNullException.ThrowIfNull(logger);

        _configuracion = configuracion;
        _lotw = lotw;
        _eqsl = eqsl;
        _clubLog = clubLog;
        _almacen = almacen;
        _envio = envio;
        _confirmaciones = confirmaciones;
        _papel = papel;
        _repositorioQso = repositorioQso;
        _repositorioConfirmaciones = repositorioConfirmaciones;
        _control = control;
        _estado = estado;
        _logger = logger;
        _entorno = entorno;
    }

    /// <inheritdoc />
    public async Task<AjustesPanelConfirmaciones> ObtenerAjustesAsync(CancellationToken ct = default)
    {
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        ConfiguracionConfirmacionesGuardada ajustes = completa.Confirmaciones;

        Dictionary<ServicioExterno, bool> tienePassword = new()
        {
            [ServicioExterno.LoTW] = await ExisteSecretoAsync(ServicioExterno.LoTW, ajustes.LoTWUsuario, NombrePassword, ct).ConfigureAwait(false),
            [ServicioExterno.EQsl] = await ExisteSecretoAsync(ServicioExterno.EQsl, ajustes.EQslUsuario, NombrePassword, ct).ConfigureAwait(false),
            [ServicioExterno.ClubLog] = await ExisteSecretoAsync(ServicioExterno.ClubLog, ajustes.ClubLogEmail, NombrePassword, ct).ConfigureAwait(false)
        };
        bool tieneClave = await ExisteSecretoAsync(ServicioExterno.ClubLog, ajustes.ClubLogEmail, NombreClaveApi, ct).ConfigureAwait(false);

        return new AjustesPanelConfirmaciones(ajustes, DetectarTqsl(ajustes.LoTWRutaTqsl), tienePassword, tieneClave);
    }

    /// <inheritdoc />
    public async Task GuardarAjustesAsync(ConfiguracionConfirmacionesGuardada ajustes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ajustes);

        ConfiguracionConfirmacionesGuardada limpios = Normalizar(ajustes);
        ValidarAjustes(limpios);

        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        ConfiguracionConfirmacionesGuardada anteriores = completa.Confirmaciones;

        // Si cambia la cuenta, los secretos de la cuenta anterior ya no sirven: se borran para no dejar huérfanos.
        await OlvidarSiCambiaCuentaAsync(ServicioExterno.LoTW, anteriores.LoTWUsuario, limpios.LoTWUsuario, ct).ConfigureAwait(false);
        await OlvidarSiCambiaCuentaAsync(ServicioExterno.EQsl, anteriores.EQslUsuario, limpios.EQslUsuario, ct).ConfigureAwait(false);
        await OlvidarSiCambiaCuentaAsync(ServicioExterno.ClubLog, anteriores.ClubLogEmail, limpios.ClubLogEmail, ct).ConfigureAwait(false);

        completa.Confirmaciones = limpios;
        await _configuracion.GuardarAsync(completa, ct).ConfigureAwait(false);

        foreach (ServicioExterno servicio in _serviciosEnLinea)
        {
            _estado.ReiniciarAvisosUnicos(servicio);
        }

        _estado.HuellaAplicada = null;
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        _logger.LogInformation("Ajustes de confirmaciones guardados.");
    }

    /// <inheritdoc />
    public async Task GuardarSecretoAsync(ServicioExterno servicio, string nombreSecreto, string secreto, CancellationToken ct = default)
    {
        if (!_serviciosEnLinea.Contains(servicio))
        {
            throw new ArgumentException("servicio: solo LoTW, eQSL y Club Log guardan credenciales.", nameof(servicio));
        }

        bool esPassword = string.Equals(nombreSecreto, NombrePassword, StringComparison.Ordinal);
        bool esClave = string.Equals(nombreSecreto, NombreClaveApi, StringComparison.Ordinal) && servicio == ServicioExterno.ClubLog;
        if (!esPassword && !esClave)
        {
            throw new ArgumentException("nombreSecreto: debe ser \"password\" (o \"apikey\" en Club Log).", nameof(nombreSecreto));
        }

        if (string.IsNullOrWhiteSpace(secreto))
        {
            throw new ArgumentException("secreto: no puede estar vacío.", nameof(secreto));
        }

        if (secreto.Length > 500 || secreto.Any(char.IsControl))
        {
            throw new ArgumentException("secreto: longitud o caracteres no válidos.", nameof(secreto));
        }

        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        string cuenta = ObtenerCuenta(servicio, completa.Confirmaciones);
        if (string.IsNullOrWhiteSpace(cuenta))
        {
            throw new ArgumentException("usuario: guarda primero el usuario (o correo) del servicio en los ajustes.", nameof(servicio));
        }

        await _almacen.GuardarAsync(servicio, cuenta, nombreSecreto, secreto, ct).ConfigureAwait(false);
        _estado.ReiniciarAvisosUnicos(servicio);
        _estado.HuellaAplicada = null;
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        _logger.LogInformation("Credencial {Nombre} de {Servicio} guardada (cifrada).", nombreSecreto, servicio);
    }

    /// <inheritdoc />
    public async Task<bool> EliminarCredencialesAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        if (!_serviciosEnLinea.Contains(servicio))
        {
            throw new ArgumentException("servicio: solo LoTW, eQSL y Club Log guardan credenciales.", nameof(servicio));
        }

        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        string cuenta = ObtenerCuenta(servicio, completa.Confirmaciones);
        if (string.IsNullOrWhiteSpace(cuenta))
        {
            return false;
        }

        bool borrado = await _almacen.EliminarAsync(servicio, cuenta, NombrePassword, ct).ConfigureAwait(false);
        if (servicio == ServicioExterno.ClubLog)
        {
            borrado |= await _almacen.EliminarAsync(servicio, cuenta, NombreClaveApi, ct).ConfigureAwait(false);
        }

        _estado.HuellaAplicada = null;
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        return borrado;
    }

    /// <inheritdoc />
    public async Task<ResultadoPruebaConfirmaciones> ProbarAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        ConfiguracionConfirmacionesGuardada g = completa.Confirmaciones;
        List<string> problemas = new();

        switch (servicio)
        {
            case ServicioExterno.LoTW:
                if (string.IsNullOrWhiteSpace(g.LoTWUsuario))
                {
                    problemas.Add("Falta el usuario de LoTW: escríbelo en los ajustes y guarda.");
                }

                if (!await ExisteSecretoAsync(servicio, g.LoTWUsuario, NombrePassword, ct).ConfigureAwait(false))
                {
                    problemas.Add("Falta la contraseña de LoTW: guárdala en el panel (se cifra en este equipo).");
                }

                EstadoTqsl tqsl = DetectarTqsl(g.LoTWRutaTqsl);
                if (!tqsl.Detectada)
                {
                    problemas.Add(tqsl.Mensaje);
                }

                if (g.LoTWUbicaciones.Count == 0 && string.IsNullOrWhiteSpace(g.LoTWNombreUbicacion))
                {
                    problemas.Add("Falta la ubicación de estación de TQSL: indica su nombre (o una por indicativo).");
                }

                break;

            case ServicioExterno.EQsl:
                if (string.IsNullOrWhiteSpace(g.EQslUsuario))
                {
                    problemas.Add("Falta el usuario de eQSL: escríbelo en los ajustes y guarda.");
                }

                if (!await ExisteSecretoAsync(servicio, g.EQslUsuario, NombrePassword, ct).ConfigureAwait(false))
                {
                    problemas.Add("Falta la contraseña de eQSL: guárdala en el panel (se cifra en este equipo).");
                }

                break;

            case ServicioExterno.ClubLog:
                if (string.IsNullOrWhiteSpace(g.ClubLogEmail))
                {
                    problemas.Add("Falta el correo de Club Log: escríbelo en los ajustes y guarda.");
                }

                if (string.IsNullOrWhiteSpace(g.ClubLogIndicativo))
                {
                    problemas.Add("Falta el indicativo registrado en Club Log.");
                }

                if (!await ExisteSecretoAsync(servicio, g.ClubLogEmail, NombrePassword, ct).ConfigureAwait(false))
                {
                    problemas.Add("Falta la contraseña de Club Log: guárdala en el panel (se cifra en este equipo).");
                }

                if (!await ExisteSecretoAsync(servicio, g.ClubLogEmail, NombreClaveApi, ct).ConfigureAwait(false))
                {
                    problemas.Add("Falta la clave de API de Club Log: guárdala en el panel.");
                }

                break;

            case ServicioExterno.QslPapel:
                return new ResultadoPruebaConfirmaciones(servicio, true, Array.Empty<string>(), "La QSL en papel no necesita configuración.");

            default:
                problemas.Add($"Servicio no soportado: {servicio}.");
                break;
        }

        string mensaje = problemas.Count == 0
            ? "La configuración está completa. (Esta comprobación no contacta con el servicio: el primer envío o descarga lo confirma.)"
            : $"Faltan {problemas.Count} cosa(s) por resolver.";
        return new ResultadoPruebaConfirmaciones(servicio, problemas.Count == 0, problemas, mensaje);
    }

    /// <inheritdoc />
    public async Task<ResumenPanelConfirmaciones> ObtenerResumenAsync(CancellationToken ct = default)
    {
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        ConfiguracionConfirmacionesGuardada g = completa.Confirmaciones;
        int total = await _repositorioQso.ContarAsync(ct).ConfigureAwait(false);

        List<EstadoServicioConfirmaciones> servicios = new();
        foreach (ServicioExterno servicio in new[] { ServicioExterno.LoTW, ServicioExterno.EQsl, ServicioExterno.ClubLog, ServicioExterno.QslPapel })
        {
            IReadOnlyDictionary<EstadoConfirmacion, int> conteo = await _repositorioConfirmaciones.ContarPorEstadoAsync(servicio, ct).ConfigureAwait(false);
            int enviados = conteo.GetValueOrDefault(EstadoConfirmacion.Enviado);
            int confirmados = conteo.GetValueOrDefault(EstadoConfirmacion.Confirmado);
            bool configurado = servicio == ServicioExterno.QslPapel || await _confirmaciones.ObtenerEstadoAsync(servicio, ct).ConfigureAwait(false);
            bool pausado = _control.EstaPausado(servicio, out DateTimeOffset hasta);

            servicios.Add(new EstadoServicioConfirmaciones(
                servicio,
                configurado,
                ObtenerCuenta(servicio, g),
                conteo.GetValueOrDefault(EstadoConfirmacion.SinEnviar),
                enviados,
                confirmados,
                conteo.GetValueOrDefault(EstadoConfirmacion.Rechazado),
                Math.Max(0, total - enviados - confirmados),
                pausado,
                pausado ? hasta : null,
                _control.EstaEnCurso(servicio)));
        }

        IReadOnlyList<Qso> papelPorEnviar = await _papel.ObtenerPendientesDeEnvioAsync(ct).ConfigureAwait(false);
        IReadOnlyList<Qso> papelPorRecibir = await _papel.ObtenerPendientesDeRecepcionAsync(ct).ConfigureAwait(false);

        return new ResumenPanelConfirmaciones(
            servicios,
            DetectarTqsl(g.LoTWRutaTqsl),
            total,
            papelPorEnviar.Count,
            papelPorRecibir.Count,
            g.Automatizacion.ModoEnvio,
            g.Automatizacion.DescargaPeriodica,
            _estado.AvisosSinLeer);
    }

    /// <inheritdoc />
    public async Task AplicarConfiguracionAsync(CancellationToken ct = default)
    {
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        ConfiguracionConfirmacionesGuardada g = completa.Confirmaciones;

        string claveApi = string.IsNullOrWhiteSpace(g.ClubLogEmail)
            ? string.Empty
            : await _almacen.ObtenerAsync(ServicioExterno.ClubLog, g.ClubLogEmail, NombreClaveApi, ct).ConfigureAwait(false) ?? string.Empty;

        // La huella incluye la clave para detectar cambios, pero se guarda solo su longitud: nunca el valor.
        string huella = JsonSerializer.Serialize(new { g, longitudClave = claveApi.Length });
        if (string.Equals(_estado.HuellaAplicada, huella, StringComparison.Ordinal))
        {
            return;
        }

        _lotw.Usuario = g.LoTWUsuario;
        _lotw.RutaTqsl = string.IsNullOrWhiteSpace(g.LoTWRutaTqsl) ? null : g.LoTWRutaTqsl;
        _lotw.IndicativoPropio = g.LoTWIndicativoPropio;
        _lotw.NombreUbicacionTqsl = string.IsNullOrWhiteSpace(g.LoTWNombreUbicacion) ? null : g.LoTWNombreUbicacion;
        _lotw.PlantillaArgumentosTqsl = string.IsNullOrWhiteSpace(g.LoTWPlantillaArgumentos)
            ? ConfiguracionLoTW.PlantillaArgumentosTqslPorDefecto
            : g.LoTWPlantillaArgumentos;
        _lotw.TiempoEsperaTqslSegundos = g.LoTWTiempoEsperaSegundos;
        _lotw.Ubicaciones.Clear();
        foreach (UbicacionLoTW ubicacion in g.LoTWUbicaciones)
        {
            _lotw.Ubicaciones.Add(new UbicacionLoTW { Indicativo = ubicacion.Indicativo, NombreUbicacion = ubicacion.NombreUbicacion });
        }

        _eqsl.Usuario = g.EQslUsuario;
        _clubLog.Email = g.ClubLogEmail;
        _clubLog.Indicativo = g.ClubLogIndicativo;
        _clubLog.ApiKey = claveApi;

        _estado.HuellaAplicada = huella;
    }

    /// <inheritdoc />
    public async Task<VistaPreviaEnvio> VistaPreviaAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        return await _envio.PrepararVistaPreviaAsync(servicio, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ResumenEnvio> EnviarAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        return await _envio.EnviarPendientesAsync(servicio, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ResultadoDescarga> DescargarAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        await AplicarConfiguracionAsync(ct).ConfigureAwait(false);
        return await _confirmaciones.DescargarYCruzarAsync(servicio, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PaginaContactosConfirmaciones> ListarContactosAsync(
        FiltroConfirmacionesContactos filtro,
        int pagina,
        int tamano,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        pagina = Math.Max(1, pagina);
        tamano = Math.Clamp(tamano, 1, 1000);

        IReadOnlyList<RegistroConfirmacion> registros = await _repositorioConfirmaciones.ObtenerTodosAsync(ct).ConfigureAwait(false);
        ILookup<Guid, RegistroConfirmacion> porQso = registros.ToLookup(r => r.QsoId);

        if (!filtro.TieneFiltroDeConfirmacion)
        {
            ResultadoPaginado<Qso> paginaBasica = await _repositorioQso.ObtenerPaginadoAsync(pagina, tamano, filtro.Basico, ct).ConfigureAwait(false);
            List<ContactoConConfirmaciones> simples = paginaBasica.Elementos
                .Select(q => Componer(q, porQso[q.Id].ToList()))
                .ToList();
            return new PaginaContactosConfirmaciones(simples, paginaBasica.TotalElementos);
        }

        int conteo = await _repositorioQso.ContarConFiltroAsync(filtro.Basico, ct).ConfigureAwait(false);
        ResultadoPaginado<Qso> todos = await _repositorioQso.ObtenerPaginadoAsync(1, Math.Max(1, conteo), filtro.Basico, ct).ConfigureAwait(false);

        List<Qso> coincidentes = todos.Elementos
            .Where(q => Cumple(porQso[q.Id].ToList(), filtro))
            .ToList();

        List<ContactoConConfirmaciones> paginaFiltrada = coincidentes
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(q => Componer(q, porQso[q.Id].ToList()))
            .ToList();

        return new PaginaContactosConfirmaciones(paginaFiltrada, coincidentes.Count);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<EstadoContactoServicio>>> ObtenerEstadosAsync(
        IReadOnlyCollection<Guid> qsoIds,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(qsoIds);

        HashSet<Guid> ids = qsoIds.ToHashSet();
        IReadOnlyList<RegistroConfirmacion> registros = await _repositorioConfirmaciones.ObtenerTodosAsync(ct).ConfigureAwait(false);

        return registros
            .Where(r => ids.Contains(r.QsoId))
            .GroupBy(r => r.QsoId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<EstadoContactoServicio>)g.Select(Convertir).OrderBy(e => e.Servicio).ToList());
    }

    /// <inheritdoc />
    public async Task<string> ExportarPendientesCsvAsync(CancellationToken ct = default)
    {
        IReadOnlyList<Qso> contactos = await _repositorioQso.ObtenerTodosAsync(ct).ConfigureAwait(false);
        IReadOnlyList<RegistroConfirmacion> registros = await _repositorioConfirmaciones.ObtenerTodosAsync(ct).ConfigureAwait(false);
        return ExportadorPendientesConfirmaciones.Generar(contactos, registros);
    }

    /// <inheritdoc />
    public IReadOnlyList<AvisoAutomatizacion> ObtenerAvisos() => _estado.ObtenerAvisos();

    /// <inheritdoc />
    public void MarcarAvisosLeidos() => _estado.MarcarAvisosLeidos();

    private static ContactoConConfirmaciones Componer(Qso qso, List<RegistroConfirmacion> registros)
    {
        bool confirmado = ConfirmacionesParaPremios.Desde(registros).Count > 0;
        return new ContactoConConfirmaciones(
            qso,
            registros.Select(Convertir).OrderBy(e => e.Servicio).ToList(),
            confirmado);
    }

    private static EstadoContactoServicio Convertir(RegistroConfirmacion r)
    {
        return new EstadoContactoServicio(r.Servicio, r.Estado, r.FechaEnvio, r.FechaConfirmacion, r.Motivo);
    }

    private static bool Cumple(List<RegistroConfirmacion> registros, FiltroConfirmacionesContactos filtro)
    {
        List<RegistroConfirmacion> candidatos = filtro.Servicio is null
            ? registros
            : registros.Where(r => r.Servicio == filtro.Servicio).ToList();

        if (filtro.Estado is not null)
        {
            if (filtro.Servicio is not null)
            {
                EstadoConfirmacion actual = candidatos.Count > 0 ? candidatos[0].Estado : EstadoConfirmacion.SinEnviar;
                if (actual != filtro.Estado)
                {
                    return false;
                }
            }
            else if (filtro.Estado == EstadoConfirmacion.SinEnviar)
            {
                // Sin servicio concreto, "sin enviar" significa que falta al menos un servicio en línea.
                bool algunoSinEnviar = _serviciosEnLinea.Any(s =>
                {
                    RegistroConfirmacion? r = registros.FirstOrDefault(x => x.Servicio == s);
                    return r is null || r.Estado == EstadoConfirmacion.SinEnviar;
                });
                if (!algunoSinEnviar)
                {
                    return false;
                }
            }
            else if (!candidatos.Any(r => r.Estado == filtro.Estado))
            {
                return false;
            }
        }

        if (filtro.UltimoEnvioDesde is not null || filtro.UltimoEnvioHasta is not null)
        {
            DateTimeOffset? ultimo = candidatos
                .Where(r => r.FechaEnvio is not null)
                .Select(r => r.FechaEnvio)
                .DefaultIfEmpty(null)
                .Max();
            if (ultimo is null)
            {
                return false;
            }

            if (filtro.UltimoEnvioDesde is not null &&
                ultimo.Value.UtcDateTime < filtro.UltimoEnvioDesde.Value.UtcDateTime.Date)
            {
                return false;
            }

            if (filtro.UltimoEnvioHasta is not null &&
                ultimo.Value.UtcDateTime >= filtro.UltimoEnvioHasta.Value.UtcDateTime.Date.AddDays(1))
            {
                return false;
            }
        }

        return true;
    }

    private EstadoTqsl DetectarTqsl(string? rutaConfigurada)
    {
        string? ruta = DetectorTqsl.Detectar(rutaConfigurada, _entorno ?? EntornoDeteccionTqsl.Actual());
        if (ruta is not null)
        {
            return new EstadoTqsl(true, ruta, "TQSL detectada.");
        }

        return new EstadoTqsl(
            false,
            null,
            "No se encuentra TQSL (la herramienta oficial de firma de LoTW). Instálala desde arrl.org/tqsl y crea tu certificado y la ubicación de estación; o indica su ruta en los ajustes.");
    }

    private async Task<bool> ExisteSecretoAsync(ServicioExterno servicio, string cuenta, string nombre, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cuenta))
        {
            return false;
        }

        string? valor = await _almacen.ObtenerAsync(servicio, cuenta, nombre, ct).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(valor);
    }

    private async Task OlvidarSiCambiaCuentaAsync(ServicioExterno servicio, string anterior, string nueva, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(anterior) || string.Equals(anterior, nueva, StringComparison.Ordinal))
        {
            return;
        }

        await _almacen.EliminarAsync(servicio, anterior, NombrePassword, ct).ConfigureAwait(false);
        if (servicio == ServicioExterno.ClubLog)
        {
            await _almacen.EliminarAsync(servicio, anterior, NombreClaveApi, ct).ConfigureAwait(false);
        }
    }

    private static string ObtenerCuenta(ServicioExterno servicio, ConfiguracionConfirmacionesGuardada g)
    {
        return servicio switch
        {
            ServicioExterno.LoTW => g.LoTWUsuario,
            ServicioExterno.EQsl => g.EQslUsuario,
            ServicioExterno.ClubLog => g.ClubLogEmail,
            _ => string.Empty
        };
    }

    private static ConfiguracionConfirmacionesGuardada Normalizar(ConfiguracionConfirmacionesGuardada origen)
    {
        ConfiguracionConfirmacionesGuardada destino = new()
        {
            LoTWUsuario = (origen.LoTWUsuario ?? string.Empty).Trim(),
            LoTWRutaTqsl = string.IsNullOrWhiteSpace(origen.LoTWRutaTqsl) ? null : origen.LoTWRutaTqsl.Trim(),
            LoTWIndicativoPropio = (origen.LoTWIndicativoPropio ?? string.Empty).Trim().ToUpperInvariant(),
            LoTWNombreUbicacion = string.IsNullOrWhiteSpace(origen.LoTWNombreUbicacion) ? null : origen.LoTWNombreUbicacion.Trim(),
            LoTWPlantillaArgumentos = string.IsNullOrWhiteSpace(origen.LoTWPlantillaArgumentos) ? null : origen.LoTWPlantillaArgumentos.Trim(),
            LoTWTiempoEsperaSegundos = origen.LoTWTiempoEsperaSegundos,
            EQslUsuario = (origen.EQslUsuario ?? string.Empty).Trim(),
            ClubLogEmail = (origen.ClubLogEmail ?? string.Empty).Trim(),
            ClubLogIndicativo = (origen.ClubLogIndicativo ?? string.Empty).Trim().ToUpperInvariant()
        };

        foreach (UbicacionLoTW u in origen.LoTWUbicaciones ?? new List<UbicacionLoTW>())
        {
            destino.LoTWUbicaciones.Add(new UbicacionLoTW
            {
                Indicativo = (u.Indicativo ?? string.Empty).Trim().ToUpperInvariant(),
                NombreUbicacion = (u.NombreUbicacion ?? string.Empty).Trim()
            });
        }

        AutomatizacionConfirmaciones a = origen.Automatizacion ?? new AutomatizacionConfirmaciones();
        destino.Automatizacion = new AutomatizacionConfirmaciones
        {
            ModoEnvio = a.ModoEnvio,
            IntervaloEnvioMinutos = a.IntervaloEnvioMinutos,
            DescargaPeriodica = a.DescargaPeriodica,
            IntervaloDescargaHoras = a.IntervaloDescargaHoras,
            ServiciosEnvio = (a.ServiciosEnvio ?? new List<ServicioExterno>()).Distinct().ToList(),
            ServiciosDescarga = (a.ServiciosDescarga ?? new List<ServicioExterno>()).Distinct().ToList(),
            AvisarNovedades = a.AvisarNovedades
        };

        return destino;
    }

    private static void ValidarAjustes(ConfiguracionConfirmacionesGuardada g)
    {
        ValidarLongitud("LoTWUsuario", g.LoTWUsuario, 100);
        ValidarLongitud("EQslUsuario", g.EQslUsuario, 100);
        ValidarLongitud("ClubLogEmail", g.ClubLogEmail, 200);
        ValidarLongitud("ClubLogIndicativo", g.ClubLogIndicativo, 20);
        ValidarLongitud("LoTWIndicativoPropio", g.LoTWIndicativoPropio, 20);
        ValidarLongitud("LoTWNombreUbicacion", g.LoTWNombreUbicacion, 100);
        ValidarLongitud("LoTWRutaTqsl", g.LoTWRutaTqsl, 260);

        // IsNullOrEmpty intencionado: un valor solo con espacios debe llegar a la validacion de formato y rechazarse; no relajar.
        if (!string.IsNullOrEmpty(g.ClubLogEmail) &&
            (g.ClubLogEmail.Count(c => c == '@') != 1 || g.ClubLogEmail.StartsWith('@') || g.ClubLogEmail.EndsWith('@') || g.ClubLogEmail.Contains(' ')))
        {
            throw new ArgumentException("ClubLogEmail: no parece un correo válido.");
        }

        if (!string.IsNullOrWhiteSpace(g.LoTWRutaTqsl) && g.LoTWRutaTqsl.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            throw new ArgumentException("LoTWRutaTqsl: contiene caracteres no válidos.");
        }

        // IsNullOrEmpty intencionado: un valor solo con espacios debe llegar a la validacion de formato y rechazarse; no relajar.
        if (!string.IsNullOrEmpty(g.LoTWPlantillaArgumentos) &&
            (!g.LoTWPlantillaArgumentos.Contains("{entrada}", StringComparison.Ordinal) ||
             !g.LoTWPlantillaArgumentos.Contains("{salida}", StringComparison.Ordinal)))
        {
            throw new ArgumentException("LoTWPlantillaArgumentos: debe contener {entrada} y {salida}.");
        }

        if (g.LoTWTiempoEsperaSegundos is < 10 or > 600)
        {
            throw new ArgumentException("LoTWTiempoEsperaSegundos: debe estar entre 10 y 600.");
        }

        if (g.LoTWUbicaciones.Count > 50)
        {
            throw new ArgumentException("LoTWUbicaciones: máximo 50 ubicaciones.");
        }

        foreach (UbicacionLoTW u in g.LoTWUbicaciones)
        {
            if (string.IsNullOrWhiteSpace(u.Indicativo) || string.IsNullOrWhiteSpace(u.NombreUbicacion))
            {
                throw new ArgumentException("LoTWUbicaciones: cada ubicación necesita indicativo y nombre.");
            }

            ValidarLongitud("LoTWUbicaciones.Indicativo", u.Indicativo, 20);
            ValidarLongitud("LoTWUbicaciones.NombreUbicacion", u.NombreUbicacion, 100);
        }

        AutomatizacionConfirmaciones a = g.Automatizacion;
        if (!Enum.IsDefined(a.ModoEnvio))
        {
            throw new ArgumentException("ModoEnvio: valor no válido.");
        }

        if (a.IntervaloEnvioMinutos < AutomatizacionConfirmaciones.IntervaloMinimoMinutos || a.IntervaloEnvioMinutos > 10080)
        {
            throw new ArgumentException($"IntervaloEnvioMinutos: debe estar entre {AutomatizacionConfirmaciones.IntervaloMinimoMinutos} y 10080.");
        }

        if (a.IntervaloDescargaHoras is < 1 or > 168)
        {
            throw new ArgumentException("IntervaloDescargaHoras: debe estar entre 1 y 168.");
        }

        if (a.ServiciosEnvio.Any(s => !_serviciosEnLinea.Contains(s)))
        {
            throw new ArgumentException("ServiciosEnvio: solo LoTW, eQSL y Club Log.");
        }

        if (a.ServiciosDescarga.Any(s => !_serviciosConDescarga.Contains(s)))
        {
            throw new ArgumentException("ServiciosDescarga: solo LoTW y eQSL (Club Log no devuelve confirmaciones).");
        }
    }

    private static void ValidarLongitud(string campo, string? valor, int maximo)
    {
        if (valor is not null && valor.Length > maximo)
        {
            throw new ArgumentException($"{campo}: máximo {maximo} caracteres.");
        }

        if (valor is not null && valor.Any(char.IsControl))
        {
            throw new ArgumentException($"{campo}: contiene caracteres de control.");
        }
    }
}
