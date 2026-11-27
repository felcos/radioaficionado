namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>Decision sobre donde viven los datos al arrancar el Servicio.</summary>
/// <param name="Carpeta">Carpeta de datos que se usara.</param>
/// <param name="Origen"><c>configuracion</c>, <c>entorno</c>, <c>puntero</c>, <c>portable</c> o <c>predeterminada</c>.</param>
/// <param name="Redirigida">True si hay que redirigir los servicios a <paramref name="Carpeta"/> (distinta de la predeterminada).</param>
/// <param name="Aviso">Codigo estable de aviso (<see cref="ModoPortable.AvisoSinEscritura"/>, <see cref="ModoPortable.AvisoDatosNoDisponibles"/>) o nulo.</param>
/// <param name="CarpetaPredeterminada">Carpeta predeterminada de la plataforma (donde vive el puntero).</param>
public sealed record DecisionCarpetaDatos(string Carpeta, string Origen, bool Redirigida, string? Aviso, string CarpetaPredeterminada)
{
    /// <summary>Los datos viajan junto al ejecutable (marca <c>portable.flag</c> o argumento <c>--portable</c>) y se usan de verdad.</summary>
    public bool EsPortable => Redirigida && string.Equals(Origen, "portable", StringComparison.Ordinal);

    /// <summary>Ajustes de configuracion que hacen que todos los servicios usen la carpeta decidida.</summary>
    /// <returns>Pares clave-valor para <c>AddInMemoryCollection</c> (vacio si no hay redireccion).</returns>
    public IReadOnlyDictionary<string, string?> AjustesDeConfiguracion() =>
        Redirigida
            ? new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [ModoPortable.ClaveCarpetaDatos] = Carpeta,
                [ModoPortable.ClaveCarpetaPredeterminada] = CarpetaPredeterminada,
            }
            : new Dictionary<string, string?>(StringComparer.Ordinal);
}

/// <summary>
/// Modo portable y carpeta de datos efectiva del Servicio: une el resolutor (entorno, puntero, marca <c>portable.flag</c>) con una comprobacion de
/// que se puede escribir, el argumento <c>--portable</c>, el aviso cuando la carpeta no esta disponible y la accion de activar o desactivar la marca.
/// Nunca borra datos: activar puede copiar (no mover) los datos actuales a la carpeta portable.
/// </summary>
public static class ModoPortable
{
    /// <summary>Argumento de linea de comandos que fuerza el modo portable sin crear la marca.</summary>
    public const string ArgumentoLinea = "--portable";

    /// <summary>Clave de configuracion que fija la carpeta de datos de todos los servicios.</summary>
    public const string ClaveCarpetaDatos = "ControlRig:CarpetaDatos";

    /// <summary>Clave de configuracion con la carpeta predeterminada real (donde vive el puntero), aunque los datos esten redirigidos.</summary>
    public const string ClaveCarpetaPredeterminada = "Plataforma:CarpetaPredeterminada";

    /// <summary>Aviso: la carpeta junto al ejecutable no admite escritura (por ejemplo, Program Files); se usan los datos predeterminados.</summary>
    public const string AvisoSinEscritura = "portable_sin_escritura";

    /// <summary>Aviso: la carpeta elegida no esta disponible (unidad externa desconectada); se usan los datos predeterminados.</summary>
    public const string AvisoDatosNoDisponibles = "datos_no_disponibles";

    private static readonly string[] _excluidosAlCopiar = [ResolutorCarpetaDatos.NombrePuntero, BloqueoCarpetaDatos.NombreFichero, ResolutorCarpetaDatos.NombreMarcaPortable];

