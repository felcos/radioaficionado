using RadioAficionado.Compartido.Plataforma;

namespace RadioAficionado.Dominio.Plataforma;

// Contratos del PRP plataforma-accesibilidad (Fases 1, 2, 4, 7, 8 y 9 y webhooks): paquetes de configuracion, copias con restaurar, credenciales locales,
// diagnostico, extensiones, actualizador, telemetria y webhooks. Sin dependencias de infraestructura.

/// <summary>Un area del paquete de configuracion y su estado actual en el equipo.</summary>
/// <param name="Id">Identificador del area.</param>
/// <param name="Existe">True si el equipo tiene algun fichero del area.</param>
/// <param name="Ficheros">Numero de ficheros del area presentes.</param>
/// <param name="PorDefecto">True si se incluye en una exportacion por defecto.</param>
public sealed record AreaDisponible(string Id, bool Existe, int Ficheros, bool PorDefecto);

/// <summary>Opciones de exportacion.</summary>
/// <param name="Areas">Areas a incluir (nulo: las de por defecto).</param>
/// <param name="IncluirSecretos">Incluir secretos cifrados con la frase de paso.</param>
/// <param name="FrasePaso">Frase de paso (obligatoria si se incluyen secretos).</param>
public sealed record OpcionesExportacion(IReadOnlyCollection<string>? Areas = null, bool IncluirSecretos = false, string? FrasePaso = null);

/// <summary>Opciones de importacion.</summary>
/// <param name="Areas">Areas a importar (nulo: todas las reconocidas).</param>
/// <param name="FrasePaso">Frase de paso para los secretos (si el paquete los trae y se quieren importar).</param>
public sealed record OpcionesImportacion(IReadOnlyCollection<string>? Areas = null, string? FrasePaso = null);

/// <summary>Estado de un fichero frente al equipo actual.</summary>
public enum EstadoCambioImportacion
{
    /// <summary>No existe en el equipo.</summary>
    Nuevo = 0,

    /// <summary>Existe y es distinto.</summary>
    Modificado = 1,

    /// <summary>Existe y es igual.</summary>
    SinCambios = 2
}

/// <summary>Un fichero de un paquete frente al equipo.</summary>
/// <param name="Area">Area.</param>
/// <param name="Ruta">Ruta relativa.</param>
/// <param name="Estado">Estado frente al equipo.</param>
public sealed record CambioImportacion(string Area, string Ruta, EstadoCambioImportacion Estado);

/// <summary>Vista previa de una importacion (no cambia nada).</summary>
/// <param name="Valido">True si el paquete se puede leer.</param>
/// <param name="Motivo">Codigo del motivo si no es valido (<c>demasiado_grande</c>, <c>formato</c>, <c>integridad</c>...).</param>
/// <param name="EsquemaPaquete">Esquema del paquete.</param>
/// <param name="VersionApp">Version de la aplicacion que lo creo.</param>
/// <param name="EsquemaPosterior">True si el paquete es de un esquema mas nuevo (solo se importa lo reconocible).</param>
/// <param name="TieneSecretos">True si trae secretos cifrados.</param>
/// <param name="Cambios">Ficheros reconocidos y su estado.</param>
/// <param name="Avisos">Avisos (areas desconocidas ignoradas, version posterior...).</param>
public sealed record VistaPreviaImportacion(
    bool Valido,
    string Motivo,
    int EsquemaPaquete,
    string VersionApp,
    bool EsquemaPosterior,
    bool TieneSecretos,
    IReadOnlyList<CambioImportacion> Cambios,
    IReadOnlyList<string> Avisos);

/// <summary>Resultado de una importacion.</summary>
/// <param name="Exito">True si se aplico (o no habia nada que cambiar).</param>
/// <param name="Mensaje">Codigo del resultado (<c>ok</c>, <c>revertido</c>, <c>frase_incorrecta</c>...).</param>
/// <param name="Aplicados">Ficheros escritos.</param>
/// <param name="Avisos">Avisos.</param>
/// <param name="SecretosAplicados">True si se importaron secretos.</param>
/// <param name="CopiaPrevia">Carpeta de la copia del estado anterior (nula si no hizo falta).</param>
public sealed record ResultadoImportacion(bool Exito, string Mensaje, IReadOnlyList<CambioImportacion> Aplicados, IReadOnlyList<string> Avisos, bool SecretosAplicados, string? CopiaPrevia);

