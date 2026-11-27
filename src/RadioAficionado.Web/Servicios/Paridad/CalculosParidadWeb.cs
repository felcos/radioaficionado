using RadioAficionado.Dominio.Awards;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Web.Servicios.Paridad;

/// <summary>Una entidad DXCC trabajada, con sus contactos y las bandas en las que se ha trabajado.</summary>
/// <param name="Numero">Numero DXCC.</param>
/// <param name="Nombre">Nombre canonico de la entidad (sin localizar).</param>
/// <param name="Prefijo">Prefijo principal.</param>
/// <param name="Continente">Codigo de continente.</param>
/// <param name="ZonaCq">Zona CQ.</param>
/// <param name="Qsos">Numero de contactos con la entidad.</param>
/// <param name="Bandas">Bandas en las que se ha trabajado, ordenadas.</param>
/// <param name="PrimerContactoUtc">Fecha del primer contacto.</param>
public sealed record EntidadTrabajadaWeb(
    int Numero,
    string Nombre,
    string Prefijo,
    string Continente,
    int ZonaCq,
    int Qsos,
    IReadOnlyList<BandaRadio> Bandas,
    DateTimeOffset PrimerContactoUtc);

/// <summary>Progreso por continente.</summary>
/// <param name="Continente">Codigo de continente.</param>
/// <param name="Trabajadas">Entidades activas trabajadas en el continente.</param>
/// <param name="Total">Entidades activas del continente.</param>
public sealed record ProgresoContinenteWeb(string Continente, int Trabajadas, int Total);

/// <summary>Resumen de DXCC y premios calculado a partir de una lista de contactos.</summary>
/// <param name="TotalContactos">Contactos analizados.</param>
/// <param name="TotalActivas">Entidades DXCC activas del catalogo.</param>
/// <param name="Trabajadas">Entidades trabajadas, ordenadas por numero de contactos descendente.</param>
/// <param name="PorBanda">Entidades trabajadas por banda.</param>
/// <param name="PorModo">Entidades trabajadas por modo.</param>
/// <param name="PorContinente">Progreso por continente.</param>
/// <param name="Diplomas">Progreso de WAC, WAZ, WAS y VUCC.</param>
/// <param name="Faltantes">Entidades activas aun sin trabajar.</param>
public sealed record ResumenDxccWeb(
    int TotalContactos,
    int TotalActivas,
    IReadOnlyList<EntidadTrabajadaWeb> Trabajadas,
    IReadOnlyList<KeyValuePair<BandaRadio, int>> PorBanda,
    IReadOnlyList<KeyValuePair<ModoOperacion, int>> PorModo,
    IReadOnlyList<ProgresoContinenteWeb> PorContinente,
    IReadOnlyList<ResumenDiploma> Diplomas,
    IReadOnlyList<EntidadDxcc> Faltantes)
{
    /// <summary>Porcentaje de entidades activas trabajadas (0-100).</summary>
    public double PorcentajeDxcc => TotalActivas == 0 ? 0 : Math.Round(100.0 * Trabajadas.Count / TotalActivas, 1);
}

