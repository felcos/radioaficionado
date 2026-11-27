namespace RadioAficionado.Cli;

/// <summary>
/// Textos de la herramienta de linea de comandos en espanol e ingles, en un recurso propio (no comparte nada con el Servicio para que la herramienta sea
/// de un solo fichero). El idioma se elige con <c>--idioma es|en</c>, con la variable <c>RADIOAFICIONADO_IDIOMA</c> o con el idioma del sistema.
/// Un test comprueba que las dos tablas tienen las mismas claves y los mismos marcadores.
/// </summary>
public static class TextosCli
{
    /// <summary>Textos en espanol.</summary>
    public static readonly IReadOnlyDictionary<string, string> Es = new Dictionary<string, string>
    {
        ["ayuda.titulo"] = "radioaficionado-cli: herramienta de linea de comandos de RadioAficionado",
        ["ayuda.uso"] = "Uso: radioaficionado-cli <comando> [subcomando] [opciones]",
        ["ayuda.comandos"] = "Comandos:",
        ["ayuda.opciones"] = "Opciones generales:",
        ["ayuda.salidas"] = "Codigos de salida: 0 correcto, 1 error, 2 uso incorrecto, 3 servicio no disponible, 4 no autorizado, 5 permiso insuficiente, 6 no encontrado, 7 operacion en curso, 8 datos no validos, 9 error del servicio.",
        ["ayuda.cmd.estado"] = "estado                      Estado del Servicio y salud del equipo.            Ej.: radioaficionado-cli estado --json",
        ["ayuda.cmd.contactos"] = "contactos listar            Lista contactos del libro.                         Ej.: radioaficionado-cli contactos listar --buscar EA4 --pagina 1",
        ["ayuda.cmd.adif"] = "adif exportar | importar F   Exporta o importa el libro en ADIF.                Ej.: radioaficionado-cli adif exportar --salida libro.adi",
        ["ayuda.cmd.copia"] = "copia crear|listar|verificar R|restaurar R   Copias de seguridad.            Ej.: radioaficionado-cli copia crear",
        ["ayuda.cmd.configuracion"] = "configuracion exportar|importar F   Paquete de configuracion portable.   Ej.: radioaficionado-cli configuracion exportar --salida mi.rapaquete",
        ["ayuda.cmd.diagnostico"] = "diagnostico                 Crea el paquete de diagnostico sin secretos.        Ej.: radioaficionado-cli diagnostico --salida diag.zip",
        ["ayuda.cmd.credencial"] = "credencial crear|listar|revocar   Credenciales locales con permisos.         Ej.: radioaficionado-cli credencial crear mi-script --permisos lectura",
        ["ayuda.cmd.mantenedor"] = "mantenedor generar-claves|sumas|firmar   Herramientas del mantenedor (actualizador).",
        ["ayuda.op.json"] = "--json                      Salida estructurada (JSON) para programas y scripts.",
        ["ayuda.op.url"] = "--url URL                   Direccion del Servicio (por defecto http://localhost:5200).",
        ["ayuda.op.credencial"] = "--credencial VALOR         Credencial local (o variable RADIOAFICIONADO_CREDENCIAL; si no, se usa la de sesion local del equipo, solo con un Servicio local; para uno remoto anade --enviar-sesion-local).",
        ["ayuda.op.datos"] = "--datos CARPETA            Carpeta de datos de la aplicacion (para leer la credencial de sesion local).",
        ["ayuda.op.idioma"] = "--idioma es|en             Idioma de los mensajes.",
        ["error.sin_comando"] = "Falta el comando. Prueba: radioaficionado-cli ayuda",
        ["error.comando_desconocido"] = "Comando desconocido: {0}. Prueba: radioaficionado-cli ayuda",
        ["error.subcomando"] = "Falta el subcomando o no es valido para {0}. Prueba: radioaficionado-cli ayuda",
        ["error.falta_argumento"] = "Falta el argumento: {0}",
        ["error.servicio_no_disponible"] = "No se pudo conectar con el Servicio en {0}. Comprueba que esta en marcha (o usa --url).",
        ["error.no_autorizado"] = "No autorizado: falta la credencial o no es valida. Crea una en la pantalla Plataforma y pasala con --credencial.",
        ["error.permiso_insuficiente"] = "Permiso insuficiente: la credencial no tiene el permiso necesario para esta operacion.",
        ["error.no_encontrado"] = "No encontrado.",
        ["error.en_curso"] = "Hay otra operacion en curso. Vuelve a intentarlo en unos segundos.",
        ["error.datos_no_validos"] = "Datos no validos: {0}",
        ["error.servicio"] = "El Servicio respondio con un error ({0}).",
        ["error.fichero_no_existe"] = "No existe el fichero: {0}",
        ["error.escritura"] = "No se pudo escribir el fichero: {0}",
        ["ok.guardado"] = "Guardado en {0} ({1} bytes).",
        ["ok.copia_creada"] = "Copia creada: {0}",
        ["ok.copia_integra"] = "Copia integra ({0} ficheros comprobados).",
        ["ok.copia_danada"] = "La copia esta danada: {0}",
        ["ok.restaurada"] = "Restaurados {0} fichero(s). Copia previa: {1}",
        ["ok.importado"] = "Importados {0} fichero(s).",
        ["ok.credencial_creada"] = "Credencial creada. Guardala ahora, no se vuelve a mostrar: {0}",
        ["ok.credencial_revocada"] = "Credencial revocada.",
        ["ok.sin_copias"] = "No hay copias.",
        ["ok.vista_previa"] = "Vista previa: {0} fichero(s) reconocidos.",
        ["ok.claves_generadas"] = "Claves generadas. Guarda la privada en un lugar seguro y NUNCA la incluyas en la aplicacion: {0}",
        ["ok.manifiesto_creado"] = "Manifiesto creado con {0} componente(s): {1}",
        ["ok.manifiesto_firmado"] = "Manifiesto firmado: {0}",
        ["ok.estado"] = "Servicio: {0}"
    };

