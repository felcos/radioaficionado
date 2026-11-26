using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Confirmaciones;

/// <summary>
/// Confirmación tal como llega descargada de un servicio (una fila del ADIF), antes de cruzarla con el log.
/// </summary>
/// <param name="Indicativo">Indicativo de la otra estación (campo CALL).</param>
/// <param name="FechaHoraQso">Fecha y hora UTC del contacto según el servicio.</param>
/// <param name="Banda">Banda ADIF (por ejemplo "20m"), si viene informada.</param>
/// <param name="FrecuenciaMhz">Frecuencia en MHz, si viene informada.</param>
/// <param name="Modo">Modo (campo MODE).</param>
/// <param name="SubModo">Submodo (campo SUBMODE).</param>
/// <param name="GrupoModo">Grupo explícito del servicio (CW, PHONE, DATA), si lo informa.</param>
/// <param name="IndicativoPropio">Indicativo propio según el servicio (STATION_CALLSIGN / APP_LoTW_OWNCALL), si viene.</param>
/// <param name="FechaConfirmacion">Fecha en que el servicio registró la confirmación, si viene.</param>
public sealed record ConfirmacionDescargada(
    string Indicativo,
    DateTimeOffset FechaHoraQso,
    string? Banda,
    double? FrecuenciaMhz,
    string? Modo,
    string? SubModo,
    string? GrupoModo,
    string? IndicativoPropio,
    DateTimeOffset? FechaConfirmacion);

/// <summary>
/// Pareja resultante del cruce: un contacto local y la confirmación que le corresponde.
/// </summary>
/// <param name="QsoId">Contacto local confirmado.</param>
/// <param name="Confirmacion">Confirmación descargada que lo confirma.</param>
/// <param name="Diferencia">Diferencia absoluta de tiempo entre ambos.</param>
/// <param name="Ambigua">True si la confirmación podía corresponder a más de un contacto local.</param>
public sealed record CoincidenciaConfirmacion(
    Guid QsoId,
    ConfirmacionDescargada Confirmacion,
    TimeSpan Diferencia,
    bool Ambigua);

/// <summary>
/// Resumen del cruce de confirmaciones con el log local.
/// </summary>
/// <param name="Coincidencias">Contactos confirmados (como máximo uno por contacto local).</param>
/// <param name="Ignoradas">Confirmaciones sin ningún contacto local que corresponda.</param>
/// <param name="Duplicadas">Confirmaciones redundantes: su contacto ya fue confirmado por otra confirmación.</param>
/// <param name="Ambiguas">Coincidencias en las que había varios contactos candidatos (se eligió el más cercano).</param>
public sealed record ResultadoCruce(
    IReadOnlyList<CoincidenciaConfirmacion> Coincidencias,
    int Ignoradas,
    int Duplicadas,
    int Ambiguas);

/// <summary>
/// Cruza las confirmaciones descargadas con los contactos locales por indicativo normalizado,
/// banda, grupo de modo y tiempo (con tolerancia). Es una función pura: no accede a nada externo.
/// </summary>
/// <remarks>
/// Principio de diseño: ante la duda no se confirma. Un contacto local solo se confirma si indicativo,
/// banda y grupo de modo coinciden y la diferencia horaria está dentro de la tolerancia. Cada contacto
/// local recibe como máximo una confirmación y cada confirmación confirma como máximo un contacto.
/// </remarks>
public static class CruzadorConfirmaciones
{
    /// <summary>Tolerancia de tiempo por defecto (±30 minutos).</summary>
    public static readonly TimeSpan ToleranciaPorDefecto = TimeSpan.FromMinutes(30);

