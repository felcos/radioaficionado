using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Una sesion de red (net) de emergencia.</summary>
public sealed class SesionRedVm
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; init; }

    /// <summary>Texto de la lista: nombre, canal y estado (abierta o cerrada).</summary>
    public string Texto { get; init; } = string.Empty;

    /// <summary>La sesion sigue abierta.</summary>
    public bool Abierta { get; init; }
}

/// <summary>Un check-in registrado en una sesion.</summary>
public sealed class CheckInVm
{
    /// <summary>Indicativo.</summary>
    public string Indicativo { get; init; } = string.Empty;

    /// <summary>Nombre.</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Lugar.</summary>
    public string Lugar { get; init; } = string.Empty;

    /// <summary>Estado con icono y texto.</summary>
    public string Estado { get; init; } = string.Empty;

    /// <summary>Hora local formateada.</summary>
    public string Hora { get; init; } = string.Empty;

    /// <summary>Notas.</summary>
    public string Notas { get; init; } = string.Empty;

    /// <summary>Marca textual si trae trafico (vacia si no).</summary>
    public string Trafico { get; init; } = string.Empty;
}

/// <summary>
/// Panel de Emergencias de Escritorio, parte "red": abrir y cerrar sesiones de red, registrar check-ins y confirmar la propuesta
/// de contacto para el logbook. Consume <c>/api/emergencias/sesiones</c>. Cerrar una sesion es irreversible y pide doble pulsacion;
/// nada de aqui transmite por radio.
/// </summary>
public sealed partial class PanelEmergenciasRedViewModel : PanelServicioBase
{
    private static readonly string[] _estados = { "Ok", "EnEspera", "Prioridad", "Otro" };
    private static readonly Regex _indicativo = new(@"^[A-Za-z0-9]{1,3}[0-9][A-Za-z0-9]{0,3}[A-Za-z](/[A-Za-z0-9]{1,4})?$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private readonly ConfirmacionDoble _confirmacion = new();
    private bool _cargandoLista;
    private PropuestaLogbookPendiente? _propuesta;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    public PanelEmergenciasRedViewModel(IClienteApiLocal api) : base(api)
    {
        foreach (string e in _estados)
        {
            Estados.Add(new OpcionPanelVm(e, Textos["Ere_Estado_" + e]));
        }

        EstadoElegido = Estados[0];
    }

    private sealed record PropuestaLogbookPendiente(string Indicativo, string Frecuencia, string Modo, string Hora);

    /// <summary>Sesiones de red.</summary>
    public ObservableCollection<SesionRedVm> Sesiones { get; } = new();

    /// <summary>Check-ins de la sesion elegida.</summary>
    public ObservableCollection<CheckInVm> CheckIns { get; } = new();

    /// <summary>Estados posibles de un check-in.</summary>
    public ObservableCollection<OpcionPanelVm> Estados { get; } = new();

    /// <summary>Sesion elegida.</summary>
    [ObservableProperty]
    private SesionRedVm? _sesionElegida;

    /// <summary>El modulo del Servicio esta listo.</summary>
    [ObservableProperty]
    private bool _moduloListo = true;

    /// <summary>Estadisticas de la sesion elegida, en texto.</summary>
    [ObservableProperty]
    private string _textoEstadisticas = string.Empty;

    /// <summary>Nombre de la sesion nueva.</summary>
    [ObservableProperty]
    private string _nuevaNombre = string.Empty;

    /// <summary>Frecuencia o canal de la sesion nueva.</summary>
    [ObservableProperty]
    private string _nuevaCanal = string.Empty;

    /// <summary>Modo de la sesion nueva.</summary>
    [ObservableProperty]
    private string _nuevaModo = string.Empty;

    /// <summary>Estacion de control de la sesion nueva.</summary>
    [ObservableProperty]
    private string _nuevaControl = string.Empty;

    /// <summary>Incidente de la sesion nueva (opcional).</summary>
    [ObservableProperty]
    private string _nuevaIncidente = string.Empty;

    /// <summary>Indicativo del check-in.</summary>
    [ObservableProperty]
    private string _checkInIndicativo = string.Empty;

    /// <summary>Nombre del check-in.</summary>
    [ObservableProperty]
    private string _checkInNombre = string.Empty;

    /// <summary>Lugar del check-in.</summary>
    [ObservableProperty]
    private string _checkInLugar = string.Empty;

    /// <summary>Notas del check-in.</summary>
    [ObservableProperty]
    private string _checkInNotas = string.Empty;

    /// <summary>La estacion trae trafico.</summary>
    [ObservableProperty]
    private bool _checkInTraeTrafico;

    /// <summary>Estado elegido del check-in.</summary>
    [ObservableProperty]
    private OpcionPanelVm _estadoElegido = new(string.Empty, string.Empty);

    /// <summary>Texto de la propuesta de contacto para el logbook (vacio si no hay).</summary>
    [ObservableProperty]
    private string _textoPropuesta = string.Empty;

    /// <summary>Hay una propuesta de logbook pendiente de confirmar.</summary>
    public bool HayPropuesta => !string.IsNullOrWhiteSpace(TextoPropuesta);

    /// <summary>No hay ninguna sesion (estado vacio con explicacion).</summary>
    public bool SinSesiones => EstaCargado && Sesiones.Count == 0;

    /// <summary>Hay una sesion abierta elegida (se pueden registrar check-ins).</summary>
    public bool SesionAbiertaElegida => SesionElegida?.Abierta == true;

    /// <summary>La sesion elegida no tiene check-ins.</summary>
    public bool SinCheckIns => SesionElegida is not null && CheckIns.Count == 0;

    partial void OnTextoPropuestaChanged(string value) => OnPropertyChanged(nameof(HayPropuesta));

    partial void OnSesionElegidaChanged(SesionRedVm? value)
    {
        OnPropertyChanged(nameof(SesionAbiertaElegida));
        _confirmacion.Reiniciar();
        _propuesta = null;
        TextoPropuesta = string.Empty;
        if (!_cargandoLista && value is not null)
        {
            _ = CargarDetalleAsync(value, CancellationToken.None);
        }
    }

    /// <summary>Carga las sesiones de red.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        ResultadoApi r = await Api.ObtenerAsync("/api/emergencias/sesiones", ct);
        if (!r.Exito)
        {
            ModuloListo = r.Estado != 503;
            FallarCarga(r.Estado == 503 ? Textos["Err_modulo_no_disponible"] : TextoDeFallo(r));
            return;
        }

        ModuloListo = true;
        Guid? previa = SesionElegida?.Id;
        _cargandoLista = true;
        Sesiones.Clear();
        foreach (JsonElement s in JsonLector.Lista(r.Datos))
        {
            Guid.TryParse(JsonLector.Texto(s, "id"), out Guid id);
            bool abierta = string.IsNullOrWhiteSpace(JsonLector.Texto(s, "fin"));
            string ejercicio = JsonLector.Booleano(s, "ejercicio") ? " " + Textos["Eme_Ejercicio"] : string.Empty;
            Sesiones.Add(new SesionRedVm
            {
                Id = id,
                Abierta = abierta,
                Texto = $"{JsonLector.Texto(s, "nombre")} · {JsonLector.Texto(s, "canal")} · {(abierta ? Textos["Ere_Abierta"] : Textos["Ere_Cerrada"])}{ejercicio}"
            });
        }

        SesionElegida = Sesiones.FirstOrDefault(s => s.Id == previa) ?? Sesiones.FirstOrDefault(s => s.Abierta);
        _cargandoLista = false;
        OnPropertyChanged(nameof(SinSesiones));
        TerminarCarga();
        if (SesionElegida is not null)
        {
            await CargarDetalleAsync(SesionElegida, ct);
        }
        else
        {
            CheckIns.Clear();
            TextoEstadisticas = string.Empty;
        }
    }

