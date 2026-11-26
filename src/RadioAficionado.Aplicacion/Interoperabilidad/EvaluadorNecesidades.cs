using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Interoperabilidad;

/// <summary>
/// Calcula las necesidades de un indicativo contra el indice del logbook: entidad, entidad en banda o modo, zona CQ,
/// cuadricula, continente y si ya esta trabajado o confirmado. Nunca marca como nueva una entidad desconocida ni afirma una
/// zona nueva cuando la zona no es segura.
/// </summary>
public sealed class EvaluadorNecesidades : IEvaluadorNecesidades
{
    private readonly IIndiceLogbook _indice;
    private readonly IResolutorEntidades _resolutor;

    /// <summary>Crea el evaluador.</summary>
    /// <param name="indice">Indice del logbook.</param>
    /// <param name="resolutor">Resolutor de entidades.</param>
    public EvaluadorNecesidades(IIndiceLogbook indice, IResolutorEntidades resolutor)
    {
        _indice = indice ?? throw new ArgumentNullException(nameof(indice));
        _resolutor = resolutor ?? throw new ArgumentNullException(nameof(resolutor));
    }

    /// <inheritdoc />
    public NecesidadIndicativo Evaluar(string indicativo, string? cuadricula, BandaRadio? banda, ModoOperacion? modo)
    {
        string limpio = AnalizadorMensajeCq.LimpiarIndicativo(indicativo ?? string.Empty);
        ResultadoEntidad resultado = _resolutor.Resolver(limpio);
        List<CategoriaNecesidad> categorias = new();

        string? grid4 = AnalizadorMensajeCq.EsCuadricula(cuadricula) ? cuadricula!.Trim().ToUpperInvariant()[..4] : null;
        bool entidadDesconocida = resultado.Entidad is null;

        if (resultado.Entidad is not null)
        {
            string numero = resultado.Entidad.Clave();
            if (!_indice.EntidadTrabajada(numero))
            {
                categorias.Add(CategoriaNecesidad.EntidadNueva);
            }
            else
            {
                if (banda.HasValue && !_indice.EntidadTrabajadaEnBanda(numero, banda.Value))
                {
                    categorias.Add(CategoriaNecesidad.EntidadNuevaEnBanda);
                }

                if (modo.HasValue && !_indice.EntidadTrabajadaEnModo(numero, modo.Value))
                {
                    categorias.Add(CategoriaNecesidad.EntidadNuevaEnModo);
                }
            }
        }

        if (resultado.ZonaSegura && resultado.ZonaCq.HasValue && !_indice.ZonaCqTrabajada(resultado.ZonaCq.Value))
        {
            categorias.Add(CategoriaNecesidad.ZonaCqNueva);
        }

        if (grid4 is not null)
        {
            if (!_indice.CuadriculaTrabajada(grid4))
            {
                categorias.Add(CategoriaNecesidad.CuadriculaNueva);
            }
            else if (banda.HasValue && !_indice.CuadriculaTrabajadaEnBanda(grid4, banda.Value))
            {
                categorias.Add(CategoriaNecesidad.CuadriculaNuevaEnBanda);
            }
        }

        if (!string.IsNullOrWhiteSpace(resultado.Continente) && !_indice.ContinenteTrabajado(resultado.Continente))
        {
            categorias.Add(CategoriaNecesidad.ContinenteNuevo);
        }

        if (limpio.Length > 0 && _indice.IndicativoTrabajado(limpio, banda, modo))
        {
            categorias.Add(CategoriaNecesidad.YaTrabajado);
        }

        bool confirmaciones = _indice.ConfirmacionesDisponibles;
        if (confirmaciones && limpio.Length > 0 && _indice.IndicativoConfirmado(limpio, banda, modo))
        {
            categorias.Add(CategoriaNecesidad.YaConfirmado);
        }

        return new NecesidadIndicativo(
            limpio,
            resultado.Entidad,
            entidadDesconocida,
            resultado.ZonaCq,
            resultado.ZonaSegura,
            grid4,
            resultado.Continente,
            categorias,
            confirmaciones);
    }
}
