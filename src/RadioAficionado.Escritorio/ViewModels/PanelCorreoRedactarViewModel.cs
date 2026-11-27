using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Una plantilla de mensaje de correo de radio.</summary>
public sealed class PlantillaCorreoVm
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; init; }

    /// <summary>Nombre.</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Categoria (puede estar vacia).</summary>
    public string Categoria { get; init; } = string.Empty;

    /// <summary>Es una plantilla de fabrica (no se edita: se oculta).</summary>
    public bool DeFabrica { get; init; }

    /// <summary>Nombres de los campos <c>{{campo}}</c> que hay que rellenar.</summary>
    public IReadOnlyList<string> Campos { get; init; } = Array.Empty<string>();

    /// <summary>Texto de la lista: categoria, nombre y marca de fabrica.</summary>
    public string Texto => (Categoria.Length > 0 ? Categoria + " · " : string.Empty) + Nombre;
}

/// <summary>Un valor que el usuario escribe para un campo de una plantilla.</summary>
public sealed partial class ValorPlantillaVm : ObservableObject
{
    /// <summary>Crea el valor.</summary>
    /// <param name="campo">Nombre del campo.</param>
    public ValorPlantillaVm(string campo)
    {
        Campo = campo;
        _valor = string.Empty;
    }

    /// <summary>Nombre del campo de la plantilla.</summary>
    public string Campo { get; }

    /// <summary>Valor escrito.</summary>
    [ObservableProperty]
    private string _valor;
}

/// <summary>Un contacto de la libreta de direcciones de correo.</summary>
public sealed class ContactoCorreoVm
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; init; }

    /// <summary>Nombre.</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Direccion (indicativo o correo).</summary>
    public string Direccion { get; init; } = string.Empty;

    /// <summary>Texto de la lista: nombre y direccion.</summary>
    public string Texto => Nombre.Length > 0 ? Nombre + " <" + Direccion + ">" : Direccion;
}

