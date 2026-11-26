using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Aplicacion.Satelites;

/// <summary>Correccion Doppler calculada para un instante.</summary>
/// <param name="BajadaHz">Frecuencia de bajada a sintonizar en el radio (con offset de calibracion).</param>
/// <param name="SubidaHz">Frecuencia de subida a transmitir (con offset de calibracion).</param>
/// <param name="DopplerBajadaHz">Desplazamiento Doppler de la bajada (sin offset).</param>
/// <param name="DopplerSubidaHz">Desplazamiento Doppler de la subida (sin offset).</param>
public readonly record struct CorreccionDoppler(long BajadaHz, long SubidaHz, long DopplerBajadaHz, long DopplerSubidaHz);

/// <summary>
/// Formulas del efecto Doppler para un satelite. Con velocidad radial positiva (el satelite se aleja) la frecuencia recibida
/// baja y la de subida debe subir; al acercarse ocurre lo contrario. Primer orden en v/c (el termino de segundo orden es
/// menor de 1 Hz a 435 MHz en orbita baja).
/// </summary>
public static class CalculadorDoppler
{
    /// <summary>
    /// Frecuencia que llega al receptor de tierra cuando el satelite emite <paramref name="nominalHz"/>.
    /// </summary>
    /// <param name="nominalHz">Frecuencia de bajada nominal en Hz.</param>
    /// <param name="beta">Velocidad radial entre velocidad de la luz (positiva si se aleja).</param>
    /// <returns>Frecuencia recibida en Hz.</returns>
    public static long BajadaRecibidaHz(long nominalHz, double beta)
    {
        return (long)Math.Round(nominalHz / (1.0 + beta));
    }

    /// <summary>
    /// Frecuencia que debe transmitir el radio para que el satelite reciba <paramref name="nominalHz"/>.
    /// </summary>
    /// <param name="nominalHz">Frecuencia de subida nominal en Hz.</param>
    /// <param name="beta">Velocidad radial entre velocidad de la luz (positiva si se aleja).</param>
    /// <returns>Frecuencia a transmitir en Hz.</returns>
    public static long SubidaATransmitirHz(long nominalHz, double beta)
    {
        return (long)Math.Round(nominalHz / (1.0 - beta));
    }

    /// <summary>
    /// Calcula la correccion completa de un instante.
    /// </summary>
    /// <param name="estado">Estado del satelite con la velocidad radial.</param>
    /// <param name="bajadaNominalHz">Bajada nominal en Hz.</param>
    /// <param name="subidaNominalHz">Subida nominal en Hz.</param>
    /// <param name="offsetCalibracionHz">Offset manual que se suma a ambas frecuencias.</param>
    /// <returns>Correccion Doppler.</returns>
    public static CorreccionDoppler Calcular(EstadoDopplerSatelite estado, long bajadaNominalHz, long subidaNominalHz, long offsetCalibracionHz = 0)
    {
        ArgumentNullException.ThrowIfNull(estado);
        double beta = estado.Beta;
        long bajada = BajadaRecibidaHz(bajadaNominalHz, beta);
        long subida = SubidaATransmitirHz(subidaNominalHz, beta);
        return new CorreccionDoppler(bajada + offsetCalibracionHz, subida + offsetCalibracionHz, bajada - bajadaNominalHz, subida - subidaNominalHz);
    }
}

