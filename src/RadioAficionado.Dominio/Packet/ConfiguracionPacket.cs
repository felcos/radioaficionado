namespace RadioAficionado.Dominio.Packet;

/// <summary>Ajustes de la transmision por radio. Todo desactivado por defecto: la app solo escucha.</summary>
public sealed class ConfiguracionTransmision
{
    /// <summary>True si el usuario activo expresamente la transmision (desactivada por defecto).</summary>
    public bool Activada { get; set; }

    /// <summary>True si el usuario confirmo el aviso legal de su region.</summary>
    public bool AvisoLegalAceptado { get; set; }

    /// <summary>Region del aviso aceptado (<c>Region1</c>, <c>Region2</c> o <c>Region3</c>).</summary>
    public string AvisoLegalRegion { get; set; } = string.Empty;

    /// <summary>Fecha (UTC, ISO) en que se acepto el aviso.</summary>
    public string AvisoLegalFecha { get; set; } = string.Empty;

    /// <summary>
    /// True (por defecto) si la app pide el PTT al coordinador unico antes de cada trama y lo suelta al terminar. False si el TNC lleva su propio
    /// PTT: entonces la app solo comprueba que otro cliente no este transmitiendo y no toca el PTT.
    /// </summary>
    public bool PttPorCoordinador { get; set; } = true;

    /// <summary>True si el usuario acepta transmitir con el radio fuera del plan de bandas de packet de su region (pide confirmacion expresa).</summary>
    public bool ConfirmarFueraDeBanda { get; set; }

    /// <summary>Limite global de tramas transmitidas por minuto entre baliza, digipeater, iGate y mensajes (proteccion de la frecuencia).</summary>
    public int MaximoTramasPorMinuto { get; set; } = 20;

    /// <summary>Tiempo de retencion del PTT por trama (milisegundos de retardo previo mas duracion estimada en el aire: se calcula a 1200 baudios).</summary>
    public int RetardoPreviPttMs { get; set; } = 300;

    /// <summary>Tiempo maximo de una reserva de transmision en segundos (se libera sola al agotarse).</summary>
    public int ReservaMaximaSegundos { get; set; } = 300;
}

/// <summary>Ajustes de la baliza propia.</summary>
public sealed class ConfiguracionBaliza
{
    /// <summary>Intervalo minimo absoluto de baliza en minutos (suelo del programa).</summary>
    public const int SueloIntervaloMinimoMinutos = 1;

    /// <summary>True si la baliza esta activa (desactivada por defecto; ademas exige la transmision activada).</summary>
    public bool Activa { get; set; }

    /// <summary>Intervalo deseado en minutos.</summary>
    public int IntervaloMinutos { get; set; } = 30;

    /// <summary>Intervalo minimo configurado en minutos (10 por defecto): si el intervalo es menor se aplica este y se avisa.</summary>
    public int IntervaloMinimoMinutos { get; set; } = 10;

    /// <summary>Comentario de la baliza.</summary>
    public string Comentario { get; set; } = "RadioAficionado";

    /// <summary>Simbolo APRS.</summary>
    public char Simbolo { get; set; } = '>';

    /// <summary>Tabla de simbolos (<c>/</c> primaria, <c>\</c> secundaria).</summary>
    public char Tabla { get; set; } = '/';

    /// <summary>Ruta de repetidores separada por comas (por ejemplo <c>WIDE1-1,WIDE2-1</c>).</summary>
    public string Ruta { get; set; } = "WIDE1-1,WIDE2-1";

    /// <summary>Destino (tocall). <c>APZRAF</c> es de experimentos: no se ha registrado un tocall propio.</summary>
    public string Destino { get; set; } = "APZRAF";

    /// <summary>Variante (SSID) propia en la baliza, 0 a 15.</summary>
    public int Ssid { get; set; }

    /// <summary>Ambiguedad de posicion, 0 (exacta) a 4 (oculta hasta el grado): privacidad.</summary>
    public int Ambiguedad { get; set; }

