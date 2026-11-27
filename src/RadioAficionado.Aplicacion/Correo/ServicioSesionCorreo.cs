using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Aplicacion.Correo;

/// <summary>Resultado de verificar el ejecutable de la pasarela (estados: NoExiste, NoEsperado, PrimerUso, Cambiado, Confirmado).</summary>
/// <param name="Estado">Estado como texto estable.</param>
/// <param name="Huella">SHA-256 del ejecutable.</param>
/// <param name="Version">Version mostrada por el programa, si se pidio.</param>
public sealed record VerificacionPasarela(string Estado, string Huella, string? Version);

/// <summary>Verifica el ejecutable de la pasarela contra la huella confirmada por el usuario.</summary>
public interface IVerificadorPasarela
{
    /// <summary>Verifica la ruta configurada.</summary>
    /// <param name="obtenerVersion">Si se pide la version al programa.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<VerificacionPasarela> VerificarAsync(bool obtenerVersion, CancellationToken ct);
}

/// <summary>Disponibilidad de un transporte de radio.</summary>
/// <param name="Disponible">True si puede usarse ahora.</param>
/// <param name="Causa">Codigo estable si no esta disponible.</param>
public sealed record DisponibilidadTransporte(bool Disponible, string? Causa);

/// <summary>Disponibilidad y reserva de la radio para las sesiones de packet y ARDOP (la ofrecen el enlace con el TNC y el controlador de transmision).</summary>
public interface IControlTransporteRadio
{
    /// <summary>Consulta si el transporte puede usarse.</summary>
    /// <param name="transporte">Transporte.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Disponibilidad.</returns>
    Task<DisponibilidadTransporte> ConsultarAsync(TransporteCorreo transporte, CancellationToken ct);

    /// <summary>Reserva la transmision (pausa baliza y digipeater) mientras dure la sesion.</summary>
    /// <param name="transporte">Transporte.</param>
    /// <param name="duracion">Duracion maxima.</param>
    /// <param name="ocupadoPor">Quien tiene la reserva si no se pudo.</param>
    /// <returns>Reserva a desechar al terminar, o nulo si esta ocupada.</returns>
    IDisposable? Reservar(TransporteCorreo transporte, TimeSpan duracion, out string? ocupadoPor);
}

/// <summary>Elige la pasarela real o la simulada segun el modo de demostracion.</summary>
public interface IProveedorPasarela
{
    /// <summary>Devuelve la pasarela a usar.</summary>
    /// <param name="demostracion">True si el usuario activo el modo de demostracion.</param>
    /// <returns>Pasarela.</returns>
    IPasarelaCorreo Obtener(bool demostracion);
}

/// <summary>Evento de progreso de una sesion (sin credenciales ni cuerpos).</summary>
/// <param name="Fase">Fase (<c>inicio</c>, <c>mensaje</c>, <c>fin</c>).</param>
/// <param name="Texto">Texto tecnico corto.</param>
/// <param name="Sesion">Sesion final, si <paramref name="Fase"/> es <c>fin</c>.</param>
public sealed record ProgresoSesionCorreo(string Fase, string? Texto, SesionCorreo? Sesion);

