using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Un receptor virtual del SDR del Servicio.</summary>
public sealed class ReceptorSdrServicioVm
{
    /// <summary>Identificador del canal.</summary>
    public int Id { get; init; }

    /// <summary>Descripcion: nombre, frecuencia y modo.</summary>
    public string Descripcion { get; init; } = string.Empty;

    /// <summary>Nivel y estado del silenciador, en texto (el estado nunca va solo por color).</summary>
    public string Nivel { get; init; } = string.Empty;
}

/// <summary>Una invitacion vigente para escuchar el SDR.</summary>
public sealed class InvitacionSdrVm
{
    /// <summary>Identificador.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Etiqueta del invitado.</summary>
    public string Etiqueta { get; init; } = string.Empty;

    /// <summary>Caducidad formateada.</summary>
    public string Caduca { get; init; } = string.Empty;
}

/// <summary>Un invitado conectado.</summary>
public sealed class SesionSdrVm
{
    /// <summary>Identificador de la sesion.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Texto corto: identificador abreviado y marca de tasa reducida.</summary>
    public string Texto { get; init; } = string.Empty;
}

/// <summary>
/// Panel SDR del Servicio en Escritorio (PRP sdr): estado de la fuente IQ, elegir y conectar la fuente, receptores virtuales,
/// grabacion IQ y de historial circular, y compartir con invitaciones. Todo es solo recepcion. Consume <c>/api/sdr/*</c>; el
/// Servicio es el dueno del dispositivo. Conectar un programa externo y ampliar las bandas de una invitacion piden doble pulsacion.
/// </summary>
public sealed partial class PanelSdrServicioViewModel : PanelServicioBase
{
    private static readonly string[] _tiposFuente = { "Sintetica", "Soapy", "RtlTcp", "ProcesoExterno", "Tci", "Hpsdr", "Archivo" };
    private static readonly string[] _modos = { "Am", "FmEstrecha", "FmAncha", "Usb", "Lsb", "Cw" };
    private static readonly string[] _formatos = { "SigMf", "Wav" };

    private readonly ConfirmacionDoble _confirmacion = new();

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    public PanelSdrServicioViewModel(IClienteApiLocal api) : base(api)
    {
        foreach (string t in _tiposFuente)
        {
            TiposFuente.Add(new OpcionPanelVm(t, Textos["Sds_Fuente_" + t]));
        }

        foreach (string m in _modos)
        {
            Modos.Add(new OpcionPanelVm(m, Textos["Sds_Modo_" + m]));
        }

        foreach (string f in _formatos)
        {
            Formatos.Add(new OpcionPanelVm(f, Textos["Sds_Formato_" + f]));
        }

        TipoElegido = TiposFuente[0];
        ModoNuevoReceptor = Modos[1];
        FormatoElegido = Formatos[0];
    }

    /// <summary>Tipos de fuente IQ.</summary>
    public ObservableCollection<OpcionPanelVm> TiposFuente { get; } = new();

    /// <summary>Modos de demodulacion.</summary>
    public ObservableCollection<OpcionPanelVm> Modos { get; } = new();

    /// <summary>Formatos de grabacion IQ.</summary>
    public ObservableCollection<OpcionPanelVm> Formatos { get; } = new();

    /// <summary>Receptores virtuales.</summary>
    public ObservableCollection<ReceptorSdrServicioVm> Receptores { get; } = new();

    /// <summary>Invitaciones vigentes.</summary>
    public ObservableCollection<InvitacionSdrVm> Invitaciones { get; } = new();

    /// <summary>Invitados conectados.</summary>
    public ObservableCollection<SesionSdrVm> Sesiones { get; } = new();

    /// <summary>Hay una fuente conectada.</summary>
    [ObservableProperty]
    private bool _conectado;

    /// <summary>Estado de la fuente con icono y texto.</summary>
    [ObservableProperty]
    private string _textoEstado = string.Empty;

    /// <summary>Nombre de la fuente.</summary>
    [ObservableProperty]
    private string _textoFuente = string.Empty;