/// <summary>Calcula el resumen DXCC y premios de la Web reutilizando las reglas del dominio.</summary>
public static class ConstructorResumenDxccWeb
{
    /// <summary>Construye el resumen a partir de los contactos del visitante (propios o de demostracion).</summary>
    /// <param name="qsos">Contactos.</param>
    /// <returns>Resumen DXCC y premios.</returns>
    public static ResumenDxccWeb Construir(IReadOnlyList<Qso> qsos)
    {
        ArgumentNullException.ThrowIfNull(qsos);

        EstadisticasDxcc estadisticas = new();
        EstadisticasAwards premios = new();
        // El catalogo puede repetir un numero DXCC (deuda de datos): se cuenta cada entidad una sola vez.
        IReadOnlyList<EntidadDxcc> activas = CatalogoDxcc.ObtenerActivas().GroupBy(e => e.Numero).Select(g => g.First()).ToList();

        Dictionary<int, (EntidadDxcc Entidad, int Qsos, HashSet<BandaRadio> Bandas, DateTimeOffset Primero)> acumulado = new();
        foreach (Qso qso in qsos)
        {
            EntidadDxcc? entidad = CatalogoDxcc.ObtenerPorIndicativo(qso.IndicativoContacto);
            if (entidad is null || entidad.Eliminada)
            {
                continue;
            }

            if (!acumulado.TryGetValue(entidad.Numero, out (EntidadDxcc Entidad, int Qsos, HashSet<BandaRadio> Bandas, DateTimeOffset Primero) actual))
            {
                actual = (entidad, 0, new HashSet<BandaRadio>(), qso.FechaHoraInicio);
            }

            BandaRadio? banda = qso.Frecuencia.ObtenerBanda();
            if (banda.HasValue)
            {
                actual.Bandas.Add(banda.Value);
            }

            DateTimeOffset primero = qso.FechaHoraInicio < actual.Primero ? qso.FechaHoraInicio : actual.Primero;
            acumulado[entidad.Numero] = (actual.Entidad, actual.Qsos + 1, actual.Bandas, primero);
        }

        List<EntidadTrabajadaWeb> trabajadas = acumulado.Values
            .Select(v => new EntidadTrabajadaWeb(
                v.Entidad.Numero,
                v.Entidad.Nombre,
                v.Entidad.Prefijo,
                v.Entidad.Continente,
                v.Entidad.ZonaCq,
                v.Qsos,
                v.Bandas.OrderBy(b => b).ToList(),
                v.Primero))
            .OrderByDescending(e => e.Qsos)
            .ThenBy(e => e.Nombre, StringComparer.Ordinal)
            .ToList();

        List<KeyValuePair<BandaRadio, int>> porBanda = estadisticas.PorBanda(qsos)
            .OrderBy(p => p.Key)
            .Select(p => new KeyValuePair<BandaRadio, int>(p.Key, p.Value.Count))
            .ToList();

        List<KeyValuePair<ModoOperacion, int>> porModo = estadisticas.PorModo(qsos)
            .OrderByDescending(p => p.Value.Count)
            .Select(p => new KeyValuePair<ModoOperacion, int>(p.Key, p.Value.Count))
            .ToList();

        HashSet<int> numerosTrabajados = acumulado.Keys.ToHashSet();
        List<ProgresoContinenteWeb> porContinente = activas
            .GroupBy(e => e.Continente)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new ProgresoContinenteWeb(g.Key, g.Count(e => numerosTrabajados.Contains(e.Numero)), g.Count()))
            .ToList();

        List<EntidadDxcc> faltantes = activas
            .Where(e => !numerosTrabajados.Contains(e.Numero))
            .OrderBy(e => e.Continente, StringComparer.Ordinal)
            .ThenBy(e => e.Nombre, StringComparer.Ordinal)
            .ToList();

        return new ResumenDxccWeb(qsos.Count, activas.Count, trabajadas, porBanda, porModo, porContinente, premios.CalcularTodos(qsos), faltantes);
    }
}

/// <summary>Sesion de operacion (contactos seguidos sin una pausa larga).</summary>
/// <param name="InicioUtc">Primer contacto.</param>
/// <param name="FinUtc">Ultimo contacto.</param>
/// <param name="Qsos">Contactos de la sesion.</param>
/// <param name="Entidades">Entidades DXCC distintas de la sesion.</param>
/// <param name="Zonas">Zonas CQ distintas de la sesion.</param>
public sealed record SesionContestWeb(DateTimeOffset InicioUtc, DateTimeOffset FinUtc, int Qsos, int Entidades, int Zonas)
{
    /// <summary>Duracion en horas (minimo 1 hora para que el ritmo no se dispare con una sesion corta).</summary>
    public double DuracionHoras => Math.Max(1.0, (FinUtc - InicioUtc).TotalHours);

    /// <summary>Ritmo medio de la sesion en contactos por hora.</summary>
    public double RitmoPorHora => Math.Round(Qsos / DuracionHoras, 1);
}

