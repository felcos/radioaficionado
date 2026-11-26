namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Que hacer con un anuncio para lector de pantalla.
/// </summary>
public enum AccionAnuncio
{
    /// <summary>Anunciarlo ahora.</summary>
    Emitir = 0,

    /// <summary>Guardarlo: se anunciara (o se resumira) cuando haya hueco.</summary>
    Retener = 1
}

/// <summary>
/// Decision del limitador.
/// </summary>
/// <param name="Accion">Accion a realizar.</param>
/// <param name="Texto">Texto a anunciar (solo si la accion es <see cref="AccionAnuncio.Emitir"/>).</param>
public readonly record struct DecisionAnuncio(AccionAnuncio Accion, string? Texto);

/// <summary>
/// Limita la frecuencia de los anuncios de las regiones vivas (aria-live) para no saturar a quien usa lector de pantalla: decodificaciones, spots
/// del DX Cluster o estados que cambian muchas veces por segundo. Reglas: los anuncios urgentes (errores, transmision, alertas) pasan siempre;
/// los demas respetan un intervalo minimo por clave y un maximo de anuncios por ventana de tiempo; lo que no cabe se retiene y, cuando hay hueco,
/// se resume ("N novedades mas"). El reloj lo aporta quien llama (milisegundos), asi la logica es determinista y comprobable. El script
/// <c>accesibilidad.js</c> implementa exactamente las mismas reglas.
/// </summary>
public sealed class LimitadorAnuncios
{
    private readonly int _intervaloMinimoMs;
    private readonly int _maximoPorVentana;
    private readonly int _ventanaMs;
    private readonly Dictionary<string, long> _ultimoPorClave = new(StringComparer.Ordinal);
    private readonly Queue<long> _emisiones = new();
    private string? _ultimoRetenido;

    /// <summary>
    /// Crea el limitador.
    /// </summary>
    /// <param name="intervaloMinimoMs">Tiempo minimo entre dos anuncios de la misma clave.</param>
    /// <param name="maximoPorVentana">Maximo de anuncios no urgentes por ventana.</param>
    /// <param name="ventanaMs">Duracion de la ventana.</param>
    public LimitadorAnuncios(int intervaloMinimoMs = 1500, int maximoPorVentana = 3, int ventanaMs = 10000)
    {
        if (intervaloMinimoMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(intervaloMinimoMs));
        }

        if (maximoPorVentana < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximoPorVentana));
        }

        if (ventanaMs < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(ventanaMs));
        }

        _intervaloMinimoMs = intervaloMinimoMs;
        _maximoPorVentana = maximoPorVentana;
        _ventanaMs = ventanaMs;
    }

    /// <summary>Numero de anuncios retenidos pendientes de emitir o resumir.</summary>
    public int Pendientes { get; private set; }

    /// <summary>
    /// Pide permiso para anunciar un texto.
    /// </summary>
    /// <param name="clave">Clave del origen (por ejemplo <c>decodificaciones</c>): el intervalo se aplica por clave.</param>
    /// <param name="texto">Texto a anunciar.</param>
    /// <param name="ahoraMs">Instante actual en milisegundos.</param>
    /// <param name="urgente">Si es urgente se emite siempre y no cuenta para el limite.</param>
    /// <returns>Emitir (con el texto) o retener.</returns>
    public DecisionAnuncio Solicitar(string clave, string texto, long ahoraMs, bool urgente = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        ArgumentNullException.ThrowIfNull(texto);

        if (urgente)
        {
            return new DecisionAnuncio(AccionAnuncio.Emitir, texto);
        }

        PurgarVentana(ahoraMs);
        bool dentroDelIntervalo = _ultimoPorClave.TryGetValue(clave, out long ultimo) && ahoraMs - ultimo < _intervaloMinimoMs;
        bool ventanaLlena = _emisiones.Count >= _maximoPorVentana;

        if (dentroDelIntervalo || ventanaLlena || Pendientes > 0)
        {
            Pendientes++;
            _ultimoRetenido = texto;
            return new DecisionAnuncio(AccionAnuncio.Retener, null);
        }

        Registrar(clave, ahoraMs);
        return new DecisionAnuncio(AccionAnuncio.Emitir, texto);
    }

    /// <summary>
    /// Intenta emitir lo retenido: el ultimo texto si solo hay uno, o un resumen si hay varios.
    /// </summary>
    /// <param name="ahoraMs">Instante actual en milisegundos.</param>
    /// <param name="resumen">Construye el texto del resumen a partir del numero de novedades (localizado por quien llama).</param>
    /// <returns>La decision de emitir, o null si no hay nada retenido o aun no hay hueco.</returns>
    public DecisionAnuncio? Vaciar(long ahoraMs, Func<int, string> resumen)
    {
        ArgumentNullException.ThrowIfNull(resumen);

        if (Pendientes == 0)
        {
            return null;
        }

        PurgarVentana(ahoraMs);
        if (_emisiones.Count >= _maximoPorVentana)
        {
            return null;
        }

        string texto = Pendientes == 1 && _ultimoRetenido is not null ? _ultimoRetenido : resumen(Pendientes);
        Pendientes = 0;
        _ultimoRetenido = null;
        _emisiones.Enqueue(ahoraMs);
        return new DecisionAnuncio(AccionAnuncio.Emitir, texto);
    }

    private void Registrar(string clave, long ahoraMs)
    {
        _ultimoPorClave[clave] = ahoraMs;
        _emisiones.Enqueue(ahoraMs);
    }

    private void PurgarVentana(long ahoraMs)
    {
        while (_emisiones.Count > 0 && ahoraMs - _emisiones.Peek() >= _ventanaMs)
        {
            _emisiones.Dequeue();
        }
    }
}
