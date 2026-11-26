using System.Globalization;
using System.Text.Json;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Nativo.Rig.Migracion;

/// <summary>
/// Configuracion de radio anterior a los perfiles (la que guardaban el Escritorio y el Servicio en <c>configuracion-rig.json</c>).
/// </summary>
/// <param name="Origen">De donde viene (por ejemplo "Servicio" o "Escritorio").</param>
/// <param name="UsarCatSerial">True para CAT serie directo, false para rigctld externo.</param>
/// <param name="Puerto">Puerto serie.</param>
/// <param name="Baudios">Velocidad.</param>
/// <param name="Modelo">Nombre del modelo del CAT nativo (ModeloRadio) o "Automatico".</param>
/// <param name="BitsDeDatos">Bits de datos.</param>
/// <param name="BitsDeParada">Bits de parada (1 o 2).</param>
/// <param name="Paridad">Paridad (None, Odd, Even, Mark, Space).</param>
/// <param name="RtsEnable">RTS habilitado.</param>
/// <param name="DtrEnable">DTR habilitado.</param>
/// <param name="MetodoPtt">CAT, DTR, RTS o VOX.</param>
/// <param name="IntervaloPollingMs">Intervalo de lectura.</param>
/// <param name="HostRigctld">Host del rigctld externo.</param>
/// <param name="PuertoRigctld">Puerto TCP del rigctld externo.</param>
public sealed record ConfiguracionRigHeredada(
    string Origen,
    bool UsarCatSerial,
    string Puerto,
    int Baudios,
    string Modelo,
    int BitsDeDatos,
    int BitsDeParada,
    string Paridad,
    bool RtsEnable,
    bool DtrEnable,
    string MetodoPtt,
    int IntervaloPollingMs,
    string HostRigctld,
    int PuertoRigctld);

/// <summary>
/// Lee los dos formatos de <c>configuracion-rig.json</c> (el del Escritorio, con enumerados en texto, y el del Servicio, con numeros).
/// </summary>
public static class LectorConfiguracionRigHeredada
{
    /// <summary>
    /// Lee un archivo. Devuelve null si no existe, esta vacio o no es un JSON valido.
    /// </summary>
    /// <param name="ruta">Ruta del archivo.</param>
    /// <param name="origen">Etiqueta del origen.</param>
    /// <returns>La configuracion o null.</returns>
    public static ConfiguracionRigHeredada? Leer(string ruta, string origen)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
            {
                return null;
            }

