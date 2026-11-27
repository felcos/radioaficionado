using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Un formulario de emergencia que se puede rellenar (codigo y titulo localizado).</summary>
/// <param name="Codigo">Codigo del formulario (por ejemplo <c>ICS-213</c>).</param>
/// <param name="Texto">Titulo localizado con el codigo.</param>
public sealed record FormularioEmergenciaOpcionVm(string Codigo, string Texto);

/// <summary>Un campo editable de un formulario de emergencia, con el control que le corresponde por su tipo.</summary>
public sealed partial class CampoFormularioVm : ObservableObject
{
    /// <summary>Crea el campo.</summary>
    /// <param name="id">Identificador estable.</param>
    /// <param name="tipo">Tipo (<c>texto</c>, <c>textoLargo</c>, <c>numero</c>, <c>fecha</c>, <c>hora</c>, <c>fechaHora</c>, <c>seleccion</c>, <c>casilla</c>, <c>indicativo</c>, <c>telefono</c>).</param>
    /// <param name="etiqueta">Etiqueta localizada.</param>
    /// <param name="ayuda">Ayuda corta (puede estar vacia).</param>
    /// <param name="obligatorio">Es obligatorio para dejar el mensaje listo.</param>
    public CampoFormularioVm(string id, string tipo, string etiqueta, string ayuda, bool obligatorio)
    {
        Id = id;
        Tipo = tipo;
        Etiqueta = etiqueta;
        Ayuda = ayuda;
        Obligatorio = obligatorio;
        _valor = string.Empty;
    }

    /// <summary>Identificador estable del campo.</summary>
    public string Id { get; }

    /// <summary>Tipo del campo.</summary>
    public string Tipo { get; }

    /// <summary>Etiqueta localizada (con asterisco si es obligatorio).</summary>
    public string Etiqueta { get; }

    /// <summary>Ayuda corta.</summary>
    public string Ayuda { get; }

    /// <summary>Es obligatorio.</summary>
    public bool Obligatorio { get; }

    /// <summary>Longitud maxima del texto (0: sin limite).</summary>
    public int LongitudMaxima { get; init; }

    /// <summary>Valor minimo (solo numeros).</summary>
    public double? Minimo { get; init; }

    /// <summary>Valor maximo (solo numeros).</summary>
    public double? Maximo { get; init; }

    /// <summary>Opciones (solo campos de seleccion).</summary>
    public ObservableCollection<OpcionPanelVm> Opciones { get; } = new();

    /// <summary>El campo es de texto largo.</summary>
    public bool EsTextoLargo => Tipo == "textoLargo";

    /// <summary>El campo es una lista cerrada.</summary>
    public bool EsSeleccion => Tipo == "seleccion";

    /// <summary>El campo es una casilla.</summary>
    public bool EsCasilla => Tipo == "casilla";

    /// <summary>El campo es una linea de texto (todos los demas tipos).</summary>
    public bool EsTextoSimple => !EsTextoLargo && !EsSeleccion && !EsCasilla;

    /// <summary>Formato esperado, como pista dentro de la caja (vacio si no aplica).</summary>
    public string Marca => Tipo switch
    {
        "fecha" => "AAAA-MM-DD",
        "hora" => "HH:MM",
        "fechaHora" => "AAAA-MM-DDTHH:MM",
        "numero" => "0.0",
        _ => string.Empty
    };

    /// <summary>Valor escrito (texto), valor de la opcion o <c>true</c>/<c>false</c> en las casillas.</summary>
    [ObservableProperty]
    private string _valor;

    /// <summary>Opcion elegida (solo selecciones).</summary>
    [ObservableProperty]
    private OpcionPanelVm? _opcionElegida;

    /// <summary>Casilla marcada (solo casillas).</summary>
    [ObservableProperty]
    private bool _marcado;

    partial void OnOpcionElegidaChanged(OpcionPanelVm? value) => Valor = value?.Valor ?? string.Empty;

    partial void OnMarcadoChanged(bool value) => Valor = value ? "true" : "false";

    /// <summary>Pone un valor (y sincroniza la opcion o la casilla segun el tipo).</summary>
    /// <param name="valor">Valor a poner.</param>
    public void Poner(string valor)
    {
        if (EsSeleccion)
        {
            OpcionElegida = Opciones.FirstOrDefault(o => o.Valor == valor);
        }
        else if (EsCasilla)
        {
            Marcado = string.Equals(valor, "true", StringComparison.OrdinalIgnoreCase);
        }

        Valor = valor;
    }
}

