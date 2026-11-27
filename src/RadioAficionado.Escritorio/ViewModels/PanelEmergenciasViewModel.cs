using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Opcion de una lista desplegable de filtro (el valor vacio significa "todos").</summary>
/// <param name="Valor">Valor enviado al Servicio.</param>
/// <param name="Texto">Texto localizado.</param>
public sealed record OpcionPanelVm(string Valor, string Texto);

/// <summary>Un canal de salida de la cola de emergencias.</summary>
public sealed class CanalEmergenciaVm
{
    /// <summary>Identificador del canal.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Tipo de canal.</summary>
    public string Tipo { get; init; } = string.Empty;

    /// <summary>Real o simulado, localizado.</summary>
    public string Naturaleza { get; init; } = string.Empty;

    /// <summary>Estado con icono y texto (el estado nunca va solo por color).</summary>
    public string Estado { get; init; } = string.Empty;

    /// <summary>Causa de la pausa o la indisponibilidad (vacia si no hay).</summary>
    public string Causa { get; init; } = string.Empty;

    /// <summary>El canal esta en pausa y se puede reanudar.</summary>
    public bool Pausado { get; init; }
}

/// <summary>Numero de mensajes en un estado de la cola.</summary>
/// <param name="Estado">Estado localizado.</param>
/// <param name="Cantidad">Cuantos mensajes.</param>
public sealed record ConteoColaVm(string Estado, int Cantidad);

/// <summary>Una fila de la lista de mensajes de emergencia.</summary>
public sealed class MensajeEmergenciaVm
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; init; }

    /// <summary>Numero dentro del incidente.</summary>
    public string Numero { get; init; } = string.Empty;

    /// <summary>Codigo del formulario.</summary>
    public string Formulario { get; init; } = string.Empty;

    /// <summary>Estado localizado.</summary>
    public string Estado { get; init; } = string.Empty;

    /// <summary>Codigo del estado (Borrador, Pendiente, Fallido...).</summary>
    public string EstadoCodigo { get; init; } = string.Empty;

    /// <summary>Saliente o entrante, localizado.</summary>
    public string Sentido { get; init; } = string.Empty;

    /// <summary>Incidente (con la marca de ejercicio si procede).</summary>
    public string Incidente { get; init; } = string.Empty;

    /// <summary>Ultima modificacion, ya formateada.</summary>
    public string Actualizado { get; init; } = string.Empty;

    /// <summary>El mensaje aun no se leyo.</summary>
    public bool NoLeido { get; init; }

    /// <summary>Se puede marcar como listo (esta en borrador).</summary>
    public bool PuedeMarcarseListo => EstadoCodigo == "Borrador";

    /// <summary>Se puede reintentar el envio (fallido).</summary>
    public bool PuedeReintentarse => EstadoCodigo == "Fallido";

    /// <summary>Se puede cancelar (aun no entregado ni cancelado).</summary>
    public bool PuedeCancelarse => EstadoCodigo is "Borrador" or "Pendiente" or "Fallido";
}

/// <summary>
/// Panel de Emergencias de Escritorio (PRP emergencias): modos, canales de salida, cola de mensajes por estado, lista de
/// mensajes con acciones sobre la cola, sesion de red abierta y formularios disponibles. Rellenar formularios sigue en la
/// pantalla del Servicio; aqui nunca se transmite sin una orden explicita (procesar cola o reintentar).
/// </summary>
public sealed partial class PanelEmergenciasViewModel : PanelServicioBase
{
    private static readonly string[] _estados = { "Borrador", "Pendiente", "Enviando", "Entregado", "Fallido", "Cancelado", "Recibido" };

    private bool _confirmaEmergencia;

    private JsonElement _configuracion;

    /// <summary>Limite inferior del tiempo maximo en "Enviando" (segundos); el Servicio aplica el mismo.</summary>
    public const int MinimoEnviandoSegundos = 60;

    /// <summary>Limite superior del tiempo maximo en "Enviando" (segundos); el Servicio aplica el mismo.</summary>
    public const int MaximoEnviandoSegundos = 86_400;

    /// <summary>Tiempo maximo en "Enviando" (segundos) editable en el panel (por defecto 1800).</summary>
    [ObservableProperty]
    private decimal? _tiempoMaximoEnviando = 1800;