/// <summary>
/// Relacion entre subida y bajada de un transpondedor y modos de radio de cada sentido.
/// </summary>
public static class ReglaRelacionTranspondedor
{
    /// <summary>
    /// Subida nominal que corresponde a una bajada nominal. En un lineal directo la diferencia respecto del centro se mantiene;
    /// en uno invertido se refleja (al subir la bajada baja la subida).
    /// </summary>
    /// <param name="transpondedor">Transpondedor.</param>
    /// <param name="bajadaNominalHz">Bajada nominal en Hz.</param>
    /// <returns>Subida nominal en Hz (la fija del transpondedor si no es lineal).</returns>
    public static long CalcularSubidaNominal(TransponderSatelite transpondedor, long bajadaNominalHz)
    {
        ArgumentNullException.ThrowIfNull(transpondedor);
        if (!transpondedor.EsLineal)
        {
            return transpondedor.EnlaceSubida.Hz;
        }

        long delta = bajadaNominalHz - transpondedor.EnlaceBajada.Hz;
        return transpondedor.Invertido
            ? transpondedor.EnlaceSubida.Hz - delta
            : transpondedor.EnlaceSubida.Hz + delta;
    }

    /// <summary>
    /// Bajada nominal que corresponde a una subida nominal (operacion inversa de <see cref="CalcularSubidaNominal"/>).
    /// </summary>
    /// <param name="transpondedor">Transpondedor.</param>
    /// <param name="subidaNominalHz">Subida nominal en Hz.</param>
    /// <returns>Bajada nominal en Hz.</returns>
    public static long CalcularBajadaNominal(TransponderSatelite transpondedor, long subidaNominalHz)
    {
        ArgumentNullException.ThrowIfNull(transpondedor);
        if (!transpondedor.EsLineal)
        {
            return transpondedor.EnlaceBajada.Hz;
        }

        long delta = subidaNominalHz - transpondedor.EnlaceSubida.Hz;
        return transpondedor.Invertido
            ? transpondedor.EnlaceBajada.Hz - delta
            : transpondedor.EnlaceBajada.Hz + delta;
    }

    /// <summary>
    /// Indica si una bajada nominal queda fuera de la banda de paso del transpondedor lineal.
    /// </summary>
    /// <param name="transpondedor">Transpondedor.</param>
    /// <param name="bajadaNominalHz">Bajada nominal en Hz.</param>
    /// <returns>True si esta fuera de banda (siempre false en transpondedores de frecuencia unica).</returns>
    public static bool FueraDeBanda(TransponderSatelite transpondedor, long bajadaNominalHz)
    {
        ArgumentNullException.ThrowIfNull(transpondedor);
        return transpondedor.EsLineal && Math.Abs(bajadaNominalHz - transpondedor.EnlaceBajada.Hz) > transpondedor.AnchoBandaHz / 2.0;
    }

    /// <summary>
    /// Modo y banda lateral del radio para la bajada.
    /// </summary>
    /// <param name="transpondedor">Transpondedor.</param>
    /// <returns>Modo y submodo (USB en lineales de voz).</returns>
    public static (ModoOperacion Modo, SubModoOperacion SubModo) ModoBajada(TransponderSatelite transpondedor)
    {
        ArgumentNullException.ThrowIfNull(transpondedor);
        return transpondedor.Modo == ModoOperacion.SSB
            ? (ModoOperacion.SSB, SubModoOperacion.USB)
            : (transpondedor.Modo, SubModoOperacion.Ninguno);
    }

    /// <summary>
    /// Modo y banda lateral del radio para la subida: en un lineal invertido la banda lateral contraria a la de bajada.
    /// </summary>
    /// <param name="transpondedor">Transpondedor.</param>
    /// <returns>Modo y submodo de subida.</returns>
    public static (ModoOperacion Modo, SubModoOperacion SubModo) ModoSubida(TransponderSatelite transpondedor)
    {
        ArgumentNullException.ThrowIfNull(transpondedor);
        if (transpondedor.Modo != ModoOperacion.SSB)
        {
            return (transpondedor.Modo, SubModoOperacion.Ninguno);
        }

        return (ModoOperacion.SSB, transpondedor.Invertido ? SubModoOperacion.LSB : SubModoOperacion.USB);
    }
}

