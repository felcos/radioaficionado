using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Seguridad;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Hubs;

/// <summary>
/// Hub de SignalR para control del rig.
/// Permite conectar/desconectar, cambiar frecuencia, modo, banda, PTT y VFO.
/// </summary>
public sealed class HubRig : Hub<IClienteHubRig>
{
    private readonly ServicioEstadoOperacion _estado;
    private readonly IValidadorCredencialLocal? _validadorCredencial;

    /// <summary>
    /// Crea el hub de rig.
    /// </summary>
    /// <param name="estado">Estado de operacion del Servicio.</param>
    /// <param name="validadorCredencial">Validador del token de sesion local (sin el, la aprobacion de perfiles se rechaza siempre).</param>
    public HubRig(ServicioEstadoOperacion estado, IValidadorCredencialLocal? validadorCredencial = null)
    {
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _validadorCredencial = validadorCredencial;
    }

    /// <summary>Conecta al radio con la configuracion proporcionada.</summary>
    public async Task ConectarRig(ConfiguracionConexionDto config)
    {
        await _estado.ConectarAsync(config);
        await Clients.All.RecibirConexionCambiada(_estado.Conectado, _estado.EstadoConexionDetalle);
        await Clients.All.RecibirEstadoRig(_estado.ObtenerEstadoActual());
    }

    /// <summary>Desconecta del radio.</summary>
    public async Task DesconectarRig()
    {
        await _estado.DesconectarAsync();
        await Clients.All.RecibirConexionCambiada(false, "Desconectado");
    }

    /// <summary>Cambia la frecuencia del radio.</summary>
    public async Task CambiarFrecuencia(long frecuenciaHz)
    {
        await _estado.CambiarFrecuenciaAsync(frecuenciaHz);
    }

    /// <summary>Cambia el modo de operacion.</summary>
    public async Task CambiarModo(string modo)
    {
        await _estado.CambiarModoAsync(modo);
    }

    /// <summary>Cambia la banda.</summary>
    public async Task CambiarBanda(string banda)
    {
        await _estado.CambiarBandaAsync(banda);
    }

    /// <summary>
    /// Activa o desactiva el PTT. Pasa por el arbitro de PTT con esta conexion como cliente: si otro cliente (web, movil o
    /// aplicacion local) mantiene el PTT, se rechaza con una explicacion; el limite de 180 s vale tambien aqui.
    /// </summary>
    public async Task CambiarPtt(bool activar)
    {
        RespuestaPtt respuesta = await _estado.CambiarPttAsync(activar, ClienteLocal);
        if (!respuesta.Exito)
        {
            throw new HubException(respuesta.Motivo);
        }
    }

    private string ClienteLocal => "local:" + Context.ConnectionId;

    /// <summary>Cambia el VFO activo.</summary>
    public async Task CambiarVfo()
    {
        await _estado.CambiarVfoAsync();
    }

    /// <summary>Obtiene los puertos serie disponibles.</summary>
    public IReadOnlyList<string> ObtenerPuertos()
    {
        return _estado.ObtenerPuertosDisponibles();
    }

    /// <summary>Obtiene los dispositivos de audio disponibles.</summary>
    public async Task<IReadOnlyList<DispositivoAudioDto>> ObtenerDispositivosAudio()
    {
        IReadOnlyList<DispositivoAudio> dispositivos = await _estado.ObtenerDispositivosAudioAsync();
        List<DispositivoAudioDto> resultado = new(dispositivos.Count);
        foreach (DispositivoAudio dispositivo in dispositivos)
        {
            resultado.Add(new DispositivoAudioDto(
                dispositivo.Id,
                dispositivo.Nombre,
                dispositivo.EsEntrada,
                dispositivo.EsSalida));
        }
        return resultado;
    }

    /// <summary>Obtiene el estado actual del rig.</summary>
    public EstadoRigDto ObtenerEstado()
    {
        return _estado.ObtenerEstadoActual();
    }

    // ================================================================
    // PERFILES DE RADIO, CATALOGO, PRUEBAS Y DIAGNOSTICO (PRP control de radio, Fases 1 a 3)
    // ================================================================

    private ServicioConexionRig Conexion => _estado.Conexion
        ?? throw new HubException("El control de radio por perfiles no esta disponible.");

