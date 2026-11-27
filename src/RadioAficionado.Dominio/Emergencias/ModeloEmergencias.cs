namespace RadioAficionado.Dominio.Emergencias;

/// <summary>Tipo de un campo de formulario (lista cerrada: una definicion nunca puede introducir un tipo nuevo ni ejecutar nada).</summary>
public enum TipoCampoFormulario
{
    /// <summary>Texto de una linea.</summary>
    Texto,

    /// <summary>Texto de varias lineas.</summary>
    TextoLargo,

    /// <summary>Numero (entero o decimal con punto).</summary>
    Numero,

    /// <summary>Fecha <c>AAAA-MM-DD</c>.</summary>
    Fecha,

    /// <summary>Hora <c>HH:MM</c>.</summary>
    Hora,

    /// <summary>Fecha y hora <c>AAAA-MM-DDTHH:MM</c>.</summary>
    FechaHora,

    /// <summary>Una opcion de una lista cerrada.</summary>
    Seleccion,

    /// <summary>Si o no (<c>true</c> o <c>false</c>).</summary>
    Casilla,

    /// <summary>Indicativo de radioaficionado.</summary>
    Indicativo,

    /// <summary>Numero de telefono (digitos, espacios, mas, guiones y parentesis).</summary>
    Telefono
}

/// <summary>Estado de un mensaje de emergencia.</summary>
public enum EstadoMensajeEmergencia
{
    /// <summary>Se esta escribiendo o falta algun campo obligatorio.</summary>
    Borrador,

    /// <summary>Listo para enviar, en la cola.</summary>
    Pendiente,

    /// <summary>Un canal lo esta entregando (a la espera de confirmacion del canal).</summary>
    Enviando,

    /// <summary>Entregado y confirmado por el canal o por el operador.</summary>
    Entregado,

    /// <summary>Agoto los reintentos.</summary>
    Fallido,

    /// <summary>Cancelado por el usuario.</summary>
    Cancelado,

    /// <summary>Recibido (mensaje entrante).</summary>
    Recibido
}

/// <summary>Sentido de un mensaje.</summary>
public enum DireccionMensaje
{
    /// <summary>Lo envia esta estacion.</summary>
    Saliente,

    /// <summary>Lo recibe esta estacion.</summary>
    Entrante
}

/// <summary>Como se usa un canal de envio.</summary>
public enum TipoCanalEnvio
{
    /// <summary>La cola lo usa sola cuando esta disponible (Winlink, APRS).</summary>
    Automatico,

    /// <summary>Solo se ofrece: el mensaje pasa a entregado cuando el operador lo confirma (fichero, impresion, voz).</summary>
    Manual
}

/// <summary>Estado de una estacion en la red.</summary>
public enum EstadoCheckInRed
{
    /// <summary>Todo en orden.</summary>
    Ok,

    /// <summary>En espera.</summary>
    EnEspera,

    /// <summary>Prioridad.</summary>
    Prioridad,

    /// <summary>Otro (ver notas).</summary>
    Otro
}

/// <summary>Opcion de un campo de seleccion.</summary>
public sealed class OpcionCampo
{
    /// <summary>Valor que se guarda.</summary>
    public string Valor { get; set; } = string.Empty;

    /// <summary>Texto por idioma (clave: codigo de idioma, por ejemplo <c>es</c> o <c>en</c>).</summary>
    public Dictionary<string, string> Etiqueta { get; set; } = new();
}

/// <summary>Campo de una definicion de formulario.</summary>
public sealed class CampoFormulario
{
    /// <summary>Identificador estable (letras, digitos y guion bajo; empieza por letra minuscula).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Tipo de campo.</summary>
    public TipoCampoFormulario Tipo { get; set; } = TipoCampoFormulario.Texto;

    /// <summary>Etiqueta por idioma.</summary>
    public Dictionary<string, string> Etiqueta { get; set; } = new();

    /// <summary>Ayuda corta por idioma (opcional).</summary>
    public Dictionary<string, string> Ayuda { get; set; } = new();

    /// <summary>Si el campo es obligatorio para dejar el mensaje listo para enviar.</summary>
    public bool Obligatorio { get; set; }

    /// <summary>Opciones (solo campos de seleccion).</summary>
    public List<OpcionCampo> Opciones { get; set; } = new();

    /// <summary>Longitud maxima del texto (opcional).</summary>
    public int? LongitudMaxima { get; set; }

    /// <summary>Valor minimo (solo numeros).</summary>
    public double? Minimo { get; set; }

