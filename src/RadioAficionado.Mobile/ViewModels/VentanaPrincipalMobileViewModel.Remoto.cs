using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Servicios y paneles del control remoto, agrupados para inyectarlos en la ventana principal.</summary>
/// <param name="Conexion">Pantalla de conexion.</param>
/// <param name="Radio">Panel de radio.</param>
/// <param name="Waterfall">Panel de espectro.</param>
/// <param name="Decodificaciones">Panel de decodificaciones.</param>
/// <param name="Ajustes">Ajustes.</param>
/// <param name="Textos">Textos.</param>
/// <param name="Sesion">Sesion.</param>
/// <param name="Relay">Conmutador entre la radio real y la simulada.</param>
/// <param name="Alertas">Alertas dentro de la app.</param>
public sealed record RemotosMovil(
    PantallaConexionMobileViewModel Conexion,
    PanelRadioMobileViewModel Radio,
    PanelWaterfallMobileViewModel Waterfall,
    PanelDecodificacionesMobileViewModel Decodificaciones,
    AjustesMobileViewModel Ajustes,
    TextosMovil Textos,
    IServicioSesion Sesion,
    ConmutadorRelay Relay,
    ServicioAlertasMovil Alertas);

public partial class VentanaPrincipalMobileViewModel
{
    /// <summary>Servicios y paneles del control remoto (null si no se inyectaron).</summary>
    public RemotosMovil? Remotos { get; }

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>true mientras hay que mostrar la pantalla de conexion en lugar de las pestanas.</summary>
    [ObservableProperty]
    private bool _mostrarConexion;

    /// <summary>true si hay un aviso en la cabecera (alertas dentro de la app).</summary>
    [ObservableProperty]
    private bool _hayAlertas;

    /// <summary>Texto de la alerta mas reciente.</summary>
    [ObservableProperty]
    private string _ultimaAlerta = string.Empty;

    private void ConectarRemotos(RemotosMovil remotos)
    {
        remotos.Conexion.SesionIniciada += () => _ = EjecutarSeguroAsync(() => IniciarRemotoAsync(demo: false));
        remotos.Conexion.DemoElegida += () => _ = EjecutarSeguroAsync(() => IniciarRemotoAsync(demo: true));
        remotos.Sesion.SesionTerminada += () => _ = EjecutarSeguroAsync(() => TerminarRemotoAsync(sesionCaducada: true));
        remotos.Ajustes.SesionCerrada += () => _ = EjecutarSeguroAsync(() => TerminarRemotoAsync(sesionCaducada: false));
        remotos.Alertas.Cambiado += ActualizarAlertas;
        remotos.Textos.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Textos));
    }

    private void ActualizarAlertas()
    {
        if (Remotos is null)
        {
            return;
        }

        IReadOnlyList<AlertaMovil> alertas = Remotos.Alertas.Alertas;
        HayAlertas = alertas.Count > 0;
        UltimaAlerta = alertas.Count > 0 ? alertas[0].HoraUtc.ToString("HH:mm:ss") + " UTC  " + alertas[0].Texto : string.Empty;
    }

    private async Task EjecutarSeguroAsync(Func<Task> accion)
    {
        try
        {
            await accion().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "Fallo en una accion del control remoto ({Tipo})", ex.GetType().Name);
        }
    }

    /// <summary>
    /// Arranque de la app: recupera la sesion guardada en el almacen seguro (renovandola si hace falta) y conecta; si no hay sesion
    /// muestra la pantalla de conexion.
    /// </summary>
    /// <returns>Tarea.</returns>
    public async Task InicializarAsync()
    {
        if (Remotos is null)
        {
            return;
        }

        bool restaurada = await Remotos.Sesion.RestaurarAsync().ConfigureAwait(false);
        if (restaurada)
        {
            await IniciarRemotoAsync(demo: false).ConfigureAwait(false);
        }
        else
        {
            MostrarConexion = true;
        }
    }

    private async Task IniciarRemotoAsync(bool demo)
    {
        RemotosMovil remotos = Remotos!;
        await remotos.Relay.UsarDemoAsync(demo).ConfigureAwait(false);
        remotos.Ajustes.Refrescar();
        MostrarConexion = false;
        await remotos.Relay.ConectarAsync().ConfigureAwait(false);
        await remotos.Decodificaciones.ActivarAsync().ConfigureAwait(false);
        if (PestanaSeleccionada == 1)
        {
            await remotos.Waterfall.ActivarAsync().ConfigureAwait(false);
        }
    }

    private async Task TerminarRemotoAsync(bool sesionCaducada)
    {
        RemotosMovil remotos = Remotos!;
        await remotos.Radio.AlPasarASegundoPlanoAsync().ConfigureAwait(false);
        await remotos.Waterfall.DesactivarAsync().ConfigureAwait(false);
        await remotos.Decodificaciones.DesactivarAsync().ConfigureAwait(false);
        await remotos.Relay.DesconectarAsync().ConfigureAwait(false);
        await remotos.Relay.UsarDemoAsync(false).ConfigureAwait(false);
        MostrarConexion = true;
        if (sesionCaducada)
        {
            remotos.Conexion.MostrarSesionCaducada();
        }
    }

    /// <summary>Se abre o se sale de la pestana del espectro: solo se pide espectro mientras esta abierta.</summary>
    /// <param name="value">Pestana seleccionada.</param>
    partial void OnPestanaSeleccionadaChanged(int value)
    {
        if (Remotos is null)
        {
            return;
        }

        _ = EjecutarSeguroAsync(async () =>
        {
            if (value == 1)
            {
                await Remotos.Waterfall.ActivarAsync().ConfigureAwait(false);
            }
            else if (Remotos.Waterfall.Activo)
            {
                await Remotos.Waterfall.DesactivarAsync().ConfigureAwait(false);
            }
        });
    }

    /// <summary>
    /// La app pasa a segundo plano o se bloquea la pantalla: se libera el PTT ANTES de suspenderse y se dejan de recibir espectro y
    /// decodificaciones.
    /// </summary>
    /// <returns>Tarea.</returns>
    public async Task AlPasarASegundoPlanoAsync()
    {
        if (Remotos is null)
        {
            return;
        }

        await Remotos.Radio.AlPasarASegundoPlanoAsync().ConfigureAwait(false);
        await Remotos.Waterfall.AlPasarASegundoPlanoAsync().ConfigureAwait(false);
        await Remotos.Decodificaciones.AlPasarASegundoPlanoAsync().ConfigureAwait(false);
    }

    /// <summary>La app vuelve a primer plano: se reanudan las suscripciones y se pide el estado actual.</summary>
    /// <returns>Tarea.</returns>
    public async Task AlVolverAPrimerPlanoAsync()
    {
        if (Remotos is null)
        {
            return;
        }

        await Remotos.Waterfall.AlVolverAPrimerPlanoAsync().ConfigureAwait(false);
        await Remotos.Decodificaciones.AlVolverAPrimerPlanoAsync().ConfigureAwait(false);
        await Remotos.Radio.ActualizarEstadoAsync().ConfigureAwait(false);
    }
}