    /// <summary>Devuelve el catalogo de radios (motor, ultima copia valida o los 41 modelos del respaldo).</summary>
    public async Task<CatalogoRadiosDto> ObtenerCatalogoRadios(bool forzar = false)
    {
        return CatalogoRadiosDto.Desde(await Conexion.ObtenerCatalogoAsync(forzar, Context.ConnectionAborted));
    }

    /// <summary>Lista los puertos serie con el nombre del dispositivo cuando el sistema lo conoce.</summary>
    public async Task<IReadOnlyList<PuertoDisponible>> ListarPuertos()
    {
        return await Conexion.ListarPuertosAsync(Context.ConnectionAborted);
    }

    /// <summary>Propone un perfil para un modelo con los valores derivados de sus capacidades.</summary>
    public async Task<PerfilRadio?> ProponerPerfil(int idHamlib, string nombre, string? modeloNativo = null)
    {
        return await Conexion.ProponerPerfilAsync(idHamlib, nombre, modeloNativo, Context.ConnectionAborted);
    }

    /// <summary>Lista los perfiles guardados.</summary>
    public async Task<IReadOnlyList<PerfilRadio>> ListarPerfiles()
    {
        return await Conexion.Perfiles.ListarAsync(Context.ConnectionAborted);
    }

    /// <summary>Valida y guarda un perfil (nuevo o editado) creado en el PC de casa.</summary>
    public async Task<ResultadoGuardadoPerfilDto> GuardarPerfil(PerfilRadio perfil)
    {
        ExigirOrigenLocal();
        ResultadoGuardadoPerfil resultado = await Conexion.GuardarPerfilAsync(perfil, esLocal: true, Context.ConnectionAborted);
        return new ResultadoGuardadoPerfilDto(resultado.Exito, resultado.Perfil, resultado.Errores, resultado.NombreDuplicado);
    }

    /// <summary>Elimina un perfil; siempre pide confirmacion y, si es el activo, desconecta el radio antes.</summary>
    public async Task<string> EliminarPerfil(Guid id, bool confirmado)
    {
        ExigirOrigenLocal();
        ResultadoOperacionPerfil resultado = await Conexion.EliminarPerfilAsync(id, confirmado, Context.ConnectionAborted);
        return resultado.ToString();
    }

    /// <summary>
    /// Aprueba un perfil pendiente. Solo desde el PC de casa: conexion de loopback Y token de sesion local con el permiso
    /// <c>control</c> (el token solo lo recibe la pagina que sirve este mismo Servicio).
    /// </summary>
    public async Task<string> AprobarPerfil(Guid id, string? tokenSesion = null)
    {
        ExigirOrigenLocal();
        ExigirTokenLocal(tokenSesion);
        ResultadoOperacionPerfil resultado = await Conexion.AprobarPerfilAsync(id, Context.ConnectionAborted);
        return resultado.ToString();
    }

    /// <summary>Activa un perfil: cierra la conexion anterior y abre la nueva.</summary>
    public async Task<ResultadoActivacionDto> ActivarPerfil(Guid id, bool confirmado = false)
    {
        ExigirOrigenLocal();
        ResultadoActivacionRig resultado = await _estado.ActivarPerfilAsync(id, confirmado);
        await Clients.All.RecibirConexionCambiada(_estado.Conectado, _estado.EstadoConexionDetalle);
        await Clients.All.RecibirEstadoRig(_estado.ObtenerEstadoActual());
        return ConvertirActivacion(resultado);
    }

    /// <summary>Cambia al control directo (respaldo) con el perfil activo.</summary>
    public async Task<ResultadoActivacionDto> ActivarRespaldo()
    {
        ExigirOrigenLocal();
        ResultadoActivacionRig resultado = await _estado.ActivarRespaldoAsync();
        await Clients.All.RecibirConexionCambiada(_estado.Conectado, _estado.EstadoConexionDetalle);
        return ConvertirActivacion(resultado);
    }

    /// <summary>Prueba el CAT del perfil: lee la frecuencia y devuelve exito o el motivo en menos de 5 s.</summary>
    public async Task<ResultadoPruebaCat> ProbarCat(PerfilRadio perfil)
    {
        ExigirOrigenLocal();
        return await Conexion.ProbarCatAsync(perfil, Context.ConnectionAborted);
    }