            return Interpretar(File.ReadAllText(ruta), origen);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Interpreta el texto JSON de una configuracion anterior.
    /// </summary>
    /// <param name="json">Contenido del archivo.</param>
    /// <param name="origen">Etiqueta del origen.</param>
    /// <returns>La configuracion o null si no es interpretable.</returns>
    public static ConfiguracionRigHeredada? Interpretar(string json, string origen)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using JsonDocument documento = JsonDocument.Parse(json);
            JsonElement raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return new ConfiguracionRigHeredada(
                origen,
                LeerBool(raiz, true, "UsarCatSerial"),
                LeerTexto(raiz, string.Empty, "Puerto", "PuertoSerie"),
                LeerEntero(raiz, 38400, "Baudios", "VelocidadBaudios"),
                LeerTexto(raiz, "Automatico", "Modelo", "ModeloRadio"),
                LeerEntero(raiz, 8, "BitsDeDatos"),
                ConvertirBitsDeParada(LeerTexto(raiz, "1", "BitsDeParada")),
                LeerTexto(raiz, "None", "Paridad"),
                LeerBool(raiz, true, "RtsEnable"),
                LeerBool(raiz, false, "DtrEnable"),
                LeerTexto(raiz, "CAT", "MetodoPtt"),
                LeerEntero(raiz, 200, "IntervaloPollingMs"),
                LeerTexto(raiz, "localhost", "HostRigctld"),
                LeerEntero(raiz, 4532, "PuertoRigctld"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Buscar(JsonElement raiz, string[] nombres)
    {
        foreach (string nombre in nombres)
        {
            foreach (JsonProperty propiedad in raiz.EnumerateObject())
            {
                if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
                {
                    return propiedad.Value;
                }
            }
        }

        return null;
    }

    private static string LeerTexto(JsonElement raiz, string porDefecto, params string[] nombres)
    {
        JsonElement? valor = Buscar(raiz, nombres);
        return valor?.ValueKind switch
        {
            JsonValueKind.String => valor.Value.GetString() ?? porDefecto,
            JsonValueKind.Number => valor.Value.GetRawText(),
            _ => porDefecto
        };
    }

    private static int LeerEntero(JsonElement raiz, int porDefecto, params string[] nombres)
    {
        JsonElement? valor = Buscar(raiz, nombres);
        if (valor?.ValueKind == JsonValueKind.Number && valor.Value.TryGetInt32(out int numero))
        {
            return numero;
        }

        if (valor?.ValueKind == JsonValueKind.String && int.TryParse(valor.Value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int texto))
        {
            return texto;
        }

        return porDefecto;
    }

    private static bool LeerBool(JsonElement raiz, bool porDefecto, params string[] nombres)
    {
        JsonElement? valor = Buscar(raiz, nombres);
        return valor?.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => porDefecto
        };
    }

    private static int ConvertirBitsDeParada(string texto)
    {
        return texto.Trim().ToUpperInvariant() switch
        {
            "TWO" or "2" => 2,
            "ONE" or "1" => 1,
            "ONEPOINTFIVE" or "3" => 1,
            _ => 1
        };
    }
}

/// <summary>
/// Resultado de migrar las configuraciones anteriores.
/// </summary>
/// <param name="Perfiles">Perfiles creados (ninguno queda activo).</param>
/// <param name="Avisos">Observaciones para mostrar al usuario.</param>
public sealed record ResultadoMigracion(IReadOnlyList<PerfilRadio> Perfiles, IReadOnlyList<string> Avisos);

/// <summary>
/// Convierte la configuracion de radio anterior en perfiles, sin que el usuario pierda su ajuste.
/// </summary>
/// <remarks>
/// <para>Una fuente da un perfil. Dos fuentes con los mismos valores dan un solo perfil. Dos fuentes con valores distintos dan dos perfiles con
/// nombres distintos y ninguno se activa solo.</para>
/// <para>El perfil migrado conserva el control que ya usaba el usuario: CAT nativo (con el modelo de Hamlib equivalente anotado para pasarse
/// a Hamlib de un clic) o rigctld externo. Las fuentes sin nada configurado (sin puerto) se ignoran.</para>
/// </remarks>
public static class MigradorConfiguracionRig
{
    /// <summary>
    /// Migra las configuraciones anteriores a perfiles.
    /// </summary>
    /// <param name="fuentes">Configuraciones leidas (las nulas se ignoran).</param>
    /// <returns>Perfiles y avisos.</returns>
    public static ResultadoMigracion Migrar(IEnumerable<ConfiguracionRigHeredada?> fuentes)
    {
        ArgumentNullException.ThrowIfNull(fuentes);

        List<string> avisos = new();
        List<(ConfiguracionRigHeredada Fuente, PerfilRadio Perfil)> candidatos = new();

        foreach (ConfiguracionRigHeredada? fuente in fuentes)
        {
            if (fuente is null)
            {
                continue;
            }

            if (fuente.UsarCatSerial && string.IsNullOrWhiteSpace(fuente.Puerto))
            {
                avisos.Add($"La configuracion anterior de {fuente.Origen} no tenia puerto: no se crea perfil.");
                continue;
            }

            candidatos.Add((fuente, ConvertirAPerfil(fuente)));
        }

        List<(ConfiguracionRigHeredada Fuente, PerfilRadio Perfil)> unicos = new();
        foreach ((ConfiguracionRigHeredada fuente, PerfilRadio perfil) candidato in candidatos)
        {
            bool repetido = unicos.Any(u => SonEquivalentes(u.Perfil, candidato.perfil));
            if (repetido)
            {
                avisos.Add($"La configuracion anterior de {candidato.fuente.Origen} es igual a otra ya migrada: no se duplica.");
                continue;
            }

            unicos.Add(candidato);
        }

        if (unicos.Count > 1)
        {
            avisos.Add("Habia dos configuraciones anteriores distintas: se crearon dos perfiles y ninguno se activa solo. Elija cual usar.");
            List<PerfilRadio> varios = unicos
                .Select(u => u.Perfil with { Nombre = $"{u.Perfil.Nombre} - {u.Fuente.Origen}" })
                .ToList();
            return new ResultadoMigracion(varios, avisos);
        }

        return new ResultadoMigracion(unicos.Select(u => u.Perfil).ToList(), avisos);
    }

