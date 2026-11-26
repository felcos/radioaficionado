namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Ubicación de estación de TQSL asociada a un indicativo propio (cada ubicación apunta a un certificado).
/// </summary>
public sealed class UbicacionLoTW
{
    /// <summary>Indicativo propio (por ejemplo EA4ABC, EA4ABC/P o el de un club).</summary>
    public string Indicativo { get; set; } = string.Empty;

    /// <summary>Nombre exacto de la ubicación de estación definida en TQSL para ese indicativo.</summary>
    public string NombreUbicacion { get; set; } = string.Empty;
}

/// <summary>
/// Configuración necesaria para conectarse al servicio Logbook of the World (LoTW) de la ARRL.
/// </summary>
public sealed class ConfiguracionLoTW
{
    /// <summary>
    /// Plantilla de argumentos de TQSL por defecto. Marcadores: {ubicacion}, {salida}, {entrada}.
    /// NO VERIFICADA contra la documentación oficial de TQSL (no está instalado en el equipo de desarrollo):
    /// -d suprime el aviso de rango de fechas, -a all acepta todos los contactos, -x sale al terminar,
    /// -q modo silencioso, -l ubicación de estación, -o fichero de salida firmado (.tq8).
    /// Ver PENDIENTES.md (confirmaciones / Fase 1).
    /// </summary>
    public const string PlantillaArgumentosTqslPorDefecto = "-d -a all -x -q -l \"{ubicacion}\" -o \"{salida}\" \"{entrada}\"";

    /// <summary>Ruta al ejecutable TQSL para firmar archivos ADIF. Si está vacía se detecta automáticamente.</summary>
    public string? RutaTqsl { get; set; }

    /// <summary>Indicativo propio registrado en LoTW (indicativo por defecto cuando no hay lista de ubicaciones).</summary>
    public string IndicativoPropio { get; set; } = string.Empty;

    /// <summary>Indica si hay un certificado TQSL activo y válido.</summary>
    public bool CertificadoActivo { get; set; }

    /// <summary>Nombre de usuario de LoTW (generalmente el indicativo).</summary>
    public string Usuario { get; set; } = string.Empty;

    /// <summary>
    /// Contraseña de LoTW en memoria. Se conserva solo por compatibilidad: si hay un almacén protegido
    /// (<see cref="IAlmacenCredenciales"/>) el valor se migra a él y esta propiedad se vacía.
    /// No se serializa ni se registra en ningún fichero legible.
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>URL base del servicio LoTW.</summary>
    public string UrlBase { get; set; } = "https://lotw.arrl.org";

    /// <summary>Ruta de subida de ficheros firmados, relativa a <see cref="UrlBase"/>. Configurable por si el servicio cambia.</summary>
    public string RutaSubida { get; set; } = "/lotw/upload";

    /// <summary>Plantilla de argumentos de TQSL (ver <see cref="PlantillaArgumentosTqslPorDefecto"/>).</summary>
    public string PlantillaArgumentosTqsl { get; set; } = PlantillaArgumentosTqslPorDefecto;

    /// <summary>Nombre de la ubicación de estación de TQSL cuando solo se usa un indicativo.</summary>
    public string? NombreUbicacionTqsl { get; set; }

    /// <summary>Ubicaciones por indicativo (portátil, club, antiguo...). Tienen prioridad sobre <see cref="NombreUbicacionTqsl"/>.</summary>
    public List<UbicacionLoTW> Ubicaciones { get; } = new();

    /// <summary>Tiempo máximo de espera de TQSL, en segundos.</summary>
    public int TiempoEsperaTqslSegundos { get; set; } = 120;