/// <summary>Estadisticas de ritmo (contactos por hora) calculadas sobre los contactos.</summary>
/// <param name="TotalQsos">Contactos analizados.</param>
/// <param name="DiasActivos">Dias con al menos un contacto.</param>
/// <param name="PorHoraUtc">Contactos por hora UTC del dia (24 posiciones).</param>
/// <param name="UltimosDias">Contactos por dia en los ultimos 30 dias (del mas antiguo al mas reciente).</param>
/// <param name="MejorVentanaQsos">Contactos de la mejor ventana de 60 minutos.</param>
/// <param name="MejorVentanaInicioUtc">Inicio de la mejor ventana de 60 minutos.</param>
/// <param name="Sesiones">Sesiones de operacion, la mas reciente primero.</param>
/// <param name="EntidadesTotales">Multiplicador de entidades DXCC.</param>
/// <param name="ZonasTotales">Multiplicador de zonas CQ.</param>
public sealed record RitmoContestWeb(
    int TotalQsos,
    int DiasActivos,
    IReadOnlyList<int> PorHoraUtc,
    IReadOnlyList<KeyValuePair<DateOnly, int>> UltimosDias,
    int MejorVentanaQsos,
    DateTimeOffset? MejorVentanaInicioUtc,
    IReadOnlyList<SesionContestWeb> Sesiones,
    int EntidadesTotales,
    int ZonasTotales)
{
    /// <summary>Ritmo medio por hora de actividad (contactos de las sesiones entre sus horas).</summary>
    public double RitmoMedioPorHora
    {
        get
        {
            double horas = Sesiones.Sum(s => s.DuracionHoras);
            return horas <= 0 ? 0 : Math.Round(Sesiones.Sum(s => s.Qsos) / horas, 1);
        }
    }

    /// <summary>Hora UTC con mas contactos (null si no hay contactos).</summary>
    public int? HoraMasActiva => TotalQsos == 0 ? null : PorHoraUtc.Select((n, h) => (n, h)).OrderByDescending(t => t.n).First().h;
}

/// <summary>Calcula el ritmo de operacion (estadisticas tipo contest) sobre una lista de contactos.</summary>
public static class AnalizadorRitmoContestWeb
{
    /// <summary>Pausa que separa dos sesiones de operacion.</summary>
    public static readonly TimeSpan PausaEntreSesiones = TimeSpan.FromMinutes(90);

    /// <summary>Analiza los contactos.</summary>
    /// <param name="qsos">Contactos (cualquier orden).</param>
    /// <param name="ahoraUtc">Instante de referencia para la serie de los ultimos 30 dias.</param>
    /// <returns>Estadisticas de ritmo.</returns>
    public static RitmoContestWeb Analizar(IReadOnlyList<Qso> qsos, DateTimeOffset ahoraUtc)
    {
        ArgumentNullException.ThrowIfNull(qsos);

        List<Qso> ordenados = qsos.OrderBy(q => q.FechaHoraInicio).ToList();
        int[] porHora = new int[24];
        foreach (Qso qso in ordenados)
        {
            porHora[qso.FechaHoraInicio.UtcDateTime.Hour]++;
        }

        DateOnly hoy = DateOnly.FromDateTime(ahoraUtc.UtcDateTime);
        Dictionary<DateOnly, int> porDia = ordenados
            .GroupBy(q => DateOnly.FromDateTime(q.FechaHoraInicio.UtcDateTime))
            .ToDictionary(g => g.Key, g => g.Count());
        List<KeyValuePair<DateOnly, int>> ultimosDias = Enumerable.Range(0, 30)
            .Select(i => hoy.AddDays(i - 29))
            .Select(d => new KeyValuePair<DateOnly, int>(d, porDia.GetValueOrDefault(d, 0)))
            .ToList();

        (int mejorQsos, DateTimeOffset? mejorInicio) = MejorVentana(ordenados);

        HashSet<int> entidades = new();
        HashSet<int> zonas = new();
        foreach (Qso qso in ordenados)
        {
            EntidadDxcc? entidad = CatalogoDxcc.ObtenerPorIndicativo(qso.IndicativoContacto);
            if (entidad is { Eliminada: false })
            {
                entidades.Add(entidad.Numero);
                zonas.Add(entidad.ZonaCq);
            }
        }

        return new RitmoContestWeb(
            ordenados.Count,
            porDia.Count,
            porHora,
            ultimosDias,
            mejorQsos,
            mejorInicio,
            Sesiones(ordenados),
            entidades.Count,
            zonas.Count);
    }

