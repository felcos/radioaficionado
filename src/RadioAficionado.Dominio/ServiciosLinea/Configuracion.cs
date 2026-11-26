using System.Text.Json;

namespace RadioAficionado.Dominio.ServiciosLinea;

/// <summary>Ajustes de una fuente.</summary>
public sealed class AjustesFuente
{
    /// <summary>true si el usuario activo la fuente (por defecto desactivada: 0 peticiones sin activar).</summary>
    public bool Activa { get; set; }

    /// <summary>Tope diario de peticiones (0 = usar el valor por defecto de la fuente).</summary>
    public int TopeDiario { get; set; }
}

/// <summary>
/// Configuracion de servicios en linea (JSON, SIN secretos: las credenciales viven en el almacen cifrado).
/// </summary>
public sealed class AjustesServiciosLinea
{
    /// <summary>Minimo permitido del intervalo de spots (segundos).</summary>
    public const int MinimoIntervaloSpotsSegundos = 30;

    /// <summary>Minimo permitido del intervalo del calendario (horas).</summary>
    public const int MinimoIntervaloCalendarioHoras = 12;

    /// <summary>Ajustes por fuente (clave = nombre de <see cref="FuenteServicioLinea"/>).</summary>
    public Dictionary<string, AjustesFuente> Fuentes { get; set; } = new();

    /// <summary>Orden de la cadena de consulta de indicativos (por defecto QRZ y luego HamQTH).</summary>
    public List<FuenteServicioLinea> CadenaIndicativos { get; set; } = [FuenteServicioLinea.Qrz, FuenteServicioLinea.HamQth];

    /// <summary>Usuario de QRZ (no es un secreto).</summary>
    public string UsuarioQrz { get; set; } = string.Empty;

    /// <summary>Usuario de HamQTH (no es un secreto).</summary>
    public string UsuarioHamQth { get; set; } = string.Empty;

    /// <summary>Direccion https de una fuente alternativa de calendario en formato iCalendar (vacia = sin alternativa). Sin credenciales en la direccion.</summary>
    public string UrlCalendarioAlternativo { get; set; } = string.Empty;

    /// <summary>Caducidad de datos de indicativos en cache (dias).</summary>
    public int CaducidadDatosDias { get; set; } = 7;

    /// <summary>Caducidad de "no encontrado" (dias).</summary>
    public int CaducidadNegativoDias { get; set; } = 1;

    /// <summary>Modo estricto: no se guarda nada en cache.</summary>
    public bool ModoEstrictoCache { get; set; }

    /// <summary>Modo sin conexion: ninguna peticion externa de este bloque.</summary>
    public bool ModoSinConexion { get; set; }

    /// <summary>Conexion medida: se duplica el intervalo de consultas periodicas.</summary>
    public bool ConexionMedida { get; set; }

    /// <summary>Guardar direccion postal y correo del corresponsal (solo para QSL directa; por defecto no).</summary>
    public bool GuardarDireccionQsl { get; set; }

    /// <summary>Permite continuar el enriquecimiento masivo al dia siguiente tras agotar el tope.</summary>
    public bool EnriquecimientoContinuaAlDiaSiguiente { get; set; }

    /// <summary>Intervalo de consulta de spots (segundos, minimo 30).</summary>
    public int IntervaloSpotsSegundos { get; set; } = 60;

    /// <summary>Intervalo de consulta del calendario (horas, minimo 12).</summary>
    public int IntervaloCalendarioHoras { get; set; } = 12;

    /// <summary>Plazos de recordatorio de concursos favoritos (horas antes).</summary>
    public List<int> RecordatoriosHoras { get; set; } = [24, 1];

    /// <summary>Horario de silencio activo.</summary>
    public bool SilencioActivo { get; set; }

    /// <summary>Inicio del silencio (HH:mm, UTC).</summary>
    public string SilencioInicio { get; set; } = "23:00";

    /// <summary>Fin del silencio (HH:mm, UTC).</summary>
    public string SilencioFin { get; set; } = "07:00";

    /// <summary>Maximo de notificaciones por hora antes de agrupar en resumen.</summary>
    public int LimitePorHora { get; set; } = 10;

    /// <summary>Contenido minimo en push y webhook: sin indicativos ni frecuencias.</summary>
    public bool ContenidoMinimo { get; set; }

    /// <summary>Distancia maxima por defecto para filtrar spots (km, 0 = sin limite).</summary>
    public int DistanciaMaximaKm { get; set; }

    /// <summary>Ano natural elegido para premios anuales (0 = el actual).</summary>
    public int AnioPremios { get; set; }

