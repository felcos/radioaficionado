using System.Text;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>
/// Base de los decodificadores BPSK con Varicode (PSK31, PSK63, PSK125, PSK250). Usa el demodulador comun
/// (<see cref="DemoduladorBpsk"/>: sincronismo de simbolo y AFC) y el <see cref="ExtractorVaricode"/>.
/// Emite un mensaje al recibir un salto de linea, al llegar a 80 caracteres, al desaparecer la portadora y al detener.
/// </summary>
public abstract class DecodificadorBpskVaricode : IDecodificadorDigital
{
    private const int LongitudMaximaMensaje = 80;

    private readonly SubModoOperacion _subModo;
    private readonly int _tasaDeMuestreo;
    private readonly double _portadoraHz;
    private readonly IFuenteBitsPsk _demodulador;
    private readonly ExtractorVaricode _extractor = new();
    private readonly StringBuilder _texto = new();
    private readonly List<bool> _bits = new();
    private readonly object _bloqueo = new();
    private bool _estaActivo;
    private bool _dispuesto;
    private bool _portadoraAnterior;

    /// <summary>Inicializa la base.</summary>
    /// <param name="subModo">Sub-modo que declara el decodificador (PSK31, PSK63...).</param>
    /// <param name="tasaDeMuestreo">Muestras por segundo.</param>
    /// <param name="portadoraHz">Frecuencia de audio de la portadora.</param>
    /// <param name="baudios">Velocidad de simbolos.</param>
    /// <param name="umbralAmplitud">Amplitud minima normalizada para considerar que hay senal.</param>
    protected DecodificadorBpskVaricode(SubModoOperacion subModo, int tasaDeMuestreo, double portadoraHz, double baudios, double umbralAmplitud)
    {
        _subModo = subModo;
        _tasaDeMuestreo = tasaDeMuestreo;
        _portadoraHz = portadoraHz;
        _demodulador = new DemoduladorBpsk(tasaDeMuestreo, portadoraHz, baudios, umbralAmplitud);
        SubModosSoportados = new List<SubModoOperacion> { subModo }.AsReadOnly();
    }

    /// <summary>Inicializa la base con una fuente de bits propia (por ejemplo QPSK con Viterbi).</summary>
    /// <param name="subModo">Sub-modo que declara el decodificador.</param>
    /// <param name="tasaDeMuestreo">Muestras por segundo.</param>
    /// <param name="portadoraHz">Frecuencia de audio de la portadora.</param>
    /// <param name="fuente">Fuente de bits ya construida.</param>
    protected DecodificadorBpskVaricode(SubModoOperacion subModo, int tasaDeMuestreo, double portadoraHz, IFuenteBitsPsk fuente)
    {
        _subModo = subModo;
        _tasaDeMuestreo = tasaDeMuestreo;
        _portadoraHz = portadoraHz;
        _demodulador = fuente ?? throw new ArgumentNullException(nameof(fuente));
        SubModosSoportados = new List<SubModoOperacion> { subModo }.AsReadOnly();
    }

    /// <inheritdoc />
    public ModoOperacion Modo => ModoOperacion.PSK;

    /// <inheritdoc />
    public IReadOnlyList<SubModoOperacion> SubModosSoportados { get; }

    /// <inheritdoc />
    public bool EstaActivo => _estaActivo;

    /// <inheritdoc />
    public int TasaDeMuestreoRequeridaHz => _tasaDeMuestreo;

    /// <inheritdoc />
    public event EventHandler<MensajeDecodificado>? MensajeDecodificadoRecibido;

    /// <summary>Error de frecuencia estimado por el AFC, en Hz.</summary>
    public double DesvioEstimadoHz => _demodulador.DesvioEstimadoHz;

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_dispuesto, this);
        lock (_bloqueo)
        {
            _demodulador.Reiniciar();
            _extractor.Reiniciar();
            _texto.Clear();
            _portadoraAnterior = false;
            _estaActivo = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DetenerAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_dispuesto, this);
        MensajeDecodificado? pendiente;
        lock (_bloqueo)
        {
            _estaActivo = false;
            _bits.Clear();
            _demodulador.Vaciar(_bits);
            List<MensajeDecodificado> restantes = new();
            ProcesarBits(DateTimeOffset.UtcNow, restantes);
            pendiente = VaciarTexto(DateTimeOffset.UtcNow);
            if (restantes.Count > 0)
            {
                pendiente = restantes[^1];
            }
        }

        if (pendiente is not null)
        {
            MensajeDecodificadoRecibido?.Invoke(this, pendiente);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<MensajeDecodificado>> ProcesarAudioAsync(MuestraAudio muestra, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_dispuesto, this);
        List<MensajeDecodificado> mensajes = new();
        lock (_bloqueo)
        {
            if (!_estaActivo)
            {
                return Task.FromResult<IReadOnlyList<MensajeDecodificado>>(Array.Empty<MensajeDecodificado>());
            }

            _bits.Clear();
            _demodulador.Procesar(muestra.Datos.Span, _bits);
            ProcesarBits(muestra.MarcaDeTiempo, mensajes);

            bool presente = _demodulador.PortadoraPresente;
            if (_portadoraAnterior && !presente)
            {
                _bits.Clear();
                _demodulador.Vaciar(_bits);
                ProcesarBits(muestra.MarcaDeTiempo, mensajes);
                _extractor.Reiniciar();
                AnadirSiHayTexto(VaciarTexto(muestra.MarcaDeTiempo), mensajes);
            }

            _portadoraAnterior = presente;
        }

        foreach (MensajeDecodificado mensaje in mensajes)
        {
            MensajeDecodificadoRecibido?.Invoke(this, mensaje);
        }

        return Task.FromResult<IReadOnlyList<MensajeDecodificado>>(mensajes.AsReadOnly());
    }

    /// <summary>Texto acumulado que aun no se ha emitido (diagnostico).</summary>
    /// <returns>Texto pendiente.</returns>
    public string ObtenerTextoEnBuffer()
    {
        lock (_bloqueo)
        {
            return _texto.ToString();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_dispuesto)
        {
            return;
        }

        _dispuesto = true;
        _estaActivo = false;
        _texto.Clear();
    }

    private void ProcesarBits(DateTimeOffset marca, List<MensajeDecodificado> mensajes)
    {
        foreach (bool bit in _bits)
        {
            char? caracter = _extractor.Procesar(bit);
            if (!caracter.HasValue || char.IsControl(caracter.Value) && caracter.Value != '\n' && caracter.Value != '\r')
            {
                continue;
            }

            if (caracter.Value == '\r')
            {
                continue;
            }

            _texto.Append(caracter.Value);
            if (caracter.Value == '\n' || _texto.Length >= LongitudMaximaMensaje)
            {
                AnadirSiHayTexto(VaciarTexto(marca), mensajes);
            }
        }
    }

    private static void AnadirSiHayTexto(MensajeDecodificado? mensaje, List<MensajeDecodificado> destino)
    {
        if (mensaje is not null)
        {
            destino.Add(mensaje);
        }
    }

    private MensajeDecodificado? VaciarTexto(DateTimeOffset marca)
    {
        string texto = _texto.ToString().Trim();
        _texto.Clear();
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        return new MensajeDecodificado(
            marcaDeTiempo: marca,
            frecuenciaAudioHz: (int)(_portadoraHz + _demodulador.DesvioEstimadoHz),
            snr: 0,
            deltaTiempo: 0.0,
            modo: ModoOperacion.PSK,
            texto: texto,
            subModo: _subModo);
    }
}