    /// <summary>La configuracion del modulo se leyo del Servicio y se puede editar.</summary>
    [ObservableProperty]
    private bool _hayConfiguracion;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    /// <param name="escuchas">Fabrica de escuchas del hub de emergencias (opcional: refresco inmediato al llegar un aviso).</param>
    public PanelEmergenciasViewModel(IClienteApiLocal api, IFabricaEscuchasHub? escuchas = null) : base(api)
    {
        ConfigurarEscuchaHub(escuchas, "emergencias", "Aviso");
        FiltroEstado = new OpcionPanelVm(string.Empty, Textos["Eme_Todos"]);
        EstadosFiltro.Add(FiltroEstado);
        foreach (string e in _estados)
        {
            EstadosFiltro.Add(new OpcionPanelVm(e, TextoEstado(e)));
        }
    }

    /// <inheritdoc />
    protected override Func<CancellationToken, Task>? AccionRefresco => CargarAsync;

    /// <summary>Canales de salida.</summary>
    public ObservableCollection<CanalEmergenciaVm> Canales { get; } = new();

    /// <summary>Mensajes por estado de la cola.</summary>
    public ObservableCollection<ConteoColaVm> Cola { get; } = new();

    /// <summary>Mensajes visibles.</summary>
    public ObservableCollection<MensajeEmergenciaVm> Mensajes { get; } = new();

    /// <summary>Formularios disponibles (titulo y codigo).</summary>
    public ObservableCollection<string> Formularios { get; } = new();

    /// <summary>Avisos de retencion de datos.</summary>
    public ObservableCollection<string> AvisosRetencion { get; } = new();

    /// <summary>Opciones del filtro de estado.</summary>
    public ObservableCollection<OpcionPanelVm> EstadosFiltro { get; } = new();

    /// <summary>Filtro de estado elegido.</summary>
    [ObservableProperty]
    private OpcionPanelVm _filtroEstado = new(string.Empty, string.Empty);

    /// <summary>El modulo del Servicio esta listo.</summary>
    [ObservableProperty]
    private bool _moduloListo;

    /// <summary>Texto cuando el modulo no esta listo.</summary>
    [ObservableProperty]
    private string _textoNoListo = string.Empty;

    /// <summary>El modo emergencia esta activo.</summary>
    [ObservableProperty]
    private bool _modoEmergencia;

    /// <summary>El modo ejercicio esta activo.</summary>
    [ObservableProperty]
    private bool _modoEjercicio;

    /// <summary>Se acepto el aviso de uso y legal.</summary>
    [ObservableProperty]
    private bool _avisoAceptado;

    /// <summary>Falta aceptar el aviso (los modos no se pueden activar).</summary>
    public bool FaltaAviso => ModuloListo && !AvisoAceptado;

    /// <summary>Estado del modo emergencia con icono y texto.</summary>
    public string TextoModoEmergencia => ModoEmergencia ? Textos["Eme_Activo"] : Textos["Eme_Inactivo"];

    /// <summary>Estado del modo ejercicio con icono y texto.</summary>
    public string TextoModoEjercicio => ModoEjercicio ? Textos["Eme_Activo"] : Textos["Eme_Inactivo"];

    /// <summary>Texto del boton del modo emergencia.</summary>
    public string TextoBotonEmergencia => ModoEmergencia ? Textos["Eme_Desactivar"] : Textos["Eme_Activar"];

    /// <summary>Texto del boton del modo ejercicio.</summary>
    public string TextoBotonEjercicio => ModoEjercicio ? Textos["Eme_Desactivar"] : Textos["Eme_Activar"];

    /// <summary>Resumen de la sesion de red abierta (vacio si no hay).</summary>
    [ObservableProperty]
    private string _textoSesion = string.Empty;

    /// <summary>Hay una sesion de red abierta.</summary>
    public bool HaySesion => !string.IsNullOrWhiteSpace(TextoSesion);

    partial void OnTextoSesionChanged(string value) => OnPropertyChanged(nameof(HaySesion));

    /// <summary>No hay ningun mensaje (estado vacio con explicacion).</summary>
    [ObservableProperty]
    private bool _estaVacio = true;

    /// <summary>Hay mensajes pero ninguno cumple el filtro.</summary>
    [ObservableProperty]
    private bool _sinCoincidencias;

