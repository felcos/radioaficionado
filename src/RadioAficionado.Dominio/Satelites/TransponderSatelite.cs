using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Satelites;

/// <summary>
/// Transponder de un satélite amateur con sus frecuencias de enlace y modo de operación.
/// </summary>
public sealed class TransponderSatelite
{
    /// <summary>
    /// Nombre identificativo del transponder (ej. "V/U lineal", "FM Voz").
    /// </summary>
    public string Nombre { get; }

    /// <summary>
    /// Frecuencia de transmisión desde tierra al satélite (uplink).
    /// </summary>
    public Frecuencia EnlaceSubida { get; }

    /// <summary>
    /// Frecuencia de transmisión desde el satélite a tierra (downlink).
    /// </summary>
    public Frecuencia EnlaceBajada { get; }

    /// <summary>
    /// Modo de operación del transponder.
    /// </summary>
    public ModoOperacion Modo { get; }

    /// <summary>
    /// Indica si el transponder invierte la banda lateral (LSB↔USB).
    /// </summary>
    public bool Invertido { get; }

    /// <summary>
    /// Ancho de banda del transpondedor lineal en Hz, centrado en <see cref="EnlaceSubida"/> y <see cref="EnlaceBajada"/>
    /// (que en un lineal son los centros de banda). Cero en transpondedores de frecuencia unica (FM, datos, balizas).
    /// </summary>
    public int AnchoBandaHz { get; init; }

    /// <summary>Tono de acceso (CTCSS) de subida en Hz, si el satelite FM lo exige.</summary>
    public double? TonoAccesoHz { get; init; }

    /// <summary>
    /// Indica si las frecuencias y tonos se han contrastado con una fuente oficial (AMSAT). Las entradas sin verificar se
    /// muestran como tales y se listan en PENDIENTES.md.
    /// </summary>
    public bool Verificado { get; init; }

    /// <summary>Notas libres (por ejemplo horarios de ARISS o calendario de balizas).</summary>
    public string? Notas { get; init; }

    /// <summary>Es un transpondedor lineal (con banda de paso) y no de frecuencia unica.</summary>
    public bool EsLineal => AnchoBandaHz > 0;

    /// <summary>
    /// Crea una nueva instancia de <see cref="TransponderSatelite"/> validando los datos.
    /// </summary>
    /// <param name="nombre">Nombre identificativo del transponder.</param>
    /// <param name="enlaceSubida">Frecuencia de enlace de subida.</param>
    /// <param name="enlaceBajada">Frecuencia de enlace de bajada.</param>
    /// <param name="modo">Modo de operación.</param>
    /// <param name="invertido">Indica si invierte la banda lateral.</param>
    /// <exception cref="ArgumentException">Si el nombre está vacío.</exception>
    public TransponderSatelite(
        string nombre,
        Frecuencia enlaceSubida,
        Frecuencia enlaceBajada,
        ModoOperacion modo,
        bool invertido)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new ArgumentException(
                "El nombre del transponder no puede estar vacío.",
                nameof(nombre));
        }

        Nombre = nombre;
        EnlaceSubida = enlaceSubida;
        EnlaceBajada = enlaceBajada;
        Modo = modo;
        Invertido = invertido;
    }

    /// <summary>
    /// Devuelve una representación textual del transponder.
    /// </summary>
    public override string ToString()
    {
        string invertidoTexto = Invertido ? " (invertido)" : string.Empty;
        return $"{Nombre}: ↑{EnlaceSubida} ↓{EnlaceBajada} [{Modo}]{invertidoTexto}";
    }
}