/// <summary>
/// Panel de Emergencias de Escritorio, parte "formularios": elegir un formulario, rellenarlo, guardar el borrador y enviarlo.
/// Consume <c>/api/emergencias/*</c>. Enviar un mensaje real (fuera del modo ejercicio) exige doble pulsacion y el aviso de uso y
/// legal aceptado; en modo ejercicio nada llega a canales reales.
/// </summary>
public sealed partial class PanelEmergenciasFormulariosViewModel : PanelServicioBase
{
    private readonly ConfirmacionDoble _confirmacion = new();
    private bool _cargandoLista;
    private Guid? _borradorId;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    public PanelEmergenciasFormulariosViewModel(IClienteApiLocal api) : base(api)
    {
    }

    /// <summary>Formularios disponibles.</summary>
    public ObservableCollection<FormularioEmergenciaOpcionVm> Formularios { get; } = new();

    /// <summary>Campos del formulario elegido.</summary>
    public ObservableCollection<CampoFormularioVm> Campos { get; } = new();

    /// <summary>Formulario elegido.</summary>
    [ObservableProperty]
    private FormularioEmergenciaOpcionVm? _formularioElegido;

    /// <summary>El modulo del Servicio esta listo.</summary>
    [ObservableProperty]
    private bool _moduloListo;

    /// <summary>Texto cuando el modulo no esta listo.</summary>
    [ObservableProperty]
    private string _textoNoListo = string.Empty;

    /// <summary>El modo ejercicio esta activo (nada llega a canales reales).</summary>
    [ObservableProperty]
    private bool _modoEjercicio;

    /// <summary>Se acepto el aviso de uso y legal.</summary>
    [ObservableProperty]
    private bool _avisoAceptado;

    /// <summary>Descripcion del formulario elegido.</summary>
    [ObservableProperty]
    private string _descripcion = string.Empty;

    /// <summary>Se esta cargando la definicion del formulario.</summary>
    [ObservableProperty]
    private bool _cargandoDefinicion;

    /// <summary>Texto con el estado del borrador (guardado o sin guardar).</summary>
    [ObservableProperty]
    private string _textoBorrador = string.Empty;

    /// <summary>Hay un formulario elegido con campos que rellenar.</summary>
    public bool HayCampos => Campos.Count > 0;

    /// <summary>No hay formularios que elegir (estado vacio con explicacion).</summary>
    public bool SinFormularios => ModuloListo && Formularios.Count == 0;

    /// <summary>Falta aceptar el aviso de uso y legal.</summary>
    public bool FaltaAviso => ModuloListo && !AvisoAceptado;

    /// <summary>Aviso permanente del modo: ejercicio (seguro) o real (sale por canales reales).</summary>
    public string TextoModo => ModoEjercicio ? Textos["Efo_ModoEjercicio"] : Textos["Efo_ModoReal"];

    /// <summary>Identificador del borrador guardado (nulo si todavia no se guardo).</summary>
    public Guid? BorradorId => _borradorId;

    partial void OnModuloListoChanged(bool value)
    {
        OnPropertyChanged(nameof(SinFormularios));
        OnPropertyChanged(nameof(FaltaAviso));
    }

    partial void OnAvisoAceptadoChanged(bool value) => OnPropertyChanged(nameof(FaltaAviso));

    partial void OnModoEjercicioChanged(bool value)
    {
        OnPropertyChanged(nameof(TextoModo));
        _confirmacion.Reiniciar();
    }

    partial void OnFormularioElegidoChanged(FormularioEmergenciaOpcionVm? value)
    {
        if (!_cargandoLista && value is not null)
        {
            _ = CargarDefinicionAsync(value.Codigo, CancellationToken.None);
        }
    }

    private static string Etiqueta(JsonElement porIdioma, string idioma, string respaldo)
    {
        if (porIdioma.ValueKind != JsonValueKind.Object)
        {
            return respaldo;
        }

        string texto = JsonLector.Texto(porIdioma, idioma);
        if (texto.Length == 0)
        {
            texto = JsonLector.Texto(porIdioma, "es");
        }

        if (texto.Length == 0)
        {
            texto = porIdioma.EnumerateObject().Select(p => JsonLector.ComoTexto(p.Value)).FirstOrDefault(t => t.Length > 0) ?? string.Empty;
        }

        return texto.Length > 0 ? texto : respaldo;
    }

