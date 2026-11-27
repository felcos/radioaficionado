using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Un miembro aprobado de la estacion compartida.</summary>
public sealed class MiembroEstacionVm
{
    /// <summary>Identificador de la persona.</summary>
    public string UsuarioId { get; init; } = string.Empty;

    /// <summary>Indicativo.</summary>
    public string Indicativo { get; init; } = string.Empty;

    /// <summary>Rol.</summary>
    public string Rol { get; init; } = string.Empty;

    /// <summary>Estado de la aprobacion.</summary>
    public string Estado { get; init; } = string.Empty;

    /// <summary>Conexion con icono y texto (nunca solo color).</summary>
    public string Conexion { get; init; } = string.Empty;
}

/// <summary>Una solicitud pendiente de aprobar en el PC de casa.</summary>
public sealed class PendienteEstacionVm
{
    /// <summary>Identificador de la persona.</summary>
    public string UsuarioId { get; init; } = string.Empty;

    /// <summary>Indicativo.</summary>
    public string Indicativo { get; init; } = string.Empty;

    /// <summary>Rol solicitado.</summary>
    public string Rol { get; init; } = string.Empty;

    /// <summary>Permisos solicitados, en una linea.</summary>
    public string Permisos { get; init; } = string.Empty;
}

/// <summary>Una invitacion vigente del SDR compartido.</summary>
public sealed class InvitacionEstacionVm
{
    /// <summary>Identificador (sin token).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Etiqueta.</summary>
    public string Etiqueta { get; init; } = string.Empty;

    /// <summary>Caducidad local formateada.</summary>
    public string Caduca { get; init; } = string.Empty;
}

/// <summary>
/// Panel de Estacion compartida de Escritorio (PRP estacion-compartida-roles): miembros y conexion, aprobaciones solo en el PC de
/// casa, bloqueos, turno de la radio, corte local e invitaciones del SDR compartido. Envia la senal de presencia del propietario
/// en cada carga, como hace el panel local del Servicio.
/// </summary>
public sealed partial class PanelEstacionCompartidaViewModel : PanelServicioBase
{
    private bool _confirmaCorte;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    public PanelEstacionCompartidaViewModel(IClienteApiLocal api) : base(api)
    {
    }

    /// <inheritdoc />
    protected override Func<CancellationToken, Task>? AccionRefresco => CargarAsync;

    /// <summary>Miembros de la estacion.</summary>
    public ObservableCollection<MiembroEstacionVm> Miembros { get; } = new();

    /// <summary>Solicitudes pendientes.</summary>
    public ObservableCollection<PendienteEstacionVm> Pendientes { get; } = new();

    /// <summary>Identificadores bloqueados.</summary>
    public ObservableCollection<string> Bloqueados { get; } = new();

    /// <summary>Personas en la cola del turno.</summary>
    public ObservableCollection<string> ColaTurno { get; } = new();

    /// <summary>Invitaciones vigentes.</summary>
    public ObservableCollection<InvitacionEstacionVm> Invitaciones { get; } = new();

    /// <summary>La estacion compartida esta habilitada.</summary>
    [ObservableProperty]
    private bool _habilitada;

    /// <summary>Modo estricto (aprobar solo en local).</summary>
    [ObservableProperty]
    private bool _estricto;

    /// <summary>Corte general activo.</summary>
    [ObservableProperty]
    private bool _corteActivo;

    /// <summary>Corte activado en local.</summary>
    [ObservableProperty]
    private bool _corteLocalActivo;

    /// <summary>El propietario esta presente.</summary>
    [ObservableProperty]
    private bool _propietarioPresente;

    /// <summary>La firma de la politica no es valida.</summary>
    [ObservableProperty]
    private bool _firmaInvalida;

    /// <summary>Titular actual del turno (vacio si nadie).</summary>
    [ObservableProperty]
    private string _titular = string.Empty;

    /// <summary>Los turnos estan suspendidos.</summary>
    [ObservableProperty]
    private bool _turnoSuspendido;

    /// <summary>Etiqueta de la invitacion nueva.</summary>
    [ObservableProperty]
    private string _invitacionEtiqueta = string.Empty;

    /// <summary>Minutos de validez de la invitacion nueva.</summary>
    [ObservableProperty]
    private string _invitacionMinutos = "60";

    /// <summary>Mensaje con el token de la invitacion recien creada (se muestra una sola vez).</summary>
    [ObservableProperty]
    private string _mensajeInvitacion = string.Empty;

    /// <summary>Invitados conectados, en texto.</summary>
    [ObservableProperty]
    private string _textoSesiones = string.Empty;

    /// <summary>La estacion no esta habilitada (estado vacio con explicacion).</summary>
    public bool EstaVacio => EstaCargado && !HayError && !Habilitada && Miembros.Count == 0;

