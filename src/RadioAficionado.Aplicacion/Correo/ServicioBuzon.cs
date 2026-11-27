using System.Text;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Aplicacion.Correo;

/// <summary>Error de negocio del correo de radio, con un codigo estable que la API traduce a HTTP y la interfaz a un texto en el idioma del usuario.</summary>
public sealed class ErrorCorreoException : Exception
{
    /// <summary>Crea el error.</summary>
    /// <param name="codigo">Codigo estable (por ejemplo <c>mensaje_demasiado_grande</c>).</param>
    /// <param name="mensaje">Texto tecnico (sin credenciales ni cuerpos).</param>
    /// <param name="detalle">Dato adicional (campo, tamano...).</param>
    public ErrorCorreoException(string codigo, string mensaje, string? detalle = null)
        : base(mensaje)
    {
        Codigo = codigo;
        Detalle = detalle;
    }

    /// <summary>Codigo estable.</summary>
    public string Codigo { get; }

    /// <summary>Dato adicional.</summary>
    public string? Detalle { get; }
}

/// <summary>Resultado de intentar poner un mensaje en la cola de salida.</summary>
/// <param name="Encolado">True si quedo en la cola.</param>
/// <param name="RequiereConfirmacion">True si supera el umbral de aviso y el usuario debe confirmar (no se encolo).</param>
/// <param name="Informe">Tamano y tiempo estimado por modo.</param>
public sealed record ResultadoEncolado(bool Encolado, bool RequiereConfirmacion, InformeEnvio Informe);

