using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Entorno;
using RadioAficionado.PruebasHardware.Modelo;

namespace RadioAficionado.PruebasHardware.Pruebas;

/// <summary>Funcion que ejecuta una prueba y devuelve su resultado parcial.</summary>
/// <param name="ctx">Contexto.</param>
/// <param name="definicion">Prueba.</param>
/// <param name="ct">Token de cancelacion.</param>
/// <returns>Resultado parcial.</returns>
public delegate Task<ParcialPrueba> Ejecutor(ContextoPruebas ctx, DefinicionPrueba definicion, CancellationToken ct);

/// <summary>El usuario interrumpio la ejecucion (fin de entrada o cancelacion): se guardan los resultados obtenidos.</summary>
public sealed class InterrupcionUsuarioException : Exception
{
    /// <summary>Crea la excepcion.</summary>
    public InterrupcionUsuarioException()
        : base("Interrumpido por el usuario.")
    {
    }
}

/// <summary>Registro de ejecutores por identificador de prueba. Las pruebas sin ejecutor propio se resuelven preguntando al usuario.</summary>
public sealed class RegistroEjecutores
{
    private readonly Dictionary<string, Ejecutor> _porId = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registra un ejecutor.</summary>
    /// <param name="id">Identificador de prueba.</param>
    /// <param name="ejecutor">Ejecutor.</param>
    public void Registrar(string id, Ejecutor ejecutor) => _porId[id] = ejecutor;

    /// <summary>Busca el ejecutor de una prueba.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>El ejecutor o null.</returns>
    public Ejecutor? Obtener(string id) => _porId.TryGetValue(id, out Ejecutor? e) ? e : null;

    /// <summary>Crea el registro con todos los ejecutores de la herramienta.</summary>
    /// <returns>Registro completo.</returns>
    public static RegistroEjecutores PorDefecto()
    {
        RegistroEjecutores r = new();
        PruebasEntorno.Registrar(r);
        PruebasRig.Registrar(r);
        PruebasPtt.Registrar(r);
        PruebasSdr.Registrar(r);
        PruebasMovilYE2E.Registrar(r);
        PruebasTnc.Registrar(r);
        r.Registrar(PruebaLarga.Id, (c, _, t) => PruebaLarga.EjecutarAsync(c, t));
        return r;
    }
}

/// <summary>Comprobaciones manuales: la herramienta muestra la accion y el resultado esperado y pregunta que se vio.</summary>
public static class PruebaManual
{
    /// <summary>Ejecuta una prueba manual.</summary>
    /// <param name="ctx">Contexto.</param>
    /// <param name="def">Prueba.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado parcial.</returns>
    public static Task<ParcialPrueba> EjecutarAsync(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string titulo = ctx.Traductor.Idioma == "en" ? def.TituloEn : def.Titulo;
        ctx.Interactor.Mostrar(ctx.T("manual.cabecera", def.Id, titulo));
        ctx.Interactor.Mostrar(ctx.T("manual.accion", def.Accion));
        ctx.Interactor.Mostrar(ctx.T("manual.esperado", def.Esperado));

        string? texto = ctx.Interactor.Preguntar(ctx.T("manual.pregunta"), TipoPregunta.Comprobacion);
        RespuestaManual respuesta = InterpreteRespuestas.Interpretar(texto);
        if (respuesta == RespuestaManual.Interrumpido)
        {
            throw new InterrupcionUsuarioException();
        }

        if (respuesta == RespuestaManual.Omitir)
        {
            string? nota = ctx.Interactor.Preguntar(ctx.T("manual.nota"), TipoPregunta.Libre);
            return Task.FromResult(ParcialPrueba.NoProbada(string.IsNullOrWhiteSpace(nota) ? ctx.T("manual.omitida") : ctx.T("manual.omitida_nota", nota.Trim())));
        }

        string? comentario = ctx.Interactor.Preguntar(ctx.T("manual.nota"), TipoPregunta.Libre);
        string? notaFinal = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
        return Task.FromResult(respuesta == RespuestaManual.Si
            ? ParcialPrueba.Superada(nota: notaFinal)
            : ParcialPrueba.Fallada(notaFinal ?? ctx.T("manual.no_cumple")));
    }
}

/// <summary>Ejecutores de las pruebas de entorno (HW-ENT).</summary>
public static class PruebasEntorno
{
    /// <summary>Registra los ejecutores.</summary>
    /// <param name="r">Registro.</param>
    public static void Registrar(RegistroEjecutores r)
    {
        foreach (string id in new[] { "HW-ENT-01", "HW-ENT-02", "HW-ENT-03", "HW-ENT-04", "HW-ENT-05" })
        {
            r.Registrar(id, EjecutarAsync);
        }
    }