/// <summary>
/// Orquesta una sesion de correo: comprobaciones previas, credenciales, reserva de la radio, entrega de la cola, importacion de lo recibido sin duplicados,
/// bitacora y liberacion garantizada. Solo una sesion a la vez. Ninguna transmision sin que el usuario haya iniciado la sesion y aceptado el aviso legal.
/// </summary>
public sealed class ServicioSesionCorreo
{
    private readonly Func<ConfiguracionCorreo> _configuracion;
    private readonly IRepositorioCorreo _repositorio;
    private readonly ServicioBuzon _buzon;
    private readonly IAlmacenCredenciales _credenciales;
    private readonly IProveedorPasarela _proveedor;
    private readonly IVerificadorPasarela _verificador;
    private readonly IControlTransporteRadio _radio;
    private readonly Func<bool> _hayRed;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioSesionCorreo>? _logger;
    private readonly SemaphoreSlim _una = new(1, 1);
    private readonly CancellationToken _parada;
    private CancellationTokenSource? _actual;

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion vigente.</param>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="buzon">Servicio del buzon.</param>
    /// <param name="credenciales">Almacen cifrado de credenciales.</param>
    /// <param name="proveedor">Proveedor de pasarela.</param>
    /// <param name="verificador">Verificador del ejecutable.</param>
    /// <param name="radio">Control de transportes de radio.</param>
    /// <param name="hayRed">Indica si hay conexion de red (por defecto asume que si).</param>
    /// <param name="parada">Se cancela al cerrar la aplicacion: la sesion termina con ella.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro.</param>
    public ServicioSesionCorreo(
        Func<ConfiguracionCorreo> configuracion,
        IRepositorioCorreo repositorio,
        ServicioBuzon buzon,
        IAlmacenCredenciales credenciales,
        IProveedorPasarela proveedor,
        IVerificadorPasarela verificador,
        IControlTransporteRadio radio,
        Func<bool>? hayRed = null,
        CancellationToken parada = default,
        TimeProvider? reloj = null,
        ILogger<ServicioSesionCorreo>? logger = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _buzon = buzon ?? throw new ArgumentNullException(nameof(buzon));
        _credenciales = credenciales ?? throw new ArgumentNullException(nameof(credenciales));
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        _verificador = verificador ?? throw new ArgumentNullException(nameof(verificador));
        _radio = radio ?? throw new ArgumentNullException(nameof(radio));
        _hayRed = hayRed ?? (() => true);
        _parada = parada;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>Se produce con cada paso de la sesion (para el hub de progreso).</summary>
    public event Action<ProgresoSesionCorreo>? Progreso;

    /// <summary>Se produce cuando llegan mensajes nuevos (para las notificaciones).</summary>
    public event Action<IReadOnlyList<MensajeCorreo>>? MensajesNuevos;

    /// <summary>True si hay una sesion en curso.</summary>
    public bool EnCurso => _una.CurrentCount == 0;

    /// <summary>Cancela la sesion en curso (si la hay).</summary>
    public void Cancelar()
    {
        _actual?.Cancel();
    }

    /// <summary>Inicia una sesion: envia la cola, recibe lo pendiente y registra el resultado.</summary>
    /// <param name="contrasenaTemporal">Contrasena para esta sesion si el usuario eligio no guardarla (no se persiste).</param>
    /// <param name="ct">Cancelacion de la peticion.</param>
    /// <returns>La sesion registrada en la bitacora.</returns>
    /// <exception cref="ErrorCorreoException">Si una comprobacion previa impide empezar (nada se transmite; los mensajes siguen en cola).</exception>
    public async Task<SesionCorreo> IniciarAsync(string? contrasenaTemporal, CancellationToken ct = default)
    {
        if (!await _una.WaitAsync(0, ct).ConfigureAwait(false))
        {
            throw new ErrorCorreoException(CausaSesionEnCurso, "Ya hay una sesion en curso.");
        }

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct, _parada);
        _actual = cts;
        List<MensajeCorreo> cola = [];
        SesionCorreo? sesion = null;
        IDisposable? reserva = null;
        try
        {
            ConfiguracionCorreo config = _configuracion();
            bool demo = config.ModoDemostracion;
            string indicativo = config.Indicativo.Trim().ToUpperInvariant();
            if (indicativo.Length == 0)
            {
                throw new ErrorCorreoException("sin_indicativo", "Falta el indicativo de la cuenta de Winlink.");
            }

            string? contrasena = null;
            if (!demo)
            {
                contrasena = await ObtenerContrasenaAsync(config, indicativo, contrasenaTemporal, cts.Token).ConfigureAwait(false);
                await ComprobarPasarelaAsync(cts.Token).ConfigureAwait(false);
                if (config.Transporte == TransporteCorreo.Internet)
                {
                    if (!_hayRed())
                    {
                        throw new ErrorCorreoException("sin_conexion", "No hay conexion a Internet.");
                    }
                }
                else
                {
                    if (!config.AvisoLegalAceptado)
                    {
                        throw new ErrorCorreoException("aviso_legal_pendiente", "Hay que aceptar el aviso legal antes de transmitir por radio.");
                    }

                    DisponibilidadTransporte disponibilidad = await _radio.ConsultarAsync(config.Transporte, cts.Token).ConfigureAwait(false);
                    if (!disponibilidad.Disponible)
                    {
                        throw new ErrorCorreoException(disponibilidad.Causa ?? "transporte_no_disponible", "El transporte elegido no esta disponible.");
                    }

                    TimeSpan duracionReserva = TimeSpan.FromMinutes(Math.Clamp(config.TiempoMaximoSesionMinutos, 1, 120)) + TimeSpan.FromSeconds(30);
                    reserva = _radio.Reservar(config.Transporte, duracionReserva, out string? ocupadoPor);
                    if (reserva is null)
                    {
                        throw new ErrorCorreoException("radio_ocupada", "La transmision esta reservada por otra funcion.", ocupadoPor);
                    }
                }
            }

            IReadOnlyList<MensajeCorreo> pendientes = await _repositorio.ObtenerColaAsync(cts.Token).ConfigureAwait(false);
            cola = pendientes.ToList();
            sesion = new SesionCorreo
            {
                Inicio = _reloj.GetUtcNow(),
                Transporte = config.Transporte,
                Destino = demo ? "demo" : (string.IsNullOrWhiteSpace(config.Destino) ? config.Transporte.ToString() : config.Destino.Trim()),
                Resultado = ResultadoSesionCorreo.Fallida,
                Causa = CausaSesionEnCurso
            };
            await _repositorio.GuardarSesionAsync(sesion, cts.Token).ConfigureAwait(false);
            Emitir(new ProgresoSesionCorreo("inicio", cola.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), null));

            foreach (MensajeCorreo mensaje in cola)
            {
                await _repositorio.MoverAsync(mensaje.Id, CarpetaCorreo.Salida, EstadoMensajeCorreo.Enviando, null, sesion.Id, CancellationToken.None).ConfigureAwait(false);
            }

            IPasarelaCorreo pasarela = _proveedor.Obtener(demo);
            TimeSpan maximo = TimeSpan.FromMinutes(Math.Clamp(config.TiempoMaximoSesionMinutos, 1, 120));
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            limite.CancelAfter(maximo + TimeSpan.FromSeconds(15));
            ResultadoPasarela resultado;
            try
            {
                resultado = await pasarela.EjecutarSesionAsync(
                    new SolicitudSesionPasarela(config.Transporte, indicativo, contrasena, cola, maximo, config.Destino),
                    new Progress<string>(texto => Emitir(new ProgresoSesionCorreo("mensaje", texto, null))),
                    limite.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                string causaCancel = cts.IsCancellationRequested ? "cancelada" : "tiempo_agotado";
                resultado = new ResultadoPasarela(causaCancel, [], [], 0, 0, null);
            }

            await CerrarAsync(sesion, cola, resultado).ConfigureAwait(false);
            return sesion;
        }
        finally
        {
            // Liberacion garantizada: lo que siga "enviando" vuelve a la cola, la reserva se libera y el semaforo se suelta.
            if (sesion is not null)
            {
                await _repositorio.RestablecerEnviandoAsync(CancellationToken.None).ConfigureAwait(false);
            }

            reserva?.Dispose();
            _actual = null;
            _una.Release();
        }
    }

