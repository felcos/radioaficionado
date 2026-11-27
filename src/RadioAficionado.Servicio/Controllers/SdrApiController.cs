using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Servicio.Sdr;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo de la frecuencia central o de la ganancia.</summary>
/// <param name="Valor">Valor en Hz o dB.</param>
public sealed record ValorSdrDto(double Valor);

/// <summary>Cuerpo de la correccion de frecuencia.</summary>
/// <param name="Ppm">Desvio en ppm.</param>
/// <param name="ConversorHz">Oscilador local del conversor.</param>
public sealed record CorreccionSdrDto(double Ppm, double ConversorHz);

/// <summary>Cuerpo para iniciar la grabacion.</summary>
/// <param name="Formato">SigMf o Wav.</param>
/// <param name="Descripcion">Descripcion opcional.</param>
public sealed record GrabarSdrDto(FormatoArchivoIq Formato = FormatoArchivoIq.SigMf, string? Descripcion = null);

/// <summary>Cuerpo del historial circular.</summary>
/// <param name="Segundos">Segundos a conservar o a guardar.</param>
/// <param name="Motivo">Motivo (opcional).</param>
public sealed record CircularSdrDto(double Segundos, string? Motivo = null);

/// <summary>Cuerpo del control de reproduccion.</summary>
/// <param name="Accion">pausa, reanudar o saltar.</param>
/// <param name="PosicionS">Posicion para saltar.</param>
public sealed record ReproduccionControlSdrDto(string Accion, double PosicionS = 0);

/// <summary>Cuerpo de la exploracion.</summary>
/// <param name="CanalId">Receptor que explora.</param>
/// <param name="DesdeHz">Inicio.</param>
/// <param name="HastaHz">Fin.</param>
/// <param name="PasoHz">Paso.</param>
/// <param name="UmbralDbfs">Umbral de senal.</param>
public sealed record ExplorarSdrDto(int CanalId, double DesdeHz, double HastaHz, double PasoHz, double UmbralDbfs = -60);

/// <summary>Cuerpo de crear una invitacion.</summary>
/// <param name="Etiqueta">Nombre del invitado.</param>
/// <param name="Minutos">Validez en minutos.</param>
/// <param name="MaximoOyentes">Oyentes simultaneos (opcional).</param>
/// <param name="Bandas">Rangos permitidos (opcional; por defecto las de aficionado de la region).</param>
/// <param name="AmpliacionConfirmada">True si confirma el aviso legal de ampliar mas alla de las bandas de aficionado.</param>
public sealed record InvitacionSdrDto(string? Etiqueta, int Minutos, int? MaximoOyentes, IReadOnlyList<RangoFrecuenciaHz>? Bandas, bool AmpliacionConfirmada = false);

/// <summary>Cuerpo de importar memorias.</summary>
/// <param name="Texto">JSON o CSV.</param>
/// <param name="Reemplazar">True para sustituir las existentes.</param>
public sealed record ImportarMemoriasSdrDto(string? Texto, bool Reemplazar = false);

/// <summary>
/// API local del SDR: fuente de senal, receptores virtuales, grabacion y reproduccion, historial circular, exploracion, memorias, perfiles
/// e invitados. Solo recepcion. Se llama desde la propia maquina con la cabecera del panel.
/// </summary>
/// <remarks>
/// Contrato de errores: 400 parametros invalidos (campo y motivo), 404 no encontrado, 409 dispositivo ocupado o limite alcanzado,
/// 503 fuente no disponible (causa y accion recomendada), 403 no autorizado, 500 error interno generico.
/// </remarks>
[Route("api/sdr")]
[ApiController]
[RequierePanelRig]
public sealed class SdrApiController(ServicioSdr servicio) : ControllerBase
{
    /// <summary>Estado actual del SDR.</summary>
    /// <returns>Estado.</returns>
    [HttpGet("estado")]
    public IActionResult Estado() => Ok(servicio.Estado());

    /// <summary>Elige y arranca la fuente de senal.</summary>
    /// <param name="solicitud">Fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpPost("fuente")]
    public Task<IActionResult> Conectar([FromBody] SolicitudFuenteSdr solicitud, CancellationToken ct)
        => Ejecutar(async () => Ok(await servicio.ConectarAsync(solicitud, ct)));