/// <summary>Crea, previsualiza e importa paquetes de configuracion portables.</summary>
public interface IServicioPaquetes
{
    /// <summary>Areas que el servicio sabe exportar e importar.</summary>
    /// <returns>Areas y su estado en este equipo.</returns>
    IReadOnlyList<AreaDisponible> ObtenerAreas();

    /// <summary>Crea un paquete (zip) con las areas elegidas.</summary>
    /// <param name="opciones">Opciones.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Contenido del paquete.</returns>
    Task<byte[]> ExportarAsync(OpcionesExportacion opciones, CancellationToken ct = default);

    /// <summary>Examina un paquete sin cambiar nada.</summary>
    /// <param name="paquete">Contenido del paquete.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Vista previa.</returns>
    Task<VistaPreviaImportacion> PrevisualizarAsync(byte[] paquete, CancellationToken ct = default);

    /// <summary>Importa un paquete: copia previa del estado, aplicacion y reversion si algo falla.</summary>
    /// <param name="paquete">Contenido del paquete.</param>
    /// <param name="opciones">Opciones.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoImportacion> ImportarAsync(byte[] paquete, OpcionesImportacion opciones, CancellationToken ct = default);
}

/// <summary>Fuente de secretos que viajan (cifrados con la frase de paso) en un paquete.</summary>
public interface IFuenteSecretosPaquete
{
    /// <summary>Nombre unico de la fuente.</summary>
    string Nombre { get; }

    /// <summary>Lee los secretos (nombre, valor en base64).</summary>
    /// <param name="frase">Frase de paso del paquete.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Secretos.</returns>
    Task<IReadOnlyDictionary<string, string>> ExportarAsync(string frase, CancellationToken ct = default);

    /// <summary>Aplica los secretos recibidos.</summary>
    /// <param name="secretos">Secretos (nombre, valor en base64).</param>
    /// <param name="frase">Frase de paso del paquete.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si se aplicaron.</returns>
    Task<bool> ImportarAsync(IReadOnlyDictionary<string, string> secretos, string frase, CancellationToken ct = default);
}

/// <summary>Una copia de seguridad existente.</summary>
/// <param name="Ruta">Carpeta de la copia.</param>
/// <param name="Nombre">Nombre de la carpeta.</param>
/// <param name="FechaUtc">Fecha de creacion (UTC).</param>
/// <param name="Ficheros">Numero de ficheros.</param>
/// <param name="TieneManifiesto">True si lleva manifiesto con sumas (se puede verificar la integridad).</param>
public sealed record InfoCopia(string Ruta, string Nombre, DateTimeOffset FechaUtc, int Ficheros, bool TieneManifiesto);

/// <summary>Resultado de verificar una copia.</summary>
/// <param name="Integra">True si todos los ficheros coinciden con el manifiesto.</param>
/// <param name="Ficheros">Ficheros comprobados.</param>
/// <param name="Problemas">Ficheros que faltan o no coinciden.</param>
/// <param name="ConManifiesto">False si la copia es anterior al manifiesto (solo se comprueba que existe).</param>
public sealed record ResultadoVerificacionCopia(bool Integra, int Ficheros, IReadOnlyList<string> Problemas, bool ConManifiesto);

/// <summary>Resultado de restaurar una copia.</summary>
/// <param name="Exito">True si se restauro lo pedido.</param>
/// <param name="Mensaje">Codigo del resultado.</param>
/// <param name="Restaurados">Ficheros restaurados.</param>
/// <param name="CopiaPrevia">Copia del estado anterior hecha antes de restaurar.</param>
public sealed record ResultadoRestauracion(bool Exito, string Mensaje, IReadOnlyList<string> Restaurados, string? CopiaPrevia);

/// <summary>Verifica y restaura copias de seguridad (complementa <c>IServicioBackup</c>, que no cambia).</summary>
public interface IRestauradorBackup
{
    /// <summary>Crea una copia de seguridad ahora (la misma operacion que <c>IServicioBackup.CrearBackupAsync</c>, sobre la misma carpeta de datos que se verifica y restaura).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la copia.</returns>
    Task<RadioAficionado.Dominio.Interfaces.ResultadoBackup> CrearCopiaAsync(CancellationToken ct = default);

    /// <summary>Lista las copias, de la mas reciente a la mas antigua.</summary>
    /// <returns>Copias.</returns>
    IReadOnlyList<InfoCopia> ListarCopias();

