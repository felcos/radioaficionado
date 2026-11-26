namespace RadioAficionado.Dominio.Configuracion;

/// <summary>
/// Ajustes de interoperabilidad del log (PRP interoperabilidad-log): UDP de WSJT-X, roster, mapa en vivo,
/// Wavelog, N1MM+ y ADIF. Se guardan en el JSON local; las claves y la direccion de Wavelog NO van aqui (almacen cifrado).
/// Todos los destinos externos estan desactivados por defecto salvo el aviso a 127.0.0.1 (solo el propio equipo).
/// </summary>
public sealed class ConfiguracionInteroperabilidad
{
    /// <summary>UDP de WSJT-X (emisor y receptor).</summary>
    public ConfiguracionUdpWsjtx Udp { get; set; } = new();

    /// <summary>Lista de llamadas.</summary>
    public ConfiguracionRoster Roster { get; set; } = new();

    /// <summary>Mapa en vivo.</summary>
    public ConfiguracionMapaVivo Mapa { get; set; } = new();

    /// <summary>Subida a Wavelog o Cloudlog (sin credenciales).</summary>
    public ConfiguracionWavelog Wavelog { get; set; } = new();

    /// <summary>Mensajes UDP de N1MM Logger+.</summary>
    public ConfiguracionN1mm N1mm { get; set; } = new();

    /// <summary>ADIF, perfiles por programa y carpeta vigilada.</summary>
    public ConfiguracionAdifInterop Adif { get; set; } = new();

    /// <summary>Tabla de prefijos cargada por el usuario (ruta del fichero de prefijos estandar).</summary>
    public string RutaFicheroPrefijos { get; set; } = string.Empty;
}

/// <summary>Ajustes del UDP compatible con el protocolo de WSJT-X.</summary>
public sealed class ConfiguracionUdpWsjtx
{
    /// <summary>Limite inferior de puerto valido.</summary>
    public const int PuertoMinimo = 1024;

    /// <summary>Limite superior de puerto valido.</summary>
    public const int PuertoMaximo = 65535;

    /// <summary>El emisor (la app como "WSJT-X") esta activo.</summary>
    public bool EmisorActivo { get; set; } = true;

    /// <summary>Destinos del emisor como "direccion:puerto". Por defecto solo el propio equipo.</summary>
    public List<string> Destinos { get; set; } = new() { "127.0.0.1:2237" };

    /// <summary>Emitir tambien por multicast (opcional, desactivado).</summary>
    public bool MulticastActivo { get; set; }

    /// <summary>Grupo multicast si esta activo.</summary>
    public string GrupoMulticast { get; set; } = "224.0.0.1";

    /// <summary>Identificador de la aplicacion en los mensajes.</summary>
    public string IdAplicacion { get; set; } = "RadioAficionado";

    /// <summary>Version maxima del esquema que se ofrece (2 o 3).</summary>
    public int EsquemaMaximo { get; set; } = 3;

    /// <summary>Atender ordenes que transmiten (Reply, FreeText con envio) cuando vienen del propio equipo.</summary>
    public bool PermitirOrdenesTransmisionLocales { get; set; } = true;

    /// <summary>Atender ordenes que transmiten desde otros equipos de la red (permiso expreso).</summary>
    public bool PermitirOrdenesTransmisionDesdeRed { get; set; }

    /// <summary>El receptor (la app escucha a WSJT-X, JTDX o MSHV) esta activo. Desactivado por defecto.</summary>
    public bool ReceptorActivo { get; set; }

    /// <summary>Puerto de escucha del receptor.</summary>
    public int PuertoReceptor { get; set; } = 2237;

    /// <summary>Escuchar en toda la red local en vez de solo en el propio equipo (con aviso).</summary>
    public bool EscucharEnRed { get; set; }

    /// <summary>Unirse a un grupo multicast en el receptor (opcional).</summary>
    public bool ReceptorMulticast { get; set; }

    /// <summary>Limite de datagramas por segundo en la entrada.</summary>
    public int MaxDatagramasPorSegundo { get; set; } = 100;

    /// <summary>Tamano maximo de un datagrama de entrada en bytes.</summary>
    public int MaxBytesDatagrama { get; set; } = 2048;

    /// <summary>Tolerancia de hora para considerar duplicado un contacto, en minutos.</summary>
    public int ToleranciaDuplicadoMin { get; set; } = 5;

    /// <summary>Guardar en el logbook los contactos registrados que llegan por UDP.</summary>
    public bool GuardarContactosRecibidos { get; set; } = true;

    /// <summary>Permite al emisor enviar contactos y decodificaciones simulados del modo demo hacia otras aplicaciones.</summary>
    public bool PermitirEmisionDeDemo { get; set; }
}

/// <summary>Un filtro del roster guardado con nombre.</summary>
public sealed class PresetRoster
{
    /// <summary>Nombre del preset.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Solo llamadas CQ.</summary>
    public bool SoloCq { get; set; }

    /// <summary>Solo estaciones con alguna necesidad.</summary>
    public bool SoloNecesarias { get; set; }

    /// <summary>Solo DX (otra entidad distinta de la propia).</summary>
    public bool SoloDx { get; set; }

