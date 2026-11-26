using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Alertas;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Infraestructura.ServiciosLinea;

/// <summary>Enriquecimiento del logbook: completa el localizador (solo si esta vacio) y las referencias de zona e isla (sin pisar lo manual).</summary>
public sealed class OrigenEnriquecimientoLogbook : IOrigenEnriquecimiento
{
    private readonly IServiceScopeFactory _ambitos;
    private readonly IRepositorioReferenciasPremio _referencias;

    /// <summary>Crea el origen.</summary>
    /// <param name="ambitos">Fabrica de ambitos (el repositorio de contactos es por ambito).</param>
    /// <param name="referencias">Referencias de premio.</param>
    public OrigenEnriquecimientoLogbook(IServiceScopeFactory ambitos, IRepositorioReferenciasPremio referencias)
    {
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _referencias = referencias ?? throw new ArgumentNullException(nameof(referencias));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ObtenerPendientesAsync(CancellationToken ct = default)
    {
        using IServiceScope ambito = _ambitos.CreateScope();
        IReadOnlyList<Qso> todos = await ambito.ServiceProvider.GetRequiredService<IRepositorioQso>().ObtenerTodosAsync(ct).ConfigureAwait(false);
        return todos.Where(q => q.LocalizadorContacto is null).Select(q => q.IndicativoContacto.Valor.ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc />
    public async Task AplicarAsync(string indicativo, DatosIndicativo datos, CancellationToken ct = default)
    {
        using IServiceScope ambito = _ambitos.CreateScope();
        IRepositorioQso repo = ambito.ServiceProvider.GetRequiredService<IRepositorioQso>();
        IReadOnlyList<Qso> qsos = await repo.BuscarPorIndicativoAsync(new Indicativo(indicativo), ct).ConfigureAwait(false);
        Localizador? loc = null;
        if (!string.IsNullOrWhiteSpace(datos.Cuadricula))
        {
            try
            {
                loc = new Localizador(datos.Cuadricula);
            }
            catch (ArgumentException)
            {
                loc = null;
            }
        }

        foreach (Qso q in qsos)
        {
            if (loc is not null && q.CompletarLocalizadorSiVacio(loc.Value))
            {
                await repo.ActualizarAsync(q, ct).ConfigureAwait(false);
            }

            if (datos.ZonaCq is int z && ValidadorReferenciasPremio.Validar(TipoReferenciaPremio.ZonaCq, z.ToString(System.Globalization.CultureInfo.InvariantCulture)).Valida)
            {
                await _referencias.GuardarAsync(ReferenciaPremioQso.Crear(q.Id, TipoReferenciaPremio.ZonaCq, z.ToString(System.Globalization.CultureInfo.InvariantCulture), OrigenReferenciaPremio.Consulta), ct).ConfigureAwait(false);
            }

            if (!string.IsNullOrWhiteSpace(datos.Isla) && ValidadorReferenciasPremio.Validar(TipoReferenciaPremio.Iota, datos.Isla).Valida)
            {
                await _referencias.GuardarAsync(ReferenciaPremioQso.Crear(q.Id, TipoReferenciaPremio.Iota, datos.Isla, OrigenReferenciaPremio.Consulta), ct).ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    public async Task LimpiarAsync(string indicativo, CancellationToken ct = default)
    {
        using IServiceScope ambito = _ambitos.CreateScope();
        IRepositorioQso repo = ambito.ServiceProvider.GetRequiredService<IRepositorioQso>();
        IReadOnlyList<Qso> qsos = await repo.BuscarPorIndicativoAsync(new Indicativo(indicativo), ct).ConfigureAwait(false);
        foreach (Qso q in qsos)
        {
            foreach (ReferenciaPremioQso r in await _referencias.ListarPorQsoAsync(q.Id, ct).ConfigureAwait(false))
            {
                if (r.Origen == OrigenReferenciaPremio.Consulta)
                {
                    await _referencias.EliminarAsync(q.Id, r.Tipo, ct).ConfigureAwait(false);
                }
            }
        }
    }
}

/// <summary>Registro en DI del bloque de servicios en linea (indicativos, calendario, spots, premios, alertas y push).</summary>
public static class RegistroServiciosLinea
{
    /// <summary>Registra todo el bloque. Cada cliente HTTP se crea sin registradores de peticiones (las direcciones pueden llevar credenciales).</summary>
    /// <param name="servicios">Servicios.</param>
    /// <param name="carpeta">Carpeta de datos (por defecto LocalApplicationData/RadioAficionado/servicios-linea).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarServiciosEnLinea(this IServiceCollection servicios, string? carpeta = null)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        string dir = string.IsNullOrWhiteSpace(carpeta) ? AlmacenamientoServiciosLinea.CarpetaPorDefecto() : carpeta;
        servicios.TryAddSingleton(TimeProvider.System);
        servicios.TryAddSingleton<IAlmacenCredenciales>(_ => new Seguridad.AlmacenCredencialesProtegido(Seguridad.AlmacenCredencialesProtegido.ObtenerCarpetaPorDefecto()));

        servicios.AddSingleton<IConfiguracionServiciosLinea>(_ => new RepositorioConfiguracionServiciosLinea(Path.Combine(dir, "servicios-en-linea.json")));
        servicios.AddSingleton<IEstadoFuentes, RegistroEstadoFuentes>();
        servicios.AddSingleton(p => new LimitadorDeRitmo(p.GetRequiredService<TimeProvider>(), p.GetRequiredService<IEstadoFuentes>(), f => p.GetRequiredService<IConfiguracionServiciosLinea>().Actual.TopeDe(f)));
        servicios.AddSingleton(p => new InterruptorDeCircuito(p.GetRequiredService<TimeProvider>()));
        servicios.AddSingleton<IPuertaDeSalida>(p => new PuertaDeSalida(p.GetRequiredService<IConfiguracionServiciosLinea>(), p.GetService<IServicioModoDemo>()));
        servicios.AddSingleton<EjecutorFuente>();
        servicios.AddSingleton<HistorialConsultas>();

        // Sin registradores de peticiones: la direccion puede llevar credenciales o un token (Art. 6)
        foreach (string nombre in new[] { "sl-qrz", "sl-hamqth", "sl-calendario", "sl-calendario-ics", "sl-pota", "sl-sota", "sl-webhook" })
        {
            servicios.AddHttpClient(nombre).RemoveAllLoggers();
        }

        servicios.AddSingleton(p => new ClienteQrz(p.GetRequiredService<IHttpClientFactory>().CreateClient("sl-qrz"), p.GetRequiredService<IAlmacenCredenciales>(), p.GetRequiredService<IConfiguracionServiciosLinea>()));
        servicios.AddSingleton(p => new ClienteHamQth(p.GetRequiredService<IHttpClientFactory>().CreateClient("sl-hamqth"), p.GetRequiredService<IAlmacenCredenciales>(), p.GetRequiredService<IConfiguracionServiciosLinea>()));
        servicios.AddSingleton<IFuenteIndicativos>(p => p.GetRequiredService<ClienteQrz>());
        servicios.AddSingleton<IFuenteIndicativos>(p => p.GetRequiredService<ClienteHamQth>());
        servicios.AddSingleton<IClienteCalendarioConcursos>(p => new ClienteCalendarioWa7bnm(p.GetRequiredService<IHttpClientFactory>().CreateClient("sl-calendario"), p.GetRequiredService<TimeProvider>()));
        servicios.AddSingleton<IClienteCalendarioConcursos>(p => new ClienteCalendarioIcs(p.GetRequiredService<IHttpClientFactory>().CreateClient("sl-calendario-ics"), p.GetRequiredService<IConfiguracionServiciosLinea>(), p.GetRequiredService<TimeProvider>()));
        servicios.AddSingleton<IFuenteSpotsActivaciones>(p => new ClientePotaSpots(p.GetRequiredService<IHttpClientFactory>().CreateClient("sl-pota")));
        servicios.AddSingleton<IFuenteSpotsActivaciones>(p => new ClienteSotaSpots(p.GetRequiredService<IHttpClientFactory>().CreateClient("sl-sota")));

        servicios.AddSingleton<ICacheIndicativos>(_ => new CacheIndicativosJson(Path.Combine(dir, "cache-indicativos.json")));
        servicios.AddSingleton<ICopiaLocal<List<EntradaCalendarioConcurso>>>(_ => new CopiaLocalJson<List<EntradaCalendarioConcurso>>(Path.Combine(dir, "calendario.json")));
        servicios.AddSingleton<ICopiaLocal<List<string>>>(_ => new CopiaLocalJson<List<string>>(Path.Combine(dir, "favoritos-concursos.json")));
        servicios.AddSingleton<ICopiaLocal<List<SpotUnificado>>>(_ => new CopiaLocalJson<List<SpotUnificado>>(Path.Combine(dir, "spots.json")));
        servicios.AddSingleton<ICopiaLocal<List<ReglaNotificacion>>>(_ => new CopiaLocalJson<List<ReglaNotificacion>>(Path.Combine(dir, "reglas-alertas.json")));
        servicios.AddSingleton<ICopiaLocal<List<FiltroGuardado>>>(_ => new CopiaLocalJson<List<FiltroGuardado>>(Path.Combine(dir, "filtros-guardados.json")));
        servicios.AddSingleton<ICopiaLocal<PaqueteSinConexion>>(_ => new CopiaLocalJson<PaqueteSinConexion>(Path.Combine(dir, "paquete-sin-conexion.json")));
        servicios.AddSingleton<IRepositorioReferenciasPremio>(_ => new RepositorioReferenciasPremioJson(Path.Combine(dir, "referencias-premio.json")));
        servicios.AddSingleton(_ => new CatalogoIota(Path.Combine(dir, "iota.json")));
        servicios.AddSingleton<IMotorPremios>(p => new MotorPremiosRecargable(Path.Combine(dir, "premios.json"), p.GetRequiredService<CatalogoIota>(), p.GetRequiredService<TimeProvider>()));

        servicios.AddSingleton<ServicioConsultaIndicativos>();
        servicios.AddSingleton<IConsultaIndicativos>(p => p.GetRequiredService<ServicioConsultaIndicativos>());
        servicios.AddSingleton<GestorCredencialesServiciosLinea>();
        servicios.AddSingleton<IOrigenEnriquecimiento, OrigenEnriquecimientoLogbook>();
        servicios.AddSingleton<ServicioEnriquecimientoLogbook>();
        servicios.AddSingleton<ServicioCalendarioConcursos>();
        servicios.AddSingleton<ServicioSpotsUnificados>();
        servicios.AddSingleton<AlmacenFiltrosGuardados>();
        servicios.AddSingleton<ServicioPaqueteSinConexion>();

        servicios.AddSingleton<BufferEventosNotificacion>();
        servicios.TryAddSingleton<IEmisorAlertaMovil, EmisorAlertaMovilNulo>();
        servicios.AddSingleton<INotificador>(p => new NotificadorEnBuffer(CanalAlerta.Pantalla, p.GetRequiredService<BufferEventosNotificacion>()));
        servicios.AddSingleton<INotificador>(p => new NotificadorEnBuffer(CanalAlerta.Sonido, p.GetRequiredService<BufferEventosNotificacion>()));
        servicios.AddSingleton<INotificador>(p => new NotificadorEnBuffer(CanalAlerta.Escritorio, p.GetRequiredService<BufferEventosNotificacion>()));
        servicios.AddSingleton<INotificador>(p => new NotificadorMovil(p.GetRequiredService<IEmisorAlertaMovil>()));
        servicios.AddSingleton<INotificador>(p => new NotificadorWebhook(p.GetRequiredService<IHttpClientFactory>().CreateClient("sl-webhook"), p.GetRequiredService<IAlmacenCredenciales>(), p.GetRequiredService<EjecutorFuente>()));
        servicios.AddSingleton<ServicioNotificaciones>();
        return servicios;
    }
}
