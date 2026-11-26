using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.Sdr;

/// <summary>Audio demodulado entregado por un receptor virtual.</summary>
/// <param name="CanalId">Canal de origen.</param>
/// <param name="Muestras">Audio mono en float [-1, 1] (valido durante la llamada).</param>
/// <param name="TasaHz">Tasa del audio.</param>
/// <param name="Destino">Destino al que va (altavoz, decodificador, grabacion o invitado).</param>
public readonly record struct AudioCanalSdr(int CanalId, ReadOnlyMemory<float> Muestras, int TasaHz, DestinoAudioSdr Destino);

/// <summary>Estadisticas del motor de receptores.</summary>
/// <param name="MuestrasProcesadas">Muestras IQ procesadas.</param>
/// <param name="MuestrasPerdidas">Muestras IQ perdidas porque la cola estaba llena.</param>
/// <param name="Carga">Tiempo de proceso entre tiempo real (1,0 = justo a tiempo).</param>
/// <param name="Canales">Canales activos.</param>
/// <param name="LimiteCanales">Maximo de canales admitidos ahora segun la carga.</param>
/// <param name="EspectroReducido">True si se redujo la resolucion del espectro por carga.</param>
public sealed record EstadisticasMotorSdr(long MuestrasProcesadas, long MuestrasPerdidas, double Carga, int Canales, int LimiteCanales, bool EspectroReducido);

/// <summary>Un receptor virtual dentro del motor.</summary>
public interface ICanalReceptor
{
    /// <summary>Identificador.</summary>
    int Id { get; }

    /// <summary>Configuracion actual.</summary>
    ConfiguracionCanalReceptor Configuracion { get; }

    /// <summary>Potencia de canal en dBFS (para el medidor).</summary>
    double NivelDbfs { get; }

    /// <summary>True si el silenciador deja pasar el audio.</summary>
    bool SilenciadorAbierto { get; }
}

/// <summary>
/// Motor de receptores virtuales: varios canales simultaneos sobre un mismo flujo IQ, con espectro de la senal compleja, limites segun la
/// carga y audio por destino.
/// </summary>
public interface IMotorReceptores : IAsyncDisposable
{
    /// <summary>Fuente actual (null si no hay).</summary>
    IFuenteIq? Fuente { get; }

    /// <summary>Canales activos.</summary>
    IReadOnlyList<ICanalReceptor> Canales { get; }

    /// <summary>Audio demodulado de cualquier canal.</summary>
    event Action<AudioCanalSdr>? AudioProducido;

    /// <summary>Linea de espectro con frecuencias absolutas.</summary>
    event EventHandler<LineaEspectroEventArgs>? EspectroGenerado;

    /// <summary>Se aviso algo al usuario (degradacion, rechazo, perdida).</summary>
    event Action<string>? Aviso;

    /// <summary>Asocia una fuente (iniciada o no); los canales siguen con la nueva fuente.</summary>
    /// <param name="fuente">Fuente IQ.</param>
    void AsignarFuente(IFuenteIq fuente);

    /// <summary>Crea un canal. Lanza si la configuracion no es valida, si esta fuera del ancho capturado o si se supera el limite.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>El canal creado.</returns>
    ICanalReceptor CrearCanal(ConfiguracionCanalReceptor configuracion);

    /// <summary>Cambia la configuracion de un canal sin cortar el audio.</summary>
    /// <param name="id">Canal.</param>
    /// <param name="configuracion">Nueva configuracion.</param>
    void ActualizarCanal(int id, ConfiguracionCanalReceptor configuracion);

    /// <summary>Elimina un canal y libera sus recursos.</summary>
    /// <param name="id">Canal.</param>
    /// <returns>True si existia.</returns>
    bool EliminarCanal(int id);

    /// <summary>Estadisticas actuales.</summary>
    /// <returns>Estadisticas.</returns>
    EstadisticasMotorSdr Estadisticas();
}

/// <summary>Excepcion del motor con el motivo de la regla incumplida (se mapea a HTTP 400 o 409).</summary>
public sealed class MotorSdrException : Exception
{
    /// <summary>True si es un conflicto (limite alcanzado) y no un parametro invalido.</summary>
    public bool EsConflicto { get; }

    /// <summary>Crea la excepcion.</summary>
    /// <param name="mensaje">Motivo.</param>
    /// <param name="esConflicto">True para 409.</param>
    public MotorSdrException(string mensaje, bool esConflicto = false) : base(mensaje)
    {
        EsConflicto = esConflicto;
    }
}