    /// <summary>
    /// Prueba el PTT del perfil: transmite como maximo 2 s y libera siempre. Como transmite de verdad, exige conexion de loopback Y el token de
    /// sesion local (el hub local no tiene autenticacion propia).
    /// </summary>
    public async Task<ResultadoPruebaPtt> ProbarPtt(PerfilRadio perfil, int duracionMs = 500, string? tokenSesion = null)
    {
        ExigirOrigenLocal();
        ExigirTokenLocal(tokenSesion);
        return await Conexion.ProbarPttAsync(perfil, duracionMs, Context.ConnectionAborted);
    }

    /// <summary>Exporta los perfiles como JSON, sin puertos ni credenciales.</summary>
    public async Task<string> ExportarPerfiles()
    {
        return await Conexion.ExportarPerfilesAsync(Context.ConnectionAborted);
    }

    /// <summary>Importa perfiles desde JSON: quedan pendientes de aprobacion y sin puerto.</summary>
    public async Task<ResultadoImportacionDto> ImportarPerfiles(string json)
    {
        ExigirOrigenLocal();
        (IReadOnlyList<PerfilRadio> guardados, IReadOnlyList<string> avisos, MensajeRig mensaje) =
            await Conexion.ImportarPerfilesAsync(json, Context.ConnectionAborted);
        return new ResultadoImportacionDto(guardados.Count, avisos, mensaje.Codigo, mensaje.Texto);
    }

    /// <summary>Devuelve los ultimos intercambios con el radio (diagnostico de CAT en vivo).</summary>
    public IReadOnlyList<IntercambioCat> ObtenerDiagnosticoCat(int maximo = 100)
    {
        return Conexion.Diagnostico.Obtener(maximo);
    }

    /// <summary>Devuelve el diagnostico de CAT como texto copiable.</summary>
    public string ObtenerDiagnosticoCatTexto(int maximo = 200)
    {
        return Conexion.Diagnostico.ComoTexto(maximo);
    }

    /// <summary>Devuelve el estado del control de radio (conexion, motor, modo respaldo).</summary>
    public EstadoControlRigDto ObtenerEstadoControlRig()
    {
        ServicioConexionRig c = Conexion;
        return new EstadoControlRigDto(
            c.Estado.ToString(), c.Conectado, c.ModoRespaldo, c.EstadoMotor.ToString(), c.RespaldoDisponible,
            c.PerfilActivo?.Id, c.Detalle.Codigo, c.Detalle.Texto);
    }

    private static ResultadoActivacionDto ConvertirActivacion(ResultadoActivacionRig resultado)
    {
        return new ResultadoActivacionDto(resultado.Exito, resultado.Resultado.ToString(), resultado.Mensaje.Codigo, resultado.Mensaje.Texto, resultado.ModoRespaldo);
    }

    private void ExigirTokenLocal(string? tokenSesion)
    {
        if (_validadorCredencial is null || !_validadorCredencial.Validar(tokenSesion, ServicioTokenSesionLocal.PermisoControl))
        {
            throw new HubException("No autorizado: falta el token de sesion local.");
        }
    }

    /// <summary>
    /// Las ordenes que cambian la configuracion del radio solo se aceptan desde este mismo equipo (loopback).
    /// La aprobacion de perfiles exige ademas el token de sesion local (<see cref="ExigirTokenLocal"/>).
    /// </summary>
    private void ExigirOrigenLocal()
    {
        System.Net.IPAddress? direccion = Context.GetHttpContext()?.Connection.RemoteIpAddress;
        if (direccion is not null && !System.Net.IPAddress.IsLoopback(direccion))
        {
            throw new HubException("No autorizado: esta orden solo se acepta desde el propio equipo.");
        }
    }

    /// <summary>Si la conexion que cae mantenia el PTT, se libera.</summary>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await _estado.ClienteLocalDesconectadoAsync(ClienteLocal);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Envia estado inicial al conectar el cliente SignalR.</summary>
    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.RecibirEstadoRig(_estado.ObtenerEstadoActual());
        await Clients.Caller.RecibirConexionCambiada(_estado.Conectado, _estado.EstadoConexionDetalle);
        await base.OnConnectedAsync();
    }
}

/// <summary>
/// DTO de dispositivo de audio para enviar al cliente.
/// </summary>
public sealed record DispositivoAudioDto(
    string Id,
    string Nombre,
    bool EsEntrada,
    bool EsSalida);