    /// <summary>Desconecta la fuente.</summary>
    /// <returns>Estado.</returns>
    [HttpDelete("fuente")]
    public Task<IActionResult> Desconectar()
        => Ejecutar(async () =>
        {
            await servicio.DesconectarAsync();
            return Ok(servicio.Estado());
        });

    /// <summary>Cambia la frecuencia central.</summary>
    /// <param name="cuerpo">Frecuencia en Hz.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpPut("frecuencia-central")]
    public Task<IActionResult> FrecuenciaCentral([FromBody] ValorSdrDto cuerpo, CancellationToken ct)
        => Ejecutar(async () =>
        {
            await servicio.CambiarFrecuenciaCentralAsync(cuerpo.Valor, ct);
            return Ok(servicio.Estado());
        });

    /// <summary>Cambia la ganancia.</summary>
    /// <param name="cuerpo">Ganancia en dB.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpPut("ganancia")]
    public Task<IActionResult> Ganancia([FromBody] ValorSdrDto cuerpo, CancellationToken ct)
        => Ejecutar(async () =>
        {
            await servicio.CambiarGananciaAsync(cuerpo.Valor, ct);
            return Ok(servicio.Estado());
        });

    /// <summary>Cambia la correccion de desvio y de conversor.</summary>
    /// <param name="cuerpo">Correccion.</param>
    /// <returns>Estado.</returns>
    [HttpPut("correccion")]
    public Task<IActionResult> Correccion([FromBody] CorreccionSdrDto cuerpo)
        => Ejecutar(() =>
        {
            servicio.CambiarCorreccion(new CorreccionFrecuenciaSdr(cuerpo.Ppm, cuerpo.ConversorHz));
            return Task.FromResult<IActionResult>(Ok(servicio.Estado()));
        });

    /// <summary>Crea un receptor virtual.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>Canal creado.</returns>
    [HttpPost("canales")]
    public Task<IActionResult> CrearCanal([FromBody] ConfiguracionCanalReceptor configuracion)
        => Ejecutar(async () => Ok(await servicio.CrearCanalAsync(configuracion)));

    /// <summary>Cambia un receptor virtual.</summary>
    /// <param name="id">Canal.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>Estado.</returns>
    [HttpPut("canales/{id:int}")]
    public Task<IActionResult> ActualizarCanal(int id, [FromBody] ConfiguracionCanalReceptor configuracion)
        => Ejecutar(() =>
        {
            servicio.ActualizarCanal(id, configuracion);
            return Task.FromResult<IActionResult>(Ok(servicio.Estado()));
        });

    /// <summary>Elimina un receptor virtual.</summary>
    /// <param name="id">Canal.</param>
    /// <returns>Estado.</returns>
    [HttpDelete("canales/{id:int}")]
    public Task<IActionResult> EliminarCanal(int id)
        => Ejecutar(async () => await servicio.EliminarCanalAsync(id) ? Ok(servicio.Estado()) : NotFound(new { mensaje = "No encontrado.", codigoMensaje = "sdr_no_encontrado" }));

    /// <summary>Estimacion de espacio de la grabacion.</summary>
    /// <param name="formato">Formato.</param>
    /// <returns>Estimacion.</returns>
    [HttpGet("grabacion/estimacion")]
    public Task<IActionResult> Estimacion([FromQuery] FormatoArchivoIq formato = FormatoArchivoIq.SigMf)
        => Ejecutar(() => Task.FromResult<IActionResult>(Ok(servicio.EstimarGrabacion(formato))));

    /// <summary>Empieza a grabar la senal.</summary>
    /// <param name="cuerpo">Formato y descripcion.</param>
    /// <returns>Ruta del archivo.</returns>
    [HttpPost("grabacion")]
    public Task<IActionResult> Grabar([FromBody] GrabarSdrDto cuerpo)
        => Ejecutar(() => Task.FromResult<IActionResult>(Ok(new { ruta = servicio.IniciarGrabacion(cuerpo.Formato, cuerpo.Descripcion) })));

