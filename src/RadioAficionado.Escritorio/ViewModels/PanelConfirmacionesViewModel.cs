using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Nivel de un mensaje del panel; decide el icono que acompaña al texto (el estado nunca va solo por color).
/// </summary>
public enum NivelMensajePanel
{
    /// <summary>Información neutra.</summary>
    Informacion,

    /// <summary>Operación correcta.</summary>
    Correcto,

    /// <summary>Requiere atención.</summary>
    Aviso,

    /// <summary>Operación fallida.</summary>
    Error
}

/// <summary>
/// Tarjeta de un servicio (LoTW, eQSL, Club Log, QSL en papel) con sus contadores y acciones.
/// </summary>
public sealed partial class TarjetaServicioVm : ViewModelBase
{
    /// <summary>Servicio que representa.</summary>
    public ServicioExterno Servicio { get; }

    /// <summary>Nombre localizado.</summary>
    [ObservableProperty]
    private string _nombre = string.Empty;

    /// <summary>Estado de configuración con icono ("✓ Configurado" / "⚠ Sin configurar").</summary>
    [ObservableProperty]
    private string _estadoConfiguracion = string.Empty;

    /// <summary>Contador de contactos por enviar.</summary>
    [ObservableProperty]
    private string _textoPorEnviar = string.Empty;

    /// <summary>Contador de enviados.</summary>
    [ObservableProperty]
    private string _textoEnviados = string.Empty;

    /// <summary>Contador de confirmados (vacío en Club Log).</summary>
    [ObservableProperty]
    private string _textoConfirmados = string.Empty;

    /// <summary>Contador de rechazados.</summary>
    [ObservableProperty]
    private string _textoRechazados = string.Empty;

    /// <summary>Aviso de pausa o envío en curso; vacío si no aplica.</summary>
    [ObservableProperty]
    private string _textoSituacion = string.Empty;

    /// <summary>Texto del botón Probar.</summary>
    [ObservableProperty]
    private string _textoBotonProbar = string.Empty;

    /// <summary>Texto del botón Vista previa.</summary>
    [ObservableProperty]
    private string _textoBotonVistaPrevia = string.Empty;

    /// <summary>Texto del botón Enviar.</summary>
    [ObservableProperty]
    private string _textoBotonEnviar = string.Empty;

    /// <summary>Texto del botón Descargar.</summary>
    [ObservableProperty]
    private string _textoBotonDescargar = string.Empty;

    /// <summary>True si el servicio se opera en línea (se puede probar, previsualizar y enviar).</summary>
    public bool EsEnLinea { get; }

    /// <summary>True si el servicio permite descargar confirmaciones.</summary>
    public bool PuedeDescargar { get; }

    /// <summary>Comprueba la configuración.</summary>
    public IAsyncRelayCommand ProbarCommand { get; }

    /// <summary>Muestra la vista previa del envío.</summary>
    public IAsyncRelayCommand VistaPreviaCommand { get; }

    /// <summary>Envía los pendientes.</summary>
    public IAsyncRelayCommand EnviarCommand { get; }

    /// <summary>Descarga las confirmaciones.</summary>
    public IAsyncRelayCommand DescargarCommand { get; }

    /// <summary>
    /// Crea la tarjeta de un servicio.
    /// </summary>
    /// <param name="servicio">Servicio.</param>
    /// <param name="probar">Acción de probar.</param>
    /// <param name="vistaPrevia">Acción de vista previa.</param>
    /// <param name="enviar">Acción de enviar.</param>
    /// <param name="descargar">Acción de descargar.</param>
    public TarjetaServicioVm(
        ServicioExterno servicio,
        Func<ServicioExterno, Task> probar,
        Func<ServicioExterno, Task> vistaPrevia,
        Func<ServicioExterno, Task> enviar,
        Func<ServicioExterno, Task> descargar)
    {
        Servicio = servicio;
        EsEnLinea = servicio != ServicioExterno.QslPapel;
        PuedeDescargar = servicio is ServicioExterno.LoTW or ServicioExterno.EQsl;
        ProbarCommand = new AsyncRelayCommand(() => probar(servicio));
        VistaPreviaCommand = new AsyncRelayCommand(() => vistaPrevia(servicio));
        EnviarCommand = new AsyncRelayCommand(() => enviar(servicio));
        DescargarCommand = new AsyncRelayCommand(() => descargar(servicio));
    }
}

/// <summary>
/// Un contacto con QSL de papel pendiente y su acción de marcado.
/// </summary>
public sealed class ElementoPapelVm : ViewModelBase
{
    /// <summary>Texto del contacto (fecha, indicativo, banda y modo).</summary>
    public string Texto { get; }

    /// <summary>Texto del botón de marcado.</summary>
    public string TextoBoton { get; }