    /// <summary>Textos en ingles.</summary>
    public static readonly IReadOnlyDictionary<string, string> En = new Dictionary<string, string>
    {
        ["ayuda.titulo"] = "radioaficionado-cli: RadioAficionado command-line tool",
        ["ayuda.uso"] = "Usage: radioaficionado-cli <command> [subcommand] [options]",
        ["ayuda.comandos"] = "Commands:",
        ["ayuda.opciones"] = "General options:",
        ["ayuda.salidas"] = "Exit codes: 0 success, 1 error, 2 wrong usage, 3 service unavailable, 4 unauthorized, 5 insufficient permission, 6 not found, 7 operation in progress, 8 invalid data, 9 service error.",
        ["ayuda.cmd.estado"] = "estado                      Service status and system health.                   E.g.: radioaficionado-cli estado --json",
        ["ayuda.cmd.contactos"] = "contactos listar            Lists logbook contacts.                              E.g.: radioaficionado-cli contactos listar --buscar EA4 --pagina 1",
        ["ayuda.cmd.adif"] = "adif exportar | importar F   Exports or imports the logbook as ADIF.             E.g.: radioaficionado-cli adif exportar --salida libro.adi",
        ["ayuda.cmd.copia"] = "copia crear|listar|verificar R|restaurar R   Backups.                          E.g.: radioaficionado-cli copia crear",
        ["ayuda.cmd.configuracion"] = "configuracion exportar|importar F   Portable settings package.           E.g.: radioaficionado-cli configuracion exportar --salida mi.rapaquete",
        ["ayuda.cmd.diagnostico"] = "diagnostico                 Creates the diagnostics package without secrets.     E.g.: radioaficionado-cli diagnostico --salida diag.zip",
        ["ayuda.cmd.credencial"] = "credencial crear|listar|revocar   Local credentials with permissions.        E.g.: radioaficionado-cli credencial crear my-script --permisos lectura",
        ["ayuda.cmd.mantenedor"] = "mantenedor generar-claves|sumas|firmar   Maintainer tools (updater).",
        ["ayuda.op.json"] = "--json                      Structured output (JSON) for programs and scripts.",
        ["ayuda.op.url"] = "--url URL                   Service address (default http://localhost:5200).",
        ["ayuda.op.credencial"] = "--credencial VALUE         Local credential (or RADIOAFICIONADO_CREDENCIAL variable; otherwise this computer's local session credential is used, only with a local Service; for a remote one add --enviar-sesion-local).",
        ["ayuda.op.datos"] = "--datos FOLDER             Application data folder (to read the local session credential).",
        ["ayuda.op.idioma"] = "--idioma es|en             Message language.",
        ["error.sin_comando"] = "Missing command. Try: radioaficionado-cli ayuda",
        ["error.comando_desconocido"] = "Unknown command: {0}. Try: radioaficionado-cli ayuda",
        ["error.subcomando"] = "Missing or invalid subcommand for {0}. Try: radioaficionado-cli ayuda",
        ["error.falta_argumento"] = "Missing argument: {0}",
        ["error.servicio_no_disponible"] = "Could not connect to the Service at {0}. Check that it is running (or use --url).",
        ["error.no_autorizado"] = "Unauthorized: the credential is missing or not valid. Create one in the Platform screen and pass it with --credencial.",
        ["error.permiso_insuficiente"] = "Insufficient permission: the credential does not have the permission needed for this operation.",
        ["error.no_encontrado"] = "Not found.",
        ["error.en_curso"] = "Another operation is in progress. Try again in a few seconds.",
        ["error.datos_no_validos"] = "Invalid data: {0}",
        ["error.servicio"] = "The Service answered with an error ({0}).",
        ["error.fichero_no_existe"] = "File does not exist: {0}",
        ["error.escritura"] = "Could not write the file: {0}",
        ["ok.guardado"] = "Saved to {0} ({1} bytes).",
        ["ok.copia_creada"] = "Backup created: {0}",
        ["ok.copia_integra"] = "Backup intact ({0} files checked).",
        ["ok.copia_danada"] = "The backup is damaged: {0}",
        ["ok.restaurada"] = "Restored {0} file(s). Pre-restore backup: {1}",
        ["ok.importado"] = "Imported {0} file(s).",
        ["ok.credencial_creada"] = "Credential created. Save it now, it will not be shown again: {0}",
        ["ok.credencial_revocada"] = "Credential revoked.",
        ["ok.sin_copias"] = "There are no backups.",
        ["ok.vista_previa"] = "Preview: {0} recognized file(s).",
        ["ok.claves_generadas"] = "Keys generated. Keep the private key somewhere safe and NEVER ship it inside the application: {0}",
        ["ok.manifiesto_creado"] = "Manifest created with {0} component(s): {1}",
        ["ok.manifiesto_firmado"] = "Manifest signed: {0}",
        ["ok.estado"] = "Service: {0}"
    };