    private static (int Qsos, DateTimeOffset? Inicio) MejorVentana(IReadOnlyList<Qso> ordenados)
    {
        int mejor = 0;
        DateTimeOffset? inicioMejor = null;
        int izquierda = 0;
        for (int derecha = 0; derecha < ordenados.Count; derecha++)
        {
            while (ordenados[derecha].FechaHoraInicio - ordenados[izquierda].FechaHoraInicio >= TimeSpan.FromMinutes(60))
            {
                izquierda++;
            }

            int cuenta = derecha - izquierda + 1;
            if (cuenta > mejor)
            {
                mejor = cuenta;
                inicioMejor = ordenados[izquierda].FechaHoraInicio;
            }
        }

        return (mejor, inicioMejor);
    }

    private static IReadOnlyList<SesionContestWeb> Sesiones(IReadOnlyList<Qso> ordenados)
    {
        List<SesionContestWeb> sesiones = new();
        List<Qso> actual = new();
        foreach (Qso qso in ordenados)
        {
            if (actual.Count > 0 && qso.FechaHoraInicio - actual[^1].FechaHoraInicio > PausaEntreSesiones)
            {
                sesiones.Add(CrearSesion(actual));
                actual = new List<Qso>();
            }

            actual.Add(qso);
        }

        if (actual.Count > 0)
        {
            sesiones.Add(CrearSesion(actual));
        }

        sesiones.Reverse();
        return sesiones;
    }

    private static SesionContestWeb CrearSesion(IReadOnlyList<Qso> qsos)
    {
        HashSet<int> entidades = new();
        HashSet<int> zonas = new();
        foreach (Qso qso in qsos)
        {
            EntidadDxcc? entidad = CatalogoDxcc.ObtenerPorIndicativo(qso.IndicativoContacto);
            if (entidad is { Eliminada: false })
            {
                entidades.Add(entidad.Numero);
                zonas.Add(entidad.ZonaCq);
            }
        }

        return new SesionContestWeb(qsos[0].FechaHoraInicio, qsos[^1].FechaHoraInicio, qsos.Count, entidades.Count, zonas.Count);
    }
}

/// <summary>Una edicion de concurso del calendario.</summary>
/// <param name="Nombre">Nombre del concurso (nombre propio, no se traduce).</param>
/// <param name="InicioUtc">Inicio.</param>
/// <param name="FinUtc">Fin.</param>
/// <param name="Modos">Modos principales (CW, SSB, RTTY...).</param>
/// <param name="EnCurso">True si esta en marcha en el instante de referencia.</param>
public sealed record EdicionConcursoWeb(string Nombre, DateTimeOffset InicioUtc, DateTimeOffset FinUtc, string Modos, bool EnCurso)
{
    /// <summary>Duracion total en horas.</summary>
    public double DuracionHoras => (FinUtc - InicioUtc).TotalHours;
}

/// <summary>
/// Calendario orientativo de los grandes concursos de HF segun la regla de su fin de semana ("ultimo fin de semana completo de
/// octubre"...). Las fechas son orientativas: la regla oficial de cada edicion manda.
/// </summary>
public static class CalendarioConcursosWeb
{
    private sealed record Regla(string Nombre, string Modos, int Mes, int Fin, int DiaInicioOffset, TimeSpan HoraInicio, TimeSpan Duracion);