    /// <summary>Total de mensajes visibles, en texto.</summary>
    [ObservableProperty]
    private string _totalTexto = string.Empty;

    /// <summary>Hay avisos de retencion que mostrar.</summary>
    public bool HayRetencion => AvisosRetencion.Count > 0;

    /// <summary>Hay formularios que mostrar.</summary>
    public bool HayFormularios => Formularios.Count > 0;

    partial void OnModuloListoChanged(bool value) => OnPropertyChanged(nameof(FaltaAviso));

    partial void OnAvisoAceptadoChanged(bool value) => OnPropertyChanged(nameof(FaltaAviso));

    partial void OnModoEmergenciaChanged(bool value)
    {
        OnPropertyChanged(nameof(TextoModoEmergencia));
        OnPropertyChanged(nameof(TextoBotonEmergencia));
    }

    partial void OnModoEjercicioChanged(bool value)
    {
        OnPropertyChanged(nameof(TextoModoEjercicio));
        OnPropertyChanged(nameof(TextoBotonEjercicio));
    }

    partial void OnFiltroEstadoChanged(OpcionPanelVm value)
    {
        if (EstaCargado && !EstaCargando)
        {
            _ = CargarMensajesAsync(CancellationToken.None);
        }
    }

    private string TextoEstado(string codigo)
    {
        string clave = "Eme_Estado_" + codigo;
        string texto = Textos[clave];
        return texto == clave ? codigo : texto;
    }

    /// <summary>Carga el estado general, los mensajes y los formularios.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        ResultadoApi estado = await Api.ObtenerAsync("/api/emergencias/estado", ct);
        if (!estado.Exito)
        {
            FallarCarga(TextoDeFallo(estado));
            return;
        }

        AplicarModos(JsonLector.Hijo(estado.Datos, "modos"));
        ModuloListo = JsonLector.Booleano(estado.Datos, "listo");
        if (!ModuloListo)
        {
            TextoNoListo = Textos.Formatear("Eme_NoListo", JsonLector.Texto(estado.Datos, "error"));
            Canales.Clear();
            Cola.Clear();
            Mensajes.Clear();
            TerminarCarga();
            return;
        }

