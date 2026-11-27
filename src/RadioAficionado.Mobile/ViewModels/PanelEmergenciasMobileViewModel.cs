using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Formulario en la lista de seleccion.</summary>
/// <param name="Definicion">Definicion del formulario.</param>
/// <param name="Titulo">Titulo traducido.</param>
/// <param name="Descripcion">Descripcion traducida.</param>
public sealed record FormularioItem(FormularioEmergenciaMovil Definicion, string Titulo, string Descripcion)
{
    /// <summary>Codigo del formulario.</summary>
    public string Codigo => Definicion.Codigo;
}

/// <summary>Opcion de una lista de un campo (valor estable y texto traducido).</summary>
/// <param name="Valor">Valor que se guarda.</param>
/// <param name="Texto">Texto que ve el usuario.</param>
public sealed record OpcionCampo(string Valor, string Texto);

/// <summary>Campo del formulario que se esta rellenando.</summary>
public sealed partial class CampoItem : ObservableObject
{
    /// <summary>Crea el campo.</summary>
    /// <param name="definicion">Definicion.</param>
    /// <param name="etiqueta">Etiqueta traducida.</param>
    /// <param name="obligatorioTexto">Texto traducido de "obligatorio" (vacio si no lo es).</param>
    /// <param name="opciones">Opciones traducidas (vacias si es texto libre).</param>
    /// <param name="sugerencia">Ayuda de formato traducida (por ejemplo <c>AAAA-MM-DD</c>); vacia si el tipo no la necesita.</param>
    public CampoItem(CampoFormularioMovil definicion, string etiqueta, string obligatorioTexto, IReadOnlyList<OpcionCampo> opciones, string sugerencia = "")
    {
        Definicion = definicion;
        Etiqueta = etiqueta;
        ObligatorioTexto = obligatorioTexto;
        Opciones = opciones;
        Sugerencia = sugerencia;
    }

    /// <summary>Definicion.</summary>
    public CampoFormularioMovil Definicion { get; }

    /// <summary>Identificador del campo.</summary>
    public string Id => Definicion.Id;

    /// <summary>Etiqueta traducida.</summary>
    public string Etiqueta { get; }

    /// <summary>"Obligatorio" traducido o vacio.</summary>
    public string ObligatorioTexto { get; }

    /// <summary>Ayuda de formato (marca de agua del campo); vacia si no hace falta.</summary>
    public string Sugerencia { get; }

    /// <summary>Longitud maxima.</summary>
    public int Maximo => Definicion.Maximo;

    /// <summary>true para texto largo.</summary>
    public bool Multilinea => Definicion.Multilinea;

    /// <summary>Opciones de la lista.</summary>
    public IReadOnlyList<OpcionCampo> Opciones { get; }

    /// <summary>true si el campo es una lista.</summary>
    public bool EsLista => Opciones.Count > 0;

    /// <summary>true si es texto libre.</summary>
    public bool EsTexto => Opciones.Count == 0;

    /// <summary>Valor escrito (texto libre).</summary>
    [ObservableProperty]
    private string _valor = string.Empty;

    /// <summary>Opcion elegida (lista).</summary>
    [ObservableProperty]
    private OpcionCampo? _opcionElegida;

    /// <summary>Mensaje de error del campo (vacio si no hay).</summary>
    [ObservableProperty]
    private string _error = string.Empty;

    /// <summary>Valor que se guarda: la opcion elegida o el texto.</summary>
    public string ValorFinal => EsLista ? OpcionElegida?.Valor ?? string.Empty : Valor;

    partial void OnOpcionElegidaChanged(OpcionCampo? value)
    {
        Valor = value?.Valor ?? string.Empty;
    }
}

/// <summary>Mensaje de la cola tal como se muestra.</summary>
public sealed class MensajeColaItem
{
    /// <summary>Crea el elemento.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="textos">Textos.</param>
    public MensajeColaItem(MensajeEmergenciaMovil mensaje, TextosMovil textos)
    {
        Mensaje = mensaje;
        FormularioDef = FormulariosEmergenciaMovil.Buscar(mensaje.Formulario);
        Titulo = FormularioDef is null ? mensaje.Formulario : FormularioDef.Titulo(textos.Idioma);
        Resumen = Titulo + " · " + mensaje.CreadoUtc.ToString("yyyy-MM-dd HH:mm") + " UTC";
        EstadoTexto = textos["emerg.estado." + mensaje.Estado.ToString().ToLowerInvariant()];
        Icono = mensaje.Estado switch
        {
            EstadoMensajeCola.Pendiente => "⏳",
            EstadoMensajeCola.Enviado => "✔",
            EstadoMensajeCola.Fallido => "⚠",
            _ => "✕"
        };
        PuedeCancelar = mensaje.Estado is EstadoMensajeCola.Pendiente or EstadoMensajeCola.Fallido;
        PuedeReintentar = mensaje.Estado == EstadoMensajeCola.Fallido;
        AccionCancelar = textos.Formato("emerg.cancelarMensaje", Titulo);
        AccionReintentar = textos.Formato("emerg.reintentarMensaje", Titulo);
    }