    /// <summary>True para emitir la posicion comprimida (base 91) en vez de la normal.</summary>
    public bool Comprimida { get; set; }

    /// <summary>Latitud fija de la baliza; si es null se usa la ubicacion de la estacion.</summary>
    public double? Latitud { get; set; }

    /// <summary>Longitud fija de la baliza; si es null se usa la ubicacion de la estacion.</summary>
    public double? Longitud { get; set; }
}

/// <summary>Ajustes del digipeater. Desactivado por defecto.</summary>
public sealed class ConfiguracionDigipeater
{
    /// <summary>True si el digipeater esta activo (desactivado por defecto; exige ademas la transmision activada).</summary>
    public bool Activo { get; set; }

    /// <summary>Alias que se retransmiten (estilo WIDEn-N): <c>WIDE1</c> para relleno, <c>WIDE2</c> para la red. Sin la variante.</summary>
    public List<string> Alias { get; set; } = new() { "WIDE1" };

    /// <summary>Ventana de deduplicacion en segundos: una trama retransmitida no se repite dentro de ella.</summary>
    public int VentanaDeduplicacionSegundos { get; set; } = 30;

    /// <summary>Limite de tramas retransmitidas por minuto.</summary>
    public int MaximoPorMinuto { get; set; } = 30;

    /// <summary>Valor maximo de N aceptado en WIDEn-N (por encima se ignora la trama: evita rutas abusivas).</summary>
    public int MaximoSaltosAceptados { get; set; } = 2;
}

/// <summary>Ajustes del iGate. Desactivado por defecto. El codigo de acceso vive en el almacen cifrado, nunca aqui.</summary>
public sealed class ConfiguracionIgate
{
    /// <summary>True si el iGate esta activo (desactivado por defecto; exige credenciales y Internet).</summary>
    public bool Activo { get; set; }

    /// <summary>Servidor APRS-IS.</summary>
    public string Servidor { get; set; } = "rotate.aprs2.net";

    /// <summary>Puerto del servidor APRS-IS.</summary>
    public int Puerto { get; set; } = 14580;

    /// <summary>Variante (SSID) del iGate (10 es la habitual).</summary>
    public int Ssid { get; set; } = 10;

    /// <summary>Filtro del servidor para el sentido Internet hacia radio (por ejemplo <c>m/50</c>).</summary>
    public string Filtro { get; set; } = "m/50";

    /// <summary>True para pasar a radio los mensajes de Internet dirigidos a estaciones oidas localmente.</summary>
    public bool InternetARadio { get; set; } = true;

    /// <summary>Minutos durante los que una estacion oida por radio cuenta como local.</summary>
    public int VentanaEstacionLocalMinutos { get; set; } = 30;

    /// <summary>Limite de tramas pasadas por minuto en cada sentido.</summary>
    public int MaximoPorMinuto { get; set; } = 60;
}

/// <summary>Ajustes del registro rotativo de tramas.</summary>
public sealed class ConfiguracionRegistroTramas
{
    /// <summary>True para guardar las tramas en un registro rotativo.</summary>
    public bool Habilitado { get; set; } = true;

    /// <summary>Tamano maximo de cada fichero en megabytes.</summary>
    public int TamanoMaximoMb { get; set; } = 5;

    /// <summary>Numero de ficheros que se conservan.</summary>
    public int Ficheros { get; set; } = 5;
}

/// <summary>Ajustes de los mensajes APRS (reintentos).</summary>
public sealed class ConfiguracionMensajesAprs
{
    /// <summary>Intentos totales por mensaje (el primero mas los reintentos).</summary>
    public int MaximoIntentos { get; set; } = 5;

    /// <summary>Espera antes del primer reintento en segundos (se duplica en cada intento).</summary>
    public int EsperaInicialSegundos { get; set; } = 30;

    /// <summary>Tope de la espera entre reintentos en segundos.</summary>
    public int EsperaMaximaSegundos { get; set; } = 300;

    /// <summary>Mensajes que se conservan en la bandeja.</summary>
    public int MaximoMensajesGuardados { get; set; } = 500;
}