    /// <summary>Causa y accion recomendada si hay error o reintento.</summary>
    [ObservableProperty]
    private string _textoMotivo = string.Empty;

    /// <summary>Frecuencia central y tasa, en texto.</summary>
    [ObservableProperty]
    private string _textoCentro = string.Empty;

    /// <summary>Carga del motor y muestras perdidas, en texto.</summary>
    [ObservableProperty]
    private string _textoMotor = string.Empty;

    /// <summary>Estado de la grabacion y del historial circular.</summary>
    [ObservableProperty]
    private string _textoGrabacion = string.Empty;

    /// <summary>Estado de la reproduccion de un archivo (vacio si no aplica).</summary>
    [ObservableProperty]
    private string _textoReproduccion = string.Empty;

    /// <summary>Hay una grabacion IQ en curso.</summary>
    [ObservableProperty]
    private bool _grabando;

    /// <summary>Estimacion de espacio de la grabacion, en texto.</summary>
    [ObservableProperty]
    private string _textoEstimacion = string.Empty;

    /// <summary>Tipo de fuente elegido.</summary>
    [ObservableProperty]
    private OpcionPanelVm _tipoElegido = new(string.Empty, string.Empty);

    /// <summary>Servidor de la fuente (rtl_tcp, TCI, HPSDR).</summary>
    [ObservableProperty]
    private string _host = "127.0.0.1";

    /// <summary>Puerto de la fuente.</summary>
    [ObservableProperty]
    private string _puerto = string.Empty;

    /// <summary>Argumentos del dispositivo SoapySDR.</summary>
    [ObservableProperty]
    private string _dispositivo = string.Empty;

    /// <summary>Ruta del archivo de grabacion a reproducir.</summary>
    [ObservableProperty]
    private string _ruta = string.Empty;

    /// <summary>Programa externo (solo de la lista permitida por el Servicio).</summary>
    [ObservableProperty]
    private string _ejecutable = string.Empty;

    /// <summary>Tasa de muestreo en Hz (vacio: la de la fuente).</summary>
    [ObservableProperty]
    private string _tasaHz = string.Empty;

    /// <summary>Frecuencia central en MHz.</summary>
    [ObservableProperty]
    private string _frecuenciaMhz = "145.000";

    /// <summary>Ganancia en dB.</summary>
    [ObservableProperty]
    private string _gananciaDb = "30";

    /// <summary>Correccion de desvio en ppm.</summary>
    [ObservableProperty]
    private string _ppm = "0";

    /// <summary>Oscilador local del conversor externo en Hz.</summary>
    [ObservableProperty]
    private string _conversorHz = "0";

    /// <summary>Frecuencia (MHz) del receptor nuevo.</summary>
    [ObservableProperty]
    private string _frecuenciaNuevoReceptorMhz = string.Empty;

    /// <summary>Modo del receptor nuevo.</summary>
    [ObservableProperty]
    private OpcionPanelVm _modoNuevoReceptor = new(string.Empty, string.Empty);

    /// <summary>Formato de la grabacion IQ.</summary>
    [ObservableProperty]
    private OpcionPanelVm _formatoElegido = new(string.Empty, string.Empty);

    /// <summary>Segundos del historial circular.</summary>
    [ObservableProperty]
    private string _segundosCircular = "30";

    /// <summary>Etiqueta de la invitacion nueva.</summary>
    [ObservableProperty]
    private string _invitacionEtiqueta = string.Empty;

    /// <summary>Minutos de validez de la invitacion nueva.</summary>
    [ObservableProperty]
    private string _invitacionMinutos = "60";

    /// <summary>Oyentes simultaneos permitidos (1 a 10).</summary>
    [ObservableProperty]
    private string _invitacionOyentes = "3";

    /// <summary>La invitacion amplia las bandas mas alla de las de aficionado (exige confirmar el aviso legal).</summary>
    [ObservableProperty]
    private bool _invitacionAmplia;

    /// <summary>Texto con el token de la ultima invitacion (se muestra una sola vez).</summary>
    [ObservableProperty]
    private string _textoToken = string.Empty;

