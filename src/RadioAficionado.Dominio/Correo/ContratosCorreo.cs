namespace RadioAficionado.Dominio.Correo;

/// <summary>Cifrado local de datos (buzon, credenciales de modulos) con un unico anillo de claves exportable y un proposito distinto por modulo.</summary>
/// <remarks>
/// <para><b>Uso:</b> <c>Proteger("correo.buzon", datos)</c> devuelve un sobre autenticado (AES-GCM) ligado al proposito; <c>Desproteger</c> con otro proposito falla.</para>
/// <para><b>Implementacion:</b> <c>RadioAficionado.Infraestructura.Seguridad.ProtectorDatosLocales</c> (compartido con el PRP de emergencias).</para>
/// <para>Esto NO cifra lo que se transmite por radio: la radioaficion no permite ocultar el sentido de los mensajes.</para>
/// </remarks>
public interface IProtectorDatosLocales
{
    /// <summary>Cifra los datos para el proposito indicado.</summary>
    /// <param name="proposito">Proposito (por ejemplo <c>correo.buzon</c>).</param>
    /// <param name="datos">Datos en claro.</param>
    /// <returns>Sobre cifrado.</returns>
    byte[] Proteger(string proposito, byte[] datos);

    /// <summary>Descifra un sobre creado con <see cref="Proteger"/>.</summary>
    /// <param name="proposito">Proposito con que se cifro.</param>
    /// <param name="sobre">Sobre cifrado.</param>
    /// <returns>Datos en claro, o nulo si la clave falta, el proposito no coincide o el sobre esta alterado.</returns>
    byte[]? Desproteger(string proposito, byte[] sobre);

    /// <summary>Exporta la clave maestra cifrada con una frase de paso (para guardarla fuera del equipo).</summary>
    /// <param name="fraseDePaso">Frase elegida por el usuario (minimo 8 caracteres).</param>
    /// <returns>Contenido del fichero de copia de la clave.</returns>
    byte[] ExportarClave(string fraseDePaso);

    /// <summary>Importa una copia de la clave (la sustituye por la del fichero).</summary>
    /// <param name="copia">Contenido de la copia.</param>
    /// <param name="fraseDePaso">Frase con la que se exporto.</param>
    /// <returns>True si la frase era correcta y la clave se importo.</returns>
    bool ImportarClave(byte[] copia, string fraseDePaso);
}

/// <summary>Almacen del buzon de correo de radio (fuente de verdad local).</summary>
public interface IRepositorioCorreo
{
    /// <summary>Guarda o actualiza un mensaje. Si trae <c>Mid</c> y ya existe otro mensaje con ese identificador, no lo duplica.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="cifrar">Si cuerpo y adjuntos se cifran en reposo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si se inserto o actualizo; false si era un duplicado por <c>Mid</c> y se ignoro.</returns>
    Task<bool> GuardarAsync(MensajeCorreo mensaje, bool cifrar, CancellationToken ct = default);

    /// <summary>Obtiene un mensaje completo (descifrado), o nulo.</summary>
    /// <param name="id">Identificador local.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje o nulo.</returns>
    Task<MensajeCorreo?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Indica si ya existe un mensaje con ese identificador de Winlink.</summary>
    /// <param name="mid">Identificador de Winlink.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existe.</returns>
    Task<bool> ExisteMidAsync(string mid, CancellationToken ct = default);

    /// <summary>Lista los resumenes de una carpeta, mas recientes primero.</summary>
    /// <param name="carpeta">Carpeta.</param>
    /// <param name="saltar">Filas a saltar.</param>
    /// <param name="tomar">Filas a devolver.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes.</returns>
    Task<IReadOnlyList<ResumenMensajeCorreo>> ListarAsync(CarpetaCorreo carpeta, int saltar, int tomar, CancellationToken ct = default);

    /// <summary>Cuenta mensajes por carpeta y no leidos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Total y no leidos por carpeta.</returns>
    Task<IReadOnlyDictionary<CarpetaCorreo, (int Total, int NoLeidos)>> ContarAsync(CancellationToken ct = default);

    /// <summary>Busca mensajes.</summary>
    /// <param name="criterio">Criterio.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes.</returns>
    Task<IReadOnlyList<ResumenMensajeCorreo>> BuscarAsync(CriterioBusquedaCorreo criterio, CancellationToken ct = default);