    /// <summary>Detiene la grabacion.</summary>
    /// <returns>Resultado.</returns>
    [HttpDelete("grabacion")]
    public IActionResult DetenerGrabacion() => Ok(servicio.DetenerGrabacion());

    /// <summary>Empieza a grabar el audio de un receptor.</summary>
    /// <param name="id">Canal.</param>
    /// <returns>Ruta del WAV.</returns>
    [HttpPost("canales/{id:int}/grabacion-audio")]
    public Task<IActionResult> GrabarAudio(int id)
        => Ejecutar(() => Task.FromResult<IActionResult>(Ok(new { ruta = servicio.IniciarGrabacionAudio(id) })));

    /// <summary>Detiene la grabacion de audio de un receptor.</summary>
    /// <param name="id">Canal.</param>
    /// <returns>Estado.</returns>
    [HttpDelete("canales/{id:int}/grabacion-audio")]
    public IActionResult DetenerGrabacionAudio(int id) => servicio.DetenerGrabacionAudio(id) ? Ok(servicio.Estado()) : NotFound(new { mensaje = "No encontrado.", codigoMensaje = "sdr_no_encontrado" });

    /// <summary>Activa o apaga el historial circular.</summary>
    /// <param name="cuerpo">Segundos (0 lo apaga).</param>
    /// <returns>Estado y si se recorto por memoria.</returns>
    [HttpPut("circular")]
    public Task<IActionResult> Circular([FromBody] CircularSdrDto cuerpo)
        => Ejecutar(() => Task.FromResult<IActionResult>(Ok(new { limitadoPorMemoria = servicio.ConfigurarCircular(cuerpo.Segundos) })));

    /// <summary>Guarda lo ultimo del historial circular.</summary>
    /// <param name="cuerpo">Segundos y motivo.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("circular/guardar")]
    public Task<IActionResult> GuardarUltimos([FromBody] CircularSdrDto cuerpo)
        => Ejecutar(async () => Ok(await servicio.GuardarUltimosAsync(cuerpo.Segundos, cuerpo.Motivo)));

    /// <summary>Controla la reproduccion de un archivo.</summary>
    /// <param name="cuerpo">Accion.</param>
    /// <returns>Estado.</returns>
    [HttpPost("reproduccion")]
    public Task<IActionResult> Reproduccion([FromBody] ReproduccionControlSdrDto cuerpo)
        => Ejecutar(() =>
        {
            servicio.ControlarReproduccion(cuerpo.Accion, cuerpo.PosicionS);
            return Task.FromResult<IActionResult>(Ok(servicio.Estado()));
        });

    /// <summary>Lanza una exploracion de rango.</summary>
    /// <param name="cuerpo">Rango y umbral.</param>
    /// <returns>Estado.</returns>
    [HttpPost("exploracion")]
    public Task<IActionResult> Explorar([FromBody] ExplorarSdrDto cuerpo)
        => Ejecutar(() =>
        {
            if (cuerpo.PasoHz <= 0 || cuerpo.HastaHz <= cuerpo.DesdeHz)
            {
                throw new SdrException(400, "Rango o paso no validos.");
            }

            servicio.IniciarExploracion(new ConfiguracionExploracionSdr(cuerpo.CanalId, cuerpo.DesdeHz, cuerpo.HastaHz, cuerpo.PasoHz, cuerpo.UmbralDbfs, TimeSpan.FromMilliseconds(150), TimeSpan.FromSeconds(2)));
            return Task.FromResult<IActionResult>(Ok(servicio.Estado()));
        });

    /// <summary>Detiene la exploracion.</summary>
    /// <returns>Estado.</returns>
    [HttpDelete("exploracion")]
    public IActionResult DetenerExploracion()
    {
        servicio.DetenerExploracion();
        return Ok(servicio.Estado());
    }

    /// <summary>Lista las memorias.</summary>
    /// <returns>Memorias.</returns>
    [HttpGet("memorias")]
    public IActionResult Memorias() => Ok(servicio.Memorias.Listar());

