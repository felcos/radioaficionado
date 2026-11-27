using System.Globalization;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>Error del modulo de emergencias con un codigo estable para la API y la interfaz.</summary>
public sealed class ErrorEmergenciasException : Exception
{
    /// <summary>Crea el error.</summary>
    /// <param name="codigo">Codigo estable (por ejemplo <c>campos_obligatorios</c>).</param>
    /// <param name="mensaje">Texto tecnico (sin contenido de mensajes ni PIN).</param>
    /// <param name="detalle">Dato adicional (campos, canal...).</param>
    public ErrorEmergenciasException(string codigo, string mensaje, string? detalle = null)
        : base(mensaje)
    {
        Codigo = codigo;
        Detalle = detalle;
    }

    /// <summary>Codigo estable.</summary>
    public string Codigo { get; }

    /// <summary>Dato adicional.</summary>
    public string? Detalle { get; }
}

/// <summary>Problema de una definicion de formulario, con la linea y el motivo.</summary>
/// <param name="Linea">Linea del texto (1 a n); 0 si no se pudo situar.</param>
/// <param name="Campo">Campo o ruta afectada (puede estar vacio).</param>
/// <param name="Codigo">Codigo estable del motivo (<c>campo_desconocido</c>, <c>id_duplicado</c>...).</param>
/// <param name="Motivo">Explicacion para el usuario en espanol (la interfaz traduce por codigo).</param>
public sealed record ErrorDefinicion(int Linea, string Campo, string Codigo, string Motivo);

/// <summary>Resultado de analizar una definicion.</summary>
/// <param name="Definicion">Definicion valida, o nula si hubo errores.</param>
/// <param name="Errores">Errores (vacia si es valida).</param>
public sealed record ResultadoDefinicion(DefinicionFormulario? Definicion, IReadOnlyList<ErrorDefinicion> Errores)
{
    /// <summary>True si la definicion es valida.</summary>
    public bool EsValida => Definicion is not null && Errores.Count == 0;
}

/// <summary>
/// Analiza y valida definiciones de formulario escritas en JSON. Las definiciones son datos: el analizador solo reconoce una lista cerrada de propiedades y
/// de tipos de campo, rechaza todo lo demas con la linea y el motivo, no usa expresiones regulares ni evaluacion de ningun tipo y limita el tamano.
/// </summary>
public static class ValidadorDefinicionesFormulario
{
    /// <summary>Tamano maximo de una definicion en bytes.</summary>
    public const int TamanoMaximoBytes = 256 * 1024;

    /// <summary>Numero maximo de campos.</summary>
    public const int MaximoCampos = 200;

    private static readonly HashSet<string> _propiedadesFormulario = new(StringComparer.Ordinal) { "codigo", "version", "titulo", "descripcion", "fuente", "campos" };
    private static readonly HashSet<string> _propiedadesCampo = new(StringComparer.Ordinal)
    {
        "id", "tipo", "etiqueta", "ayuda", "obligatorio", "opciones", "longitudMaxima", "minimo", "maximo", "predeterminado", "grupo"
    };

    private static readonly HashSet<string> _propiedadesOpcion = new(StringComparer.Ordinal) { "valor", "etiqueta" };