    /// <summary>Mensajes de la carpeta de salida listos para enviar (estado <c>EnCola</c>), completos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes en cola.</returns>
    Task<IReadOnlyList<MensajeCorreo>> ObtenerColaAsync(CancellationToken ct = default);

    /// <summary>Devuelve a la cola los mensajes que quedaron "enviando" por un cierre brusco durante una sesion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes restablecidos.</returns>
    Task<int> RestablecerEnviandoAsync(CancellationToken ct = default);

    /// <summary>Cambia carpeta y estado de un mensaje.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="carpeta">Carpeta nueva.</param>
    /// <param name="estado">Estado nuevo, o nulo para no cambiarlo.</param>
    /// <param name="motivo">Motivo (error).</param>
    /// <param name="sesionId">Sesion implicada.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> MoverAsync(Guid id, CarpetaCorreo carpeta, EstadoMensajeCorreo? estado = null, string? motivo = null, Guid? sesionId = null, CancellationToken ct = default);

    /// <summary>Marca un mensaje como leido o no leido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="leido">Valor.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> MarcarLeidoAsync(Guid id, bool leido, CancellationToken ct = default);

    /// <summary>Elimina definitivamente un mensaje (solo se usa al vaciar la papelera).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> EliminarAsync(Guid id, CancellationToken ct = default);

    /// <summary>Vacia la papelera.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes eliminados.</returns>
    Task<int> VaciarPapeleraAsync(CancellationToken ct = default);

    /// <summary>Registra o actualiza una sesion en la bitacora.</summary>
    /// <param name="sesion">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarSesionAsync(SesionCorreo sesion, CancellationToken ct = default);

    /// <summary>Sesiones recientes, mas nuevas primero.</summary>
    /// <param name="tomar">Maximo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesiones.</returns>
    Task<IReadOnlyList<SesionCorreo>> ListarSesionesAsync(int tomar, CancellationToken ct = default);

    /// <summary>Plantillas (incluye las ocultas si se pide).</summary>
    /// <param name="incluirOcultas">Si se devuelven las ocultas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Plantillas.</returns>
    Task<IReadOnlyList<PlantillaCorreo>> ListarPlantillasAsync(bool incluirOcultas, CancellationToken ct = default);

    /// <summary>Guarda o actualiza una plantilla.</summary>
    /// <param name="plantilla">Plantilla.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarPlantillaAsync(PlantillaCorreo plantilla, CancellationToken ct = default);

    /// <summary>Borra una plantilla propia.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> EliminarPlantillaAsync(Guid id, CancellationToken ct = default);

    /// <summary>Contactos de la libreta.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Contactos.</returns>
    Task<IReadOnlyList<ContactoCorreo>> ListarContactosAsync(CancellationToken ct = default);

    /// <summary>Guarda o actualiza un contacto (la direccion es unica).</summary>
    /// <param name="contacto">Contacto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarContactoAsync(ContactoCorreo contacto, CancellationToken ct = default);

    /// <summary>Borra un contacto.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> EliminarContactoAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Lectura y escritura del formato de mensaje de Winlink (B2F).</summary>
public interface ICodecMensajeB2f
{
    /// <summary>Serializa un mensaje.</summary>
    /// <param name="mensaje">Mensaje con <c>Mid</c> asignado.</param>
    /// <returns>Bytes del mensaje.</returns>
    byte[] Escribir(MensajeCorreo mensaje);

    /// <summary>Lee un mensaje.</summary>
    /// <param name="datos">Bytes.</param>
    /// <returns>Mensaje.</returns>
    /// <exception cref="FormatException">Si el contenido no es un mensaje valido.</exception>
    MensajeCorreo Leer(byte[] datos);