    private static readonly Dictionary<string, BandaRadio> _bandasAdif = new(StringComparer.OrdinalIgnoreCase)
    {
        ["2190m"] = BandaRadio.Banda2200m,
        ["2200m"] = BandaRadio.Banda2200m,
        ["630m"] = BandaRadio.Banda630m,
        ["160m"] = BandaRadio.Banda160m,
        ["80m"] = BandaRadio.Banda80m,
        ["60m"] = BandaRadio.Banda60m,
        ["40m"] = BandaRadio.Banda40m,
        ["30m"] = BandaRadio.Banda30m,
        ["20m"] = BandaRadio.Banda20m,
        ["17m"] = BandaRadio.Banda17m,
        ["15m"] = BandaRadio.Banda15m,
        ["12m"] = BandaRadio.Banda12m,
        ["10m"] = BandaRadio.Banda10m,
        ["6m"] = BandaRadio.Banda6m,
        ["4m"] = BandaRadio.Banda4m,
        ["2m"] = BandaRadio.Banda2m,
        ["1.25m"] = BandaRadio.Banda1_25m,
        ["70cm"] = BandaRadio.Banda70cm,
        ["33cm"] = BandaRadio.Banda33cm,
        ["23cm"] = BandaRadio.Banda23cm,
        ["13cm"] = BandaRadio.Banda13cm,
        ["9cm"] = BandaRadio.Banda9cm,
        ["5cm"] = BandaRadio.Banda5cm,
        ["3cm"] = BandaRadio.Banda3cm,
        ["1.25cm"] = BandaRadio.Banda1_2cm
    };

    private readonly record struct ClaveCruce(string Indicativo, BandaRadio Banda, GrupoModo Grupo, string ModoOtro);

    private readonly record struct ParCandidato(int IndiceConfirmacion, Qso Qso, TimeSpan Diferencia);