    /// <summary>Marca la QSL de papel.</summary>
    public IAsyncRelayCommand MarcarCommand { get; }

    /// <summary>
    /// Crea el elemento.
    /// </summary>
    /// <param name="texto">Texto del contacto.</param>
    /// <param name="textoBoton">Texto del botón.</param>
    /// <param name="marcar">Acción de marcado.</param>
    public ElementoPapelVm(string texto, string textoBoton, Func<Task> marcar)
    {
        Texto = texto;
        TextoBoton = textoBoton;
        MarcarCommand = new AsyncRelayCommand(marcar);
    }
}

/// <summary>
/// ViewModel del panel de Confirmaciones de Escritorio: ajustes y credenciales por servicio, probar, vista previa, enviar,
/// descargar, QSL en papel, informe de pendientes, automatización y avisos.
/// </summary>
/// <remarks>
/// Las contraseñas se escriben en campos de entrada que se vacían tras guardarlas; el almacén cifrado es la única fuente y
/// ningún valor secreto vuelve a la interfaz. Enviar y eliminar credenciales piden una segunda pulsación para confirmar.
/// </remarks>
public partial class PanelConfirmacionesViewModel : ViewModelBase
{
    private readonly IServicioPanelConfirmaciones _panel;
    private readonly IServicioQslPapel _papel;
    private readonly IServicioConfiguracion _configuracion;
    private readonly ILogger<PanelConfirmacionesViewModel> _logger;
    private string? _confirmacionPendiente;

    /// <summary>Textos localizados (es/en).</summary>
    public TextosConfirmaciones Textos { get; }

    /// <summary>Tarjetas de servicio.</summary>
    public ObservableCollection<TarjetaServicioVm> Servicios { get; } = new();

    /// <summary>Problemas de la vista previa del envío.</summary>
    public ObservableCollection<string> IncidenciasVistaPrevia { get; } = new();

    /// <summary>Avisos de la automatización.</summary>
    public ObservableCollection<string> Avisos { get; } = new();

    /// <summary>QSL de papel por enviar.</summary>
    public ObservableCollection<ElementoPapelVm> PapelPorEnviar { get; } = new();

    /// <summary>QSL de papel enviadas por recibir.</summary>
    public ObservableCollection<ElementoPapelVm> PapelPorRecibir { get; } = new();

    /// <summary>Solicita la ruta del informe CSV; devuelve null si se cancela. Sustituible en pruebas.</summary>
    public Func<string, Task<string?>> SolicitarRutaGuardado { get; set; }

    // ── Estado general ──

    /// <summary>True mientras se carga el panel o se ejecuta una operación.</summary>
    [ObservableProperty]
    private bool _estaCargando;

    /// <summary>True si la carga del panel falló.</summary>
    [ObservableProperty]
    private bool _hayError;

    /// <summary>Texto del error de carga.</summary>
    [ObservableProperty]
    private string _textoError = string.Empty;

    /// <summary>True si ya se cargó el panel.</summary>
    [ObservableProperty]
    private bool _estaCargado;

    /// <summary>Mensaje de la última operación, con icono.</summary>
    [ObservableProperty]
    private string _mensajeEstado = string.Empty;

    /// <summary>Resumen de la vista previa.</summary>
    [ObservableProperty]
    private string _textoVistaPrevia = string.Empty;

    /// <summary>True si hay una vista previa que mostrar.</summary>
    [ObservableProperty]
    private bool _hayVistaPrevia;

    /// <summary>Estado de TQSL con icono.</summary>
    [ObservableProperty]
    private string _textoTqsl = string.Empty;

    /// <summary>True si no hay ninguna QSL de papel pendiente (estado vacío).</summary>
    [ObservableProperty]
    private bool _papelVacio = true;

    /// <summary>Contactos de papel por enviar (encabezado).</summary>
    [ObservableProperty]
    private string _textoPapelPorEnviar = string.Empty;

    /// <summary>Contactos de papel por recibir (encabezado).</summary>
    [ObservableProperty]
    private string _textoPapelPorRecibir = string.Empty;

    // ── Ajustes LoTW ──

    /// <summary>Usuario de LoTW.</summary>
    [ObservableProperty]
    private string _loTWUsuario = string.Empty;

    /// <summary>Contraseña de LoTW (campo de entrada; se vacía al guardar).</summary>
    [ObservableProperty]
    private string _loTWPassword = string.Empty;

    /// <summary>Ruta de TQSL.</summary>
    [ObservableProperty]
    private string _loTWRuta = string.Empty;

    /// <summary>Indicativo de la ubicación única.</summary>
    [ObservableProperty]
    private string _loTWIndicativo = string.Empty;

    /// <summary>Nombre de la ubicación única de TQSL.</summary>
    [ObservableProperty]
    private string _loTWUbicacion = string.Empty;

