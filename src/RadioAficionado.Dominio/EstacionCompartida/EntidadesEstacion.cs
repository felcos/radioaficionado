using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Estaciones;

/// <summary>Estacion compartida de un propietario (una por propietario).</summary>
public class EstacionCompartida
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Usuario propietario (UNIQUE).</summary>
    public string PropietarioId { get; set; } = string.Empty;

    /// <summary>Uso compartido activo.</summary>
    public bool Habilitada { get; set; }

    /// <summary>Modo estricto (activado por defecto).</summary>
    public bool ModoEstricto { get; set; } = true;

    /// <summary>Corte general vigente.</summary>
    public bool CorteActivo { get; set; }

    /// <summary>Zona horaria (identificador IANA o de Windows) para cuotas y franjas.</summary>
    public string ZonaHoraria { get; set; } = "Europe/Madrid";

    /// <summary>Tope de oyentes de audio simultaneos (entre 0 y 20).</summary>
    public int MaxOyentesAudio { get; set; } = 3;

    /// <summary>Version del aviso legal aceptada por el propietario.</summary>
    public string? TextoLegalVersion { get; set; }

    /// <summary>Fecha de aceptacion del aviso legal.</summary>
    public DateTimeOffset? TextoLegalAceptadoEn { get; set; }

    /// <summary>Reglas de la casa del propietario (se muestran antes de unirse).</summary>
    public string ReglasDeLaCasa { get; set; } = string.Empty;

    /// <summary>Dias de retencion del registro de actividad (365 por defecto).</summary>
    public int RetencionDias { get; set; } = 365;

    /// <summary>Umbral de SWR a partir del cual se corta el PTT de un tercero (3:1: valor de partida no verificado para cada radio).</summary>
    public double UmbralSwr { get; set; } = 3.0;

    /// <summary>Tiempo maximo de un turno en segundos (600 por defecto).</summary>
    public int TurnoMaximoSegundos { get; set; } = 600;

    /// <summary>Inactividad maxima del titular en segundos (60 por defecto).</summary>
    public int InactividadMaximaSegundos { get; set; } = 60;

    /// <summary>Si el propietario permite transmitir a miembros cuya licencia no ha comprobado (desactivado por defecto).</summary>
    public bool PermiteSinLicenciaComprobada { get; set; }

    /// <summary>Fecha de creacion.</summary>
    public DateTimeOffset CreadaEn { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Persona que forma parte de una estacion (el propietario no es miembro).</summary>
public class MiembroEstacion
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Estacion.</summary>
    public Guid EstacionId { get; set; }

    /// <summary>Usuario (Identity).</summary>
    public string UsuarioId { get; set; } = string.Empty;

    /// <summary>Indicativo del usuario en el momento del alta (para el libro de estacion).</summary>
    public string Indicativo { get; set; } = string.Empty;

    /// <summary>Rol.</summary>
    public RolEstacion Rol { get; set; } = RolEstacion.SoloEscucha;

    /// <summary>Plantilla propia (si el rol es Personalizado o se partio de una).</summary>
    public Guid? PlantillaId { get; set; }

    /// <summary>Invitacion con la que entro (una persona revocada no puede volver a entrar con esa misma invitacion).</summary>
    public Guid? InvitacionId { get; set; }

    /// <summary>Estado.</summary>
    public EstadoMiembro Estado { get; set; } = EstadoMiembro.Pendiente;

    /// <summary>Limites y cuotas en JSON (<see cref="SerializadorLimites"/>).</summary>
    public string LimitesJson { get; set; } = "{}";

    /// <summary>Nivel de licencia declarado (no verificado por el producto).</summary>
    public NivelLicencia? NivelLicenciaDeclarado { get; set; }

    /// <summary>Pais declarado (ISO 3166-1 alfa-2).</summary>
    public string? PaisDeclarado { get; set; }

    /// <summary>Caducidad de la licencia declarada.</summary>
    public DateOnly? LicenciaCaducaEn { get; set; }

    /// <summary>Fecha en que el propietario confirmo haber comprobado la licencia.</summary>
    public DateTimeOffset? LicenciaComprobadaEn { get; set; }

    /// <summary>Version del aviso legal aceptada por el miembro.</summary>
    public string? TextoLegalVersion { get; set; }

    /// <summary>Fecha en que acepto el aviso legal y las reglas de la casa.</summary>
    public DateTimeOffset? ReglasAceptadasEn { get; set; }

    /// <summary>Alta.</summary>
    public DateTimeOffset AltaEn { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Caducidad del acceso (nulo = sin caducidad).</summary>
    public DateTimeOffset? CaducaEn { get; set; }

    /// <summary>Revocacion.</summary>
    public DateTimeOffset? RevocadoEn { get; set; }

    /// <summary>True si el estado permite alguna accion (activo y no caducado).</summary>
    /// <param name="ahora">Instante actual.</param>
    /// <returns>True si esta activo.</returns>
    public bool EstaActivo(DateTimeOffset ahora)
        => Estado == EstadoMiembro.Activo && (CaducaEn is null || CaducaEn > ahora);

    /// <summary>True si la licencia declarada ya caduco.</summary>
    /// <param name="hoy">Fecha actual en la zona de la estacion.</param>
    /// <returns>True si caduco.</returns>
    public bool LicenciaCaducada(DateOnly hoy) => LicenciaCaducaEn is not null && LicenciaCaducaEn < hoy;
}

/// <summary>Rol propio del propietario con permisos y limites reutilizables.</summary>
public class PlantillaRol
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Estacion.</summary>
    public Guid EstacionId { get; set; }

    /// <summary>Nombre.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Permisos en JSON (lista de nombres de <see cref="PermisoEstacion"/>).</summary>
    public string PermisosJson { get; set; } = "[]";

    /// <summary>Limites en JSON.</summary>
    public string LimitesJson { get; set; } = "{}";

    /// <summary>Lee los permisos.</summary>
    /// <returns>Conjunto de permisos (los nombres desconocidos se ignoran).</returns>
    public IReadOnlySet<PermisoEstacion> ObtenerPermisos()
    {
        HashSet<PermisoEstacion> conjunto = new();
        try
        {
            string[] nombres = JsonSerializer.Deserialize<string[]>(PermisosJson) ?? [];
            foreach (string nombre in nombres)
            {
                if (Enum.TryParse(nombre, out PermisoEstacion permiso) && Enum.IsDefined(permiso))
                {
                    conjunto.Add(permiso);
                }
            }
        }
        catch (JsonException)
        {
            // Plantilla danada: sin permisos.
        }

        return conjunto;
    }

    /// <summary>Guarda los permisos.</summary>
    /// <param name="permisos">Permisos.</param>
    public void EstablecerPermisos(IEnumerable<PermisoEstacion> permisos)
    {
        ArgumentNullException.ThrowIfNull(permisos);
        PermisosJson = JsonSerializer.Serialize(permisos.Distinct().Select(p => p.ToString()).OrderBy(p => p, StringComparer.Ordinal));
    }
}