    /// <summary>Guarda una memoria.</summary>
    /// <param name="memoria">Memoria.</param>
    /// <returns>Memorias.</returns>
    [HttpPost("memorias")]
    public Task<IActionResult> GuardarMemoria([FromBody] MemoriaSdr memoria)
        => Ejecutar(() =>
        {
            try
            {
                servicio.Memorias.Guardar(memoria);
            }
            catch (ArgumentException ex)
            {
                throw new SdrException(400, ex.Message, "sdr_memoria_invalida");
            }

            return Task.FromResult<IActionResult>(Ok(servicio.Memorias.Listar()));
        });

    /// <summary>Elimina una memoria.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Memorias.</returns>
    [HttpDelete("memorias/{nombre}")]
    public IActionResult EliminarMemoria(string nombre) => servicio.Memorias.Eliminar(nombre) ? Ok(servicio.Memorias.Listar()) : NotFound(new { mensaje = "No encontrado.", codigoMensaje = "sdr_no_encontrado" });

    /// <summary>Exporta las memorias en JSON o CSV.</summary>
    /// <param name="formato">json o csv.</param>
    /// <returns>Texto.</returns>
    [HttpGet("memorias/exportar")]
    public IActionResult ExportarMemorias([FromQuery] string formato = "json")
        => string.Equals(formato, "csv", StringComparison.OrdinalIgnoreCase)
            ? Content(servicio.Memorias.ExportarCsv(), "text/csv; charset=utf-8")
            : Content(servicio.Memorias.ExportarJson(), "application/json; charset=utf-8");