/// <summary>Ajustes opcionales de Direwolf como proceso externo.</summary>
public sealed class ConfiguracionDirewolf
{
    /// <summary>Ruta del ejecutable de Direwolf elegido por el usuario (vacia: no se gestiona).</summary>
    public string Ruta { get; set; } = string.Empty;

    /// <summary>Dispositivo de audio de entrada (texto tal como lo entiende Direwolf).</summary>
    public string DispositivoEntrada { get; set; } = string.Empty;

    /// <summary>Dispositivo de audio de salida.</summary>
    public string DispositivoSalida { get; set; } = string.Empty;

    /// <summary>Puerto KISS TCP que abre Direwolf.</summary>
    public int PuertoKiss { get; set; } = 8001;

    /// <summary>Puerto AGW que abre Direwolf.</summary>
    public int PuertoAgw { get; set; } = 8000;

    /// <summary>
    /// True para abrir el puerto AGW de Direwolf. Por defecto false: se genera <c>AGWPORT 0</c> (cerrado) para reducir la superficie de
    /// ataque, porque Direwolf transmite lo que reciba por AGW/KISS sin pasar por el controlador de transmision (auditoria 2026-11-26, H5).
    /// </summary>
    public bool UsarAgw { get; set; }

    /// <summary>
    /// True para detener Direwolf si sus puertos KISS/AGW escuchan fuera de loopback; false (por defecto) solo avisa.
    /// </summary>
    public bool AbortarSiPuertosExpuestos { get; set; }

    /// <summary>Metodo de PTT para la configuracion generada: <c>Ninguno</c>, <c>Serie</c> o <c>Rigctld</c>.</summary>
    public string MetodoPtt { get; set; } = "Ninguno";

    /// <summary>Puerto serie del PTT (solo con <c>Serie</c>).</summary>
    public string PuertoPtt { get; set; } = string.Empty;

    /// <summary>Linea de PTT por rigctld (<c>host:puerto</c>, solo con <c>Rigctld</c>).</summary>
    public string DireccionRigctld { get; set; } = "127.0.0.1:4532";

    /// <summary>Reinicios seguidos tras los cuales se corta el bucle (disyuntor).</summary>
    public int MaximoReinicios { get; set; } = 3;
}

/// <summary>
/// Configuracion completa de Packet y APRS por radio (<c>packet.json</c>, local, sin secretos).
/// </summary>
public sealed class ConfiguracionPacket
{
    /// <summary>Enlace con el TNC.</summary>
    public ConfiguracionTnc Tnc { get; set; } = new();

    /// <summary>True para conectar con el TNC al arrancar el Servicio (desactivado por defecto).</summary>
    public bool ConectarAlArrancar { get; set; }

    /// <summary>Region de las frecuencias de APRS (<c>Region1</c>, <c>Region2</c> o <c>Region3</c>); vacia: la de la estacion.</summary>
    public string Region { get; set; } = string.Empty;

    /// <summary>Transmision.</summary>
    public ConfiguracionTransmision Transmision { get; set; } = new();

    /// <summary>Baliza.</summary>
    public ConfiguracionBaliza Baliza { get; set; } = new();

    /// <summary>Digipeater.</summary>
    public ConfiguracionDigipeater Digipeater { get; set; } = new();

    /// <summary>iGate.</summary>
    public ConfiguracionIgate Igate { get; set; } = new();

    /// <summary>Registro de tramas.</summary>
    public ConfiguracionRegistroTramas Registro { get; set; } = new();

    /// <summary>Mensajes.</summary>
    public ConfiguracionMensajesAprs Mensajes { get; set; } = new();

    /// <summary>Direwolf.</summary>
    public ConfiguracionDirewolf Direwolf { get; set; } = new();

    /// <summary>Minutos tras los que una estacion oida caduca de la lista.</summary>
    public int CaducidadEstacionMinutos { get; set; } = 120;

    /// <summary>Maximo de estaciones en memoria.</summary>
    public int MaximoEstaciones { get; set; } = 2000;
}
