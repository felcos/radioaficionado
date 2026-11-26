using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.HerramientasExtra;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Infraestructura.HerramientasExtra;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Memoria de radio tal como viaja por la API.</summary>
/// <param name="Id">Identificador (ignorado al crear).</param>
/// <param name="Grupo">Grupo.</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="FrecuenciaHz">Frecuencia de recepcion.</param>
/// <param name="Duplex"><c>Ninguno</c>, <c>Mas</c>, <c>Menos</c> o <c>Split</c>.</param>
/// <param name="SeparacionHz">Separacion o frecuencia de transmision.</param>
/// <param name="Modo">Modo.</param>
/// <param name="TipoTono"><c>Ninguno</c>, <c>Tono</c>, <c>TSQL</c>, <c>DTCS</c> o <c>Cruzado</c>.</param>
/// <param name="TonoRxHz10">Tono de recepcion en decimas de hercio.</param>
/// <param name="TonoTxHz10">Tono de transmision en decimas de hercio.</param>
/// <param name="CodigoDtcs">Codigo DTCS.</param>
/// <param name="PotenciaVatios">Potencia.</param>
/// <param name="Orden">Orden en el grupo.</param>
/// <param name="Notas">Notas.</param>
/// <param name="FechaCreacion">Fecha de creacion.</param>
/// <param name="FueraDeBandas">True si la frecuencia no es de radioaficion (solo salida).</param>
public sealed record MemoriaDto(Guid? Id, string? Grupo, string? Nombre, long FrecuenciaHz, string? Duplex, long? SeparacionHz, string? Modo, string? TipoTono,
    int? TonoRxHz10, int? TonoTxHz10, int? CodigoDtcs, double? PotenciaVatios, int Orden, string? Notas, DateTimeOffset? FechaCreacion, bool FueraDeBandas);

/// <summary>Cuerpo de las calculadoras y del guardado de calculos.</summary>
/// <param name="Entradas">Entradas por nombre, en texto.</param>
/// <param name="Nombre">Nombre del calculo (solo al guardar o exportar).</param>
/// <param name="Tipo">Calculadora (solo al guardar o exportar).</param>
/// <param name="Notas">Notas (solo al guardar o exportar).</param>
public sealed record SolicitudCalculoDto(Dictionary<string, string>? Entradas, string? Nombre, string? Tipo, string? Notas);

/// <summary>Cuerpo de la importacion o previsualizacion de memorias.</summary>
/// <param name="Contenido">Texto del fichero.</param>
/// <param name="Formato"><c>auto</c>, <c>chirp</c> o <c>propio</c>.</param>
/// <param name="Grupo">Grupo de destino opcional.</param>
/// <param name="Politica"><c>omitir</c>, <c>fusionar</c> o <c>todo</c>.</param>
public sealed record ImportarMemoriasDto(string? Contenido, string? Formato, string? Grupo, string? Politica);

/// <summary>Cuerpo para configurar una herramienta externa.</summary>
/// <param name="Ruta">Ruta absoluta del ejecutable (vacia para desactivar).</param>
/// <param name="LicenciaAceptada">True si el usuario acepta la licencia mostrada.</param>
public sealed record ConfigurarExternaDto(string? Ruta, bool LicenciaAceptada);

/// <summary>Cuerpo para preparar o lanzar una recepcion de SatDump.</summary>
/// <param name="Satelite">Nombre del satelite.</param>
/// <param name="Perfil">Perfil opcional (APT, LRPT, HRPT).</param>
/// <param name="Aos">Inicio del paso.</param>
/// <param name="Los">Fin del paso.</param>
public sealed record RecepcionSatDumpDto(string? Satelite, string? Perfil, DateTimeOffset? Aos, DateTimeOffset? Los);

/// <summary>Cuerpo de una simulacion.</summary>
/// <param name="Tipo"><c>dipolo</c>, <c>vertical</c> o <c>yagi</c>.</param>
/// <param name="FrecuenciaMhz">Frecuencia.</param>
/// <param name="AlturaMetros">Altura.</param>
/// <param name="RadioHiloMm">Radio del hilo.</param>
/// <param name="Elementos">Elementos del yagi.</param>
public sealed record SimularNecDto(string? Tipo, double FrecuenciaMhz, double AlturaMetros, double RadioHiloMm, int Elementos);