    private static async Task<ParcialPrueba> EjecutarAsync(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        IReadOnlyList<ElementoEntorno> elementos = await ctx.VerificadorEntorno.VerificarAsync(ct).ConfigureAwait(false);
        ElementoEntorno? e = elementos.FirstOrDefault(x => x.Id == def.Id);
        if (e is null)
        {
            return ParcialPrueba.NoProbada(ctx.T("ent.no_verificado"));
        }

        string nota = string.IsNullOrWhiteSpace(e.ComoInstalar) ? e.Detalle : e.Detalle + " | " + e.ComoInstalar;
        return e.Estado switch
        {
            EstadoElemento.Presente => ParcialPrueba.Superada(nota: e.Detalle),
            EstadoElemento.Simulado => ParcialPrueba.Superada(nota: e.Detalle),
            _ => ParcialPrueba.NoProbada(nota)
        };
    }
}

/// <summary>Utilidades comunes de los ejecutores.</summary>
internal static class Apoyo
{
    /// <summary>Obtiene la radio o el resultado "no probada" con el motivo.</summary>
    /// <param name="ctx">Contexto.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Radio o resultado de no probada.</returns>
    public static async Task<(IControlRig? Rig, ParcialPrueba? NoProbada)> RigAsync(ContextoPruebas ctx, CancellationToken ct)
    {
        Disponibilidad<IControlRig> d = await ctx.Dispositivos.ObtenerRigAsync(ct).ConfigureAwait(false);
        return d.Disponible ? (d.Dispositivo, null) : (null, ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.rig_no_generico")));
    }

    /// <summary>Ajustes comunes (modelo de radio y fabricante del adaptador si se indico).</summary>
    /// <param name="ctx">Contexto.</param>
    /// <param name="rig">Radio.</param>
    /// <returns>Ajustes no secretos.</returns>
    public static Dictionary<string, string> Ajustes(ContextoPruebas ctx, IControlRig? rig)
    {
        Dictionary<string, string> a = new();
        if (!string.IsNullOrWhiteSpace(rig?.ModeloRadio))
        {
            a["modelo_radio"] = rig!.ModeloRadio!;
        }

        if (!string.IsNullOrWhiteSpace(ctx.Opciones.FabricanteAdaptador))
        {
            a["fabricante_adaptador"] = ctx.Opciones.FabricanteAdaptador!;
        }

        return a;
    }

    /// <summary>Convierte un resultado de latencia en el parcial de la prueba, con aviso de regresion.</summary>
    /// <param name="ctx">Contexto.</param>
    /// <param name="r">Resultado de latencia.</param>
    /// <param name="prefijo">Prefijo de las medidas.</param>
    /// <param name="claveHistorial">Clave del historial.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <returns>Parcial.</returns>
    public static ParcialPrueba DesdeLatencia(ContextoPruebas ctx, Medicion.ResultadoLatencia r, string prefijo, string claveHistorial, IReadOnlyDictionary<string, string> ajustes)
    {
        IReadOnlyList<Medida> medidas = r.ComoMedidas(prefijo);
        string? aviso = null;
        if (r.Veredicto != Medicion.VeredictoLatencia.NoConcluyente && ctx.Historial is not null)
        {
            Medicion.RegresionLatencia? reg = ctx.Historial.Comparar(claveHistorial, r.P95Ms);
            if (reg is not null)
            {
                aviso = ctx.T("lat.regresion", Estadistica.Formato(reg.Anterior), Estadistica.Formato(reg.Nuevo), Estadistica.Formato(reg.Porcentaje, 0));
            }

            ctx.Historial.Guardar(claveHistorial, r.P95Ms);
        }

        switch (r.Veredicto)
        {
            case Medicion.VeredictoLatencia.Cumple:
                return ParcialPrueba.Superada(medidas, ajustes, aviso is null ? ctx.T("lat.cumple", Estadistica.Formato(r.P95Ms), Estadistica.Formato(r.UmbralMs, 0)) : aviso);
            case Medicion.VeredictoLatencia.NoCumple:
                return ParcialPrueba.Fallada(ctx.T("lat.no_cumple", Estadistica.Formato(r.P95Ms), Estadistica.Formato(r.UmbralMs, 0)) + (aviso is null ? string.Empty : " " + aviso), medidas, ajustes);
            default:
                return new ParcialPrueba(EstadoPrueba.NoProbada, medidas, ajustes, ctx.T("lat.no_concluyente", r.Validas, Medicion.MedidorLatencia.MuestrasMinimas));
        }
    }
}
