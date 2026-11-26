using System.Globalization;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Demo;

namespace RadioAficionado.Servicio.Demo;

/// <summary>Estado de la grabacion y de la reproduccion para la API.</summary>
/// <param name="Grabando">True si hay una grabacion en curso.</param>
/// <param name="SesionGrabando">Identificador de la sesion en curso.</param>
/// <param name="Eventos">Eventos grabados hasta ahora.</param>
/// <param name="Reproduciendo">Estado del reproductor (detenido, reproduciendo, pausado, terminado) o nulo si no hay sesion abierta.</param>
/// <param name="PosicionSegundos">Posicion de reproduccion.</param>
/// <param name="DuracionSegundos">Duracion de la sesion abierta.</param>
/// <param name="Velocidad">Velocidad de reproduccion.</param>
/// <param name="AutoGrabarContactos">True si se guarda una sesion corta alrededor de cada contacto.</param>
/// <param name="SesionAbierta">Sesion abierta para reproducir.</param>
public sealed record EstadoSesionesDto(bool Grabando, Guid? SesionGrabando, long Eventos, string? Reproduciendo, double PosicionSegundos, double DuracionSegundos, double Velocidad, bool AutoGrabarContactos, Guid? SesionAbierta);

/// <summary>
/// Grabacion, biblioteca y reproduccion de sesiones (PRP modo-demo-grabacion). Engancha los eventos de la estacion (decodificaciones,
/// estado del radio, transmisiones, contactos y audio) al grabador, mantiene los buffers circulares para "guardar el ultimo minuto" y para
/// la grabacion automatica de cada contacto, y reproduce sesiones con el reloj propio sin tocar el hardware.
/// </summary>
public sealed class ServicioSesiones : IAsyncDisposable
{
    private const int SegundosUltimoMinuto = 60;
    private const int SegundosAlrededorDeContacto = 180;

    private readonly RepositorioSesionesEnDisco _repositorio;
    private readonly ConfiguracionModoDemo _ajustes;
    private readonly ServicioModoDemo _demo;
    private readonly EstadoModoDemo _estado;
    private readonly IRegistroDecodificadores? _decodificadores;
    private readonly IAudioPipeline _audio;
    private readonly IControlRig _rig;
    private readonly IPublicadorQsoGuardado? _publicador;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioSesiones> _logger;
    private readonly object _bloqueo = new();
    private readonly BufferCircularSesion _ultimoMinuto;
    private readonly BufferCircularSesion _alrededorContacto;
    private GrabadorSesionEnDisco? _grabador;
    private ReproductorSesion? _reproductor;
    private ContenidoZipSesion? _contenidoAbierto;
    private SesionLeida? _sesionAbierta;
    private Guid _suscripcionAudio;
    private bool _enganchado;
    private bool _autoGrabarContactos;
    private string? _ultimoEstadoRig;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Biblioteca de sesiones.</param>
    /// <param name="ajustes">Ajustes de la demo.</param>
    /// <param name="demo">Orquestador del modo demo.</param>
    /// <param name="estado">Estado del modo.</param>
    /// <param name="audio">Pipeline de audio (conmutable).</param>
    /// <param name="rig">Control del radio activo.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="decodificadores">Registro de decodificadores (para grabar tambien en operacion real).</param>
    /// <param name="publicador">Publicador de contactos guardados.</param>
    public ServicioSesiones(
        RepositorioSesionesEnDisco repositorio,
        ConfiguracionModoDemo ajustes,
        ServicioModoDemo demo,
        EstadoModoDemo estado,
        IAudioPipeline audio,
        IControlRig rig,
        TimeProvider reloj,
        ILogger<ServicioSesiones> logger,
        IRegistroDecodificadores? decodificadores = null,
        IPublicadorQsoGuardado? publicador = null)
    {
        _repositorio = repositorio;
        _ajustes = ajustes;
        _demo = demo;
        _estado = estado;
        _audio = audio;
        _rig = rig;
        _reloj = reloj;
        _logger = logger;
        _decodificadores = decodificadores;
        _publicador = publicador;
        _ultimoMinuto = new BufferCircularSesion(TimeSpan.FromSeconds(SegundosUltimoMinuto), reloj);
        _alrededorContacto = new BufferCircularSesion(TimeSpan.FromSeconds(SegundosAlrededorDeContacto), reloj);
    }

