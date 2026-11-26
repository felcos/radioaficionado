using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Infraestructura.Calidad;

namespace RadioAficionado.Infraestructura.HerramientasExtra;

/// <summary>
/// Ejecutor comun de herramientas externas (SatDump, simulador NEC). Valida la ruta (absoluta y existente), pasa los argumentos como lista
/// sin shell, aplica tiempo maximo, acota la salida y lleva un interruptor de circuito por herramienta: tras 3 fallos seguidos se
/// desactiva y solo se vuelve a usar cuando el usuario la reactiva. Se apoya en <see cref="IEjecutorProcesos"/> (sin huerfanos).
/// </summary>
public sealed class EjecutorHerramientaExterna : IEjecutorHerramientaExterna
{
    /// <summary>Fallos seguidos que abren el circuito.</summary>
    public const int FallosParaAbrir = 3;

    /// <summary>Maximo de caracteres de salida que se conservan.</summary>
    public const int MaximoSalida = 65_536;

    private readonly IEjecutorProcesos _procesos;
    private readonly ILogger<EjecutorHerramientaExterna>? _logger;
    private readonly ConcurrentDictionary<string, int> _fallos = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _abiertos = new(StringComparer.Ordinal);

    /// <summary>Crea el ejecutor.</summary>
    /// <param name="procesos">Ejecutor de procesos de bajo nivel.</param>
    /// <param name="logger">Registro opcional.</param>
    public EjecutorHerramientaExterna(IEjecutorProcesos procesos, ILogger<EjecutorHerramientaExterna>? logger = null)
    {
        _procesos = procesos ?? throw new ArgumentNullException(nameof(procesos));
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ResultadoHerramientaExterna> EjecutarAsync(string herramienta, SolicitudHerramientaExterna solicitud, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(herramienta);
        ArgumentNullException.ThrowIfNull(solicitud);
        if (CircuitoAbierto(herramienta))
        {
            return Resultado(EstadoHerramienta.CircuitoAbierto, -1, string.Empty, string.Empty, 0);
        }

        if (string.IsNullOrWhiteSpace(solicitud.RutaEjecutable))
        {
            return Resultado(EstadoHerramienta.NoConfigurada, -1, string.Empty, string.Empty, 0);
        }

        if (!Path.IsPathFullyQualified(solicitud.RutaEjecutable) || !File.Exists(solicitud.RutaEjecutable))
        {
            return Resultado(EstadoHerramienta.NoEncontrada, -1, string.Empty, string.Empty, 0);
        }

        if (!NombreEjecutableEsperado(herramienta, solicitud.RutaEjecutable))
        {
            _logger?.LogWarning("Herramienta externa {Herramienta}: el nombre del ejecutable no esta en la lista cerrada; no se ejecuta", herramienta);
            return Resultado(EstadoHerramienta.NoEncontrada, -1, string.Empty, string.Empty, 0);
        }

        if (solicitud.Argumentos.Any(a => a is null || a.Contains('\0', StringComparison.Ordinal)))
        {
            return Resultado(EstadoHerramienta.ErrorEjecucion, -1, string.Empty, "Argumento invalido", 0);
        }

        Directory.CreateDirectory(solicitud.CarpetaTrabajo);
        ResultadoProceso r;
        try
        {
            r = await _procesos.EjecutarAsync(solicitud.RutaEjecutable, solicitud.Argumentos, solicitud.CarpetaTrabajo, solicitud.TiempoMaximo, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Resultado(EstadoHerramienta.Cancelado, -1, string.Empty, string.Empty, 0);
        }

        if (r.TiempoAgotado)
        {
            RegistrarFallo(herramienta);
            return Resultado(EstadoHerramienta.TiempoAgotado, r.CodigoSalida, r.Salida, r.SalidaError, r.Segundos);
        }

        if (r.NoSePudoLanzar || r.CodigoSalida != 0)
        {
            RegistrarFallo(herramienta);
            return Resultado(EstadoHerramienta.ErrorEjecucion, r.CodigoSalida, r.Salida, r.SalidaError, r.Segundos);
        }

        _fallos[herramienta] = 0;
        return Resultado(EstadoHerramienta.Correcto, 0, r.Salida, r.SalidaError, r.Segundos);
    }

    /// <inheritdoc />
    public bool CircuitoAbierto(string herramienta) => _abiertos.TryGetValue(herramienta, out bool abierto) && abierto;

    /// <inheritdoc />
    public void Reactivar(string herramienta)
    {
        _fallos[herramienta] = 0;
        _abiertos[herramienta] = false;
    }

    /// <summary>
    /// Lista cerrada de nombres de fichero admitidos por herramienta conocida (H3, auditoria 2026-11-26): una ruta guardada en ajustes
    /// (o importada) no puede apuntar a un ejecutable cualquiera. Los identificadores sin lista (pruebas, futuras herramientas) no se restringen.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> _nombresEsperados = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [ServicioSatDump.IdHerramienta] = ["satdump", "satdump.exe", "satdump-ui", "satdump-ui.exe"],
        [AdaptadorSimuladorNec.IdHerramienta] = ["nec2c", "nec2c.exe", "nec2++", "nec2++.exe", "nec2dxs", "nec2dxs.exe", "nec2", "nec2.exe", "xnec2c", "xnec2c.exe"]
    };

    /// <summary>Comprueba el nombre de fichero contra la lista cerrada de la herramienta (insensible a mayusculas).</summary>
    /// <param name="herramienta">Identificador de la herramienta.</param>
    /// <param name="rutaEjecutable">Ruta completa del ejecutable.</param>
    /// <returns>True si la herramienta no tiene lista o el nombre esta en ella.</returns>
    public static bool NombreEjecutableEsperado(string herramienta, string rutaEjecutable)
    {
        if (!_nombresEsperados.TryGetValue(herramienta, out string[]? permitidos))
        {
            return true;
        }

        string nombre = Path.GetFileName(rutaEjecutable);
        return permitidos.Contains(nombre, StringComparer.OrdinalIgnoreCase);
    }

    private void RegistrarFallo(string herramienta)
    {
        int fallos = _fallos.AddOrUpdate(herramienta, 1, (_, v) => v + 1);
        if (fallos >= FallosParaAbrir && !CircuitoAbierto(herramienta))
        {
            _abiertos[herramienta] = true;
            _logger?.LogWarning("Herramienta externa {Herramienta} desactivada tras {Fallos} fallos seguidos", herramienta, fallos);
        }
    }

    private static ResultadoHerramientaExterna Resultado(EstadoHerramienta estado, int codigo, string salida, string error, double segundos)
    {
        return new ResultadoHerramientaExterna(estado, codigo, Acotar(salida), Acotar(error), segundos);
    }

    private static string Acotar(string texto)
    {
        return texto.Length <= MaximoSalida ? texto : texto[^MaximoSalida..];
    }
}