    /// <summary>Comprueba la integridad de una copia contra su manifiesto.</summary>
    /// <param name="rutaCopia">Carpeta de la copia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoVerificacionCopia> VerificarAsync(string rutaCopia, CancellationToken ct = default);

    /// <summary>Restaura total o parcialmente una copia, tras crear una copia del estado actual.</summary>
    /// <param name="rutaCopia">Carpeta de la copia.</param>
    /// <param name="ficheros">Ficheros a restaurar (nulo: todos los de configuracion; las bases de datos solo con <paramref name="incluirBaseDatos"/>).</param>
    /// <param name="incluirBaseDatos">Restaurar tambien los ficheros .db (con la aplicacion cerrada).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoRestauracion> RestaurarAsync(string rutaCopia, IReadOnlyCollection<string>? ficheros, bool incluirBaseDatos, CancellationToken ct = default);

    /// <summary>Aplica la retencion por antiguedad: conserva las diarias, semanales y mensuales indicadas (y siempre la mas reciente) y borra las demas.</summary>
    /// <param name="diarias">Dias con copia que se conservan.</param>
    /// <param name="semanales">Semanas que se conservan.</param>
    /// <param name="mensuales">Meses que se conservan.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de copias borradas.</returns>
    Task<int> AplicarRetencionAsync(int diarias, int semanales, int mensuales, CancellationToken ct = default);
}

/// <summary>Una credencial local (sin su valor).</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Nombre">Nombre dado por el usuario.</param>
/// <param name="Prefijo">Prefijo visible para reconocerla.</param>
/// <param name="Permisos">Permisos concedidos.</param>
/// <param name="Creada">Fecha de creacion.</param>
/// <param name="UltimoUso">Ultimo uso.</param>
/// <param name="Revocada">True si esta revocada.</param>
/// <param name="Propietario">Quien la usa (por ejemplo <c>extension:mi-ext</c>) o nulo si es del usuario.</param>
public sealed record CredencialLocal(string Id, string Nombre, string Prefijo, IReadOnlyList<string> Permisos, DateTimeOffset Creada, DateTimeOffset? UltimoUso, bool Revocada, string? Propietario);

/// <summary>Credencial recien creada: el valor solo se muestra una vez.</summary>
/// <param name="Credencial">Datos.</param>
/// <param name="Valor">Valor completo (no se guarda: solo su suma).</param>
public sealed record CredencialCreada(CredencialLocal Credencial, string Valor);

/// <summary>Resultado de validar una credencial para un permiso.</summary>
public enum EstadoCredencial
{
    /// <summary>No se presento ninguna.</summary>
    NoPresentada = 0,

    /// <summary>Desconocida, caducada o revocada.</summary>
    Invalida = 1,

    /// <summary>Valida pero sin el permiso.</summary>
    SinPermiso = 2,

    /// <summary>Valida y con el permiso.</summary>
    Valida = 3
}

/// <summary>Almacen de credenciales locales con permisos para programas externos que usan la interfaz del Servicio.</summary>
public interface IAlmacenCredencialesLocales
{
    /// <summary>Crea una credencial.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <param name="permisos">Permisos (los desconocidos se rechazan; vacio: solo lectura).</param>
    /// <param name="propietario">Propietario (opcional).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Credencial con su valor (solo ahora).</returns>
    Task<CredencialCreada> CrearAsync(string nombre, IReadOnlyCollection<string> permisos, string? propietario = null, CancellationToken ct = default);

    /// <summary>Lista las credenciales (sin valores).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Credenciales.</returns>
    Task<IReadOnlyList<CredencialLocal>> ListarAsync(CancellationToken ct = default);

    /// <summary>Revoca una credencial (efecto inmediato).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia y estaba activa.</returns>
    Task<bool> RevocarAsync(string id, CancellationToken ct = default);

    /// <summary>Revoca todas las credenciales de un propietario.</summary>
    /// <param name="propietario">Propietario.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero revocado.</returns>
    Task<int> RevocarDePropietarioAsync(string propietario, CancellationToken ct = default);

    /// <summary>Valida un valor presentado para un permiso (rapido, sin I/O salvo recarga si otro proceso cambio el fichero).</summary>
    /// <param name="valor">Valor presentado.</param>
    /// <param name="permiso">Permiso exigido.</param>
    /// <returns>Estado.</returns>
    EstadoCredencial Validar(string? valor, string permiso);
}

