using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Interoperabilidad;

/// <summary>
/// Detecta duplicados por indicativo, banda, modo y hora con tolerancia (por defecto 5 minutos). Lo usan todas las
/// entradas de contactos: UDP de WSJT-X, mensajes de N1MM+ e importacion de ADIF.
/// </summary>
public sealed class DetectorDuplicados : IDetectorDuplicados
{
    /// <summary>Tolerancia de hora por defecto.</summary>
    public static readonly TimeSpan ToleranciaPorDefecto = TimeSpan.FromMinutes(5);

    private readonly IRepositorioQso _repositorio;

    /// <summary>Crea el detector.</summary>
    /// <param name="repositorio">Repositorio de contactos.</param>
    public DetectorDuplicados(IRepositorioQso repositorio)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
    }

    /// <inheritdoc />
    public async Task<bool> EsDuplicadoAsync(string indicativo, DateTimeOffset inicio, BandaRadio? banda, ModoOperacion modo, TimeSpan tolerancia, CancellationToken ct)
    {
        if (!AnalizadorMensajeCq.PareceIndicativo(indicativo))
        {
            return false;
        }

        IReadOnlyList<Qso> candidatos = await _repositorio.BuscarPorIndicativoAsync(new Indicativo(indicativo), ct).ConfigureAwait(false);
        return EsDuplicado(candidatos, indicativo, inicio, banda, modo, tolerancia);
    }

    /// <summary>Comprueba en memoria si alguno de los contactos equivale al indicado.</summary>
    /// <param name="existentes">Contactos existentes a comparar.</param>
    /// <param name="indicativo">Indicativo contactado.</param>
    /// <param name="inicio">Hora de inicio.</param>
    /// <param name="banda">Banda, si se conoce.</param>
    /// <param name="modo">Modo.</param>
    /// <param name="tolerancia">Tolerancia de hora.</param>
    public static bool EsDuplicado(IEnumerable<Qso> existentes, string indicativo, DateTimeOffset inicio, BandaRadio? banda, ModoOperacion modo, TimeSpan tolerancia)
    {
        ArgumentNullException.ThrowIfNull(existentes);
        string buscado = Dominio.Confirmaciones.NormalizadorIndicativo.Normalizar(indicativo);

        foreach (Qso qso in existentes)
        {
            if (Dominio.Confirmaciones.NormalizadorIndicativo.Normalizar(qso.IndicativoContacto.Valor) != buscado)
            {
                continue;
            }

            if (qso.Modo != modo)
            {
                continue;
            }

            BandaRadio? bandaExistente = qso.Frecuencia.ObtenerBanda();
            if (banda.HasValue && bandaExistente.HasValue && banda.Value != bandaExistente.Value)
            {
                continue;
            }

            if ((qso.FechaHoraInicio - inicio).Duration() <= tolerancia)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Publicador de eventos de contactos guardados o eliminados (singleton).</summary>
public sealed class PublicadorQsoGuardado : IPublicadorQsoGuardado
{
    /// <inheritdoc />
    public event EventHandler<QsoGuardadoArgs>? QsoGuardado;

    /// <inheritdoc />
    public event EventHandler<Guid>? QsoEliminado;

    /// <inheritdoc />
    public void NotificarGuardado(Qso qso, string origen = "local")
    {
        ArgumentNullException.ThrowIfNull(qso);
        QsoGuardadoArgs argumentos = new(qso, origen);
        EventHandler<QsoGuardadoArgs>? manejador = QsoGuardado;
        if (manejador is null)
        {
            return;
        }

        foreach (Delegate suscriptor in manejador.GetInvocationList())
        {
            try
            {
                ((EventHandler<QsoGuardadoArgs>)suscriptor)(this, argumentos);
            }
            catch (Exception)
            {
                // Un suscriptor defectuoso no debe impedir guardar un contacto ni afectar a los demas.
            }
        }
    }

    /// <inheritdoc />
    public void NotificarEliminado(Guid qsoId)
    {
        EventHandler<Guid>? manejador = QsoEliminado;
        if (manejador is null)
        {
            return;
        }

        foreach (Delegate suscriptor in manejador.GetInvocationList())
        {
            try
            {
                ((EventHandler<Guid>)suscriptor)(this, qsoId);
            }
            catch (Exception)
            {
                // Ver NotificarGuardado.
            }
        }
    }
}