    /// <summary>Plantilla de argumentos de TQSL.</summary>
    [ObservableProperty]
    private string _loTWPlantilla = string.Empty;

    /// <summary>Tiempo máximo de TQSL en segundos (texto).</summary>
    [ObservableProperty]
    private string _loTWTiempoTexto = "120";

    /// <summary>Ubicaciones por indicativo, una por línea con el formato INDICATIVO=Ubicación.</summary>
    [ObservableProperty]
    private string _ubicacionesTexto = string.Empty;

    /// <summary>Estado de la contraseña de LoTW con icono.</summary>
    [ObservableProperty]
    private string _textoCredencialLoTW = string.Empty;

    // ── Ajustes eQSL ──

    /// <summary>Usuario de eQSL.</summary>
    [ObservableProperty]
    private string _eQslUsuario = string.Empty;

    /// <summary>Contraseña de eQSL (campo de entrada; se vacía al guardar).</summary>
    [ObservableProperty]
    private string _eQslPassword = string.Empty;

    /// <summary>Estado de la contraseña de eQSL con icono.</summary>
    [ObservableProperty]
    private string _textoCredencialEQsl = string.Empty;

    // ── Ajustes Club Log ──

    /// <summary>Correo de Club Log.</summary>
    [ObservableProperty]
    private string _clubLogEmail = string.Empty;

    /// <summary>Indicativo de Club Log.</summary>
    [ObservableProperty]
    private string _clubLogIndicativo = string.Empty;

    /// <summary>Contraseña de Club Log (campo de entrada; se vacía al guardar).</summary>
    [ObservableProperty]
    private string _clubLogPassword = string.Empty;

    /// <summary>Clave de API de Club Log (campo de entrada; se vacía al guardar).</summary>
    [ObservableProperty]
    private string _clubLogApiKey = string.Empty;

    /// <summary>Estado de la contraseña de Club Log con icono.</summary>
    [ObservableProperty]
    private string _textoCredencialClubLog = string.Empty;

    /// <summary>Estado de la clave de API de Club Log con icono.</summary>
    [ObservableProperty]
    private string _textoClaveClubLog = string.Empty;

    // ── Automatización (Fase 6) ──

    /// <summary>Modo de envío automático: 0 desactivado, 1 al guardar, 2 periódico.</summary>
    [ObservableProperty]
    private int _modoEnvioIndice;

    /// <summary>Intervalo del envío periódico en minutos (texto).</summary>
    [ObservableProperty]
    private string _intervaloEnvioTexto = "60";

    /// <summary>Descarga periódica activada.</summary>
    [ObservableProperty]
    private bool _descargaPeriodica;

    /// <summary>Intervalo de descarga en horas (texto).</summary>
    [ObservableProperty]
    private string _intervaloDescargaTexto = "12";

    /// <summary>Enviar automáticamente a LoTW.</summary>
    [ObservableProperty]
    private bool _autoEnvioLoTW;

    /// <summary>Enviar automáticamente a eQSL.</summary>
    [ObservableProperty]
    private bool _autoEnvioEQsl;

    /// <summary>Enviar automáticamente a Club Log.</summary>
    [ObservableProperty]
    private bool _autoEnvioClubLog;

    /// <summary>Descargar automáticamente de LoTW.</summary>
    [ObservableProperty]
    private bool _autoDescargaLoTW;

    /// <summary>Descargar automáticamente de eQSL.</summary>
    [ObservableProperty]
    private bool _autoDescargaEQsl;

    /// <summary>Avisar de novedades.</summary>
    [ObservableProperty]
    private bool _avisarNovedades = true;

    /// <summary>
    /// Crea el ViewModel del panel de confirmaciones.
    /// </summary>
    /// <param name="panel">Fachada del panel.</param>
    /// <param name="papel">Servicio de QSL en papel.</param>
    /// <param name="configuracion">Servicio de configuración (para el idioma).</param>
    /// <param name="logger">Registro.</param>
    public PanelConfirmacionesViewModel(
        IServicioPanelConfirmaciones panel,
        IServicioQslPapel papel,
        IServicioConfiguracion configuracion,
        ILogger<PanelConfirmacionesViewModel> logger)
    {
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
        _papel = papel ?? throw new ArgumentNullException(nameof(papel));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Textos = TextosConfirmaciones.Instancia;
        SolicitarRutaGuardado = SolicitarRutaConSelector;
    }

