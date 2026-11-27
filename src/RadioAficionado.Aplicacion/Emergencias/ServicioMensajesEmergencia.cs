using System.Globalization;
using System.Text.Json;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>
/// Mensajes de emergencia: borradores con numero desde el primer guardado, paso a "listo" con comprobacion de campos obligatorios, cancelacion y
/// recepcion sin duplicados (un mensaje con un identificador ya guardado no se guarda dos veces).
/// </summary>
public sealed class ServicioMensajesEmergencia
{
    private readonly IRepositorioEmergencias _repositorio;
    private readonly ServicioFormularios _formularios;
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="formularios">Servicio de formularios.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioMensajesEmergencia(IRepositorioEmergencias repositorio, ServicioFormularios formularios, IConfiguracionEmergencias configuracion, TimeProvider? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _formularios = formularios ?? throw new ArgumentNullException(nameof(formularios));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Crea o actualiza un borrador. Al crearlo recibe su numero y la marca de ejercicio del modo activo.</summary>
    /// <param name="id">Identificador del borrador existente, o nulo para crear uno.</param>
    /// <param name="formularioCodigo">Codigo del formulario (solo al crear).</param>
    /// <param name="campos">Valores por campo.</param>
    /// <param name="sesionId">Sesion de red (nula: la sesion abierta, si la hay).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El mensaje guardado.</returns>
    public async Task<MensajeEmergencia> GuardarBorradorAsync(Guid? id, string formularioCodigo, IReadOnlyDictionary<string, string> campos, Guid? sesionId = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(campos);
        ConfiguracionEmergencias config = _configuracion.Actual;
        MensajeEmergencia? existente = id is Guid g ? await _repositorio.ObtenerMensajeAsync(g, ct).ConfigureAwait(false) : null;
        if (id is not null && existente is null)
        {
            throw new ErrorEmergenciasException("no_encontrado", "Mensaje no encontrado.");
        }

        string codigo = existente?.FormularioCodigo ?? formularioCodigo;
        FormularioGuardado formulario = await _formularios.ObtenerAsync(codigo, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("formulario_no_encontrado", "Formulario no encontrado.", codigo);
        IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(formulario.Definicion, campos, completo: false);
        if (errores.Count > 0)
        {
            throw new ErrorEmergenciasException("campos_invalidos", "Hay campos invalidos.", string.Join(',', errores.Select(e => e.CampoId + ":" + e.Codigo)));
        }

        Dictionary<string, string> limpios = campos
            .Where(p => !string.IsNullOrWhiteSpace(p.Value))
            .ToDictionary(p => p.Key, p => p.Value.Trim(), StringComparer.Ordinal);
        if (existente is not null)
        {
            if (existente.Estado != EstadoMensajeEmergencia.Borrador || existente.Direccion != DireccionMensaje.Saliente)
            {
                throw new ErrorEmergenciasException("estado_invalido", "Solo se puede editar un borrador saliente.", existente.Estado.ToString());
            }

            existente.Campos = limpios;
            existente.Actualizado = _reloj.GetUtcNow();
            await _repositorio.ActualizarMensajeAsync(existente, config.CifrarContenido, ct).ConfigureAwait(false);
            return existente;
        }

        Guid? sesion = sesionId;
        SesionRed? abierta = null;
        if (sesion is Guid pedida)
        {
            abierta = await _repositorio.ObtenerSesionAsync(pedida, ct).ConfigureAwait(false)
                ?? throw new ErrorEmergenciasException("sesion_no_encontrada", "Sesion no encontrada.");
        }
        else
        {
            abierta = (await _repositorio.ListarSesionesAsync(config.ModoEjercicioActivo, ct).ConfigureAwait(false)).FirstOrDefault(s => s.Fin is null);
        }

        MensajeEmergencia nuevo = new()
        {
            FormularioCodigo = codigo,
            Campos = limpios,
            SesionId = abierta?.Id,
            Incidente = abierta is not null && !string.IsNullOrWhiteSpace(abierta.Incidente) ? abierta.Incidente : config.IncidentePredeterminado,
            Ejercicio = abierta?.Ejercicio ?? config.ModoEjercicioActivo,
            Estado = EstadoMensajeEmergencia.Borrador,
            Direccion = DireccionMensaje.Saliente,
            Creado = _reloj.GetUtcNow(),
            Actualizado = _reloj.GetUtcNow()
        };
        await _repositorio.GuardarMensajeAsync(nuevo, config.CifrarContenido, ct).ConfigureAwait(false);
        return nuevo;
    }

    /// <summary>Pasa un borrador a "pendiente" (en la cola) si todos los campos obligatorios y los formatos son correctos.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El mensaje pendiente.</returns>
    public async Task<MensajeEmergencia> PonerListoAsync(Guid id, CancellationToken ct = default)
    {
        MensajeEmergencia mensaje = await ObtenerOFalloAsync(id, ct).ConfigureAwait(false);
        if (mensaje.Direccion != DireccionMensaje.Saliente || mensaje.Estado != EstadoMensajeEmergencia.Borrador)
        {
            throw new ErrorEmergenciasException("estado_invalido", "Solo un borrador saliente puede ponerse en la cola.", mensaje.Estado.ToString());
        }

        if (mensaje.ContenidoIlegible)
        {
            throw new ErrorEmergenciasException("contenido_ilegible", "El contenido no se puede leer (clave de cifrado ausente).");
        }

        FormularioGuardado formulario = await _formularios.ObtenerAsync(mensaje.FormularioCodigo, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("formulario_no_encontrado", "Formulario no encontrado.", mensaje.FormularioCodigo);
        IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(formulario.Definicion, mensaje.Campos, completo: true);
        if (errores.Count > 0)
        {
            bool soloFaltan = errores.All(e => e.Codigo == "obligatorio");
            throw new ErrorEmergenciasException(
                soloFaltan ? "campos_obligatorios" : "campos_invalidos",
                "El mensaje no esta completo.",
                string.Join(',', errores.Select(e => e.CampoId + ":" + e.Codigo)));
        }

        mensaje.Estado = EstadoMensajeEmergencia.Pendiente;
        mensaje.Actualizado = _reloj.GetUtcNow();
        await _repositorio.ActualizarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        return mensaje;
    }

    /// <summary>Devuelve a borrador un mensaje pendiente o fallido para poder editarlo.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje.</returns>
    public async Task<MensajeEmergencia> ReabrirAsync(Guid id, CancellationToken ct = default)
    {
        MensajeEmergencia mensaje = await ObtenerOFalloAsync(id, ct).ConfigureAwait(false);
        if (mensaje.Direccion != DireccionMensaje.Saliente || mensaje.Estado is not (EstadoMensajeEmergencia.Pendiente or EstadoMensajeEmergencia.Fallido or EstadoMensajeEmergencia.Cancelado))
        {
            throw new ErrorEmergenciasException("estado_invalido", "Este mensaje no se puede reabrir.", mensaje.Estado.ToString());
        }

        mensaje.Estado = EstadoMensajeEmergencia.Borrador;
        mensaje.Actualizado = _reloj.GetUtcNow();
        await _repositorio.ActualizarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        return mensaje;
    }

    /// <summary>Cancela un mensaje que no se ha enviado: queda "cancelado" y la cola no lo envia.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje.</returns>
    public async Task<MensajeEmergencia> CancelarAsync(Guid id, CancellationToken ct = default)
    {
        MensajeEmergencia mensaje = await ObtenerOFalloAsync(id, ct).ConfigureAwait(false);
        if (mensaje.Direccion != DireccionMensaje.Saliente || mensaje.Estado is not (EstadoMensajeEmergencia.Borrador or EstadoMensajeEmergencia.Pendiente or EstadoMensajeEmergencia.Fallido))
        {
            throw new ErrorEmergenciasException("estado_invalido", "Este mensaje ya no se puede cancelar.", mensaje.Estado.ToString());
        }

        mensaje.Estado = EstadoMensajeEmergencia.Cancelado;
        mensaje.Actualizado = _reloj.GetUtcNow();
        await _repositorio.ActualizarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        return mensaje;
    }

    /// <summary>Guarda un mensaje recibido (por un canal o por un paquete). Si ya existe uno con ese identificador, no lo duplica.</summary>
    /// <param name="mensaje">Mensaje entrante (con su identificador de origen).</param>
    /// <param name="canal">Canal por el que llego.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si es nuevo; false si ya estaba guardado.</returns>
    public async Task<bool> RecibirAsync(MensajeEmergencia mensaje, string canal, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        if (mensaje.Id == Guid.Empty)
        {
            throw new ErrorEmergenciasException("identificador_invalido", "El mensaje no trae identificador.");
        }

        if (await _repositorio.ExisteMensajeAsync(mensaje.Id, ct).ConfigureAwait(false))
        {
            return false;
        }

        FormularioGuardado? formulario = await _formularios.ObtenerAsync(mensaje.FormularioCodigo, ct).ConfigureAwait(false);
        if (formulario is not null)
        {
            IReadOnlyList<ErrorCampoMensaje> errores = ValidadorMensajeEmergencia.Validar(formulario.Definicion, mensaje.Campos, completo: false);
            if (errores.Count > 0)
            {
                throw new ErrorEmergenciasException("campos_invalidos", "El mensaje recibido tiene campos invalidos.", string.Join(',', errores.Select(e => e.CampoId + ":" + e.Codigo)));
            }
        }

        mensaje.Direccion = DireccionMensaje.Entrante;
        mensaje.Estado = EstadoMensajeEmergencia.Recibido;
        mensaje.Canal = canal;
        mensaje.Leido = false;
        mensaje.ConfirmadoPorOperador = false;
        if (string.IsNullOrWhiteSpace(mensaje.Incidente))
        {
            mensaje.Incidente = _configuracion.Actual.IncidentePredeterminado;
        }

        mensaje.Actualizado = _reloj.GetUtcNow();
        return await _repositorio.GuardarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
    }

    /// <summary>Marca un mensaje entrante como leido o no leido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="leido">Valor.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task MarcarLeidoAsync(Guid id, bool leido, CancellationToken ct = default)
    {
        MensajeEmergencia mensaje = await ObtenerOFalloAsync(id, ct).ConfigureAwait(false);
        mensaje.Leido = leido;
        await _repositorio.ActualizarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
    }

    /// <summary>Obtiene un mensaje.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje o nulo.</returns>
    public Task<MensajeEmergencia?> ObtenerAsync(Guid id, CancellationToken ct = default) => _repositorio.ObtenerMensajeAsync(id, ct);

    /// <summary>Lista mensajes.</summary>
    /// <param name="filtro">Filtro.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes.</returns>
    public Task<IReadOnlyList<ResumenMensajeEmergencia>> ListarAsync(FiltroMensajesEmergencia filtro, CancellationToken ct = default) => _repositorio.ListarMensajesAsync(filtro, ct);

    private async Task<MensajeEmergencia> ObtenerOFalloAsync(Guid id, CancellationToken ct)
    {
        return await _repositorio.ObtenerMensajeAsync(id, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Mensaje no encontrado.");
    }
}

/// <summary>
/// Sobre de intercambio de un mensaje: el texto legible y, tras una marca, un bloque JSON compacto con el identificador unico, el incidente, el numero, el
/// formulario y los campos. Lo usan los canales (Winlink) para que el receptor reconstruya el mensaje y no lo duplique. No se cifra: va por radio o por correo.
/// </summary>
public static class SobreIntercambioEmergencias
{
    /// <summary>Marca que separa el texto legible del bloque de datos.</summary>
    public const string Marca = "---RA-EMG-1---";

    /// <summary>Compone el cuerpo (texto legible mas bloque de datos).</summary>
    /// <param name="mensaje">Mensaje con contenido en claro.</param>
    /// <param name="textoLegible">Texto formateado.</param>
    /// <returns>Cuerpo.</returns>
    public static string Componer(MensajeEmergencia mensaje, string textoLegible)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        SobreDatos datos = new()
        {
            V = 1,
            Id = mensaje.Id.ToString("N", CultureInfo.InvariantCulture),
            Incidente = mensaje.Incidente,
            Numero = mensaje.Numero,
            Formulario = mensaje.FormularioCodigo,
            Ejercicio = mensaje.Ejercicio,
            Campos = mensaje.Campos
        };
        return (textoLegible ?? string.Empty).TrimEnd() + "\n\n" + Marca + "\n" + JsonSerializer.Serialize(datos);
    }

    /// <summary>Intenta reconstruir un mensaje entrante del cuerpo de un correo.</summary>
    /// <param name="cuerpo">Cuerpo.</param>
    /// <param name="mensaje">Mensaje reconstruido (si se pudo).</param>
    /// <returns>True si el cuerpo trae un bloque valido.</returns>
    public static bool TryLeer(string? cuerpo, out MensajeEmergencia? mensaje)
    {
        mensaje = null;
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return false;
        }

        int indice = cuerpo.IndexOf(Marca, StringComparison.Ordinal);
        if (indice < 0)
        {
            return false;
        }

        string json = cuerpo[(indice + Marca.Length)..].Trim();
        if (json.Length > 300_000)
        {
            return false;
        }

        try
        {
            SobreDatos? datos = JsonSerializer.Deserialize<SobreDatos>(json);
            if (datos is null || datos.V != 1 || !Guid.TryParseExact(datos.Id, "N", out Guid id) || string.IsNullOrWhiteSpace(datos.Formulario))
            {
                return false;
            }

            mensaje = new MensajeEmergencia
            {
                Id = id,
                Incidente = string.IsNullOrWhiteSpace(datos.Incidente) ? "General" : datos.Incidente,
                Numero = datos.Numero ?? string.Empty,
                FormularioCodigo = datos.Formulario,
                Ejercicio = datos.Ejercicio,
                Campos = datos.Campos ?? new Dictionary<string, string>()
            };
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private sealed class SobreDatos
    {
        /// <summary>Version del formato del paquete.</summary>
        public int V { get; set; }

        /// <summary>Identificador del mensaje.</summary>
        public string? Id { get; set; }

        /// <summary>Identificador del incidente.</summary>
        public string? Incidente { get; set; }

        /// <summary>Numero de mensaje.</summary>
        public string? Numero { get; set; }

        /// <summary>Identificador del formulario usado.</summary>
        public string? Formulario { get; set; }

        /// <summary>Indica si el mensaje es de ejercicio y no una emergencia real.</summary>
        public bool Ejercicio { get; set; }

        /// <summary>Valores de los campos del formulario por identificador.</summary>
        public Dictionary<string, string>? Campos { get; set; }
    }
}
