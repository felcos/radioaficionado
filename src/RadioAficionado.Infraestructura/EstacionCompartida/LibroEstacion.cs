using System.Globalization;
using System.Text;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Infraestructura.Adif;

namespace RadioAficionado.Infraestructura.EstacionCompartida;

/// <summary>Un turno de operacion reconstruido a partir del registro.</summary>
/// <param name="UsuarioId">Quien opero.</param>
/// <param name="Indicativo">Indicativo del operador.</param>
/// <param name="Inicio">Inicio del turno.</param>
/// <param name="Fin">Fin del turno (null si sigue abierto).</param>
/// <param name="SegundosTransmitidos">Tiempo de transmision dentro del turno.</param>
/// <param name="Bandas">Bandas usadas.</param>
/// <param name="Modos">Modos usados.</param>
public sealed record TurnoLibro(string UsuarioId, string Indicativo, DateTimeOffset Inicio, DateTimeOffset? Fin, int SegundosTransmitidos, IReadOnlyList<string> Bandas, IReadOnlyList<string> Modos);

/// <summary>Contacto con el operador al que se atribuye.</summary>
/// <param name="Qso">Contacto.</param>
/// <param name="UsuarioId">Operador (null = el propietario, fuera de todo turno de terceros).</param>
/// <param name="Indicativo">Indicativo del operador.</param>
public sealed record ContactoAtribuido(Qso Qso, string? UsuarioId, string Indicativo);

/// <summary>Estadisticas de un miembro para el propietario.</summary>
/// <param name="UsuarioId">Persona.</param>
/// <param name="HorasConectado">Tiempo conectado en horas.</param>
/// <param name="HorasTransmitidas">Tiempo de transmision en horas.</param>
/// <param name="Bandas">Bandas usadas.</param>
/// <param name="Modos">Modos usados.</param>
/// <param name="Contactos">Contactos atribuidos.</param>
/// <param name="Turnos">Numero de turnos.</param>
/// <param name="Sesiones">Historial de sesiones (entrada y salida).</param>
public sealed record EstadisticasMiembro(string UsuarioId, double HorasConectado, double HorasTransmitidas, IReadOnlyList<string> Bandas, IReadOnlyList<string> Modos, int Contactos, int Turnos, IReadOnlyList<(DateTimeOffset Entrada, DateTimeOffset? Salida)> Sesiones);

/// <summary>
/// Libro de estacion: reconstruye los turnos desde el registro encadenado, atribuye cada contacto al operador que tenia el turno en ese
/// momento (sin anadir campos a <c>Qso</c>) y exporta CSV y ADIF con <c>OPERATOR</c> y <c>STATION_CALLSIGN</c> por contacto.
/// </summary>
public static class LibroEstacion
{
    private sealed record TurnoAbierto(DateTimeOffset Inicio, int Tx, HashSet<string> Bandas, HashSet<string> Modos);

    /// <summary>Reconstruye los turnos a partir de las entradas del registro (ordenadas por fecha).</summary>
    /// <param name="registro">Entradas del registro de la estacion.</param>
    /// <param name="indicativos">Indicativo por usuario.</param>
    /// <returns>Turnos de la mas antigua a la mas reciente.</returns>
    public static IReadOnlyList<TurnoLibro> ReconstruirTurnos(IEnumerable<EntradaRegistroEstacion> registro, IReadOnlyDictionary<string, string> indicativos)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ArgumentNullException.ThrowIfNull(indicativos);
        List<EntradaRegistroEstacion> entradas = registro.OrderBy(e => e.Fecha).ToList();
        List<TurnoLibro> turnos = new();
        Dictionary<string, TurnoAbierto> abiertos = new(StringComparer.Ordinal);
        foreach (EntradaRegistroEstacion e in entradas)
        {
            string actor = e.UsuarioId ?? string.Empty;
            switch (e.Tipo)
            {
                case TipoEventoEstacion.TurnoConcedido when actor.Length > 0:
                    abiertos[actor] = new TurnoAbierto(e.Fecha, 0, new HashSet<string>(), new HashSet<string>());
                    break;
                case TipoEventoEstacion.TransmisionFin when abiertos.TryGetValue(actor, out TurnoAbierto? a1):
                    abiertos[actor] = a1 with { Tx = a1.Tx + (e.DuracionS ?? 0) };
                    break;
                case TipoEventoEstacion.OrdenAceptada or TipoEventoEstacion.TransmisionInicio when abiertos.TryGetValue(actor, out TurnoAbierto? a2):
                    if (!string.IsNullOrWhiteSpace(e.Banda))
                    {
                        a2.Bandas.Add(e.Banda);
                    }

                    if (!string.IsNullOrWhiteSpace(e.Modo))
                    {
                        a2.Modos.Add(e.Modo);
                    }

                    break;
                case TipoEventoEstacion.TurnoTerminado or TipoEventoEstacion.TurnoSuspendido when abiertos.Remove(actor, out TurnoAbierto? a3):
                    turnos.Add(Cerrar(actor, a3, e.Fecha, indicativos));
                    break;
            }
        }

