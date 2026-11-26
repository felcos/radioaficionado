using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>Acceso a la configuracion del modulo de emergencias (el Servicio la guarda en <c>emergencias.json</c>).</summary>
public interface IConfiguracionEmergencias
{
    /// <summary>Configuracion vigente (solo lectura: para cambiarla, copiar con <see cref="Copiar"/> y guardar).</summary>
    ConfiguracionEmergencias Actual { get; }

    /// <summary>Copia profunda editable de la configuracion vigente.</summary>
    /// <returns>Copia.</returns>
    ConfiguracionEmergencias Copiar();

    /// <summary>Normaliza, guarda y hace vigente una configuracion.</summary>
    /// <param name="configuracion">Configuracion nueva.</param>
    /// <returns>Codigos de aviso de lo que se ajusto.</returns>
    IReadOnlyList<string> Guardar(ConfiguracionEmergencias configuracion);
}

/// <summary>Resultado de cargar una definicion de formulario del usuario.</summary>
/// <param name="Cargado">True si se guardo.</param>
/// <param name="CodigoGuardado">Codigo con el que quedo guardada (puede diferir si coincidia con uno de fabrica).</param>
/// <param name="Errores">Errores de la definicion (linea y motivo).</param>
/// <param name="RenombradoDeFabrica">True si el codigo coincidia con uno de fabrica y se guardo como copia propia.</param>
public sealed record ResultadoCargaFormulario(bool Cargado, string? CodigoGuardado, IReadOnlyList<ErrorDefinicion> Errores, bool RenombradoDeFabrica);

