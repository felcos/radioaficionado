using System.Globalization;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Estaciones;

namespace RadioAficionado.Servicio.EstacionCompartida;

/// <summary>Periodo de una cuota.</summary>
public enum PeriodoCuota
{
    /// <summary>Dia natural en la zona de la estacion.</summary>
    Dia,

    /// <summary>Semana (de lunes a domingo) en la zona de la estacion.</summary>
    Semana,

    /// <summary>Mes natural en la zona de la estacion.</summary>
    Mes
}

/// <summary>Magnitud medida por una cuota.</summary>
public enum TipoCuota
{
    /// <summary>Tiempo de transmision.</summary>
    Transmision,

    /// <summary>Tiempo conectado.</summary>
    Conexion,

    /// <summary>Numero de sesiones.</summary>
    Sesiones
}

/// <summary>Estado de una cuota concreta de una persona.</summary>
/// <param name="Tipo">Magnitud.</param>
/// <param name="Periodo">Periodo.</param>
/// <param name="Limite">Limite (en segundos, o en sesiones).</param>
/// <param name="Consumido">Consumido en el periodo.</param>
/// <param name="ReinicioEn">Cuando se reinicia el periodo.</param>
public sealed record EstadoCuota(TipoCuota Tipo, PeriodoCuota Periodo, double Limite, double Consumido, DateTimeOffset ReinicioEn)
{
    /// <summary>True si se agoto.</summary>
    public bool Agotada => Consumido >= Limite;

    /// <summary>True si se llego al 80 % (y no se agoto).</summary>
    public bool Aviso80 => Consumido >= Limite * 0.8 && !Agotada;

    /// <summary>Codigo estable del motivo para las interfaces.</summary>
    public string Codigo => $"cuota_{Tipo.ToString().ToLowerInvariant()}_{Periodo.ToString().ToLowerInvariant()}";
}

/// <summary>Aviso de cuota generado una sola vez por periodo (80 % o 100 %).</summary>
/// <param name="ActorId">Persona.</param>
/// <param name="Cuota">Cuota que lo origino.</param>
/// <param name="Agotada">True si es el aviso del 100 %.</param>
public sealed record AvisoCuota(string ActorId, EstadoCuota Cuota, bool Agotada);