/// <summary>
/// Panel de Correo de radio (Winlink) de Escritorio, parte "redactar": escribir un mensaje con plantillas y libreta de contactos,
/// guardar el borrador, estimar el tiempo de envio y ponerlo en la cola de salida. Poner en la cola NO transmite: la transmision
/// ocurre al iniciar la sesion en el panel de Correo (que pide doble pulsacion y aviso legal). Si el mensaje supera el umbral de
/// aviso de tamano, hay que pulsar de nuevo para confirmar.
/// </summary>
public sealed partial class PanelCorreoRedactarViewModel : PanelServicioBase
{
    private static readonly Regex _direccion = new(@"^([A-Za-z0-9]{1,3}[0-9][A-Za-z0-9]{0,3}[A-Za-z](-[0-9]{1,2})?|[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly char[] _separadores = { ',', ';', ' ', '\n', '\r', '\t' };

    private readonly ConfirmacionDoble _confirmacion = new();
    private List<ContactoCorreoVm> _todosContactos = new();
    private Guid? _borradorId;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    public PanelCorreoRedactarViewModel(IClienteApiLocal api) : base(api)
    {
    }

    /// <summary>Plantillas disponibles.</summary>
    public ObservableCollection<PlantillaCorreoVm> Plantillas { get; } = new();

    /// <summary>Campos de la plantilla elegida.</summary>
    public ObservableCollection<ValorPlantillaVm> ValoresPlantilla { get; } = new();

    /// <summary>Contactos visibles (segun la busqueda).</summary>
    public ObservableCollection<ContactoCorreoVm> Contactos { get; } = new();

    /// <summary>Plantilla elegida.</summary>
    [ObservableProperty]
    private PlantillaCorreoVm? _plantillaElegida;

    /// <summary>El buzon esta disponible.</summary>
    [ObservableProperty]
    private bool _moduloListo = true;

    /// <summary>Destinatarios separados por coma.</summary>
    [ObservableProperty]
    private string _destinos = string.Empty;

    /// <summary>Destinatarios en copia, separados por coma.</summary>
    [ObservableProperty]
    private string _copia = string.Empty;

    /// <summary>Asunto del mensaje.</summary>
    [ObservableProperty]
    private string _asunto = string.Empty;

    /// <summary>Cuerpo del mensaje.</summary>
    [ObservableProperty]
    private string _cuerpo = string.Empty;

    /// <summary>Texto con el estado del borrador (guardado o sin guardar).</summary>
    [ObservableProperty]
    private string _textoBorrador = string.Empty;

    /// <summary>Estimacion de tamano y tiempo por modo, en texto.</summary>
    [ObservableProperty]
    private string _textoEstimacion = string.Empty;

    /// <summary>Busqueda de contactos.</summary>
    [ObservableProperty]
    private string _busquedaContacto = string.Empty;

    /// <summary>Nombre del contacto nuevo.</summary>
    [ObservableProperty]
    private string _contactoNombre = string.Empty;

    /// <summary>Direccion del contacto nuevo.</summary>
    [ObservableProperty]
    private string _contactoDireccion = string.Empty;

    /// <summary>Nombre de la plantilla nueva.</summary>
    [ObservableProperty]
    private string _plantillaNombre = string.Empty;

    /// <summary>Categoria de la plantilla nueva.</summary>
    [ObservableProperty]
    private string _plantillaCategoria = string.Empty;

    /// <summary>No hay plantillas (estado vacio con explicacion).</summary>
    public bool SinPlantillas => EstaCargado && Plantillas.Count == 0;

    /// <summary>La libreta no tiene contactos.</summary>
    public bool SinContactos => EstaCargado && _todosContactos.Count == 0;

    /// <summary>Hay contactos pero la busqueda no devuelve ninguno.</summary>
    public bool ContactosSinCoincidencias => _todosContactos.Count > 0 && Contactos.Count == 0;

    /// <summary>La plantilla elegida tiene campos que rellenar.</summary>
    public bool HayCamposPlantilla => ValoresPlantilla.Count > 0;

    /// <summary>Identificador del borrador guardado (nulo si todavia no se guardo).</summary>
    public Guid? BorradorId => _borradorId;

    partial void OnBusquedaContactoChanged(string value) => FiltrarContactos();

    partial void OnDestinosChanged(string value) => _confirmacion.Reiniciar();

    partial void OnCuerpoChanged(string value) => _confirmacion.Reiniciar();

    partial void OnAsuntoChanged(string value) => _confirmacion.Reiniciar();

    partial void OnPlantillaElegidaChanged(PlantillaCorreoVm? value)
    {
        ValoresPlantilla.Clear();
        if (value is not null)
        {
            foreach (string campo in value.Campos)
            {
                ValoresPlantilla.Add(new ValorPlantillaVm(campo));
            }
        }

        OnPropertyChanged(nameof(HayCamposPlantilla));
    }

    private void FiltrarContactos()
    {
        string q = (BusquedaContacto ?? string.Empty).Trim();
        Contactos.Clear();
        foreach (ContactoCorreoVm c in _todosContactos.Where(c => q.Length == 0
            || c.Nombre.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Direccion.Contains(q, StringComparison.OrdinalIgnoreCase)))
        {
            Contactos.Add(c);
        }

        OnPropertyChanged(nameof(ContactosSinCoincidencias));
    }

    /// <summary>Carga las plantillas y la libreta de contactos.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        ResultadoApi p = await Api.ObtenerAsync("/api/correo/plantillas", ct);
        if (!p.Exito)
        {
            ModuloListo = p.Estado != 503;
            FallarCarga(p.Estado == 503 ? Textos["Err_modulo_no_disponible"] : TextoDeFallo(p));
            return;
        }

        ModuloListo = true;
        Guid? previa = PlantillaElegida?.Id;
        Plantillas.Clear();
        foreach (JsonElement e in JsonLector.Lista(p.Datos))
        {
            Guid.TryParse(JsonLector.Texto(e, "id"), out Guid id);
            Plantillas.Add(new PlantillaCorreoVm
            {
                Id = id,
                Nombre = JsonLector.Texto(e, "nombre"),
                Categoria = JsonLector.Texto(e, "categoria"),
                DeFabrica = JsonLector.Booleano(e, "deFabrica"),
                Campos = JsonLector.Lista(e, "campos").Select(JsonLector.ComoTexto).Where(t => t.Length > 0).ToList()
            });
        }

        PlantillaElegida = Plantillas.FirstOrDefault(x => x.Id == previa);
        await CargarContactosAsync(ct);
        OnPropertyChanged(nameof(SinPlantillas));
        TerminarCarga();
        OnPropertyChanged(nameof(SinPlantillas));
        OnPropertyChanged(nameof(SinContactos));
    }

    private async Task CargarContactosAsync(CancellationToken ct)
    {
        ResultadoApi c = await Api.ObtenerAsync("/api/correo/contactos?todos=true", ct);
        _todosContactos = new List<ContactoCorreoVm>();
        if (c.Exito)
        {
            foreach (JsonElement e in JsonLector.Lista(c.Datos))
            {
                Guid.TryParse(JsonLector.Texto(e, "id"), out Guid id);
                _todosContactos.Add(new ContactoCorreoVm { Id = id, Nombre = JsonLector.Texto(e, "nombre"), Direccion = JsonLector.Texto(e, "direccion") });
            }
        }

        FiltrarContactos();
        OnPropertyChanged(nameof(SinContactos));
    }