/// <summary>Estado de una invitacion al usarla.</summary>
public enum EstadoInvitacion
{
    /// <summary>Vigente.</summary>
    Vigente = 0,

    /// <summary>Caducada.</summary>
    Caducada = 1,

    /// <summary>Todos los usos consumidos.</summary>
    Agotada = 2,

    /// <summary>Revocada por el propietario.</summary>
    Revocada = 3,

    /// <summary>El codigo no coincide.</summary>
    CodigoInvalido = 4
}

/// <summary>Invitacion a una estacion. El codigo NUNCA se guarda en claro: solo hash con sal y prefijo.</summary>
public class InvitacionEstacion
{
    /// <summary>Caducidad por defecto: 48 horas.</summary>
    public static readonly TimeSpan CaducidadPorDefecto = TimeSpan.FromHours(48);

    /// <summary>Caducidad de la invitacion de emergencia: 4 horas.</summary>
    public static readonly TimeSpan CaducidadEmergencia = TimeSpan.FromHours(4);

    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Estacion.</summary>
    public Guid EstacionId { get; set; }

    /// <summary>Hash del codigo (HMAC-SHA256 con la sal).</summary>
    public string HashCodigo { get; set; } = string.Empty;

    /// <summary>Sal aleatoria (base64).</summary>
    public string Salt { get; set; } = string.Empty;

    /// <summary>Primeros 8 caracteres del codigo (para buscar sin guardar el codigo).</summary>
    public string Prefijo { get; set; } = string.Empty;

    /// <summary>Rol que se otorga.</summary>
    public RolEstacion Rol { get; set; } = RolEstacion.SoloEscucha;

    /// <summary>Plantilla propia (rol Personalizado).</summary>
    public Guid? PlantillaId { get; set; }

    /// <summary>Limites en JSON.</summary>
    public string LimitesJson { get; set; } = "{}";

    /// <summary>Limites de la comparticion del receptor SDR en JSON (nulo = los por defecto). Propiedad del PRP de SDR avanzado, guardada en esta unica tabla.</summary>
    public string? LimitesSdrJson { get; set; }

    /// <summary>Mensaje de bienvenida y reglas de la casa.</summary>
    public string MensajeBienvenida { get; set; } = string.Empty;

    /// <summary>Usos maximos.</summary>
    public int UsosMaximos { get; set; } = 1;

    /// <summary>Usos realizados.</summary>
    public int UsosRealizados { get; set; }

    /// <summary>Caducidad.</summary>
    public DateTimeOffset CaducaEn { get; set; }

    /// <summary>Revocada.</summary>
    public bool Revocada { get; set; }