/// <summary>
/// Contadores de cuota por persona (tiempo de transmision, tiempo conectado y sesiones, por dia, semana y mes en la zona horaria de la estacion).
/// Viven en la estacion de casa, son la fuente para APLICAR las cuotas y se guardan en <c>contadores-estacion.json</c>.
/// </summary>
public sealed class ContadoresCuotaEstacion
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private sealed class Registro
    {
        public string Dia { get; set; } = string.Empty;

        public string Semana { get; set; } = string.Empty;

        public string Mes { get; set; } = string.Empty;

        public double[] Tx { get; set; } = new double[3];

        public double[] Conexion { get; set; } = new double[3];

        public double Sesiones { get; set; }

        public List<string> Avisados { get; set; } = new();
    }

    private readonly string? _ruta;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private readonly Dictionary<string, Registro> _registros = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _transmitiendoDesde = new(StringComparer.Ordinal);

    /// <summary>Crea los contadores.</summary>
    /// <param name="ruta">Ruta de <c>contadores-estacion.json</c> (null = solo en memoria).</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    public ContadoresCuotaEstacion(string? ruta = null, TimeProvider? reloj = null)
    {
        _ruta = ruta;
        _reloj = reloj ?? TimeProvider.System;
        if (ruta is not null && File.Exists(ruta))
        {
            try
            {
                Dictionary<string, Registro>? leidos = JsonSerializer.Deserialize<Dictionary<string, Registro>>(File.ReadAllText(ruta), _json);
                if (leidos is not null)
                {
                    foreach (KeyValuePair<string, Registro> par in leidos)
                    {
                        _registros[par.Key] = par.Value;
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Contadores danados: se empieza de cero (nunca bloquea la operacion del propietario).
            }
        }
    }

    /// <summary>
    /// Tope del consumo en vivo de una sola transmision (210 s: el coordinador de PTT corta a los 180 s y la web a los 185 s). Una transmision
    /// "en vivo" mas larga es en realidad una anotacion que nadie cerro (la orden se acepto pero el PTT no se concedio, por ejemplo por
    /// <c>OcupadoPorOtro</c>): se descarta en vez de agotar la cuota de la persona sin haber emitido.
    /// </summary>
    public static readonly TimeSpan DuracionMaximaTransmisionViva = TimeSpan.FromSeconds(210);

    /// <summary>Anota que la persona empieza a transmitir (el consumo en vivo cuenta para las cuotas).</summary>
    /// <param name="actorId">Persona.</param>
    public void IniciarTransmision(string actorId)
    {
        lock (_bloqueo)
        {
            DescartarSiCaducada(actorId);
            _transmitiendoDesde.TryAdd(actorId, _reloj.GetUtcNow());
        }
    }

    /// <summary>Segundos de la transmision en curso; si supera el tope se descarta la anotacion huerfana y cuenta 0. Llamar bajo cerrojo.</summary>
    private double SegundosVivos(string actorId)
    {
        DescartarSiCaducada(actorId);
        return _transmitiendoDesde.TryGetValue(actorId, out DateTimeOffset d) ? Math.Max(0, (_reloj.GetUtcNow() - d).TotalSeconds) : 0;
    }

    private void DescartarSiCaducada(string actorId)
    {
        if (_transmitiendoDesde.TryGetValue(actorId, out DateTimeOffset d) && _reloj.GetUtcNow() - d > DuracionMaximaTransmisionViva)
        {
            _transmitiendoDesde.Remove(actorId);
        }
    }

    /// <summary>Anota que la persona dejo de transmitir y suma el tiempo a sus contadores.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="zona">Zona horaria de la estacion.</param>
    public void FinalizarTransmision(string actorId, TimeZoneInfo zona)
    {
        lock (_bloqueo)
        {
            if (_transmitiendoDesde.Remove(actorId, out DateTimeOffset desde))
            {
                TimeSpan duracion = _reloj.GetUtcNow() - desde;
                SumarTransmision(actorId, duracion > DuracionMaximaTransmisionViva ? DuracionMaximaTransmisionViva : duracion, zona);
            }
        }
    }

    /// <summary>Suma tiempo de transmision.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="duracion">Duracion.</param>
    /// <param name="zona">Zona horaria.</param>
    public void SumarTransmision(string actorId, TimeSpan duracion, TimeZoneInfo zona)
    {
        if (duracion <= TimeSpan.Zero)
        {
            return;
        }

        lock (_bloqueo)
        {
            Registro r = Obtener(actorId, zona);
            for (int i = 0; i < 3; i++)
            {
                r.Tx[i] += duracion.TotalSeconds;
            }

            Guardar();
        }
    }

    /// <summary>Suma tiempo conectado.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="duracion">Duracion.</param>
    /// <param name="zona">Zona horaria.</param>
    public void SumarConexion(string actorId, TimeSpan duracion, TimeZoneInfo zona)
    {
        if (duracion <= TimeSpan.Zero)
        {
            return;
        }

        lock (_bloqueo)
        {
            Registro r = Obtener(actorId, zona);
            for (int i = 0; i < 3; i++)
            {
                r.Conexion[i] += duracion.TotalSeconds;
            }

            Guardar();
        }
    }

    /// <summary>Anota una sesion nueva.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="zona">Zona horaria.</param>
    public void RegistrarSesion(string actorId, TimeZoneInfo zona)
    {
        lock (_bloqueo)
        {
            Obtener(actorId, zona).Sesiones++;
            Guardar();
        }
    }

    /// <summary>Consumo de transmision en segundos (incluye la transmision en curso).</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="periodo">Periodo.</param>
    /// <param name="zona">Zona horaria.</param>
    /// <returns>Segundos.</returns>
    public double SegundosTransmitidos(string actorId, PeriodoCuota periodo, TimeZoneInfo zona)
    {
        lock (_bloqueo)
        {
            Registro r = Obtener(actorId, zona);
            return r.Tx[(int)periodo] + SegundosVivos(actorId);
        }
    }

    /// <summary>Evalua todas las cuotas fijadas a una persona.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="cuotas">Cuotas.</param>
    /// <param name="zona">Zona horaria.</param>
    /// <returns>Estados de las cuotas con limite.</returns>
    public IReadOnlyList<EstadoCuota> Evaluar(string actorId, CuotasOperador cuotas, TimeZoneInfo zona)
    {
        ArgumentNullException.ThrowIfNull(cuotas);
        lock (_bloqueo)
        {
            Registro r = Obtener(actorId, zona);
            double vivo = SegundosVivos(actorId);
            List<EstadoCuota> lista = new();
            void Anadir(TipoCuota tipo, PeriodoCuota periodo, int limiteMinutos, double consumidoSegundos)
            {
                if (limiteMinutos > 0)
                {
                    lista.Add(new EstadoCuota(tipo, periodo, limiteMinutos * 60.0, consumidoSegundos, Reinicio(periodo, zona)));
                }
            }

            Anadir(TipoCuota.Transmision, PeriodoCuota.Dia, cuotas.TransmisionMinutosDia, r.Tx[0] + vivo);
            Anadir(TipoCuota.Transmision, PeriodoCuota.Semana, cuotas.TransmisionMinutosSemana, r.Tx[1] + vivo);
            Anadir(TipoCuota.Transmision, PeriodoCuota.Mes, cuotas.TransmisionMinutosMes, r.Tx[2] + vivo);
            Anadir(TipoCuota.Conexion, PeriodoCuota.Dia, cuotas.ConexionMinutosDia, r.Conexion[0]);
            Anadir(TipoCuota.Conexion, PeriodoCuota.Semana, cuotas.ConexionMinutosSemana, r.Conexion[1]);
            Anadir(TipoCuota.Conexion, PeriodoCuota.Mes, cuotas.ConexionMinutosMes, r.Conexion[2]);
            if (cuotas.SesionesDia > 0)
            {
                lista.Add(new EstadoCuota(TipoCuota.Sesiones, PeriodoCuota.Dia, cuotas.SesionesDia, r.Sesiones, Reinicio(PeriodoCuota.Dia, zona)));
            }

            return lista;
        }
    }

    /// <summary>Primera cuota agotada de una persona (null si ninguna).</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="cuotas">Cuotas.</param>
    /// <param name="zona">Zona horaria.</param>
    /// <returns>Cuota agotada o null.</returns>
    public EstadoCuota? PrimeraAgotada(string actorId, CuotasOperador cuotas, TimeZoneInfo zona)
        => Evaluar(actorId, cuotas, zona).FirstOrDefault(c => c.Agotada && c.Tipo != TipoCuota.Sesiones)
           ?? Evaluar(actorId, cuotas, zona).FirstOrDefault(c => c.Agotada);

    /// <summary>Avisos nuevos (80 % y 100 %): cada uno se emite una sola vez por periodo.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="cuotas">Cuotas.</param>
    /// <param name="zona">Zona horaria.</param>
    /// <returns>Avisos que se deben entregar ahora.</returns>
    public IReadOnlyList<AvisoCuota> AvisosPendientes(string actorId, CuotasOperador cuotas, TimeZoneInfo zona)
    {
        List<AvisoCuota> avisos = new();
        IReadOnlyList<EstadoCuota> estados = Evaluar(actorId, cuotas, zona);
        lock (_bloqueo)
        {
            Registro r = Obtener(actorId, zona);
            foreach (EstadoCuota c in estados)
            {
                if (c.Agotada && r.Avisados.Add100(c.Codigo))
                {
                    avisos.Add(new AvisoCuota(actorId, c, true));
                }
                else if (c.Aviso80 && r.Avisados.Add80(c.Codigo))
                {
                    avisos.Add(new AvisoCuota(actorId, c, false));
                }
            }

            if (avisos.Count > 0)
            {
                Guardar();
            }
        }

        return avisos;
    }

    private Registro Obtener(string actorId, TimeZoneInfo zona)
    {
        DateTime local = TimeZoneInfo.ConvertTime(_reloj.GetUtcNow(), zona).DateTime;
        string dia = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string semana = ISOWeek.GetYear(local).ToString(CultureInfo.InvariantCulture) + "-W" + ISOWeek.GetWeekOfYear(local).ToString("00", CultureInfo.InvariantCulture);
        string mes = local.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        if (!_registros.TryGetValue(actorId, out Registro? r))
        {
            r = new Registro { Dia = dia, Semana = semana, Mes = mes };
            _registros[actorId] = r;
        }

        // Cambio de periodo: los contadores del periodo se reinician segun la zona horaria de la estacion.
        if (r.Dia != dia)
        {
            r.Tx[0] = 0;
            r.Conexion[0] = 0;
            r.Sesiones = 0;
            r.Dia = dia;
            r.Avisados.RemoveAll(a => a.EndsWith("_dia", StringComparison.Ordinal) || a.Contains("_dia|", StringComparison.Ordinal));
        }

        if (r.Semana != semana)
        {
            r.Tx[1] = 0;
            r.Conexion[1] = 0;
            r.Semana = semana;
            r.Avisados.RemoveAll(a => a.Contains("_semana", StringComparison.Ordinal));
        }

        if (r.Mes != mes)
        {
            r.Tx[2] = 0;
            r.Conexion[2] = 0;
            r.Mes = mes;
            r.Avisados.RemoveAll(a => a.Contains("_mes", StringComparison.Ordinal));
        }

        return r;
    }

    private DateTimeOffset Reinicio(PeriodoCuota periodo, TimeZoneInfo zona)
    {
        DateTime local = TimeZoneInfo.ConvertTime(_reloj.GetUtcNow(), zona).DateTime.Date;
        DateTime siguiente = periodo switch
        {
            PeriodoCuota.Dia => local.AddDays(1),
            PeriodoCuota.Semana => local.AddDays(7 - (((int)local.DayOfWeek + 6) % 7)),
            _ => new DateTime(local.Year, local.Month, 1).AddMonths(1)
        };
        return new DateTimeOffset(siguiente, zona.GetUtcOffset(siguiente));
    }

    private void Guardar()
    {
        if (_ruta is null)
        {
            return;
        }

        try
        {
            string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            string temporal = _ruta + ".tmp";
            File.WriteAllText(temporal, JsonSerializer.Serialize(_registros, _json), new UTF8Encoding(false));
            File.Move(temporal, _ruta, true);
        }
        catch (IOException)
        {
            // Si no se puede guardar, los contadores siguen en memoria.
        }
    }
}

internal static class ExtensionesAvisos
{
    /// <summary>Anota el aviso del 80 % (devuelve true la primera vez).</summary>
    public static bool Add80(this List<string> lista, string codigo)
    {
        string clave = codigo + "|80";
        if (lista.Contains(clave))
        {
            return false;
        }

        lista.Add(clave);
        return true;
    }

    /// <summary>Anota el aviso del 100 % (devuelve true la primera vez).</summary>
    public static bool Add100(this List<string> lista, string codigo)
    {
        string clave = codigo + "|100";
        if (lista.Contains(clave))
        {
            return false;
        }

        lista.Add(clave);
        return true;
    }
}