    /// <summary>Rellena asunto y cuerpo con la plantilla elegida y los valores escritos (el Servicio guarda el borrador).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AplicarPlantillaAsync(CancellationToken ct)
    {
        if (PlantillaElegida is null)
        {
            MensajeEstado = Textos["Crd_ElijaPlantilla"];
            return;
        }

        Dictionary<string, string> valores = ValoresPlantilla.Where(v => !string.IsNullOrWhiteSpace(v.Valor)).ToDictionary(v => v.Campo, v => v.Valor.Trim(), StringComparer.OrdinalIgnoreCase);
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/plantillas/" + PlantillaElegida.Id.ToString("D") + "/aplicar", new { valores }, ct);
        if (!ResolverAccion(r, Textos["Crd_PlantillaAplicada"]))
        {
            return;
        }

        Asunto = JsonLector.Texto(r.Datos, "asunto");
        Cuerpo = JsonLector.Texto(r.Datos, "cuerpo");
        _borradorId = Guid.TryParse(JsonLector.Texto(r.Datos, "id"), out Guid id) ? id : null;
        TextoBorrador = _borradorId is null ? string.Empty : Textos["Crd_BorradorGuardado"];
    }

    /// <summary>Anade un contacto de la libreta a los destinatarios (sin repetirlo).</summary>
    /// <param name="contacto">Contacto.</param>
    [RelayCommand]
    private void AnadirDestinatario(ContactoCorreoVm? contacto)
    {
        if (contacto is null || string.IsNullOrWhiteSpace(contacto.Direccion))
        {
            return;
        }

        List<string> actuales = Trocear(Destinos);
        if (!actuales.Contains(contacto.Direccion, StringComparer.OrdinalIgnoreCase))
        {
            actuales.Add(contacto.Direccion);
        }

        Destinos = string.Join(", ", actuales);
    }

