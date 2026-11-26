using Microsoft.AspNetCore.Mvc;
using System.Text;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Adif;
using RadioAficionado.Servicio.Dtos;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// API REST para acceso al logbook local desde la UI de operacion.
/// </summary>
[Route("api/logbook")]
[ApiController]
public sealed class LogbookApiController : ControllerBase
{
    private readonly IRepositorioQso _repositorioQso;
    private readonly IUnidadDeTrabajo _unidadDeTrabajo;
    private readonly ILogger<LogbookApiController> _logger;
    private readonly IServicioPanelConfirmaciones? _confirmaciones;
    private readonly IPublicadorQsoGuardado? _publicador;
    private readonly IRepositorioCamposAdif? _camposAdif;
    private readonly IServicioConfiguracion? _configuracion;

    /// <summary>Indicativo propio de reserva cuando la estacion aun no tiene uno configurado (conserva el comportamiento anterior).</summary>
    private const string IndicativoPropioDeReserva = "MI0AAA";

    /// <summary>
    /// Tamanio maximo permitido para archivos ADIF (5 MB).
    /// </summary>
    private const long TamanoMaximoArchivo = 5 * 1024 * 1024;

    /// <summary>
    /// Crea el controlador API de logbook.
    /// </summary>
    public LogbookApiController(
        IRepositorioQso repositorioQso,
        IUnidadDeTrabajo unidadDeTrabajo,
        ILogger<LogbookApiController> logger,
        IServicioPanelConfirmaciones? confirmaciones = null,
        IPublicadorQsoGuardado? publicador = null,
        IRepositorioCamposAdif? camposAdif = null,
        IServicioConfiguracion? configuracion = null)
    {
        _configuracion = configuracion;
        _confirmaciones = confirmaciones;
        _publicador = publicador;
        _camposAdif = camposAdif;
        _repositorioQso = repositorioQso ?? throw new ArgumentNullException(nameof(repositorioQso));
        _unidadDeTrabajo = unidadDeTrabajo ?? throw new ArgumentNullException(nameof(unidadDeTrabajo));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Obtiene QSOs paginados con filtro de busqueda opcional y filtros por estado de confirmacion.
    /// </summary>
    /// <param name="pagina">Pagina (base 1).</param>
    /// <param name="porPagina">Tamanio de pagina (1 a 200).</param>
    /// <param name="busqueda">Indicativo (busqueda parcial).</param>
    /// <param name="servicio">Servicio o medio: LoTW, EQsl, ClubLog o QslPapel.</param>
    /// <param name="estado">Estado: SinEnviar, Enviado, Confirmado o Rechazado.</param>
    /// <param name="envioDesde">Fecha de ultimo envio desde (AAAA-MM-DD).</param>
    /// <param name="envioHasta">Fecha de ultimo envio hasta (AAAA-MM-DD).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Pagina de QSOs; <c>confirmado</c> es true solo con una confirmacion real (no con "sincronizado").</returns>
    [HttpGet]
    public async Task<IActionResult> ObtenerQsos(
        [FromQuery] int pagina = 1,
        [FromQuery] int porPagina = 50,
        [FromQuery] string? busqueda = null,
        [FromQuery] string? servicio = null,
        [FromQuery] string? estado = null,
        [FromQuery] string? envioDesde = null,
        [FromQuery] string? envioHasta = null,
        CancellationToken ct = default)
    {
        if (pagina < 1) { pagina = 1; }
        if (porPagina < 1 || porPagina > 200) { porPagina = 50; }

        if (_confirmaciones is null)
        {
            FiltroQso? filtroSimple = null;
            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                filtroSimple = new FiltroQso(Indicativo: busqueda.Trim().ToUpperInvariant());
            }

            ResultadoPaginado<Qso> simple = await _repositorioQso
                .ObtenerPaginadoAsync(pagina, porPagina, filtroSimple, ct)
                .ConfigureAwait(false);

            // Sin servicio de confirmaciones no se puede saber si hay confirmacion real: nunca se usa "Sincronizado".
            return Ok(new
            {
                total = simple.TotalElementos,
                qsos = simple.Elementos.Select(q => DescribirQso(q, false, Array.Empty<EstadoContactoServicio>()))
            });
        }

        if (!ConfirmacionesApiController.TryConstruirFiltro(busqueda, servicio, estado, envioDesde, envioHasta, out FiltroConfirmacionesContactos? filtro, out string? error))
        {
            return BadRequest(new { mensaje = error });
        }

        PaginaContactosConfirmaciones resultado = await _confirmaciones
            .ListarContactosAsync(filtro!, pagina, porPagina, ct)
            .ConfigureAwait(false);

        object respuesta = new
        {
            total = resultado.Total,
            qsos = resultado.Contactos.Select(c => DescribirQso(c.Qso, c.Confirmado, c.Estados))
        };

        return Ok(respuesta);
    }