    /// <summary>Carga los modos y la lista de formularios.</summary>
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

        JsonElement modos = JsonLector.Hijo(estado.Datos, "modos");
        ModoEjercicio = JsonLector.Booleano(modos, "ejercicio");
        AvisoAceptado = JsonLector.Booleano(modos, "avisoAceptado");
        ModuloListo = JsonLector.Booleano(estado.Datos, "listo");
        if (!ModuloListo)
        {
            TextoNoListo = Textos.Formatear("Eme_NoListo", JsonLector.Texto(estado.Datos, "error"));
            Formularios.Clear();
            TerminarCarga();
            return;
        }

        TextoNoListo = string.Empty;
        ResultadoApi lista = await Api.ObtenerAsync("/api/emergencias/formularios?idioma=" + Uri.EscapeDataString(TextosEscritorio.Instancia.Idioma), ct);
        if (!lista.Exito)
        {
            FallarCarga(TextoDeFallo(lista));
            return;
        }

        string previo = FormularioElegido?.Codigo ?? string.Empty;
        _cargandoLista = true;
        Formularios.Clear();
        foreach (JsonElement f in JsonLector.Lista(lista.Datos))
        {
            string codigo = JsonLector.Texto(f, "codigo");
            string titulo = JsonLector.Texto(f, "titulo");
            Formularios.Add(new FormularioEmergenciaOpcionVm(codigo, titulo.Length > 0 && titulo != codigo ? titulo + " (" + codigo + ")" : codigo));
        }