    /// <summary>Guarda un contacto nuevo en la libreta.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task GuardarContactoAsync(CancellationToken ct)
    {
        string direccion = (ContactoDireccion ?? string.Empty).Trim();
        if (!_direccion.IsMatch(direccion))
        {
            MensajeEstado = Textos["Crd_DireccionInvalida"];
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/contactos", new { nombre = (ContactoNombre ?? string.Empty).Trim(), direccion }, ct);
        if (ResolverAccion(r, Textos["Crd_ContactoGuardado"]))
        {
            ContactoNombre = string.Empty;
            ContactoDireccion = string.Empty;
            await CargarContactosAsync(ct);
        }
    }

    /// <summary>Borra un contacto de la libreta.</summary>
    /// <param name="contacto">Contacto.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task BorrarContactoAsync(ContactoCorreoVm? contacto, CancellationToken ct)
    {
        if (contacto is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/correo/contactos/" + contacto.Id.ToString("D"), null, ct);
        if (ResolverAccion(r, Textos["Crd_ContactoBorrado"]))
        {
            await CargarContactosAsync(ct);
        }
    }

    /// <summary>Guarda el mensaje actual como plantilla propia.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task GuardarComoPlantillaAsync(CancellationToken ct)
    {
        string nombre = (PlantillaNombre ?? string.Empty).Trim();
        if (nombre.Length == 0 || nombre.Length > 80)
        {
            MensajeEstado = Textos["Crd_NombrePlantillaInvalido"];
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/plantillas",
            new { nombre, categoria = (PlantillaCategoria ?? string.Empty).Trim(), asunto = Asunto ?? string.Empty, cuerpo = Cuerpo ?? string.Empty }, ct);
        if (ResolverAccion(r, Textos["Crd_PlantillaGuardada"]))
        {
            PlantillaNombre = string.Empty;
            PlantillaCategoria = string.Empty;
            await CargarAsync(ct);
        }
    }

    /// <summary>Borra una plantilla propia (u oculta una de fabrica).</summary>
    /// <param name="plantilla">Plantilla.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task BorrarPlantillaAsync(PlantillaCorreoVm? plantilla, CancellationToken ct)
    {
        if (plantilla is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/correo/plantillas/" + plantilla.Id.ToString("D"), null, ct);
        if (ResolverAccion(r, JsonLector.Texto(r.Datos, "resultado") == "Ocultada" ? Textos["Crd_PlantillaOculta"] : Textos["Crd_PlantillaBorrada"]))
        {
            await CargarAsync(ct);
        }
    }

    private static List<string> Trocear(string? texto) =>
        (texto ?? string.Empty).Split(_separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private string? Validar(out List<string> destinos, out List<string> copia)
    {
        destinos = Trocear(Destinos);
        copia = Trocear(Copia);
        if (destinos.Count == 0)
        {
            return Textos["Crd_SinDestinatario"];
        }

        string? mala = destinos.Concat(copia).FirstOrDefault(d => d.Length > 120 || !_direccion.IsMatch(d));
        if (mala is not null)
        {
            return Textos.Formatear("Crd_DestinatarioInvalido", mala);
        }

        return string.IsNullOrWhiteSpace(Asunto) && string.IsNullOrWhiteSpace(Cuerpo) ? Textos["Crd_MensajeVacio"] : null;
    }

    private object CuerpoMensaje(List<string> destinos, List<string> copia) =>
        new { id = _borradorId, destinos, copia, asunto = (Asunto ?? string.Empty).Trim(), cuerpo = Cuerpo ?? string.Empty };

    /// <summary>Guarda el mensaje como borrador (no se pone en la cola).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task GuardarBorradorAsync(CancellationToken ct)
    {
        List<string> destinos = Trocear(Destinos);
        List<string> copia = Trocear(Copia);
        if (string.IsNullOrWhiteSpace(Asunto) && string.IsNullOrWhiteSpace(Cuerpo) && destinos.Count == 0)
        {
            MensajeEstado = Textos["Crd_MensajeVacio"];
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/mensajes", CuerpoMensaje(destinos, copia), ct);
        if (ResolverAccion(r, Textos["Crd_BorradorOk"]))
        {
            _borradorId = Guid.TryParse(JsonLector.Texto(r.Datos, "id"), out Guid id) ? id : _borradorId;
            TextoBorrador = Textos["Crd_BorradorGuardado"];
        }
    }

    /// <summary>Estima el tamano del mensaje y el tiempo de envio por cada modo de radio.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task EstimarAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/estimar", new { cuerpo = Cuerpo ?? string.Empty }, ct);
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        string tiempos = string.Join(" · ", JsonLector.Lista(r.Datos, "estimaciones")
            .Select(e => JsonLector.Texto(e, "modo") + " " + (JsonLector.Entero(e, "segundos") / 60.0).ToString("0.#", CultureInfo.CurrentCulture) + " min"));
        TextoEstimacion = Textos.Formatear(JsonLector.Booleano(r.Datos, "superaMaximo") ? "Crd_EstimacionExcede" : "Crd_Estimacion",
            JsonLector.Entero(r.Datos, "tamano").ToString(CultureInfo.CurrentCulture), tiempos);
    }

    /// <summary>
    /// Pone el mensaje en la cola de salida. No transmite (eso ocurre al iniciar la sesion). Si supera el umbral de aviso de tamano
    /// hay que pulsar otra vez para confirmar.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task PonerEnColaAsync(CancellationToken ct)
    {
        string? error = Validar(out List<string> destinos, out List<string> copia);
        if (error is not null)
        {
            MensajeEstado = error;
            return;
        }

        bool confirmar = _confirmacion.Pendiente;
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar?confirmarAviso=" + (confirmar ? "true" : "false"), CuerpoMensaje(destinos, copia), ct);
        if (!r.Exito)
        {
            _confirmacion.Reiniciar();
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        if (JsonLector.Booleano(r.Datos, "requiereConfirmacion") && !JsonLector.Booleano(r.Datos, "encolado"))
        {
            _confirmacion.Confirmada("encolar");
            MensajeEstado = Textos.Formatear("Crd_ConfirmarTamano", JsonLector.Entero(r.Datos, "tamano").ToString(CultureInfo.CurrentCulture));
            return;
        }

        _confirmacion.Reiniciar();
        MensajeEstado = Textos["Crd_EnCola"];
        Destinos = string.Empty;
        Copia = string.Empty;
        Asunto = string.Empty;
        Cuerpo = string.Empty;
        _borradorId = null;
        TextoBorrador = string.Empty;
        TextoEstimacion = string.Empty;
        _confirmacion.Reiniciar();
    }

    /// <summary>Vacia el mensaje y olvida el borrador guardado.</summary>
    [RelayCommand]
    private void Limpiar()
    {
        Destinos = string.Empty;
        Copia = string.Empty;
        Asunto = string.Empty;
        Cuerpo = string.Empty;
        _borradorId = null;
        TextoBorrador = string.Empty;
        TextoEstimacion = string.Empty;
        _confirmacion.Reiniciar();
        MensajeEstado = Textos["Crd_Limpio"];
    }
}