    /// <summary>Biblioteca de sesiones.</summary>
    public RepositorioSesionesEnDisco Biblioteca => _repositorio;

    /// <summary>Se dispara cuando una grabacion se detiene sola por falta de disco (lleva la ruta del archivo integro).</summary>
    public event EventHandler<string>? GrabacionDetenidaPorDisco;

    /// <summary>True si se guarda automaticamente una sesion corta alrededor de cada contacto.</summary>
    public bool AutoGrabarContactos
    {
        get => _autoGrabarContactos;
        set => _autoGrabarContactos = value;
    }

    /// <summary>True si hay una grabacion en curso.</summary>
    public bool Grabando => _grabador?.Grabando == true;

    /// <summary>Engancha los eventos de la estacion (llamar una vez al arrancar; es idempotente).</summary>
    public void Enganchar()
    {
        lock (_bloqueo)
        {
            if (_enganchado)
            {
                return;
            }

            _enganchado = true;
            _estado.DecodificacionGenerada += AlDecodificar;
            _rig.EstadoCambiado += AlCambiarRig;
            _demo.TransmisionUsuario += AlTransmitir;
            _demo.ContactoRegistrado += AlContacto;
            if (_publicador is not null)
            {
                _publicador.QsoGuardado += AlGuardarQso;
            }

            if (_decodificadores is not null)
            {
                foreach (IDecodificadorDigital d in _decodificadores.ObtenerTodos())
                {
                    d.MensajeDecodificadoRecibido += AlDecodificarReal;
                }
            }

            _suscripcionAudio = _audio.Suscribir(AlRecibirAudio);
        }
    }

    /// <summary>Inicia una grabacion.</summary>
    /// <param name="nombre">Nombre de la sesion.</param>
    /// <param name="etiquetas">Etiquetas.</param>
    /// <param name="notas">Notas.</param>
    /// <param name="indicativo">Indicativo propio (para poder anonimizar luego).</param>
    /// <param name="cuadricula">Cuadricula propia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificador de la sesion.</returns>
    /// <exception cref="ModoDemoException">409 si ya se esta grabando; 507 si no hay espacio.</exception>
    public async Task<Guid> IniciarGrabacionAsync(string? nombre, IEnumerable<string>? etiquetas, string? notas, string? indicativo, string? cuadricula, CancellationToken ct = default)
    {
        Enganchar();
        GrabadorSesionEnDisco grabador = new(_repositorio.Carpeta, _reloj, _ajustes.VersionAplicacion, _ajustes.EspacioMinimoBytes);
        EscenarioDemo? escenario = _estado.Escenario;
        ManifiestoSesion manifiesto = new()
        {
            Nombre = string.IsNullOrWhiteSpace(nombre) ? "Sesion " + _reloj.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : nombre.Trim(),
            Origen = _estado.EsSimulado ? "demo" : "real",
            Escenario = escenario?.Id,
            Semilla = escenario?.Semilla,
            Etiquetas = (etiquetas ?? Array.Empty<string>()).Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()).Distinct().ToList(),
            Notas = notas,
            Indicativo = string.IsNullOrWhiteSpace(indicativo) ? null : indicativo.Trim().ToUpperInvariant(),
            Cuadricula = string.IsNullOrWhiteSpace(cuadricula) ? null : cuadricula.Trim().ToUpperInvariant()
        };

        lock (_bloqueo)
        {
            if (_grabador?.Grabando == true)
            {
                throw new ModoDemoException("Demo_Err_YaGrabando", "Ya hay una grabacion en curso.");
            }
        }

        Guid id;
        try
        {
            id = await grabador.IniciarAsync(manifiesto, ct).ConfigureAwait(false);
        }
        catch (IOException)
        {
            throw new ModoDemoException("Demo_Err_DiscoInsuficiente", "Espacio insuficiente para grabar.", 507);
        }