    /// <summary>Banda ("20m") o vacio para todas.</summary>
    public string Banda { get; set; } = string.Empty;

    /// <summary>Modificador de CQ (Ninguno, Dx, Pota, Sota, Test, Region) o vacio para todos.</summary>
    public string Modificador { get; set; } = string.Empty;
}

/// <summary>Alertas por necesidad del roster.</summary>
public sealed class ConfiguracionAlertasRoster
{
    /// <summary>Alertas activadas.</summary>
    public bool Activas { get; set; } = true;

    /// <summary>Con sonido.</summary>
    public bool Sonido { get; set; } = true;

    /// <summary>Categorias que avisan (nombres de CategoriaNecesidad).</summary>
    public List<string> Categorias { get; set; } = new() { "EntidadNueva", "EntidadNuevaEnBanda" };

    /// <summary>Maximo de avisos por minuto.</summary>
    public int MaximoPorMinuto { get; set; } = 6;

    /// <summary>No repetir el aviso del mismo indicativo y banda durante estos minutos.</summary>
    public int RepeticionMin { get; set; } = 10;
}

/// <summary>Ajustes de la lista de llamadas.</summary>
public sealed class ConfiguracionRoster
{
    /// <summary>Caducidad de una estacion sin nuevas decodificaciones, en minutos (1 a 120).</summary>
    public int CaducidadMin { get; set; } = 15;

    /// <summary>Filtros guardados.</summary>
    public List<PresetRoster> Presets { get; set; } = new();

    /// <summary>Alertas.</summary>
    public ConfiguracionAlertasRoster Alertas { get; set; } = new();
}

/// <summary>Ajustes del mapa en vivo.</summary>
public sealed class ConfiguracionMapaVivo
{
    /// <summary>Edad maxima de una estacion en minutos (1 a 240); se atenua a partir de la mitad.</summary>
    public int EdadMaxMin { get; set; } = 30;

    /// <summary>Color por "necesidad" o por "banda".</summary>
    public string ColorPor { get; set; } = "necesidad";

    /// <summary>Dibujar trayectos desde la estacion propia.</summary>
    public bool MostrarTrayectos { get; set; } = true;

    /// <summary>Dibujar la linea gris de dia y noche.</summary>
    public bool MostrarLineaGris { get; set; } = true;

    /// <summary>Permitir teselas de mapa en linea (excepcion explicita del usuario al Art. 4; desactivado).</summary>
    public bool TeselasEnLinea { get; set; }
}

/// <summary>Ajustes de Wavelog o Cloudlog. La direccion y la clave estan en el almacen cifrado.</summary>
public sealed class ConfiguracionWavelog
{
    /// <summary>Subida habilitada.</summary>
    public bool Activo { get; set; }

    /// <summary>Subir automaticamente cada contacto guardado (en menos de 60 s).</summary>
    public bool ModoAutomatico { get; set; }

    /// <summary>Identificador del perfil de estacion en Wavelog.</summary>
    public string PerfilEstacion { get; set; } = string.Empty;

    /// <summary>Contactos por peticion.</summary>
    public int TamanoLote { get; set; } = 100;

    /// <summary>Espera inicial entre reintentos, en segundos.</summary>
    public int EsperaInicialSeg { get; set; } = 30;

    /// <summary>Tope de la espera entre reintentos, en segundos.</summary>
    public int EsperaMaximaSeg { get; set; } = 900;

    /// <summary>Maximo de intentos por tanda.</summary>
    public int MaximoIntentos { get; set; } = 8;
}

/// <summary>Ajustes de N1MM Logger+.</summary>
public sealed class ConfiguracionN1mm
{
    /// <summary>Emitir el mensaje de contacto al guardar un contacto.</summary>
    public bool EmisionActiva { get; set; }

    /// <summary>Destino de la emision "direccion:puerto".</summary>
    public string DestinoEmision { get; set; } = "127.0.0.1:12060";

    /// <summary>Aceptar los mensajes de contacto, reemplazo, borrado y radio de N1MM+.</summary>
    public bool RecepcionActiva { get; set; }

    /// <summary>Puerto de escucha.</summary>
    public int PuertoRecepcion { get; set; } = 12060;

    /// <summary>Escuchar en toda la red local (con aviso) en vez de solo en el propio equipo.</summary>
    public bool EscucharEnRed { get; set; }

    /// <summary>Limite de datagramas por segundo.</summary>
    public int MaxDatagramasPorSegundo { get; set; } = 100;

    /// <summary>Tamano maximo del XML en bytes.</summary>
    public int MaxBytes { get; set; } = 16384;
}

/// <summary>Ajustes de ADIF y de carpeta vigilada.</summary>
public sealed class ConfiguracionAdifInterop
{
    /// <summary>Perfil por programa: generico, log4om, wsjtx o n1mm.</summary>
    public string Perfil { get; set; } = "generico";

    /// <summary>Carpeta vigilada.</summary>
    public string CarpetaVigilada { get; set; } = string.Empty;

    /// <summary>La vigilancia esta activa.</summary>
    public bool VigilanciaActiva { get; set; }

    /// <summary>Tolerancia de hora para duplicados en la importacion, en minutos.</summary>
    public int ToleranciaDuplicadoMin { get; set; } = 5;
}