    /// <summary>
    /// Cruza confirmaciones con contactos locales.
    /// </summary>
    /// <param name="locales">Contactos del log local.</param>
    /// <param name="confirmaciones">Confirmaciones descargadas.</param>
    /// <param name="tolerancia">Tolerancia de tiempo; si es null se usa <see cref="ToleranciaPorDefecto"/>.</param>
    /// <returns>Resultado del cruce con coincidencias y recuentos.</returns>
    /// <exception cref="ArgumentNullException">Si alguna lista es null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Si la tolerancia es negativa.</exception>
    public static ResultadoCruce Cruzar(
        IReadOnlyList<Qso> locales,
        IReadOnlyList<ConfirmacionDescargada> confirmaciones,
        TimeSpan? tolerancia = null)
    {
        ArgumentNullException.ThrowIfNull(locales);
        ArgumentNullException.ThrowIfNull(confirmaciones);

        TimeSpan margen = tolerancia ?? ToleranciaPorDefecto;
        if (margen < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerancia), "La tolerancia no puede ser negativa.");
        }

        Dictionary<ClaveCruce, List<Qso>> indice = IndexarLocales(locales);

        List<ParCandidato> pares = new();
        int[] candidatosPorConfirmacion = new int[confirmaciones.Count];
        int ignoradas = 0;

        for (int i = 0; i < confirmaciones.Count; i++)
        {
            ConfirmacionDescargada confirmacion = confirmaciones[i];
            ClaveCruce? clave = CrearClave(confirmacion);
            if (clave is null || !indice.TryGetValue(clave.Value, out List<Qso>? candidatos))
            {
                ignoradas++;
                continue;
            }

            DateTime horaConfirmacion = confirmacion.FechaHoraQso.UtcDateTime;
            foreach (Qso candidato in candidatos)
            {
                if (!PropietarioCompatible(candidato, confirmacion))
                {
                    continue;
                }

                TimeSpan diferencia = (candidato.FechaHoraInicio.UtcDateTime - horaConfirmacion).Duration();
                if (diferencia <= margen)
                {
                    pares.Add(new ParCandidato(i, candidato, diferencia));
                    candidatosPorConfirmacion[i]++;
                }
            }

            if (candidatosPorConfirmacion[i] == 0)
            {
                ignoradas++;
            }
        }

        List<ParCandidato> ordenados = pares
            .OrderBy(p => p.Diferencia)
            .ThenBy(p => p.Qso.FechaHoraInicio.UtcDateTime)
            .ThenBy(p => p.IndiceConfirmacion)
            .ToList();

        HashSet<Guid> qsosAsignados = new();
        HashSet<int> confirmacionesAsignadas = new();
        List<CoincidenciaConfirmacion> coincidencias = new();
        int ambiguas = 0;

        foreach (ParCandidato par in ordenados)
        {
            if (confirmacionesAsignadas.Contains(par.IndiceConfirmacion) || qsosAsignados.Contains(par.Qso.Id))
            {
                continue;
            }

            bool ambigua = candidatosPorConfirmacion[par.IndiceConfirmacion] > 1;
            coincidencias.Add(new CoincidenciaConfirmacion(
                par.Qso.Id,
                confirmaciones[par.IndiceConfirmacion],
                par.Diferencia,
                ambigua));

            qsosAsignados.Add(par.Qso.Id);
            confirmacionesAsignadas.Add(par.IndiceConfirmacion);
            if (ambigua)
            {
                ambiguas++;
            }
        }

        int conCandidatos = candidatosPorConfirmacion.Count(n => n > 0);
        int duplicadas = conCandidatos - confirmacionesAsignadas.Count;

        return new ResultadoCruce(coincidencias, ignoradas, duplicadas, ambiguas);
    }

    private static Dictionary<ClaveCruce, List<Qso>> IndexarLocales(IReadOnlyList<Qso> locales)
    {
        Dictionary<ClaveCruce, List<Qso>> indice = new();

        foreach (Qso qso in locales)
        {
            BandaRadio? banda = qso.Frecuencia.ObtenerBanda();
            if (banda is null)
            {
                continue;
            }

            string indicativo = NormalizadorIndicativo.Normalizar(qso.IndicativoContacto.Valor);
            if (indicativo.Length == 0)
            {
                continue;
            }

            GrupoModo grupo = qso.Modo.ObtenerGrupo();
            string modoOtro = grupo == GrupoModo.Otro ? qso.Modo.ToString().ToUpperInvariant() : string.Empty;
            ClaveCruce clave = new(indicativo, banda.Value, grupo, modoOtro);

            if (!indice.TryGetValue(clave, out List<Qso>? lista))
            {
                lista = new List<Qso>();
                indice[clave] = lista;
            }

            lista.Add(qso);
        }

        return indice;
    }

    private static ClaveCruce? CrearClave(ConfirmacionDescargada confirmacion)
    {
        string indicativo = NormalizadorIndicativo.Normalizar(confirmacion.Indicativo);
        if (indicativo.Length == 0)
        {
            return null;
        }

        BandaRadio? banda = ResolverBanda(confirmacion);
        if (banda is null)
        {
            return null;
        }

        GrupoModo grupo = GrupoModoExtensiones.ObtenerGrupoDesdeAdif(confirmacion.Modo, confirmacion.SubModo, confirmacion.GrupoModo);
        string modoOtro = string.Empty;
        if (grupo == GrupoModo.Otro)
        {
            if (string.IsNullOrWhiteSpace(confirmacion.Modo))
            {
                return null;
            }

            modoOtro = confirmacion.Modo.Trim().ToUpperInvariant();
        }

        return new ClaveCruce(indicativo, banda.Value, grupo, modoOtro);
    }

    private static BandaRadio? ResolverBanda(ConfirmacionDescargada confirmacion)
    {
        if (!string.IsNullOrWhiteSpace(confirmacion.Banda) &&
            _bandasAdif.TryGetValue(confirmacion.Banda.Trim(), out BandaRadio banda))
        {
            return banda;
        }

        if (confirmacion.FrecuenciaMhz is double mhz && mhz > 0)
        {
            try
            {
                return Frecuencia.DesdeMHz(mhz).ObtenerBanda();
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        return null;
    }

    private static bool PropietarioCompatible(Qso local, ConfirmacionDescargada confirmacion)
    {
        if (string.IsNullOrWhiteSpace(confirmacion.IndicativoPropio))
        {
            return true;
        }

        return NormalizadorIndicativo.Coinciden(local.IndicativoPropio.Valor, confirmacion.IndicativoPropio);
    }
}
