using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.EstacionCompartida;

/// <summary>Registro en DI de la estacion compartida en el Servicio (la estacion de casa es la autoridad de seguridad).</summary>
public static class ConfiguracionEstacionServicio
{
    /// <summary>
    /// Registra la politica local firmada, los contadores, el arbitro de turnos, la guardia de terceros, el vigilante y el enlace con el relay.
    /// Debe llamarse DESPUES de <c>AgregarControlRigServicio</c> (usa el coordinador de PTT y la auditoria remota).
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c>).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarEstacionCompartidaServicio(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } c
            ? c
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

        servicios.TryAddSingleton(TimeProvider.System);
        servicios.AddSingleton(sp => new PoliticaEstacionLocal(
            Path.Combine(carpeta, "estacion-compartida.json"),
            Path.Combine(carpeta, "estacion-compartida.clave"),
            sp.GetService<PropietarioEstacion>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<PoliticaEstacionLocal>>()));
        servicios.AddSingleton(sp => new ContadoresCuotaEstacion(Path.Combine(carpeta, "contadores-estacion.json"), sp.GetService<TimeProvider>()));
        servicios.AddSingleton(_ => new ColaEventosEstacion(Path.Combine(carpeta, "eventos-estacion-pendientes.jsonl")));
        servicios.AddSingleton<IRegistroActividadEstacion>(sp => sp.GetRequiredService<ColaEventosEstacion>());
        servicios.AddSingleton<IElegibilidadTurno>(sp => new ElegibilidadTurnoEstacion(sp.GetRequiredService<PoliticaEstacionLocal>(), sp.GetRequiredService<ContadoresCuotaEstacion>()));
        servicios.AddSingleton(sp => new CalculadorLimitesEfectivos(sp.GetRequiredService<IServicioCompliance>()));
        servicios.AddSingleton(sp =>
        {
            ICoordinadorPtt coordinador = sp.GetRequiredService<ICoordinadorPtt>();
            PoliticaEstacionLocal politica = sp.GetRequiredService<PoliticaEstacionLocal>();
            PropietarioEstacion propietario = sp.GetRequiredService<PropietarioEstacion>();
            return new ArbitroTurnosEstacion(
                () => propietario.UsuarioId,
                sp.GetRequiredService<IElegibilidadTurno>(),
                (actor, ct) => coordinador.LiberarAsync(GuardiaTerceros.ClientePtt(actor), forzar: true, ct),
                () =>
                {
                    PoliticaEstacionDto? p = politica.Politica;
                    return (TimeSpan.FromSeconds(p?.TurnoMaximoSegundos ?? 600), TimeSpan.FromSeconds(p?.InactividadMaximaSegundos ?? 60));
                },
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<ArbitroTurnosEstacion>>());
        });
        servicios.AddSingleton<IArbitroTurnos>(sp => sp.GetRequiredService<ArbitroTurnosEstacion>());
        servicios.AddSingleton(sp => new GuardiaTerceros(
            sp.GetRequiredService<PoliticaEstacionLocal>(),
            sp.GetRequiredService<ArbitroTurnosEstacion>(),
            sp.GetRequiredService<IElegibilidadTurno>(),
            sp.GetRequiredService<ContadoresCuotaEstacion>(),
            sp.GetRequiredService<CalculadorLimitesEfectivos>(),
            ObtenerEstadoRadio(sp),
            sp.GetRequiredService<LimitadorComandosRemotos>(),
            sp.GetRequiredService<IAuditoriaRemota>(),
            sp.GetRequiredService<IRegistroActividadEstacion>(),
            sp.GetRequiredService<ICoordinadorPtt>(),
            () => sp.GetRequiredService<PropietarioEstacion>().UsuarioId,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<GuardiaTerceros>>()));
        servicios.AddSingleton<IGuardiaTerceros>(sp => sp.GetRequiredService<GuardiaTerceros>());
        servicios.TryAddSingleton<IFabricaParesWebRtc, FabricaParesSipSorcery>();
        servicios.AddSingleton(sp =>
        {
            PoliticaEstacionLocal politica = sp.GetRequiredService<PoliticaEstacionLocal>();
            ArbitroTurnosEstacion arbitro = sp.GetRequiredService<ArbitroTurnosEstacion>();
            GestorParesWebRtc gestor = new(
                sp.GetRequiredService<IFabricaParesWebRtc>(),
                () => politica.Politica?.MaxOyentesAudio ?? 3,
                actor => arbitro.EsTitular(actor) && (politica.ObtenerMiembro(actor)?.Permisos.Contains(PermisoEstacion.EnviarAudio) ?? false),
                sp.GetService<ILogger<GestorParesWebRtc>>());
            sp.GetRequiredService<GuardiaTerceros>().Pares = gestor;
            return gestor;
        });
        servicios.AddSingleton(sp => new VigilanteEstacion(
            sp.GetRequiredService<ArbitroTurnosEstacion>(),
            sp.GetRequiredService<GuardiaTerceros>(),
            sp.GetRequiredService<PoliticaEstacionLocal>(),
            sp.GetRequiredService<ContadoresCuotaEstacion>(),
            sp.GetRequiredService<ICoordinadorPtt>(),
            sp.GetRequiredService<IRegistroActividadEstacion>(),
            sp.GetRequiredService<ColaEventosEstacion>(),
            ObtenerEstadoRadio(sp),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<VigilanteEstacion>>()));
        servicios.AddHostedService(sp => sp.GetRequiredService<VigilanteEstacion>());
        servicios.AddHostedService(sp => new EnlaceEstacionRelay(
            sp.GetRequiredService<PoliticaEstacionLocal>(),
            sp.GetRequiredService<ArbitroTurnosEstacion>(),
            sp.GetRequiredService<VigilanteEstacion>(),
            sp.GetRequiredService<ContadoresCuotaEstacion>(),
            sp.GetRequiredService<ColaEventosEstacion>(),
            sp.GetRequiredService<ICoordinadorPtt>(),
            sp.GetRequiredService<PropietarioEstacion>(),
            sp.GetRequiredService<GestorParesWebRtc>(),
            sp.GetService<ClienteRelaySignalR>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<EnlaceEstacionRelay>>()));
        return servicios;
    }

    private static Func<EstadoRadioActual?> ObtenerEstadoRadio(IServiceProvider sp)
    {
        return () =>
        {
            ServicioEstadoOperacion? estado = sp.GetService<ServicioEstadoOperacion>();
            if (estado is null)
            {
                return null;
            }

            Dtos.EstadoRigDto dto = estado.ObtenerEstadoActual();
            return new EstadoRadioActual(dto.FrecuenciaHz, dto.Modo, dto.PotenciaVatios, dto.Swr, dto.Transmitiendo);
        };
    }
}

