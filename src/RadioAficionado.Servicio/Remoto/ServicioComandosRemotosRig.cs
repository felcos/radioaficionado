using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Dtos;

namespace RadioAficionado.Servicio.Remoto;

/// <summary>
/// Atiende los comandos que llegan del relay con la web (navegador y movil): comprueba el propietario, limita el ritmo, audita,
/// valida y ejecuta, y devuelve siempre una respuesta con el codigo del contrato de errores.
/// </summary>
/// <remarks>
/// <para>Seguridad (PRP control-rig-hamlib, Fase 4):</para>
/// <list type="bullet">
/// <item>Un usuario distinto al propietario de la estacion se rechaza (403) y se audita.</item>
/// <item>Mas de 20 comandos por segundo y usuario se rechazan (429) y se auditan.</item>
/// <item>Los perfiles que llegan por aqui se validan con listas blancas y quedan SIEMPRE pendientes de aprobacion local: no existe
/// ningun comando de aprobar, y un comando desconocido se rechaza.</item>
/// <item>Las pruebas de CAT y PTT solo se aceptan para perfiles ya aprobados (nada llega al hardware antes de la aprobacion).</item>
/// <item>El PTT pasa por el arbitro (<see cref="ICoordinadorPtt"/>): un solo titular, limite de 180 s y latido de 2 s.</item>
/// </list>
/// </remarks>
public sealed class ServicioComandosRemotosRig
{
    private const int LongitudMaximaPerfilJson = 16 * 1024;

    /// <summary>Potencia maxima aceptada por una orden remota (la misma cota que la potencia maxima de un perfil).</summary>
    private const double PotenciaMaximaRemotaVatios = 5000;

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ServicioConexionRig _conexion;
    private readonly IControlRig _control;
    private readonly ICoordinadorPtt _coordinador;
    private readonly IAuditoriaRemota _auditoria;
    private readonly LimitadorComandosRemotos _limitador;
    private readonly PropietarioEstacion _propietario;
    private readonly ILogger<ServicioComandosRemotosRig>? _logger;
    private readonly IControlSeguimientoRemoto? _seguimiento;
    private readonly RadioAficionado.Servicio.EstacionCompartida.IGuardiaTerceros? _terceros;

    /// <summary>Crea el servicio.</summary>
    /// <param name="conexion">Dueno del hardware (perfiles, catalogo, activacion y pruebas).</param>
    /// <param name="control">Control del radio activo.</param>
    /// <param name="coordinador">Arbitro y vigilante de PTT.</param>
    /// <param name="auditoria">Auditoria de comandos remotos.</param>
    /// <param name="limitador">Limitador de comandos por usuario.</param>
    /// <param name="propietario">Propietario de la estacion.</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="seguimiento">Seguimiento de satelites (opcional): bloquea las ordenes de frecuencia mientras controla el radio y atiende la parada de emergencia del propietario.</param>
    /// <param name="terceros">Guardia de la estacion compartida (opcional): sin ella, cualquier orden de una persona distinta del propietario se rechaza.</param>
    public ServicioComandosRemotosRig(
        ServicioConexionRig conexion,
        IControlRig control,
        ICoordinadorPtt coordinador,
        IAuditoriaRemota auditoria,
        LimitadorComandosRemotos limitador,
        PropietarioEstacion propietario,
        ILogger<ServicioComandosRemotosRig>? logger = null,
        IControlSeguimientoRemoto? seguimiento = null,
        RadioAficionado.Servicio.EstacionCompartida.IGuardiaTerceros? terceros = null)
    {
        _conexion = conexion ?? throw new ArgumentNullException(nameof(conexion));
        _control = control ?? throw new ArgumentNullException(nameof(control));
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _auditoria = auditoria ?? throw new ArgumentNullException(nameof(auditoria));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _propietario = propietario ?? throw new ArgumentNullException(nameof(propietario));
        _logger = logger;
        _seguimiento = seguimiento;
        _terceros = terceros;
    }

