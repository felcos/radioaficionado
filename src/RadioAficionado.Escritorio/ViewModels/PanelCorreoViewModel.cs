using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Una carpeta del buzon con sus contadores.</summary>
public sealed class CarpetaCorreoVm
{
    /// <summary>Identificador (Entrada, Salida, Enviados, Borradores, Archivo, Papelera).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Nombre localizado.</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Mensajes en la carpeta.</summary>
    public int Total { get; init; }

    /// <summary>Mensajes sin leer.</summary>
    public int NoLeidos { get; init; }

    /// <summary>Texto de la lista: nombre, total y sin leer.</summary>
    public string Texto => NoLeidos > 0 ? $"{Nombre} ({Total}) · ●{NoLeidos}" : $"{Nombre} ({Total})";
}

/// <summary>Una fila de la bandeja de correo.</summary>
public sealed class MensajeCorreoVm
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; init; }

    /// <summary>Remitente.</summary>
    public string Origen { get; init; } = string.Empty;

    /// <summary>Destinatarios.</summary>
    public string Destinos { get; init; } = string.Empty;

    /// <summary>Asunto (con clip si lleva adjuntos).</summary>
    public string Asunto { get; init; } = string.Empty;

    /// <summary>Fecha local formateada.</summary>
    public string Fecha { get; init; } = string.Empty;

    /// <summary>Estado localizado.</summary>
    public string Estado { get; init; } = string.Empty;

    /// <summary>Tamano legible.</summary>
    public string Tamano { get; init; } = string.Empty;

    /// <summary>Aun no se leyo.</summary>
    public bool NoLeido { get; init; }
}

/// <summary>
/// Panel de Correo de radio (Winlink) de Escritorio (PRP winlink): estado de la pasarela y de los transportes, carpetas con
/// contadores, bandeja y cola de envio, acciones sobre mensajes y arranque o cancelacion de la sesion. Redactar y configurar
/// siguen en la pantalla del Servicio. Iniciar una sesion transmite por radio, asi que exige confirmacion y aviso legal.
/// </summary>
public sealed partial class PanelCorreoViewModel : PanelServicioBase
{
    private static readonly string[] _carpetas = { "Entrada", "Salida", "Enviados", "Borradores", "Archivo", "Papelera" };

    private bool _confirmaSesion;
    private bool _cargandoCarpetas;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    /// <param name="escuchas">Fabrica de escuchas del hub de correo (opcional: refresco inmediato al llegar mensajes nuevos).</param>
    public PanelCorreoViewModel(IClienteApiLocal api, IFabricaEscuchasHub? escuchas = null) : base(api)
    {
        ConfigurarEscuchaHub(escuchas, "correo", "MensajesNuevos");
    }

    /// <inheritdoc />
    protected override Func<CancellationToken, Task>? AccionRefresco => CargarAsync;

    /// <summary>Carpetas del buzon.</summary>
    public ObservableCollection<CarpetaCorreoVm> Carpetas { get; } = new();

    /// <summary>Mensajes de la carpeta elegida.</summary>
    public ObservableCollection<MensajeCorreoVm> Mensajes { get; } = new();

    /// <summary>Carpeta elegida.</summary>
    [ObservableProperty]
    private CarpetaCorreoVm? _carpetaSeleccionada;

    /// <summary>Mensaje elegido en la bandeja.</summary>
    [ObservableProperty]
    private MensajeCorreoVm? _mensajeSeleccionado;

    /// <summary>El buzon esta disponible.</summary>
    [ObservableProperty]
    private bool _moduloListo;

    /// <summary>Indicativo configurado.</summary>
    [ObservableProperty]
    private string _indicativo = string.Empty;

    /// <summary>Transporte configurado.</summary>
    [ObservableProperty]
    private string _transporte = string.Empty;

    /// <summary>Modo demostracion.</summary>
    [ObservableProperty]
    private bool _demostracion;

    /// <summary>Hay una sesion en curso.</summary>
    [ObservableProperty]
    private bool _sesionEnCurso;

    /// <summary>Estado de la pasarela, en texto.</summary>
    [ObservableProperty]
    private string _textoPasarela = string.Empty;

    /// <summary>Disponibilidad de packet, con icono y causa.</summary>
    [ObservableProperty]
    private string _textoPacket = string.Empty;