/// <summary>Resultado de limitar un objetivo de rotor.</summary>
/// <param name="Enviar">Hay un objetivo valido que enviar.</param>
/// <param name="Objetivo">Objetivo ya dentro de limites y de velocidad.</param>
/// <param name="Fuera">El objetivo no es alcanzable dentro de los limites: no se envia y se avisa.</param>
/// <param name="LimitadoPorVelocidad">El movimiento se recorto por la velocidad maxima.</param>
/// <param name="AvisoCenit">El satelite pasa casi por el cenit: se pierde apuntado en ese tramo.</param>
/// <param name="Motivo">Codigo del motivo del rechazo.</param>
public readonly record struct ResultadoLimitador(bool Enviar, ObjetivoRotor Objetivo, bool Fuera, bool LimitadoPorVelocidad, bool AvisoCenit, string? Motivo);

/// <summary>Resultado de planificar el giro de un paso completo.</summary>
/// <param name="Posible">El paso se puede completar sin salir de los limites.</param>
/// <param name="AzimutInicial">Azimut (en la representacion elegida) con el que empezar.</param>
/// <param name="Motivo">Motivo si no es posible.</param>
public readonly record struct ResultadoPlanGiro(bool Posible, double AzimutInicial, string? Motivo);

/// <summary>
/// Limita las posiciones objetivo del rotor: limites configurados, eleccion del sentido de giro que evita los topes (cruce
/// del norte), flip por encima del cenit si el rotor lo permite y velocidad maxima. Nunca envia fuera de limites.
/// </summary>
public sealed class LimitadorRotor
{
    private readonly LimitesRotor _limites;
    private ObjetivoRotor? _referencia;

    /// <summary>Crea el limitador.</summary>
    /// <param name="limites">Limites del rotor.</param>
    public LimitadorRotor(LimitesRotor limites)
    {
        _limites = limites ?? throw new ArgumentNullException(nameof(limites));
    }

    /// <summary>Ultimo objetivo calculado (referencia de continuidad).</summary>
    public ObjetivoRotor? Referencia => _referencia;

    /// <summary>Fija la referencia de continuidad (posicion actual del rotor o inicio planificado).</summary>
    /// <param name="referencia">Referencia.</param>
    public void FijarReferencia(ObjetivoRotor referencia)
    {
        _referencia = referencia;
    }

    /// <summary>
    /// Planifica la representacion del azimut para recorrer un paso completo sin salir de los limites, eligiendo la vuelta
    /// que evita pasar por el tope.
    /// </summary>
    /// <param name="azimuts">Azimuts del satelite (0 a 360) en orden temporal a lo largo del paso.</param>
    /// <param name="azimutActual">Azimut actual del rotor, si se conoce.</param>
    /// <param name="limites">Limites del rotor.</param>
    /// <returns>Plan de giro.</returns>
    public static ResultadoPlanGiro PlanificarGiro(IReadOnlyList<double> azimuts, double? azimutActual, LimitesRotor limites)
    {
        ArgumentNullException.ThrowIfNull(azimuts);
        ArgumentNullException.ThrowIfNull(limites);
        if (azimuts.Count == 0)
        {
            return new ResultadoPlanGiro(false, 0.0, "sin_trayectoria");
        }

        double[] desenrollado = new double[azimuts.Count];
        desenrollado[0] = azimuts[0];
        for (int i = 1; i < azimuts.Count; i++)
        {
            double delta = azimuts[i] - azimuts[i - 1];
            while (delta > 180.0)
            {
                delta -= 360.0;
            }

            while (delta <= -180.0)
            {
                delta += 360.0;
            }

            desenrollado[i] = desenrollado[i - 1] + delta;
        }

        double minimo = desenrollado.Min();
        double maximo = desenrollado.Max();
        double? mejor = null;
        double mejorCoste = double.MaxValue;
        for (int m = -2; m <= 2; m++)
        {
            double desplazamiento = 360.0 * m;
            if (minimo + desplazamiento < limites.AzimutMinimo || maximo + desplazamiento > limites.AzimutMaximo)
            {
                continue;
            }

            double inicio = desenrollado[0] + desplazamiento;
            double coste = azimutActual.HasValue ? Math.Abs(inicio - azimutActual.Value) : Math.Abs(inicio - 180.0);
            if (coste < mejorCoste)
            {
                mejorCoste = coste;
                mejor = inicio;
            }
        }

        return mejor.HasValue
            ? new ResultadoPlanGiro(true, mejor.Value, null)
            : new ResultadoPlanGiro(false, azimuts[0], "paso_imposible");
    }