/// <summary>
/// API local de las herramientas extra: calculadoras de antena y linea, calculos guardados, libreta de memorias (importar, exportar,
/// aplicar a la radio) y herramientas externas opcionales (SatDump, simulador NEC).
/// </summary>
/// <remarks>
/// Contrato de errores: 400 entrada invalida (campo y motivo), 403 no autorizado, 404 no encontrado, 409 importacion en curso o recepcion
/// en curso, 413 fichero mayor de 5 MB, 503 herramienta externa no configurada o ausente, 504 la herramienta no respondio a tiempo,
/// 500 error interno generico (detalle en el log).
/// </remarks>
[Route("api/herramientas")]
[ApiController]
[RequierePanelRig]
public sealed class HerramientasExtraApiController : ControllerBase
{
    private const long MaximoCuerpoBytes = 6L * 1024 * 1024;

    private readonly ServicioMemorias _memorias;
    private readonly ServicioAplicarMemoria _aplicar;
    private readonly IAlmacenCalculos _calculos;
    private readonly ProveedorCatalogoCables _cables;
    private readonly ServicioSatDump _satdump;
    private readonly AdaptadorSimuladorNec _nec;
    private readonly IEjecutorHerramientaExterna _ejecutor;
    private readonly ILogger<HerramientasExtraApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="memorias">Libreta de memorias.</param>
    /// <param name="aplicar">Aplicar memoria a la radio.</param>
    /// <param name="calculos">Calculos guardados.</param>
    /// <param name="cables">Catalogo de cables.</param>
    /// <param name="satdump">Integracion con SatDump.</param>
    /// <param name="nec">Simulador NEC.</param>
    /// <param name="ejecutor">Ejecutor de herramientas externas (reactivacion).</param>
    /// <param name="logger">Registro.</param>
    public HerramientasExtraApiController(ServicioMemorias memorias, ServicioAplicarMemoria aplicar, IAlmacenCalculos calculos, ProveedorCatalogoCables cables,
        ServicioSatDump satdump, AdaptadorSimuladorNec nec, IEjecutorHerramientaExterna ejecutor, ILogger<HerramientasExtraApiController> logger)
    {
        _memorias = memorias ?? throw new ArgumentNullException(nameof(memorias));
        _aplicar = aplicar ?? throw new ArgumentNullException(nameof(aplicar));
        _calculos = calculos ?? throw new ArgumentNullException(nameof(calculos));
        _cables = cables ?? throw new ArgumentNullException(nameof(cables));
        _satdump = satdump ?? throw new ArgumentNullException(nameof(satdump));
        _nec = nec ?? throw new ArgumentNullException(nameof(nec));
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private ObjectResult Error(int codigo, string codigoMensaje, string? campo = null) => StatusCode(codigo, new { mensaje = codigoMensaje, codigoMensaje, campo });

    // ------------------------------------------------------------------ Calculadoras

    /// <summary>Tipos de calculadora, ejemplos precargados y catalogo de cables.</summary>
    /// <returns>Datos para montar la pantalla.</returns>
    [HttpGet("calc/tipos")]
    public IActionResult TiposCalculadora()
    {
        CatalogoCables catalogo = _cables.Obtener(out IReadOnlyList<string> errores);
        return Ok(new
        {
            tipos = DespachadorCalculos.Tipos,
            ejemplos = DespachadorCalculos.Ejemplos,
            cables = catalogo.Cables.OrderBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
                .Select(c => new { c.Id, c.Nombre, c.ImpedanciaOhm, c.FactorVelocidad, c.Fuente, c.EsPersonalizado }),
            erroresCatalogo = errores,
            ficheroCables = _cables.Ruta,
        });
    }

    /// <summary>Ejecuta una calculadora.</summary>
    /// <param name="tipo">Tipo de calculadora.</param>
    /// <param name="cuerpo">Entradas.</param>
    /// <returns>Resultado con formulas, hipotesis y avisos; 400 si la entrada es invalida.</returns>
    [HttpPost("calc/{tipo}")]
    public IActionResult Calcular(string tipo, [FromBody] SolicitudCalculoDto cuerpo)
    {
        try
        {
            RespuestaCalculo r = DespachadorCalculos.Calcular(tipo, cuerpo.Entradas ?? new Dictionary<string, string>(), _cables.Obtener(out _));
            if (!r.Resultado.Valido)
            {
                return Error(StatusCodes.Status400BadRequest, r.Resultado.CodigoError ?? "Calc_Err_Falta", r.Resultado.Campo);
            }

            return Ok(Proyectar(r));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calculando {Tipo}", tipo);
            return Error(StatusCodes.Status500InternalServerError, "error_interno");
        }
    }

    /// <summary>Exporta un calculo como texto plano (entradas, resultados y formulas).</summary>
    /// <param name="cuerpo">Calculo a exportar.</param>
    /// <returns>Fichero de texto; 400 si el calculo no es valido.</returns>
    [HttpPost("calc/exportar")]
    public IActionResult ExportarCalculo([FromBody] SolicitudCalculoDto cuerpo)
    {
        Dictionary<string, string> entradas = cuerpo.Entradas ?? new Dictionary<string, string>();
        RespuestaCalculo r = DespachadorCalculos.Calcular(cuerpo.Tipo ?? string.Empty, entradas, _cables.Obtener(out _));
        if (!r.Resultado.Valido)
        {
            return Error(StatusCodes.Status400BadRequest, r.Resultado.CodigoError ?? "Calc_Err_Falta", r.Resultado.Campo);
        }

        string texto = DespachadorCalculos.ExportarTexto(cuerpo.Nombre ?? string.Empty, r.Tipo, entradas, r.Resultado, cuerpo.Notas);
        return File(Encoding.UTF8.GetBytes(texto), "text/plain; charset=utf-8", "calculo.txt");
    }

    /// <summary>Lista los calculos guardados.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Calculos del mas reciente al mas antiguo.</returns>
    [HttpGet("calc/guardados")]
    public async Task<IActionResult> ListarCalculos(CancellationToken ct) => Ok(await _calculos.ListarAsync(ct).ConfigureAwait(false));

    /// <summary>Guarda un calculo con nombre y notas.</summary>
    /// <param name="cuerpo">Calculo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El calculo guardado; 400 si falta el nombre o el tipo es desconocido.</returns>
    [HttpPost("calc/guardados")]
    public async Task<IActionResult> GuardarCalculo([FromBody] SolicitudCalculoDto cuerpo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cuerpo.Nombre) || cuerpo.Nombre.Length > 80)
        {
            return Error(StatusCodes.Status400BadRequest, "Calc_Err_NombreInvalido", "nombre");
        }