    /// <summary>Disponibilidad de ARDOP, con icono y causa.</summary>
    [ObservableProperty]
    private string _textoArdop = string.Empty;

    /// <summary>Falta aceptar el aviso legal.</summary>
    [ObservableProperty]
    private bool _faltaAvisoLegal;

    /// <summary>Texto de la proxima sesion programada (vacio si no hay).</summary>
    [ObservableProperty]
    private string _textoProximaSesion = string.Empty;

    /// <summary>Texto cuando el buzon no esta disponible.</summary>
    [ObservableProperty]
    private string _textoNoListo = string.Empty;

    /// <summary>Mensajes en la cola de envio, en texto.</summary>
    [ObservableProperty]
    private string _textoCola = string.Empty;

    /// <summary>La carpeta elegida esta vacia (estado vacio con explicacion).</summary>
    [ObservableProperty]
    private bool _carpetaVacia;

    /// <summary>La carpeta elegida es la papelera (cambia las acciones disponibles).</summary>
    public bool EnPapelera => CarpetaSeleccionada?.Id == "Papelera";

    /// <summary>Estado de la sesion con icono y texto.</summary>
    public string TextoSesion => SesionEnCurso ? Textos["Cor_SesionEnCurso"] : Textos["Cor_SinSesion"];

    partial void OnSesionEnCursoChanged(bool value) => OnPropertyChanged(nameof(TextoSesion));

    partial void OnCarpetaSeleccionadaChanged(CarpetaCorreoVm? value)
    {
        OnPropertyChanged(nameof(EnPapelera));
        if (!_cargandoCarpetas && value is not null && EstaCargado)
        {
            _ = CargarMensajesAsync(CancellationToken.None);
        }
    }

    /// <summary>Carga el estado del buzon y la carpeta elegida (por defecto Entrada).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        ResultadoApi r = await Api.ObtenerAsync("/api/correo/estado", ct);
        if (!r.Exito)
        {
            ModuloListo = false;
            FallarCarga(TextoDeFallo(r));
            return;
        }

        ModuloListo = true;
        Indicativo = JsonLector.Texto(r.Datos, "indicativo");
        Transporte = JsonLector.Texto(r.Datos, "transporte");
        Demostracion = JsonLector.Booleano(r.Datos, "demostracion");
        SesionEnCurso = JsonLector.Booleano(r.Datos, "sesionEnCurso");
        FaltaAvisoLegal = !JsonLector.Booleano(r.Datos, "avisoLegalAceptado") && !Demostracion;
        TextoPasarela = JsonLector.Texto(JsonLector.Hijo(r.Datos, "pasarela"), "estado");
        JsonElement transportes = JsonLector.Hijo(r.Datos, "transportes");
        TextoPacket = Disponibilidad(JsonLector.Hijo(transportes, "packet"));
        TextoArdop = Disponibilidad(JsonLector.Hijo(transportes, "ardop"));
        string proxima = JsonLector.Texto(r.Datos, "proximaSesion");
        TextoProximaSesion = DateTimeOffset.TryParse(proxima, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f)
            ? Textos.Formatear("Cor_ProximaSesion", f.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
            : string.Empty;

        string previa = CarpetaSeleccionada?.Id ?? "Entrada";
        JsonElement cuentas = JsonLector.Hijo(r.Datos, "carpetas");
        _cargandoCarpetas = true;
        Carpetas.Clear();
        foreach (string id in _carpetas)
        {
            JsonElement c = JsonLector.Hijo(cuentas, id);
            Carpetas.Add(new CarpetaCorreoVm
            {
                Id = id,
                Nombre = Textos["Cor_Carpeta_" + id],
                Total = (int)JsonLector.Entero(c, "total"),
                NoLeidos = (int)JsonLector.Entero(c, "noLeidos")
            });
        }

        CarpetaSeleccionada = Carpetas.First(c => c.Id == previa);
        _cargandoCarpetas = false;
        CarpetaSeleccionada ??= Carpetas[0];
        int enCola = Carpetas.First(c => c.Id == "Salida").Total;
        TextoCola = Textos.Formatear("Cor_ColaTotal", enCola);
        await CargarMensajesAsync(ct);
        TerminarCarga();
    }