        grabador.GrabacionDetenida += (_, par) => GrabacionDetenidaPorDisco?.Invoke(this, par.Ruta);
        lock (_bloqueo)
        {
            _grabador = grabador;
        }

        grabador.Registrar("modo", new { modo = _estado.Modo.ToString().ToLowerInvariant(), escenario = escenario?.Id });
        return id;
    }

    /// <summary>Para la grabacion y empaqueta la sesion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ruta del archivo <c>.rasesion</c>.</returns>
    /// <exception cref="ModoDemoException">409 si no se esta grabando.</exception>
    public async Task<string> DetenerGrabacionAsync(CancellationToken ct = default)
    {
        GrabadorSesionEnDisco? grabador;
        lock (_bloqueo)
        {
            grabador = _grabador;
        }

        if (grabador is null || !grabador.Grabando)
        {
            throw new ModoDemoException("Demo_Err_NoGrabando", "No hay ninguna grabacion en curso.");
        }

        string ruta = await grabador.DetenerAsync(ct).ConfigureAwait(false);
        lock (_bloqueo)
        {
            _grabador = null;
        }

        return ruta;
    }

    /// <summary>Anade un marcador con su hora a la grabacion.</summary>
    /// <param name="texto">Texto del marcador.</param>
    public void Marcador(string texto) => Anotar(UtilidadesSesion.TipoMarcador, texto);

    /// <summary>Anade una nota con su hora a la grabacion.</summary>
    /// <param name="texto">Texto de la nota.</param>
    public void Nota(string texto) => Anotar(UtilidadesSesion.TipoNota, texto);

    /// <summary>Guarda el ultimo minuto de actividad (eventos y audio) en una sesion nueva con un solo clic.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ruta del archivo.</returns>
    public async Task<string> GuardarUltimoMinutoAsync(CancellationToken ct = default)
    {
        Enganchar();
        EscenarioDemo? escenario = _estado.Escenario;
        ManifiestoSesion manifiesto = NuevoManifiesto("Ultimo minuto " + _reloj.GetUtcNow().UtcDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture), escenario);
        return await _ultimoMinuto.GuardarAsync(_repositorio.Carpeta, manifiesto, ct).ConfigureAwait(false);
    }

    /// <summary>Abre una sesion de la biblioteca para reproducirla (la valida y entra en modo reproduccion).</summary>
    /// <param name="id">Identificador de la sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la validacion (con avisos o errores).</returns>
    /// <exception cref="ModoDemoException">404 si no existe; 422 si se rechaza.</exception>
    public async Task<ResultadoValidacionSesion> AbrirParaReproducirAsync(Guid id, CancellationToken ct = default)
    {
        Enganchar();
        string ruta = _repositorio.BuscarRuta(id) ?? throw new ModoDemoException("Demo_Err_SesionNoEncontrada", "Sesion no encontrada.", 404);
        await CerrarReproduccionAsync(ct).ConfigureAwait(false);
        ContenidoZipSesion contenido = new(ruta);
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido);
        if (sesion is null)
        {
            contenido.Dispose();
            throw new ModoDemoException(resultado.Errores.FirstOrDefault() ?? "Demo_Err_ArchivoCorrupto", "Sesion rechazada: " + string.Join(", ", resultado.Errores), 422);
        }

        try
        {
            await _demo.IniciarReproduccionAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            // Si no se puede entrar en reproduccion (por ejemplo ya hay una demo), no se deja el archivo abierto.
            contenido.Dispose();
            throw;
        }

        ReproductorSesion reproductor = new(sesion, _reloj);
        reproductor.EventoReproducido += AlReproducirEvento;
        lock (_bloqueo)
        {
            _contenidoAbierto = contenido;
            _sesionAbierta = sesion;
            _reproductor = reproductor;
        }

        return resultado;
    }

    /// <summary>Reproductor de la sesion abierta (nulo si no hay).</summary>
    public ReproductorSesion? Reproductor => _reproductor;

    /// <summary>Cierra la reproduccion y sale del modo reproduccion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CerrarReproduccionAsync(CancellationToken ct = default)
    {
        ReproductorSesion? reproductor;
        ContenidoZipSesion? contenido;
        lock (_bloqueo)
        {
            reproductor = _reproductor;
            contenido = _contenidoAbierto;
            _reproductor = null;
            _contenidoAbierto = null;
            _sesionAbierta = null;
        }

        if (reproductor is not null)
        {
            reproductor.EventoReproducido -= AlReproducirEvento;
            await reproductor.DisposeAsync().ConfigureAwait(false);
        }

        contenido?.Dispose();
        if (_estado.Modo == ModoAplicacion.Reproduccion)
        {
            await _demo.SalirAsync(true, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Estado de la grabacion y de la reproduccion.</summary>
    /// <returns>Estado para la API.</returns>
    public EstadoSesionesDto Estado()
    {
        ReproductorSesion? r = _reproductor;
        return new EstadoSesionesDto(
            Grabando,
            _grabador?.SesionActual,
            _grabador?.Eventos ?? 0,
            r?.Estado.ToString().ToLowerInvariant(),
            r?.PosicionSegundos ?? 0,
            r?.DuracionSegundos ?? 0,
            r?.Velocidad ?? 1.0,
            _autoGrabarContactos,
            _sesionAbierta?.Manifiesto.Id);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        lock (_bloqueo)
        {
            if (_enganchado)
            {
                _estado.DecodificacionGenerada -= AlDecodificar;
                _rig.EstadoCambiado -= AlCambiarRig;
                _demo.TransmisionUsuario -= AlTransmitir;
                _demo.ContactoRegistrado -= AlContacto;
                if (_publicador is not null)
                {
                    _publicador.QsoGuardado -= AlGuardarQso;
                }

                _audio.Desuscribir(_suscripcionAudio);
                _enganchado = false;
            }
        }

        await CerrarReproduccionAsync().ConfigureAwait(false);
        if (_grabador is not null)
        {
            await _grabador.DisposeAsync().ConfigureAwait(false);
        }
    }

    private ManifiestoSesion NuevoManifiesto(string nombre, EscenarioDemo? escenario) => new()
    {
        Nombre = nombre,
        Origen = _estado.EsSimulado ? "demo" : "real",
        Escenario = escenario?.Id,
        Semilla = escenario?.Semilla,
        VersionAplicacion = _ajustes.VersionAplicacion
    };

    private void Anotar(string tipo, string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return;
        }

        string limpio = texto.Length > 500 ? texto[..500] : texto;
        Registrar(tipo, new { texto = limpio });
    }

    private void Registrar(string tipo, object datos)
    {
        _ultimoMinuto.Registrar(tipo, datos);
        _alrededorContacto.Registrar(tipo, datos);
        GrabadorSesionEnDisco? g = _grabador;
        if (g?.Grabando == true)
        {
            g.Registrar(tipo, datos);
        }
    }

    private void AlDecodificar(object? remitente, MensajeDecodificado m)
    {
        Registrar(UtilidadesSesion.TipoDecodificacion, new
        {
            texto = m.Texto,
            snr = m.Snr,
            dt = m.DeltaTiempo,
            hz = m.FrecuenciaAudioHz,
            modo = m.Modo.ToString(),
            emisor = m.IndicativoEmisor,
            destinatario = m.IndicativoDestinatario,
            localizador = m.Localizador,
            dialHz = _estado.Escenario?.FrecuenciaHz
        });
    }

    private void AlDecodificarReal(object? remitente, MensajeDecodificado m)
    {
        if (!_estado.EsSimulado)
        {
            AlDecodificar(remitente, m);
        }
    }

    private void AlCambiarRig(object? remitente, EstadoRig e)
    {
        string huella = string.Create(CultureInfo.InvariantCulture, $"{e.Frecuencia.Hz}|{e.Modo}|{e.PotenciaVatios}|{e.Transmitiendo}|{e.NivelSenal}|{e.Swr}");
        if (huella == _ultimoEstadoRig)
        {
            return;
        }

        _ultimoEstadoRig = huella;
        Registrar(UtilidadesSesion.TipoEstadoRig, new { frecuenciaHz = e.Frecuencia.Hz, modo = e.Modo.ToString(), potencia = e.PotenciaVatios, transmitiendo = e.Transmitiendo, nivelS = e.NivelSenal, swr = e.Swr, alc = e.Alc, vfo = e.VfoActivo.ToString() });
    }

    private void AlTransmitir(object? remitente, (string Texto, DateTimeOffset Utc) tx) => Registrar("tx", new { texto = tx.Texto });

    private void AlContacto(object? remitente, ContactoPractica c)
    {
        Registrar(UtilidadesSesion.TipoContacto, new { indicativo = c.Indicativo, localizador = c.Localizador, inicio = c.Inicio.ToString("O", CultureInfo.InvariantCulture), snrEnviado = c.SnrEnviado, snrRecibido = c.SnrRecibido, frecuenciaHz = c.FrecuenciaHz, modo = c.Modo, practica = true });
        if (_autoGrabarContactos)
        {
            _ = GuardarAlrededorDeContactoAsync(c);
        }
    }

    private void AlGuardarQso(object? remitente, QsoGuardadoArgs a)
    {
        Qso q = a.Qso;
        int? enviado = int.TryParse(q.SenalEnviada, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int e) ? e : null;
        int? recibido = int.TryParse(q.SenalRecibida, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int r) ? r : null;
        Registrar(UtilidadesSesion.TipoContacto, new { indicativo = q.IndicativoContacto.Valor, localizador = q.LocalizadorContacto?.Valor, inicio = q.FechaHoraInicio.ToString("O", CultureInfo.InvariantCulture), snrEnviado = enviado, snrRecibido = recibido, frecuenciaHz = q.Frecuencia.Hz, modo = q.Modo.ToString(), practica = _estado.EsSimulado });
    }

    private void AlRecibirAudio(MuestraAudio muestra)
    {
        _ultimoMinuto.RegistrarAudio(muestra.Datos);
        _alrededorContacto.RegistrarAudio(muestra.Datos);
        GrabadorSesionEnDisco? g = _grabador;
        if (g?.Grabando == true && muestra.TasaDeMuestreoHz == GrabadorSesionEnDisco.TasaAudioHz)
        {
            g.RegistrarAudio(muestra.Datos);
        }
    }

    private async Task GuardarAlrededorDeContactoAsync(ContactoPractica c)
    {
        try
        {
            ManifiestoSesion manifiesto = NuevoManifiesto("Contacto con " + c.Indicativo, _estado.Escenario);
            manifiesto.Etiquetas.Add("contacto");
            await _alrededorContacto.GuardarAsync(_repositorio.Carpeta, manifiesto).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo guardar la sesion automatica del contacto.");
        }
    }

    private void AlReproducirEvento(object? remitente, EventoSesion e)
    {
        switch (e.Tipo)
        {
            case UtilidadesSesion.TipoDecodificacion:
                string texto = e.Texto("texto") ?? string.Empty;
                if (texto.Length > 0)
                {
                    ModoOperacion modo = Enum.TryParse(e.Texto("modo"), true, out ModoOperacion m) ? m : ModoOperacion.FT8;
                    double dt = e.Datos.TryGetValue("dt", out System.Text.Json.JsonElement d) && d.ValueKind == System.Text.Json.JsonValueKind.Number ? d.GetDouble() : 0;
                    _estado.PublicarDecodificacion(new MensajeDecodificado(e.Utc, (int)(e.Entero("hz") ?? 0), (int)(e.Entero("snr") ?? 0), dt, modo, texto, null, e.Texto("emisor"), e.Texto("destinatario"), e.Texto("localizador"), null));
                }

                break;
            case UtilidadesSesion.TipoEstadoRig:
                ControlRigSimulado? radio = _demo.RadioSimulada;
                if (radio is not null && e.Entero("frecuenciaHz") is long hz)
                {
                    _ = radio.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(hz));
                }

                break;
        }
    }
}