    // Fin de semana n-esimo (1 a 4) o -1 para el ultimo fin de semana completo del mes; offset de dias respecto al sabado.
    private static readonly Regla[] _reglas =
    {
        new("ARRL RTTY Roundup", "RTTY", 1, 1, 0, TimeSpan.FromHours(18), TimeSpan.FromHours(30)),
        new("CQ WW 160m CW", "CW", 1, -1, -1, TimeSpan.FromHours(22), TimeSpan.FromHours(48)),
        new("ARRL International DX CW", "CW", 2, 3, 0, TimeSpan.Zero, TimeSpan.FromHours(48)),
        new("ARRL International DX SSB", "SSB", 3, 1, 0, TimeSpan.Zero, TimeSpan.FromHours(48)),
        new("CQ WPX SSB", "SSB", 3, -1, 0, TimeSpan.Zero, TimeSpan.FromHours(48)),
        new("CQ WPX CW", "CW", 5, -1, 0, TimeSpan.Zero, TimeSpan.FromHours(48)),
        new("ARRL Field Day", "CW / SSB / Digital", 6, 4, 0, TimeSpan.FromHours(18), TimeSpan.FromHours(27)),
        new("IARU HF World Championship", "CW / SSB", 7, 2, 0, TimeSpan.FromHours(12), TimeSpan.FromHours(24)),
        new("CQ WW RTTY", "RTTY", 9, -1, 0, TimeSpan.Zero, TimeSpan.FromHours(48)),
        new("CQ WW SSB", "SSB", 10, -1, 0, TimeSpan.Zero, TimeSpan.FromHours(48)),
        new("ARRL Sweepstakes CW", "CW", 11, 1, 0, TimeSpan.FromHours(21), TimeSpan.FromHours(30)),
        new("ARRL Sweepstakes SSB", "SSB", 11, 3, 0, TimeSpan.FromHours(21), TimeSpan.FromHours(30)),
        new("CQ WW CW", "CW", 11, -1, 0, TimeSpan.Zero, TimeSpan.FromHours(48)),
        new("ARRL 160m", "CW", 12, 1, -1, TimeSpan.FromHours(22), TimeSpan.FromHours(42)),
        new("ARRL 10m", "CW / SSB", 12, 2, 0, TimeSpan.Zero, TimeSpan.FromHours(48))
    };

    /// <summary>Sabado del n-esimo fin de semana completo (sabado y domingo dentro del mes) o del ultimo si n es -1.</summary>
    /// <param name="anio">Anio.</param>
    /// <param name="mes">Mes (1-12).</param>
    /// <param name="ordinal">Ordinal (1 a 5) o -1 para el ultimo.</param>
    /// <returns>Fecha del sabado.</returns>
    public static DateOnly SabadoDeFinDeSemanaCompleto(int anio, int mes, int ordinal)
    {
        List<DateOnly> sabados = new();
        DateOnly dia = new(anio, mes, 1);
        while (dia.Month == mes)
        {
            if (dia.DayOfWeek == DayOfWeek.Saturday && dia.AddDays(1).Month == mes)
            {
                sabados.Add(dia);
            }

            dia = dia.AddDays(1);
        }

        return ordinal < 0 ? sabados[^1] : sabados[Math.Min(ordinal, sabados.Count) - 1];
    }

    /// <summary>Proxima edicion (o la que esta en curso) de cada concurso, ordenadas por fecha.</summary>
    /// <param name="ahoraUtc">Instante de referencia.</param>
    /// <returns>Ediciones ordenadas por inicio.</returns>
    public static IReadOnlyList<EdicionConcursoWeb> Proximas(DateTimeOffset ahoraUtc)
    {
        List<EdicionConcursoWeb> resultado = new();
        foreach (Regla regla in _reglas)
        {
            for (int anio = ahoraUtc.Year; anio <= ahoraUtc.Year + 1; anio++)
            {
                DateOnly sabado = SabadoDeFinDeSemanaCompleto(anio, regla.Mes, regla.Fin);
                DateTimeOffset inicio = new DateTimeOffset(sabado.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
                    .AddDays(regla.DiaInicioOffset) + regla.HoraInicio;
                DateTimeOffset fin = inicio + regla.Duracion;
                if (fin >= ahoraUtc)
                {
                    resultado.Add(new EdicionConcursoWeb(regla.Nombre, inicio, fin, regla.Modos, inicio <= ahoraUtc));
                    break;
                }
            }
        }

        return resultado.OrderBy(e => e.InicioUtc).ToList();
    }
}