/// <summary>Entrada del registro de cambios de configuracion.</summary>
/// <param name="Fecha">Fecha UTC.</param>
/// <param name="Tipo">Tipo (<c>importacion</c>, <c>restauracion</c>, <c>permiso</c>, <c>credencial</c>, <c>actualizacion</c>...).</param>
/// <param name="Detalle">Detalle breve, sin secretos.</param>
/// <param name="Origen">Origen (<c>interfaz</c>, <c>cli</c>, <c>extension:id</c>, <c>sistema</c>).</param>
public sealed record EntradaAuditoriaConfig(DateTimeOffset Fecha, string Tipo, string Detalle, string Origen);

/// <summary>Registro de cambios importantes de configuracion, visible para el usuario.</summary>
public interface IRegistroAuditoriaConfig
{
    /// <summary>Anota un cambio.</summary>
    /// <param name="tipo">Tipo.</param>
    /// <param name="detalle">Detalle (se sanea).</param>
    /// <param name="origen">Origen.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task RegistrarAsync(string tipo, string detalle, string origen, CancellationToken ct = default);

    /// <summary>Ultimas entradas, de la mas reciente a la mas antigua.</summary>
    /// <param name="maximo">Maximo de entradas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas.</returns>
    Task<IReadOnlyList<EntradaAuditoriaConfig>> UltimasAsync(int maximo, CancellationToken ct = default);
}

/// <summary>Un fichero del paquete de diagnostico y lo que se hizo con el.</summary>
/// <param name="Nombre">Nombre dentro del paquete.</param>
/// <param name="Origen">Descripcion del origen (sin rutas privadas).</param>
/// <param name="Tamano">Tamano del contenido saneado.</param>
/// <param name="Ocultados">Numero de valores ocultados o rutas sustituidas.</param>
public sealed record ElementoDiagnostico(string Nombre, string Origen, long Tamano, int Ocultados);

/// <summary>Vista previa de un paquete de diagnostico: contenido y lo ocultado.</summary>
/// <param name="Elementos">Elementos del paquete.</param>
/// <param name="Avisos">Avisos (ficheros omitidos).</param>
public sealed record VistaPreviaDiagnostico(IReadOnlyList<ElementoDiagnostico> Elementos, IReadOnlyList<string> Avisos);

/// <summary>Una comprobacion de la pagina de salud del sistema.</summary>
/// <param name="Id">Identificador estable.</param>
/// <param name="Estado"><c>ok</c>, <c>aviso</c> o <c>error</c>.</param>
/// <param name="Detalle">Detalle sin datos privados.</param>
public sealed record ComprobacionSalud(string Id, string Estado, string Detalle);

/// <summary>Crea paquetes de diagnostico sin secretos y comprueba la salud del equipo.</summary>
public interface IServicioDiagnostico
{
    /// <summary>Vista previa de lo que contendria el paquete.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Vista previa.</returns>
    Task<VistaPreviaDiagnostico> PrevisualizarAsync(CancellationToken ct = default);

    /// <summary>Crea el paquete (zip).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Contenido del paquete.</returns>
    Task<byte[]> CrearAsync(CancellationToken ct = default);

    /// <summary>Comprobaciones de salud (herramientas externas, disco, permisos, versiones).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Comprobaciones.</returns>
    Task<IReadOnlyList<ComprobacionSalud>> ComprobarSaludAsync(CancellationToken ct = default);
}

/// <summary>Una extension instalada.</summary>
/// <param name="Manifiesto">Manifiesto.</param>
/// <param name="PermisosConcedidos">Permisos que el usuario concedio.</param>
/// <param name="InstaladaEn">Fecha de instalacion.</param>
public sealed record ExtensionInstalada(ManifiestoExtension Manifiesto, IReadOnlyList<string> PermisosConcedidos, DateTimeOffset InstaladaEn);

/// <summary>Resultado de examinar o instalar una extension.</summary>
/// <param name="Exito">True si se instalo (o es instalable, en la vista previa).</param>
/// <param name="Errores">Errores del manifiesto.</param>
/// <param name="Manifiesto">Manifiesto leido (si se pudo).</param>
/// <param name="CredencialNueva">Valor de la credencial creada para una extension de proceso (solo ahora).</param>
public sealed record ResultadoExtension(bool Exito, IReadOnlyList<ErrorManifiesto> Errores, ManifiestoExtension? Manifiesto, string? CredencialNueva);