    /// <summary>Analiza el texto JSON de una definicion.</summary>
    /// <param name="texto">Texto JSON.</param>
    /// <returns>Definicion y errores.</returns>
    public static ResultadoDefinicion Analizar(string? texto)
    {
        List<ErrorDefinicion> errores = new();
        if (string.IsNullOrWhiteSpace(texto))
        {
            errores.Add(new ErrorDefinicion(0, string.Empty, "json_invalido", "La definicion esta vacia."));
            return new ResultadoDefinicion(null, errores);
        }

        if (Encoding.UTF8.GetByteCount(texto) > TamanoMaximoBytes)
        {
            errores.Add(new ErrorDefinicion(0, string.Empty, "demasiado_grande", $"La definicion supera el maximo de {TamanoMaximoBytes} bytes."));
            return new ResultadoDefinicion(null, errores);
        }

        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(texto, new JsonDocumentOptions { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
        }
        catch (JsonException ex)
        {
            errores.Add(new ErrorDefinicion((int)(ex.LineNumber ?? -1) + 1, ex.Path ?? string.Empty, "json_invalido", "El JSON no es valido en esa linea."));
            return new ResultadoDefinicion(null, errores);
        }

        using (documento)
        {
            JsonElement raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                errores.Add(new ErrorDefinicion(1, string.Empty, "json_invalido", "La definicion debe ser un objeto JSON."));
                return new ResultadoDefinicion(null, errores);
            }

            DefinicionFormulario definicion = new();
            ComprobarPropiedades(raiz, _propiedadesFormulario, texto, string.Empty, errores);

            definicion.Codigo = LeerTexto(raiz, "codigo", texto, errores) ?? string.Empty;
            if (!CodigoValido(definicion.Codigo))
            {
                errores.Add(new ErrorDefinicion(Linea(texto, "codigo"), "codigo", "codigo_invalido", "El codigo debe tener de 1 a 32 caracteres: letras, digitos, punto, guion o guion bajo."));
            }

            if (raiz.TryGetProperty("version", out JsonElement version))
            {
                if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int v) || v < 1 || v > 1000)
                {
                    errores.Add(new ErrorDefinicion(Linea(texto, "version"), "version", "version_invalida", "La version debe ser un entero entre 1 y 1000."));
                }
                else
                {
                    definicion.Version = v;
                }
            }