    /// <summary>Creacion.</summary>
    public DateTimeOffset CreadaEn { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>True si es una invitacion de emergencia (plantilla rapida).</summary>
    public bool Emergencia { get; set; }

    /// <summary>Etiqueta que el propietario da a la invitacion (nombre de la persona o del uso).</summary>
    public string Etiqueta { get; set; } = string.Empty;

    /// <summary>Estado de la invitacion en un instante (sin comprobar el codigo).</summary>
    /// <param name="ahora">Instante actual.</param>
    /// <returns>Estado.</returns>
    public EstadoInvitacion Estado(DateTimeOffset ahora)
    {
        if (Revocada)
        {
            return EstadoInvitacion.Revocada;
        }

        if (ahora >= CaducaEn)
        {
            return EstadoInvitacion.Caducada;
        }

        return UsosRealizados >= UsosMaximos ? EstadoInvitacion.Agotada : EstadoInvitacion.Vigente;
    }

    /// <summary>Comprueba el codigo y el estado; si todo es correcto, consume un uso.</summary>
    /// <param name="codigo">Codigo presentado.</param>
    /// <param name="ahora">Instante actual.</param>
    /// <returns>Resultado (Vigente = usada correctamente).</returns>
    public EstadoInvitacion Usar(string codigo, DateTimeOffset ahora)
    {
        if (!GeneradorCodigoInvitacion.Verificar(codigo, Salt, HashCodigo))
        {
            return EstadoInvitacion.CodigoInvalido;
        }

        EstadoInvitacion estado = Estado(ahora);
        if (estado == EstadoInvitacion.Vigente)
        {
            UsosRealizados++;
        }

        return estado;
    }
}

/// <summary>Reserva de una franja de operacion.</summary>
public class ReservaEstacion
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Estacion.</summary>
    public Guid EstacionId { get; set; }

    /// <summary>Usuario que reserva.</summary>
    public string UsuarioId { get; set; } = string.Empty;

    /// <summary>Inicio.</summary>
    public DateTimeOffset Inicio { get; set; }

    /// <summary>Fin (posterior al inicio).</summary>
    public DateTimeOffset Fin { get; set; }

    /// <summary>True si la reserva se solapa con otra franja.</summary>
    /// <param name="inicio">Inicio.</param>
    /// <param name="fin">Fin.</param>
    /// <returns>True si se solapan.</returns>
    public bool SeSolapaCon(DateTimeOffset inicio, DateTimeOffset fin) => Inicio < fin && inicio < Fin;
}

/// <summary>Generacion y verificacion de codigos de invitacion (patron de ClaveApi: sal y prefijo, nunca en claro).</summary>
public static class GeneradorCodigoInvitacion
{
    /// <summary>Longitud del prefijo.</summary>
    public const int LongitudPrefijo = 8;

    private const int BytesCodigo = 24;
    private const int BytesSal = 16;

    /// <summary>Genera un codigo nuevo.</summary>
    /// <returns>Codigo en claro (se muestra una sola vez), prefijo, sal y hash.</returns>
    public static (string Codigo, string Prefijo, string Salt, string Hash) Generar()
    {
        string codigo = Convert.ToBase64String(RandomNumberGenerator.GetBytes(BytesCodigo)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        byte[] sal = RandomNumberGenerator.GetBytes(BytesSal);
        return (codigo, codigo[..LongitudPrefijo], Convert.ToBase64String(sal), CalcularHash(codigo, sal));
    }

    /// <summary>Prefijo de un codigo presentado (vacio si es demasiado corto).</summary>
    /// <param name="codigo">Codigo.</param>
    /// <returns>Prefijo.</returns>
    public static string Prefijo(string? codigo)
        => !string.IsNullOrWhiteSpace(codigo) && codigo.Length >= LongitudPrefijo ? codigo[..LongitudPrefijo] : string.Empty;

    /// <summary>Verifica un codigo contra su sal y su hash en tiempo constante.</summary>
    /// <param name="codigo">Codigo presentado.</param>
    /// <param name="saltBase64">Sal en base64.</param>
    /// <param name="hashBase64">Hash esperado en base64.</param>
    /// <returns>True si coincide.</returns>
    public static bool Verificar(string? codigo, string saltBase64, string hashBase64)
    {
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length > 128 || string.IsNullOrWhiteSpace(saltBase64) || string.IsNullOrWhiteSpace(hashBase64))
        {
            return false;
        }

        try
        {
            byte[] esperado = Convert.FromBase64String(hashBase64);
            byte[] actual = Convert.FromBase64String(CalcularHash(codigo, Convert.FromBase64String(saltBase64)));
            return CryptographicOperations.FixedTimeEquals(esperado, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string CalcularHash(string codigo, byte[] sal)
        => Convert.ToBase64String(HMACSHA256.HashData(sal, Encoding.UTF8.GetBytes(codigo)));
}