/// <summary>Gestiona extensiones de datos y de proceso externo con permisos. Nunca carga codigo de una extension en la aplicacion.</summary>
public interface IGestorExtensiones
{
    /// <summary>Examina una carpeta de extension sin instalar.</summary>
    /// <param name="carpetaOrigen">Carpeta con <c>extension.json</c>.</param>
    /// <returns>Resultado con los permisos que pide.</returns>
    ResultadoExtension Examinar(string carpetaOrigen);

    /// <summary>Instala una extension con los permisos que el usuario concede.</summary>
    /// <param name="carpetaOrigen">Carpeta de origen.</param>
    /// <param name="permisosConcedidos">Permisos concedidos (subconjunto de los pedidos).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoExtension> InstalarAsync(string carpetaOrigen, IReadOnlyCollection<string> permisosConcedidos, CancellationToken ct = default);

    /// <summary>Lista las extensiones instaladas.</summary>
    /// <returns>Extensiones.</returns>
    IReadOnlyList<ExtensionInstalada> Listar();

    /// <summary>Cambia los permisos concedidos a una extension (revoca la credencial anterior y crea otra si es de proceso y queda algun permiso).</summary>
    /// <param name="id">Identificador de la extension.</param>
    /// <param name="permisos">Permisos que quedan concedidos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado (con credencial nueva si procede), o nulo si no existe.</returns>
    Task<ResultadoExtension?> ActualizarPermisosAsync(string id, IReadOnlyCollection<string> permisos, CancellationToken ct = default);

    /// <summary>Desinstala: quita sus ficheros, sus datos y revoca sus credenciales.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> DesinstalarAsync(string id, CancellationToken ct = default);

    /// <summary>Comprueba si una extension tiene un permiso; si no, anota el rechazo en el registro.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="permiso">Permiso.</param>
    /// <param name="operacion">Operacion intentada (para el registro).</param>
    /// <returns>True si esta permitido.</returns>
    bool Comprobar(string id, string permiso, string operacion);
}

/// <summary>Estado de la comprobacion de actualizaciones.</summary>
public enum EstadoComprobacionActualizacion
{
    /// <summary>La comprobacion esta desactivada o no hay servidor ni clave configurados.</summary>
    Desactivada = 0,

    /// <summary>Sin conexion o sin respuesta: se omite sin molestar.</summary>
    SinConexion = 1,

    /// <summary>La version instalada es la ultima.</summary>
    SinNovedades = 2,

    /// <summary>Hay una version nueva autentica.</summary>
    Disponible = 3,

    /// <summary>El manifiesto recibido no es autentico y se ignora.</summary>
    Rechazada = 4
}

/// <summary>Resultado de comprobar actualizaciones.</summary>
/// <param name="Estado">Estado.</param>
/// <param name="Manifiesto">Manifiesto autentico (si hay una version nueva).</param>
/// <param name="Motivo">Motivo si se rechazo.</param>
public sealed record ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion Estado, ManifiestoActualizacion? Manifiesto, string Motivo);

/// <summary>Resultado de preparar o aplicar una actualizacion.</summary>
/// <param name="Exito">True si se hizo.</param>
/// <param name="Codigo">Codigo (<c>ok</c>, <c>sin_consentimiento</c>, <c>suma_invalida</c>, <c>sin_componente</c>...).</param>
/// <param name="Version">Version afectada.</param>
public sealed record ResultadoActualizacion(bool Exito, string Codigo, string Version);

/// <summary>Puntero de version activa (fichero <c>actual.json</c> junto a la carpeta de versiones).</summary>
/// <param name="Version">Version que debe arrancar.</param>
/// <param name="Anterior">Version a la que volver si falla.</param>
/// <param name="Confirmada">True si la version arranco bien al menos una vez.</param>
/// <param name="Intentos">Arranques sin confirmar.</param>
/// <param name="AplicadaEn">Cuando se aplico.</param>
public sealed record PunteroVersion(string Version, string? Anterior, bool Confirmada, int Intentos, DateTimeOffset AplicadaEn);

/// <summary>Comprobacion, preparacion, aplicacion y reversion de actualizaciones firmadas.</summary>
public interface IServicioActualizaciones
{
    /// <summary>Consulta la fuente configurada y verifica la firma. Nunca instala.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoComprobacionActualizacion> ComprobarAsync(CancellationToken ct = default);