    /// <summary>Decide la carpeta de datos del arranque.</summary>
    /// <param name="argumentos">Argumentos de la linea de comandos.</param>
    /// <param name="carpetaConfigurada">Valor ya presente de <see cref="ClaveCarpetaDatos"/> (tiene prioridad sobre todo).</param>
    /// <param name="carpetaEjecutable">Carpeta del ejecutable.</param>
    /// <param name="carpetaPredeterminada">Carpeta predeterminada de la plataforma.</param>
    /// <param name="valorEntorno">Valor de <c>RADIOAFICIONADO_DATOS</c> (nulo: se lee del proceso).</param>
    /// <returns>Decision.</returns>
    public static DecisionCarpetaDatos Decidir(IReadOnlyList<string> argumentos, string? carpetaConfigurada, string carpetaEjecutable, string carpetaPredeterminada, string? valorEntorno = null)
    {
        ArgumentNullException.ThrowIfNull(argumentos);
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaEjecutable);
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaPredeterminada);
        if (!string.IsNullOrWhiteSpace(carpetaConfigurada))
        {
            return new DecisionCarpetaDatos(carpetaConfigurada, "configuracion", false, null, carpetaPredeterminada);
        }

        bool forzado = argumentos.Any(a => string.Equals(a, ArgumentoLinea, StringComparison.OrdinalIgnoreCase));
        UbicacionDatos ubicacion = ResolutorCarpetaDatos.Resolver(carpetaPredeterminada, carpetaEjecutable, valorEntorno);
        if (forzado && string.Equals(ubicacion.Origen, "predeterminada", StringComparison.Ordinal))
        {
            ubicacion = new UbicacionDatos(Path.GetFullPath(Path.Combine(carpetaEjecutable, "datos")), "portable", true);
        }

        if (string.Equals(ubicacion.Origen, "predeterminada", StringComparison.Ordinal))
        {
            return new DecisionCarpetaDatos(carpetaPredeterminada, "predeterminada", false, null, carpetaPredeterminada);
        }

        if (!ubicacion.Disponible)
        {
            return new DecisionCarpetaDatos(carpetaPredeterminada, "predeterminada", false, AvisoDatosNoDisponibles, carpetaPredeterminada);
        }

        if (!HayEscritura(ubicacion.Carpeta))
        {
            return new DecisionCarpetaDatos(carpetaPredeterminada, "predeterminada", false, AvisoSinEscritura, carpetaPredeterminada);
        }

        return new DecisionCarpetaDatos(ubicacion.Carpeta, ubicacion.Origen, true, null, carpetaPredeterminada);
    }

    /// <summary>Comprueba que se puede crear y escribir en la carpeta (la crea si hace falta).</summary>
    /// <param name="carpeta">Carpeta.</param>
    /// <returns>True si se puede escribir.</returns>
    public static bool HayEscritura(string carpeta)
    {
        try
        {
            Directory.CreateDirectory(carpeta);
            string prueba = Path.Combine(carpeta, ".escritura-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(prueba, string.Empty);
            File.Delete(prueba);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Activa el modo portable creando la marca junto al ejecutable; opcionalmente copia los datos actuales.</summary>
    /// <param name="carpetaEjecutable">Carpeta del ejecutable.</param>
    /// <param name="carpetaDatosActual">Carpeta de datos actual (origen de la copia).</param>
    /// <param name="copiarDatos">Copiar (no mover) los datos actuales a <c>datos/</c> si esta vacia. Puede incluir claves y credenciales: usar con unidades de confianza.</param>
    /// <returns>Cuantos ficheros se copiaron.</returns>
    /// <exception cref="InvalidOperationException">La carpeta del ejecutable no admite escritura.</exception>
    public static int Activar(string carpetaEjecutable, string carpetaDatosActual, bool copiarDatos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaEjecutable);
        string destino = Path.Combine(carpetaEjecutable, "datos");
        if (!HayEscritura(carpetaEjecutable) || !HayEscritura(destino))
        {
            throw new InvalidOperationException(AvisoSinEscritura);
        }

        int copiados = 0;
        if (copiarDatos && !string.IsNullOrWhiteSpace(carpetaDatosActual) && Directory.Exists(carpetaDatosActual) && !Directory.EnumerateFileSystemEntries(destino).Any())
        {
            copiados = CopiarCarpeta(Path.GetFullPath(carpetaDatosActual), destino, Path.GetFullPath(destino));
        }

        File.WriteAllText(Path.Combine(carpetaEjecutable, ResolutorCarpetaDatos.NombreMarcaPortable), string.Empty);
        return copiados;
    }

    /// <summary>Desactiva el modo portable quitando la marca (los datos de <c>datos/</c> se conservan).</summary>
    /// <param name="carpetaEjecutable">Carpeta del ejecutable.</param>
    /// <returns>True si la marca existia.</returns>
    public static bool Desactivar(string carpetaEjecutable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaEjecutable);
        string marca = Path.Combine(carpetaEjecutable, ResolutorCarpetaDatos.NombreMarcaPortable);
        if (!File.Exists(marca))
        {
            return false;
        }

        File.Delete(marca);
        return true;
    }

    /// <summary>Existe la marca <c>portable.flag</c> junto al ejecutable.</summary>
    /// <param name="carpetaEjecutable">Carpeta del ejecutable.</param>
    /// <returns>True si existe.</returns>
    public static bool HayMarca(string carpetaEjecutable) =>
        !string.IsNullOrWhiteSpace(carpetaEjecutable) && File.Exists(Path.Combine(carpetaEjecutable, ResolutorCarpetaDatos.NombreMarcaPortable));

    private static int CopiarCarpeta(string origen, string destino, string destinoCompleto)
    {
        int copiados = 0;
        foreach (string fichero in Directory.EnumerateFiles(origen))
        {
            string nombre = Path.GetFileName(fichero);
            if (_excluidosAlCopiar.Contains(nombre, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                File.Copy(fichero, Path.Combine(destino, nombre), overwrite: false);
                copiados++;
            }
            catch (IOException)
            {
                // Fichero en uso o ya existente: se omite; el resto de la copia sigue.
            }
        }

        foreach (string subcarpeta in Directory.EnumerateDirectories(origen))
        {
            string completa = Path.GetFullPath(subcarpeta);
            if (string.Equals(completa, destinoCompleto, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string nuevo = Path.Combine(destino, Path.GetFileName(subcarpeta));
            Directory.CreateDirectory(nuevo);
            copiados += CopiarCarpeta(completa, nuevo, destinoCompleto);
        }

        return copiados;
    }
}
