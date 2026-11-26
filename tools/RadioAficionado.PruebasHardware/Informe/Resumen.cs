using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Modelo;

namespace RadioAficionado.PruebasHardware.Informe;

/// <summary>Semaforo del resumen final.</summary>
public enum Semaforo
{
    /// <summary>Todo superado de verdad.</summary>
    Verde = 0,

    /// <summary>Hay pruebas no probadas o canceladas, ninguna fallada.</summary>
    Ambar = 1,

    /// <summary>Hay pruebas falladas.</summary>
    Rojo = 2,

    /// <summary>La ejecucion fue simulada: no confirma nada con hardware real.</summary>
    Simulado = 3
}

/// <summary>Codigos de salida de la herramienta (contrato de errores del PRP).</summary>
public static class CodigosSalida
{
    /// <summary>Todas las pruebas ejecutadas superadas.</summary>
    public const int Correcto = 0;

    /// <summary>Alguna prueba fallada.</summary>
    public const int Fallo = 1;

    /// <summary>Entorno incompleto o pruebas obligatorias sin probar.</summary>
    public const int Incompleto = 2;

    /// <summary>Uso incorrecto de la herramienta.</summary>
    public const int Uso = 3;

    /// <summary>Prueba abortada por seguridad (sin confirmacion, sin variable de permiso o cancelada); el PTT queda liberado.</summary>
    public const int Seguridad = 4;
}

/// <summary>Resumen final de una ejecucion: separa superadas, falladas y no probadas, y nunca cuenta una no probada como superada.</summary>
/// <param name="Superadas">Pruebas superadas.</param>
/// <param name="Falladas">Pruebas falladas.</param>
/// <param name="NoProbadas">Pruebas no probadas.</param>
/// <param name="Canceladas">Pruebas canceladas.</param>
/// <param name="Total">Total de pruebas ejecutadas o intentadas.</param>
/// <param name="PorcentajeConfirmado">Porcentaje de pruebas confirmadas con hardware real (las simuladas no cuentan).</param>
/// <param name="Semaforo">Semaforo.</param>
/// <param name="Simulado">True si todo fue simulado.</param>
/// <param name="IdsNoProbadas">Identificadores no probados.</param>
/// <param name="IdsFalladas">Identificadores fallados.</param>
/// <param name="ObligatoriasSinProbar">Obligatorias que quedaron sin probar (verificacion incompleta).</param>
/// <param name="CodigoSalida">Codigo de salida.</param>
public sealed record ResumenFinal(
    int Superadas,
    int Falladas,
    int NoProbadas,
    int Canceladas,
    int Total,
    double PorcentajeConfirmado,
    Semaforo Semaforo,
    bool Simulado,
    IReadOnlyList<string> IdsNoProbadas,
    IReadOnlyList<string> IdsFalladas,
    IReadOnlyList<string> ObligatoriasSinProbar,
    int CodigoSalida)
{
    /// <summary>Calcula el resumen.</summary>
    /// <param name="resultados">Resultados de la ejecucion.</param>
    /// <param name="obligatorias">Identificadores obligatorios (los del escenario pedido).</param>
    /// <returns>El resumen.</returns>
    public static ResumenFinal Calcular(IReadOnlyList<ResultadoPrueba> resultados, IReadOnlySet<string>? obligatorias = null)
    {
        ArgumentNullException.ThrowIfNull(resultados);
        int sup = resultados.Count(r => r.Estado == EstadoPrueba.Superada);
        int fal = resultados.Count(r => r.Estado == EstadoPrueba.Fallada);
        int nop = resultados.Count(r => r.Estado == EstadoPrueba.NoProbada);
        int can = resultados.Count(r => r.Estado == EstadoPrueba.Cancelada);
        bool simulado = resultados.Count > 0 && resultados.All(r => r.Simulado);
        int confirmadas = resultados.Count(r => r.Estado == EstadoPrueba.Superada && !r.Simulado);

        List<string> sinProbar = resultados
            .Where(r => r.Estado == EstadoPrueba.NoProbada && (obligatorias is null || obligatorias.Contains(r.Id)))
            .Select(r => r.Id)
            .ToList();

        Semaforo semaforo = fal > 0
            ? Semaforo.Rojo
            : (nop > 0 || can > 0)
                ? Semaforo.Ambar
                : simulado ? Semaforo.Simulado : Semaforo.Verde;
        if (simulado && fal == 0)
        {
            semaforo = Semaforo.Simulado;
        }

        int codigo = can > 0
            ? CodigosSalida.Seguridad
            : fal > 0
                ? CodigosSalida.Fallo
                : sinProbar.Count > 0 ? CodigosSalida.Incompleto : CodigosSalida.Correcto;

        double porcentaje = resultados.Count == 0 ? 0 : Math.Round(confirmadas * 100.0 / resultados.Count, 1);
        return new ResumenFinal(
            sup,
            fal,
            nop,
            can,
            resultados.Count,
            porcentaje,
            semaforo,
            simulado,
            resultados.Where(r => r.Estado == EstadoPrueba.NoProbada).Select(r => r.Id).ToList(),
            resultados.Where(r => r.Estado == EstadoPrueba.Fallada).Select(r => r.Id).ToList(),
            sinProbar,
            codigo);
    }

    /// <summary>Texto del resumen en el idioma del usuario (semaforo con texto y simbolo, nunca solo color).</summary>
    /// <param name="t">Traductor.</param>
    /// <returns>Lineas del resumen.</returns>
    public IReadOnlyList<string> Renderizar(Traductor t)
    {
        List<string> l = new()
        {
            t.T("res.titulo"),
            t.T("res.semaforo", t.T("res.sem." + Semaforo.ToString().ToLowerInvariant())),
            t.T("res.cuentas", Superadas, Falladas, NoProbadas, Canceladas),
            t.T("res.porcentaje", Estadistica.Formato(PorcentajeConfirmado))
        };
        if (Simulado)
        {
            l.Add(t.T("res.simulado"));
        }

        if (IdsFalladas.Count > 0)
        {
            l.Add(t.T("res.falladas", string.Join(", ", IdsFalladas)));
        }

        if (IdsNoProbadas.Count > 0)
        {
            l.Add(t.T("res.no_probadas", string.Join(", ", IdsNoProbadas)));
        }

        if (ObligatoriasSinProbar.Count > 0)
        {
            l.Add(t.T("res.incompleta", ObligatoriasSinProbar.Count));
        }

        l.Add(t.T("res.salida", CodigoSalida));
        return l;
    }
}