/// <summary>
/// Enlaza la estacion compartida con el resto del Servicio y con el relay: anota los cambios de turno y las transmisiones en el registro,
/// da al propietario prioridad sobre un tercero cuando toma el PTT en local y comunica a la web lo que ocurre en casa (aprobaciones locales,
/// corte local, avisos y estado del turno).
/// </summary>
public sealed class EnlaceEstacionRelay : IHostedService, IDisposable
{
    private readonly PoliticaEstacionLocal _politica;
    private readonly ArbitroTurnosEstacion _arbitro;
    private readonly VigilanteEstacion _vigilante;
    private readonly ContadoresCuotaEstacion _contadores;
    private readonly ColaEventosEstacion _cola;
    private readonly ICoordinadorPtt _coordinador;
    private readonly PropietarioEstacion _propietario;
    private readonly GestorParesWebRtc _pares;
    private readonly ClienteRelaySignalR? _relay;
    private readonly TimeProvider _reloj;
    private readonly ILogger<EnlaceEstacionRelay>? _logger;
    private CancellationTokenSource? _cts;
    private Task? _bucle;

    /// <summary>Crea el enlace.</summary>
    /// <param name="politica">Politica local.</param>
    /// <param name="arbitro">Arbitro.</param>
    /// <param name="vigilante">Vigilante.</param>
    /// <param name="contadores">Contadores.</param>
    /// <param name="cola">Cola de eventos.</param>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="propietario">Propietario de la estacion.</param>
    /// <param name="pares">Gestor de pares WebRTC.</param>
    /// <param name="relay">Cliente del relay (null si no hay conexion remota).</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro tecnico.</param>
    public EnlaceEstacionRelay(
        PoliticaEstacionLocal politica,
        ArbitroTurnosEstacion arbitro,
        VigilanteEstacion vigilante,
        ContadoresCuotaEstacion contadores,
        ColaEventosEstacion cola,
        ICoordinadorPtt coordinador,
        PropietarioEstacion propietario,
        GestorParesWebRtc pares,
        ClienteRelaySignalR? relay,
        TimeProvider? reloj = null,
        ILogger<EnlaceEstacionRelay>? logger = null)
    {
        _politica = politica;
        _arbitro = arbitro;
        _vigilante = vigilante;
        _contadores = contadores;
        _cola = cola;
        _coordinador = coordinador;
        _propietario = propietario;
        _pares = pares;
        _relay = relay;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _arbitro.TurnoCambiado += AlCambiarElTurno;
        _coordinador.PttLiberado += AlLiberarseElPtt;
        _vigilante.AvisoEmitido += AlEmitirseUnAviso;
        _politica.AprobadoLocalmente += (_, usuario) => _ = EnviarAsync("ReportarAprobacionLocal", usuario);
        _politica.CorteLocalCambiado += (_, activo) => _ = EnviarAsync("ReportarCorteLocal", activo);
        if (_coordinador is CoordinadorPtt concreto)
        {
            // Prioridad absoluta del propietario: cuando el PTT lo pide el PC de casa (o una aplicacion local por el proxy) y un tercero tiene el
            // turno, el tercero lo pierde antes de que el propietario transmita.
            concreto.AntesDeActivar = async (cliente, ct) =>
            {
                bool esPropietario = cliente.StartsWith("local:", StringComparison.Ordinal) || cliente.StartsWith("proxy:", StringComparison.Ordinal) || cliente == "interno";
                if (esPropietario && _arbitro.HayTerceros)
                {
                    await _arbitro.PropietarioTomaLaRadioAsync(ct).ConfigureAwait(false);
                }
            };
        }

        _politica.Cambiada += AlCambiarLaPolitica;
        _pares.RespuestaSdpGenerada += (actor, conexion, sdp) => _ = EnviarAsync("ReportarSenalizacionEstacion", new SenalizacionEstacionDto(actor, conexion, new SenalizacionWebRtc(TipoSenalizacion.Respuesta, sdp, null, null, null)));
        _pares.CandidatoIceGenerado += (actor, conexion, c) => _ = EnviarAsync("ReportarSenalizacionEstacion", new SenalizacionEstacionDto(actor, conexion, new SenalizacionWebRtc(TipoSenalizacion.CandidatoIce, null, c.Candidato, c.SdpMid, c.IndiceLinea)));
        _relay?.AgregarRegistrador(conexion => conexion.On<SenalizacionEstacionDto>("RecibirSenalizacionEstacion", async dto => await ProcesarSenalizacionAsync(dto).ConfigureAwait(false)));
        if (_relay is not null)
        {
            _cola.Enviador = async lote => _relay.EstaConectado && await EnviarConfirmadoAsync("ReportarEventosEstacion", lote).ConfigureAwait(false);
        }

        _cts = new CancellationTokenSource();
        _bucle = BuclePeriodicoAsync(_cts.Token);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _arbitro.TurnoCambiado -= AlCambiarElTurno;
        _coordinador.PttLiberado -= AlLiberarseElPtt;
        _vigilante.AvisoEmitido -= AlEmitirseUnAviso;
        _cts?.Cancel();
        if (_bucle is not null)
        {
            try
            {
                await _bucle.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Parada ordenada.
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _cts?.Dispose();

    private async Task BuclePeriodicoAsync(CancellationToken ct)
    {
        using PeriodicTimer t = new(TimeSpan.FromSeconds(2));
        while (await t.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            if (_relay is null || !_relay.EstaConectado)
            {
                continue;
            }

            try
            {
                // Lo ocurrido en casa sin internet (aprobaciones y corte local) se comunica a la web al recuperar la conexion.
                (IReadOnlyList<string> aprobaciones, bool? corte) = _politica.PendienteDeSincronizar();
                foreach (string usuario in aprobaciones)
                {
                    await EnviarAsync("ReportarAprobacionLocal", usuario).ConfigureAwait(false);
                }

                if (corte is { } c)
                {
                    await EnviarAsync("ReportarCorteLocal", c).ConfigureAwait(false);
                }

                if (aprobaciones.Count > 0 || corte is not null)
                {
                    _politica.ConfirmarSincronizacion(aprobaciones, corte is not null);
                }

                await EnviarAsync("ReportarEstadoEstacion", ConstruirEstado()).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogDebug(ex, "No se pudo sincronizar la estacion compartida con la web");
            }
        }
    }

    /// <summary>Procesa la senalizacion WebRTC de una persona: solo el propietario o un miembro activo con permiso de escuchar audio, con tope de oyentes.</summary>
    /// <param name="dto">Senalizacion (el actor lo fija la web a partir de la sesion).</param>
    /// <returns>Tarea.</returns>
    public async Task ProcesarSenalizacionAsync(SenalizacionEstacionDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (string.IsNullOrWhiteSpace(dto.ActorId) || string.IsNullOrWhiteSpace(dto.ConexionId) || dto.Senal is null)
        {
            return;
        }

        bool esPropietario = string.Equals(dto.ActorId, _propietario.UsuarioId, StringComparison.Ordinal);
        if (!esPropietario)
        {
            MiembroEfectivo? m = _politica.ObtenerMiembro(dto.ActorId);
            if (!_politica.Disponible || m is null || !m.Permisos.Contains(PermisoEstacion.EscucharAudio))
            {
                _logger?.LogWarning("Senalizacion WebRTC rechazada: la persona no esta autorizada a escuchar");
                return;
            }
        }

        switch (dto.Senal.Tipo)
        {
            case TipoSenalizacion.Oferta:
            {
                ResultadoPar r = await _pares.AbrirAsync(dto.ActorId, dto.ConexionId, dto.Senal.Sdp ?? string.Empty, esPropietario).ConfigureAwait(false);
                if (!r.Exito)
                {
                    await EnviarAsync("ReportarAvisoEstacion", new AvisoEstacionDto(dto.ActorId, r.Codigo, null)).ConfigureAwait(false);
                }

                break;
            }

            case TipoSenalizacion.CandidatoIce:
                await _pares.ProcesarCandidatoAsync(dto.ActorId, dto.ConexionId, dto.Senal.CandidatoIce ?? string.Empty, dto.Senal.SdpMid, dto.Senal.IndiceLineaSdp).ConfigureAwait(false);
                break;
        }
    }

    private void AlCambiarLaPolitica(object? remitente, EventArgs e)
    {
        _ = CerrarParesNoAutorizadosAsync();
    }

    private async Task CerrarParesNoAutorizadosAsync()
    {
        try
        {
            if (!_politica.Disponible)
            {
                await _pares.CerrarInvitadosAsync().ConfigureAwait(false);
                return;
            }

            foreach (string actor in _pares.ActoresInvitados())
            {
                MiembroEfectivo? m = _politica.ObtenerMiembro(actor);
                if (m is null || !m.Permisos.Contains(PermisoEstacion.EscucharAudio))
                {
                    await _pares.CerrarDePersonaAsync(actor).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "No se pudieron cerrar los pares WebRTC no autorizados");
        }
    }

    private EstadoEstacionDto ConstruirEstado()
    {
        EstadoTurno e = _arbitro.Estado;
        DateTimeOffset ahora = _reloj.GetUtcNow();
        return new EstadoEstacionDto(e.Titular, e.Cola, e.Suspendido, e.TurnoCaducaEn, _politica.CorteActivo, _politica.PropietarioPresente(ahora), _politica.ModoEstricto, []);
    }

    private void AlCambiarElTurno(object? remitente, CambioTurno cambio)
    {
        _vigilante.AlCambiarElTurno(cambio);
        if (_politica.Politica is not { } p)
        {
            return;
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        if (cambio.Concedido)
        {
            _ = _cola.AnotarAsync(p.EstacionId, new EventoActividad(TipoEventoEstacion.TurnoConcedido, cambio.ActorId, ahora));
            _ = EnviarAsync("ReportarAvisoEstacion", new AvisoEstacionDto(cambio.ActorId, "turno_concedido", null));
        }
        else
        {
            TipoEventoEstacion tipo = cambio.Motivo == MotivoFinTurno.PropietarioTomaRadio ? TipoEventoEstacion.TurnoSuspendido : TipoEventoEstacion.TurnoTerminado;
            _ = _cola.AnotarAsync(p.EstacionId, new EventoActividad(tipo, cambio.ActorId, ahora, DuracionS: (int)cambio.Duracion.TotalSeconds, Detalle: new Dictionary<string, string> { ["motivo"] = cambio.Motivo?.ToString() ?? string.Empty }));
            string codigo = cambio.Motivo == MotivoFinTurno.PropietarioTomaRadio ? "propietario_toma_radio" : "turno_terminado";
            _ = EnviarAsync("ReportarAvisoEstacion", new AvisoEstacionDto(cambio.ActorId, codigo, new Dictionary<string, string> { ["motivo"] = cambio.Motivo?.ToString() ?? string.Empty }));
            if (cambio.Motivo == MotivoFinTurno.PropietarioTomaRadio)
            {
                _ = _cola.AnotarAsync(p.EstacionId, new EventoActividad(TipoEventoEstacion.PropietarioTomaRadio, p.PropietarioId, ahora));
            }
        }

        _ = EnviarAsync("ReportarEstadoEstacion", ConstruirEstado());
    }

    private void AlLiberarseElPtt(object? remitente, LiberacionPtt liberacion)
    {
        if (!liberacion.Cliente.StartsWith("web:", StringComparison.Ordinal) || _politica.Politica is not { } p)
        {
            return;
        }

        string actor = liberacion.Cliente["web:".Length..];
        if (string.Equals(actor, p.PropietarioId, StringComparison.Ordinal))
        {
            return;
        }

        _contadores.FinalizarTransmision(actor, _politica.Zona);
        _ = _cola.AnotarAsync(p.EstacionId, new EventoActividad(TipoEventoEstacion.TransmisionFin, actor, _reloj.GetUtcNow(), DuracionS: (int)liberacion.Duracion.TotalSeconds, Detalle: new Dictionary<string, string> { ["motivo"] = liberacion.Motivo.ToString() }));
    }

    private void AlEmitirseUnAviso(object? remitente, AvisoEstacionDto aviso) => _ = EnviarAsync("ReportarAvisoEstacion", aviso);

    private async Task EnviarAsync<T>(string metodo, T datos)
    {
        if (_relay is null || !_relay.EstaConectado)
        {
            return;
        }

        try
        {
            await _relay.InvocarAsync(metodo, datos).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            _logger?.LogDebug(ex, "No se pudo enviar {Metodo} a la web", metodo);
        }
    }

    private async Task<bool> EnviarConfirmadoAsync<T>(string metodo, T datos)
    {
        try
        {
            await _relay!.InvocarAsync(metodo, datos).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