    /// <summary>Mensaje de la cola.</summary>
    public MensajeEmergenciaMovil Mensaje { get; }

    /// <summary>Definicion del formulario (null si ya no existe).</summary>
    public FormularioEmergenciaMovil? FormularioDef { get; }

    /// <summary>Identificador.</summary>
    public Guid Id => Mensaje.Id;

    /// <summary>Titulo del formulario.</summary>
    public string Titulo { get; }

    /// <summary>Titulo y hora.</summary>
    public string Resumen { get; }

    /// <summary>Estado en texto (el estado no depende solo del color).</summary>
    public string EstadoTexto { get; }

    /// <summary>Icono del estado.</summary>
    public string Icono { get; }

    /// <summary>true si se puede cancelar.</summary>
    public bool PuedeCancelar { get; }

    /// <summary>true si se puede reintentar.</summary>
    public bool PuedeReintentar { get; }

    /// <summary>Nombre accesible del boton cancelar.</summary>
    public string AccionCancelar { get; }

    /// <summary>Nombre accesible del boton reintentar.</summary>
    public string AccionReintentar { get; }
}

/// <summary>
/// Emergencias en el movil: formularios normalizados, borrador automatico y cola de mensajes que se guarda en el telefono antes de
/// enviarse. Sin conexion el mensaje queda guardado y sale solo al volver la conexion. No sustituye a los servicios de emergencia.
/// </summary>
public partial class PanelEmergenciasMobileViewModel : ViewModelBase
{
    private readonly ColaEmergenciasMovil _cola;
    private readonly IClienteApiMovil _api;
    private readonly IClienteRelay _relay;
    private readonly IHiloUi _ui;
    private bool _restaurando;

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Formularios disponibles.</summary>
    public IReadOnlyList<FormularioItem> Formularios { get; private set; }

    /// <summary>Campos del formulario elegido.</summary>
    public ObservableCollection<CampoItem> Campos { get; } = new();

    /// <summary>Cola de mensajes (mas recientes primero).</summary>
    public ObservableCollection<MensajeColaItem> Cola { get; } = new();

    /// <summary>Formulario elegido.</summary>
    [ObservableProperty]
    private FormularioItem? _formularioElegido;

    /// <summary>La cola esta vacia.</summary>
    [ObservableProperty]
    private bool _colaVacia = true;

    /// <summary>Hay un envio en curso.</summary>
    [ObservableProperty]
    private bool _enviando;

    /// <summary>No hay conexion con el servidor: los mensajes se guardan y salen al volver.</summary>
    [ObservableProperty]
    private bool _sinConexion;

    /// <summary>Texto con la cantidad de pendientes.</summary>
    [ObservableProperty]
    private string _pendientesTexto = string.Empty;

    /// <summary>Texto sobre como se guardan los mensajes en el telefono (cifrados o no).</summary>
    [ObservableProperty]
    private string _cifradoTexto = string.Empty;

    /// <summary>true si los mensajes se guardan cifrados.</summary>
    [ObservableProperty]
    private bool _cifradoActivo;

    /// <summary>true si hay que avisar de que los mensajes se guardan sin cifrar (solo tras comprobar el almacen seguro).</summary>
    [ObservableProperty]
    private bool _cifradoAviso;

    /// <summary>true si la cola cifrada no se puede abrir: hay que avisar de que lo nuevo vive solo en memoria (icono y texto, no solo color).</summary>
    [ObservableProperty]
    private bool _datosIlegiblesAviso;

    /// <summary>Texto del aviso de cola ilegible (vacio si no aplica).</summary>
    [ObservableProperty]
    private string _datosIlegiblesTexto = string.Empty;

    /// <summary>Resultado de la ultima accion.</summary>
    [ObservableProperty]
    private string _mensaje = string.Empty;

    /// <summary>Error de la ultima accion.</summary>
    [ObservableProperty]
    private string _errorTexto = string.Empty;