    /// <summary>Genera un identificador de mensaje valido (12 caracteres).</summary>
    /// <returns>Identificador.</returns>
    string GenerarMid();
}

/// <summary>Una estimacion de envio por transporte.</summary>
/// <param name="Modo">Nombre del modo (por ejemplo "Packet 1200").</param>
/// <param name="BitsPorSegundo">Velocidad efectiva supuesta.</param>
/// <param name="Duracion">Tiempo estimado.</param>
public sealed record EstimacionEnvio(string Modo, int BitsPorSegundo, TimeSpan Duracion);

/// <summary>Resultado de comprobar un mensaje antes de encolarlo.</summary>
/// <param name="TamanoTotal">Bytes totales.</param>
/// <param name="Estimaciones">Tiempo por modo.</param>
/// <param name="SuperaUmbralAviso">True si pide aviso.</param>
/// <param name="SuperaMaximo">True si se debe rechazar.</param>
public sealed record InformeEnvio(int TamanoTotal, IReadOnlyList<EstimacionEnvio> Estimaciones, bool SuperaUmbralAviso, bool SuperaMaximo);

/// <summary>Estimador de tamano y tiempo de envio por modo.</summary>
public interface IEstimadorEnvio
{
    /// <summary>Estima el envio de una cantidad de bytes.</summary>
    /// <param name="bytes">Tamano.</param>
    /// <param name="umbralAviso">Umbral de aviso en bytes.</param>
    /// <param name="tamanoMaximo">Tamano maximo en bytes.</param>
    /// <returns>Informe.</returns>
    InformeEnvio Estimar(int bytes, int umbralAviso, int tamanoMaximo);
}

/// <summary>Cola de salida consultable por otros modulos (por ejemplo emergencias).</summary>
public interface IEncoladorCorreo
{
    /// <summary>Deja un mensaje en la cola de salida, con su origen indicado.</summary>
    /// <param name="destinos">Destinatarios.</param>
    /// <param name="asunto">Asunto.</param>
    /// <param name="cuerpo">Cuerpo.</param>
    /// <param name="origenModulo">Modulo que encola.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificador local del mensaje encolado.</returns>
    Task<Guid> EncolarAsync(IReadOnlyList<string> destinos, string asunto, string cuerpo, string origenModulo, CancellationToken ct = default);

    /// <summary>Consulta el estado de un mensaje encolado.</summary>
    /// <param name="id">Identificador devuelto por <see cref="EncolarAsync"/>.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    Task<EstadoEncolado> ConsultarAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Solicitud de sesion a la pasarela.</summary>
/// <param name="Transporte">Transporte.</param>
/// <param name="Indicativo">Indicativo de la cuenta.</param>
/// <param name="Contrasena">Contrasena (nula si no se necesita); nunca se registra.</param>
/// <param name="Salida">Mensajes a enviar.</param>
/// <param name="TiempoMaximo">Duracion maxima.</param>
/// <param name="Destino">Estacion pasarela o servidor (segun transporte).</param>
public sealed record SolicitudSesionPasarela(
    TransporteCorreo Transporte,
    string Indicativo,
    string? Contrasena,
    IReadOnlyList<MensajeCorreo> Salida,
    TimeSpan TiempoMaximo,
    string? Destino);

/// <summary>Resultado de la ejecucion de la pasarela.</summary>
/// <param name="Causa">Codigo estable de la causa (<c>ninguna</c> si fue bien).</param>
/// <param name="Entregados">Identificadores (<c>Mid</c>) de los mensajes entregados.</param>
/// <param name="Recibidos">Mensajes recibidos.</param>
/// <param name="BytesEnviados">Bytes enviados.</param>
/// <param name="BytesRecibidos">Bytes recibidos.</param>
/// <param name="Detalle">Resumen sin credenciales.</param>
public sealed record ResultadoPasarela(
    string Causa,
    IReadOnlyList<string> Entregados,
    IReadOnlyList<MensajeCorreo> Recibidos,
    long BytesEnviados,
    long BytesRecibidos,
    string? Detalle)
{
    /// <summary>Causa de una sesion sin fallos.</summary>
    public const string SinFallo = "ninguna";
}

/// <summary>Pasarela de correo (Pat u otra, o el simulador).</summary>
public interface IPasarelaCorreo
{
    /// <summary>Nombre para la bitacora.</summary>
    string Nombre { get; }

    /// <summary>Ejecuta una sesion completa: entrega la salida y recibe lo pendiente.</summary>
    /// <param name="solicitud">Solicitud.</param>
    /// <param name="progreso">Mensajes de progreso (sin credenciales).</param>
    /// <param name="ct">Cancelacion (la sesion termina con la app).</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoPasarela> EjecutarSesionAsync(SolicitudSesionPasarela solicitud, IProgress<string>? progreso, CancellationToken ct);

