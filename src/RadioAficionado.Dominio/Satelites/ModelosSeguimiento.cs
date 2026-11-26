using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Satelites;

/// <summary>
/// Estados de la maquina de estados del seguimiento de un satelite.
/// </summary>
public enum EstadoSeguimiento
{
    /// <summary>Sin seguimiento.</summary>
    Inactivo = 0,

    /// <summary>Preparando radio y rotor y esperando la salida del satelite.</summary>
    Preparando = 1,

    /// <summary>Corrigiendo Doppler y apuntando el rotor.</summary>
    Siguiendo = 2,

    /// <summary>Pausado por el usuario, por un fallo o por un cambio de contexto (perfil de radio, modo demo).</summary>
    Pausado = 3,

    /// <summary>Parada de emergencia: rotor detenido y transmision liberada hasta que el usuario reanude.</summary>
    Emergencia = 4,

    /// <summary>Paso terminado.</summary>
    Finalizado = 5
}

/// <summary>
/// Motivo por el que un seguimiento esta pausado o en emergencia (se muestra al usuario y se registra).
/// </summary>
public enum MotivoPausaSeguimiento
{
    /// <summary>Sin pausa.</summary>
    Ninguno = 0,

    /// <summary>Pausa pedida por el usuario.</summary>
    Usuario = 1,

    /// <summary>Parada de emergencia.</summary>
    Emergencia = 2,

    /// <summary>Fallo del radio.</summary>
    FalloRadio = 3,

    /// <summary>Fallo o falta de respuesta del rotor.</summary>
    FalloRotor = 4,

    /// <summary>Fallo del calculo orbital.</summary>
    FalloCalculo = 5,

    /// <summary>Cambio de perfil de radio durante el seguimiento.</summary>
    CambioDePerfil = 6,

    /// <summary>Modo demo o reproduccion activos.</summary>
    ModoDemo = 7,

    /// <summary>El bucle de seguimiento dejo de dar latido (vigilante independiente).</summary>
    SinLatido = 8,

    /// <summary>Cierre de la aplicacion.</summary>
    Cierre = 9
}

/// <summary>
/// Posicion objetivo del rotor. A diferencia de <see cref="Interfaces.PosicionRotador"/> admite recorridos de mas de 360 grados
/// de azimut (hasta 450) y elevaciones de hasta 180 (maniobra de flip).
/// </summary>
/// <param name="Azimut">Azimut en grados (puede superar 360 en rotores de recorrido extendido).</param>
/// <param name="Elevacion">Elevacion en grados (0 a 180 si el rotor admite flip).</param>
public readonly record struct ObjetivoRotor(double Azimut, double Elevacion);

/// <summary>
/// Limites fisicos y de seguridad del rotor. Sin limites configurados (<see cref="Configurado"/> falso) el rotor no se mueve.
/// </summary>
public sealed class LimitesRotor
{
    /// <summary>Indica que el usuario ha revisado y confirmado estos limites (obligatorio para mover el rotor).</summary>
    public bool Configurado { get; set; }

    /// <summary>Azimut minimo en grados.</summary>
    public double AzimutMinimo { get; set; }

    /// <summary>Azimut maximo en grados (360 por defecto; 450 en rotores de recorrido extendido).</summary>
    public double AzimutMaximo { get; set; } = 360.0;

    /// <summary>Elevacion minima en grados.</summary>
    public double ElevacionMinima { get; set; }

    /// <summary>Elevacion maxima en grados (90 por defecto; 180 si el rotor permite el flip por encima del cenit).</summary>
    public double ElevacionMaxima { get; set; } = 90.0;

    /// <summary>Velocidad maxima de azimut en grados por segundo (0 = sin limite de velocidad del programa).</summary>
    public double VelocidadMaximaAzimut { get; set; } = 6.0;

    /// <summary>Velocidad maxima de elevacion en grados por segundo.</summary>
    public double VelocidadMaximaElevacion { get; set; } = 6.0;

    /// <summary>El rotor tiene movimiento en azimut.</summary>
    public bool SoportaAzimut { get; set; } = true;

    /// <summary>El rotor tiene movimiento en elevacion.</summary>
    public bool SoportaElevacion { get; set; } = true;

    /// <summary>
    /// Valida la coherencia de los limites.
    /// </summary>
    /// <returns>Lista de errores (vacia si son validos).</returns>
    public IReadOnlyList<string> Validar()
    {
        List<string> errores = new();
        if (AzimutMinimo < 0.0 || AzimutMaximo > 450.0 || AzimutMinimo >= AzimutMaximo)
        {
            errores.Add("azimut");
        }

        if (ElevacionMinima < 0.0 || ElevacionMaxima > 180.0 || ElevacionMinima >= ElevacionMaxima)
        {
            errores.Add("elevacion");
        }

        if (VelocidadMaximaAzimut < 0.0 || VelocidadMaximaElevacion < 0.0)
        {
            errores.Add("velocidad");
        }

        if (!SoportaAzimut && !SoportaElevacion)
        {
            errores.Add("capacidades");
        }

        return errores;
    }
}