    private string Disponibilidad(JsonElement transporte)
    {
        string causa = JsonLector.Texto(transporte, "causa");
        string baseTexto = JsonLector.Booleano(transporte, "disponible") ? Textos["Cor_Disponible"] : Textos["Cor_NoDisponible"];
        return causa.Length > 0 ? baseTexto + " · " + causa : baseTexto;
    }

    private async Task CargarMensajesAsync(CancellationToken ct)
    {
        string carpeta = CarpetaSeleccionada?.Id ?? "Entrada";
        ResultadoApi r = await Api.ObtenerAsync("/api/correo/mensajes?tomar=200&carpeta=" + Uri.EscapeDataString(carpeta), ct);
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        Mensajes.Clear();
        foreach (JsonElement m in JsonLector.Lista(r.Datos))
        {
            Guid.TryParse(JsonLector.Texto(m, "id"), out Guid id);
            string estado = JsonLector.Texto(m, "estado");
            string claveEstado = "Cor_Estado_" + estado;
            string fecha = JsonLector.Texto(m, "fecha");
            if (DateTimeOffset.TryParse(fecha, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f))
            {
                fecha = f.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
            }

            long tamano = JsonLector.Entero(m, "tamano");
            Mensajes.Add(new MensajeCorreoVm
            {
                Id = id,
                Origen = JsonLector.Texto(m, "origen"),
                Destinos = JsonLector.Texto(m, "destinos"),
                Asunto = (JsonLector.Booleano(m, "tieneAdjuntos") ? "📎 " : string.Empty) + JsonLector.Texto(m, "asunto"),
                Fecha = fecha,
                Estado = Textos[claveEstado] == claveEstado ? estado : Textos[claveEstado],
                Tamano = tamano >= 1024 ? (tamano / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " KB" : tamano.ToString(CultureInfo.CurrentCulture) + " B",
                NoLeido = !JsonLector.Booleano(m, "leido")
            });
        }

        CarpetaVacia = Mensajes.Count == 0;
    }

    /// <summary>Marca un mensaje como leido.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task MarcarLeidoAsync(MensajeCorreoVm? mensaje, CancellationToken ct) =>
        AccionAsync(mensaje, "leido", new { leido = true }, ct);

    /// <summary>Archiva un mensaje.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task ArchivarAsync(MensajeCorreoVm? mensaje, CancellationToken ct) => AccionAsync(mensaje, "archivar", null, ct);

    /// <summary>Mueve un mensaje a la papelera (se puede recuperar).</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task BorrarAsync(MensajeCorreoVm? mensaje, CancellationToken ct) => AccionAsync(mensaje, "borrar", null, ct);

    /// <summary>Recupera un mensaje de la papelera.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task RecuperarAsync(MensajeCorreoVm? mensaje, CancellationToken ct) => AccionAsync(mensaje, "recuperar", null, ct);

    private async Task AccionAsync(MensajeCorreoVm? mensaje, string accion, object? cuerpo, CancellationToken ct)
    {
        if (mensaje is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/" + mensaje.Id.ToString("D") + "/" + accion, cuerpo, ct);
        if (ResolverAccion(r, Textos["Cor_Hecho"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>
    /// Inicia la sesion de envio y recepcion con la pasarela. Transmite por radio: pide pulsar dos veces y exige el aviso legal
    /// aceptado (salvo en demostracion).
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task IniciarSesionAsync(CancellationToken ct)
    {
        if (FaltaAvisoLegal)
        {
            MensajeEstado = Textos["Cor_AvisoLegal"];
            return;
        }

        if (!Demostracion && !_confirmaSesion)
        {
            _confirmaSesion = true;
            MensajeEstado = Textos["Cor_ConfirmarSesion"];
            return;
        }

        _confirmaSesion = false;
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", new { }, ct);
        if (ResolverAccion(r, Textos["Cor_SesionIniciada"]))
        {
            SesionEnCurso = true;
        }
    }

    /// <summary>Cancela la sesion en curso.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task CancelarSesionAsync(CancellationToken ct)
    {
        _confirmaSesion = false;
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/sesion/cancelar", null, ct);
        if (ResolverAccion(r, Textos["Cor_SesionCancelada"]))
        {
            SesionEnCurso = false;
        }
    }
}