    /// <summary>Valor maximo (solo numeros).</summary>
    public double? Maximo { get; set; }

    /// <summary>Valor por defecto (opcional).</summary>
    public string? Predeterminado { get; set; }

    /// <summary>Grupo visual (opcional): los campos con el mismo grupo se muestran juntos.</summary>
    public string? Grupo { get; set; }
}

/// <summary>Definicion de un formulario: es solo datos (sin codigo ni scripts).</summary>
public sealed class DefinicionFormulario
{
    /// <summary>Codigo unico (por ejemplo <c>ICS-213</c>).</summary>
    public string Codigo { get; set; } = string.Empty;

    /// <summary>Version de la definicion.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Titulo por idioma.</summary>
    public Dictionary<string, string> Titulo { get; set; } = new();

    /// <summary>Descripcion por idioma.</summary>
    public Dictionary<string, string> Descripcion { get; set; } = new();

    /// <summary>Origen y licencia de la estructura de campos.</summary>
    public string Fuente { get; set; } = string.Empty;

    /// <summary>Campos en orden de presentacion.</summary>
    public List<CampoFormulario> Campos { get; set; } = new();
}

/// <summary>Formulario guardado (de fabrica o propio) con su definicion ya validada.</summary>
public sealed class FormularioGuardado
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Codigo del formulario.</summary>
    public string Codigo { get; set; } = string.Empty;

    /// <summary>Si viene de fabrica (no se puede modificar ni borrar).</summary>
    public bool DeFabrica { get; set; }

    /// <summary>Origen y licencia.</summary>
    public string Fuente { get; set; } = string.Empty;

    /// <summary>Definicion.</summary>
    public DefinicionFormulario Definicion { get; set; } = new();
}

/// <summary>Mensaje de emergencia (saliente o entrante) con sus campos rellenados.</summary>
public sealed class MensajeEmergencia
{
    /// <summary>Identificador unico (clave de deduplicacion entre canales y paquetes).</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Incidente al que pertenece la numeracion.</summary>
    public string Incidente { get; set; } = "General";

    /// <summary>Numero legible dentro del incidente y sentido (vacio hasta que se guarda).</summary>
    public string Numero { get; set; } = string.Empty;

    /// <summary>Sesion de red (opcional).</summary>
    public Guid? SesionId { get; set; }

    /// <summary>Codigo del formulario usado.</summary>
    public string FormularioCodigo { get; set; } = string.Empty;

    /// <summary>Valores por identificador de campo.</summary>
    public Dictionary<string, string> Campos { get; set; } = new();

    /// <summary>Estado.</summary>
    public EstadoMensajeEmergencia Estado { get; set; } = EstadoMensajeEmergencia.Borrador;

    /// <summary>Sentido.</summary>
    public DireccionMensaje Direccion { get; set; } = DireccionMensaje.Saliente;

    /// <summary>Marca de ejercicio.</summary>
    public bool Ejercicio { get; set; }

    /// <summary>Si el contenido esta cifrado en reposo.</summary>
    public bool Cifrado { get; set; }

    /// <summary>True si el contenido no se pudo descifrar (clave ausente o alterado).</summary>
    public bool ContenidoIlegible { get; set; }

    /// <summary>True si la entrega la confirmo el operador (canal manual) y no el canal.</summary>
    public bool ConfirmadoPorOperador { get; set; }

    /// <summary>Canal por el que llego o salio (identificador), si se conoce.</summary>
    public string? Canal { get; set; }

    /// <summary>Leido (solo entrantes).</summary>
    public bool Leido { get; set; }