    /// <summary>Descarga los componentes de una version, verifica su suma y los deja en una carpeta paralela. Exige consentimiento.</summary>
    /// <param name="manifiesto">Manifiesto autentico devuelto por <see cref="ComprobarAsync"/>.</param>
    /// <param name="plataforma">Plataforma de los componentes.</param>
    /// <param name="consentimiento">True si el usuario acepto instalar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoActualizacion> PrepararAsync(ManifiestoActualizacion manifiesto, string plataforma, bool consentimiento, CancellationToken ct = default);

    /// <summary>Cambia el puntero a la version preparada (cambio atomico), conservando la anterior.</summary>
    /// <param name="version">Version preparada.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoActualizacion> AplicarAsync(string version, CancellationToken ct = default);

    /// <summary>Lo llama el Lanzador antes de arrancar: devuelve la version a arrancar y vuelve atras si la nueva no confirmo tras varios intentos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Version a arrancar (nulo si no hay versiones gestionadas).</returns>
    Task<string?> ResolverVersionAArrancarAsync(CancellationToken ct = default);

    /// <summary>Lo llama la version nueva cuando arranco bien.</summary>
    /// <param name="version">Version que arranco.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ConfirmarArranqueAsync(string version, CancellationToken ct = default);

    /// <summary>Vuelve a la version anterior.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoActualizacion> RevertirAsync(CancellationToken ct = default);

    /// <summary>Puntero actual (nulo si no hay).</summary>
    /// <returns>Puntero.</returns>
    PunteroVersion? ObtenerPuntero();
}

/// <summary>Fuente de manifiestos y paquetes (en la aplicacion real, HTTPS con la politica de red; en pruebas, una carpeta local).</summary>
public interface IFuenteActualizaciones
{
    /// <summary>Obtiene el sobre firmado del canal (JSON), o nulo si no hay conexion o servidor.</summary>
    /// <param name="canal">Canal.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>JSON del sobre o nulo.</returns>
    Task<string?> ObtenerSobreAsync(string canal, CancellationToken ct = default);

    /// <summary>Abre un componente para descargarlo.</summary>
    /// <param name="url">Direccion del componente tal como figura en el manifiesto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Flujo de lectura o nulo si no esta disponible.</returns>
    Task<Stream?> AbrirComponenteAsync(string url, CancellationToken ct = default);
}

/// <summary>Un informe de fallo anonimo.</summary>
/// <param name="Id">Identificador del informe.</param>
/// <param name="Fecha">Fecha UTC.</param>
/// <param name="TipoExcepcion">Nombre del tipo de excepcion.</param>
/// <param name="Traza">Traza sin rutas privadas ni argumentos.</param>
/// <param name="VersionApp">Version de la aplicacion.</param>
/// <param name="SistemaOperativo">Descripcion del sistema operativo.</param>
/// <param name="IdInstalacion">Identificador aleatorio y regenerable de la instalacion.</param>
public sealed record InformeFallo(string Id, DateTimeOffset Fecha, string TipoExcepcion, string Traza, string VersionApp, string SistemaOperativo, string IdInstalacion);

/// <summary>Resumen de lo que la telemetria guarda.</summary>
/// <param name="Activada">True si esta activada.</param>
/// <param name="Destino">Destino configurado (vacio: no se envia nada).</param>
/// <param name="IdInstalacion">Identificador de instalacion (vacio si no hay).</param>
/// <param name="Pendientes">Informes pendientes de enviar.</param>
public sealed record ResumenTelemetria(bool Activada, string Destino, string IdInstalacion, IReadOnlyList<InformeFallo> Pendientes);

/// <summary>Destino al que se envian informes (en la aplicacion real, uno propio configurado; en pruebas, un doble).</summary>
public interface IDestinoTelemetria
{
    /// <summary>Envia un informe.</summary>
    /// <param name="destino">Direccion de destino.</param>
    /// <param name="cuerpoJson">Contenido exacto del informe.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si se entrego.</returns>
    Task<bool> EnviarAsync(string destino, string cuerpoJson, CancellationToken ct = default);
}

/// <summary>Informes de fallo anonimos, desactivados por defecto, con vista previa y control total del usuario.</summary>
public interface IServicioTelemetria
{
    /// <summary>Resumen del estado y de lo guardado.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen.</returns>
    Task<ResumenTelemetria> ObtenerResumenAsync(CancellationToken ct = default);