    private static bool SonEquivalentes(PerfilRadio a, PerfilRadio b)
    {
        PerfilRadio normalA = a with { Id = Guid.Empty, Nombre = string.Empty, FechaCreacion = default, FechaModificacion = default };
        PerfilRadio normalB = b with { Id = Guid.Empty, Nombre = string.Empty, FechaCreacion = default, FechaModificacion = default };
        return normalA == normalB;
    }

    private static PerfilRadio ConvertirAPerfil(ConfiguracionRigHeredada f)
    {
        DateTimeOffset ahora = DateTimeOffset.UtcNow;
        int polling = Math.Clamp(f.IntervaloPollingMs, 100, 5000);

        if (!f.UsarCatSerial)
        {
            return new PerfilRadio
            {
                Nombre = "rigctld externo (configuracion anterior)",
                TipoConexion = TipoConexionPerfil.RigctldExterno,
                HostRigctld = string.IsNullOrWhiteSpace(f.HostRigctld) ? "localhost" : f.HostRigctld.Trim(),
                PuertoRigctld = f.PuertoRigctld is >= 1 and <= 65535 ? f.PuertoRigctld : 4532,
                IntervaloPollingMs = polling,
                MetodoPtt = ConvertirMetodoPtt(f.MetodoPtt),
                Origen = OrigenPerfil.Migrado,
                FechaCreacion = ahora,
                FechaModificacion = ahora
            };
        }

        bool conocido = Enum.TryParse(f.Modelo, true, out ModeloRadio nativo) && nativo != ModeloRadio.Automatico;
        EquivalenciaModelo? equivalencia = conocido ? EquivalenciasModeloRadio.ObtenerPorNativo(nativo) : null;
        string nombreModelo = equivalencia?.NombreVisible ?? string.Empty;

        return new PerfilRadio
        {
            Nombre = conocido && equivalencia is not null
                ? $"{equivalencia.Fabricante} {nombreModelo} (configuracion anterior)"
                : "Radio (configuracion anterior)",
            Fabricante = equivalencia?.Fabricante ?? string.Empty,
            NombreModelo = nombreModelo,
            IdModeloHamlib = equivalencia?.IdHamlib ?? 0,
            ModeloNativo = conocido ? nativo.ToString() : ModeloRadio.Automatico.ToString(),
            TipoConexion = TipoConexionPerfil.CatNativo,
            Puerto = f.Puerto.Trim(),
            Baudios = f.Baudios > 0 ? f.Baudios : 38400,
            BitsDeDatos = f.BitsDeDatos is 7 or 8 ? f.BitsDeDatos : 8,
            Paridad = ConvertirParidad(f.Paridad),
            BitsDeParada = f.BitsDeParada == 2 ? 2 : 1,
            EstadoDtr = f.DtrEnable ? EstadoLineaSerie.Alta : EstadoLineaSerie.Baja,
            EstadoRts = f.RtsEnable ? EstadoLineaSerie.Alta : EstadoLineaSerie.Baja,
            MetodoPtt = ConvertirMetodoPtt(f.MetodoPtt),
            IntervaloPollingMs = polling,
            Origen = OrigenPerfil.Migrado,
            FechaCreacion = ahora,
            FechaModificacion = ahora
        };
    }

    private static ParidadSerie ConvertirParidad(string texto)
    {
        return texto.Trim().ToUpperInvariant() switch
        {
            "ODD" or "1" => ParidadSerie.Impar,
            "EVEN" or "2" => ParidadSerie.Par,
            "MARK" or "3" => ParidadSerie.Marca,
            "SPACE" or "4" => ParidadSerie.Espacio,
            _ => ParidadSerie.Ninguna
        };
    }

    private static MetodoPttPerfil ConvertirMetodoPtt(string texto)
    {
        return texto.Trim().ToUpperInvariant() switch
        {
            "DTR" => MetodoPttPerfil.Dtr,
            "RTS" => MetodoPttPerfil.Rts,
            "VOX" => MetodoPttPerfil.Vox,
            _ => MetodoPttPerfil.Cat
        };
    }
}