/// <summary>
/// Perfil del rotor: como llegar al demonio <c>rotctld</c> y capacidades.
/// </summary>
public sealed class PerfilRotor
{
    /// <summary>El usuario ha activado este rotor para el seguimiento.</summary>
    public bool Activado { get; set; }

    /// <summary>Numero de modelo de Hamlib (por ejemplo 202 para el modelo Dummy de rotores). 0 = no definido.</summary>
    public int ModeloHamlib { get; set; }

    /// <summary>Puerto serie del controlador (vacio para el modelo Dummy o redes).</summary>
    public string PuertoSerie { get; set; } = string.Empty;

    /// <summary>Velocidad del puerto serie en baudios (0 = por defecto del modelo).</summary>
    public int Baudios { get; set; }

    /// <summary>Puerto TCP local en el que escucha <c>rotctld</c> (solo 127.0.0.1).</summary>
    public int PuertoTcp { get; set; } = 4533;

    /// <summary>Ruta de <c>rotctld</c>; vacia para buscarlo junto a la aplicacion o en el PATH.</summary>
    public string RutaEjecutable { get; set; } = string.Empty;

    /// <summary>Limites y capacidades.</summary>
    public LimitesRotor Limites { get; set; } = new();

    /// <summary>Azimut de reposo al terminar el paso (sin valor por defecto: se pide al configurar).</summary>
    public double? ReposoAzimut { get; set; }

    /// <summary>Elevacion de reposo al terminar el paso.</summary>
    public double? ReposoElevacion { get; set; }
}

/// <summary>
/// Satelite favorito con filtros propios para predicciones y alertas.
/// </summary>
public sealed class FavoritoSatelite
{
    /// <summary>Numero NORAD.</summary>
    public int NumeroNorad { get; set; }

    /// <summary>Elevacion minima para este satelite (grados).</summary>
    public double ElevacionMinima { get; set; } = 5.0;

    /// <summary>Solo pasos de dia (sol sobre el horizonte en el punto medio del paso).</summary>
    public bool SoloDia { get; set; }

    /// <summary>Solo pasos de alta elevacion (45 grados o mas).</summary>
    public bool SoloAltaElevacion { get; set; }

    /// <summary>Transpondedor preferido (nombre); vacio para el recomendado.</summary>
    public string Transpondedor { get; set; } = string.Empty;
}

/// <summary>
/// Ajustes de seguimiento de satelites (todos configurables, con los valores por defecto del PRP).
/// </summary>
public sealed class ConfiguracionSeguimiento
{
    /// <summary>Elevacion minima en grados a partir de la cual empieza el seguimiento.</summary>
    public double ElevacionMinima { get; set; } = 5.0;

    /// <summary>Intervalo de actualizacion en segundos (0,2 a 10).</summary>
    public double IntervaloSegundos { get; set; } = 1.0;

    /// <summary>Paso minimo de orden de frecuencia en SSB y CW, en Hz.</summary>
    public int PasoMinimoHzSsb { get; set; } = 10;

    /// <summary>Paso minimo de orden de frecuencia en FM, en Hz.</summary>
    public int PasoMinimoHzFm { get; set; } = 100;

    /// <summary>Antelacion de la alerta de paso, en minutos.</summary>
    public int AntelacionAlertaMinutos { get; set; } = 5;

    /// <summary>Minutos antes del paso en los que se prepara el radio y se coloca el rotor.</summary>
    public int AntelacionPreparacionMinutos { get; set; } = 2;

    /// <summary>Offset de calibracion Doppler manual en Hz (se suma a las frecuencias corregidas).</summary>
    public int OffsetDopplerHz { get; set; }

    /// <summary>Desfase de tiempo del apuntado del rotor en segundos (positivo adelanta el apuntado).</summary>
    public double DesfaseTiempoRotorSegundos { get; set; }

    /// <summary>Modo solo mostrar: calcula y muestra, sin enviar ordenes al radio ni al rotor.</summary>
    public bool SoloMostrar { get; set; }

    /// <summary>Alertas de paso activadas.</summary>
    public bool AlertasActivadas { get; set; } = true;

    /// <summary>Seguimiento automatico de pasos (apagado por defecto).</summary>
    public bool SeguimientoAutomatico { get; set; }

    /// <summary>Instante UTC de la ultima confirmacion de zona de giro despejada (caduca a las 24 h).</summary>
    public DateTime? ConfirmacionZonaDespejadaUtc { get; set; }

    /// <summary>Si es true, el programa avisa de los pasos aunque no haya radio conectado.</summary>
    public bool AlertasSinRadio { get; set; } = true;

    /// <summary>Elevacion minima por defecto de las predicciones y alertas.</summary>
    public double ElevacionMinimaPredicciones { get; set; } = 5.0;

    /// <summary>Servidor de hora para comprobar el reloj (vacio = desactivado).</summary>
    public string ServidorHora { get; set; } = string.Empty;