        FormularioElegido = Formularios.FirstOrDefault(f => f.Codigo == previo);
        _cargandoLista = false;
        OnPropertyChanged(nameof(SinFormularios));
        TerminarCarga();
    }

    /// <summary>Carga la definicion de un formulario y prepara sus campos con los valores por defecto.</summary>
    /// <param name="codigo">Codigo del formulario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task CargarDefinicionAsync(string codigo, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        CargandoDefinicion = true;
        ResultadoApi r = await Api.ObtenerAsync("/api/emergencias/formularios/" + Uri.EscapeDataString(codigo), ct);
        CargandoDefinicion = false;
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        string idioma = TextosEscritorio.Instancia.Idioma;
        Descripcion = Etiqueta(JsonLector.Hijo(r.Datos, "descripcion"), idioma, string.Empty);
        Campos.Clear();
        _borradorId = null;
        TextoBorrador = string.Empty;
        _confirmacion.Reiniciar();
        foreach (JsonElement c in JsonLector.Lista(r.Datos, "campos"))
        {
            string id = JsonLector.Texto(c, "id");
            string etiqueta = Etiqueta(JsonLector.Hijo(c, "etiqueta"), idioma, id);
            bool obligatorio = JsonLector.Booleano(c, "obligatorio");
            CampoFormularioVm campo = new(id, JsonLector.Texto(c, "tipo"), obligatorio ? etiqueta + " *" : etiqueta, Etiqueta(JsonLector.Hijo(c, "ayuda"), idioma, string.Empty), obligatorio)
            {
                LongitudMaxima = (int)JsonLector.Entero(c, "longitudMaxima"),
                Minimo = JsonLector.Propiedad(c, "minimo", out JsonElement mn) && mn.ValueKind == JsonValueKind.Number ? mn.GetDouble() : null,
                Maximo = JsonLector.Propiedad(c, "maximo", out JsonElement mx) && mx.ValueKind == JsonValueKind.Number ? mx.GetDouble() : null
            };
            foreach (JsonElement o in JsonLector.Lista(c, "opciones"))
            {
                string valor = JsonLector.Texto(o, "valor");
                campo.Opciones.Add(new OpcionPanelVm(valor, Etiqueta(JsonLector.Hijo(o, "etiqueta"), idioma, valor)));
            }

            string predeterminado = JsonLector.Texto(c, "predeterminado");
            if (predeterminado.Length > 0)
            {
                campo.Poner(predeterminado);
            }

            Campos.Add(campo);
        }

        OnPropertyChanged(nameof(HayCampos));
    }

    /// <summary>Vacia los campos y olvida el borrador guardado.</summary>
    [RelayCommand]
    private void Limpiar()
    {
        foreach (CampoFormularioVm c in Campos)
        {
            c.Poner(string.Empty);
        }

        _borradorId = null;
        TextoBorrador = string.Empty;
        _confirmacion.Reiniciar();
        MensajeEstado = Textos["Efo_Limpio"];
    }

    private string? ValidarCampos()
    {
        List<string> faltan = Campos.Where(c => c.Obligatorio && !c.EsCasilla && string.IsNullOrWhiteSpace(c.Valor)).Select(c => c.Etiqueta.TrimEnd('*', ' ')).ToList();
        if (faltan.Count > 0)
        {
            return Textos.Formatear("Efo_FaltanObligatorios", string.Join(", ", faltan));
        }

        foreach (CampoFormularioVm c in Campos)
        {
            if (c.LongitudMaxima > 0 && (c.Valor?.Length ?? 0) > c.LongitudMaxima)
            {
                return Textos.Formatear("Efo_MuyLargo", c.Etiqueta.TrimEnd('*', ' '), c.LongitudMaxima);
            }

            if (c.Tipo == "numero" && !string.IsNullOrWhiteSpace(c.Valor))
            {
                if (!EntradaNumerica.TryDecimal(c.Valor, out double n) || (c.Minimo is double min && n < min) || (c.Maximo is double max && n > max))
                {
                    return Textos.Formatear("Efo_NumeroInvalido", c.Etiqueta.TrimEnd('*', ' '));
                }
            }
        }

        return null;
    }

    private Dictionary<string, string> ValoresActuales() =>
        Campos.Where(c => c.EsCasilla || !string.IsNullOrWhiteSpace(c.Valor))
            .ToDictionary(c => c.Id, c => c.EsCasilla && string.IsNullOrWhiteSpace(c.Valor) ? "false" : c.Valor.Trim(), StringComparer.Ordinal);

    private async Task<bool> GuardarBorradorInternoAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes",
            new { id = _borradorId, formulario = FormularioElegido?.Codigo, campos = ValoresActuales() }, ct);
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return false;
        }

        _borradorId = Guid.TryParse(JsonLector.Texto(r.Datos, "id"), out Guid id) ? id : _borradorId;
        TextoBorrador = Textos.Formatear("Efo_BorradorGuardado", JsonLector.Texto(r.Datos, "numero"));
        return true;
    }

    /// <summary>Guarda el formulario como borrador (no se envia nada).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task GuardarBorradorAsync(CancellationToken ct)
    {
        if (FormularioElegido is null)
        {
            MensajeEstado = Textos["Efo_ElijaFormulario"];
            return;
        }

        if (await GuardarBorradorInternoAsync(ct))
        {
            MensajeEstado = Textos["Efo_BorradorOk"];
        }
    }

    /// <summary>
    /// Guarda el formulario, lo marca listo y procesa la cola. Fuera del modo ejercicio sale por canales reales: exige el aviso
    /// aceptado y pulsar dos veces.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task EnviarAsync(CancellationToken ct)
    {
        if (FormularioElegido is null)
        {
            MensajeEstado = Textos["Efo_ElijaFormulario"];
            return;
        }

        string? error = ValidarCampos();
        if (error is not null)
        {
            _confirmacion.Reiniciar();
            MensajeEstado = error;
            return;
        }

        if (!AvisoAceptado)
        {
            MensajeEstado = Textos["Eme_AvisoPendiente"];
            return;
        }

        if (!ModoEjercicio && !_confirmacion.Confirmada("enviar:" + FormularioElegido.Codigo))
        {
            MensajeEstado = Textos["Efo_ConfirmarEnvioReal"];
            return;
        }

        _confirmacion.Reiniciar();
        if (!await GuardarBorradorInternoAsync(ct))
        {
            return;
        }

        ResultadoApi listo = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes/" + _borradorId!.Value.ToString("D") + "/listo", null, ct);
        if (!listo.Exito)
        {
            MensajeEstado = TextoDeFallo(listo);
            return;
        }

        ResultadoApi cola = await Api.EnviarAsync(HttpMethod.Post, "/api/emergencias/cola/procesar", null, ct);
        if (ResolverAccion(cola, ModoEjercicio ? Textos["Efo_EnviadoEjercicio"] : Textos["Efo_Enviado"]))
        {
            foreach (CampoFormularioVm c in Campos)
            {
                c.Poner(string.Empty);
            }

            _borradorId = null;
            TextoBorrador = string.Empty;
        }
    }
}