    private static object DescribirQso(Qso q, bool confirmado, IReadOnlyList<EstadoContactoServicio> estados)
    {
        return new
        {
            id = q.Id,
            fechaHora = q.FechaHoraInicio.ToString("yyyy-MM-dd HH:mm"),
            indicativo = q.IndicativoContacto.Valor,
            banda = q.Frecuencia.ObtenerBanda()?.ToString() ?? "",
            modo = q.Modo.ToString(),
            rstEnviado = q.SenalEnviada,
            rstRecibido = q.SenalRecibida,
            grid = q.LocalizadorContacto?.ToString() ?? "",
            dxcc = "",
            confirmado,
            confirmaciones = estados.Select(ConfirmacionesApiController.DescribirEstado)
        };
    }

    /// <summary>
    /// Registra un QSO desde el panel de operacion. Los campos minimos son
    /// indicativo, frecuencia, modo, RST enviado y RST recibido.
    /// </summary>
    /// <param name="registro">Datos del QSO a registrar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>OK con el id del QSO creado, BadRequest si hay datos invalidos, o Conflict si es duplicado.</returns>
    [HttpPost("registrar")]
    public async Task<IActionResult> RegistrarQso([FromBody] RegistroQsoDto registro, CancellationToken ct)
    {
        if (registro is null)
        {
            return BadRequest(new { mensaje = "El cuerpo de la peticion no puede ser nulo." });
        }

        if (string.IsNullOrWhiteSpace(registro.Indicativo))
        {
            return BadRequest(new { mensaje = "El indicativo es obligatorio." });
        }

        if (string.IsNullOrWhiteSpace(registro.RstEnviado))
        {
            return BadRequest(new { mensaje = "El RST enviado es obligatorio." });
        }

        if (string.IsNullOrWhiteSpace(registro.RstRecibido))
        {
            return BadRequest(new { mensaje = "El RST recibido es obligatorio." });
        }

        if (string.IsNullOrWhiteSpace(registro.Modo))
        {
            return BadRequest(new { mensaje = "El modo de operacion es obligatorio." });
        }

        if (!Enum.TryParse<ModoOperacion>(registro.Modo, ignoreCase: true, out ModoOperacion modo))
        {
            return BadRequest(new { mensaje = $"El modo '{registro.Modo}' no es valido." });
        }

        Indicativo indicativoContacto;
        try
        {
            indicativoContacto = new Indicativo(registro.Indicativo);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }

        Frecuencia frecuencia;
        try
        {
            frecuencia = Frecuencia.DesdeHz(registro.FrecuenciaHz);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }

        Localizador? localizador = null;
        if (!string.IsNullOrWhiteSpace(registro.Grid))
        {
            try
            {
                localizador = new Localizador(registro.Grid);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        Indicativo indicativoPropio = await ObtenerIndicativoPropioAsync(ct).ConfigureAwait(false);

        string? notas = null;
        List<string> partesNotas = new();
        if (!string.IsNullOrWhiteSpace(registro.Nombre))
        {
            partesNotas.Add($"Nombre: {registro.Nombre.Trim()}");
        }
        if (!string.IsNullOrWhiteSpace(registro.Comentario))
        {
            partesNotas.Add(registro.Comentario.Trim());
        }
        if (partesNotas.Count > 0)
        {
            notas = string.Join(" | ", partesNotas);
        }

        Qso qso = Qso.Crear(
            indicativoPropio,
            indicativoContacto,
            DateTimeOffset.UtcNow,
            frecuencia,
            modo,
            registro.RstEnviado,
            potencia: null,
            localizadorContacto: localizador,
            notas: notas);

        qso.Completar(DateTimeOffset.UtcNow, registro.RstRecibido);

        bool esDuplicado = await _repositorioQso.ExisteDuplicadoAsync(
            qso.IndicativoContacto,
            qso.FechaHoraInicio,
            qso.Frecuencia,
            qso.Modo,
            ct).ConfigureAwait(false);

        if (esDuplicado)
        {
            return Conflict(new { mensaje = $"Ya existe un QSO con {registro.Indicativo} en la misma frecuencia, modo y horario." });
        }

        await _repositorioQso.AgregarAsync(qso, ct).ConfigureAwait(false);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // Avisa al UDP de WSJT-X, a N1MM+, a Wavelog y al roster (PRP interoperabilidad-log).
        _publicador?.NotificarGuardado(qso, "local");

        _logger.LogInformation(
            "QSO registrado: {Indicativo} en {Frecuencia} modo {Modo}",
            registro.Indicativo, frecuencia, modo);

        return Ok(new { id = qso.Id });
    }

    /// <summary>
    /// Lee el indicativo propio de la configuracion de la estacion; si falta o no es valido usa el marcador de reserva.
    /// </summary>
    private async Task<Indicativo> ObtenerIndicativoPropioAsync(CancellationToken ct)
    {
        if (_configuracion is not null)
        {
            try
            {
                string? texto = (await _configuracion.CargarAsync(ct).ConfigureAwait(false)).Estacion.IndicativoPropio;
                if (!string.IsNullOrWhiteSpace(texto))
                {
                    return new Indicativo(texto.Trim());
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "No se pudo leer el indicativo propio de la configuracion; se usa el marcador de reserva.");
            }
        }

        return new Indicativo(IndicativoPropioDeReserva);
    }

    /// <summary>
    /// Exporta todo el logbook como un fichero ADIF descargable (boton "Exportar ADIF" del logbook).
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Fichero ADIF (<c>text/plain</c>) con todos los contactos.</returns>
    [HttpGet("exportar-adif")]
    public async Task<IActionResult> ExportarAdif(CancellationToken ct)
    {
        IReadOnlyList<Qso> todos = await _repositorioQso.ObtenerTodosAsync(ct).ConfigureAwait(false);
        IReadOnlyList<RegistroAdif> registros = ConvertidorAdifQso.ConvertirListaAAdif(todos);
        string contenido = GeneradorAdif.Generar(registros);
        string nombre = $"radioaficionado-{DateTime.UtcNow:yyyyMMdd-HHmm}.adi";

        return File(Encoding.UTF8.GetBytes(contenido), "text/plain; charset=utf-8", nombre);
    }

    /// <summary>
    /// Importa QSOs desde un archivo ADIF. Parsea el archivo, convierte a entidades,
    /// detecta duplicados y persiste los QSOs nuevos.
    /// </summary>
    /// <param name="archivo">Archivo ADIF (.adi o .adif) enviado como form-data.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la importacion con contadores detallados.</returns>
    [HttpPost("importar-adif")]
    [RequestSizeLimit(TamanoMaximoArchivo)]
    public async Task<IActionResult> ImportarAdif(IFormFile archivo, CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0)
        {
            return BadRequest(new { mensaje = "No se recibio ningun archivo o esta vacio." });
        }

        if (archivo.Length > TamanoMaximoArchivo)
        {
            return BadRequest(new { mensaje = "El archivo excede el tamanio maximo permitido de 5 MB." });
        }

        string extension = Path.GetExtension(archivo.FileName).ToLowerInvariant();
        if (extension is not ".adi" and not ".adif")
        {
            return BadRequest(new { mensaje = "Solo se aceptan archivos con extension .adi o .adif." });
        }

        List<string> detallesErrores = new();
        List<Qso> guardados = new();
        int importados = 0;
        int errores = 0;
        int duplicados = 0;

        try
        {
            using Stream flujo = archivo.OpenReadStream();
            ResultadoParserAdif resultadoParseo = await ParserAdif.ParsearDesdeStreamAsync(flujo, ct)
                .ConfigureAwait(false);

            _logger.LogInformation(
                "Archivo ADIF parseado: {TotalRegistros} registros, {Advertencias} advertencias",
                resultadoParseo.TotalRegistros, resultadoParseo.Advertencias.Count);

            // Agregar advertencias del parser como detalles informativos
            foreach (string advertencia in resultadoParseo.Advertencias)
            {
                detallesErrores.Add($"Advertencia ADIF: {advertencia}");
            }

            int indiceRegistro = 0;
            foreach (RegistroAdif registro in resultadoParseo.Registros)
            {
                indiceRegistro++;

                Qso? qso = ConvertidorAdifQso.ConvertirAQso(registro);
                if (qso is null)
                {
                    errores++;
                    string indicativo = registro.Indicativo ?? "(sin indicativo)";
                    detallesErrores.Add($"Registro #{indiceRegistro}: no se pudo convertir el QSO con {indicativo}.");
                    continue;
                }

                bool esDuplicado = await _repositorioQso.ExisteDuplicadoAsync(
                    qso.IndicativoContacto,
                    qso.FechaHoraInicio,
                    qso.Frecuencia,
                    qso.Modo,
                    ct).ConfigureAwait(false);

                if (esDuplicado)
                {
                    duplicados++;
                    detallesErrores.Add(
                        $"Registro #{indiceRegistro}: duplicado ({qso.IndicativoContacto.Valor} " +
                        $"{qso.FechaHoraInicio:yyyy-MM-dd HH:mm}).");
                    continue;
                }

                await _repositorioQso.AgregarAsync(qso, ct).ConfigureAwait(false);
                if (_camposAdif is not null)
                {
                    // Los campos ADIF que la aplicacion no interpreta se conservan para reexportarlos sin perderlos.
                    string? extras = RadioAficionado.Infraestructura.Adif.CamposAdifDesconocidos.ASerializar(RadioAficionado.Infraestructura.Adif.CamposAdifDesconocidos.Extraer(registro));
                    if (extras is not null)
                    {
                        await _camposAdif.GuardarAsync(qso.Id, extras, ct).ConfigureAwait(false);
                    }
                }

                guardados.Add(qso);
                importados++;
            }

            if (importados > 0)
            {
                await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
                foreach (Qso guardado in guardados)
                {
                    _publicador?.NotificarGuardado(guardado, "adif");
                }
            }

            _logger.LogInformation(
                "Importacion ADIF completada: {Importados} nuevos, {Duplicados} duplicados, {Errores} errores",
                importados, duplicados, errores);

            return Ok(new
            {
                importados,
                errores = errores + duplicados,
                detalles = detallesErrores
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error al importar archivo ADIF: {NombreArchivo}", archivo.FileName);
            return BadRequest(new { mensaje = $"Error al procesar el archivo ADIF: {ex.Message}" });
        }
    }
}
