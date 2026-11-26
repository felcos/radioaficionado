namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Estado de estabilidad de un modelo segun el motor de control (Hamlib: Stable, Beta, Alpha, Untested).
/// </summary>
public enum EstabilidadModelo
{
    /// <summary>El motor no informo de la estabilidad.</summary>
    Desconocida = 0,

    /// <summary>Soporte estable.</summary>
    Estable = 1,

    /// <summary>Soporte en pruebas (Beta): puede fallar.</summary>
    Beta = 2,

    /// <summary>Soporte muy preliminar (Alpha).</summary>
    Alfa = 3,

    /// <summary>Soporte sin probar con el equipo real (Untested).</summary>
    SinProbar = 4
}

/// <summary>
/// Tipo de puerto con el que se comunica un modelo, normalizado desde la salida del motor.
/// </summary>
public enum TipoPuertoModelo
{
    /// <summary>No se conoce.</summary>
    Desconocido = 0,

    /// <summary>Puerto serie (RS-232, tambien USB-serie).</summary>
    Serie = 1,

    /// <summary>Conexion de red (TCP o UDP): el puerto se indica como host:puerto.</summary>
    Red = 2,

    /// <summary>Dispositivo USB directo.</summary>
    Usb = 3,

    /// <summary>El modelo no usa puerto (por ejemplo el modelo Dummy).</summary>
    Ninguno = 4,

    /// <summary>Otro tipo (puerto paralelo, controlador de dispositivo...).</summary>
    Otro = 5
}

/// <summary>
/// Metodo para activar la transmision (PTT) de un perfil.
/// </summary>
public enum MetodoPttPerfil
{
    /// <summary>Orden al radio por el protocolo CAT.</summary>
    Cat = 0,

    /// <summary>Linea DTR del puerto serie.</summary>
    Dtr = 1,

    /// <summary>Linea RTS del puerto serie.</summary>
    Rts = 2,

    /// <summary>VOX: el radio transmite por audio; la aplicacion no activa el PTT.</summary>
    Vox = 3,

    /// <summary>Salida digital de una tarjeta de sonido USB con chip de la familia CM108 (HID). La activa la aplicacion, no Hamlib.</summary>
    TarjetaCm108 = 4,

    /// <summary>Pin de una placa tipo Raspberry Pi (solo Linux). Lo activa la aplicacion, no Hamlib.</summary>
    PinGpio = 5
}

/// <summary>
/// Control de flujo del puerto serie.
/// </summary>
public enum ControlFlujoSerie
{
    /// <summary>Sin control de flujo.</summary>
    Ninguno = 0,

    /// <summary>Hardware (CTS/RTS).</summary>
    Hardware = 1,

    /// <summary>Software (XON/XOFF).</summary>
    Software = 2
}

/// <summary>
/// Paridad del puerto serie.
/// </summary>
public enum ParidadSerie
{
    /// <summary>Sin paridad.</summary>
    Ninguna = 0,

    /// <summary>Paridad impar.</summary>
    Impar = 1,

    /// <summary>Paridad par.</summary>
    Par = 2,

    /// <summary>Paridad marca.</summary>
    Marca = 3,

    /// <summary>Paridad espacio.</summary>
    Espacio = 4
}

/// <summary>
/// Estado en reposo de una linea de control (DTR o RTS) del puerto serie.
/// </summary>
public enum EstadoLineaSerie
{
    /// <summary>No se toca la linea (valor por defecto del sistema).</summary>
    SinCambio = 0,

    /// <summary>Linea activa (ON).</summary>
    Alta = 1,

    /// <summary>Linea inactiva (OFF).</summary>
    Baja = 2
}

/// <summary>
/// Modo split del perfil.
/// </summary>
public enum ModoSplit
{
    /// <summary>Sin split.</summary>
    Ninguno = 0,

    /// <summary>Split gestionado por el radio (VFO A recibe, VFO B transmite).</summary>
    Radio = 1,

    /// <summary>Split simulado por el programa: cambia la frecuencia antes del PTT y la restaura despues.</summary>
    Simulado = 2
}

/// <summary>
/// Tipo de conexion de un perfil.
/// </summary>
public enum TipoConexionPerfil
{
    /// <summary>Motor Hamlib gestionado por la aplicacion (rigctld como proceso hijo).</summary>
    Hamlib = 0,

    /// <summary>Control directo por puerto serie con el CAT nativo (respaldo, solo modelos heredados).</summary>
    CatNativo = 1,

    /// <summary>Un rigctld que el usuario ya tiene en marcha (host y puerto TCP). Solo para perfiles locales.</summary>
    RigctldExterno = 2
}

/// <summary>
/// Estado de aprobacion de un perfil. Los perfiles creados o editados desde fuera del PC de casa quedan pendientes.
/// </summary>
public enum EstadoAprobacionPerfil
{
    /// <summary>Se puede activar.</summary>
    Aprobado = 0,

    /// <summary>No se puede activar hasta aprobarlo en el PC de casa.</summary>
    Pendiente = 1
}

/// <summary>
/// Origen de un perfil.
/// </summary>
public enum OrigenPerfil
{
    /// <summary>Creado en la app de casa.</summary>
    Local = 0,

    /// <summary>Llegado desde la web o el movil.</summary>
    Remoto = 1,

    /// <summary>Importado desde un archivo.</summary>
    Importado = 2,

    /// <summary>Convertido desde una configuracion de radio anterior.</summary>
    Migrado = 3
}