    private const string CausaSesionEnCurso = "sesion_en_curso";

    private async Task CerrarAsync(SesionCorreo sesion, List<MensajeCorreo> cola, ResultadoPasarela resultado)
    {
        HashSet<string> entregados = resultado.Entregados.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int enviados = 0;
        foreach (MensajeCorreo mensaje in cola)
        {
            if (mensaje.Mid is not null && entregados.Contains(mensaje.Mid))
            {
                await _repositorio.MoverAsync(mensaje.Id, CarpetaCorreo.Enviados, EstadoMensajeCorreo.Enviado, null, sesion.Id, CancellationToken.None).ConfigureAwait(false);
                enviados++;
            }
            else
            {
                // No entregado: sigue en la cola, no se pierde.
                await _repositorio.MoverAsync(mensaje.Id, CarpetaCorreo.Salida, EstadoMensajeCorreo.EnCola, null, sesion.Id, CancellationToken.None).ConfigureAwait(false);
            }
        }

        IReadOnlyList<MensajeCorreo> nuevos = await _buzon.ImportarRecibidosAsync(resultado.Recibidos, sesion.Id, CarpetaCorreo.Entrada, CancellationToken.None).ConfigureAwait(false);

        sesion.Fin = _reloj.GetUtcNow();
        sesion.Enviados = enviados;
        sesion.Recibidos = nuevos.Count;
        sesion.BytesEnviados = resultado.BytesEnviados;
        sesion.BytesRecibidos = resultado.BytesRecibidos;
        sesion.Causa = resultado.Causa;
        sesion.Resumen = resultado.Detalle;
        sesion.Resultado = resultado.Causa == ResultadoPasarela.SinFallo
            ? ResultadoSesionCorreo.Correcta
            : (enviados + nuevos.Count > 0 ? ResultadoSesionCorreo.Parcial : ResultadoSesionCorreo.Fallida);
        await _repositorio.GuardarSesionAsync(sesion, CancellationToken.None).ConfigureAwait(false);

        _logger?.LogInformation("Sesion de correo terminada: {Resultado}, causa {Causa}, enviados {Enviados}, recibidos {Recibidos}.", sesion.Resultado, sesion.Causa, enviados, nuevos.Count);
        Emitir(new ProgresoSesionCorreo("fin", resultado.Causa, sesion));
        if (nuevos.Count > 0)
        {
            MensajesNuevos?.Invoke(nuevos);
        }
    }