    /// <summary>
    /// Calcula el objetivo que se puede enviar al rotor para la posicion del satelite.
    /// </summary>
    /// <param name="azimutSatelite">Azimut del satelite (0 a 360).</param>
    /// <param name="elevacionSatelite">Elevacion del satelite (0 a 90).</param>
    /// <param name="actual">Posicion actual del rotor, si se conoce.</param>
    /// <param name="segundos">Tiempo desde la orden anterior, para la velocidad maxima (0 = sin limite).</param>
    /// <returns>Resultado del limitador.</returns>
    public ResultadoLimitador Limitar(double azimutSatelite, double elevacionSatelite, ObjetivoRotor? actual, double segundos)
    {
        if (!_limites.Configurado)
        {
            return new ResultadoLimitador(false, default, true, false, false, "sin_limites");
        }

        bool cenit = elevacionSatelite >= 85.0;
        ObjetivoRotor referencia = _referencia ?? actual ?? new ObjetivoRotor(azimutSatelite, elevacionSatelite);

        List<(double Az, double El)> candidatos = new() { (azimutSatelite, elevacionSatelite) };
        if (_limites.ElevacionMaxima > 90.0)
        {
            candidatos.Add(((azimutSatelite + 180.0) % 360.0, 180.0 - elevacionSatelite));
        }

        ObjetivoRotor? mejor = null;
        double mejorCoste = double.MaxValue;
        foreach ((double az, double el) in candidatos)
        {
            double elObjetivo = _limites.SoportaElevacion ? el : referencia.Elevacion;
            if (_limites.SoportaElevacion
                && (elObjetivo < _limites.ElevacionMinima - 1e-9 || elObjetivo > _limites.ElevacionMaxima + 1e-9))
            {
                continue;
            }

            for (int k = -1; k <= 1; k++)
            {
                double azObjetivo = _limites.SoportaAzimut ? az + 360.0 * k : referencia.Azimut;
                if (_limites.SoportaAzimut && (azObjetivo < _limites.AzimutMinimo - 1e-9 || azObjetivo > _limites.AzimutMaximo + 1e-9))
                {
                    continue;
                }

                double coste = Math.Abs(azObjetivo - referencia.Azimut) + Math.Abs(elObjetivo - referencia.Elevacion);
                if (coste < mejorCoste)
                {
                    mejorCoste = coste;
                    mejor = new ObjetivoRotor(azObjetivo, elObjetivo);
                }
            }
        }

        if (mejor is null)
        {
            return new ResultadoLimitador(false, default, true, false, cenit, "fuera_de_limites");
        }

        ObjetivoRotor destino = mejor.Value;
        bool limitado = false;
        ObjetivoRotor origen = actual ?? referencia;
        if (segundos > 0.0)
        {
            destino = new ObjetivoRotor(
                Recortar(origen.Azimut, destino.Azimut, _limites.VelocidadMaximaAzimut * segundos, ref limitado),
                Recortar(origen.Elevacion, destino.Elevacion, _limites.VelocidadMaximaElevacion * segundos, ref limitado));
        }

        _referencia = destino;
        return new ResultadoLimitador(true, destino, false, limitado, cenit, null);
    }

    private static double Recortar(double origen, double destino, double maximo, ref bool limitado)
    {
        if (maximo <= 0.0)
        {
            return destino;
        }

        double delta = destino - origen;
        if (Math.Abs(delta) <= maximo)
        {
            return destino;
        }

        limitado = true;
        return origen + Math.Sign(delta) * maximo;
    }
}