    /// <summary>Crea el panel.</summary>
    /// <param name="cola">Cola local.</param>
    /// <param name="api">Cliente de la API movil.</param>
    /// <param name="relay">Cliente del relay (estado de la conexion).</param>
    /// <param name="textos">Textos.</param>
    /// <param name="ui">Hilo de la interfaz.</param>
    public PanelEmergenciasMobileViewModel(ColaEmergenciasMovil cola, IClienteApiMovil api, IClienteRelay relay, TextosMovil textos, IHiloUi ui)
    {
        _cola = cola ?? throw new ArgumentNullException(nameof(cola));
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        Formularios = ConstruirFormularios();
        SinConexion = _relay.Estado != EstadoConexionRelay.Conectado;
        _cola.Cambiado += () => _ui.Publicar(RefrescarCola);
        _relay.EstadoCambiado += OnEstadoConexion;
        Textos.PropertyChanged += (_, _) => _ui.Publicar(() =>
        {
            string? codigo = FormularioElegido?.Codigo;
            Formularios = ConstruirFormularios();
            OnPropertyChanged(nameof(Formularios));
            RefrescarCola();
            ActualizarTextoCifrado();
            FormularioElegido = Formularios.FirstOrDefault(f => f.Codigo == codigo) ?? Formularios.FirstOrDefault();
        });
        RefrescarCola();
        FormularioElegido = Formularios.FirstOrDefault();
        _ = IniciarColaAsync();
    }

    /// <summary>Tarea de inicio de la cola (clave de cifrado y lectura de lo guardado). Las pruebas la esperan.</summary>
    public Task InicioCola { get; private set; } = Task.CompletedTask;

    private Task IniciarColaAsync()
    {
        InicioCola = IniciarColaInternaAsync();
        return InicioCola;
    }

    private async Task IniciarColaInternaAsync()
    {
        try
        {
            await _cola.InicializarAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Degradacion elegante: sin clave los mensajes se guardan como antes y el panel lo dice.
        }

        _ui.Publicar(RestaurarTrasInicioCola);
    }

    private void RestaurarTrasInicioCola()
    {
        RefrescarCola();
        ActualizarTextoCifrado();
        // El borrador y la cola cifrados solo se pueden leer cuando ya hay clave: se restaura el borrador si el usuario aun no ha escrito.
        if (_cola.UsaProtector && FormularioElegido is not null && Campos.All(c => string.IsNullOrEmpty(c.Valor)))
        {
            OnFormularioElegidoChanged(FormularioElegido);
        }
    }

    private void ActualizarTextoCifrado()
    {
        CifradoActivo = _cola.Cifrada;
        CifradoAviso = !_cola.Cifrada;
        CifradoTexto = _cola.Cifrada ? Textos["emerg.cifrado.activo"] : Textos["emerg.cifrado.noDisponible"];
        ActualizarAvisoIlegible();
    }

    private void ActualizarAvisoIlegible()
    {
        DatosIlegiblesAviso = _cola.DatosIlegibles;
        DatosIlegiblesTexto = _cola.DatosIlegibles ? Textos["emerg.ilegible.aviso"] : string.Empty;
    }

    private IReadOnlyList<FormularioItem> ConstruirFormularios()
        => FormulariosEmergenciaMovil.Todos.Select(f => new FormularioItem(f, f.Titulo(Textos.Idioma), f.Descripcion(Textos.Idioma))).ToList();

    private void OnEstadoConexion(EstadoConexionRelay estado)
    {
        bool conectado = estado == EstadoConexionRelay.Conectado;
        _ui.Publicar(() => SinConexion = !conectado);
        if (conectado && _cola.Pendientes > 0)
        {
            _ = ProcesarSeguroAsync();
        }
    }

    private async Task ProcesarSeguroAsync()
    {
        try
        {
            await ProcesarColaAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _ui.Publicar(() => ErrorTexto = Textos["api.error.generico"]);
        }
    }

    /// <summary>Al elegir un formulario se construyen sus campos y se restaura el borrador.</summary>
    /// <param name="value">Formulario.</param>
    partial void OnFormularioElegidoChanged(FormularioItem? value)
    {
        foreach (CampoItem anterior in Campos)
        {
            anterior.PropertyChanged -= OnCampoCambiado;
        }

        Campos.Clear();
        ErrorTexto = string.Empty;
        if (value is null)
        {
            return;
        }

        _restaurando = true;
        try
        {
            IReadOnlyDictionary<string, string> borrador = _cola.LeerBorrador(value.Codigo);
            foreach (CampoFormularioMovil def in value.Definicion.Campos)
            {
                List<OpcionCampo> opciones = def.Opciones is null
                    ? new List<OpcionCampo>()
                    : def.Opciones.Select(o => new OpcionCampo(o, def.EtiquetaOpcion(o, Textos.Idioma))).ToList();
                string sugerencia = def.ClaveSugerencia is null ? string.Empty : Textos[def.ClaveSugerencia];
                CampoItem campo = new(def, def.Etiqueta(Textos.Idioma), def.Obligatorio ? Textos["emerg.obligatorio"] : string.Empty, opciones, sugerencia);
                if (borrador.TryGetValue(def.Id, out string? valor))
                {
                    campo.Valor = valor;
                    campo.OpcionElegida = opciones.FirstOrDefault(o => o.Valor == valor);
                }

                campo.PropertyChanged += OnCampoCambiado;
                Campos.Add(campo);
            }
        }
        finally
        {
            _restaurando = false;
        }
    }