    /// <summary>Elige el idioma efectivo.</summary>
    /// <param name="opcion">Valor de <c>--idioma</c> (puede ser nulo).</param>
    /// <param name="entorno">Valor de <c>RADIOAFICIONADO_IDIOMA</c> (puede ser nulo).</param>
    /// <param name="sistema">Codigo de idioma del sistema.</param>
    /// <returns><c>es</c> o <c>en</c>.</returns>
    public static string ElegirIdioma(string? opcion, string? entorno, string sistema)
    {
        foreach (string? candidato in new[] { opcion, entorno, sistema })
        {
            if (string.IsNullOrWhiteSpace(candidato))
            {
                continue;
            }

            string c = candidato.Trim().ToLowerInvariant();
            if (c.StartsWith("en", StringComparison.Ordinal))
            {
                return "en";
            }

            if (c.StartsWith("es", StringComparison.Ordinal))
            {
                return "es";
            }
        }

        return "es";
    }

    /// <summary>Obtiene un texto.</summary>
    /// <param name="idioma">Idioma (<c>es</c> o <c>en</c>).</param>
    /// <param name="clave">Clave.</param>
    /// <param name="args">Valores para los marcadores <c>{0}</c>.</param>
    /// <returns>Texto localizado, o la clave si no existe.</returns>
    public static string Texto(string idioma, string clave, params object[] args)
    {
        IReadOnlyDictionary<string, string> tabla = idioma == "en" ? En : Es;
        string texto = tabla.TryGetValue(clave, out string? valor) ? valor : clave;
        return args.Length == 0 ? texto : string.Format(System.Globalization.CultureInfo.InvariantCulture, texto, args);
    }
}