    /// <summary>
    /// Obtiene el nombre de la ubicación de TQSL que corresponde a un indicativo propio:
    /// primero coincidencia exacta en <see cref="Ubicaciones"/>, luego por indicativo base normalizado y,
    /// por último, la ubicación única de <see cref="NombreUbicacionTqsl"/> si el indicativo coincide con
    /// <see cref="IndicativoPropio"/> (o si este está vacío).
    /// </summary>
    /// <param name="indicativoPropio">Indicativo propio del contacto.</param>
    /// <returns>Nombre de la ubicación, o null si no hay ninguna configurada para ese indicativo.</returns>
    public string? ObtenerUbicacion(string indicativoPropio)
    {
        if (string.IsNullOrWhiteSpace(indicativoPropio))
        {
            return null;
        }

        string buscado = indicativoPropio.Trim();
        UbicacionLoTW? exacta = Ubicaciones.FirstOrDefault(u =>
            !string.IsNullOrWhiteSpace(u.NombreUbicacion) &&
            string.Equals(u.Indicativo?.Trim(), buscado, StringComparison.OrdinalIgnoreCase));
        if (exacta is not null)
        {
            return exacta.NombreUbicacion;
        }

        UbicacionLoTW? porBase = Ubicaciones.FirstOrDefault(u =>
            !string.IsNullOrWhiteSpace(u.NombreUbicacion) &&
            Confirmaciones.NormalizadorIndicativo.Coinciden(u.Indicativo, buscado));
        if (porBase is not null)
        {
            return porBase.NombreUbicacion;
        }

        if (string.IsNullOrWhiteSpace(NombreUbicacionTqsl))
        {
            return null;
        }

        bool aplicaUnica = string.IsNullOrWhiteSpace(IndicativoPropio) ||
                           Confirmaciones.NormalizadorIndicativo.Coinciden(IndicativoPropio, buscado);
        return aplicaUnica ? NombreUbicacionTqsl : null;
    }
}

/// <summary>
/// Cliente para interactuar con el servicio Logbook of the World (LoTW) de la ARRL.
/// Permite subir QSOs en formato ADIF y descargar confirmaciones.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> Comunica con el servicio LoTW de la ARRL para subir QSOs firmados digitalmente y descargar confirmaciones de contactos verificados.</para>
/// <para><b>Cómo se usa:</b> No se usa directamente — es invocado por <see cref="IServicioConfirmaciones"/>. Se puede inyectar por constructor si se necesita acceso directo.</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Confirmaciones.ClienteLoTW</c>.</para>
/// <para><b>Registro DI:</b> Registrada con <c>AddHttpClient</c> (Transient con HttpClient gestionado) en <c>RadioAficionado.Infraestructura.ConfiguracionServicios.AgregarCapaDeInfraestructura()</c>.</para>
/// <para><b>Configuración necesaria:</b> Credenciales LoTW, ruta a TQSL opcional, certificado activo (ver <see cref="ConfiguracionLoTW"/>).</para>
/// <para><b>Dependencias:</b> <c>HttpClient</c> (inyectado por factory), <see cref="ConfiguracionLoTW"/>.</para>
/// </remarks>
public interface IClienteLoTW
{
    /// <summary>
    /// Sube contenido ADIF al servicio LoTW.
    /// </summary>
    /// <param name="contenidoAdif">Contenido del archivo ADIF a subir.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado de la operación de subida.</returns>
    Task<ResultadoSubida> SubirAdifAsync(string contenidoAdif, CancellationToken ct = default);

    /// <summary>
    /// Firma el ADIF con el certificado del indicativo indicado y sube el fichero firmado (.tq8).
    /// El ADIF sin firmar nunca se envía: si no hay firma posible se devuelve un error accionable.
    /// </summary>
    /// <param name="contenidoAdif">Contenido ADIF con los contactos de ese indicativo.</param>
    /// <param name="indicativoPropio">Indicativo propio que decide la ubicación y el certificado; null usa el de la configuración.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado de la operación de subida.</returns>
    Task<ResultadoSubida> SubirAdifAsync(string contenidoAdif, string? indicativoPropio, CancellationToken ct = default);

    /// <summary>
    /// Descarga las confirmaciones disponibles en LoTW en formato ADIF.
    /// </summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Contenido ADIF con las confirmaciones descargadas.</returns>
    Task<string> DescargarConfirmacionesAsync(CancellationToken ct = default);
}