        TextoNoListo = string.Empty;
        AplicarCanales(estado.Datos);
        AplicarCola(estado.Datos);
        AplicarRetencion(estado.Datos);
        await CargarConfiguracionAsync(ct);
        TextoSesion = ResumirSesion(JsonLector.Hijo(estado.Datos, "sesionAbierta"));
        await CargarMensajesAsync(ct);
        await CargarFormulariosAsync(ct);
        TerminarCarga();
    }

    private async Task CargarConfiguracionAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.ObtenerAsync("/api/emergencias/configuracion", ct);
        if (!r.Exito || r.Datos.ValueKind != JsonValueKind.Object)
        {
            HayConfiguracion = false;
            return;
        }

        AplicarConfiguracion(r.Datos);
    }

    private void AplicarConfiguracion(JsonElement datos)
    {
        _configuracion = datos.Clone();
        long segundos = JsonLector.Entero(datos, "tiempoMaximoEnviandoSegundos");
        TiempoMaximoEnviando = segundos > 0 ? Math.Clamp(segundos, MinimoEnviandoSegundos, MaximoEnviandoSegundos) : 1800;
        HayConfiguracion = true;
    }

    /// <summary>Guarda el tiempo maximo en "Enviando" conservando el resto de la configuracion tal como la devolvio el Servicio.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task GuardarConfiguracionAsync(CancellationToken ct)
    {
        if (!HayConfiguracion || _configuracion.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        int segundos = (int)Math.Clamp(Math.Round(TiempoMaximoEnviando ?? 1800m), MinimoEnviandoSegundos, MaximoEnviandoSegundos);
        Dictionary<string, JsonElement> cuerpo = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(_configuracion.GetRawText()) ?? new();
        cuerpo["tiempoMaximoEnviandoSegundos"] = JsonSerializer.SerializeToElement(segundos);
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Put, "/api/emergencias/configuracion", cuerpo, ct);
        if (ResolverAccion(r, Textos["Eme_ConfigGuardada"]))
        {
            JsonElement guardada = JsonLector.Hijo(r.Datos, "configuracion");
            if (guardada.ValueKind == JsonValueKind.Object)
            {
                AplicarConfiguracion(guardada);
            }
        }
    }

    private void AplicarModos(JsonElement modos)
    {
        ModoEmergencia = JsonLector.Booleano(modos, "emergencia");
        ModoEjercicio = JsonLector.Booleano(modos, "ejercicio");
        AvisoAceptado = JsonLector.Booleano(modos, "avisoAceptado");
    }

    private void AplicarCanales(JsonElement datos)
    {
        Canales.Clear();
        foreach (JsonElement c in JsonLector.Lista(datos, "canales"))
        {
            bool pausado = JsonLector.Booleano(c, "pausado");
            bool disponible = JsonLector.Booleano(c, "disponible");
            Canales.Add(new CanalEmergenciaVm
            {
                Id = JsonLector.Texto(c, "id"),
                Tipo = JsonLector.Texto(c, "tipo"),
                Naturaleza = JsonLector.Booleano(c, "esReal") ? Textos["Eme_CanalReal"] : Textos["Eme_CanalSimulado"],
                Estado = pausado ? Textos["Eme_CanalPausado"] : disponible ? Textos["Eme_CanalDisponible"] : Textos["Eme_CanalNoDisponible"],
                Causa = JsonLector.Texto(c, "causa"),
                Pausado = pausado
            });
        }
    }

    private void AplicarCola(JsonElement datos)
    {
        Cola.Clear();
        JsonElement cola = JsonLector.Hijo(datos, "cola");
        if (cola.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty p in cola.EnumerateObject())
        {
            Cola.Add(new ConteoColaVm(TextoEstado(p.Name), p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int n) ? n : 0));
        }
    }

    private void AplicarRetencion(JsonElement datos)
    {
        AvisosRetencion.Clear();
        foreach (JsonElement a in JsonLector.Lista(datos, "retencion"))
        {
            AvisosRetencion.Add(Textos.Formatear("Eme_Retencion", JsonLector.Texto(a, "incidente"), JsonLector.Entero(a, "dias")));
        }

        OnPropertyChanged(nameof(HayRetencion));
    }

    private static string ResumirSesion(JsonElement sesion)
    {
        if (sesion.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        string nombre = JsonLector.Texto(sesion, "nombre");
        string canal = JsonLector.Texto(sesion, "canal");
        string control = JsonLector.Texto(sesion, "estacionControl");
        return string.Join(" · ", new[] { nombre, canal, control }.Where(s => s.Length > 0));
    }

    private async Task CargarMensajesAsync(CancellationToken ct)
    {
        string consulta = "/api/emergencias/mensajes?tomar=200";
        if (!string.IsNullOrEmpty(FiltroEstado?.Valor))
        {
            consulta += "&estado=" + Uri.EscapeDataString(FiltroEstado.Valor);
        }

        ResultadoApi r = await Api.ObtenerAsync(consulta, ct);
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        Mensajes.Clear();
        foreach (JsonElement m in JsonLector.Lista(r.Datos))
        {
            Mensajes.Add(AMensajeVm(m));
        }

        bool filtrando = !string.IsNullOrEmpty(FiltroEstado?.Valor);
        EstaVacio = Mensajes.Count == 0 && !filtrando;
        SinCoincidencias = Mensajes.Count == 0 && filtrando;
        TotalTexto = Textos.Formatear("Eme_Total", Mensajes.Count);
    }

    private MensajeEmergenciaVm AMensajeVm(JsonElement m)
    {
        Guid.TryParse(JsonLector.Texto(m, "id"), out Guid id);
        string estado = JsonLector.Texto(m, "estado");
        string sentido = JsonLector.Texto(m, "direccion");
        string incidente = JsonLector.Texto(m, "incidente");
        if (JsonLector.Booleano(m, "ejercicio"))
        {
            incidente = (incidente + " " + Textos["Eme_Ejercicio"]).Trim();
        }

        string clave = "Eme_Sentido_" + sentido;
        string fecha = JsonLector.Texto(m, "actualizado");
        if (DateTimeOffset.TryParse(fecha, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f))
        {
            fecha = f.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        }

        return new MensajeEmergenciaVm
        {
            Id = id,
            Numero = JsonLector.Texto(m, "numero"),
            Formulario = JsonLector.Texto(m, "formulario"),
            Estado = TextoEstado(estado),
            EstadoCodigo = estado,
            Sentido = Textos[clave] == clave ? sentido : Textos[clave],
            Incidente = incidente,
            Actualizado = fecha,
            NoLeido = !JsonLector.Booleano(m, "leido")
        };
    }

    private async Task CargarFormulariosAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.ObtenerAsync("/api/emergencias/formularios?idioma=" + Uri.EscapeDataString(TextosEscritorio.Instancia.Idioma), ct);
        Formularios.Clear();
        if (r.Exito)
        {
            foreach (JsonElement f in JsonLector.Lista(r.Datos))
            {
                string titulo = JsonLector.Texto(f, "titulo");
                string codigo = JsonLector.Texto(f, "codigo");
                Formularios.Add(titulo.Length > 0 && titulo != codigo ? titulo + " (" + codigo + ")" : codigo);
            }
        }

        OnPropertyChanged(nameof(HayFormularios));
    }

    /// <summary>Acepta el aviso de uso y legal del modulo.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AceptarAvisoAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/aviso/aceptar", null, ct);
        if (ResolverAccion(r, Textos["Pan_Hecho"]))
        {
            AplicarModos(r.Datos);
        }
    }

    /// <summary>Activa o desactiva el modo emergencia. Activarlo exige pulsar dos veces (suspende tareas no esenciales).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AlternarEmergenciaAsync(CancellationToken ct)
    {
        bool activar = !ModoEmergencia;
        if (activar && !_confirmaEmergencia)
        {
            _confirmaEmergencia = true;
            MensajeEstado = Textos["Eme_ConfirmarEmergencia"];
            return;
        }

        _confirmaEmergencia = false;
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/modo/emergencia", new { activo = activar }, ct);
        if (ResolverAccion(r, Textos["Pan_Hecho"]))
        {
            AplicarModos(r.Datos);
        }
    }

    /// <summary>Activa o desactiva el modo ejercicio (practica: nada llega a canales reales).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AlternarEjercicioAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/modo/ejercicio", new { activo = !ModoEjercicio }, ct);
        if (ResolverAccion(r, Textos["Pan_Hecho"]))
        {
            AplicarModos(r.Datos);
        }
    }

    /// <summary>Procesa la cola de salida ahora.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ProcesarColaAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/cola/procesar", null, ct);
        if (ResolverAccion(r, Textos["Eme_ColaProcesada"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>Reanuda un canal en pausa.</summary>
    /// <param name="canal">Canal a reanudar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ReanudarCanalAsync(CanalEmergenciaVm? canal, CancellationToken ct)
    {
        if (canal is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/canales/" + Uri.EscapeDataString(canal.Id) + "/reanudar", null, ct);
        if (ResolverAccion(r, Textos["Pan_Hecho"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>Marca un borrador como listo para enviar.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task PonerListoAsync(MensajeEmergenciaVm? mensaje, CancellationToken ct) => AccionMensajeAsync(mensaje, "listo", ct);

    /// <summary>Devuelve a la cola un mensaje fallido.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task ReintentarAsync(MensajeEmergenciaVm? mensaje, CancellationToken ct) => AccionMensajeAsync(mensaje, "reintentar", ct);

    /// <summary>Cancela un mensaje que aun no se entrego.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task CancelarMensajeAsync(MensajeEmergenciaVm? mensaje, CancellationToken ct) => AccionMensajeAsync(mensaje, "cancelar", ct);

    private async Task AccionMensajeAsync(MensajeEmergenciaVm? mensaje, string accion, CancellationToken ct)
    {
        if (mensaje is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes/" + mensaje.Id.ToString("D") + "/" + accion, null, ct);
        if (ResolverAccion(r, Textos["Pan_Hecho"]))
        {
            await CargarMensajesAsync(ct);
        }
    }

    /// <summary>Marca un mensaje como leido.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task MarcarLeidoAsync(MensajeEmergenciaVm? mensaje, CancellationToken ct)
    {
        if (mensaje is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes/" + mensaje.Id.ToString("D") + "/leido", new { leido = true }, ct);
        if (ResolverAccion(r, Textos["Pan_Hecho"]))
        {
            await CargarMensajesAsync(ct);
        }
    }
}