            definicion.Titulo = LeerPorIdioma(raiz, "titulo", texto, errores, obligatorio: true, maximo: 200);
            definicion.Descripcion = LeerPorIdioma(raiz, "descripcion", texto, errores, obligatorio: false, maximo: 1000);
            definicion.Fuente = LeerTexto(raiz, "fuente", texto, errores) ?? string.Empty;
            if (definicion.Fuente.Length > 1000)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, "fuente"), "fuente", "texto_demasiado_largo", "La fuente no puede superar 1000 caracteres."));
            }

            LeerCampos(raiz, texto, definicion, errores);
            return errores.Count == 0 ? new ResultadoDefinicion(definicion, errores) : new ResultadoDefinicion(null, errores);
        }
    }

    /// <summary>Serializa una definicion al JSON canonico que acepta <see cref="Analizar"/>.</summary>
    /// <param name="definicion">Definicion.</param>
    /// <returns>Texto JSON con sangria.</returns>
    public static string Serializar(DefinicionFormulario definicion)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        using MemoryStream flujo = new();
        using (Utf8JsonWriter escritor = new(flujo, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            escritor.WriteStartObject();
            escritor.WriteString("codigo", definicion.Codigo);
            escritor.WriteNumber("version", definicion.Version);
            EscribirPorIdioma(escritor, "titulo", definicion.Titulo);
            if (definicion.Descripcion.Count > 0)
            {
                EscribirPorIdioma(escritor, "descripcion", definicion.Descripcion);
            }

            escritor.WriteString("fuente", definicion.Fuente);
            escritor.WriteStartArray("campos");
            foreach (CampoFormulario campo in definicion.Campos)
            {
                escritor.WriteStartObject();
                escritor.WriteString("id", campo.Id);
                escritor.WriteString("tipo", NombreTipo(campo.Tipo));
                EscribirPorIdioma(escritor, "etiqueta", campo.Etiqueta);
                if (campo.Ayuda.Count > 0)
                {
                    EscribirPorIdioma(escritor, "ayuda", campo.Ayuda);
                }

                if (campo.Obligatorio)
                {
                    escritor.WriteBoolean("obligatorio", true);
                }

                if (campo.Opciones.Count > 0)
                {
                    escritor.WriteStartArray("opciones");
                    foreach (OpcionCampo opcion in campo.Opciones)
                    {
                        escritor.WriteStartObject();
                        escritor.WriteString("valor", opcion.Valor);
                        EscribirPorIdioma(escritor, "etiqueta", opcion.Etiqueta);
                        escritor.WriteEndObject();
                    }

                    escritor.WriteEndArray();
                }

                if (campo.LongitudMaxima is int longitud)
                {
                    escritor.WriteNumber("longitudMaxima", longitud);
                }

                if (campo.Minimo is double minimo)
                {
                    escritor.WriteNumber("minimo", minimo);
                }

                if (campo.Maximo is double maximo)
                {
                    escritor.WriteNumber("maximo", maximo);
                }

                // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
                if (!string.IsNullOrEmpty(campo.Predeterminado))
                {
                    escritor.WriteString("predeterminado", campo.Predeterminado);
                }

                // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
                if (!string.IsNullOrEmpty(campo.Grupo))
                {
                    escritor.WriteString("grupo", campo.Grupo);
                }

                escritor.WriteEndObject();
            }

            escritor.WriteEndArray();
            escritor.WriteEndObject();
        }

        return Encoding.UTF8.GetString(flujo.ToArray());
    }

    /// <summary>Nombre en JSON de un tipo de campo.</summary>
    /// <param name="tipo">Tipo.</param>
    /// <returns>Nombre en camelCase.</returns>
    public static string NombreTipo(TipoCampoFormulario tipo) => tipo switch
    {
        TipoCampoFormulario.Texto => "texto",
        TipoCampoFormulario.TextoLargo => "textoLargo",
        TipoCampoFormulario.Numero => "numero",
        TipoCampoFormulario.Fecha => "fecha",
        TipoCampoFormulario.Hora => "hora",
        TipoCampoFormulario.FechaHora => "fechaHora",
        TipoCampoFormulario.Seleccion => "seleccion",
        TipoCampoFormulario.Casilla => "casilla",
        TipoCampoFormulario.Indicativo => "indicativo",
        TipoCampoFormulario.Telefono => "telefono",
        _ => "texto"
    };

    private static bool TryTipo(string nombre, out TipoCampoFormulario tipo)
    {
        foreach (TipoCampoFormulario candidato in Enum.GetValues<TipoCampoFormulario>())
        {
            if (string.Equals(NombreTipo(candidato), nombre, StringComparison.Ordinal))
            {
                tipo = candidato;
                return true;
            }
        }

        tipo = TipoCampoFormulario.Texto;
        return false;
    }

    private static bool CodigoValido(string codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length > 32)
        {
            return false;
        }

        foreach (char c in codigo)
        {
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IdCampoValido(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 40 || id[0] is not (>= 'a' and <= 'z'))
        {
            return false;
        }

        foreach (char c in id)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IdiomaValido(string idioma)
    {
        if (idioma.Length is < 2 or > 8)
        {
            return false;
        }

        foreach (char c in idioma)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static void LeerCampos(JsonElement raiz, string texto, DefinicionFormulario definicion, List<ErrorDefinicion> errores)
    {
        if (!raiz.TryGetProperty("campos", out JsonElement campos) || campos.ValueKind != JsonValueKind.Array || campos.GetArrayLength() == 0)
        {
            errores.Add(new ErrorDefinicion(Linea(texto, "campos"), "campos", "sin_campos", "El formulario necesita al menos un campo en la lista \"campos\"."));
            return;
        }

        if (campos.GetArrayLength() > MaximoCampos)
        {
            errores.Add(new ErrorDefinicion(Linea(texto, "campos"), "campos", "demasiados_campos", $"El formulario no puede tener mas de {MaximoCampos} campos."));
            return;
        }

        HashSet<string> vistos = new(StringComparer.Ordinal);
        int indice = 0;
        foreach (JsonElement elemento in campos.EnumerateArray())
        {
            string ruta = $"campos[{indice++}]";
            if (elemento.ValueKind != JsonValueKind.Object)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, "campos"), ruta, "json_invalido", "Cada campo debe ser un objeto."));
                continue;
            }

            ComprobarPropiedades(elemento, _propiedadesCampo, texto, ruta, errores);
            CampoFormulario campo = new();
            string id = LeerTexto(elemento, "id", texto, errores) ?? string.Empty;
            campo.Id = id;
            if (!IdCampoValido(id))
            {
                errores.Add(new ErrorDefinicion(Linea(texto, id.Length > 0 ? id : "id"), ruta + ".id", "id_invalido", "El id del campo debe empezar por letra minuscula y usar solo letras, digitos y guion bajo (maximo 40)."));
            }
            else if (!vistos.Add(id))
            {
                errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".id", "id_duplicado", $"El id \"{id}\" esta repetido."));
            }

            string? nombreTipo = LeerTexto(elemento, "tipo", texto, errores);
            if (nombreTipo is null || !TryTipo(nombreTipo, out TipoCampoFormulario tipo))
            {
                errores.Add(new ErrorDefinicion(Linea(texto, nombreTipo ?? "tipo"), ruta + ".tipo", "tipo_desconocido", $"Tipo de campo desconocido: \"{nombreTipo}\"."));
                tipo = TipoCampoFormulario.Texto;
            }

            campo.Tipo = tipo;
            campo.Etiqueta = LeerPorIdioma(elemento, "etiqueta", texto, errores, obligatorio: true, maximo: 200, ruta: ruta, lineaClave: id);
            campo.Ayuda = LeerPorIdioma(elemento, "ayuda", texto, errores, obligatorio: false, maximo: 500, ruta: ruta, lineaClave: id);
            if (elemento.TryGetProperty("obligatorio", out JsonElement obligatorio))
            {
                if (obligatorio.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    campo.Obligatorio = obligatorio.GetBoolean();
                }
                else
                {
                    errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".obligatorio", "tipo_invalido", "\"obligatorio\" debe ser true o false."));
                }
            }

            LeerNumeros(elemento, texto, campo, errores, ruta, id);
            LeerOpciones(elemento, texto, campo, errores, ruta, id);
            campo.Predeterminado = LeerTexto(elemento, "predeterminado", texto, errores);
            campo.Grupo = LeerTexto(elemento, "grupo", texto, errores);
            if (campo.Grupo is { Length: > 60 })
            {
                errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".grupo", "texto_demasiado_largo", "El grupo no puede superar 60 caracteres."));
            }

            definicion.Campos.Add(campo);
        }
    }

    private static void LeerNumeros(JsonElement elemento, string texto, CampoFormulario campo, List<ErrorDefinicion> errores, string ruta, string id)
    {
        if (elemento.TryGetProperty("longitudMaxima", out JsonElement longitud))
        {
            if (longitud.ValueKind != JsonValueKind.Number || !longitud.TryGetInt32(out int l) || l < 1 || l > 10000)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".longitudMaxima", "longitud_invalida", "La longitud maxima debe ser un entero entre 1 y 10000."));
            }
            else
            {
                campo.LongitudMaxima = l;
            }
        }

        double? minimo = LeerNumero(elemento, "minimo", texto, errores, ruta, id);
        double? maximo = LeerNumero(elemento, "maximo", texto, errores, ruta, id);
        campo.Minimo = minimo;
        campo.Maximo = maximo;
        if (minimo is not null && maximo is not null && minimo > maximo)
        {
            errores.Add(new ErrorDefinicion(Linea(texto, id), ruta, "rango_invalido", "El minimo no puede ser mayor que el maximo."));
        }

        if ((minimo is not null || maximo is not null) && campo.Tipo != TipoCampoFormulario.Numero)
        {
            errores.Add(new ErrorDefinicion(Linea(texto, id), ruta, "rango_invalido", "Solo los campos de tipo numero admiten minimo y maximo."));
        }
    }

    private static double? LeerNumero(JsonElement elemento, string nombre, string texto, List<ErrorDefinicion> errores, string ruta, string id)
    {
        if (!elemento.TryGetProperty(nombre, out JsonElement valor))
        {
            return null;
        }

        if (valor.ValueKind == JsonValueKind.Number && valor.TryGetDouble(out double d) && double.IsFinite(d))
        {
            return d;
        }

        errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + "." + nombre, "tipo_invalido", $"\"{nombre}\" debe ser un numero."));
        return null;
    }

    private static void LeerOpciones(JsonElement elemento, string texto, CampoFormulario campo, List<ErrorDefinicion> errores, string ruta, string id)
    {
        bool tiene = elemento.TryGetProperty("opciones", out JsonElement opciones);
        if (campo.Tipo != TipoCampoFormulario.Seleccion)
        {
            if (tiene)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".opciones", "tipo_con_opciones", "Solo los campos de tipo seleccion tienen opciones."));
            }

            return;
        }

        if (!tiene || opciones.ValueKind != JsonValueKind.Array || opciones.GetArrayLength() < 2)
        {
            errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".opciones", "opciones_obligatorias", "Un campo de seleccion necesita al menos dos opciones."));
            return;
        }

        if (opciones.GetArrayLength() > 100)
        {
            errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".opciones", "demasiados_campos", "Un campo de seleccion no puede tener mas de 100 opciones."));
            return;
        }

        HashSet<string> valores = new(StringComparer.Ordinal);
        foreach (JsonElement o in opciones.EnumerateArray())
        {
            if (o.ValueKind != JsonValueKind.Object)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".opciones", "json_invalido", "Cada opcion debe ser un objeto con valor y etiqueta."));
                continue;
            }

            ComprobarPropiedades(o, _propiedadesOpcion, texto, ruta + ".opciones", errores);
            string valor = LeerTexto(o, "valor", texto, errores) ?? string.Empty;
            if (valor.Length is 0 or > 80)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, id), ruta + ".opciones", "opcion_invalida", "El valor de una opcion debe tener de 1 a 80 caracteres."));
            }
            else if (!valores.Add(valor))
            {
                errores.Add(new ErrorDefinicion(Linea(texto, valor), ruta + ".opciones", "opcion_duplicada", $"La opcion \"{valor}\" esta repetida."));
            }

            campo.Opciones.Add(new OpcionCampo
            {
                Valor = valor,
                Etiqueta = LeerPorIdioma(o, "etiqueta", texto, errores, obligatorio: true, maximo: 200, ruta: ruta + ".opciones", lineaClave: valor)
            });
        }
    }

    private static void ComprobarPropiedades(JsonElement objeto, HashSet<string> permitidas, string texto, string ruta, List<ErrorDefinicion> errores)
    {
        foreach (JsonProperty propiedad in objeto.EnumerateObject())
        {
            if (!permitidas.Contains(propiedad.Name))
            {
                errores.Add(new ErrorDefinicion(Linea(texto, propiedad.Name), (ruta.Length > 0 ? ruta + "." : string.Empty) + propiedad.Name, "campo_desconocido", $"Propiedad desconocida: \"{propiedad.Name}\"."));
            }
        }
    }

    private static string? LeerTexto(JsonElement objeto, string nombre, string texto, List<ErrorDefinicion> errores)
    {
        if (!objeto.TryGetProperty(nombre, out JsonElement valor))
        {
            return null;
        }

        if (valor.ValueKind == JsonValueKind.String)
        {
            return valor.GetString();
        }

        errores.Add(new ErrorDefinicion(Linea(texto, nombre), nombre, "tipo_invalido", $"\"{nombre}\" debe ser un texto."));
        return null;
    }

    private static Dictionary<string, string> LeerPorIdioma(JsonElement objeto, string nombre, string texto, List<ErrorDefinicion> errores, bool obligatorio, int maximo, string ruta = "", string? lineaClave = null)
    {
        Dictionary<string, string> resultado = new(StringComparer.Ordinal);
        string rutaCompleta = (ruta.Length > 0 ? ruta + "." : string.Empty) + nombre;
        if (!objeto.TryGetProperty(nombre, out JsonElement valor))
        {
            if (obligatorio)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, lineaClave ?? nombre), rutaCompleta, "etiqueta_obligatoria", $"Falta \"{nombre}\" (texto por idioma, al menos uno)."));
            }

            return resultado;
        }

        if (valor.ValueKind != JsonValueKind.Object)
        {
            errores.Add(new ErrorDefinicion(Linea(texto, nombre), rutaCompleta, "tipo_invalido", $"\"{nombre}\" debe ser un objeto con un texto por idioma."));
            return resultado;
        }

        foreach (JsonProperty p in valor.EnumerateObject())
        {
            if (!IdiomaValido(p.Name))
            {
                errores.Add(new ErrorDefinicion(Linea(texto, p.Name), rutaCompleta, "idioma_invalido", $"Codigo de idioma no valido: \"{p.Name}\"."));
                continue;
            }

            if (p.Value.ValueKind != JsonValueKind.String)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, p.Name), rutaCompleta, "tipo_invalido", $"El texto de \"{p.Name}\" debe ser una cadena."));
                continue;
            }

            string contenido = p.Value.GetString() ?? string.Empty;
            if (contenido.Length > maximo)
            {
                errores.Add(new ErrorDefinicion(Linea(texto, p.Name), rutaCompleta, "texto_demasiado_largo", $"El texto de \"{p.Name}\" supera {maximo} caracteres."));
                continue;
            }

            resultado[p.Name] = contenido;
        }

        if (obligatorio && resultado.Count == 0 && !errores.Any(e => e.Campo == rutaCompleta))
        {
            errores.Add(new ErrorDefinicion(Linea(texto, lineaClave ?? nombre), rutaCompleta, "etiqueta_obligatoria", $"\"{nombre}\" necesita un texto en al menos un idioma."));
        }

        return resultado;
    }

    private static void EscribirPorIdioma(Utf8JsonWriter escritor, string nombre, Dictionary<string, string> valores)
    {
        escritor.WriteStartObject(nombre);
        foreach (KeyValuePair<string, string> par in valores)
        {
            escritor.WriteString(par.Key, par.Value);
        }

        escritor.WriteEndObject();
    }

    /// <summary>Busca la linea (1 a n) de la primera aparicion de un texto entre comillas; 0 si no aparece.</summary>
    private static int Linea(string texto, string fragmento)
    {
        int indice = texto.IndexOf("\"" + fragmento + "\"", StringComparison.Ordinal);
        if (indice < 0)
        {
            return 0;
        }

        int linea = 1;
        for (int i = 0; i < indice; i++)
        {
            if (texto[i] == '\n')
            {
                linea++;
            }
        }

        return linea;
    }
}