    /// <summary>Activa los informes y fija el destino (sin destino no se envia nada).</summary>
    /// <param name="destino">Direccion de destino.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ActivarAsync(string? destino, CancellationToken ct = default);

    /// <summary>Desactiva: borra los informes pendientes y el identificador de instalacion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task DesactivarAsync(CancellationToken ct = default);

    /// <summary>Registra un fallo como informe pendiente (no hace nada si esta desactivada).</summary>
    /// <param name="excepcion">Excepcion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Informe creado, o nulo si esta desactivada.</returns>
    Task<InformeFallo?> RegistrarFalloAsync(Exception excepcion, CancellationToken ct = default);

    /// <summary>Contenido exacto que se enviaria de un informe.</summary>
    /// <param name="informe">Informe.</param>
    /// <returns>JSON.</returns>
    string VistaPrevia(InformeFallo informe);

    /// <summary>Envia solo los informes que el usuario aprobo tras ver su contenido.</summary>
    /// <param name="idsAprobados">Identificadores aprobados.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de informes enviados.</returns>
    Task<int> EnviarAprobadosAsync(IReadOnlyCollection<string> idsAprobados, CancellationToken ct = default);

    /// <summary>Borra todo lo guardado (informes e identificador) sin cambiar si esta activada.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task BorrarTodoAsync(CancellationToken ct = default);
}

/// <summary>Un destino de webhooks (sin su secreto).</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Url">Direccion (local o de la red del usuario).</param>
/// <param name="Eventos">Eventos a los que esta suscrito (<c>contacto.guardado</c>, <c>alerta</c>).</param>
/// <param name="Activo">True si esta activo.</param>
/// <param name="Fallos">Fallos consecutivos.</param>
/// <param name="PausadoHasta">Si esta pausado tras fallos repetidos, hasta cuando.</param>
public sealed record DestinoWebhook(string Id, string Url, IReadOnlyList<string> Eventos, bool Activo, int Fallos, DateTimeOffset? PausadoHasta);

/// <summary>Motivo por el que una direccion de webhook se rechaza.</summary>
public enum MotivoDestinoWebhook
{
    /// <summary>Valida.</summary>
    Ninguno = 0,

    /// <summary>No es una direccion absoluta http o https.</summary>
    Formato = 1,

    /// <summary>Apunta a una direccion publica de Internet (solo se admiten locales y de la red del usuario).</summary>
    NoLocal = 2,

    /// <summary>Lleva credenciales dentro de la direccion.</summary>
    ConCredenciales = 3,

    /// <summary>No se pudo resolver el nombre.</summary>
    NoResuelve = 4
}

/// <summary>Resultado de entregar un evento a un destino.</summary>
/// <param name="Id">Destino.</param>
/// <param name="Entregado">True si respondio con exito.</param>
/// <param name="Intentos">Intentos realizados.</param>
/// <param name="Codigo">Codigo (<c>ok</c>, <c>pausado</c>, <c>fallo</c>, <c>destino_invalido</c>).</param>
public sealed record EntregaWebhook(string Id, bool Entregado, int Intentos, string Codigo);

/// <summary>Emite eventos firmados a direcciones locales elegidas por el usuario.</summary>
public interface IEmisorWebhooks
{
    /// <summary>Destinos configurados.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Destinos.</returns>
    Task<IReadOnlyList<DestinoWebhook>> ListarAsync(CancellationToken ct = default);

    /// <summary>Anade un destino y genera su secreto de firma (se devuelve una sola vez).</summary>
    /// <param name="url">Direccion.</param>
    /// <param name="eventos">Eventos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Destino, motivo de rechazo y secreto (solo ahora).</returns>
    Task<(DestinoWebhook? Destino, MotivoDestinoWebhook Motivo, string? Secreto)> AnadirAsync(string url, IReadOnlyCollection<string> eventos, CancellationToken ct = default);

    /// <summary>Quita un destino y su secreto.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> QuitarAsync(string id, CancellationToken ct = default);

    /// <summary>Envia un evento a los destinos suscritos, con reintentos de espera creciente y pausa tras fallos repetidos.</summary>
    /// <param name="evento">Nombre del evento.</param>
    /// <param name="datos">Datos del evento (se serializan a JSON).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entregas.</returns>
    Task<IReadOnlyList<EntregaWebhook>> EmitirAsync(string evento, object datos, CancellationToken ct = default);
}
