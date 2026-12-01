using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Escritorio.PrimerArranque;
using RadioAficionado.Infraestructura.Calidad;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Asistente de primer arranque (PRP instaladores, Fase 3): bienvenida con idioma y tema, datos de la estacion,
/// modos digitales avanzados (WSJT-X) y resumen. Cada paso es omisible y todo se puede cambiar despues en Ajustes.
/// </summary>
public sealed partial class AsistentePrimerArranqueViewModel : ViewModelBase
{
    /// <summary>Numero de pasos del asistente.</summary>
    public const int TotalPasos = 4;

    private readonly IServicioConfiguracion _configuracion;
    private readonly IServicioTemas _temas;
    private readonly ServicioPrimerArranque _primerArranque;
    private readonly Func<CancellationToken, Task<InstalacionWsjtx?>> _detectorWsjtx;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsPrimerPaso), nameof(EsUltimoPaso), nameof(PuedeAvanzar), nameof(ValorProgreso), nameof(EsPaso0), nameof(EsPaso1), nameof(EsPaso2), nameof(EsPaso3))]
    private int _paso;

    [ObservableProperty]
    private OpcionIdioma? _idiomaSeleccionado;

    [ObservableProperty]
    private OpcionTema? _temaSeleccionado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IndicativoEsValido), nameof(PuedeAvanzar))]
    private string _indicativo = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LocalizadorEsValido), nameof(PuedeAvanzar))]
    private string _localizador = string.Empty;

    [ObservableProperty]
    private string _estadoWsjtx = string.Empty;

    [ObservableProperty]
    private bool _wsjtxEncontrado;

    [ObservableProperty]
    private string _carpetaWsjtx = string.Empty;

    [ObservableProperty]
    private bool _abrirModoDemo;

    [ObservableProperty]
    private bool _terminado;

    /// <summary>Crea el asistente con sus dependencias (todas sustituibles en pruebas).</summary>
    /// <param name="configuracion">Servicio de configuracion.</param>
    /// <param name="temas">Servicio de temas.</param>
    /// <param name="primerArranque">Marcador de primer arranque.</param>
    /// <param name="detectorWsjtx">Detector de WSJT-X (devuelve nulo si no esta instalado).</param>
    /// <param name="datosInstalacion">Datos que dejo el instalador (tema, idioma, carpeta de WSJT-X).</param>
    public AsistentePrimerArranqueViewModel(
        IServicioConfiguracion configuracion,
        IServicioTemas temas,
        ServicioPrimerArranque primerArranque,
        Func<CancellationToken, Task<InstalacionWsjtx?>> detectorWsjtx,
        DatosInstalacion datosInstalacion)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _temas = temas ?? throw new ArgumentNullException(nameof(temas));
        _primerArranque = primerArranque ?? throw new ArgumentNullException(nameof(primerArranque));
        _detectorWsjtx = detectorWsjtx ?? throw new ArgumentNullException(nameof(detectorWsjtx));
        DatosInstalacion datos = datosInstalacion ?? DatosInstalacion.Vacios;

        Idiomas = OpcionIdioma.Construir(IdiomasDisponibles.Registro, datos.Idioma);
        Temas = CatalogoTemas.Todos.Select(t => new OpcionTema(t.Id, t.Nombre, t.Descripcion)).ToList();
        string codigoIdioma = IdiomasDisponibles.Registro.Resolver(datos.Idioma);
        _idiomaSeleccionado = Idiomas.FirstOrDefault(i => i.Codigo == codigoIdioma) ?? Idiomas.FirstOrDefault();
        _temaSeleccionado = Temas.FirstOrDefault(t => t.Id == datos.Tema) ?? Temas.FirstOrDefault(t => t.Id == CatalogoTemas.IdPorDefecto);
    }

    /// <summary>Idiomas ofrecidos.</summary>
    public IReadOnlyList<OpcionIdioma> Idiomas { get; }

    /// <summary>Temas ofrecidos (todo el catalogo, azul claro por defecto).</summary>
    public IReadOnlyList<OpcionTema> Temas { get; }

    /// <summary>Pagina oficial de WSJT-X (el unico sitio al que el asistente dirige al usuario).</summary>
    public const string PaginaOficialWsjtx = "https://wsjt.sourceforge.io/wsjtx.html";

    /// <summary>Accion que abre una direccion en el navegador; sustituible en pruebas.</summary>
    public Action<string> AbridorUrl { get; set; } = url =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>Valor de la barra de progreso (1 a <see cref="TotalPasos"/>).</summary>
    public int ValorProgreso => Paso + 1;

    /// <summary>Paso de idioma y tema.</summary>
    public bool EsPaso0 => Paso == 0;

    /// <summary>Paso de datos de la estacion.</summary>
    public bool EsPaso1 => Paso == 1;

    /// <summary>Paso de WSJT-X.</summary>
    public bool EsPaso2 => Paso == 2;

    /// <summary>Paso final.</summary>
    public bool EsPaso3 => Paso == 3;

    /// <summary>Indica si se esta en el primer paso.</summary>
    public bool EsPrimerPaso => Paso == 0;

    /// <summary>Indica si se esta en el ultimo paso.</summary>
    public bool EsUltimoPaso => Paso == TotalPasos - 1;

    /// <summary>Indica si el indicativo escrito tiene formato valido (vacio = valido).</summary>
    public bool IndicativoEsValido => ValidadorDatosEstacion.IndicativoValido(Indicativo);

    /// <summary>Indica si el localizador escrito tiene formato valido (vacio = valido).</summary>
    public bool LocalizadorEsValido => ValidadorDatosEstacion.LocalizadorValido(Localizador);

    /// <summary>Indica si se puede pasar al siguiente paso (en el paso de estacion exige datos validos).</summary>
    public bool PuedeAvanzar => Paso != 1 || (IndicativoEsValido && LocalizadorEsValido);

    partial void OnIdiomaSeleccionadoChanged(OpcionIdioma? value)
    {
        if (value is not null)
        {
            TextosEscritorio.Instancia.EstablecerIdioma(value.Codigo);
        }
    }

    partial void OnTemaSeleccionadoChanged(OpcionTema? value)
    {
        if (value is not null)
        {
            _ = AplicarTemaSeguroAsync(value.Id);
        }
    }

    private async Task AplicarTemaSeguroAsync(string id)
    {
        try
        {
            await _temas.CambiarTemaAsync(id);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            // Un tema que no se pueda aplicar no impide terminar el asistente (Art. 19).
        }
    }

    /// <summary>Avanza un paso; al entrar en el de WSJT-X lanza la deteccion.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task SiguienteAsync()
    {
        if (!PuedeAvanzar || EsUltimoPaso)
        {
            return;
        }

        Paso++;
        if (Paso == 2)
        {
            await DetectarWsjtxAsync();
        }
    }

    /// <summary>Vuelve un paso.</summary>
    [RelayCommand]
    public void Atras()
    {
        if (Paso > 0)
        {
            Paso--;
        }
    }

    /// <summary>Busca WSJT-X y actualiza el texto de estado (nunca lanza: un fallo se muestra como "no encontrado").</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task DetectarWsjtxAsync()
    {
        try
        {
            InstalacionWsjtx? instalacion = await _detectorWsjtx(CancellationToken.None);
            WsjtxEncontrado = instalacion?.Jt9 is not null;
            CarpetaWsjtx = WsjtxEncontrado ? instalacion!.Carpeta : string.Empty;
            EstadoWsjtx = string.Empty;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            WsjtxEncontrado = false;
            EstadoWsjtx = string.Empty;
        }
    }

    /// <summary>Abre la pagina oficial de WSJT-X; un fallo del sistema se ignora (el usuario puede buscarla a mano).</summary>
    [RelayCommand]
    public void AbrirPaginaWsjtx()
    {
        try
        {
            AbridorUrl(PaginaOficialWsjtx);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            EstadoWsjtx = PaginaOficialWsjtx;
        }
    }

    /// <summary>Omite el asistente: se marca como hecho sin guardar datos de estacion.</summary>
    [RelayCommand]
    public void Omitir()
    {
        _primerArranque.MarcarCompletado();
        Terminado = true;
    }

    /// <summary>Guarda idioma, tema y estacion en la configuracion, marca el asistente como completado y lo cierra.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task TerminarAsync()
    {
        if (!PuedeAvanzar)
        {
            return;
        }

        ConfiguracionCompleta completa = await _configuracion.CargarAsync();
        if (IdiomaSeleccionado is not null)
        {
            completa.General.IdiomaInterfaz = IdiomaSeleccionado.Codigo;
        }

        if (TemaSeleccionado is not null)
        {
            completa.General.Tema = TemaSeleccionado.Id;
        }

        if (!string.IsNullOrWhiteSpace(Indicativo))
        {
            string indicativo = Indicativo.Trim().ToUpperInvariant();
            completa.Estacion.IndicativoPropio = indicativo;
        }

        if (!string.IsNullOrWhiteSpace(Localizador))
        {
            completa.Estacion.Localizador = Localizador.Trim().ToUpperInvariant();
        }

        await _configuracion.GuardarAsync(completa);
        _primerArranque.MarcarCompletado();
        Terminado = true;
    }
}