    /// <summary>Aviso legal del Servicio sobre compartir (vacio si no se conoce).</summary>
    [ObservableProperty]
    private string _avisoLegal = string.Empty;

    /// <summary>El reparto a invitados esta disponible.</summary>
    [ObservableProperty]
    private bool _compartirDisponible;

    /// <summary>La fuente muestra los campos de red (host y puerto).</summary>
    public bool UsaRed => TipoElegido?.Valor is "RtlTcp" or "Tci" or "Hpsdr";

    /// <summary>La fuente muestra el campo de dispositivo SoapySDR.</summary>
    public bool UsaSoapy => TipoElegido?.Valor == "Soapy";

    /// <summary>La fuente muestra el campo de archivo.</summary>
    public bool UsaArchivo => TipoElegido?.Valor == "Archivo";

    /// <summary>La fuente muestra el campo de programa externo.</summary>
    public bool UsaProceso => TipoElegido?.Valor == "ProcesoExterno";

    /// <summary>No hay fuente conectada (estado vacio con explicacion).</summary>
    public bool SinFuente => EstaCargado && !Conectado;

    /// <summary>No hay receptores virtuales.</summary>
    public bool SinReceptores => Receptores.Count == 0;

    /// <summary>No hay invitaciones vigentes.</summary>
    public bool SinInvitaciones => Invitaciones.Count == 0;

    /// <summary>Hay un token que mostrar.</summary>
    public bool HayToken => !string.IsNullOrWhiteSpace(TextoToken);

    /// <summary>Hay un aviso legal que mostrar.</summary>
    public bool HayAvisoLegal => !string.IsNullOrWhiteSpace(AvisoLegal);

    partial void OnTipoElegidoChanged(OpcionPanelVm value)
    {
        OnPropertyChanged(nameof(UsaRed));
        OnPropertyChanged(nameof(UsaSoapy));
        OnPropertyChanged(nameof(UsaArchivo));
        OnPropertyChanged(nameof(UsaProceso));
        _confirmacion.Reiniciar();
        string? puertoPorDefecto = value?.Valor switch { "RtlTcp" => "1234", "Tci" => "50001", "Hpsdr" => "1024", _ => null };
        if (puertoPorDefecto is not null)
        {
            Puerto = puertoPorDefecto;
        }
    }

    partial void OnConectadoChanged(bool value) => OnPropertyChanged(nameof(SinFuente));

    partial void OnTextoTokenChanged(string value) => OnPropertyChanged(nameof(HayToken));

    partial void OnAvisoLegalChanged(string value) => OnPropertyChanged(nameof(HayAvisoLegal));

    partial void OnInvitacionAmpliaChanged(bool value) => _confirmacion.Reiniciar();

    private string TextoDe(string prefijo, string codigo)
    {
        string clave = prefijo + codigo;
        string texto = Textos[clave];
        return texto == clave ? codigo : texto;
    }

    /// <summary>Carga el estado del SDR y la comparticion.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        ResultadoApi r = await Api.ObtenerAsync("/api/sdr/estado", ct);
        if (!r.Exito)
        {
            FallarCarga(TextoDeFallo(r));
            return;
        }