    /// <summary>
    /// Carga el resumen, los ajustes, el papel y los avisos. Muestra estado de carga y de error con reintento.
    /// </summary>
    [RelayCommand]
    public async Task CargarAsync()
    {
        EstaCargando = true;
        HayError = false;
        TextoError = string.Empty;

        try
        {
            ConfiguracionCompleta completa = await _configuracion.CargarAsync(CancellationToken.None);
            Textos.EstablecerIdioma(completa.General.IdiomaInterfaz);

            ResumenPanelConfirmaciones resumen = await _panel.ObtenerResumenAsync(CancellationToken.None);
            AjustesPanelConfirmaciones ajustes = await _panel.ObtenerAjustesAsync(CancellationToken.None);
            IReadOnlyList<Qso> porEnviar = await _papel.ObtenerPendientesDeEnvioAsync(CancellationToken.None);
            IReadOnlyList<Qso> porRecibir = await _papel.ObtenerPendientesDeRecepcionAsync(CancellationToken.None);

            PintarServicios(resumen);
            PintarAjustes(ajustes);
            PintarPapel(porEnviar, porRecibir);
            PintarAvisos(_panel.ObtenerAvisos());
            EstaCargado = true;
        }
        catch (Exception ex)
        {
            HayError = true;
            TextoError = Textos.Formatear("Conf_Error_Carga", ex.Message);
            _logger.LogError(ex, "Error al cargar el panel de confirmaciones.");
        }
        finally
        {
            EstaCargando = false;
        }
    }

    /// <summary>
    /// Guarda los ajustes (sin contraseñas). Un valor no válido se explica con "campo: motivo".
    /// </summary>
    [RelayCommand]
    public async Task GuardarAjustesAsync()
    {
        _confirmacionPendiente = null;
        if (await GuardarAjustesInternoAsync())
        {
            MostrarMensaje(Textos["Conf_Config_Guardada"], NivelMensajePanel.Correcto);
            await CargarAsync();
        }
    }

    /// <summary>
    /// Guarda una contraseña o clave de API cifrada. El parámetro es "Servicio|nombre" (por ejemplo "LoTW|password").
    /// </summary>
    /// <param name="parametro">Servicio y nombre del secreto separados por barra vertical.</param>
    [RelayCommand]
    public async Task GuardarSecretoAsync(string? parametro)
    {
        _confirmacionPendiente = null;
        string[] partes = (parametro ?? string.Empty).Split('|');
        if (partes.Length != 2 || !Enum.TryParse(partes[0], out ServicioExterno servicio))
        {
            MostrarMensaje(Textos.Formatear("Conf_Error_Accion", "parametro"), NivelMensajePanel.Error);
            return;
        }

        string secreto = ObtenerYVaciarCampo(servicio, partes[1]);
        EstaCargando = true;
        try
        {
            // La credencial se asocia al usuario o correo configurado: primero se guardan los ajustes.
            if (!await GuardarAjustesInternoAsync())
            {
                return;
            }

            await _panel.GuardarSecretoAsync(servicio, partes[1], secreto, CancellationToken.None);
            MostrarMensaje(Textos["Conf_Credencial_OK"], NivelMensajePanel.Correcto);
            await CargarAsync();
        }
        catch (ArgumentException ex)
        {
            MostrarMensaje(Textos.Formatear("Conf_Error_Accion", ex.Message), NivelMensajePanel.Error);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar una credencial de {Servicio}.", servicio);
            MostrarMensaje(Textos.Formatear("Conf_Error_Accion", ex.Message), NivelMensajePanel.Error);
        }
        finally
        {
            EstaCargando = false;
        }
    }

    /// <summary>
    /// Elimina las credenciales de un servicio; pide una segunda pulsación para confirmar.
    /// </summary>
    /// <param name="servicioTexto">Nombre del servicio (LoTW, EQsl o ClubLog).</param>
    [RelayCommand]
    public async Task EliminarCredencialesAsync(string? servicioTexto)
    {
        if (!Enum.TryParse(servicioTexto, out ServicioExterno servicio))
        {
            return;
        }

        string clave = "eliminar:" + servicio;
        if (_confirmacionPendiente != clave)
        {
            _confirmacionPendiente = clave;
            MostrarMensaje(Textos["Conf_Esc_ConfirmarEliminar"], NivelMensajePanel.Aviso);
            return;
        }

        _confirmacionPendiente = null;
        await EjecutarAsync(async () =>
        {
            bool borrado = await _panel.EliminarCredencialesAsync(servicio, CancellationToken.None);
            MostrarMensaje(
                borrado ? Textos["Conf_Config_Guardada"] : Textos["Conf_Credencial_Ausente"],
                borrado ? NivelMensajePanel.Correcto : NivelMensajePanel.Informacion);
            await CargarAsync();
        });
    }

    /// <summary>
    /// Comprueba que la configuración de un servicio está completa (sin contactar con el servicio).
    /// </summary>
    /// <param name="servicio">Servicio a comprobar.</param>
    public Task ProbarAsync(ServicioExterno servicio)
    {
        _confirmacionPendiente = null;
        return EjecutarAsync(async () =>
        {
            ResultadoPruebaConfirmaciones r = await _panel.ProbarAsync(servicio, CancellationToken.None);
            string nombre = Textos["Conf_Servicio_" + servicio];
            if (r.Correcto)
            {
                MostrarMensaje($"{nombre}: {Textos["Conf_Prueba_OK"]}", NivelMensajePanel.Correcto);
            }
            else
            {
                MostrarMensaje($"{nombre}: {string.Join(' ', r.Problemas)}", NivelMensajePanel.Aviso);
            }
        });
    }