    private void OnCampoCambiado(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_restaurando || FormularioElegido is null || e.PropertyName != nameof(CampoItem.Valor))
        {
            return;
        }

        _cola.GuardarBorrador(FormularioElegido.Codigo, Campos.ToDictionary(c => c.Id, c => c.ValorFinal, StringComparer.Ordinal));
    }

    /// <summary>Valida el formulario, guarda el mensaje en la cola del telefono y, si hay conexion, lo envia.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task EnviarAsync()
    {
        Mensaje = string.Empty;
        ErrorTexto = string.Empty;
        FormularioItem? formulario = FormularioElegido;
        if (formulario is null)
        {
            return;
        }

        Dictionary<string, string> valores = Campos.ToDictionary(c => c.Id, c => c.ValorFinal, StringComparer.Ordinal);
        IReadOnlyList<ErrorCampoMensaje> errores = FormulariosEmergenciaMovil.ValidarDetallado(formulario.Definicion, valores, out Dictionary<string, string> saneados);
        foreach (CampoItem campo in Campos)
        {
            ErrorCampoMensaje? error = errores.FirstOrDefault(e => e.CampoId == campo.Id);
            campo.Error = error is null ? string.Empty : TextoError(error.Codigo);
        }

        if (errores.Count > 0)
        {
            ErrorTexto = Textos.Formato("emerg.error.revisar", errores.Select(e => e.CampoId).Distinct(StringComparer.Ordinal).Count());
            return;
        }

        _cola.Encolar(formulario.Codigo, saneados);
        _cola.BorrarBorrador();
        LimpiarCampos();
        Mensaje = SinConexion ? Textos["emerg.guardadoSinConexion"] : Textos["emerg.guardado"];
        if (!SinConexion)
        {
            await ProcesarColaAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Texto traducido de un codigo de error del validador (cae al aviso generico si el codigo no tiene texto propio).</summary>
    private string TextoError(string codigo)
    {
        string clave = "emerg.err." + codigo;
        return TextosMovil.De(clave, Textos.Idioma) is null ? Textos["emerg.error.campo"] : Textos[clave];
    }

    private void LimpiarCampos()
    {
        _restaurando = true;
        try
        {
            foreach (CampoItem campo in Campos)
            {
                campo.Valor = string.Empty;
                campo.OpcionElegida = null;
                campo.Error = string.Empty;
            }
        }
        finally
        {
            _restaurando = false;
        }
    }

    /// <summary>Envia los mensajes pendientes de la cola.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ProcesarColaAsync()
    {
        if (_cola.Pendientes == 0)
        {
            return;
        }

        Enviando = true;
        try
        {
            ResultadoColaEmergencia r = await _cola.ProcesarAsync(_api).ConfigureAwait(true);
            if (r.Detenida is EstadoApi detenida)
            {
                ErrorTexto = detenida == EstadoApi.Red || detenida == EstadoApi.SinSesion
                    ? Textos["emerg.error.sinConexion"]
                    : ErroresApiMovil.Texto(Textos, detenida);
            }
            else if (r.Enviados > 0)
            {
                Mensaje = Textos.Formato("emerg.enviados", r.Enviados);
            }

            if (r.Fallidos > 0)
            {
                ErrorTexto = Textos.Formato("emerg.error.fallidos", r.Fallidos);
            }
        }
        finally
        {
            Enviando = false;
        }
    }

    /// <summary>Cancela un mensaje que aun no se ha entregado.</summary>
    /// <param name="id">Mensaje.</param>
    public void Cancelar(Guid id)
    {
        if (_cola.Cancelar(id))
        {
            Mensaje = Textos["emerg.cancelado"];
        }
    }

    /// <summary>Devuelve a pendiente un mensaje fallido y lo reintenta.</summary>
    /// <param name="id">Mensaje.</param>
    /// <returns>Tarea.</returns>
    public async Task ReintentarAsync(Guid id)
    {
        if (_cola.Reintentar(id) && !SinConexion)
        {
            await ProcesarColaAsync().ConfigureAwait(true);
        }
    }

    private void RefrescarCola()
    {
        Cola.Clear();
        foreach (MensajeEmergenciaMovil m in _cola.Mensajes)
        {
            Cola.Add(new MensajeColaItem(m, Textos));
        }

        ColaVacia = Cola.Count == 0;
        ActualizarAvisoIlegible();
        PendientesTexto = _cola.Pendientes == 0 ? string.Empty : Textos.Formato("emerg.pendientes", _cola.Pendientes);
    }
}