/// <summary>Plan de ordenes de un instante del seguimiento.</summary>
/// <param name="Correccion">Correccion Doppler calculada.</param>
/// <param name="EnviarBajada">Hay que enviar la bajada (supera el paso minimo).</param>
/// <param name="EnviarSubida">Hay que enviar la subida.</param>
/// <param name="Rotor">Resultado del limitador de rotor.</param>
/// <param name="EnviarRotor">Hay que enviar una orden al rotor.</param>
/// <param name="FueraDeBanda">La bajada nominal esta fuera de la banda de paso del transpondedor.</param>
/// <param name="SubidaDiferida">La subida cambiaria mucho durante una transmision y se pospone.</param>
public sealed record PlanDeOrdenes(
    CorreccionDoppler Correccion,
    bool EnviarBajada,
    bool EnviarSubida,
    ResultadoLimitador Rotor,
    bool EnviarRotor,
    bool FueraDeBanda,
    bool SubidaDiferida);

/// <summary>
/// Planifica, instante a instante, las ordenes de frecuencia y de rotor de un seguimiento: aplica el Doppler, la relacion del
/// transpondedor, el paso minimo para no enviar ordenes inutiles y el limitador del rotor. No hace entrada y salida.
/// </summary>
public sealed class PlanificadorSeguimiento
{
    /// <summary>Movimiento minimo del rotor en grados para enviar una orden nueva.</summary>
    public const double UmbralRotorGrados = 0.5;

    /// <summary>Salto maximo de subida en Hz que se aplica mientras se transmite.</summary>
    public const long SaltoMaximoEnTransmisionHz = 300;

    private readonly ConfiguracionSeguimiento _configuracion;
    private readonly TransponderSatelite _transpondedor;
    private readonly LimitadorRotor _limitador;
    private long? _ultimaBajadaEnviada;
    private long? _ultimaSubidaEnviada;
    private ObjetivoRotor? _ultimoRotorEnviado;