        AplicarEstado(r.Datos);
        await CargarComparticionAsync(ct);
        TerminarCarga();
        OnPropertyChanged(nameof(SinFuente));
    }

    private void AplicarEstado(JsonElement datos)
    {
        Conectado = JsonLector.Booleano(datos, "conectado");
        string estado = JsonLector.Texto(datos, "estado");
        TextoEstado = (Conectado ? "● " : "○ ") + TextoDe("Sds_Estado_", estado.Length == 0 ? "Desconectada" : estado);
        TextoFuente = JsonLector.Texto(datos, "fuente");
        TextoMotivo = JsonLector.Texto(datos, "motivo");
        double centro = JsonLector.Decimal(datos, "frecuenciaCentralHz");
        double tasa = JsonLector.Decimal(datos, "tasaHz");
        TextoCentro = Conectado
            ? Textos.Formatear("Sds_Centro", (centro / 1e6).ToString("0.000###", CultureInfo.CurrentCulture), (tasa / 1e6).ToString("0.###", CultureInfo.CurrentCulture))
            : string.Empty;
        JsonElement motor = JsonLector.Hijo(datos, "motor");
        TextoMotor = motor.ValueKind == JsonValueKind.Object
            ? Textos.Formatear("Sds_Motor", (JsonLector.Decimal(motor, "carga") * 100).ToString("0", CultureInfo.CurrentCulture), JsonLector.Entero(motor, "muestrasPerdidas"),
                JsonLector.Entero(motor, "canales"), JsonLector.Entero(motor, "limiteCanales"))
            : string.Empty;
        Grabando = JsonLector.Booleano(datos, "grabando");
        double circular = JsonLector.Decimal(datos, "circularSegundos");
        TextoGrabacion = Grabando
            ? Textos.Formatear("Sds_Grabando", JsonLector.Texto(datos, "rutaGrabacion"))
            : circular > 0 ? Textos.Formatear("Sds_CircularActivo", Math.Round(circular).ToString("0", CultureInfo.CurrentCulture)) : Textos["Sds_NoGrabando"];
        JsonElement repro = JsonLector.Hijo(datos, "reproduccion");
        TextoReproduccion = repro.ValueKind == JsonValueKind.Object
            ? Textos.Formatear(JsonLector.Booleano(repro, "pausada") ? "Sds_ReproPausada" : "Sds_ReproCurso",
                JsonLector.Decimal(repro, "posicionS").ToString("0", CultureInfo.CurrentCulture), JsonLector.Decimal(repro, "duracionS").ToString("0", CultureInfo.CurrentCulture))
            : string.Empty;

        Receptores.Clear();
        foreach (JsonElement c in JsonLector.Lista(datos, "canales"))
        {
            JsonElement cfg = JsonLector.Hijo(c, "configuracion");
            string nombre = JsonLector.Texto(cfg, "nombre");
            double mhz = JsonLector.Decimal(cfg, "frecuenciaHz") / 1e6;
            Receptores.Add(new ReceptorSdrServicioVm
            {
                Id = (int)JsonLector.Entero(c, "id"),
                Descripcion = $"#{JsonLector.Entero(c, "id")} {nombre} · {mhz.ToString("0.000###", CultureInfo.CurrentCulture)} MHz · {TextoDe("Sds_Modo_", NombreModo(JsonLector.Hijo(cfg, "modo")))}",
                Nivel = Textos.Formatear("Sds_Nivel", JsonLector.Decimal(c, "nivelDbfs").ToString("0", CultureInfo.CurrentCulture),
                    JsonLector.Booleano(c, "silenciadorAbierto") ? Textos["Sds_SilAbierto"] : Textos["Sds_SilCerrado"])
            });
        }

        OnPropertyChanged(nameof(SinReceptores));
    }

    private static string NombreModo(JsonElement modo)
    {
        if (modo.ValueKind == JsonValueKind.Number && modo.TryGetInt32(out int i) && i >= 0 && i < _modos.Length)
        {
            return _modos[i];
        }

        return modo.ValueKind == JsonValueKind.String ? modo.GetString() ?? string.Empty : string.Empty;
    }

    private async Task CargarComparticionAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.ObtenerAsync("/api/sdr/compartir", ct);
        Invitaciones.Clear();
        Sesiones.Clear();
        if (r.Exito)
        {
            CompartirDisponible = JsonLector.Booleano(r.Datos, "disponible");
            AvisoLegal = JsonLector.Texto(r.Datos, "avisoLegal");
            foreach (JsonElement i in JsonLector.Lista(r.Datos, "invitaciones"))
            {
                string caduca = JsonLector.Texto(i, "caduca");
                if (DateTimeOffset.TryParse(caduca, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f))
                {
                    caduca = f.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
                }

                Invitaciones.Add(new InvitacionSdrVm { Id = JsonLector.Texto(i, "id"), Etiqueta = JsonLector.Texto(i, "etiqueta"), Caduca = caduca });
            }

            foreach (JsonElement s in JsonLector.Lista(r.Datos, "sesiones"))
            {
                string id = JsonLector.Texto(s, "id");
                Sesiones.Add(new SesionSdrVm { Id = id, Texto = (id.Length > 8 ? id[..8] : id) + (JsonLector.Booleano(s, "bajaTasaDatos") ? " " + Textos["Sds_TasaBaja"] : string.Empty) });
            }
        }

        OnPropertyChanged(nameof(SinInvitaciones));
    }

    private async Task RecargarEstadoAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.ObtenerAsync("/api/sdr/estado", ct);
        if (r.Exito)
        {
            AplicarEstado(r.Datos);
        }
    }

    /// <summary>Conecta la fuente de senal elegida. Un programa externo se lanza con doble pulsacion.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ConectarAsync(CancellationToken ct)
    {
        if (!EntradaNumerica.TryDecimal(FrecuenciaMhz, out double mhz) || mhz <= 0)
        {
            MensajeEstado = Textos["Sds_FrecuenciaInvalida"];
            return;
        }

        if (!EntradaNumerica.TryDecimal(GananciaDb, out double ganancia) || !EntradaNumerica.TryDecimal(Ppm, out double ppm) || !EntradaNumerica.TryDecimal(ConversorHz, out double conversor))
        {
            MensajeEstado = Textos["Sds_AjusteInvalido"];
            return;
        }

        double? tasa = null;
        if (!string.IsNullOrWhiteSpace(TasaHz))
        {
            if (!EntradaNumerica.TryDecimal(TasaHz, out double t) || t <= 0)
            {
                MensajeEstado = Textos["Sds_TasaInvalida"];
                return;
            }

            tasa = t;
        }

        int? puerto = null;
        if (UsaRed && !string.IsNullOrWhiteSpace(Puerto))
        {
            if (!EntradaNumerica.TryEntero(Puerto, out int p) || p is < 1 or > 65535)
            {
                MensajeEstado = Textos["Sds_PuertoInvalido"];
                return;
            }

            puerto = p;
        }

        if (UsaProceso && !_confirmacion.Confirmada("proceso"))
        {
            MensajeEstado = Textos["Sds_ConfirmarProceso"];
            return;
        }

        _confirmacion.Reiniciar();
        object cuerpo = new
        {
            tipo = Array.IndexOf(_tiposFuente, TipoElegido.Valor),
            host = UsaRed ? Host?.Trim() : null,
            puerto,
            dispositivo = UsaSoapy && !string.IsNullOrWhiteSpace(Dispositivo) ? Dispositivo.Trim() : null,
            ruta = UsaArchivo && !string.IsNullOrWhiteSpace(Ruta) ? Ruta.Trim() : null,
            ejecutable = UsaProceso && !string.IsNullOrWhiteSpace(Ejecutable) ? Ejecutable.Trim() : null,
            tasaHz = tasa,
            frecuenciaHz = Math.Round(mhz * 1e6),
            gananciaDb = ganancia,
            ppm,
            conversorHz = conversor
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/sdr/fuente", cuerpo, ct);
        if (ResolverAccion(r, Textos["Sds_Conectada"]))
        {
            AplicarEstado(r.Datos);
        }
    }

    /// <summary>Desconecta la fuente de senal.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task DesconectarAsync(CancellationToken ct)
    {
        _confirmacion.Reiniciar();
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/sdr/fuente", null, ct);
        if (ResolverAccion(r, Textos["Sds_Desconectada"]))
        {
            AplicarEstado(r.Datos);
        }
    }

    /// <summary>Aplica la frecuencia central, la ganancia y la correccion a la fuente conectada.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AplicarAjustesAsync(CancellationToken ct)
    {
        if (!EntradaNumerica.TryDecimal(FrecuenciaMhz, out double mhz) || mhz <= 0)
        {
            MensajeEstado = Textos["Sds_FrecuenciaInvalida"];
            return;
        }

        if (!EntradaNumerica.TryDecimal(GananciaDb, out double ganancia) || !EntradaNumerica.TryDecimal(Ppm, out double ppm) || !EntradaNumerica.TryDecimal(ConversorHz, out double conversor))
        {
            MensajeEstado = Textos["Sds_AjusteInvalido"];
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Put, "/api/sdr/frecuencia-central", new { valor = Math.Round(mhz * 1e6) }, ct);
        if (r.Exito)
        {
            r = await Api.EnviarAsync(HttpMethod.Put, "/api/sdr/ganancia", new { valor = ganancia }, ct);
        }

        if (r.Exito)
        {
            r = await Api.EnviarAsync(HttpMethod.Put, "/api/sdr/correccion", new { ppm, conversorHz = conversor }, ct);
        }

        if (ResolverAccion(r, Textos["Sds_AjustesAplicados"]))
        {
            AplicarEstado(r.Datos);
        }
    }

    /// <summary>Crea un receptor virtual con la frecuencia y el modo elegidos.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AnadirReceptorAsync(CancellationToken ct)
    {
        if (!EntradaNumerica.TryDecimal(FrecuenciaNuevoReceptorMhz, out double mhz) || mhz <= 0)
        {
            MensajeEstado = Textos["Sds_FrecuenciaInvalida"];
            return;
        }

        object cuerpo = new
        {
            id = 0,
            nombre = "Rx",
            frecuenciaHz = Math.Round(mhz * 1e6),
            modo = Math.Max(0, Array.IndexOf(_modos, ModoNuevoReceptor.Valor)),
            anchoFiltroHz = 0,
            destinos = 1
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/sdr/canales", cuerpo, ct);
        if (ResolverAccion(r, Textos["Sds_ReceptorCreado"]))
        {
            FrecuenciaNuevoReceptorMhz = string.Empty;
            await RecargarEstadoAsync(ct);
        }
    }

    /// <summary>Elimina un receptor virtual.</summary>
    /// <param name="receptor">Receptor a eliminar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task EliminarReceptorAsync(ReceptorSdrServicioVm? receptor, CancellationToken ct)
    {
        if (receptor is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/sdr/canales/" + receptor.Id.ToString(CultureInfo.InvariantCulture), null, ct);
        if (ResolverAccion(r, Textos["Sds_ReceptorEliminado"]))
        {
            AplicarEstado(r.Datos);
        }
    }

    /// <summary>Consulta cuanto espacio ocupa la grabacion en el formato elegido.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task EstimarGrabacionAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.ObtenerAsync("/api/sdr/grabacion/estimacion?formato=" + Uri.EscapeDataString(FormatoElegido.Valor), ct);
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        double porHora = JsonLector.Decimal(r.Datos, "bytesPorHora") / 1_073_741_824.0;
        double libres = JsonLector.Decimal(r.Datos, "bytesLibres") / 1_073_741_824.0;
        TextoEstimacion = Textos.Formatear(JsonLector.Booleano(r.Datos, "alcanzaUnaHora") ? "Sds_EstimacionOk" : "Sds_EstimacionJusta",
            porHora.ToString("0.0", CultureInfo.CurrentCulture), libres.ToString("0.0", CultureInfo.CurrentCulture), JsonLector.Decimal(r.Datos, "horasDisponibles").ToString("0.0", CultureInfo.CurrentCulture));
    }

    /// <summary>Empieza a grabar la senal IQ completa.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task IniciarGrabacionAsync(CancellationToken ct)
    {
        int formato = Math.Max(0, Array.IndexOf(_formatos, FormatoElegido.Valor));
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/sdr/grabacion", new { formato }, ct);
        if (ResolverAccion(r, Textos.Formatear("Sds_GrabacionIniciada", JsonLector.Texto(r.Datos, "ruta"))))
        {
            await RecargarEstadoAsync(ct);
        }
    }

    /// <summary>Detiene la grabacion IQ.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task DetenerGrabacionAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/sdr/grabacion", null, ct);
        if (ResolverAccion(r, Textos["Sds_GrabacionDetenida"]))
        {
            await RecargarEstadoAsync(ct);
        }
    }

    /// <summary>Activa el historial circular con los segundos escritos (0 lo apaga).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ConfigurarCircularAsync(CancellationToken ct)
    {
        if (!EntradaNumerica.TryDecimal(SegundosCircular, out double segundos) || segundos < 0)
        {
            MensajeEstado = Textos["Sds_SegundosInvalidos"];
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Put, "/api/sdr/circular", new { segundos }, ct);
        string exito = JsonLector.Booleano(r.Datos, "limitadoPorMemoria") ? Textos["Sds_CircularLimitado"] : Textos["Sds_CircularConfigurado"];
        if (ResolverAccion(r, exito))
        {
            await RecargarEstadoAsync(ct);
        }
    }

    /// <summary>Guarda en un archivo lo ultimo del historial circular.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task GuardarUltimosAsync(CancellationToken ct)
    {
        if (!EntradaNumerica.TryDecimal(SegundosCircular, out double segundos) || segundos <= 0)
        {
            MensajeEstado = Textos["Sds_SegundosInvalidos"];
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/sdr/circular/guardar", new { segundos, motivo = "Manual" }, ct);
        ResolverAccion(r, Textos["Sds_UltimosGuardados"]);
    }

    /// <summary>
    /// Crea una invitacion para escuchar. Si amplia las bandas mas alla de las de aficionado muestra el aviso legal y exige
    /// pulsar otra vez. El token se muestra una sola vez.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task CrearInvitacionAsync(CancellationToken ct)
    {
        if (!EntradaNumerica.TryEntero(InvitacionMinutos, out int minutos) || minutos <= 0)
        {
            MensajeEstado = Textos["Sds_MinutosInvalidos"];
            return;
        }

        if (!EntradaNumerica.TryEntero(InvitacionOyentes, out int oyentes) || oyentes is < 1 or > 10)
        {
            MensajeEstado = Textos["Sds_OyentesInvalidos"];
            return;
        }

        if (InvitacionAmplia && !_confirmacion.Confirmada("ampliar"))
        {
            MensajeEstado = Textos.Formatear("Sds_ConfirmarAmpliar", string.IsNullOrWhiteSpace(AvisoLegal) ? Textos["Sds_AvisoGenerico"] : AvisoLegal);
            return;
        }

        _confirmacion.Reiniciar();
        object cuerpo = new
        {
            etiqueta = string.IsNullOrWhiteSpace(InvitacionEtiqueta) ? "Invitado" : InvitacionEtiqueta.Trim(),
            minutos,
            maximoOyentes = oyentes,
            ampliacionConfirmada = InvitacionAmplia
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/sdr/compartir/invitaciones", cuerpo, ct);
        if (ResolverAccion(r, Textos["Sds_InvitacionCreada"]))
        {
            TextoToken = Textos.Formatear("Sds_Token", JsonLector.Texto(r.Datos, "token"));
            InvitacionEtiqueta = string.Empty;
            InvitacionAmplia = false;
            await CargarComparticionAsync(ct);
        }
    }

    /// <summary>Revoca una invitacion y corta a quien la use.</summary>
    /// <param name="invitacion">Invitacion a revocar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task RevocarInvitacionAsync(InvitacionSdrVm? invitacion, CancellationToken ct)
    {
        if (invitacion is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/sdr/compartir/invitaciones/" + Uri.EscapeDataString(invitacion.Id), null, ct);
        if (ResolverAccion(r, Textos.Formatear("Sds_Revocada", JsonLector.Entero(r.Datos, "cerradas"))))
        {
            await CargarComparticionAsync(ct);
        }
    }

    /// <summary>Expulsa a un invitado conectado.</summary>
    /// <param name="sesion">Invitado a expulsar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ExpulsarAsync(SesionSdrVm? sesion, CancellationToken ct)
    {
        if (sesion is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/sdr/compartir/sesiones/" + Uri.EscapeDataString(sesion.Id), null, ct);
        if (ResolverAccion(r, Textos["Sds_Expulsado"]))
        {
            await CargarComparticionAsync(ct);
        }
    }
}