    /// <summary>Carga los check-ins y las estadisticas de una sesion.</summary>
    /// <param name="sesion">Sesion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task CargarDetalleAsync(SesionRedVm sesion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        string id = sesion.Id.ToString("D");
        ResultadoApi lista = await Api.ObtenerAsync("/api/emergencias/sesiones/" + id + "/checkins", ct);
        CheckIns.Clear();
        if (lista.Exito)
        {
            foreach (JsonElement c in JsonLector.Lista(lista.Datos))
            {
                string estado = JsonLector.Texto(c, "estado");
                string hora = JsonLector.Texto(c, "hora");
                if (DateTimeOffset.TryParse(hora, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f))
                {
                    hora = f.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
                }

                string clave = "Ere_Estado_" + estado;
                CheckIns.Add(new CheckInVm
                {
                    Indicativo = JsonLector.Texto(c, "indicativo"),
                    Nombre = JsonLector.Texto(c, "nombre"),
                    Lugar = JsonLector.Texto(c, "lugar"),
                    Notas = JsonLector.Texto(c, "notas"),
                    Estado = Textos[clave] == clave ? estado : Textos[clave],
                    Hora = hora,
                    Trafico = JsonLector.Booleano(c, "traeTrafico") ? Textos["Ere_ConTrafico"] : string.Empty
                });
            }
        }
        else
        {
            MensajeEstado = TextoDeFallo(lista);
        }