    private async Task<string?> ObtenerContrasenaAsync(ConfiguracionCorreo config, string indicativo, string? temporal, CancellationToken ct)
    {
        string? contrasena = config.GuardarContrasena
            ? await _credenciales.ObtenerAsync(ServicioExterno.Winlink, indicativo, "password", ct).ConfigureAwait(false)
            : temporal;
        // IsNullOrEmpty intencionado: una contrasena o secreto puede ser legitimamente solo espacios; se rechaza solo la cadena vacia.
        if (string.IsNullOrEmpty(contrasena))
        {
            throw new ErrorCorreoException("falta_contrasena", "Falta la contrasena de Winlink.");
        }

        return contrasena;
    }

    private async Task ComprobarPasarelaAsync(CancellationToken ct)
    {
        VerificacionPasarela verificacion = await _verificador.VerificarAsync(obtenerVersion: false, ct).ConfigureAwait(false);
        switch (verificacion.Estado)
        {
            case "NoExiste":
                throw new ErrorCorreoException("pasarela_ausente", "La pasarela no esta instalada o la ruta no existe.");
            case "NoEsperado":
                throw new ErrorCorreoException("pasarela_no_esperada", "La ruta no es el ejecutable esperado de la pasarela.");
            case "PrimerUso":
            case "Cambiado":
                throw new ErrorCorreoException("huella_cambiada", "El ejecutable de la pasarela debe confirmarse antes de usarlo.", verificacion.Estado);
        }
    }

    private void Emitir(ProgresoSesionCorreo evento)
    {
        try
        {
            Progreso?.Invoke(evento);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogDebug("Un suscriptor del progreso fallo: {Motivo}", ex.Message);
        }
    }
}
