using RadioAficionado.Dominio.Compliance;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Sdr;

/// <summary>Rango de frecuencias en Hz (ambos extremos incluidos).</summary>
/// <param name="DesdeHz">Frecuencia inferior.</param>
/// <param name="HastaHz">Frecuencia superior.</param>
public sealed record RangoFrecuenciaHz(double DesdeHz, double HastaHz)
{
    /// <summary>True si la frecuencia esta dentro del rango.</summary>
    /// <param name="frecuenciaHz">Frecuencia.</param>
    /// <returns>True si esta dentro.</returns>
    public bool Contiene(double frecuenciaHz) => frecuenciaHz >= DesdeHz && frecuenciaHz <= HastaHz;
}

/// <summary>Bandas de aficionado por region ITU que se comparten por defecto (HF del plan de bandas mas VHF/UHF/SHF).</summary>
public static class BandasAficionSdr
{
    /// <summary>Bandas VHF y superiores por region (aproximacion para filtrar el espectro compartido; la norma de cada pais manda).</summary>
    private static readonly Dictionary<RegionItu, RangoFrecuenciaHz[]> _superiores = new()
    {
        [RegionItu.Region1] = new[]
        {
            new RangoFrecuenciaHz(50_000_000, 52_000_000), new RangoFrecuenciaHz(70_000_000, 70_500_000),
            new RangoFrecuenciaHz(144_000_000, 146_000_000), new RangoFrecuenciaHz(430_000_000, 440_000_000),
            new RangoFrecuenciaHz(1_240_000_000, 1_300_000_000), new RangoFrecuenciaHz(2_300_000_000, 2_450_000_000)
        },
        [RegionItu.Region2] = new[]
        {
            new RangoFrecuenciaHz(50_000_000, 54_000_000), new RangoFrecuenciaHz(144_000_000, 148_000_000),
            new RangoFrecuenciaHz(222_000_000, 225_000_000), new RangoFrecuenciaHz(420_000_000, 450_000_000),
            new RangoFrecuenciaHz(902_000_000, 928_000_000), new RangoFrecuenciaHz(1_240_000_000, 1_300_000_000)
        },
        [RegionItu.Region3] = new[]
        {
            new RangoFrecuenciaHz(50_000_000, 54_000_000), new RangoFrecuenciaHz(144_000_000, 148_000_000),
            new RangoFrecuenciaHz(430_000_000, 450_000_000), new RangoFrecuenciaHz(1_240_000_000, 1_300_000_000)
        }
    };

    /// <summary>Rangos de las bandas de aficionado de una region.</summary>
    /// <param name="region">Region ITU.</param>
    /// <returns>Rangos ordenados por frecuencia.</returns>
    public static IReadOnlyList<RangoFrecuenciaHz> Para(RegionItu region)
    {
        List<RangoFrecuenciaHz> rangos = new();
        foreach (PlanDeBanda plan in PlanDeBandaItu.ObtenerPlanesPorRegion(region))
        {
            if (plan.Segmentos.Count == 0)
            {
                continue;
            }

            rangos.Add(new RangoFrecuenciaHz(plan.Segmentos.Min(s => (double)s.FrecuenciaInicio.Hz), plan.Segmentos.Max(s => (double)s.FrecuenciaFin.Hz)));
        }

        rangos.AddRange(_superiores[region]);
        return rangos.OrderBy(r => r.DesdeHz).ToList();
    }
}

/// <summary>Limites de lo que un invitado puede hacer con el receptor compartido.</summary>
/// <param name="MaximoOyentes">Invitados simultaneos como maximo (3 por defecto).</param>
/// <param name="DuracionMaximaSesionMinutos">Cuota de tiempo por sesion en minutos.</param>
/// <param name="BytesMaximosPorSesion">Cuota de datos por sesion en bytes.</param>
/// <param name="ComandosPorSegundo">Comandos por segundo antes de limitar (20 por defecto).</param>
/// <param name="BandasPermitidas">Rangos que el invitado puede ver y sintonizar.</param>
/// <param name="BajaTasaDatos">Modo de baja tasa (menos resolucion de espectro y menos imagenes por segundo).</param>
/// <param name="KbitsAudioPorOyente">Tasa objetivo de audio por oyente en kbit/s.</param>
public sealed record LimitesComparticionSdr(
    int MaximoOyentes,
    int DuracionMaximaSesionMinutos,
    long BytesMaximosPorSesion,
    int ComandosPorSegundo,
    IReadOnlyList<RangoFrecuenciaHz> BandasPermitidas,
    bool BajaTasaDatos = false,
    int KbitsAudioPorOyente = 64);