    /// <summary>
    /// Calcula y muestra la vista previa del envío.
    /// </summary>
    /// <param name="servicio">Servicio de destino.</param>
    public Task VistaPreviaAsync(ServicioExterno servicio)
    {
        _confirmacionPendiente = null;
        return EjecutarAsync(async () =>
        {
            VistaPreviaEnvio v = await _panel.VistaPreviaAsync(servicio, CancellationToken.None);
            TextoVistaPrevia = $"{Textos["Conf_Servicio_" + servicio]} — " +
                               Textos.Formatear("Conf_Vista_Resumen", v.ParaEnviar.Count, v.YaEnviados, v.Incidencias.Count);
            IncidenciasVistaPrevia.Clear();
            if (v.Incidencias.Count == 0)
            {
                IncidenciasVistaPrevia.Add(Textos["Conf_Vacio_Incidencias"]);
            }

            foreach (IncidenciaEnvio i in v.Incidencias.Take(200))
            {
                IncidenciasVistaPrevia.Add("⚠ " + i.Mensaje);
            }

            HayVistaPrevia = true;
        });
    }

    /// <summary>
    /// Envía los pendientes a un servicio; pide una segunda pulsación para confirmar.
    /// </summary>
    /// <param name="servicio">Servicio de destino.</param>
    public async Task EnviarAsync(ServicioExterno servicio)
    {
        string clave = "enviar:" + servicio;
        if (_confirmacionPendiente != clave)
        {
            _confirmacionPendiente = clave;
            MostrarMensaje(Textos.Formatear("Conf_Esc_ConfirmarEnviar", Textos["Conf_Servicio_" + servicio]), NivelMensajePanel.Aviso);
            return;
        }

        _confirmacionPendiente = null;
        await EjecutarAsync(async () =>
        {
            ResumenEnvio r = await _panel.EnviarAsync(servicio, CancellationToken.None);
            string texto = Textos.Formatear("Conf_Env_Resumen", r.Enviados, r.Rechazados, r.Pendientes);
            if (!string.IsNullOrWhiteSpace(r.Mensaje))
            {
                texto += " — " + r.Mensaje;
            }

            NivelMensajePanel nivel = r.EnCurso || r.Pausado || r.Rechazados > 0 || (r.Enviados == 0 && r.Pendientes > 0)
                ? NivelMensajePanel.Aviso
                : NivelMensajePanel.Correcto;
            MostrarMensaje(texto, nivel);
            await CargarAsync();
        });
    }

    /// <summary>
    /// Descarga las confirmaciones de un servicio y las cruza con el log.
    /// </summary>
    /// <param name="servicio">Servicio a consultar.</param>
    public Task DescargarAsync(ServicioExterno servicio)
    {
        _confirmacionPendiente = null;
        return EjecutarAsync(async () =>
        {
            ResultadoDescarga r = await _panel.DescargarAsync(servicio, CancellationToken.None);
            MostrarMensaje(
                Textos.Formatear("Conf_Desc_Resumen", r.Descargadas, r.NuevasConfirmadas, r.YaConfirmadas, r.Ignoradas, r.Duplicadas),
                NivelMensajePanel.Correcto);
            await CargarAsync();
        });
    }

