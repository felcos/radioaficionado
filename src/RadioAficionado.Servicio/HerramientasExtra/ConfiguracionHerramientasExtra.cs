using Microsoft.Extensions.DependencyInjection.Extensions;
using RadioAficionado.Aplicacion.HerramientasExtra;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Infraestructura.Calidad;
using RadioAficionado.Infraestructura.HerramientasExtra;

namespace RadioAficionado.Servicio.HerramientasExtra;

/// <summary>
/// Registro en DI de las herramientas extra (PRP herramientas-extra): libreta de memorias, formatos CHIRP y propio, calculos guardados,
/// catalogo de cables editable y las herramientas externas opcionales (SatDump y simulador NEC). Nada se activa solo.
/// </summary>
public static class ConfiguracionHerramientasExtra
{
    /// <summary>Registra los servicios de herramientas extra.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> para la carpeta de datos).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarHerramientasExtra(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

        servicios.TryAddSingleton<IEjecutorProcesos, EjecutorProcesos>();
        servicios.AddSingleton<IEjecutorHerramientaExterna, EjecutorHerramientaExterna>();
        servicios.AddSingleton(_ => new RepositorioAjustesHerramientas(Path.Combine(carpeta, "herramientas-extra.json")));
        servicios.AddSingleton<IAlmacenCalculos>(_ => new AlmacenCalculosJson(Path.Combine(carpeta, "calculos-guardados.json")));
        servicios.AddSingleton(_ => new ProveedorCatalogoCables(Path.Combine(carpeta, "cables-usuario.json")));
        servicios.AddSingleton(sp => new ServicioSatDump(sp.GetRequiredService<IEjecutorHerramientaExterna>(), sp.GetRequiredService<RepositorioAjustesHerramientas>(), carpeta, sp.GetService<TimeProvider>()));
        servicios.AddSingleton(sp => new AdaptadorSimuladorNec(sp.GetRequiredService<IEjecutorHerramientaExterna>(), sp.GetRequiredService<RepositorioAjustesHerramientas>(), Path.Combine(Path.GetTempPath(), "RadioAficionado")));

        servicios.AddSingleton<EstadoLibretaMemorias>();
        servicios.AddSingleton<ILectorMemorias, LectorMemoriasChirp>();
        servicios.AddSingleton<ILectorMemorias, LectorMemoriasPropio>();
        servicios.AddSingleton<IEscritorMemorias, EscritorMemoriasChirp>();
        servicios.AddSingleton<IEscritorMemorias, EscritorMemoriasPropio>();
        servicios.AddScoped<IRepositorioMemorias, RepositorioMemorias>();
        servicios.AddScoped<ServicioMemorias>();
        servicios.AddScoped<ServicioAplicarMemoria>();
        return servicios;
    }
}