    /// <summary>Arbitro de PTT (para suscribirse a las liberaciones).</summary>
    public ICoordinadorPtt Coordinador => _coordinador;

    /// <summary>Propietario de la estacion.</summary>
    public PropietarioEstacion Propietario => _propietario;

    /// <summary>Se llama cuando se cae el tunel con la web: ningun cliente remoto puede seguir transmitiendo.</summary>
    /// <returns>Tarea.</returns>
    public async Task AlPerderElTunelAsync()
    {
        await _coordinador.LiberarRemotosAsync(MotivoLiberacionPtt.ConexionPerdida).ConfigureAwait(false);
        if (_terceros is not null)
        {
            // Sin tunel, ningun tercero puede seguir con el turno: se libera su PTT y se vacia la cola (menos de 2 s, sin depender de la web).
            await _terceros.AlPerderElTunelAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Ejecuta un comando remoto y devuelve su respuesta. Nunca lanza.
    /// </summary>
    /// <param name="comando">Comando recibido.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta con el codigo del contrato de errores.</returns>
    public async Task<RespuestaRemotoRig> EjecutarAsync(ComandoRemotoRig comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        string usuario = comando.UsuarioId ?? string.Empty;
        string accion = Enum.IsDefined(comando.Tipo) ? comando.Tipo.ToString() : $"Desconocido({(int)comando.Tipo})";

        string? propietario = _propietario.UsuarioId;
        if (propietario is null || !string.Equals(propietario, usuario, StringComparison.Ordinal))
        {
            _auditoria.Registrar(usuario, accion, "rechazado", 403,
                propietario is null ? "propietario de la estacion desconocido" : "usuario distinto al propietario");
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 403, "No autorizado.", "no_autorizado");
        }

        // Estacion compartida: las ordenes de otra persona pasan por la guardia (politica firmada, rol, turno, licencia y cuotas); sin
        // guardia se rechazan. Las del propietario pueden ser de turno o de presencia y le dan prioridad sobre un tercero.
        if (comando.EsDeTercero)
        {
            if (_terceros is null)
            {
                _auditoria.Registrar(comando.ActorId ?? string.Empty, accion, "rechazado", 403, "estacion compartida no disponible");
                return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 403, "No autorizado.", "no_autorizado");
            }

            RadioAficionado.Servicio.EstacionCompartida.ResultadoGuardia guardia = await _terceros.AutorizarAsync(comando, ct).ConfigureAwait(false);
            if (guardia.Respuesta is not null)
            {
                return guardia.Respuesta;
            }

            comando = guardia.Comando ?? comando;
        }
        else if (_terceros is not null)
        {
            RespuestaRemotoRig? propia = await _terceros.AtenderPropietarioAsync(comando, ct).ConfigureAwait(false);
            if (propia is not null)
            {
                return propia;
            }
        }

        string auditado = comando.EsDeTercero ? comando.ActorId ?? usuario : usuario;
        // El latido es muy frecuente y no gasta cupo ni llena la auditoria. Las ordenes de terceros ya contaron en el limite de la guardia.
        if (!comando.EsDeTercero && comando.Tipo != TipoComandoRig.LatidoPtt && !_limitador.Permitir(usuario))
        {
            _auditoria.Registrar(usuario, accion, "rechazado", 429, "limite de comandos por segundo superado");
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 429, "Demasiados comandos.", "demasiados_comandos");
        }

