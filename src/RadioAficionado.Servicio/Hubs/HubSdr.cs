using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Servicio.Sdr;

namespace RadioAficionado.Servicio.Hubs;

/// <summary>Metodos que el servidor invoca en el navegador del propietario para el SDR.</summary>
public interface IClienteHubSdr
{
    /// <summary>Estado del SDR (fuente, receptores virtuales, grabacion, invitados).</summary>
    /// <param name="estado">Estado.</param>
    Task Estado(EstadoSdrDto estado);

    /// <summary>Linea de espectro con frecuencias absolutas.</summary>
    /// <param name="linea">Linea.</param>
    Task Espectro(EspectroLocalSdrDto linea);

    /// <summary>Audio demodulado de un receptor virtual (PCM de 16 bits mono).</summary>
    /// <param name="audio">Audio.</param>
    Task Audio(AudioLocalSdrDto audio);

    /// <summary>Aviso para el usuario (degradacion por carga, perdida de muestras, senal encontrada, disco lleno).</summary>
    /// <param name="texto">Texto.</param>
    Task Aviso(string texto);

    /// <summary>Un mensaje digital decodificado del audio de un receptor virtual.</summary>
    /// <param name="canalId">Receptor.</param>
    /// <param name="texto">Texto del mensaje.</param>
    /// <param name="frecuenciaAudioHz">Frecuencia de audio.</param>
    /// <param name="snr">Relacion senal a ruido.</param>
    Task Decodificacion(int canalId, string texto, int frecuenciaAudioHz, int snr);
}

/// <summary>
/// Hub local del SDR. Solo el servidor emite: los clientes no pueden invocar nada (todas las acciones van por la API local protegida).
/// Lo protege el middleware de proteccion local (Host y Origin). No tiene efecto sobre el hardware.
/// </summary>
public sealed class HubSdr : Hub<IClienteHubSdr>
{
}