    /// <summary>Hay miembros que mostrar.</summary>
    public bool HayMiembros => Miembros.Count > 0;

    /// <summary>Hay solicitudes pendientes.</summary>
    public bool HayPendientes => Pendientes.Count > 0;

    /// <summary>Hay bloqueados.</summary>
    public bool HayBloqueados => Bloqueados.Count > 0;

    /// <summary>Hay invitaciones.</summary>
    public bool HayInvitaciones => Invitaciones.Count > 0;

    /// <summary>Texto del turno: titular o "nadie".</summary>
    public string TextoTitular => string.IsNullOrWhiteSpace(Titular) ? Textos["Est_NadieTiene"] : Titular;

    /// <summary>Texto de la cola del turno.</summary>
    public string TextoColaTurno => Textos.Formatear("Est_Cola", ColaTurno.Count);

    /// <summary>Texto del boton del corte local.</summary>
    public string TextoBotonCorte => CorteLocalActivo ? Textos["Est_CorteDesactivar"] : Textos["Est_CorteActivar"];

    partial void OnTitularChanged(string value) => OnPropertyChanged(nameof(TextoTitular));

    partial void OnCorteLocalActivoChanged(bool value) => OnPropertyChanged(nameof(TextoBotonCorte));

    private void NotificarListas()
    {
        OnPropertyChanged(nameof(EstaVacio));
        OnPropertyChanged(nameof(HayMiembros));
        OnPropertyChanged(nameof(HayPendientes));
        OnPropertyChanged(nameof(HayBloqueados));
        OnPropertyChanged(nameof(HayInvitaciones));
        OnPropertyChanged(nameof(TextoColaTurno));
    }

    /// <summary>Carga el estado de la estacion compartida y las invitaciones, y avisa de que el propietario esta presente.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        _ = await Api.EnviarAsync(HttpMethod.Post, "/api/estacion-compartida/presencia", null, ct);
        ResultadoApi r = await Api.ObtenerAsync("/api/estacion-compartida/estado", ct);
        if (!r.Exito)
        {
            FallarCarga(TextoDeFallo(r));
            NotificarListas();
            return;
        }