/// <summary>Error de un campo al validar un mensaje.</summary>
/// <param name="CampoId">Identificador del campo.</param>
/// <param name="Codigo">Codigo estable (<c>obligatorio</c>, <c>formato_numero</c>...).</param>
public sealed record ErrorCampoMensaje(string CampoId, string Codigo);

/// <summary>Valida los valores de un mensaje contra la definicion de su formulario (sin expresiones regulares de usuario).</summary>
public static class ValidadorMensajeEmergencia
{
    /// <summary>Tamano maximo del contenido de un mensaje en caracteres (todos los campos).</summary>
    public const int ContenidoMaximo = 200_000;

    /// <summary>Valida los campos.</summary>
    /// <param name="definicion">Definicion del formulario.</param>
    /// <param name="valores">Valores por identificador de campo.</param>
    /// <param name="completo">True para exigir obligatorios y formatos (listo para enviar); false para un borrador (solo descarta lo imposible).</param>
    /// <returns>Errores (vacia si es valido).</returns>
    public static IReadOnlyList<ErrorCampoMensaje> Validar(DefinicionFormulario definicion, IReadOnlyDictionary<string, string> valores, bool completo)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        ArgumentNullException.ThrowIfNull(valores);
        List<ErrorCampoMensaje> errores = new();
        HashSet<string> conocidos = definicion.Campos.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string clave in valores.Keys)
        {
            if (!conocidos.Contains(clave))
            {
                errores.Add(new ErrorCampoMensaje(clave, "campo_desconocido"));
            }
        }

        long total = valores.Values.Sum(v => (long)(v?.Length ?? 0));
        if (total > ContenidoMaximo)
        {
            errores.Add(new ErrorCampoMensaje(string.Empty, "demasiado_largo"));
        }

        foreach (CampoFormulario campo in definicion.Campos)
        {
            valores.TryGetValue(campo.Id, out string? valor);
            valor = valor?.Trim() ?? string.Empty;
            if (campo.LongitudMaxima is int max && valor.Length > max)
            {
                errores.Add(new ErrorCampoMensaje(campo.Id, "demasiado_largo"));
                continue;
            }

            if (!completo)
            {
                continue;
            }

            if (valor.Length == 0)
            {
                if (campo.Obligatorio)
                {
                    errores.Add(new ErrorCampoMensaje(campo.Id, "obligatorio"));
                }

                continue;
            }

            string? codigo = ComprobarFormato(campo, valor);
            if (codigo is not null)
            {
                errores.Add(new ErrorCampoMensaje(campo.Id, codigo));
            }
        }

        return errores;
    }

    private static string? ComprobarFormato(CampoFormulario campo, string valor)
    {
        switch (campo.Tipo)
        {
            case TipoCampoFormulario.Numero:
                if (!double.TryParse(valor, NumberStyles.Float, CultureInfo.InvariantCulture, out double numero) || !double.IsFinite(numero))
                {
                    return "formato_numero";
                }

                return (campo.Minimo is double min && numero < min) || (campo.Maximo is double max && numero > max) ? "fuera_de_rango" : null;
            case TipoCampoFormulario.Fecha:
                return DateOnly.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "formato_fecha";
            case TipoCampoFormulario.Hora:
                return TimeOnly.TryParseExact(valor, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "formato_hora";
            case TipoCampoFormulario.FechaHora:
                return DateTime.TryParseExact(valor, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "formato_fechahora";
            case TipoCampoFormulario.Seleccion:
                return campo.Opciones.Any(o => string.Equals(o.Valor, valor, StringComparison.Ordinal)) ? null : "opcion_invalida";
            case TipoCampoFormulario.Casilla:
                return valor is "true" or "false" ? null : "formato_casilla";
            case TipoCampoFormulario.Indicativo:
                return EsIndicativo(valor) ? null : "formato_indicativo";
            case TipoCampoFormulario.Telefono:
                return valor.Length <= 30 && valor.All(c => char.IsAsciiDigit(c) || c is ' ' or '+' or '-' or '(' or ')') && valor.Any(char.IsAsciiDigit) ? null : "formato_telefono";
            default:
                return null;
        }
    }

    /// <summary>Comprobacion laxa de indicativo: 3 a 12 caracteres alfanumericos con al menos un digito y una letra (admite barra y guion de variante).</summary>
    /// <param name="valor">Texto.</param>
    /// <returns>True si lo parece.</returns>
    public static bool EsIndicativo(string valor)
    {
        if (string.IsNullOrWhiteSpace(valor) || valor.Length is < 3 or > 14)
        {
            return false;
        }

        bool digito = false;
        bool letra = false;
        foreach (char c in valor)
        {
            if (char.IsAsciiDigit(c))
            {
                digito = true;
            }
            else if (char.IsAsciiLetter(c))
            {
                letra = true;
            }
            else if (c is not ('/' or '-'))
            {
                return false;
            }
        }

        return digito && letra;
    }
}