        OnPropertyChanged(nameof(SinCheckIns));
        ResultadoApi det = await Api.ObtenerAsync("/api/emergencias/sesiones/" + id, ct);
        if (det.Exito)
        {
            JsonElement e = JsonLector.Hijo(det.Datos, "estadisticas");
            TextoEstadisticas = Textos.Formatear("Ere_Estadisticas", JsonLector.Entero(e, "estaciones"), JsonLector.Entero(e, "conTrafico"),
                JsonLector.Entero(e, "mensajesSalientes"), JsonLector.Entero(e, "mensajesEntrantes"), (JsonLector.Entero(e, "duracionSegundos") / 60).ToString(CultureInfo.CurrentCulture));
        }
    }

    /// <summary>Abre una sesion de red con los datos del formulario.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AbrirSesionAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NuevaNombre))
        {
            MensajeEstado = Textos["Ere_NombreVacio"];
            return;
        }

        if (string.IsNullOrWhiteSpace(NuevaCanal))
        {
            MensajeEstado = Textos["Ere_CanalVacio"];
            return;
        }

        object cuerpo = new
        {
            nombre = NuevaNombre.Trim(),
            canal = NuevaCanal.Trim(),
            modo = NuevaModo?.Trim() ?? string.Empty,
            estacionControl = NuevaControl?.Trim().ToUpperInvariant() ?? string.Empty,
            incidente = string.IsNullOrWhiteSpace(NuevaIncidente) ? null : NuevaIncidente.Trim()
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/sesiones", cuerpo, ct);
        if (ResolverAccion(r, Textos["Ere_SesionAbierta"]))
        {
            NuevaNombre = string.Empty;
            NuevaCanal = string.Empty;
            NuevaModo = string.Empty;
            NuevaControl = string.Empty;
            NuevaIncidente = string.Empty;
            await CargarAsync(ct);
        }
    }

    /// <summary>Cierra la sesion elegida (no se puede reabrir): pide pulsar dos veces.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task CerrarSesionAsync(CancellationToken ct)
    {
        if (SesionElegida is null || !SesionElegida.Abierta)
        {
            MensajeEstado = Textos["Ere_ElijaAbierta"];
            return;
        }

        if (!_confirmacion.Confirmada("cerrar:" + SesionElegida.Id))
        {
            MensajeEstado = Textos["Ere_ConfirmarCierre"];
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/sesiones/" + SesionElegida.Id.ToString("D") + "/cerrar", null, ct);
        if (ResolverAccion(r, Textos["Ere_SesionCerrada"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>Registra un check-in en la sesion abierta elegida.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task RegistrarCheckInAsync(CancellationToken ct)
    {
        if (SesionElegida is null || !SesionElegida.Abierta)
        {
            MensajeEstado = Textos["Ere_ElijaAbierta"];
            return;
        }

        string indicativo = (CheckInIndicativo ?? string.Empty).Trim().ToUpperInvariant();
        if (!_indicativo.IsMatch(indicativo))
        {
            MensajeEstado = Textos["Ere_IndicativoInvalido"];
            return;
        }

        object cuerpo = new
        {
            indicativo,
            nombre = string.IsNullOrWhiteSpace(CheckInNombre) ? null : CheckInNombre.Trim(),
            lugar = string.IsNullOrWhiteSpace(CheckInLugar) ? null : CheckInLugar.Trim(),
            estado = EstadoElegido.Valor,
            traeTrafico = CheckInTraeTrafico,
            notas = string.IsNullOrWhiteSpace(CheckInNotas) ? null : CheckInNotas.Trim()
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/sesiones/" + SesionElegida.Id.ToString("D") + "/checkins", cuerpo, ct);
        if (!ResolverAccion(r, JsonLector.Booleano(r.Datos, "esNuevo") ? Textos["Ere_CheckInNuevo"] : Textos["Ere_CheckInActualizado"]))
        {
            return;
        }

        CheckInIndicativo = string.Empty;
        CheckInNombre = string.Empty;
        CheckInLugar = string.Empty;
        CheckInNotas = string.Empty;
        CheckInTraeTrafico = false;
        EstadoElegido = Estados[0];
        JsonElement p = JsonLector.Hijo(r.Datos, "propuestaLogbook");
        if (p.ValueKind == JsonValueKind.Object)
        {
            _propuesta = new PropuestaLogbookPendiente(JsonLector.Texto(p, "indicativo"), JsonLector.Texto(p, "frecuencia"), JsonLector.Texto(p, "modo"), JsonLector.Texto(p, "hora"));
            TextoPropuesta = Textos.Formatear("Ere_Propuesta", _propuesta.Indicativo, _propuesta.Frecuencia, _propuesta.Modo);
        }
        else
        {
            _propuesta = null;
            TextoPropuesta = string.Empty;
        }

        await CargarDetalleAsync(SesionElegida, ct);
    }

    /// <summary>Confirma el contacto propuesto y lo anota en el logbook.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ConfirmarLogbookAsync(CancellationToken ct)
    {
        if (_propuesta is null)
        {
            return;
        }

        object cuerpo = new
        {
            indicativo = _propuesta.Indicativo,
            frecuencia = _propuesta.Frecuencia,
            modo = _propuesta.Modo,
            hora = DateTimeOffset.TryParse(_propuesta.Hora, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset h) ? h : (DateTimeOffset?)null
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/logbook/confirmar", cuerpo, ct);
        if (ResolverAccion(r, Textos["Ere_LogbookOk"]))
        {
            _propuesta = null;
            TextoPropuesta = string.Empty;
        }
    }

    /// <summary>Descarta la propuesta de logbook sin anotar nada.</summary>
    [RelayCommand]
    private void DescartarPropuesta()
    {
        _propuesta = null;
        TextoPropuesta = string.Empty;
        MensajeEstado = Textos["Ere_PropuestaDescartada"];
    }
}