    /// <summary>
    /// Guarda el informe CSV de pendientes en la ruta que elija el usuario.
    /// </summary>
    [RelayCommand]
    public async Task ExportarPendientesAsync()
    {
        _confirmacionPendiente = null;
        await EjecutarAsync(async () =>
        {
            string nombreSugerido = $"confirmaciones-pendientes-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv";
            string? ruta = await SolicitarRutaGuardado(nombreSugerido);
            if (string.IsNullOrWhiteSpace(ruta))
            {
                return;
            }

            string csv = await _panel.ExportarPendientesCsvAsync(CancellationToken.None);
            await File.WriteAllTextAsync(ruta, csv, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            MostrarMensaje(Textos.Formatear("Conf_Esc_ExportadoEn", ruta), NivelMensajePanel.Correcto);
        });
    }

    /// <summary>
    /// Marca los avisos de la automatización como leídos.
    /// </summary>
    [RelayCommand]
    public void MarcarAvisosLeidos()
    {
        _panel.MarcarAvisosLeidos();
    }

    private async Task<bool> GuardarAjustesInternoAsync()
    {
        ConfiguracionConfirmacionesGuardada ajustes;
        try
        {
            ajustes = ConstruirAjustes();
        }
        catch (FormatException ex)
        {
            MostrarMensaje(Textos.Formatear("Conf_Error_Accion", ex.Message), NivelMensajePanel.Error);
            return false;
        }

        EstaCargando = true;
        try
        {
            await _panel.GuardarAjustesAsync(ajustes, CancellationToken.None);
            return true;
        }
        catch (ArgumentException ex)
        {
            MostrarMensaje(Textos.Formatear("Conf_Error_Accion", ex.Message), NivelMensajePanel.Error);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar los ajustes de confirmaciones.");
            MostrarMensaje(Textos.Formatear("Conf_Error_Accion", ex.Message), NivelMensajePanel.Error);
            return false;
        }
        finally
        {
            EstaCargando = false;
        }
    }

    /// <summary>
    /// Convierte los campos del panel en ajustes. Lanza <see cref="FormatException"/> si un número o una ubicación no son válidos.
    /// </summary>
    /// <returns>Ajustes a guardar.</returns>
    public ConfiguracionConfirmacionesGuardada ConstruirAjustes()
    {
        ConfiguracionConfirmacionesGuardada ajustes = new()
        {
            LoTWUsuario = LoTWUsuario,
            LoTWRutaTqsl = LoTWRuta,
            LoTWIndicativoPropio = LoTWIndicativo,
            LoTWNombreUbicacion = LoTWUbicacion,
            LoTWPlantillaArgumentos = LoTWPlantilla,
            LoTWTiempoEsperaSegundos = ParsearEntero("LoTWTiempoEsperaSegundos", LoTWTiempoTexto),
            EQslUsuario = EQslUsuario,
            ClubLogEmail = ClubLogEmail,
            ClubLogIndicativo = ClubLogIndicativo
        };

        foreach (string linea in (UbicacionesTexto ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int igual = linea.IndexOf('=', StringComparison.Ordinal);
            if (igual <= 0 || igual == linea.Length - 1)
            {
                throw new FormatException($"LoTWUbicaciones: \"{linea}\" no tiene el formato INDICATIVO=Ubicación.");
            }

            ajustes.LoTWUbicaciones.Add(new UbicacionLoTW
            {
                Indicativo = linea[..igual].Trim(),
                NombreUbicacion = linea[(igual + 1)..].Trim()
            });
        }

        ajustes.Automatizacion.ModoEnvio = ModoEnvioIndice switch
        {
            1 => ModoEnvioAutomatico.AlGuardar,
            2 => ModoEnvioAutomatico.Periodico,
            _ => ModoEnvioAutomatico.Desactivado
        };
        ajustes.Automatizacion.IntervaloEnvioMinutos = ParsearEntero("IntervaloEnvioMinutos", IntervaloEnvioTexto);
        ajustes.Automatizacion.DescargaPeriodica = DescargaPeriodica;
        ajustes.Automatizacion.IntervaloDescargaHoras = ParsearEntero("IntervaloDescargaHoras", IntervaloDescargaTexto);
        ajustes.Automatizacion.AvisarNovedades = AvisarNovedades;
        if (AutoEnvioLoTW) { ajustes.Automatizacion.ServiciosEnvio.Add(ServicioExterno.LoTW); }
        if (AutoEnvioEQsl) { ajustes.Automatizacion.ServiciosEnvio.Add(ServicioExterno.EQsl); }
        if (AutoEnvioClubLog) { ajustes.Automatizacion.ServiciosEnvio.Add(ServicioExterno.ClubLog); }
        if (AutoDescargaLoTW) { ajustes.Automatizacion.ServiciosDescarga.Add(ServicioExterno.LoTW); }
        if (AutoDescargaEQsl) { ajustes.Automatizacion.ServiciosDescarga.Add(ServicioExterno.EQsl); }

        return ajustes;
    }

    private static int ParsearEntero(string campo, string? texto)
    {
        if (!int.TryParse(texto?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor))
        {
            throw new FormatException($"{campo}: debe ser un número entero.");
        }

        return valor;
    }

    private string ObtenerYVaciarCampo(ServicioExterno servicio, string nombre)
    {
        string valor;
        switch (servicio)
        {
            case ServicioExterno.LoTW:
                valor = LoTWPassword;
                LoTWPassword = string.Empty;
                break;
            case ServicioExterno.EQsl:
                valor = EQslPassword;
                EQslPassword = string.Empty;
                break;
            case ServicioExterno.ClubLog when nombre == "apikey":
                valor = ClubLogApiKey;
                ClubLogApiKey = string.Empty;
                break;
            case ServicioExterno.ClubLog:
                valor = ClubLogPassword;
                ClubLogPassword = string.Empty;
                break;
            default:
                valor = string.Empty;
                break;
        }

        return valor;
    }

    private async Task EjecutarAsync(Func<Task> accion)
    {
        if (EstaCargando)
        {
            return;
        }

        EstaCargando = true;
        try
        {
            await accion();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en una operación del panel de confirmaciones.");
            MostrarMensaje(Textos.Formatear("Conf_Error_Accion", ex.Message), NivelMensajePanel.Error);
        }
        finally
        {
            EstaCargando = false;
        }
    }

    /// <summary>
    /// Muestra un mensaje precedido de un icono según su nivel (el estado nunca va solo por color).
    /// </summary>
    /// <param name="texto">Texto del mensaje.</param>
    /// <param name="nivel">Nivel del mensaje.</param>
    public void MostrarMensaje(string texto, NivelMensajePanel nivel)
    {
        string icono = nivel switch
        {
            NivelMensajePanel.Correcto => "✓ ",
            NivelMensajePanel.Aviso => "⚠ ",
            NivelMensajePanel.Error => "✖ ",
            _ => "ℹ "
        };
        MensajeEstado = icono + texto;
    }

    private void PintarServicios(ResumenPanelConfirmaciones resumen)
    {
        Servicios.Clear();
        foreach (EstadoServicioConfirmaciones s in resumen.Servicios)
        {
            TarjetaServicioVm tarjeta = new(s.Servicio, ProbarAsync, VistaPreviaAsync, EnviarAsync, DescargarAsync)
            {
                Nombre = Textos["Conf_Servicio_" + s.Servicio],
                TextoBotonProbar = Textos["Conf_Btn_Probar"],
                TextoBotonVistaPrevia = Textos["Conf_Btn_VistaPrevia"],
                TextoBotonEnviar = Textos["Conf_Btn_Enviar"],
                TextoBotonDescargar = Textos["Conf_Btn_Descargar"],
                EstadoConfiguracion = s.Configurado ? "✓ " + Textos["Conf_Configurado"] : "⚠ " + Textos["Conf_SinConfigurar"],
                TextoPorEnviar = $"{Textos["Conf_Contador_PorEnviar"]}: {s.PendientesDeEnviar}",
                TextoEnviados = $"{Textos["Conf_Contador_Enviados"]}: {s.Enviados}",
                TextoConfirmados = s.Servicio == ServicioExterno.ClubLog ? string.Empty : $"{Textos["Conf_Contador_Confirmados"]}: {s.Confirmados}",
                TextoRechazados = $"{Textos["Conf_Contador_Rechazados"]}: {s.Rechazados}",
                TextoSituacion = s.Pausado
                    ? "⏸ " + Textos.Formatear("Conf_Pausado", s.PausadoHasta?.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture) ?? string.Empty)
                    : s.EnCurso ? "➤ " + Textos["Conf_EnCurso"] : string.Empty
            };
            Servicios.Add(tarjeta);
        }

        TextoTqsl = resumen.Tqsl.Detectada
            ? "✓ " + Textos["Conf_Tqsl_Detectada"] + ": " + resumen.Tqsl.Ruta
            : "⚠ " + Textos["Conf_Tqsl_Ausente"] + ". " + resumen.Tqsl.Mensaje;
    }

    private void PintarAjustes(AjustesPanelConfirmaciones a)
    {
        ConfiguracionConfirmacionesGuardada g = a.Ajustes;
        LoTWUsuario = g.LoTWUsuario;
        LoTWRuta = g.LoTWRutaTqsl ?? string.Empty;
        LoTWIndicativo = g.LoTWIndicativoPropio;
        LoTWUbicacion = g.LoTWNombreUbicacion ?? string.Empty;
        LoTWPlantilla = g.LoTWPlantillaArgumentos ?? string.Empty;
        LoTWTiempoTexto = g.LoTWTiempoEsperaSegundos.ToString(CultureInfo.InvariantCulture);
        UbicacionesTexto = string.Join('\n', g.LoTWUbicaciones.Select(u => $"{u.Indicativo}={u.NombreUbicacion}"));
        EQslUsuario = g.EQslUsuario;
        ClubLogEmail = g.ClubLogEmail;
        ClubLogIndicativo = g.ClubLogIndicativo;

        // Las contraseñas nunca vuelven a la interfaz: solo se muestra si existen.
        LoTWPassword = string.Empty;
        EQslPassword = string.Empty;
        ClubLogPassword = string.Empty;
        ClubLogApiKey = string.Empty;
        TextoCredencialLoTW = TextoCredencial(a.TieneContrasena.GetValueOrDefault(ServicioExterno.LoTW));
        TextoCredencialEQsl = TextoCredencial(a.TieneContrasena.GetValueOrDefault(ServicioExterno.EQsl));
        TextoCredencialClubLog = TextoCredencial(a.TieneContrasena.GetValueOrDefault(ServicioExterno.ClubLog));
        TextoClaveClubLog = a.TieneClaveApi
            ? "✓ " + Textos["Conf_ClaveApi_Guardada"]
            : "⚠ " + Textos["Conf_ClaveApi_Ausente"];

        AutomatizacionConfirmaciones auto = g.Automatizacion;
        ModoEnvioIndice = auto.ModoEnvio switch
        {
            ModoEnvioAutomatico.AlGuardar => 1,
            ModoEnvioAutomatico.Periodico => 2,
            _ => 0
        };
        IntervaloEnvioTexto = auto.IntervaloEnvioMinutos.ToString(CultureInfo.InvariantCulture);
        DescargaPeriodica = auto.DescargaPeriodica;
        IntervaloDescargaTexto = auto.IntervaloDescargaHoras.ToString(CultureInfo.InvariantCulture);
        AvisarNovedades = auto.AvisarNovedades;
        AutoEnvioLoTW = auto.ServiciosEnvio.Contains(ServicioExterno.LoTW);
        AutoEnvioEQsl = auto.ServiciosEnvio.Contains(ServicioExterno.EQsl);
        AutoEnvioClubLog = auto.ServiciosEnvio.Contains(ServicioExterno.ClubLog);
        AutoDescargaLoTW = auto.ServiciosDescarga.Contains(ServicioExterno.LoTW);
        AutoDescargaEQsl = auto.ServiciosDescarga.Contains(ServicioExterno.EQsl);
    }

    private string TextoCredencial(bool existe)
    {
        return existe ? "✓ " + Textos["Conf_Credencial_Guardada"] : "⚠ " + Textos["Conf_Credencial_Ausente"];
    }

    private void PintarPapel(IReadOnlyList<Qso> porEnviar, IReadOnlyList<Qso> porRecibir)
    {
        PapelPorEnviar.Clear();
        PapelPorRecibir.Clear();

        foreach (Qso q in porEnviar.Take(50))
        {
            Guid id = q.Id;
            PapelPorEnviar.Add(new ElementoPapelVm(DescribirContacto(q), Textos["Conf_Btn_MarcarEnviada"], () => MarcarPapelAsync(id, enviada: true)));
        }

        foreach (Qso q in porRecibir.Take(50))
        {
            Guid id = q.Id;
            PapelPorRecibir.Add(new ElementoPapelVm(DescribirContacto(q), Textos["Conf_Btn_MarcarRecibida"], () => MarcarPapelAsync(id, enviada: false)));
        }

        PapelVacio = porEnviar.Count == 0 && porRecibir.Count == 0;
        TextoPapelPorEnviar = $"{Textos["Conf_Papel_PorEnviar"]} ({porEnviar.Count})";
        TextoPapelPorRecibir = $"{Textos["Conf_Papel_PorRecibir"]} ({porRecibir.Count})";
    }

    private static string DescribirContacto(Qso q)
    {
        return $"{q.FechaHoraInicio.UtcDateTime:yyyy-MM-dd HH:mm} {q.IndicativoContacto.Valor} {q.Frecuencia.ObtenerBanda().ObtenerEtiqueta()} {q.Modo}";
    }

    private async Task MarcarPapelAsync(Guid qsoId, bool enviada)
    {
        await EjecutarAsync(async () =>
        {
            bool cambiado = enviada
                ? await _papel.RegistrarEnviadaAsync(qsoId, CancellationToken.None)
                : await _papel.RegistrarRecibidaAsync(qsoId, null, CancellationToken.None);
            MostrarMensaje(
                cambiado ? Textos["Conf_Papel_Marcada"] : Textos.Formatear("Conf_Error_Accion", "—"),
                cambiado ? NivelMensajePanel.Correcto : NivelMensajePanel.Aviso);
            await CargarAsync();
        });
    }

    private void PintarAvisos(IReadOnlyList<AvisoAutomatizacion> avisos)
    {
        Avisos.Clear();
        if (avisos.Count == 0)
        {
            Avisos.Add(Textos["Conf_Vacio_Avisos"]);
            return;
        }

        foreach (AvisoAutomatizacion a in avisos)
        {
            string icono = a.Nivel switch
            {
                NivelAviso.Error => "✖",
                NivelAviso.Advertencia => "⚠",
                _ => "ℹ"
            };
            Avisos.Add($"{icono} {a.Fecha.ToLocalTime():yyyy-MM-dd HH:mm} — {a.Mensaje}");
        }
    }

    private static async Task<string?> SolicitarRutaConSelector(string nombreSugerido)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime escritorio &&
            escritorio.MainWindow is Window ventana)
        {
            IStorageFile? archivo = await ventana.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "CSV",
                DefaultExtension = "csv",
                SuggestedFileName = nombreSugerido,
                FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
            });
            return archivo?.TryGetLocalPath();
        }

        return null;
    }
}