    /// <summary>Crea el planificador de una sesion.</summary>
    /// <param name="configuracion">Ajustes del seguimiento.</param>
    /// <param name="transpondedor">Transpondedor seguido.</param>
    /// <param name="limitador">Limitador del rotor.</param>
    public PlanificadorSeguimiento(ConfiguracionSeguimiento configuracion, TransponderSatelite transpondedor, LimitadorRotor limitador)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _transpondedor = transpondedor ?? throw new ArgumentNullException(nameof(transpondedor));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        BajadaNominalHz = transpondedor.EnlaceBajada.Hz;
        SubidaNominalHz = ReglaRelacionTranspondedor.CalcularSubidaNominal(transpondedor, BajadaNominalHz);
    }

    /// <summary>Bajada nominal actual (sin Doppler), la que el usuario sintoniza en el transpondedor.</summary>
    public long BajadaNominalHz { get; private set; }

    /// <summary>Subida nominal actual (sin Doppler), derivada de la bajada por la relacion del transpondedor.</summary>
    public long SubidaNominalHz { get; private set; }

    /// <summary>Limitador del rotor de la sesion.</summary>
    public LimitadorRotor Limitador => _limitador;

    /// <summary>
    /// Cambia la bajada nominal (el usuario ha girado el mando) y recalcula la subida manteniendo la relacion del transpondedor.
    /// </summary>
    /// <param name="bajadaNominalHz">Nueva bajada nominal.</param>
    public void AjustarBajadaNominal(long bajadaNominalHz)
    {
        BajadaNominalHz = bajadaNominalHz;
        SubidaNominalHz = ReglaRelacionTranspondedor.CalcularSubidaNominal(_transpondedor, bajadaNominalHz);
    }

    /// <summary>Olvida lo enviado (tras un fallo o una pausa) para reenviar todo en la siguiente actualizacion.</summary>
    public void OlvidarEnviado()
    {
        _ultimaBajadaEnviada = null;
        _ultimaSubidaEnviada = null;
        _ultimoRotorEnviado = null;
    }

    /// <summary>Anota la bajada enviada con exito.</summary>
    /// <param name="hz">Frecuencia enviada.</param>
    public void ConfirmarBajada(long hz)
    {
        _ultimaBajadaEnviada = hz;
    }

    /// <summary>Anota la subida enviada con exito.</summary>
    /// <param name="hz">Frecuencia enviada.</param>
    public void ConfirmarSubida(long hz)
    {
        _ultimaSubidaEnviada = hz;
    }

    /// <summary>Anota el objetivo de rotor enviado con exito.</summary>
    /// <param name="objetivo">Objetivo enviado.</param>
    public void ConfirmarRotor(ObjetivoRotor objetivo)
    {
        _ultimoRotorEnviado = objetivo;
    }

    /// <summary>
    /// Calcula las ordenes para un instante.
    /// </summary>
    /// <param name="estadoDoppler">Estado del satelite en el instante actual (para el Doppler).</param>
    /// <param name="estadoRotor">Estado del satelite con el desfase de tiempo del rotor aplicado.</param>
    /// <param name="rotorActual">Posicion actual del rotor, si se conoce.</param>
    /// <param name="segundosDesdeUltima">Segundos desde la actualizacion anterior (limite de velocidad del rotor).</param>
    /// <param name="transmitiendo">El radio esta transmitiendo en este momento.</param>
    /// <returns>Plan de ordenes.</returns>
    public PlanDeOrdenes Planificar(
        EstadoDopplerSatelite estadoDoppler,
        EstadoDopplerSatelite estadoRotor,
        ObjetivoRotor? rotorActual,
        double segundosDesdeUltima,
        bool transmitiendo)
    {
        ArgumentNullException.ThrowIfNull(estadoDoppler);
        ArgumentNullException.ThrowIfNull(estadoRotor);

        CorreccionDoppler correccion = CalculadorDoppler.Calcular(estadoDoppler, BajadaNominalHz, SubidaNominalHz, _configuracion.OffsetDopplerHz);
        int paso = _configuracion.PasoMinimoPara(_transpondedor.Modo);

        bool enviarBajada = !_ultimaBajadaEnviada.HasValue || Math.Abs(correccion.BajadaHz - _ultimaBajadaEnviada.Value) >= paso;
        bool enviarSubida = !_ultimaSubidaEnviada.HasValue || Math.Abs(correccion.SubidaHz - _ultimaSubidaEnviada.Value) >= paso;
        bool diferida = false;
        if (enviarSubida && transmitiendo && _ultimaSubidaEnviada.HasValue
            && Math.Abs(correccion.SubidaHz - _ultimaSubidaEnviada.Value) > SaltoMaximoEnTransmisionHz)
        {
            enviarSubida = false;
            diferida = true;
        }

        ResultadoLimitador rotor = _limitador.Limitar(estadoRotor.Posicion.Azimut, estadoRotor.Posicion.Elevacion, rotorActual, segundosDesdeUltima);
        bool enviarRotor = rotor.Enviar
            && (!_ultimoRotorEnviado.HasValue
                || Math.Abs(rotor.Objetivo.Azimut - _ultimoRotorEnviado.Value.Azimut) >= UmbralRotorGrados
                || Math.Abs(rotor.Objetivo.Elevacion - _ultimoRotorEnviado.Value.Elevacion) >= UmbralRotorGrados);

        return new PlanDeOrdenes(
            correccion,
            enviarBajada,
            enviarSubida,
            rotor,
            enviarRotor,
            ReglaRelacionTranspondedor.FueraDeBanda(_transpondedor, BajadaNominalHz),
            diferida);
    }
}