/// <summary>
/// Casos de uso del buzon: redaccion con borradores, respuesta y reenvio con cita, cola de salida, carpetas, importacion de recibidos con deduplicacion,
/// plantillas, libreta, exportacion e importacion de ficheros en el formato de Winlink.
/// </summary>
public sealed class ServicioBuzon
{
    private static readonly Regex _indicativo = new(@"^[A-Za-z0-9]{3,10}(-[0-9]{1,2})?$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex _correo = new(@"^(SMTP:)?[^@\s;]+@[^@\s;]+\.[^@\s;]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
    private static readonly Regex _campo = new(@"\{\{\s*([^{}\s][^{}]*?)\s*\}\}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private readonly IRepositorioCorreo _repositorio;
    private readonly ICodecMensajeB2f _codec;
    private readonly IEstimadorEnvio _estimador;
    private readonly Func<ConfiguracionCorreo> _configuracion;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio del buzon.</param>
    /// <param name="codec">Codec B2F.</param>
    /// <param name="estimador">Estimador de envio.</param>
    /// <param name="configuracion">Configuracion vigente.</param>
    /// <param name="reloj">Reloj (opcional).</param>
    public ServicioBuzon(
        IRepositorioCorreo repositorio,
        ICodecMensajeB2f codec,
        IEstimadorEnvio estimador,
        Func<ConfiguracionCorreo> configuracion,
        TimeProvider? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
        _estimador = estimador ?? throw new ArgumentNullException(nameof(estimador));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Guarda un borrador (autoguardado o a mano). Crea el mensaje si no existe.</summary>
    /// <param name="borrador">Borrador (el remitente se rellena con el indicativo configurado).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El borrador guardado.</returns>
    public async Task<MensajeCorreo> GuardarBorradorAsync(MensajeCorreo borrador, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(borrador);
        ConfiguracionCorreo config = _configuracion();
        borrador.Carpeta = CarpetaCorreo.Borradores;
        borrador.Estado = EstadoMensajeCorreo.Borrador;
        borrador.Leido = true;
        borrador.Mid = null;
        if (string.IsNullOrWhiteSpace(borrador.Origen))
        {
            borrador.Origen = config.Indicativo.Trim().ToUpperInvariant();
        }

        borrador.Fecha = _reloj.GetUtcNow();
        ValidarTamano(borrador, config);
        await _repositorio.GuardarAsync(borrador, config.CifrarBuzon, ct).ConfigureAwait(false);
        return borrador;
    }

    /// <summary>Comprueba un mensaje y, si es correcto, lo deja en la cola de salida con su identificador de Winlink.</summary>
    /// <param name="mensaje">Mensaje (nuevo o un borrador ya guardado).</param>
    /// <param name="confirmadoAviso">True si el usuario ya confirmo el aviso de tamano.</param>
    /// <param name="origenModulo">Modulo que encola (nulo si lo escribio el usuario).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado; si pide confirmacion no se encola.</returns>
    /// <exception cref="ErrorCorreoException">Mensaje invalido o demasiado grande.</exception>
    public async Task<ResultadoEncolado> EncolarAsync(MensajeCorreo mensaje, bool confirmadoAviso = false, string? origenModulo = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        ConfiguracionCorreo config = _configuracion();
        ValidarDestinos(mensaje);
        ValidarTamano(mensaje, config);
        InformeEnvio informe = _estimador.Estimar(mensaje.Tamano, config.UmbralAvisoBytes, config.TamanoMaximoBytes);
        if (informe.SuperaUmbralAviso && !confirmadoAviso)
        {
            return new ResultadoEncolado(false, true, informe);
        }

        if (string.IsNullOrWhiteSpace(mensaje.Origen))
        {
            mensaje.Origen = config.Indicativo.Trim().ToUpperInvariant();
        }

        mensaje.Mid = _codec.GenerarMid();
        mensaje.Carpeta = CarpetaCorreo.Salida;
        mensaje.Estado = EstadoMensajeCorreo.EnCola;
        mensaje.Leido = true;
        mensaje.Fecha = _reloj.GetUtcNow();
        mensaje.Motivo = null;
        mensaje.OrigenModulo = origenModulo;
        await _repositorio.GuardarAsync(mensaje, config.CifrarBuzon, ct).ConfigureAwait(false);
        return new ResultadoEncolado(true, false, informe);
    }

    /// <summary>Prepara un borrador de respuesta con el asunto, los destinatarios y el texto original citado.</summary>
    /// <param name="id">Mensaje original.</param>
    /// <param name="aTodos">True para responder tambien a los destinatarios en copia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Borrador guardado.</returns>
    /// <exception cref="ErrorCorreoException">Si el mensaje no existe.</exception>
    public async Task<MensajeCorreo> ResponderAsync(Guid id, bool aTodos, CancellationToken ct = default)
    {
        MensajeCorreo original = await ObtenerOError(id, ct).ConfigureAwait(false);
        string propio = _configuracion().Indicativo.Trim();
        MensajeCorreo borrador = new()
        {
            Asunto = PrefijarAsunto(original.Asunto, "Re: "),
            Cuerpo = Citar(original)
        };
        borrador.Destinos.Add(original.Origen);
        if (aTodos)
        {
            foreach (string otro in original.Destinos.Concat(original.Copia))
            {
                if (!string.Equals(otro, propio, StringComparison.OrdinalIgnoreCase)
                    && !borrador.Destinos.Contains(otro, StringComparer.OrdinalIgnoreCase))
                {
                    borrador.Destinos.Add(otro);
                }
            }
        }

        return await GuardarBorradorAsync(borrador, ct).ConfigureAwait(false);
    }

    /// <summary>Prepara un borrador de reenvio con el texto original citado y sus adjuntos.</summary>
    /// <param name="id">Mensaje original.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Borrador guardado.</returns>
    /// <exception cref="ErrorCorreoException">Si el mensaje no existe.</exception>
    public async Task<MensajeCorreo> ReenviarAsync(Guid id, CancellationToken ct = default)
    {
        MensajeCorreo original = await ObtenerOError(id, ct).ConfigureAwait(false);
        MensajeCorreo borrador = new()
        {
            Asunto = PrefijarAsunto(original.Asunto, "Fwd: "),
            Cuerpo = Citar(original)
        };
        foreach (AdjuntoCorreo adjunto in original.Adjuntos)
        {
            borrador.Adjuntos.Add(new AdjuntoCorreo { Nombre = adjunto.Nombre, Contenido = adjunto.Contenido });
        }

        return await GuardarBorradorAsync(borrador, ct).ConfigureAwait(false);
    }

    /// <summary>Obtiene un mensaje completo y, si estaba sin leer en la entrada, lo marca como leido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje o nulo.</returns>
    public async Task<MensajeCorreo?> LeerAsync(Guid id, CancellationToken ct = default)
    {
        MensajeCorreo? mensaje = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (mensaje is { Leido: false })
        {
            await _repositorio.MarcarLeidoAsync(id, true, ct).ConfigureAwait(false);
            mensaje.Leido = true;
        }

        return mensaje;
    }

    /// <summary>Archiva un mensaje (sale de la entrada y pasa a archivo).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    public Task<bool> ArchivarAsync(Guid id, CancellationToken ct = default) => _repositorio.MoverAsync(id, CarpetaCorreo.Archivo, null, null, null, ct);

    /// <summary>Manda un mensaje a la papelera (recuperable hasta vaciarla). Un mensaje en cola de salida sale de la cola.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    public async Task<bool> BorrarAsync(Guid id, CancellationToken ct = default)
    {
        MensajeCorreo? mensaje = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (mensaje is null)
        {
            return false;
        }

        if (mensaje.Estado == EstadoMensajeCorreo.Enviando)
        {
            throw new ErrorCorreoException("mensaje_enviando", "El mensaje se esta enviando ahora.");
        }

        EstadoMensajeCorreo? estado = mensaje.Estado == EstadoMensajeCorreo.EnCola ? EstadoMensajeCorreo.Borrador : null;
        return await _repositorio.MoverAsync(id, CarpetaCorreo.Papelera, estado, null, null, ct).ConfigureAwait(false);
    }

    /// <summary>Recupera un mensaje de la papelera: vuelve a su carpeta natural segun su estado.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    public async Task<bool> RecuperarAsync(Guid id, CancellationToken ct = default)
    {
        MensajeCorreo? mensaje = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (mensaje is null || mensaje.Carpeta != CarpetaCorreo.Papelera)
        {
            return false;
        }

        CarpetaCorreo destino = mensaje.Estado switch
        {
            EstadoMensajeCorreo.Recibido => CarpetaCorreo.Entrada,
            EstadoMensajeCorreo.Enviado => CarpetaCorreo.Enviados,
            _ => CarpetaCorreo.Borradores
        };
        return await _repositorio.MoverAsync(id, destino, null, null, null, ct).ConfigureAwait(false);
    }

    /// <summary>Vacia la papelera de forma definitiva.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes eliminados.</returns>
    public Task<int> VaciarPapeleraAsync(CancellationToken ct = default) => _repositorio.VaciarPapeleraAsync(ct);

    /// <summary>Importa mensajes recibidos de una sesion: los que ya existen (por identificador) se ignoran.</summary>
    /// <param name="recibidos">Mensajes recibidos de la pasarela.</param>
    /// <param name="sesionId">Sesion que los entrego.</param>
    /// <param name="carpeta">Carpeta de destino (entrada por defecto).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes nuevos guardados.</returns>
    public async Task<IReadOnlyList<MensajeCorreo>> ImportarRecibidosAsync(IEnumerable<MensajeCorreo> recibidos, Guid? sesionId, CarpetaCorreo carpeta = CarpetaCorreo.Entrada, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(recibidos);
        ConfiguracionCorreo config = _configuracion();
        List<MensajeCorreo> nuevos = [];
        foreach (MensajeCorreo mensaje in recibidos)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(mensaje.Mid))
            {
                continue;
            }

            mensaje.Id = Guid.NewGuid();
            mensaje.Carpeta = carpeta;
            mensaje.Estado = EstadoMensajeCorreo.Recibido;
            mensaje.Leido = false;
            mensaje.SesionId = sesionId;
            if (await _repositorio.GuardarAsync(mensaje, config.CifrarBuzon, ct).ConfigureAwait(false))
            {
                nuevos.Add(mensaje);
            }
        }

        return nuevos;
    }

    /// <summary>Exporta un mensaje en el formato propio de Winlink (B2F).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Nombre sugerido y contenido.</returns>
    /// <exception cref="ErrorCorreoException">Si el mensaje no existe o es ilegible.</exception>
    public async Task<(string Nombre, byte[] Contenido)> ExportarB2fAsync(Guid id, CancellationToken ct = default)
    {
        MensajeCorreo mensaje = await ObtenerOError(id, ct).ConfigureAwait(false);
        mensaje.Mid ??= _codec.GenerarMid();
        return (mensaje.Mid + ".b2f", _codec.Escribir(mensaje));
    }

    /// <summary>Exporta un mensaje como texto legible.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Nombre sugerido y contenido en UTF-8.</returns>
    /// <exception cref="ErrorCorreoException">Si el mensaje no existe o es ilegible.</exception>
    public async Task<(string Nombre, byte[] Contenido)> ExportarTextoAsync(Guid id, CancellationToken ct = default)
    {
        MensajeCorreo mensaje = await ObtenerOError(id, ct).ConfigureAwait(false);
        StringBuilder texto = new();
        texto.Append("From: ").AppendLine(mensaje.Origen);
        texto.Append("To: ").AppendLine(string.Join("; ", mensaje.Destinos));
        if (mensaje.Copia.Count > 0)
        {
            texto.Append("Cc: ").AppendLine(string.Join("; ", mensaje.Copia));
        }

        texto.Append("Date: ").AppendLine(mensaje.Fecha.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "Z");
        texto.Append("Subject: ").AppendLine(mensaje.Asunto);
        foreach (AdjuntoCorreo adjunto in mensaje.Adjuntos)
        {
            texto.Append("Attachment: ").Append(adjunto.Nombre).Append(" (").Append(adjunto.Tamano).AppendLine(" bytes)");
        }

        texto.AppendLine().Append(mensaje.Cuerpo);
        return ((mensaje.Mid ?? "mensaje") + ".txt", Encoding.UTF8.GetBytes(texto.ToString()));
    }

    /// <summary>Importa un fichero de mensaje de Winlink (B2F) a una carpeta, sin duplicar.</summary>
    /// <param name="contenido">Contenido del fichero.</param>
    /// <param name="carpeta">Carpeta de destino.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si se importo; false si ya existia (duplicado por identificador).</returns>
    /// <exception cref="ErrorCorreoException">Si el fichero no es valido (el buzon no se altera).</exception>
    public async Task<bool> ImportarB2fAsync(byte[] contenido, CarpetaCorreo carpeta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        MensajeCorreo mensaje;
        try
        {
            mensaje = _codec.Leer(contenido);
        }
        catch (FormatException ex)
        {
            throw new ErrorCorreoException("fichero_invalido", ex.Message);
        }

        ConfiguracionCorreo config = _configuracion();
        mensaje.Carpeta = carpeta;
        mensaje.Estado = carpeta switch
        {
            CarpetaCorreo.Salida => EstadoMensajeCorreo.EnCola,
            CarpetaCorreo.Enviados => EstadoMensajeCorreo.Enviado,
            CarpetaCorreo.Borradores => EstadoMensajeCorreo.Borrador,
            _ => EstadoMensajeCorreo.Recibido
        };
        mensaje.Leido = carpeta != CarpetaCorreo.Entrada;
        if (carpeta is CarpetaCorreo.Borradores)
        {
            mensaje.Mid = null;
        }

        return await _repositorio.GuardarAsync(mensaje, config.CifrarBuzon, ct).ConfigureAwait(false);
    }

    /// <summary>Rellena una plantilla con los valores de sus campos <c>{{campo}}</c>; los campos sin valor se dejan para completar.</summary>
    /// <param name="plantilla">Plantilla.</param>
    /// <param name="valores">Valores por nombre de campo.</param>
    /// <returns>Borrador con asunto y cuerpo rellenados (sin guardar).</returns>
    public MensajeCorreo AplicarPlantilla(PlantillaCorreo plantilla, IReadOnlyDictionary<string, string>? valores = null)
    {
        ArgumentNullException.ThrowIfNull(plantilla);
        MensajeCorreo borrador = new()
        {
            Asunto = Rellenar(plantilla.Asunto, valores),
            Cuerpo = Rellenar(plantilla.Cuerpo, valores),
            Origen = _configuracion().Indicativo.Trim().ToUpperInvariant()
        };
        return borrador;
    }

    /// <summary>Lista los nombres de los campos de una plantilla.</summary>
    /// <param name="plantilla">Plantilla.</param>
    /// <returns>Nombres sin repetir, en orden de aparicion.</returns>
    public static IReadOnlyList<string> CamposDe(PlantillaCorreo plantilla)
    {
        ArgumentNullException.ThrowIfNull(plantilla);
        return _campo.Matches(plantilla.Asunto + "\n" + plantilla.Cuerpo)
            .Select(m => m.Groups[1].Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Borra una plantilla propia, u oculta una de fabrica.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns><c>Borrada</c>, <c>Ocultada</c> o <c>NoExiste</c>.</returns>
    public async Task<string> BorrarOcultarPlantillaAsync(Guid id, CancellationToken ct = default)
    {
        PlantillaCorreo? plantilla = (await _repositorio.ListarPlantillasAsync(true, ct).ConfigureAwait(false)).FirstOrDefault(p => p.Id == id);
        if (plantilla is null)
        {
            return "NoExiste";
        }

        if (plantilla.DeFabrica)
        {
            plantilla.Oculta = true;
            await _repositorio.GuardarPlantillaAsync(plantilla, ct).ConfigureAwait(false);
            return "Ocultada";
        }

        await _repositorio.EliminarPlantillaAsync(id, ct).ConfigureAwait(false);
        return "Borrada";
    }

    /// <summary>Crea las plantillas de fabrica que falten (idempotente; no toca las que el usuario edito u oculto).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Plantillas creadas.</returns>
    public async Task<int> SembrarPlantillasDeFabricaAsync(CancellationToken ct = default)
    {
        HashSet<Guid> existentes = (await _repositorio.ListarPlantillasAsync(true, ct).ConfigureAwait(false)).Select(p => p.Id).ToHashSet();
        int creadas = 0;
        foreach (PlantillaCorreo plantilla in PlantillasDeFabrica.Todas)
        {
            if (existentes.Contains(plantilla.Id))
            {
                continue;
            }

            await _repositorio.GuardarPlantillaAsync(plantilla, ct).ConfigureAwait(false);
            creadas++;
        }

        return creadas;
    }

    /// <summary>Valida y guarda un contacto de la libreta.</summary>
    /// <param name="contacto">Contacto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <exception cref="ErrorCorreoException">Si el nombre o la direccion no son validos.</exception>
    public async Task GuardarContactoAsync(ContactoCorreo contacto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contacto);
        if (string.IsNullOrWhiteSpace(contacto.Nombre))
        {
            throw new ErrorCorreoException("campo_invalido", "Falta el nombre.", "nombre");
        }

        if (!EsDireccionValida(contacto.Direccion))
        {
            throw new ErrorCorreoException("campo_invalido", "La direccion no es valida.", "direccion");
        }

        await _repositorio.GuardarContactoAsync(contacto, ct).ConfigureAwait(false);
    }

    /// <summary>Propone contactos cuyo nombre o direccion empiezan o contienen el texto escrito.</summary>
    /// <param name="texto">Texto escrito.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Hasta 8 contactos.</returns>
    public async Task<IReadOnlyList<ContactoCorreo>> ProponerContactosAsync(string? texto, CancellationToken ct = default)
    {
        string buscado = (texto ?? string.Empty).Trim();
        IReadOnlyList<ContactoCorreo> todos = await _repositorio.ListarContactosAsync(ct).ConfigureAwait(false);
        if (buscado.Length == 0)
        {
            return todos.Take(8).ToList();
        }

        return todos
            .Where(c => c.Nombre.Contains(buscado, StringComparison.OrdinalIgnoreCase) || c.Direccion.Contains(buscado, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Direccion.StartsWith(buscado, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .Take(8).ToList();
    }

    /// <summary>Indica si una direccion es un indicativo de radioaficionado (con SSID opcional) o un correo de Internet.</summary>
    /// <param name="direccion">Direccion.</param>
    /// <returns>True si es valida.</returns>
    public static bool EsDireccionValida(string? direccion)
    {
        string d = (direccion ?? string.Empty).Trim();
        return d.Length is > 0 and <= 120 && (_indicativo.IsMatch(d) || _correo.IsMatch(d));
    }

    private void ValidarDestinos(MensajeCorreo mensaje)
    {
        if (mensaje.Destinos.Count == 0)
        {
            throw new ErrorCorreoException("campo_invalido", "Falta al menos un destinatario.", "destinos");
        }

        foreach (string destino in mensaje.Destinos.Concat(mensaje.Copia))
        {
            if (!EsDireccionValida(destino))
            {
                throw new ErrorCorreoException("campo_invalido", "Destinatario no valido.", "destinos");
            }
        }

        if (string.IsNullOrWhiteSpace(mensaje.Asunto))
        {
            throw new ErrorCorreoException("campo_invalido", "Falta el asunto.", "asunto");
        }
    }

    private static void ValidarTamano(MensajeCorreo mensaje, ConfiguracionCorreo config)
    {
        if (mensaje.Tamano > config.TamanoMaximoBytes)
        {
            throw new ErrorCorreoException(
                "mensaje_demasiado_grande",
                "El mensaje supera el tamano maximo.",
                config.TamanoMaximoBytes + "|" + mensaje.Tamano);
        }
    }

    private async Task<MensajeCorreo> ObtenerOError(Guid id, CancellationToken ct)
    {
        MensajeCorreo? mensaje = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (mensaje is null)
        {
            throw new ErrorCorreoException("no_encontrado", "Mensaje no encontrado.");
        }

        if (mensaje.ContenidoIlegible)
        {
            throw new ErrorCorreoException("clave_no_disponible", "El contenido esta cifrado y la clave local no esta disponible.");
        }

        return mensaje;
    }

    private static string PrefijarAsunto(string asunto, string prefijo)
    {
        string limpio = (asunto ?? string.Empty).Trim();
        return limpio.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase) ? limpio : prefijo + limpio;
    }

    private static string Citar(MensajeCorreo original)
    {
        StringBuilder texto = new();
        texto.AppendLine().AppendLine();
        texto.Append("----- ").Append(original.Origen).Append(' ')
            .Append(original.Fecha.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)).AppendLine("Z -----");
        foreach (string linea in (original.Cuerpo ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            texto.Append("> ").AppendLine(linea);
        }

        return texto.ToString();
    }

    private static string Rellenar(string texto, IReadOnlyDictionary<string, string>? valores)
    {
        if (valores is null || valores.Count == 0)
        {
            return texto;
        }

        return _campo.Replace(texto, m =>
        {
            string nombre = m.Groups[1].Value.Trim();
            string? clave = valores.Keys.FirstOrDefault(k => string.Equals(k, nombre, StringComparison.OrdinalIgnoreCase));
            // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
            return clave is not null && !string.IsNullOrEmpty(valores[clave]) ? valores[clave] : m.Value;
        });
    }
}

/// <summary>Plantillas de mensaje que vienen de fabrica (identificadores fijos para sembrarlas una sola vez).</summary>
public static class PlantillasDeFabrica
{
    /// <summary>Plantillas de fabrica en espanol e ingles.</summary>
    public static IReadOnlyList<PlantillaCorreo> Todas { get; } =
    [
        Crear("6f0a1c10-0000-4000-8000-000000000001", "Estoy bien", "Personal", "Estoy bien - {{nombre}}", "Soy {{nombre}}. Estoy bien y en {{lugar}}.\nNo necesito ayuda.\n{{indicativo}}"),
        Crear("6f0a1c10-0000-4000-8000-000000000002", "Informe de situacion", "Emergencia", "Informe de situacion {{fecha}} - {{zona}}", "Zona: {{zona}}\nSituacion: {{situacion}}\nNecesidades: {{necesidades}}\nContacto: {{indicativo}}"),
        Crear("6f0a1c10-0000-4000-8000-000000000003", "Solicitud de recursos", "Emergencia", "Solicitud de recursos - {{zona}}", "Recurso: {{recurso}}\nCantidad: {{cantidad}}\nLugar de entrega: {{lugar}}\nPrioridad: {{prioridad}}"),
        Crear("6f0a1c10-0000-4000-8000-000000000004", "Mensaje de prueba", "General", "Prueba de correo por radio", "Mensaje de prueba enviado desde {{indicativo}}. Por favor, no responda."),
        Crear("6f0a1c10-0000-4000-8000-000000000011", "I am safe", "Personal (EN)", "I am safe - {{name}}", "This is {{name}}. I am safe and at {{place}}.\nI do not need help.\n{{callsign}}"),
        Crear("6f0a1c10-0000-4000-8000-000000000012", "Situation report", "Emergency (EN)", "Situation report {{date}} - {{area}}", "Area: {{area}}\nSituation: {{situation}}\nNeeds: {{needs}}\nContact: {{callsign}}"),
        Crear("6f0a1c10-0000-4000-8000-000000000013", "Resource request", "Emergency (EN)", "Resource request - {{area}}", "Resource: {{resource}}\nQuantity: {{quantity}}\nDelivery place: {{place}}\nPriority: {{priority}}"),
        Crear("6f0a1c10-0000-4000-8000-000000000014", "Test message", "General (EN)", "Radio email test", "Test message sent from {{callsign}}. Please do not reply.")
    ];

    private static PlantillaCorreo Crear(string id, string nombre, string categoria, string asunto, string cuerpo) => new()
    {
        Id = Guid.Parse(id),
        Nombre = nombre,
        Categoria = categoria,
        Asunto = asunto,
        Cuerpo = cuerpo,
        DeFabrica = true
    };
}