    /// <summary>Alta (UTC).</summary>
    public DateTimeOffset Creado { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Ultima modificacion (UTC).</summary>
    public DateTimeOffset Actualizado { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Resumen de un mensaje para las listas (solo metadatos en claro).</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Incidente">Incidente.</param>
/// <param name="Numero">Numero legible.</param>
/// <param name="FormularioCodigo">Formulario.</param>
/// <param name="Estado">Estado.</param>
/// <param name="Direccion">Sentido.</param>
/// <param name="Ejercicio">Marca de ejercicio.</param>
/// <param name="Leido">Leido.</param>
/// <param name="ConfirmadoPorOperador">Confirmado por el operador.</param>
/// <param name="Actualizado">Ultima modificacion.</param>
public sealed record ResumenMensajeEmergencia(
    Guid Id,
    string Incidente,
    string Numero,
    string FormularioCodigo,
    EstadoMensajeEmergencia Estado,
    DireccionMensaje Direccion,
    bool Ejercicio,
    bool Leido,
    bool ConfirmadoPorOperador,
    DateTimeOffset Actualizado);

/// <summary>Filtro para listar mensajes.</summary>
public sealed class FiltroMensajesEmergencia
{
    /// <summary>Estado, o nulo para todos.</summary>
    public EstadoMensajeEmergencia? Estado { get; set; }

    /// <summary>Sentido, o nulo para ambos.</summary>
    public DireccionMensaje? Direccion { get; set; }

    /// <summary>Incidente, o nulo para todos.</summary>
    public string? Incidente { get; set; }

    /// <summary>Sesion, o nula para todas.</summary>
    public Guid? SesionId { get; set; }

    /// <summary>Formulario, o nulo para todos.</summary>
    public string? FormularioCodigo { get; set; }

    /// <summary>Solo ejercicio (true), solo reales (false) o todos (nulo).</summary>
    public bool? Ejercicio { get; set; }

    /// <summary>Desde esta fecha (UTC), o nulo.</summary>
    public DateTimeOffset? Desde { get; set; }

    /// <summary>Hasta esta fecha (UTC), o nulo.</summary>
    public DateTimeOffset? Hasta { get; set; }

    /// <summary>Filas a saltar.</summary>
    public int Saltar { get; set; }

    /// <summary>Filas a devolver (maximo 500).</summary>
    public int Tomar { get; set; } = 100;
}

/// <summary>Registro de un intento o evento de entrega de un mensaje por un canal.</summary>
public sealed class EntregaMensaje
{
    /// <summary>Estado: el intento se acepto (a la espera de confirmacion).</summary>
    public const string EstadoAceptada = "Aceptada";

    /// <summary>Estado: el canal confirmo la entrega.</summary>
    public const string EstadoConfirmada = "Confirmada";

    /// <summary>Estado: el intento fallo.</summary>
    public const string EstadoFallo = "Fallo";

    /// <summary>Estado: se preparo la salida manual (fichero, impresion, voz) y espera la confirmacion del operador.</summary>
    public const string EstadoPreparada = "Preparada";

    /// <summary>Estado: el operador confirmo un envio real de un mensaje de ejercicio.</summary>
    public const string EstadoEjercicioConfirmado = "EjercicioConfirmado";

    /// <summary>Estado: el usuario reinicio los reintentos (los fallos anteriores ya no cuentan).</summary>
    public const string EstadoReinicio = "Reinicio";

    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Mensaje.</summary>
    public Guid MensajeId { get; set; }

    /// <summary>Canal.</summary>
    public string Canal { get; set; } = string.Empty;

    /// <summary>Estado (constantes <c>Estado*</c>).</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Numero de intento (fallos acumulados en el canal desde el ultimo reinicio).</summary>
    public int Intentos { get; set; }

    /// <summary>Fecha del evento (UTC).</summary>
    public DateTimeOffset Fecha { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Motivo o detalle (nunca contenido del mensaje).</summary>
    public string? Motivo { get; set; }

    /// <summary>Referencia del canal (por ejemplo el identificador local en la cola de Winlink).</summary>
    public string? Referencia { get; set; }
}

/// <summary>Sesion de red de emergencia.</summary>
public sealed class SesionRed
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre de la red.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Frecuencia o canal.</summary>
    public string Canal { get; set; } = string.Empty;

    /// <summary>Modo.</summary>
    public string Modo { get; set; } = string.Empty;

    /// <summary>Estacion de control.</summary>
    public string EstacionControl { get; set; } = string.Empty;

    /// <summary>Incidente (numeracion compartida entre sesiones del mismo incidente); por defecto, el nombre.</summary>
    public string Incidente { get; set; } = string.Empty;

    /// <summary>Inicio (UTC).</summary>
    public DateTimeOffset Inicio { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Fin (UTC), nulo si sigue abierta.</summary>
    public DateTimeOffset? Fin { get; set; }

    /// <summary>Marca de ejercicio.</summary>
    public bool Ejercicio { get; set; }
}

/// <summary>Registro de una estacion en una sesion.</summary>
public sealed class CheckInRed
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Sesion.</summary>
    public Guid SesionId { get; set; }

    /// <summary>Indicativo.</summary>
    public string Indicativo { get; set; } = string.Empty;

    /// <summary>Nombre (dato personal: va cifrado en reposo).</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Lugar (dato personal: va cifrado en reposo).</summary>
    public string Lugar { get; set; } = string.Empty;

    /// <summary>Notas (dato personal: van cifradas en reposo).</summary>
    public string Notas { get; set; } = string.Empty;

    /// <summary>Estado.</summary>
    public EstadoCheckInRed Estado { get; set; } = EstadoCheckInRed.Ok;

    /// <summary>Si trae trafico.</summary>
    public bool TraeTrafico { get; set; }

    /// <summary>Hora del ultimo registro (UTC).</summary>
    public DateTimeOffset Hora { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Horas de todos los registros de esta estacion en la sesion (el primero es el primero que hizo).</summary>
    public List<DateTimeOffset> HistorialHoras { get; set; } = new();
}

/// <summary>Anotacion de trafico de una sesion.</summary>
public sealed class EntradaTrafico
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Sesion.</summary>
    public Guid SesionId { get; set; }

    /// <summary>Hora (UTC).</summary>
    public DateTimeOffset Hora { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Descripcion (puede contener datos personales: va cifrada en reposo).</summary>
    public string Descripcion { get; set; } = string.Empty;

    /// <summary>Mensaje relacionado, si lo hay.</summary>
    public Guid? MensajeId { get; set; }
}

/// <summary>Dispositivo de la red local autorizado por PIN. Nunca se guarda el PIN, solo su huella con sal.</summary>
public sealed class DispositivoAutorizado
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre que le puso el usuario.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Huella PBKDF2 del PIN.</summary>
    public byte[] HuellaPin { get; set; } = [];

    /// <summary>Sal propia del dispositivo.</summary>
    public byte[] Sal { get; set; } = [];

    /// <summary>Iteraciones de PBKDF2 con las que se calculo la huella.</summary>
    public int Iteraciones { get; set; }

    /// <summary>Caducidad (UTC).</summary>
    public DateTimeOffset Caduca { get; set; }

    /// <summary>Si se revoco.</summary>
    public bool Revocado { get; set; }

    /// <summary>Alta (UTC).</summary>
    public DateTimeOffset Creado { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Cantidades que se borrarian en una purga (se muestran antes de confirmar).</summary>
/// <param name="Mensajes">Mensajes.</param>
/// <param name="Sesiones">Sesiones de red.</param>
/// <param name="CheckIns">Check-ins.</param>
/// <param name="Trafico">Anotaciones de trafico.</param>
public sealed record RecuentoPurga(int Mensajes, int Sesiones, int CheckIns, int Trafico)
{
    /// <summary>Total de elementos.</summary>
    public int Total => Mensajes + Sesiones + CheckIns + Trafico;
}

/// <summary>Criterio de una purga.</summary>
public sealed class CriterioPurga
{
    /// <summary>Solo lo creado antes de esta fecha (UTC), o nulo para todo lo cerrado.</summary>
    public DateTimeOffset? Antes { get; set; }

    /// <summary>Solo ejercicio (true), solo reales (false) o ambos (nulo).</summary>
    public bool? Ejercicio { get; set; }
}

/// <summary>Estadisticas de una sesion de red.</summary>
/// <param name="Estaciones">Estaciones registradas.</param>
/// <param name="ConTrafico">Estaciones con trafico.</param>
/// <param name="MensajesSalientes">Mensajes salientes.</param>
/// <param name="MensajesEntrantes">Mensajes entrantes.</param>
/// <param name="Entregados">Mensajes salientes entregados.</param>
/// <param name="Anotaciones">Anotaciones de trafico.</param>
/// <param name="Duracion">Duracion (hasta el fin o hasta ahora).</param>
public sealed record EstadisticasSesionRed(int Estaciones, int ConTrafico, int MensajesSalientes, int MensajesEntrantes, int Entregados, int Anotaciones, TimeSpan Duracion);

/// <summary>Linea del registro de comunicaciones (ICS-309) derivado de una sesion.</summary>
/// <param name="Hora">Hora (UTC).</param>
/// <param name="Tipo">Tipo: <c>mensaje</c>, <c>checkin</c> o <c>trafico</c>.</param>
/// <param name="Descripcion">Descripcion legible.</param>
/// <param name="Referencia">Numero de mensaje o indicativo.</param>
public sealed record LineaRegistroComunicaciones(DateTimeOffset Hora, string Tipo, string Descripcion, string Referencia);

/// <summary>Configuracion del modulo de emergencias (se guarda en <c>emergencias.json</c>; nunca contiene PIN ni claves).</summary>
public sealed class ConfiguracionEmergencias
{
    /// <summary>Cifrar en reposo el contenido (por defecto si).</summary>
    public bool CifrarContenido { get; set; } = true;

    /// <summary>Dias tras el cierre del incidente en que se avisa para exportar y purgar (solo aviso: nunca se borra solo).</summary>
    public int RetencionDias { get; set; } = 90;

    /// <summary>Si el usuario acepto el aviso de uso y legal.</summary>
    public bool AvisoAceptado { get; set; }

    /// <summary>Modo emergencia activo.</summary>
    public bool ModoEmergenciaActivo { get; set; }

    /// <summary>Modo ejercicio activo.</summary>
    public bool ModoEjercicioActivo { get; set; }

    /// <summary>Incidente por defecto cuando no hay sesion abierta.</summary>
    public string IncidentePredeterminado { get; set; } = "General";

    /// <summary>Canales de salida activos (identificador a activo). Fichero, impresion y voz estan activos; Winlink y APRS, no.</summary>
    public Dictionary<string, bool> CanalesActivos { get; set; } = new()
    {
        ["fichero"] = true,
        ["impresion"] = true,
        ["voz"] = true,
        ["winlink"] = false,
        ["aprs"] = false
    };

    /// <summary>Orden de preferencia de los canales automaticos.</summary>
    public List<string> OrdenCanalesAutomaticos { get; set; } = new() { "winlink", "aprs" };

    /// <summary>Destinatarios de Winlink para los mensajes de emergencia.</summary>
    public List<string> DestinosWinlink { get; set; } = new();

    /// <summary>Destinatario APRS (indicativo con variante) para el resumen corto.</summary>
    public string DestinoAprs { get; set; } = string.Empty;

    /// <summary>Segundos entre autoguardados de borrador (minimo 1, por defecto 5).</summary>
    public int AutoguardadoSegundos { get; set; } = 5;

    /// <summary>Espera base del reintento (segundos).</summary>
    public int ReintentoBaseSegundos { get; set; } = 5;

    /// <summary>Espera maxima del reintento (segundos).</summary>
    public int ReintentoMaximoSegundos { get; set; } = 300;

    /// <summary>Fallos totales tras los que el mensaje pasa a fallido.</summary>
    public int MaximoReintentos { get; set; } = 10;

    /// <summary>Fallos seguidos de un canal tras los que se pausa.</summary>
    public int FallosParaPausar { get; set; } = 5;

    /// <summary>
    /// Tiempo maximo (segundos) que un mensaje puede estar en "enviando" sin que el canal lo confirme ni lo de por fallido; pasado ese tiempo
    /// pasa a "fallido" con aviso para que el operador decida (no se reenvia solo: pudo haber salido). Por defecto 1800 (30 min).
    /// </summary>
    public int TiempoMaximoEnviandoSegundos { get; set; } = 1800;

    /// <summary>Acceso desde otros dispositivos de la red local (desactivado por defecto).</summary>
    public bool AccesoRedLocalActivo { get; set; }

    /// <summary>Caducidad del PIN en horas.</summary>
    public int CaducidadPinHoras { get; set; } = 12;

    /// <summary>Intentos de PIN fallidos seguidos antes de bloquear el origen.</summary>
    public int IntentosPinMaximos { get; set; } = 5;

    /// <summary>Minutos de bloqueo del origen.</summary>
    public int BloqueoPinMinutos { get; set; } = 5;

    /// <summary>Rechazar el acceso por PIN desde fuera del propio equipo cuando la conexion no esta cifrada (HTTPS). Por defecto no: se avisa en cabecera y registro (M11).</summary>
    public bool ExigirHttpsParaPin { get; set; }

    /// <summary>Ligar el token de sesion de un dispositivo a la direccion IP desde la que entro (desactivar si la red cambia la IP por NAT o DHCP). Por defecto si (M11).</summary>
    public bool LigarTokenAIp { get; set; } = true;

    /// <summary>Proponer los check-ins como contactos del logbook (desactivado por defecto).</summary>
    public bool CheckInsEnLogbook { get; set; }

    /// <summary>Incluir los datos de emergencia en la copia de seguridad.</summary>
    public bool IncluirEnBackup { get; set; } = true;

    /// <summary>Mantener la pantalla encendida en modo emergencia si el navegador lo permite.</summary>
    public bool MantenerPantallaEncendida { get; set; } = true;

    /// <summary>Suspender las tareas secundarias en modo emergencia.</summary>
    public bool SuspenderTareasSecundarias { get; set; } = true;

    /// <summary>Tema de interfaz que se aplica mientras dura el modo emergencia (alto contraste por defecto).</summary>
    public string TemaModoEmergencia { get; set; } = "contraste-oscuro";
}