    /// <summary>Topes diarios por defecto de cada fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>Peticiones por dia.</returns>
    public static int TopePorDefecto(FuenteServicioLinea fuente) => fuente switch
    {
        FuenteServicioLinea.Qrz => 500,
        FuenteServicioLinea.HamQth => 500,
        FuenteServicioLinea.Calendario => 6,
        FuenteServicioLinea.Pota => 5000,
        FuenteServicioLinea.Sota => 5000,
        FuenteServicioLinea.Push => 500,
        FuenteServicioLinea.Webhook => 500,
        _ => 100
    };

    /// <summary>Indica si una fuente esta activada.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>true si el usuario la activo.</returns>
    public bool EstaActiva(FuenteServicioLinea fuente) => Fuentes.TryGetValue(fuente.ToString(), out AjustesFuente? a) && a.Activa;

    /// <summary>Tope diario efectivo de una fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>Tope configurado o el por defecto.</returns>
    public int TopeDe(FuenteServicioLinea fuente) => Fuentes.TryGetValue(fuente.ToString(), out AjustesFuente? a) && a.TopeDiario > 0 ? a.TopeDiario : TopePorDefecto(fuente);

    /// <summary>Activa o desactiva una fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="activa">Nuevo estado.</param>
    public void Activar(FuenteServicioLinea fuente, bool activa)
    {
        if (!Fuentes.TryGetValue(fuente.ToString(), out AjustesFuente? a))
        {
            a = new AjustesFuente();
            Fuentes[fuente.ToString()] = a;
        }

        a.Activa = activa;
    }

    /// <summary>Corrige los valores fuera de rango y devuelve la lista de correcciones.</summary>
    /// <returns>Claves estables de las correcciones aplicadas.</returns>
    public IReadOnlyList<string> Normalizar()
    {
        List<string> avisos = [];
        if (IntervaloSpotsSegundos < MinimoIntervaloSpotsSegundos)
        {
            IntervaloSpotsSegundos = MinimoIntervaloSpotsSegundos;
            avisos.Add("intervalo_spots");
        }

        if (IntervaloCalendarioHoras < MinimoIntervaloCalendarioHoras)
        {
            IntervaloCalendarioHoras = MinimoIntervaloCalendarioHoras;
            avisos.Add("intervalo_calendario");
        }

        if (CaducidadDatosDias < 1)
        {
            CaducidadDatosDias = 7;
            avisos.Add("caducidad_datos");
        }

        if (CaducidadNegativoDias < 1)
        {
            CaducidadNegativoDias = 1;
            avisos.Add("caducidad_negativo");
        }

        if (LimitePorHora < 1)
        {
            LimitePorHora = 10;
            avisos.Add("limite_hora");
        }

        CadenaIndicativos = CadenaIndicativos.Where(f => f is FuenteServicioLinea.Qrz or FuenteServicioLinea.HamQth).Distinct().ToList();
        if (RecordatoriosHoras.Count == 0 || RecordatoriosHoras.Any(h => h < 1 || h > 168))
        {
            RecordatoriosHoras = [24, 1];
            avisos.Add("recordatorios");
        }

        if (!TimeSpan.TryParse(SilencioInicio, out _))
        {
            SilencioInicio = "23:00";
            avisos.Add("silencio_inicio");
        }

        if (!TimeSpan.TryParse(SilencioFin, out _))
        {
            SilencioFin = "07:00";
            avisos.Add("silencio_fin");
        }

        return avisos;
    }

    /// <summary>Intervalo efectivo de spots teniendo en cuenta la conexion medida.</summary>
    /// <returns>Segundos entre consultas.</returns>
    public int IntervaloSpotsEfectivo() => ConexionMedida ? IntervaloSpotsSegundos * 2 : IntervaloSpotsSegundos;

    /// <summary>Copia profunda (para devolver sin exponer el estado vivo).</summary>
    /// <returns>Copia.</returns>
    public AjustesServiciosLinea Clonar()
    {
        string json = JsonSerializer.Serialize(this);
        return JsonSerializer.Deserialize<AjustesServiciosLinea>(json) ?? new AjustesServiciosLinea();
    }
}

/// <summary>Proveedor de la configuracion vigente.</summary>
public interface IConfiguracionServiciosLinea
{
    /// <summary>Configuracion actual (no modificar: usar <see cref="GuardarAsync"/>).</summary>
    AjustesServiciosLinea Actual { get; }

    /// <summary>Normaliza y guarda la configuracion.</summary>
    /// <param name="nueva">Nueva configuracion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Correcciones aplicadas.</returns>
    Task<IReadOnlyList<string>> GuardarAsync(AjustesServiciosLinea nueva, CancellationToken ct = default);
}