    /// <summary>Importa memorias desde JSON o CSV.</summary>
    /// <param name="cuerpo">Contenido.</param>
    /// <returns>Cuantas se importaron y cuantas lineas se rechazaron.</returns>
    [HttpPost("memorias/importar")]
    public IActionResult ImportarMemorias([FromBody] ImportarMemoriasSdrDto cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo.Texto) || cuerpo.Texto.Length > 1_048_576)
        {
            return BadRequest(new { mensaje = "Texto: vacio o demasiado grande (maximo 1 MB).", codigoMensaje = "sdr_texto_invalido" });
        }

        (int importadas, int rechazadas) = servicio.Memorias.Importar(cuerpo.Texto, cuerpo.Reemplazar);
        return Ok(new { importadas, rechazadas });
    }

    /// <summary>Lista los perfiles.</summary>
    /// <returns>Perfiles.</returns>
    [HttpGet("perfiles")]
    public IActionResult Perfiles() => Ok(servicio.Perfiles.Listar());

    /// <summary>Guarda un perfil.</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>Perfiles.</returns>
    [HttpPost("perfiles")]
    public Task<IActionResult> GuardarPerfil([FromBody] PerfilSdr perfil)
        => Ejecutar(() =>
        {
            try
            {
                servicio.Perfiles.Guardar(perfil);
            }
            catch (ArgumentException ex)
            {
                throw new SdrException(400, ex.Message, "sdr_perfil_invalido");
            }

            return Task.FromResult<IActionResult>(Ok(servicio.Perfiles.Listar()));
        });

    /// <summary>Elimina un perfil.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Perfiles.</returns>
    [HttpDelete("perfiles/{nombre}")]
    public IActionResult EliminarPerfil(string nombre) => servicio.Perfiles.Eliminar(nombre) ? Ok(servicio.Perfiles.Listar()) : NotFound(new { mensaje = "No encontrado.", codigoMensaje = "sdr_no_encontrado" });

    /// <summary>Aplica un perfil: conecta su fuente y recrea sus receptores virtuales.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpPost("perfiles/{nombre}/aplicar")]
    public Task<IActionResult> AplicarPerfil(string nombre, CancellationToken ct)
        => Ejecutar(async () =>
        {
            PerfilSdr perfil = servicio.Perfiles.Obtener(nombre) ?? throw new SdrException(404, "No encontrado.");
            SolicitudFuenteSdr fuente = new(
                perfil.Fuente,
                perfil.Parametros.GetValueOrDefault("host"),
                int.TryParse(perfil.Parametros.GetValueOrDefault("puerto"), out int p) ? p : null,
                perfil.Parametros.GetValueOrDefault("dispositivo"),
                perfil.Parametros.GetValueOrDefault("ruta"),
                perfil.Parametros.GetValueOrDefault("ejecutable"),
                perfil.Parametros.GetValueOrDefault("argumentos"),
                perfil.TasaHz,
                perfil.FrecuenciaCentralHz,
                perfil.GananciaDb,
                perfil.Correccion.Ppm,
                perfil.Correccion.DesplazamientoConversorHz);
            await servicio.ConectarAsync(fuente, ct);
            foreach (ConfiguracionCanalReceptor canal in perfil.Canales)
            {
                await servicio.CrearCanalAsync(canal with { Id = 0 });
            }

            return Ok(servicio.Estado());
        });

    /// <summary>Lista las invitaciones vigentes (sin tokens) y los invitados conectados.</summary>
    /// <returns>Invitaciones y sesiones.</returns>
    [HttpGet("compartir")]
    public IActionResult Compartir() => Ok(new
    {
        invitaciones = servicio.Invitaciones.Listar().Select(i => new { i.Id, i.Etiqueta, i.Creada, i.Caduca }),
        sesiones = servicio.Comparticion.Sesiones.Select(s => new { s.Id, s.IdInvitacion, s.Inicio, s.BajaTasaDatos, s.CanalId }),
        bandasPorDefecto = servicio.Politica.LimitesPorDefecto().BandasPermitidas,
        avisoLegal = servicio.Politica.AvisoLegal(),
        disponible = servicio.Comparticion.EstacionDisponible
    });

    /// <summary>Crea una invitacion. El token se devuelve una sola vez y no se guarda.</summary>
    /// <param name="cuerpo">Datos de la invitacion.</param>
    /// <returns>Identificador y token.</returns>
    [HttpPost("compartir/invitaciones")]
    public Task<IActionResult> CrearInvitacion([FromBody] InvitacionSdrDto cuerpo)
        => Ejecutar(() =>
        {
            LimitesComparticionSdr defecto = servicio.Politica.LimitesPorDefecto();
            LimitesComparticionSdr limites = defecto with
            {
                MaximoOyentes = cuerpo.MaximoOyentes is > 0 and <= 10 ? cuerpo.MaximoOyentes.Value : defecto.MaximoOyentes,
                BandasPermitidas = cuerpo.Bandas is { Count: > 0 } ? cuerpo.Bandas : defecto.BandasPermitidas
            };
            InvitacionCreadaSdr creada = servicio.CrearInvitacion(cuerpo.Etiqueta ?? "Invitado", cuerpo.Minutos, limites, cuerpo.AmpliacionConfirmada);
            return Task.FromResult<IActionResult>(Ok(new { id = creada.Invitacion.Id, token = creada.Token, caduca = creada.Invitacion.Caduca }));
        });

    /// <summary>Revoca una invitacion y corta a quien la use.</summary>
    /// <param name="id">Invitacion.</param>
    /// <returns>Sesiones cerradas.</returns>
    [HttpDelete("compartir/invitaciones/{id}")]
    public IActionResult Revocar(string id) => Ok(new { cerradas = servicio.Comparticion.Revocar(id) });

    /// <summary>Expulsa a un invitado conectado.</summary>
    /// <param name="id">Sesion.</param>
    /// <returns>Resultado.</returns>
    [HttpDelete("compartir/sesiones/{id}")]
    public IActionResult Expulsar(string id) => servicio.Comparticion.Expulsar(id) ? Ok(new { expulsado = true }) : NotFound(new { mensaje = "No encontrado.", codigoMensaje = "sdr_no_encontrado" });

    /// <summary>Auditoria de la comparticion (sin tokens ni direcciones de red).</summary>
    /// <returns>Entradas recientes.</returns>
    [HttpGet("compartir/auditoria")]
    public IActionResult Auditoria() => Ok(servicio.Comparticion.Auditoria());

    private async Task<IActionResult> Ejecutar(Func<Task<IActionResult>> accion)
    {
        try
        {
            return await accion();
        }
        catch (SdrException ex)
        {
            return StatusCode(ex.Codigo, new { mensaje = ex.Message, codigoMensaje = ex.CodigoMensaje });
        }
    }
}