    /// <summary>Desfase maximo del reloj en segundos para el seguimiento automatico.</summary>
    public double DesfaseRelojMaximoSegundos { get; set; } = 2.0;

    /// <summary>Descarga automatica de elementos orbitales de la fuente ya usada (CelesTrak); si se desactiva solo se usa la copia guardada y la actualizacion o importacion manual.</summary>
    public bool DescargaAutomaticaTle { get; set; } = true;

    /// <summary>Satelites favoritos con filtros.</summary>
    public List<FavoritoSatelite> Favoritos { get; set; } = new();

    /// <summary>Rotor.</summary>
    public PerfilRotor Rotor { get; set; } = new();

    /// <summary>
    /// Valida los ajustes.
    /// </summary>
    /// <returns>Lista de campos invalidos (vacia si todo es correcto).</returns>
    public IReadOnlyList<string> Validar()
    {
        List<string> errores = new();
        if (ElevacionMinima < 0.0 || ElevacionMinima > 90.0)
        {
            errores.Add(nameof(ElevacionMinima));
        }

        if (IntervaloSegundos < 0.2 || IntervaloSegundos > 10.0)
        {
            errores.Add(nameof(IntervaloSegundos));
        }

        if (PasoMinimoHzSsb < 1 || PasoMinimoHzSsb > 10000)
        {
            errores.Add(nameof(PasoMinimoHzSsb));
        }

        if (PasoMinimoHzFm < 1 || PasoMinimoHzFm > 10000)
        {
            errores.Add(nameof(PasoMinimoHzFm));
        }

        if (AntelacionAlertaMinutos < 0 || AntelacionAlertaMinutos > 240)
        {
            errores.Add(nameof(AntelacionAlertaMinutos));
        }

        if (AntelacionPreparacionMinutos < 0 || AntelacionPreparacionMinutos > 30)
        {
            errores.Add(nameof(AntelacionPreparacionMinutos));
        }

        if (Math.Abs(OffsetDopplerHz) > 100000)
        {
            errores.Add(nameof(OffsetDopplerHz));
        }

        if (Math.Abs(DesfaseTiempoRotorSegundos) > 60.0)
        {
            errores.Add(nameof(DesfaseTiempoRotorSegundos));
        }

        if (Rotor.Activado)
        {
            if (Rotor.PuertoTcp < 1 || Rotor.PuertoTcp > 65535)
            {
                errores.Add("Rotor.PuertoTcp");
            }

            foreach (string error in Rotor.Limites.Validar())
            {
                errores.Add("Rotor.Limites." + error);
            }
        }

        foreach (FavoritoSatelite favorito in Favoritos)
        {
            if (favorito.NumeroNorad <= 0 || favorito.ElevacionMinima < 0.0 || favorito.ElevacionMinima > 90.0)
            {
                errores.Add("Favoritos");
                break;
            }
        }

        return errores;
    }

    /// <summary>
    /// Paso minimo de orden de frecuencia segun el modo del transpondedor.
    /// </summary>
    /// <param name="modo">Modo de operacion.</param>
    /// <returns>Paso minimo en Hz.</returns>
    public int PasoMinimoPara(ModoOperacion modo)
    {
        return modo == ModoOperacion.FM ? PasoMinimoHzFm : PasoMinimoHzSsb;
    }

    /// <summary>
    /// Indica si la confirmacion de zona de giro despejada sigue vigente (menos de 24 h).
    /// </summary>
    /// <param name="ahoraUtc">Instante actual UTC.</param>
    /// <returns>True si esta vigente.</returns>
    public bool ConfirmacionVigente(DateTime ahoraUtc)
    {
        return ConfirmacionZonaDespejadaUtc.HasValue
            && ahoraUtc - ConfirmacionZonaDespejadaUtc.Value < TimeSpan.FromHours(24)
            && ahoraUtc >= ConfirmacionZonaDespejadaUtc.Value;
    }
}

/// <summary>
/// Resuelve la ubicacion del observador a partir de la configuracion de la estacion.
/// </summary>
public static class UbicacionEstacion
{
    /// <summary>
    /// Obtiene las coordenadas de la estacion: las exactas si estan fijadas y, si no, el centro del localizador Maidenhead.
    /// </summary>
    /// <param name="estacion">Configuracion de la estacion.</param>
    /// <returns>Coordenadas, o null si no hay ubicacion valida configurada.</returns>
    public static Coordenadas? Resolver(ConfiguracionEstacion? estacion)
    {
        if (estacion is null)
        {
            return null;
        }

        if (estacion.LatitudEstacion.HasValue && estacion.LongitudEstacion.HasValue
            && Math.Abs(estacion.LatitudEstacion.Value) <= 90.0 && Math.Abs(estacion.LongitudEstacion.Value) <= 180.0)
        {
            return new Coordenadas(estacion.LatitudEstacion.Value, estacion.LongitudEstacion.Value);
        }

        if (string.IsNullOrWhiteSpace(estacion.Localizador))
        {
            return null;
        }

        try
        {
            return new Localizador(estacion.Localizador).ObtenerCoordenadas();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
