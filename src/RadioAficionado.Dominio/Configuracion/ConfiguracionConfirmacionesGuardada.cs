using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.Configuracion;

/// <summary>
/// Modo de envío automático de contactos a los servicios de confirmación.
/// </summary>
public enum ModoEnvioAutomatico
{
    /// <summary>No se envía nada sin acción del usuario (valor por defecto).</summary>
    Desactivado,

    /// <summary>Se envía poco después de guardar un contacto (comprobación cada 30 s, envío en menos de 60 s).</summary>
    AlGuardar,

    /// <summary>Se envían los pendientes cada cierto intervalo.</summary>
    Periodico
}

/// <summary>
/// Ajustes de la automatización de confirmaciones (Fase 6 del PRP). Todo viene desactivado por defecto.
/// </summary>
public sealed class AutomatizacionConfirmaciones
{
    /// <summary>Intervalo mínimo permitido para envíos y descargas periódicas, en minutos.</summary>
    public const int IntervaloMinimoMinutos = 5;

    /// <summary>Modo de envío automático.</summary>
    public ModoEnvioAutomatico ModoEnvio { get; set; } = ModoEnvioAutomatico.Desactivado;

    /// <summary>Intervalo del envío periódico, en minutos (mínimo 5).</summary>
    public int IntervaloEnvioMinutos { get; set; } = 60;

    /// <summary>Si es true, se descargan confirmaciones periódicamente.</summary>
    public bool DescargaPeriodica { get; set; }

    /// <summary>Intervalo de la descarga periódica, en horas (mínimo 1).</summary>
    public int IntervaloDescargaHoras { get; set; } = 12;

    /// <summary>Servicios a los que se envía automáticamente (solo LoTW, eQSL y Club Log).</summary>
    public List<ServicioExterno> ServiciosEnvio { get; set; } = new();

    /// <summary>Servicios de los que se descargan confirmaciones automáticamente (solo LoTW y eQSL).</summary>
    public List<ServicioExterno> ServiciosDescarga { get; set; } = new();

    /// <summary>Si es true, se generan avisos de novedades (nuevas confirmaciones, rechazos, pausas).</summary>
    public bool AvisarNovedades { get; set; } = true;
}

/// <summary>
/// Ajustes de confirmaciones que se guardan en el fichero de configuración del usuario.
/// NUNCA contiene contraseñas ni claves: esas viven cifradas en el <see cref="IAlmacenCredenciales"/>.
/// </summary>
public sealed class ConfiguracionConfirmacionesGuardada
{
    /// <summary>Usuario de LoTW (indicativo o nombre de acceso).</summary>
    public string LoTWUsuario { get; set; } = string.Empty;

    /// <summary>Ruta de TQSL; vacía para detectarla automáticamente.</summary>
    public string? LoTWRutaTqsl { get; set; }

    /// <summary>Indicativo propio de la ubicación única de TQSL (cuando no hay lista por indicativo).</summary>
    public string LoTWIndicativoPropio { get; set; } = string.Empty;

    /// <summary>Nombre de la ubicación de estación de TQSL de uso único.</summary>
    public string? LoTWNombreUbicacion { get; set; }

    /// <summary>Plantilla de argumentos de TQSL; vacía usa la de por defecto.</summary>
    public string? LoTWPlantillaArgumentos { get; set; }

    /// <summary>Tiempo máximo de TQSL, en segundos.</summary>
    public int LoTWTiempoEsperaSegundos { get; set; } = 120;

    /// <summary>Ubicaciones de TQSL por indicativo propio (varios indicativos, cada uno con su certificado).</summary>
    public List<UbicacionLoTW> LoTWUbicaciones { get; set; } = new();

    /// <summary>Usuario de eQSL.</summary>
    public string EQslUsuario { get; set; } = string.Empty;

    /// <summary>Correo de Club Log.</summary>
    public string ClubLogEmail { get; set; } = string.Empty;

    /// <summary>Indicativo registrado en Club Log.</summary>
    public string ClubLogIndicativo { get; set; } = string.Empty;

    /// <summary>Ajustes de la automatización.</summary>
    public AutomatizacionConfirmaciones Automatizacion { get; set; } = new();

    /// <summary>Sincronización opcional del estado con la Web (desactivada por defecto).</summary>
    public SincronizacionWebConfirmaciones SincronizacionWeb { get; set; } = new();
}