/// <summary>Invitacion para escuchar el receptor (rol de solo escucha).</summary>
/// <param name="Id">Identificador publico (no secreto).</param>
/// <param name="Etiqueta">Nombre que el propietario le da.</param>
/// <param name="Creada">Fecha de creacion.</param>
/// <param name="Caduca">Fecha de caducidad.</param>
/// <param name="Limites">Limites de la invitacion.</param>
public sealed record InvitacionSdr(string Id, string Etiqueta, DateTimeOffset Creada, DateTimeOffset Caduca, LimitesComparticionSdr Limites);

/// <summary>Invitacion recien creada con su token (el token solo se entrega una vez y nunca se guarda).</summary>
/// <param name="Invitacion">Invitacion.</param>
/// <param name="Token">Token firmado que el invitado presenta.</param>
public sealed record InvitacionCreadaSdr(InvitacionSdr Invitacion, string Token);

/// <summary>Resultado de validar un token de invitacion.</summary>
/// <param name="Valida">True si es valido.</param>
/// <param name="Invitacion">Invitacion si es valida.</param>
/// <param name="Motivo">Motivo si no lo es (sin datos del token).</param>
public sealed record ResultadoValidacionInvitacion(bool Valida, InvitacionSdr? Invitacion, string? Motivo);

/// <summary>
/// Proveedor de invitaciones de SDR. La implementacion minima transitoria usa tokens firmados con caducidad y una lista de revocacion
/// persistida (solo identificadores y caducidad); la de estacion compartida la sustituira sin cambiar la politica de limites.
/// </summary>
public interface IProveedorInvitacionesSdr
{
    /// <summary>Se produjo una revocacion (identificador de la invitacion).</summary>
    event Action<string>? InvitacionRevocada;

    /// <summary>Crea una invitacion.</summary>
    /// <param name="etiqueta">Nombre.</param>
    /// <param name="duracion">Tiempo de validez.</param>
    /// <param name="limites">Limites.</param>
    /// <returns>Invitacion y token.</returns>
    InvitacionCreadaSdr Crear(string etiqueta, TimeSpan duracion, LimitesComparticionSdr limites);

    /// <summary>Valida un token (firma, caducidad y revocacion).</summary>
    /// <param name="token">Token presentado.</param>
    /// <returns>Resultado.</returns>
    ResultadoValidacionInvitacion Validar(string token);

    /// <summary>Revoca una invitacion de forma persistente.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>True si existia o se anoto.</returns>
    bool Revocar(string id);

    /// <summary>True si la invitacion esta revocada.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>True si esta revocada.</returns>
    bool EstaRevocada(string id);

    /// <summary>Invitaciones emitidas y vigentes (sin tokens).</summary>
    /// <returns>Lista.</returns>
    IReadOnlyList<InvitacionSdr> Listar();
}

/// <summary>Sesion de un invitado conectado.</summary>
/// <param name="Id">Identificador de la sesion.</param>
/// <param name="IdInvitacion">Invitacion usada.</param>
/// <param name="IdConexion">Conexion de transporte (para dirigir los mensajes).</param>
/// <param name="Inicio">Inicio de la sesion.</param>
/// <param name="Limites">Limites aplicables.</param>
/// <param name="BajaTasaDatos">Modo de baja tasa activo.</param>
/// <param name="CanalId">Receptor virtual propio (0 si aun no ha sintonizado).</param>
/// <param name="BytesEnviados">Datos enviados.</param>
public sealed record SesionInvitadoSdr(string Id, string IdInvitacion, string IdConexion, DateTimeOffset Inicio, LimitesComparticionSdr Limites, bool BajaTasaDatos, int CanalId, long BytesEnviados);

/// <summary>Resultado de un comando o una union de invitado, con el codigo HTTP equivalente.</summary>
/// <param name="Codigo">200 correcto, 400, 401, 403, 409 o 429.</param>
/// <param name="Mensaje">Motivo para mostrar al invitado (sin datos sensibles).</param>
/// <param name="Aviso">Aviso no fatal (por ejemplo la frecuencia se limito al borde de banda).</param>
public sealed record ResultadoComparticionSdr(int Codigo, string Mensaje, string? Aviso = null)
{
    /// <summary>True si el codigo es 200.</summary>
    public bool Correcto => Codigo == 200;
}

/// <summary>Entrada del registro de auditoria de la comparticion (sin tokens ni direcciones de red).</summary>
/// <param name="Hora">Instante.</param>
/// <param name="Evento">Tipo de evento (union, rechazo, comando, expulsion, revocacion, cuota...).</param>
/// <param name="IdInvitacion">Invitacion implicada (identificador no secreto) o null.</param>
/// <param name="Detalle">Detalle sin datos sensibles.</param>
public sealed record EntradaAuditoriaSdr(DateTimeOffset Hora, string Evento, string? IdInvitacion, string Detalle);
