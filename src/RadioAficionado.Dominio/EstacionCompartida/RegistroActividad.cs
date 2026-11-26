using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace RadioAficionado.Dominio.Estaciones;

/// <summary>Tipo de evento del registro de actividad de una estacion.</summary>
public enum TipoEventoEstacion
{
    /// <summary>El propietario activo el uso compartido.</summary>
    EstacionHabilitada,

    /// <summary>El propietario desactivo el uso compartido.</summary>
    EstacionDeshabilitada,

    /// <summary>Se acepto un aviso legal o las reglas de la casa.</summary>
    AvisoLegalAceptado,

    /// <summary>Se cambio el modo estricto.</summary>
    ModoEstrictoCambiado,

    /// <summary>Corte general activado.</summary>
    CorteGeneral,

    /// <summary>Corte general levantado.</summary>
    CorteLevantado,

    /// <summary>Invitacion creada.</summary>
    InvitacionCreada,

    /// <summary>Invitacion revocada.</summary>
    InvitacionRevocada,

    /// <summary>Invitacion usada.</summary>
    InvitacionUsada,

    /// <summary>Intento de usar una invitacion caducada, agotada, revocada o invalida.</summary>
    InvitacionRechazada,

    /// <summary>Alta de un miembro.</summary>
    MiembroAlta,

    /// <summary>Miembro aprobado.</summary>
    MiembroAprobado,

    /// <summary>Miembro suspendido.</summary>
    MiembroSuspendido,

    /// <summary>Miembro reanudado.</summary>
    MiembroReanudado,

    /// <summary>Miembro revocado.</summary>
    MiembroRevocado,

    /// <summary>Cambio de rol o de limites.</summary>
    MiembroRolCambiado,

    /// <summary>Intento de aprobar desde un cliente remoto en modo estricto.</summary>
    AprobacionRechazadaRemota,

    /// <summary>Entrada a la estacion.</summary>
    SesionEntrada,

    /// <summary>Salida de la estacion.</summary>
    SesionSalida,

    /// <summary>Peticion de turno.</summary>
    TurnoPedido,

    /// <summary>Turno concedido.</summary>
    TurnoConcedido,

    /// <summary>Turno terminado.</summary>
    TurnoTerminado,

    /// <summary>Turno suspendido (el propietario tomo la radio, corte, etc.).</summary>
    TurnoSuspendido,

    /// <summary>Inicio de una transmision.</summary>
    TransmisionInicio,

    /// <summary>Fin de una transmision.</summary>
    TransmisionFin,

    /// <summary>Orden aceptada (frecuencia, modo, potencia...).</summary>
    OrdenAceptada,

    /// <summary>Orden denegada.</summary>
    OrdenDenegada,

    /// <summary>Expulsion de un miembro.</summary>
    Expulsion,

    /// <summary>Proteccion por SWR activada.</summary>
    ProteccionSwr,

    /// <summary>Aviso de cuota (80 %).</summary>
    CuotaAviso,

    /// <summary>Cuota agotada.</summary>
    CuotaAgotada,

    /// <summary>Recordatorio de identificacion.</summary>
    IdentificacionRecordada,

    /// <summary>Reserva creada.</summary>
    ReservaCreada,

    /// <summary>Reserva cancelada.</summary>
    ReservaCancelada,

    /// <summary>Entradas anonimizadas por retencion o por borrado de cuenta.</summary>
    RegistroAnonimizado,

    /// <summary>Licencia declarada caducada.</summary>
    LicenciaCaducada,

    /// <summary>El propietario tomo la radio en local.</summary>
    PropietarioTomaRadio,

    /// <summary>Licencia comprobada por el propietario.</summary>
    LicenciaComprobada
}

/// <summary>Entrada del registro de actividad: solo se anade, encadenada por hash a la anterior de su estacion.</summary>
public class EntradaRegistroEstacion
{
    /// <summary>Hash previo de la primera entrada de una cadena.</summary>
    public const string HashInicial = "0000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Orden de insercion dentro de la estacion (lo asigna el servicio de registro, unico por estacion): ordena la cadena sin depender de la fecha.</summary>
    public long Secuencia { get; set; }

    /// <summary>Estacion.</summary>
    public Guid EstacionId { get; set; }

    /// <summary>Actor (nulo si se anonimizo o si lo hizo el sistema).</summary>
    public string? UsuarioId { get; set; }

    /// <summary>Huella SHA-256 del actor: entra en el hash y permite anonimizar el actor sin romper la cadena.</summary>
    public string ActorHuella { get; set; } = string.Empty;

    /// <summary>Tipo de evento.</summary>
    public TipoEventoEstacion Tipo { get; set; }

    /// <summary>Momento (UTC).</summary>
    public DateTimeOffset Fecha { get; set; }

    /// <summary>Banda (texto).</summary>
    public string? Banda { get; set; }

    /// <summary>Modo (texto).</summary>
    public string? Modo { get; set; }

    /// <summary>Frecuencia en Hz.</summary>
    public long? FrecuenciaHz { get; set; }

    /// <summary>Potencia en vatios.</summary>
    public decimal? PotenciaW { get; set; }

