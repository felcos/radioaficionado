namespace RadioAficionado.Dominio.Sdr;

/// <summary>Modo de demodulacion de un receptor virtual.</summary>
public enum ModoDemodulacion
{
    /// <summary>Modulacion de amplitud (envolvente con eliminacion de la continua).</summary>
    Am = 0,

    /// <summary>FM de banda estrecha (desviacion tipica 5 kHz).</summary>
    FmEstrecha = 1,

    /// <summary>FM de banda ancha (radiodifusion, desviacion 75 kHz) con desenfasis.</summary>
    FmAncha = 2,

    /// <summary>Banda lateral superior.</summary>
    Usb = 3,

    /// <summary>Banda lateral inferior.</summary>
    Lsb = 4,

    /// <summary>Telegrafia (portadora desplazada por un tono de escucha).</summary>
    Cw = 5
}

/// <summary>Destinos del audio de un receptor virtual (se combinan).</summary>
[Flags]
public enum DestinoAudioSdr
{
    /// <summary>Sin destino: el receptor solo mide y marca.</summary>
    Ninguno = 0,

    /// <summary>Salida de audio local o del navegador del propietario.</summary>
    Altavoz = 1,

    /// <summary>Un decodificador digital (12 000 Hz por defecto).</summary>
    Decodificador = 2,

    /// <summary>Grabacion de audio demodulado.</summary>
    Grabacion = 4,

    /// <summary>Audio de un invitado.</summary>
    Invitado = 8
}

/// <summary>Estado de una fuente de senal IQ.</summary>
public enum EstadoFuenteIq
{
    /// <summary>Sin conexion.</summary>
    Desconectada = 0,

    /// <summary>Conectando.</summary>
    Conectando = 1,

    /// <summary>Entregando bloques.</summary>
    Activa = 2,

    /// <summary>Se perdio la conexion y se reintenta con espera creciente.</summary>
    Reintentando = 3,

    /// <summary>Error no recuperable (ver el motivo).</summary>
    Error = 4,

    /// <summary>La fuente termino (fin de un archivo).</summary>
    Finalizada = 5,

    /// <summary>En pausa (solo archivos).</summary>
    Pausada = 6
}