        if (!DespachadorCalculos.Tipos.Contains((cuerpo.Tipo ?? string.Empty).Trim().ToLowerInvariant()))
        {
            return Error(StatusCodes.Status400BadRequest, "Calc_Err_TipoDesconocido", "tipo");
        }

        string? notas = string.IsNullOrWhiteSpace(cuerpo.Notas) ? null : cuerpo.Notas.Trim();
        if (notas is { Length: > 2000 })
        {
            return Error(StatusCodes.Status400BadRequest, "Calc_Err_NotasLargas", "notas");
        }

        CalculoGuardado c = new(Guid.NewGuid(), cuerpo.Nombre.Trim(), cuerpo.Tipo!.Trim().ToLowerInvariant(), cuerpo.Entradas ?? new Dictionary<string, string>(), notas, DateTimeOffset.UtcNow);
        await _calculos.GuardarAsync(c, ct).ConfigureAwait(false);
        return Ok(c);
    }

    /// <summary>Borra un calculo guardado.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpDelete("calc/guardados/{id:guid}")]
    public async Task<IActionResult> BorrarCalculo(Guid id, CancellationToken ct)
    {
        return await _calculos.EliminarAsync(id, ct).ConfigureAwait(false) ? NoContent() : Error(StatusCodes.Status404NotFound, "no_encontrado");
    }

    // ------------------------------------------------------------------ Memorias

    /// <summary>Lista las memorias con busqueda y grupo opcionales, mas los grupos y el estado de la radio.</summary>
    /// <param name="grupo">Grupo.</param>
    /// <param name="q">Texto buscado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Memorias, grupos, si hay radio y cuantos borrados se pueden deshacer.</returns>
    [HttpGet("memorias")]
    public async Task<IActionResult> ListarMemorias([FromQuery] string? grupo, [FromQuery] string? q, CancellationToken ct)
    {
        IReadOnlyList<MemoriaRadio> lista = await _memorias.ListarAsync(grupo, q, ct).ConfigureAwait(false);
        IReadOnlyList<(string Grupo, int Cantidad)> grupos = await _memorias.ListarGruposAsync(ct).ConfigureAwait(false);
        return Ok(new
        {
            memorias = lista.Select(ADto),
            grupos = grupos.Select(g => new { grupo = g.Grupo, cantidad = g.Cantidad }),
            hayRadio = _aplicar.HayRadio,
            deshacer = _memorias.Estado.Pendientes,
        });
    }

    /// <summary>Crea una memoria.</summary>
    /// <param name="dto">Memoria.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La memoria creada; 400 con campo y motivo si no es valida.</returns>
    [HttpPost("memorias")]
    public async Task<IActionResult> CrearMemoria([FromBody] MemoriaDto dto, CancellationToken ct)
    {
        MemoriaRadio m = DeDto(dto, out string? errorEnum, out string? campoEnum);
        if (errorEnum is not null)
        {
            return Error(StatusCodes.Status400BadRequest, errorEnum, campoEnum);
        }

        ErrorMemoria? error = await _memorias.CrearAsync(m, ct).ConfigureAwait(false);
        return error is null ? Ok(ADto(m)) : Error(StatusCodes.Status400BadRequest, error.Codigo, error.Campo);
    }

    /// <summary>Edita una memoria.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="dto">Nuevos valores.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La memoria editada; 404 si no existe; 400 si no es valida.</returns>
    [HttpPut("memorias/{id:guid}")]
    public async Task<IActionResult> EditarMemoria(Guid id, [FromBody] MemoriaDto dto, CancellationToken ct)
    {
        MemoriaRadio m = DeDto(dto, out string? errorEnum, out string? campoEnum);
        if (errorEnum is not null)
        {
            return Error(StatusCodes.Status400BadRequest, errorEnum, campoEnum);
        }

        (bool encontrada, ErrorMemoria? error) = await _memorias.EditarAsync(id, m, ct).ConfigureAwait(false);
        if (!encontrada)
        {
            return Error(StatusCodes.Status404NotFound, "no_encontrado");
        }

        return error is null ? Ok(ADto(m)) : Error(StatusCodes.Status400BadRequest, error.Codigo, error.Campo);
    }

    /// <summary>Borra una memoria (se puede deshacer durante la sesion).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpDelete("memorias/{id:guid}")]
    public async Task<IActionResult> BorrarMemoria(Guid id, CancellationToken ct)
    {
        return await _memorias.BorrarAsync(id, ct).ConfigureAwait(false) ? NoContent() : Error(StatusCodes.Status404NotFound, "no_encontrado");
    }

    /// <summary>Recupera el ultimo borrado de la sesion.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La memoria restaurada o 404 si no hay nada que deshacer.</returns>
    [HttpPost("memorias/deshacer")]
    public async Task<IActionResult> DeshacerBorrado(CancellationToken ct)
    {
        MemoriaRadio? m = await _memorias.DeshacerBorradoAsync(ct).ConfigureAwait(false);
        return m is null ? Error(StatusCodes.Status404NotFound, "Mem_Err_NadaQueDeshacer") : Ok(ADto(m));
    }

    /// <summary>Ordena un grupo por nombre o frecuencia.</summary>
    /// <param name="grupo">Grupo.</param>
    /// <param name="criterio">Criterio.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>204 o 400 si el criterio no existe.</returns>
    [HttpPost("memorias/ordenar")]
    public async Task<IActionResult> OrdenarMemorias([FromQuery] string grupo, [FromQuery] string criterio, CancellationToken ct)
    {
        return await _memorias.OrdenarGrupoAsync(grupo, criterio, ct).ConfigureAwait(false) ? NoContent() : Error(StatusCodes.Status400BadRequest, "Mem_Err_Criterio", "criterio");
    }

    /// <summary>Mueve una memoria dentro de su grupo.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="posicion">Nueva posicion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpPost("memorias/{id:guid}/mover")]
    public async Task<IActionResult> MoverMemoria(Guid id, [FromQuery] int posicion, CancellationToken ct)
    {
        return await _memorias.MoverAsync(id, posicion, ct).ConfigureAwait(false) ? NoContent() : Error(StatusCodes.Status404NotFound, "no_encontrado");
    }

    /// <summary>Lee un fichero sin guardar: filas validas, rechazadas, columnas ignoradas y duplicados.</summary>
    /// <param name="dto">Contenido y formato.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista previa de la importacion.</returns>
    [HttpPost("memorias/previsualizar")]
    [RequestSizeLimit(MaximoCuerpoBytes)]
    public async Task<IActionResult> Previsualizar([FromBody] ImportarMemoriasDto dto, CancellationToken ct)
    {
        try
        {
            (ResultadoLectura lectura, int duplicadas) = await _memorias.PrevisualizarAsync(dto.Contenido ?? string.Empty, LeerFormato(dto.Formato), ct).ConfigureAwait(false);
            if (lectura.Memorias.Count == 0 && lectura.Rechazadas.Count == 1 && lectura.Rechazadas[0].Linea == 0)
            {
                return Error(StatusCodes.Status400BadRequest, lectura.Rechazadas[0].Codigo);
            }

            return Ok(new
            {
                formato = lectura.Formato.ToString(),
                validas = lectura.Memorias.Count,
                rechazadas = lectura.Rechazadas,
                columnasIgnoradas = lectura.ColumnasIgnoradas,
                fueraDeBandas = lectura.FueraDeBandas,
                duplicadas,
                muestra = lectura.Memorias.Take(20).Select(ADto),
            });
        }
        catch (FicheroDemasiadoGrandeException)
        {
            return Error(StatusCodes.Status413PayloadTooLarge, "Mem_Err_FicheroGrande");
        }
    }

    /// <summary>Importa un fichero de memorias.</summary>
    /// <param name="dto">Contenido, formato, grupo y politica de duplicados.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen; 400 fichero ilegible; 409 importacion en curso; 413 fichero grande.</returns>
    [HttpPost("memorias/importar")]
    [RequestSizeLimit(MaximoCuerpoBytes)]
    public async Task<IActionResult> Importar([FromBody] ImportarMemoriasDto dto, CancellationToken ct)
    {
        try
        {
            PoliticaDuplicados politica = (dto.Politica ?? "omitir").ToLowerInvariant() switch
            {
                "fusionar" => PoliticaDuplicados.Fusionar,
                "todo" => PoliticaDuplicados.ImportarTodo,
                _ => PoliticaDuplicados.Omitir,
            };
            ResultadoImportacionMemorias r = await _memorias.ImportarAsync(dto.Contenido ?? string.Empty, LeerFormato(dto.Formato), dto.Grupo, politica, ct).ConfigureAwait(false);
            if (r.Importadas == 0 && r.Fusionadas == 0 && r.Omitidas == 0 && r.Rechazadas.Count == 1 && r.Rechazadas[0].Linea == 0)
            {
                return Error(StatusCodes.Status400BadRequest, r.Rechazadas[0].Codigo);
            }

            return Ok(new
            {
                formato = r.Formato.ToString(),
                importadas = r.Importadas,
                fusionadas = r.Fusionadas,
                omitidas = r.Omitidas,
                rechazadas = r.Rechazadas,
                columnasIgnoradas = r.ColumnasIgnoradas,
                fueraDeBandas = r.FueraDeBandas,
                duplicadas = r.Duplicadas,
            });
        }
        catch (ImportacionEnCursoException)
        {
            return Error(StatusCodes.Status409Conflict, "Mem_Err_ImportacionEnCurso");
        }
        catch (FicheroDemasiadoGrandeException)
        {
            return Error(StatusCodes.Status413PayloadTooLarge, "Mem_Err_FicheroGrande");
        }
    }

    /// <summary>Avisos de campos que el formato de destino no puede guardar.</summary>
    /// <param name="formato">Formato (<c>chirp</c> o <c>propio</c>).</param>
    /// <param name="grupo">Grupo opcional.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista de campos y memorias afectadas.</returns>
    [HttpGet("memorias/exportar/avisos")]
    public async Task<IActionResult> AvisosExportacion([FromQuery] string? formato, [FromQuery] string? grupo, CancellationToken ct)
    {
        IReadOnlyList<AvisoExportacion> avisos = await _memorias.AvisosExportacionAsync(LeerFormato(formato), grupo, ct).ConfigureAwait(false);
        return Ok(avisos);
    }

    /// <summary>Exporta las memorias en el formato elegido.</summary>
    /// <param name="formato">Formato (<c>chirp</c> o <c>propio</c>).</param>
    /// <param name="grupo">Grupo opcional.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Fichero CSV.</returns>
    [HttpGet("memorias/exportar")]
    public async Task<IActionResult> Exportar([FromQuery] string? formato, [FromQuery] string? grupo, CancellationToken ct)
    {
        ExportacionMemorias e = await _memorias.ExportarAsync(LeerFormato(formato), grupo, ct).ConfigureAwait(false);
        string nombre = e.Formato == FormatoMemorias.Chirp ? "memorias-chirp.csv" : "memorias-radioaficionado.csv";
        return File(new UTF8Encoding(false).GetBytes(e.Contenido), "text/csv; charset=utf-8", nombre);
    }

    /// <summary>Pone la frecuencia y el modo de una memoria en la radio activa.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="confirmar">True si el usuario confirmo aplicar una frecuencia fuera de su licencia.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado; 409 si requiere confirmacion; 503 si no hay radio; 404 si no existe.</returns>
    [HttpPost("memorias/{id:guid}/aplicar")]
    public async Task<IActionResult> AplicarMemoria(Guid id, [FromQuery] bool confirmar, CancellationToken ct)
    {
        try
        {
            ResultadoAplicarMemoria r = await _aplicar.AplicarAsync(id, confirmar, ct).ConfigureAwait(false);
            return r.Estado switch
            {
                EstadoAplicarMemoria.Aplicada => Ok(new { aplicada = true, aviso = r.MensajeCompliance }),
                EstadoAplicarMemoria.SinRadio => Error(StatusCodes.Status503ServiceUnavailable, "Mem_Err_SinRadio"),
                EstadoAplicarMemoria.NoEncontrada => Error(StatusCodes.Status404NotFound, "no_encontrado"),
                _ => StatusCode(StatusCodes.Status409Conflict, new { mensaje = "Mem_Err_FueraDeLicencia", codigoMensaje = "Mem_Err_FueraDeLicencia", detalle = r.MensajeCompliance }),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error aplicando la memoria {Id} a la radio", id);
            return Error(StatusCodes.Status503ServiceUnavailable, "Mem_Err_RadioNoResponde");
        }
    }

    // ------------------------------------------------------------------ Herramientas externas

    /// <summary>Estado de SatDump y del simulador NEC, licencias y catalogos de recepcion.</summary>
    /// <returns>Estado para la pantalla.</returns>
    [HttpGet("externas/estado")]
    public IActionResult EstadoExternas()
    {
        EstadoSatDump s = _satdump.Estado();
        (bool configurado, bool existe, bool licencia, bool circuito, string? ruta) = _nec.Estado();
        return Ok(new
        {
            satdump = new { s.Configurado, s.Existe, s.LicenciaAceptada, s.CircuitoAbierto, s.Ruta, s.EnCurso, licencia = ServicioSatDump.LicenciaTexto, carpeta = _satdump.CarpetaSalidas },
            nec = new { configurado, existe, licenciaAceptada = licencia, circuitoAbierto = circuito, ruta, licencia = AdaptadorSimuladorNec.LicenciaTexto },
            perfiles = CatalogoRecepcionSatelites.Perfiles,
            satelites = CatalogoRecepcionSatelites.Satelites,
        });
    }

    /// <summary>Configura la ruta de SatDump y la aceptacion de su licencia.</summary>
    /// <param name="dto">Ruta y licencia.</param>
    /// <returns>204 o 400 si la ruta no es valida.</returns>
    [HttpPut("externas/satdump")]
    public IActionResult ConfigurarSatDump([FromBody] ConfigurarExternaDto dto)
    {
        string? error = _satdump.Configurar(dto.Ruta, dto.LicenciaAceptada);
        return error is null ? NoContent() : Error(StatusCodes.Status400BadRequest, error, "ruta");
    }

    /// <summary>Prepara los parametros de recepcion sin lanzar nada.</summary>
    /// <param name="dto">Satelite, perfil y paso.</param>
    /// <returns>Plan con los argumentos que se usarian.</returns>
    [HttpPost("externas/satdump/preparar")]
    public IActionResult PrepararSatDump([FromBody] RecepcionSatDumpDto dto)
    {
        (PlanRecepcion? plan, string? error) = _satdump.Preparar(dto.Satelite ?? string.Empty, dto.Perfil, dto.Aos, dto.Los);
        return plan is null ? Error(StatusCodes.Status400BadRequest, error ?? "Sat_Err_SateliteDesconocido", "satelite") : Ok(plan);
    }

    /// <summary>Prepara y lanza una recepcion en segundo plano.</summary>
    /// <param name="dto">Satelite, perfil y paso.</param>
    /// <returns>Sesion creada; 400 parametros; 409 ya hay una en curso; 503 no configurado o ausente.</returns>
    [HttpPost("externas/satdump/lanzar")]
    public IActionResult LanzarSatDump([FromBody] RecepcionSatDumpDto dto)
    {
        (PlanRecepcion? plan, string? errorPlan) = _satdump.Preparar(dto.Satelite ?? string.Empty, dto.Perfil, dto.Aos, dto.Los);
        if (plan is null)
        {
            return Error(StatusCodes.Status400BadRequest, errorPlan ?? "Sat_Err_SateliteDesconocido", "satelite");
        }

        (SesionRecepcion? sesion, string? error) = _satdump.Lanzar(plan);
        if (sesion is null)
        {
            int codigo = error == "Sat_Err_EnCurso" ? StatusCodes.Status409Conflict : StatusCodes.Status503ServiceUnavailable;
            return Error(codigo, error ?? "Sat_Err_NoConfigurada");
        }

        return Ok(ASesion(sesion));
    }

    /// <summary>Lista las recepciones de esta ejecucion.</summary>
    /// <returns>Sesiones, la mas reciente primero.</returns>
    [HttpGet("externas/satdump/sesiones")]
    public IActionResult ListarSesiones() => Ok(_satdump.Listar().Select(ASesion));

    /// <summary>Estado de una recepcion.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>Sesion o 404.</returns>
    [HttpGet("externas/satdump/sesiones/{id}")]
    public IActionResult VerSesion(string id)
    {
        SesionRecepcion? s = _satdump.Obtener(id);
        return s is null ? Error(StatusCodes.Status404NotFound, "no_encontrado") : Ok(ASesion(s));
    }

    /// <summary>Cancela una recepcion en curso.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>204 o 404.</returns>
    [HttpPost("externas/satdump/sesiones/{id}/cancelar")]
    public IActionResult CancelarSesion(string id) => _satdump.Cancelar(id) ? NoContent() : Error(StatusCodes.Status404NotFound, "no_encontrado");

    /// <summary>Sirve una imagen de la galeria de una recepcion (solo dentro de su carpeta y con extension de imagen).</summary>
    /// <param name="id">Identificador de la sesion.</param>
    /// <param name="ruta">Ruta relativa de la imagen.</param>
    /// <returns>La imagen o 404.</returns>
    [HttpGet("externas/satdump/sesiones/{id}/imagen")]
    public IActionResult Imagen(string id, [FromQuery] string ruta)
    {
        string? completa = _satdump.RutaImagen(id, ruta);
        if (completa is null)
        {
            return Error(StatusCodes.Status404NotFound, "no_encontrado");
        }

        string tipo = string.Equals(Path.GetExtension(completa), ".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
        return PhysicalFile(completa, tipo);
    }

    /// <summary>Reactiva SatDump tras abrirse el interruptor de circuito.</summary>
    /// <returns>204.</returns>
    [HttpPost("externas/satdump/reactivar")]
    public IActionResult ReactivarSatDump()
    {
        _ejecutor.Reactivar(ServicioSatDump.IdHerramienta);
        return NoContent();
    }

    /// <summary>Borra las salidas de recepciones antiguas segun los dias configurados.</summary>
    /// <returns>Cuantas carpetas se borraron.</returns>
    [HttpPost("externas/satdump/limpiar")]
    public IActionResult LimpiarSatDump() => Ok(new { borradas = _satdump.LimpiarSalidasAntiguas() });

    /// <summary>Configura la ruta del simulador y la aceptacion de su licencia.</summary>
    /// <param name="dto">Ruta y licencia.</param>
    /// <returns>204 o 400.</returns>
    [HttpPut("externas/nec")]
    public IActionResult ConfigurarNec([FromBody] ConfigurarExternaDto dto)
    {
        string? error = _nec.Configurar(dto.Ruta, dto.LicenciaAceptada);
        return error is null ? NoContent() : Error(StatusCodes.Status400BadRequest, error, "ruta");
    }

    /// <summary>Reactiva el simulador tras abrirse el interruptor de circuito.</summary>
    /// <returns>204.</returns>
    [HttpPost("externas/nec/reactivar")]
    public IActionResult ReactivarNec()
    {
        _ejecutor.Reactivar(AdaptadorSimuladorNec.IdHerramienta);
        return NoContent();
    }

    /// <summary>Simula un diseno con el simulador externo.</summary>
    /// <param name="dto">Diseno.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Impedancia y ganancia; 400 parametros; 503 no configurado; 504 tiempo agotado.</returns>
    [HttpPost("externas/nec/simular")]
    public async Task<IActionResult> Simular([FromBody] SimularNecDto dto, CancellationToken ct)
    {
        ResultadoSimulacion r = await _nec.SimularAsync(new DisenoNec(dto.Tipo ?? string.Empty, dto.FrecuenciaMhz, dto.AlturaMetros, dto.RadioHiloMm, dto.Elementos), ct).ConfigureAwait(false);
        if (r.Estado == EstadoHerramienta.Correcto)
        {
            return Ok(new { resistenciaOhm = r.ResistenciaOhm, reactanciaOhm = r.ReactanciaOhm, gananciaDbi = r.GananciaDbi, roe50 = r.Roe50 });
        }

        int codigo = r.Estado switch
        {
            EstadoHerramienta.TiempoAgotado => StatusCodes.Status504GatewayTimeout,
            EstadoHerramienta.NoConfigurada or EstadoHerramienta.NoEncontrada or EstadoHerramienta.CircuitoAbierto => StatusCodes.Status503ServiceUnavailable,
            _ => r.Codigo is "Nec_Err_Parametros" or "Nec_Err_Tipo" ? StatusCodes.Status400BadRequest : StatusCodes.Status503ServiceUnavailable,
        };
        return StatusCode(codigo, new { mensaje = r.Codigo, codigoMensaje = r.Codigo, salida = r.Salida });
    }

    // ------------------------------------------------------------------ Ayudas

    private static FormatoMemorias LeerFormato(string? formato)
    {
        return (formato ?? "auto").ToLowerInvariant() switch
        {
            "chirp" => FormatoMemorias.Chirp,
            "propio" => FormatoMemorias.Propio,
            _ => FormatoMemorias.Auto,
        };
    }

    private static object Proyectar(RespuestaCalculo r)
    {
        return new
        {
            tipo = r.Tipo,
            valido = r.Resultado.Valido,
            valores = r.Resultado.Valores,
            formulas = r.Resultado.Formulas,
            hipotesis = r.Resultado.Hipotesis,
            avisos = r.Resultado.Avisos,
            esEstimacion = r.Resultado.EsEstimacion,
            elementos = r.Elementos,
            puntos = r.Puntos,
            lineasRechazadas = r.LineasRechazadas,
        };
    }

    private static object ASesion(SesionRecepcion s)
    {
        return new
        {
            s.Id,
            estado = s.Estado.ToString(),
            resultado = s.ResultadoProceso?.ToString(),
            satelite = s.Plan.Satelite,
            perfil = s.Plan.PerfilId,
            frecuenciaHz = s.Plan.FrecuenciaHz,
            duracionSegundos = s.Plan.DuracionSegundos,
            s.Salida,
            imagenes = s.Imagenes,
            s.Inicio,
            s.Fin,
        };
    }

    private static MemoriaDto ADto(MemoriaRadio m)
    {
        return new MemoriaDto(m.Id, m.Grupo, m.Nombre, m.FrecuenciaHz, m.Duplex.ToString(), m.SeparacionHz, m.Modo, m.TipoTono.ToString(), m.TonoRxHz10, m.TonoTxHz10,
            m.CodigoDtcs, m.PotenciaVatios, m.Orden, m.Notas, m.FechaCreacion, !ClasificadorBandasAficion.EsRadioaficion(m.FrecuenciaHz));
    }

    private static MemoriaRadio DeDto(MemoriaDto dto, out string? error, out string? campo)
    {
        error = null;
        campo = null;
        MemoriaRadio m = new()
        {
            Grupo = dto.Grupo ?? string.Empty,
            Nombre = dto.Nombre ?? string.Empty,
            FrecuenciaHz = dto.FrecuenciaHz,
            SeparacionHz = dto.SeparacionHz,
            Modo = dto.Modo ?? string.Empty,
            TonoRxHz10 = dto.TonoRxHz10,
            TonoTxHz10 = dto.TonoTxHz10,
            CodigoDtcs = dto.CodigoDtcs,
            PotenciaVatios = dto.PotenciaVatios,
            Notas = dto.Notas,
        };
        if (!string.IsNullOrWhiteSpace(dto.Duplex))
        {
            if (!Enum.TryParse(dto.Duplex, true, out ModoDuplex d) || !Enum.IsDefined(d))
            {
                error = "Mem_Err_Duplex";
                campo = "duplex";
                return m;
            }

            m.Duplex = d;
        }

        if (!string.IsNullOrWhiteSpace(dto.TipoTono))
        {
            if (!Enum.TryParse(dto.TipoTono, true, out TipoTono t) || !Enum.IsDefined(t))
            {
                error = "Mem_Err_TipoTono";
                campo = "tipoTono";
                return m;
            }

            m.TipoTono = t;
        }

        return m;
    }
}