    /// <summary>Duracion en segundos.</summary>
    public int? DuracionS { get; set; }

    /// <summary>Detalle en JSON: codigos y numeros, sin claves, codigos de invitacion ni direcciones IP.</summary>
    public string Detalle { get; set; } = "{}";

    /// <summary>Hash de la entrada anterior.</summary>
    public string HashPrevio { get; set; } = HashInicial;

    /// <summary>Hash de esta entrada.</summary>
    public string Hash { get; set; } = string.Empty;
}

/// <summary>Calculo del hash encadenado de las entradas del registro.</summary>
public static class CalculadorHashRegistro
{
    /// <summary>Huella de un actor (null o vacio = sistema).</summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <returns>SHA-256 en hexadecimal minusculas.</returns>
    public static string HuellaActor(string? usuarioId)
        => string.IsNullOrWhiteSpace(usuarioId)
            ? "sistema"
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("actor:" + usuarioId))).ToLowerInvariant();

    /// <summary>Calcula el hash de una entrada a partir de su contenido y del hash previo (no incluye el identificador del usuario).</summary>
    /// <param name="entrada">Entrada.</param>
    /// <returns>SHA-256 en hexadecimal minusculas.</returns>
    public static string Calcular(EntradaRegistroEstacion entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        CultureInfo c = CultureInfo.InvariantCulture;
        string material = string.Join(
            '|',
            entrada.HashPrevio,
            entrada.Id.ToString("N"),
            entrada.EstacionId.ToString("N"),
            entrada.ActorHuella,
            entrada.Tipo.ToString(),
            entrada.Fecha.UtcTicks.ToString(c),
            entrada.Banda ?? string.Empty,
            entrada.Modo ?? string.Empty,
            entrada.FrecuenciaHz?.ToString(c) ?? string.Empty,
            entrada.PotenciaW?.ToString("0.####", c) ?? string.Empty,
            entrada.DuracionS?.ToString(c) ?? string.Empty,
            entrada.Detalle);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material))).ToLowerInvariant();
    }

    /// <summary>Encadena una entrada nueva a la anterior (rellena hash previo y hash).</summary>
    /// <param name="entrada">Entrada nueva.</param>
    /// <param name="hashAnterior">Hash de la ultima entrada de la estacion (null = primera).</param>
    public static void Encadenar(EntradaRegistroEstacion entrada, string? hashAnterior)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        entrada.HashPrevio = string.IsNullOrWhiteSpace(hashAnterior) ? EntradaRegistroEstacion.HashInicial : hashAnterior;
        entrada.Hash = Calcular(entrada);
    }
}

/// <summary>Resultado de verificar la integridad de una cadena.</summary>
/// <param name="Integra">True si no se detecto ninguna alteracion.</param>
/// <param name="EntradasComprobadas">Numero de entradas recorridas.</param>
/// <param name="IdPrimerFallo">Primera entrada alterada o primera tras un hueco (null si es integra).</param>
/// <param name="Motivo">Que se detecto: contenido alterado, enlace roto o ultimo hash distinto.</param>
public sealed record ResultadoVerificacionRegistro(bool Integra, int EntradasComprobadas, Guid? IdPrimerFallo, string Motivo);

/// <summary>Verifica la cadena de hashes del registro (alteraciones, borrados intermedios y reordenaciones).</summary>
public static class VerificadorCadenaRegistro
{
    /// <summary>Recorre las entradas de una estacion ordenadas por fecha y comprueba hash propio y enlace con la anterior.</summary>
    /// <param name="entradasOrdenadas">Entradas ordenadas por fecha (y orden de insercion).</param>
    /// <param name="ultimoHashEsperado">Hash de la ultima entrada anotado aparte (null = no se comprueba; detecta el borrado del final).</param>
    /// <returns>Resultado.</returns>
    public static ResultadoVerificacionRegistro Verificar(IEnumerable<EntradaRegistroEstacion> entradasOrdenadas, string? ultimoHashEsperado = null)
    {
        ArgumentNullException.ThrowIfNull(entradasOrdenadas);
        EntradaRegistroEstacion? anterior = null;
        int n = 0;
        foreach (EntradaRegistroEstacion entrada in entradasOrdenadas)
        {
            n++;
            if (!string.Equals(CalculadorHashRegistro.Calcular(entrada), entrada.Hash, StringComparison.Ordinal))
            {
                return new ResultadoVerificacionRegistro(false, n, entrada.Id, "contenido_alterado");
            }

            // La primera entrada que queda es el ancla: tras la retencion se borra solo un prefijo antiguo.
            if (anterior is not null && !string.Equals(entrada.HashPrevio, anterior.Hash, StringComparison.Ordinal))
            {
                return new ResultadoVerificacionRegistro(false, n, entrada.Id, "enlace_roto");
            }

            anterior = entrada;
        }

        if (ultimoHashEsperado is not null && anterior is not null && !string.Equals(anterior.Hash, ultimoHashEsperado, StringComparison.Ordinal))
        {
            return new ResultadoVerificacionRegistro(false, n, anterior.Id, "final_distinto");
        }

        return new ResultadoVerificacionRegistro(true, n, null, string.Empty);
    }
}