    /// <summary>Comprueba que la pasarela existe y es la esperada.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Causa (<c>ninguna</c> si esta bien) y texto.</returns>
    Task<(string Causa, string Detalle)> ProbarAsync(CancellationToken ct);
}

/// <summary>Fuente adicional que se incluye en la copia de seguridad (punto de extension compartido con otros PRP).</summary>
public interface IFuenteBackup
{
    /// <summary>Nombre corto de la fuente (subcarpeta de la copia).</summary>
    string Nombre { get; }

    /// <summary>Si la fuente esta incluida en la copia ahora (opt-in).</summary>
    /// <returns>True si debe copiarse.</returns>
    bool Habilitada();

    /// <summary>Copia los ficheros de la fuente a la carpeta destino.</summary>
    /// <param name="carpetaDestino">Carpeta (ya creada) para esta fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de ficheros copiados y avisos para el usuario.</returns>
    Task<(int Ficheros, IReadOnlyList<string> Avisos)> CopiarAsync(string carpetaDestino, CancellationToken ct);
}

/// <summary>Configuracion del correo de radio (se guarda en JSON local; la contrasena NO va aqui).</summary>
public sealed class ConfiguracionCorreo
{
    /// <summary>Indicativo de la cuenta de Winlink.</summary>
    public string Indicativo { get; set; } = string.Empty;

    /// <summary>Transporte elegido.</summary>
    public TransporteCorreo Transporte { get; set; } = TransporteCorreo.Internet;

    /// <summary>Ruta del ejecutable de la pasarela (Pat).</summary>
    public string RutaPasarela { get; set; } = string.Empty;

    /// <summary>Huella SHA-256 del ejecutable confirmado por el usuario.</summary>
    public string? HuellaConfirmada { get; set; }

    /// <summary>Estacion pasarela o servidor de destino (opcional).</summary>
    public string Destino { get; set; } = string.Empty;

    /// <summary>Si se guarda la contrasena cifrada (si no, se pide en cada sesion).</summary>
    public bool GuardarContrasena { get; set; } = true;

    /// <summary>Modo de demostracion: las sesiones usan el servidor simulado.</summary>
    public bool ModoDemostracion { get; set; }

    /// <summary>Cifrado del buzon en reposo.</summary>
    public bool CifrarBuzon { get; set; } = true;

    /// <summary>Aviso legal de radio aceptado.</summary>
    public bool AvisoLegalAceptado { get; set; }

    /// <summary>Umbral de aviso de adjuntos en bytes.</summary>
    public int UmbralAvisoBytes { get; set; } = 10 * 1024;

    /// <summary>Tamano maximo por mensaje en bytes.</summary>
    public int TamanoMaximoBytes { get; set; } = 120 * 1024;

    /// <summary>Tiempo maximo de sesion en minutos.</summary>
    public int TiempoMaximoSesionMinutos { get; set; } = 30;

    /// <summary>Sesiones programadas activadas.</summary>
    public bool SesionesProgramadas { get; set; }

    /// <summary>Intervalo de las sesiones programadas en minutos (minimo 15).</summary>
    public int IntervaloProgramadoMinutos { get; set; } = 60;

    /// <summary>Aviso de mensajes nuevos.</summary>
    public bool Notificaciones { get; set; } = true;

    /// <summary>Sonido en los avisos.</summary>
    public bool NotificacionSonido { get; set; } = true;

    /// <summary>Segundos entre autoguardados del borrador.</summary>
    public int AutoguardadoSegundos { get; set; } = 5;

    /// <summary>Puerto TCP de comandos del modem ARDOP externo en este equipo (valor habitual; no verificado).</summary>
    public int PuertoModemArdop { get; set; } = 8515;

    /// <summary>Incluir el buzon en la copia de seguridad (desactivado por defecto).</summary>
    public bool IncluirBuzonEnBackup { get; set; }

    /// <summary>Intervalo minimo permitido para sesiones programadas.</summary>
    public const int IntervaloMinimoMinutos = 15;
}
