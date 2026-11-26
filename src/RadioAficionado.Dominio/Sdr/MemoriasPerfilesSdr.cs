namespace RadioAficionado.Dominio.Sdr;

/// <summary>Memoria de frecuencia del SDR.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="FrecuenciaHz">Frecuencia en Hz.</param>
/// <param name="Modo">Modo de demodulacion.</param>
/// <param name="AnchoFiltroHz">Ancho de filtro en Hz (0 = el del modo).</param>
/// <param name="Grupo">Grupo para organizar (opcional).</param>
/// <param name="Notas">Notas (opcional).</param>
public sealed record MemoriaSdr(string Nombre, double FrecuenciaHz, ModoDemodulacion Modo, double AnchoFiltroHz = 0, string? Grupo = null, string? Notas = null);

/// <summary>Correccion de frecuencia del receptor: desvio del oscilador y desplazamiento de conversores externos.</summary>
/// <param name="Ppm">Desvio del oscilador en partes por millon (positivo si el receptor sintoniza por encima de lo pedido).</param>
/// <param name="DesplazamientoConversorHz">Frecuencia del oscilador local de un conversor o transversor externo (la frecuencia real es la sintonizada mas este valor).</param>
public sealed record CorreccionFrecuenciaSdr(double Ppm = 0.0, double DesplazamientoConversorHz = 0.0)
{
    /// <summary>Frecuencia real del centro capturado a partir de la que sintoniza el hardware.</summary>
    /// <param name="frecuenciaHardwareHz">Frecuencia pedida al hardware.</param>
    /// <returns>Frecuencia real del centro.</returns>
    public double ARealDesdeHardware(double frecuenciaHardwareHz) => (frecuenciaHardwareHz * (1.0 + (Ppm * 1e-6))) + DesplazamientoConversorHz;

    /// <summary>Frecuencia que hay que pedir al hardware para que el centro real sea la indicada.</summary>
    /// <param name="frecuenciaRealHz">Frecuencia real deseada.</param>
    /// <returns>Frecuencia para el hardware.</returns>
    public double AHardwareDesdeReal(double frecuenciaRealHz) => (frecuenciaRealHz - DesplazamientoConversorHz) / (1.0 + (Ppm * 1e-6));
}

/// <summary>Tipos de fuente IQ que un perfil puede seleccionar.</summary>
public enum TipoFuenteSdr
{
    /// <summary>Generador sintetico (demo y pruebas).</summary>
    Sintetica = 0,

    /// <summary>SoapySDR (receptor conectado).</summary>
    Soapy = 1,

    /// <summary>Servidor rtl_tcp.</summary>
    RtlTcp = 2,

    /// <summary>Programa externo que escribe IQ por la salida estandar.</summary>
    ProcesoExterno = 3,

    /// <summary>TCI (WebSocket).</summary>
    Tci = 4,

    /// <summary>Radio HPSDR (protocolo 1).</summary>
    Hpsdr = 5,

    /// <summary>Archivo de grabacion.</summary>
    Archivo = 6
}

/// <summary>Perfil de SDR: fuente, correcciones y receptores virtuales que se restauran juntos.</summary>
/// <param name="Nombre">Nombre del perfil.</param>
/// <param name="Fuente">Tipo de fuente.</param>
/// <param name="Parametros">Parametros de la fuente (host, puerto, ruta, argumentos de dispositivo...).</param>
/// <param name="FrecuenciaCentralHz">Frecuencia central.</param>
/// <param name="TasaHz">Tasa de muestreo.</param>
/// <param name="GananciaDb">Ganancia.</param>
/// <param name="Correccion">Correccion de frecuencia.</param>
/// <param name="Canales">Receptores virtuales.</param>
public sealed record PerfilSdr(
    string Nombre,
    TipoFuenteSdr Fuente,
    IReadOnlyDictionary<string, string> Parametros,
    double FrecuenciaCentralHz,
    double TasaHz,
    double GananciaDb,
    CorreccionFrecuenciaSdr Correccion,
    IReadOnlyList<ConfiguracionCanalReceptor> Canales);