        foreach (KeyValuePair<string, TurnoAbierto> par in abiertos)
        {
            turnos.Add(Cerrar(par.Key, par.Value, null, indicativos));
        }

        return turnos.OrderBy(t => t.Inicio).ToList();
    }

    /// <summary>Atribuye cada contacto al operador que tenia el turno cuando empezo (los de fuera de un turno de tercero son del propietario).</summary>
    /// <param name="qsos">Contactos del libro de la estacion.</param>
    /// <param name="turnos">Turnos reconstruidos.</param>
    /// <param name="indicativoEstacion">Indicativo de la estacion (propietario).</param>
    /// <returns>Contactos con su operador.</returns>
    public static IReadOnlyList<ContactoAtribuido> AtribuirContactos(IEnumerable<Qso> qsos, IReadOnlyList<TurnoLibro> turnos, string indicativoEstacion)
    {
        ArgumentNullException.ThrowIfNull(qsos);
        ArgumentNullException.ThrowIfNull(turnos);
        List<ContactoAtribuido> lista = new();
        foreach (Qso q in qsos)
        {
            TurnoLibro? turno = turnos.FirstOrDefault(t => q.FechaHoraInicio >= t.Inicio && (t.Fin is null || q.FechaHoraInicio <= t.Fin));
            lista.Add(turno is null ? new ContactoAtribuido(q, null, indicativoEstacion) : new ContactoAtribuido(q, turno.UsuarioId, turno.Indicativo));
        }

        return lista;
    }

    /// <summary>Exporta los contactos a ADIF con <c>OPERATOR</c> (quien opero) y <c>STATION_CALLSIGN</c> (indicativo de la estacion) en cada uno.</summary>
    /// <param name="contactos">Contactos atribuidos.</param>
    /// <param name="indicativoEstacion">Indicativo de la estacion.</param>
    /// <returns>Texto ADIF.</returns>
    public static string ExportarAdif(IEnumerable<ContactoAtribuido> contactos, string indicativoEstacion)
    {
        ArgumentNullException.ThrowIfNull(contactos);
        List<RegistroAdif> registros = new();
        foreach (ContactoAtribuido c in contactos)
        {
            RegistroAdif r = ConvertidorAdifQso.ConvertirAAdif(c.Qso);
            r.IndicativoPropio = indicativoEstacion;
            r.Operador = c.Indicativo;
            registros.Add(r);
        }

        return GeneradorAdif.Generar(registros);
    }

    /// <summary>Exporta los turnos a CSV (sesiones, transmisiones y operador de cada una).</summary>
    /// <param name="turnos">Turnos.</param>
    /// <param name="contactos">Contactos atribuidos (para contarlos por turno).</param>
    /// <returns>Texto CSV.</returns>
    public static string ExportarCsv(IReadOnlyList<TurnoLibro> turnos, IReadOnlyList<ContactoAtribuido> contactos)
    {
        ArgumentNullException.ThrowIfNull(turnos);
        ArgumentNullException.ThrowIfNull(contactos);
        CultureInfo c = CultureInfo.InvariantCulture;
        StringBuilder sb = new();
        sb.AppendLine("inicio_utc;fin_utc;operador;indicativo;duracion_s;transmision_s;bandas;modos;contactos");
        foreach (TurnoLibro t in turnos)
        {
            int n = contactos.Count(x => x.UsuarioId == t.UsuarioId && x.Qso.FechaHoraInicio >= t.Inicio && (t.Fin is null || x.Qso.FechaHoraInicio <= t.Fin));
            sb.Append(t.Inicio.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", c)).Append(';')
              .Append(t.Fin?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", c)).Append(';')
              .Append(ServicioRegistroActividad.CampoCsv(t.UsuarioId)).Append(';')
              .Append(ServicioRegistroActividad.CampoCsv(t.Indicativo)).Append(';')
              .Append(t.Fin is { } fin ? ((int)(fin - t.Inicio).TotalSeconds).ToString(c) : string.Empty).Append(';')
              .Append(t.SegundosTransmitidos.ToString(c)).Append(';')
              .Append(ServicioRegistroActividad.CampoCsv(string.Join(' ', t.Bandas))).Append(';')
              .Append(ServicioRegistroActividad.CampoCsv(string.Join(' ', t.Modos))).Append(';')
              .AppendLine(n.ToString(c));
        }

        return sb.ToString();
    }

    /// <summary>Estadisticas de un miembro: horas conectado y transmitidas, bandas y modos usados, contactos atribuidos y sesiones.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="registro">Entradas del registro de la estacion.</param>
    /// <param name="contactos">Contactos atribuidos.</param>
    /// <param name="ahora">Instante actual (cierra las sesiones abiertas).</param>
    /// <returns>Estadisticas.</returns>
    public static EstadisticasMiembro Estadisticas(string usuarioId, IEnumerable<EntradaRegistroEstacion> registro, IReadOnlyList<ContactoAtribuido> contactos, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ArgumentNullException.ThrowIfNull(contactos);
        List<EntradaRegistroEstacion> propias = registro.Where(e => e.UsuarioId == usuarioId).OrderBy(e => e.Fecha).ToList();
        List<(DateTimeOffset, DateTimeOffset?)> sesiones = new();
        DateTimeOffset? entrada = null;
        double segundosConectado = 0;
        foreach (EntradaRegistroEstacion e in propias)
        {
            if (e.Tipo == TipoEventoEstacion.SesionEntrada && entrada is null)
            {
                entrada = e.Fecha;
            }
            else if (e.Tipo == TipoEventoEstacion.SesionSalida && entrada is { } ini)
            {
                sesiones.Add((ini, e.Fecha));
                segundosConectado += (e.Fecha - ini).TotalSeconds;
                entrada = null;
            }
        }

        if (entrada is { } abierta)
        {
            sesiones.Add((abierta, null));
            segundosConectado += Math.Max(0, (ahora - abierta).TotalSeconds);
        }

        double tx = propias.Where(e => e.Tipo == TipoEventoEstacion.TransmisionFin).Sum(e => e.DuracionS ?? 0);
        List<string> bandas = propias.Where(e => e.Tipo is TipoEventoEstacion.OrdenAceptada or TipoEventoEstacion.TransmisionInicio && !string.IsNullOrWhiteSpace(e.Banda)).Select(e => e.Banda!).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        List<string> modos = propias.Where(e => e.Tipo is TipoEventoEstacion.OrdenAceptada or TipoEventoEstacion.TransmisionInicio && !string.IsNullOrWhiteSpace(e.Modo)).Select(e => e.Modo!).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        return new EstadisticasMiembro(
            usuarioId,
            Math.Round(segundosConectado / 3600.0, 2),
            Math.Round(tx / 3600.0, 2),
            bandas,
            modos,
            contactos.Count(c => c.UsuarioId == usuarioId),
            propias.Count(e => e.Tipo == TipoEventoEstacion.TurnoConcedido),
            sesiones);
    }

    private static TurnoLibro Cerrar(string actor, TurnoAbierto a, DateTimeOffset? fin, IReadOnlyDictionary<string, string> indicativos)
        => new(actor, indicativos.TryGetValue(actor, out string? ind) ? ind : actor, a.Inicio, fin, a.Tx, a.Bandas.OrderBy(x => x, StringComparer.Ordinal).ToList(), a.Modos.OrderBy(x => x, StringComparer.Ordinal).ToList());
}