        AplicarEstado(r.Datos);
        await CargarInvitacionesAsync(ct);
        TerminarCarga();
        NotificarListas();
    }

    private void AplicarEstado(JsonElement d)
    {
        Habilitada = JsonLector.Booleano(d, "habilitada");
        Estricto = JsonLector.Booleano(d, "estricto");
        CorteActivo = JsonLector.Booleano(d, "corte");
        CorteLocalActivo = JsonLector.Booleano(d, "corteLocal");
        FirmaInvalida = JsonLector.Booleano(d, "firmaInvalida");
        PropietarioPresente = JsonLector.Booleano(d, "propietarioPresente");

        Miembros.Clear();
        foreach (JsonElement m in JsonLector.Lista(d, "miembros"))
        {
            Miembros.Add(new MiembroEstacionVm
            {
                UsuarioId = JsonLector.Texto(m, "usuarioId"),
                Indicativo = JsonLector.Texto(m, "indicativo"),
                Rol = JsonLector.Texto(m, "rol"),
                Estado = JsonLector.Texto(m, "estado"),
                Conexion = JsonLector.Booleano(m, "conectado") ? Textos["Est_Conectado"] : Textos["Est_Desconectado"]
            });
        }

        Pendientes.Clear();
        foreach (JsonElement p in JsonLector.Lista(d, "pendientes"))
        {
            Pendientes.Add(new PendienteEstacionVm
            {
                UsuarioId = JsonLector.Texto(p, "usuarioId"),
                Indicativo = JsonLector.Texto(p, "indicativo"),
                Rol = JsonLector.Texto(p, "rol"),
                Permisos = JsonLector.Texto(p, "permisos")
            });
        }

        Bloqueados.Clear();
        foreach (JsonElement b in JsonLector.Lista(d, "bloqueados"))
        {
            string id = JsonLector.ComoTexto(b);
            if (id.Length > 0)
            {
                Bloqueados.Add(id);
            }
        }

        JsonElement turno = JsonLector.Hijo(d, "turno");
        Titular = JsonLector.Texto(turno, "titular");
        TurnoSuspendido = JsonLector.Booleano(turno, "suspendido");
        ColaTurno.Clear();
        foreach (JsonElement c in JsonLector.Lista(turno, "cola"))
        {
            string persona = JsonLector.ComoTexto(c);
            if (persona.Length > 0)
            {
                ColaTurno.Add(persona);
            }
        }
    }

    private async Task CargarInvitacionesAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.ObtenerAsync("/api/sdr/compartir", ct);
        Invitaciones.Clear();
        TextoSesiones = string.Empty;
        if (!r.Exito)
        {
            return;
        }

        foreach (JsonElement i in JsonLector.Lista(r.Datos, "invitaciones"))
        {
            string caduca = JsonLector.Texto(i, "caduca");
            if (DateTimeOffset.TryParse(caduca, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f))
            {
                caduca = f.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
            }

            Invitaciones.Add(new InvitacionEstacionVm
            {
                Id = JsonLector.Texto(i, "id"),
                Etiqueta = JsonLector.Texto(i, "etiqueta"),
                Caduca = Textos.Formatear("Est_InvCaduca", caduca)
            });
        }

        TextoSesiones = Textos.Formatear("Est_Sesiones", JsonLector.Lista(r.Datos, "sesiones").Count);
    }

    private async Task AccionAsync(string ruta, CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, ruta, null, ct);
        if (ResolverAccion(r, Textos["Est_Hecho"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>Aprueba una solicitud (solo se puede aqui, en el PC de casa).</summary>
    /// <param name="pendiente">Solicitud.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task AprobarAsync(PendienteEstacionVm? pendiente, CancellationToken ct) =>
        pendiente is null ? Task.CompletedTask : AccionAsync("/api/estacion-compartida/aprobar/" + Uri.EscapeDataString(pendiente.UsuarioId), ct);

    /// <summary>Retira la aprobacion de un miembro (vuelve a solo escuchar y pierde el turno).</summary>
    /// <param name="miembro">Miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task RetirarAsync(MiembroEstacionVm? miembro, CancellationToken ct) =>
        miembro is null ? Task.CompletedTask : AccionAsync("/api/estacion-compartida/retirar/" + Uri.EscapeDataString(miembro.UsuarioId), ct);

    /// <summary>Bloquea a un miembro en local.</summary>
    /// <param name="miembro">Miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task BloquearAsync(MiembroEstacionVm? miembro, CancellationToken ct) =>
        miembro is null ? Task.CompletedTask : AccionAsync("/api/estacion-compartida/bloquear/" + Uri.EscapeDataString(miembro.UsuarioId), ct);

    /// <summary>Quita un bloqueo.</summary>
    /// <param name="usuarioId">Identificador bloqueado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task DesbloquearAsync(string? usuarioId, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(usuarioId) ? Task.CompletedTask : AccionAsync("/api/estacion-compartida/desbloquear/" + Uri.EscapeDataString(usuarioId), ct);

    /// <summary>El propietario toma la radio (el titular del turno la pierde).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task TomarRadioAsync(CancellationToken ct) => AccionAsync("/api/estacion-compartida/tomar-radio", ct);

    /// <summary>El propietario devuelve la radio (pasa al siguiente de la cola).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task DevolverRadioAsync(CancellationToken ct) => AccionAsync("/api/estacion-compartida/devolver-radio", ct);

    /// <summary>Activa o desactiva el corte local. Activarlo expulsa a todos los invitados, asi que pide pulsar dos veces.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AlternarCorteAsync(CancellationToken ct)
    {
        bool activar = !CorteLocalActivo;
        if (activar && !_confirmaCorte)
        {
            _confirmaCorte = true;
            MensajeEstado = Textos["Est_ConfirmarCorte"];
            return;
        }

        _confirmaCorte = false;
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/estacion-compartida/corte", new { activo = activar }, ct);
        if (ResolverAccion(r, Textos["Est_Hecho"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>Crea una invitacion del SDR compartido; el token se enseña una sola vez.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task CrearInvitacionAsync(CancellationToken ct)
    {
        if (!int.TryParse((InvitacionMinutos ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutos) || minutos <= 0)
        {
            MensajeEstado = Textos["Est_InvMinutosInvalido"];
            return;
        }

        object cuerpo = new { etiqueta = string.IsNullOrWhiteSpace(InvitacionEtiqueta) ? "Invitado" : InvitacionEtiqueta.Trim(), minutos };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/sdr/compartir/invitaciones", cuerpo, ct);
        if (ResolverAccion(r, Textos["Est_Hecho"]))
        {
            MensajeInvitacion = Textos.Formatear("Est_InvCreada", JsonLector.Texto(r.Datos, "token"));
            InvitacionEtiqueta = string.Empty;
            await CargarInvitacionesAsync(ct);
            NotificarListas();
        }
    }

    /// <summary>Revoca una invitacion y corta a quien la use.</summary>
    /// <param name="invitacion">Invitacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task RevocarInvitacionAsync(InvitacionEstacionVm? invitacion, CancellationToken ct)
    {
        if (invitacion is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/sdr/compartir/invitaciones/" + Uri.EscapeDataString(invitacion.Id), null, ct);
        if (ResolverAccion(r, Textos["Est_Hecho"]))
        {
            MensajeInvitacion = string.Empty;
            await CargarInvitacionesAsync(ct);
            NotificarListas();
        }
    }
}