/// <summary>
/// Formularios: siembra los de fabrica, carga y adapta los propios (siempre como copia, el original no cambia), valida mensajes y da formato de texto.
/// </summary>
public sealed class ServicioFormularios
{
    private readonly IRepositorioEmergencias _repositorio;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    public ServicioFormularios(IRepositorioEmergencias repositorio)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
    }

    /// <summary>Guarda los formularios de fabrica que falten o tengan una version anterior (idempotente).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de formularios sembrados o actualizados.</returns>
    public async Task<int> SembrarFabricaAsync(CancellationToken ct = default)
    {
        IReadOnlyList<FormularioGuardado> existentes = await _repositorio.ListarFormulariosAsync(ct).ConfigureAwait(false);
        int cambios = 0;
        foreach (DefinicionFormulario definicion in FormulariosDeFabrica.Crear())
        {
            FormularioGuardado? actual = existentes.FirstOrDefault(f => string.Equals(f.Codigo, definicion.Codigo, StringComparison.Ordinal));
            if (actual is not null && actual.DeFabrica && actual.Definicion.Version >= definicion.Version)
            {
                continue;
            }

            if (actual is not null && !actual.DeFabrica)
            {
                continue;
            }

            await _repositorio.GuardarFormularioAsync(new FormularioGuardado
            {
                Id = actual?.Id ?? Guid.NewGuid(),
                Codigo = definicion.Codigo,
                DeFabrica = true,
                Fuente = definicion.Fuente,
                Definicion = definicion
            }, ct).ConfigureAwait(false);
            cambios++;
        }

        return cambios;
    }

    /// <summary>Lista los formularios (de fabrica y propios).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Formularios, los de fabrica primero.</returns>
    public async Task<IReadOnlyList<FormularioGuardado>> ListarAsync(CancellationToken ct = default)
    {
        IReadOnlyList<FormularioGuardado> todos = await _repositorio.ListarFormulariosAsync(ct).ConfigureAwait(false);
        return todos.OrderByDescending(f => f.DeFabrica).ThenBy(f => f.Codigo, StringComparer.Ordinal).ToList();
    }

    /// <summary>Obtiene un formulario.</summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Formulario o nulo.</returns>
    public Task<FormularioGuardado?> ObtenerAsync(string codigo, CancellationToken ct = default) => _repositorio.ObtenerFormularioAsync(codigo, ct);

    /// <summary>Carga la definicion de un formulario. Si se rechaza, no se altera nada; si coincide con un formulario de fabrica, se guarda como copia propia.</summary>
    /// <param name="json">Definicion en JSON.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoCargaFormulario> CargarAsync(string json, CancellationToken ct = default)
    {
        ResultadoDefinicion analisis = ValidadorDefinicionesFormulario.Analizar(json);
        if (!analisis.EsValida || analisis.Definicion is null)
        {
            return new ResultadoCargaFormulario(false, null, analisis.Errores, false);
        }

        DefinicionFormulario definicion = analisis.Definicion;
        FormularioGuardado? existente = await _repositorio.ObtenerFormularioAsync(definicion.Codigo, ct).ConfigureAwait(false);
        bool renombrado = false;
        if (existente is { DeFabrica: true })
        {
            definicion.Codigo = await CodigoCopiaLibreAsync(definicion.Codigo, ct).ConfigureAwait(false);
            existente = null;
            renombrado = true;
        }

        await _repositorio.GuardarFormularioAsync(new FormularioGuardado
        {
            Id = existente?.Id ?? Guid.NewGuid(),
            Codigo = definicion.Codigo,
            DeFabrica = false,
            Fuente = string.IsNullOrWhiteSpace(definicion.Fuente) ? "Definicion propia del usuario." : definicion.Fuente,
            Definicion = definicion
        }, ct).ConfigureAwait(false);
        return new ResultadoCargaFormulario(true, definicion.Codigo, [], renombrado);
    }

    /// <summary>Crea una copia propia editable de un formulario (el original no cambia).</summary>
    /// <param name="codigo">Codigo del formulario original.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>La copia guardada.</returns>
    public async Task<FormularioGuardado> AdaptarAsync(string codigo, CancellationToken ct = default)
    {
        FormularioGuardado original = await _repositorio.ObtenerFormularioAsync(codigo, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Formulario no encontrado.");
        ResultadoDefinicion copia = ValidadorDefinicionesFormulario.Analizar(ValidadorDefinicionesFormulario.Serializar(original.Definicion));
        DefinicionFormulario definicion = copia.Definicion ?? throw new ErrorEmergenciasException("definicion_invalida", "La definicion original no se puede copiar.");
        definicion.Codigo = await CodigoCopiaLibreAsync(original.Codigo, ct).ConfigureAwait(false);
        FormularioGuardado nuevo = new()
        {
            Codigo = definicion.Codigo,
            DeFabrica = false,
            Fuente = "Copia propia de " + original.Codigo + ". " + original.Fuente,
            Definicion = definicion
        };
        await _repositorio.GuardarFormularioAsync(nuevo, ct).ConfigureAwait(false);
        return nuevo;
    }

    /// <summary>Borra un formulario propio (los de fabrica no se pueden borrar).</summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si se borro.</returns>
    public Task<bool> EliminarPropioAsync(string codigo, CancellationToken ct = default) => _repositorio.EliminarFormularioPropioAsync(codigo, ct);

    /// <summary>Da formato de texto plano a un mensaje con las etiquetas del idioma pedido (con respaldo a espanol y a la primera disponible).</summary>
    /// <param name="definicion">Definicion.</param>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="idioma">Idioma.</param>
    /// <returns>Texto.</returns>
    public static string Formatear(DefinicionFormulario definicion, MensajeEmergencia mensaje, string idioma)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        ArgumentNullException.ThrowIfNull(mensaje);
        StringBuilder texto = new();
        if (mensaje.Ejercicio)
        {
            texto.AppendLine(idioma.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "*** EXERCISE - NOT A REAL EMERGENCY ***" : "*** EJERCICIO - NO ES UNA EMERGENCIA REAL ***");
        }

        texto.Append(Etiqueta(definicion.Titulo, idioma, definicion.Codigo)).Append(" #").Append(mensaje.Numero).AppendLine();
        foreach (CampoFormulario campo in definicion.Campos)
        {
            if (!mensaje.Campos.TryGetValue(campo.Id, out string? valor) || string.IsNullOrWhiteSpace(valor))
            {
                continue;
            }

            texto.Append(Etiqueta(campo.Etiqueta, idioma, campo.Id)).Append(": ").AppendLine(ValorLegible(campo, valor, idioma));
        }

        return texto.ToString().TrimEnd();
    }

    /// <summary>Texto de un conjunto por idiomas con respaldo.</summary>
    /// <param name="textos">Textos por idioma.</param>
    /// <param name="idioma">Idioma pedido.</param>
    /// <param name="respaldo">Texto si no hay ninguno.</param>
    /// <returns>Texto.</returns>
    public static string Etiqueta(IReadOnlyDictionary<string, string> textos, string idioma, string respaldo)
    {
        ArgumentNullException.ThrowIfNull(textos);
        string corto = (idioma ?? "es").Split('-')[0];
        if (textos.TryGetValue(idioma ?? "es", out string? exacto) && exacto.Length > 0)
        {
            return exacto;
        }

        if (textos.TryGetValue(corto, out string? porCorto) && porCorto.Length > 0)
        {
            return porCorto;
        }

        if (textos.TryGetValue("es", out string? es) && es.Length > 0)
        {
            return es;
        }

        return textos.Values.FirstOrDefault(v => v.Length > 0) ?? respaldo;
    }

    private static string ValorLegible(CampoFormulario campo, string valor, string idioma)
    {
        if (campo.Tipo == TipoCampoFormulario.Seleccion)
        {
            OpcionCampo? opcion = campo.Opciones.FirstOrDefault(o => string.Equals(o.Valor, valor, StringComparison.Ordinal));
            return opcion is null ? valor : Etiqueta(opcion.Etiqueta, idioma, valor);
        }

        if (campo.Tipo == TipoCampoFormulario.Casilla)
        {
            bool si = string.Equals(valor, "true", StringComparison.Ordinal);
            bool ingles = idioma.StartsWith("en", StringComparison.OrdinalIgnoreCase);
            return si ? (ingles ? "yes" : "si") : "no";
        }

        return valor.Trim();
    }

    /// <summary>Cuenta palabras de un texto (separadas por espacios en blanco).</summary>
    /// <param name="texto">Texto.</param>
    /// <returns>Numero de palabras.</returns>
    public static int ContarPalabras(string texto)
    {
        return string.IsNullOrWhiteSpace(texto) ? 0 : texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private async Task<string> CodigoCopiaLibreAsync(string basico, CancellationToken ct)
    {
        string raiz = basico.EndsWith("-P", StringComparison.Ordinal) ? basico : basico + "-P";
        string candidato = raiz.Length > 32 ? raiz[^32..] : raiz;
        int n = 2;
        while (await _repositorio.ObtenerFormularioAsync(candidato, ct).ConfigureAwait(false) is not null)
        {
            string sufijo = n.ToString(CultureInfo.InvariantCulture);
            string cuerpo = raiz.Length + sufijo.Length > 32 ? raiz[..(32 - sufijo.Length)] : raiz;
            candidato = cuerpo + sufijo;
            n++;
        }

        return candidato;
    }
}