        try
        {
            RespuestaRemotoRig respuesta = await DespacharAsync(comando, usuario, ct).ConfigureAwait(false);
            if (comando.Tipo != TipoComandoRig.LatidoPtt)
            {
                _auditoria.Registrar(auditado, accion, respuesta.Exitoso ? "ok" : "rechazado", respuesta.CodigoHttp,
                    respuesta.Exitoso ? Detalle(comando) : respuesta.MensajeError ?? string.Empty);
            }

            return respuesta;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException or JsonException or KeyNotFoundException)
        {
            // Los mensajes de FormatException, OverflowException y JsonException del .NET repiten el texto recibido: no se devuelven
            // (se evita reflejar entrada del cliente). Los ArgumentException llevan mensajes propios de la validacion.
            string mensaje = ex is ArgumentException ? ex.Message : "Valor no valido.";
            _auditoria.Registrar(auditado, accion, "rechazado", 400, mensaje);
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, mensaje, "peticion_invalida");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidOperationException ex)
        {
            // Mensajes propios del control del radio (sin radio, PTT ocupado...): son aptos para el usuario.
            _auditoria.Registrar(auditado, accion, "rechazado", 503, ex.Message);
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 503, ex.Message, "radio_no_disponible");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error al ejecutar el comando remoto {Tipo} ({Id}).", accion, comando.Id);
            _auditoria.Registrar(auditado, accion, "error", 500, "error interno");
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 500, "Error interno.", "error_interno");
        }
    }

    private async Task<RespuestaRemotoRig> DespacharAsync(ComandoRemotoRig comando, string usuario, CancellationToken ct)
    {
        // Mientras el seguimiento de un satelite controla el radio (Doppler automatico), ninguna orden remota de frecuencia, modo, VFO o
        // split puede pisarlo: se rechaza con el motivo y queda en la auditoria. El usuario local puede girar el mando del radio.
        if (_seguimiento is { OrdenesDeFrecuenciaBloqueadas: true }
            && comando.Tipo is TipoComandoRig.CambiarFrecuencia or TipoComandoRig.CambiarBanda or TipoComandoRig.CambiarModo
                or TipoComandoRig.CambiarVfo or TipoComandoRig.CambiarSplit)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 409, "Seguimiento de satelite activo: la frecuencia la controla el seguimiento.", "seguimiento_activo");
        }

        switch (comando.Tipo)
        {
            // La unica orden remota del seguimiento: parar (el propietario ya esta autenticado y limitado por EjecutarAsync).
            case TipoComandoRig.DetenerSeguimiento:
                if (_seguimiento is null)
                {
                    return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 503, "El seguimiento de satelites no esta disponible.", "seguimiento_no_disponible");
                }

                await _seguimiento.DetenerAsync("remoto:" + usuario, ct).ConfigureAwait(false);
                return RespuestaRemotoRig.Exito(comando.Id);

            // ---------- Ordenes de operacion (ya existian) ----------
            case TipoComandoRig.CambiarFrecuencia:
            case TipoComandoRig.CambiarBanda:
                return await ConControlAsync(comando, async () =>
                    await _control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(Valor<long>(comando, "valor")), ct).ConfigureAwait(false)).ConfigureAwait(false);

            case TipoComandoRig.CambiarModo:
                return await ConControlAsync(comando, async () =>
                {
                    // El navegador envia nombres de modo de radio (USB, LSB...) o del enumerado (FT8, CW...): se admiten los dos.
                    string textoModo = Texto(comando, "valor");
                    if (textoModo.Length > 12 || !textoModo.All(char.IsLetterOrDigit))
                    {
                        throw new ArgumentException("Modo no valido.");
                    }

                    if (Enum.TryParse(textoModo, ignoreCase: true, out ModoOperacion modo) && Enum.IsDefined(modo))
                    {
                        await _control.CambiarModoAsync(modo, null, ct).ConfigureAwait(false);
                    }
                    else
                    {
                        Nativo.Rig.MapeadorModos.ResultadoModo mapeado = Nativo.Rig.MapeadorModos.DesdeRigctld(textoModo);
                        await _control.CambiarModoAsync(mapeado.Modo, mapeado.SubModo, ct).ConfigureAwait(false);
                    }
                }).ConfigureAwait(false);

            case TipoComandoRig.CambiarVfo:
                return await ConControlAsync(comando, async () =>
                {
                    string vfo = Texto(comando, "valor");
                    await _control.CambiarVfoAsync(vfo[0], ct).ConfigureAwait(false);
                }).ConfigureAwait(false);

            case TipoComandoRig.CambiarPotencia:
            {
                // Se valida antes de tocar el hardware: "NaN", infinito o valores absurdos no llegan al radio (hallazgo de la revision de seguridad).
                double vatios = Valor<double>(comando, "valor");
                if (double.IsNaN(vatios) || double.IsInfinity(vatios) || vatios < 0 || vatios > PotenciaMaximaRemotaVatios)
                {
                    throw new ArgumentException("Potencia no valida.");
                }

                return await ConControlAsync(comando, async () =>
                    await _control.CambiarPotenciaAsync(vatios, ct).ConfigureAwait(false)).ConfigureAwait(false);
            }

            case TipoComandoRig.CambiarSplit:
                return await ConControlAsync(comando, async () =>
                    await _control.ActivarSplitAsync(Valor<bool>(comando, "valor"), ct).ConfigureAwait(false)).ConfigureAwait(false);

            case TipoComandoRig.ObtenerEstado:
                return RespuestaRemotoRig.Exito(comando.Id);

            case TipoComandoRig.Conectar:
                await _control.ConectarAsync(ct: ct).ConfigureAwait(false);
                return RespuestaRemotoRig.Exito(comando.Id);

            case TipoComandoRig.Desconectar:
                await _control.DesconectarAsync(ct).ConfigureAwait(false);
                return RespuestaRemotoRig.Exito(comando.Id);

            // ---------- PTT (arbitro de PTT) ----------
            case TipoComandoRig.CambiarPtt:
                return await CambiarPttAsync(comando, usuario, ct).ConfigureAwait(false);

            case TipoComandoRig.LatidoPtt:
                _coordinador.RegistrarLatido(ClienteRemoto(comando, usuario));
                return RespuestaRemotoRig.Exito(comando.Id);

            case TipoComandoRig.ClienteDesconectado:
                await _coordinador.ClienteDesconectadoAsync(ClienteRemoto(comando, usuario), ct).ConfigureAwait(false);
                return RespuestaRemotoRig.Exito(comando.Id);

            // ---------- Catalogo, puertos y perfiles ----------
            case TipoComandoRig.ListarCatalogo:
                return Datos(comando, CatalogoRadiosDto.Desde(await _conexion.ObtenerCatalogoAsync(false, ct).ConfigureAwait(false)));

            case TipoComandoRig.ListarPuertos:
                return Datos(comando, await _conexion.ListarPuertosAsync(ct).ConfigureAwait(false));

            case TipoComandoRig.ListarPerfiles:
                return await ListarPerfilesAsync(comando, ct).ConfigureAwait(false);

            case TipoComandoRig.ProponerPerfil:
                return await ProponerPerfilAsync(comando, ct).ConfigureAwait(false);

            case TipoComandoRig.GuardarPerfil:
                return await GuardarPerfilAsync(comando, ct).ConfigureAwait(false);

            case TipoComandoRig.EliminarPerfil:
                return await EliminarPerfilAsync(comando, ct).ConfigureAwait(false);

            case TipoComandoRig.ActivarPerfil:
                return await ActivarPerfilAsync(comando, ct).ConfigureAwait(false);

            case TipoComandoRig.ProbarCat:
                return await ProbarAsync(comando, soloCat: true, ct).ConfigureAwait(false);

            case TipoComandoRig.ProbarPtt:
                return await ProbarAsync(comando, soloCat: false, ct).ConfigureAwait(false);

            case TipoComandoRig.ObtenerEstadoControlRig:
                return Datos(comando, ConstruirEstadoControl());

            default:
                // Cualquier otro valor (incluido un intento de aprobar un perfil) se rechaza.
                _auditoria.Registrar(usuario, comando.Tipo.ToString(), "rechazado", 400, "tipo de comando no soportado");
                return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "Tipo de comando no soportado.", "comando_no_soportado");
        }
    }

    // ================================================================
    // PTT
    // ================================================================

    private async Task<RespuestaRemotoRig> CambiarPttAsync(ComandoRemotoRig comando, string usuario, CancellationToken ct)
    {
        string clave = comando.Payload.ContainsKey("valor") ? "valor" : "Activar";
        bool activar = Valor<bool>(comando, clave);
        string cliente = ClienteRemoto(comando, usuario);

        RespuestaPtt respuesta;
        if (activar)
        {
            respuesta = await _coordinador.ActivarAsync(cliente, exigirLatido: true, ct).ConfigureAwait(false);
        }
        else
        {
            // "forzar" solo lo anade la web cuando salta su propio limite (segunda barrera); el navegador no puede ponerlo.
            bool forzar = comando.Payload.TryGetValue("forzar", out string? f) && string.Equals(f, "true", StringComparison.OrdinalIgnoreCase);
            respuesta = await _coordinador.LiberarAsync(cliente, forzar, ct).ConfigureAwait(false);
        }

        if (respuesta.Exito)
        {
            return RespuestaRemotoRig.Exito(comando.Id, new Dictionary<string, string>
            {
                ["titular"] = respuesta.Titular ?? string.Empty,
                ["limiteSegundos"] = _coordinador.LimiteTransmision.TotalSeconds.ToString("F0", CultureInfo.InvariantCulture)
            });
        }

        string codigoMensaje = respuesta.Resultado switch
        {
            ResultadoPtt.OcupadoPorOtro => "ptt_ocupado",
            ResultadoPtt.SinRadio => "radio_no_disponible",
            _ => "ptt_error"
        };
        return RespuestaRemotoRig.ErrorConCodigo(comando.Id, respuesta.CodigoHttp, respuesta.Motivo, codigoMensaje);
    }

    private static string ClienteRemoto(ComandoRemotoRig comando, string usuario)
    {
        if (comando.Payload.TryGetValue("clienteId", out string? cliente)
            && !string.IsNullOrWhiteSpace(cliente)
            && (cliente.StartsWith("web:", StringComparison.Ordinal) || cliente.StartsWith("movil:", StringComparison.Ordinal))
            && cliente.Length <= 80)
        {
            return cliente;
        }

        return "web:" + usuario;
    }

    // ================================================================
    // PERFILES
    // ================================================================

    private async Task<RespuestaRemotoRig> ListarPerfilesAsync(ComandoRemotoRig comando, CancellationToken ct)
    {
        IReadOnlyList<PerfilRadio> perfiles = await _conexion.Perfiles.ListarAsync(ct).ConfigureAwait(false);
        Guid? activo = _conexion.PerfilActivo?.Id;
        return Datos(comando, new { perfiles, activoId = activo });
    }

    private async Task<RespuestaRemotoRig> ProponerPerfilAsync(ComandoRemotoRig comando, CancellationToken ct)
    {
        int idHamlib = Valor<int>(comando, "idHamlib");
        string nombre = comando.Payload.TryGetValue("nombre", out string? n) && !string.IsNullOrWhiteSpace(n) ? n : "Nuevo perfil";
        string? modeloNativo = comando.Payload.TryGetValue("modeloNativo", out string? m) && !string.IsNullOrWhiteSpace(m) ? m : null;

        if (nombre.Length > 60 || (modeloNativo is not null && modeloNativo.Length > 40) || idHamlib is < 0 or > 1_000_000)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "Datos de modelo no validos.", "peticion_invalida");
        }

        PerfilRadio? propuesto = await _conexion.ProponerPerfilAsync(idHamlib, nombre, modeloNativo, ct).ConfigureAwait(false);
        return propuesto is null
            ? RespuestaRemotoRig.ErrorConCodigo(comando.Id, 404, "Modelo no encontrado.", "modelo_no_encontrado")
            : Datos(comando, propuesto);
    }

    private async Task<RespuestaRemotoRig> GuardarPerfilAsync(ComandoRemotoRig comando, CancellationToken ct)
    {
        string json = Texto(comando, "perfil");
        if (json.Length > LongitudMaximaPerfilJson)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "El perfil es demasiado grande.", "peticion_invalida");
        }

        PerfilRadio? perfil = JsonSerializer.Deserialize<PerfilRadio>(json, _json);
        if (perfil is null)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "El perfil no es valido.", "peticion_invalida");
        }

        // Siempre como perfil de fuera: pendiente de aprobacion en el PC de casa y validado con listas blancas.
        ResultadoGuardadoPerfil resultado = await _conexion.GuardarPerfilAsync(perfil, esLocal: false, ct).ConfigureAwait(false);
        if (resultado.NombreDuplicado)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 409, "Ya existe un perfil con ese nombre.", "nombre_duplicado");
        }

        if (!resultado.Exito)
        {
            string motivo = string.Join("; ", resultado.Errores.Select(e => $"{e.Campo}: {e.Motivo}"));
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, motivo, "perfil_invalido");
        }

        return Datos(comando, resultado.Perfil);
    }

    private async Task<RespuestaRemotoRig> EliminarPerfilAsync(ComandoRemotoRig comando, CancellationToken ct)
    {
        Guid id = Identificador(comando);
        bool confirmado = comando.Payload.TryGetValue("confirmado", out string? c) && string.Equals(c, "true", StringComparison.OrdinalIgnoreCase);
        ResultadoOperacionPerfil resultado = await _conexion.EliminarPerfilAsync(id, confirmado, ct).ConfigureAwait(false);

        return resultado switch
        {
            ResultadoOperacionPerfil.Hecho => RespuestaRemotoRig.Exito(comando.Id),
            ResultadoOperacionPerfil.NoEncontrado => RespuestaRemotoRig.ErrorConCodigo(comando.Id, 404, "Perfil no encontrado.", "perfil_no_encontrado"),
            _ => RespuestaRemotoRig.ErrorConCodigo(comando.Id, 409, "Hay que confirmar antes de eliminar el perfil.", "confirmar_eliminar")
        };
    }

    private async Task<RespuestaRemotoRig> ActivarPerfilAsync(ComandoRemotoRig comando, CancellationToken ct)
    {
        Guid id = Identificador(comando);
        bool confirmado = comando.Payload.TryGetValue("confirmado", out string? c) && string.Equals(c, "true", StringComparison.OrdinalIgnoreCase);
        ResultadoActivacionRig resultado = await _conexion.ActivarPerfilAsync(id, confirmado, ct).ConfigureAwait(false);

        if (resultado.Exito)
        {
            return Datos(comando, new { resultado = resultado.Resultado.ToString(), modoRespaldo = resultado.ModoRespaldo, mensaje = resultado.Mensaje.Texto, codigoMensaje = resultado.Mensaje.Codigo });
        }

        int codigo = resultado.Resultado switch
        {
            ResultadoOperacionPerfil.NoEncontrado => 404,
            ResultadoOperacionPerfil.Pendiente or ResultadoOperacionPerfil.RequiereConfirmacion => 409,
            _ => 503
        };
        return RespuestaRemotoRig.ErrorConCodigo(comando.Id, codigo, resultado.Mensaje.Texto, resultado.Mensaje.Codigo);
    }

    private async Task<RespuestaRemotoRig> ProbarAsync(ComandoRemotoRig comando, bool soloCat, CancellationToken ct)
    {
        Guid id = Identificador(comando);
        PerfilRadio? perfil = await _conexion.Perfiles.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (perfil is null)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 404, "Perfil no encontrado.", "perfil_no_encontrado");
        }

        // Nada llega al hardware antes de la aprobacion local.
        if (!perfil.EsActivable)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 409, "El perfil esta pendiente de aprobacion en el PC de casa.", "perfil_pendiente");
        }

        if (soloCat)
        {
            ResultadoPruebaCat cat = await _conexion.ProbarCatAsync(perfil, ct).ConfigureAwait(false);
            return Datos(comando, new { exito = cat.Exito, frecuenciaHz = cat.FrecuenciaHz, modo = cat.Modo, duracionMs = cat.DuracionMs, mensaje = cat.Mensaje.Texto, codigoMensaje = cat.Mensaje.Codigo });
        }

        ResultadoPruebaPtt ptt = await _conexion.ProbarPttAsync(perfil, 500, ct).ConfigureAwait(false);
        return Datos(comando, new { exito = ptt.Exito, pttLiberado = ptt.PttLiberado, mensaje = ptt.Mensaje.Texto, codigoMensaje = ptt.Mensaje.Codigo });
    }

    private EstadoControlRigDto ConstruirEstadoControl()
    {
        return new EstadoControlRigDto(
            _conexion.Estado.ToString(), _conexion.Conectado, _conexion.ModoRespaldo, _conexion.EstadoMotor.ToString(),
            _conexion.RespaldoDisponible, _conexion.PerfilActivo?.Id, _conexion.Detalle.Codigo, _conexion.Detalle.Texto);
    }

    // ================================================================
    // UTILIDADES
    // ================================================================

    private async Task<RespuestaRemotoRig> ConControlAsync(ComandoRemotoRig comando, Func<Task> accion)
    {
        if (!_control.EstaConectado)
        {
            return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 503, "Radio no disponible.", "radio_no_disponible");
        }

        await accion().ConfigureAwait(false);
        return RespuestaRemotoRig.Exito(comando.Id);
    }

    private static RespuestaRemotoRig Datos(ComandoRemotoRig comando, object? contenido)
    {
        return RespuestaRemotoRig.Exito(comando.Id, new Dictionary<string, string>
        {
            ["json"] = JsonSerializer.Serialize(contenido, _json)
        });
    }

    private static Guid Identificador(ComandoRemotoRig comando)
    {
        if (!Guid.TryParse(Texto(comando, "perfilId"), out Guid id))
        {
            throw new ArgumentException("El identificador del perfil no es valido.");
        }

        return id;
    }

    private static string Texto(ComandoRemotoRig comando, string clave)
    {
        if (!comando.Payload.TryGetValue(clave, out string? valor) || string.IsNullOrWhiteSpace(valor))
        {
            throw new ArgumentException($"Falta el dato obligatorio '{clave}'.");
        }

        return valor;
    }

    private static T Valor<T>(ComandoRemotoRig comando, string clave) where T : struct
    {
        string texto = Texto(comando, clave);
        return (T)Convert.ChangeType(texto, typeof(T), CultureInfo.InvariantCulture);
    }

    /// <summary>Detalle auditable: solo el nombre del perfil o el identificador; nunca el contenido del payload.</summary>
    private static string Detalle(ComandoRemotoRig comando)
    {
        if (comando.Payload.TryGetValue("perfilId", out string? id))
        {
            return "perfil " + id;
        }

        if (comando.Tipo == TipoComandoRig.GuardarPerfil && comando.Payload.TryGetValue("perfil", out string? json))
        {
            try
            {
                using JsonDocument documento = JsonDocument.Parse(json);
                if (documento.RootElement.TryGetProperty("nombre", out JsonElement nombre) && nombre.ValueKind == JsonValueKind.String)
                {
                    return "perfil " + nombre.GetString();
                }
            }
            catch (JsonException)
            {
                return string.Empty;
            }
        }

        return string.Empty;
    }
}
