using System.Text.RegularExpressions;

namespace RadioAficionado.PruebasHardware.Modelo;

/// <summary>
/// Catalogo de pruebas con identificadores estables (HW-ENT, HW-RIG, HW-PTT, HW-SDR, HW-MOV, HW-E2E y HW-TNC).
/// </summary>
/// <remarks>
/// Un identificador nunca se reutiliza: si una prueba se retira, su id pasa a <see cref="IdsRetirados"/>. Las pruebas HW-PTT-07,
/// HW-E2E-05, HW-TNC-01 y HW-TNC-02 son ampliaciones respecto a la tabla del PRP (latencia de PTT, corte de red del movil
/// con PTT, y TNC por KISS).
/// </remarks>
public static class CatalogoPruebas
{
    private static readonly Regex _formatoId = new(@"^HW-(ENT|RIG|PTT|SDR|MOV|E2E|TNC)-\d{2}$", RegexOptions.Compiled);

    /// <summary>Identificadores retirados que no se pueden volver a usar.</summary>
    public static IReadOnlySet<string> IdsRetirados { get; } = new HashSet<string>();

    /// <summary>Todas las pruebas.</summary>
    public static IReadOnlyList<DefinicionPrueba> Todas { get; } = Construir();

    /// <summary>True si el identificador tiene el formato valido.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>True si es valido.</returns>
    public static bool IdValido(string id) => !string.IsNullOrWhiteSpace(id) && _formatoId.IsMatch(id);

    /// <summary>Busca una prueba por identificador.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>La definicion o null.</returns>
    public static DefinicionPrueba? Buscar(string id)
        => Todas.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Pruebas de un escenario, en orden.</summary>
    /// <param name="escenario">Escenario.</param>
    /// <returns>Lista de pruebas.</returns>
    public static IReadOnlyList<DefinicionPrueba> DeEscenario(EscenarioPrueba escenario)
        => Todas.Where(d => d.Escenario == escenario && d.Id != IdLarga).ToList();

    /// <summary>Identificador de la prueba de larga duracion: solo se ejecuta con <c>--larga</c> y nunca forma parte de un escenario normal.</summary>
    public const string IdLarga = "HW-RIG-10";

    /// <summary>Prefijo del identificador de un escenario.</summary>
    /// <param name="escenario">Escenario.</param>
    /// <returns>Por ejemplo HW-RIG.</returns>
    public static string Prefijo(EscenarioPrueba escenario) => escenario switch
    {
        EscenarioPrueba.Entorno => "HW-ENT",
        EscenarioPrueba.Rig => "HW-RIG",
        EscenarioPrueba.Ptt => "HW-PTT",
        EscenarioPrueba.Sdr => "HW-SDR",
        EscenarioPrueba.Movil => "HW-MOV",
        EscenarioPrueba.E2E => "HW-E2E",
        _ => "HW-TNC"
    };

    private static DefinicionPrueba D(string id, EscenarioPrueba e, string t, string ten, string accion, string esperado, TipoPrueba tipo,
        bool tx = false, bool extra = false, double tope = 2)
        => new(id, e, t, ten, accion, esperado, tipo, tx, extra, tope);

    private static IReadOnlyList<DefinicionPrueba> Construir()
    {
        const EscenarioPrueba ent = EscenarioPrueba.Entorno;
        const EscenarioPrueba rig = EscenarioPrueba.Rig;
        const EscenarioPrueba ptt = EscenarioPrueba.Ptt;
        const EscenarioPrueba sdr = EscenarioPrueba.Sdr;
        const EscenarioPrueba mov = EscenarioPrueba.Movil;
        const EscenarioPrueba e2e = EscenarioPrueba.E2E;
        const EscenarioPrueba tnc = EscenarioPrueba.Tnc;
        const TipoPrueba au = TipoPrueba.Automatica;
        const TipoPrueba ma = TipoPrueba.Manual;
        const TipoPrueba fg = TipoPrueba.FalloGuiado;

        List<DefinicionPrueba> l = new()
        {
            D("HW-ENT-01", ent, "Motor de la radio presente y version fijada", "Radio engine present and pinned version", "Buscar rigctld y rigctl", "Version y huella coinciden con las del PRP de control de radio", au),
            D("HW-ENT-02", ent, "Puertos serie y dispositivos de audio detectados", "Serial ports and audio devices detected", "Listar puertos serie y audio", "Lista con al menos el de la radio", au),
            D("HW-ENT-03", ent, "Receptor SDR y controladores", "SDR receiver and drivers", "Cargar SoapySDR y listar dispositivos", "Dispositivo listado", au),
            D("HW-ENT-04", ent, "Emulador Android y adb", "Android emulator and adb", "Buscar adb y emulator", "Emulador arrancable", au),
            D("HW-ENT-05", ent, "Virtualizacion activa", "Virtualization enabled", "Comprobar KVM, Hyper-V o HAXM", "Sin error de aceleracion", au),

            D("HW-RIG-01", rig, "Conectar con el perfil y probar CAT", "Connect with the profile and test CAT", "Conectar y leer el estado", "Frecuencia leida en menos de 5 s", au),
            D("HW-RIG-02", rig, "Cambiar frecuencia desde la app", "Change frequency from the app", "50 cambios de frecuencia con lectura de comprobacion", "Radio y app coinciden; p95 menor de 500 ms", au),
            D("HW-RIG-03", rig, "Cambiar modo y banda", "Change mode and band", "Cambiar modo y banda y leer", "La radio refleja el cambio", au),
            D("HW-RIG-04", rig, "Leer S-meter, SWR y ALC en transmision de prueba", "Read S-meter, SWR and ALC during a test transmission", "Transmitir 2 s con carga artificial y leer", "Valores plausibles, sin error", au, tx: true),
            D("HW-RIG-05", rig, "Split ninguno, radio y simulado", "Split none, radio and simulated", "Activar cada tipo de split y leer", "La frecuencia de transmision es la esperada", au),
            D("HW-RIG-06", rig, "Desenchufar el cable USB", "Unplug the USB cable", "Desenchufar y volver a enchufar", "Estado desconectado y reconexion al volver", fg),
            D("HW-RIG-07", rig, "Apagar la radio", "Switch the radio off", "Apagar y encender la radio", "Estado desconectado y reintento con espera creciente", fg),
            D("HW-RIG-08", rig, "Matar el proceso del motor", "Kill the engine process", "Terminar rigctld", "Reinicio en menos de 10 s", fg),
            D("HW-RIG-09", rig, "Puerto ocupado por otro programa", "Port in use by another program", "Abrir el puerto con otro programa", "Mensaje de puerto ocupado sin reintento en bucle", ma),
            D("HW-RIG-10", rig, "Prueba de larga duracion de 8 horas sin transmitir (solo con --larga)", "8-hour soak test without transmitting (only with --larga)", "Leer la radio durante 8 horas y registrar reconexiones, memoria y muestras perdidas", "Sin errores sin recuperar y sin crecimiento anormal de memoria", au),

            D("HW-PTT-01", ptt, "Probar PTT por orden con carga artificial", "Test PTT by command with a dummy load", "Transmitir 2 s y liberar", "Transmite 2 s como maximo y libera", au, tx: true),
            D("HW-PTT-02", ptt, "Probar PTT por DTR y por RTS", "Test PTT by DTR and RTS", "Activar cada linea 1 s", "La linea activa la radio; libera siempre", au, tx: true),
            D("HW-PTT-03", ptt, "Probar PTT por tarjeta CM108", "Test PTT by CM108 sound card", "Activar y soltar la salida de la tarjeta", "Transmite y libera; p95 de liberacion menor de 100 ms", au, tx: true),
            D("HW-PTT-04", ptt, "Probar PTT por pin de placa (Linux)", "Test PTT by board pin (Linux)", "Activar y soltar el pin", "Transmite y libera", au, tx: true),
            D("HW-PTT-05", ptt, "Cierre brusco de la app transmitiendo", "Abrupt app shutdown while transmitting", "Matar la app durante una transmision de prueba", "Al volver a abrir, PTT liberado en menos de 3 s", ma, tx: true),
            D("HW-PTT-06", ptt, "Limite de tiempo con el limite del perfil reducido a 10 s", "Time limit with the profile limit reduced to 10 s", "Reducir el limite a 10 s, transmitir y esperar", "Se libera sin intervencion a los 10 s (carga artificial); tope duro 12 s", au, tx: true, extra: true, tope: 12),
            D("HW-PTT-07", ptt, "Latencia de PTT", "PTT latency", "Ciclos de activar y liberar con tope de 2 s de transmision", "p95 menor de 200 ms", au, tx: true),

            D("HW-SDR-01", sdr, "Listar y abrir receptor", "List and open receiver", "Listar dispositivos y abrir el primero", "Abre sin error", au),
            D("HW-SDR-02", sdr, "Capturar 10 s a 2,4 Msps", "Capture 10 s at 2.4 Msps", "Capturar y contar muestras", "Muestras perdidas igual a 0 o informadas", au),
            D("HW-SDR-03", sdr, "Ganancia y ancho de banda", "Gain and bandwidth", "Cambiar ganancia y ancho de banda", "Cambios reflejados en el espectro", au),
            D("HW-SDR-04", sdr, "Emisora de referencia", "Reference station", "Medir la desviacion de una emisora de frecuencia conocida", "Desviacion en partes por millon informada", au),
            D("HW-SDR-05", sdr, "Waterfall del SDR en la app", "SDR waterfall in the app", "Abrir el waterfall en la app", "Imagen en vivo con la emisora visible", ma),
            D("HW-SDR-06", sdr, "Desconectar el receptor en caliente", "Hot-unplug the receiver", "Desenchufar el receptor", "Aviso sin cierre brusco de la app", fg),

            D("HW-MOV-01", mov, "Instalar y abrir en el emulador", "Install and open in the emulator", "Instalar la app y abrirla", "Arranca en menos de 3 s tras el primer arranque", ma),
            D("HW-MOV-02", mov, "Iniciar sesion contra la web local o publica", "Sign in against the local or public web", "Iniciar sesion en el movil", "Panel visible; sin contrasena guardada", ma),
            D("HW-MOV-03", mov, "Cambiar frecuencia desde el movil", "Change frequency from the phone", "Cambiar la frecuencia 50 veces", "p95 menor de 500 ms", ma),
            D("HW-MOV-04", mov, "PTT mantenido, soltar, bloqueo de pantalla y segundo plano", "Held PTT, release, screen lock and background", "Mantener PTT y bloquear la pantalla o enviar la app a segundo plano", "Siempre liberado; en menos de 2 s", fg, tx: true, extra: true, tope: 12),
            D("HW-MOV-05", mov, "Modo avion durante una transmision de prueba", "Airplane mode during a test transmission", "Activar modo avion con el PTT mantenido", "PTT liberado en menos de 2 s", fg, tx: true, extra: true, tope: 12),
            D("HW-MOV-06", mov, "Waterfall en bajo consumo", "Waterfall in low-power mode", "Medir el trafico con el waterfall abierto", "Trafico menor de 5 KB/s", ma),
            D("HW-MOV-07", mov, "Giro de pantalla y una mano", "Screen rotation and one-handed use", "Girar la pantalla y manejar con una mano", "Controles accesibles", ma),
            D("HW-MOV-08", mov, "Telefono fisico (si lo hay)", "Physical phone (if available)", "Repetir las pruebas en un telefono", "Mismos resultados que en el emulador", ma),

            D("HW-E2E-01", e2e, "Radio, casa, web y movil: cambio de frecuencia", "Radio, home, web and phone: frequency change", "Cambiar la frecuencia en el movil y comprobar la radio", "Coinciden los cuatro puntos", ma),
            D("HW-E2E-02", e2e, "Revocar el dispositivo desde la web", "Revoke the device from the web", "Revocar el movil en la web", "El movil pierde acceso en menos de 10 s", ma),
            D("HW-E2E-03", e2e, "Cae la conexion de casa", "Home connection drops", "Cortar la red del equipo de casa", "El movil muestra radio no disponible", ma),
            D("HW-E2E-04", e2e, "Dos clientes pidiendo PTT", "Two clients requesting PTT", "Pedir PTT desde dos clientes a la vez", "Solo uno lo obtiene", ma, tx: true),
            D("HW-E2E-05", e2e, "Corte de red del movil en mitad de una transmision de prueba", "Phone network cut in the middle of a test transmission", "Cortar la red del movil con el PTT mantenido", "PTT liberado en menos de 2 s", fg, tx: true, extra: true, tope: 12),

            D("HW-TNC-01", tnc, "Bucle KISS del TNC simulado o propio", "KISS loopback of the simulated or own TNC", "Enviar una trama KISS y leerla de vuelta", "La trama vuelve identica", au),
            D("HW-TNC-02", tnc, "TNC real por TCP KISS (solo escucha, sin transmitir)", "Real TNC over KISS TCP (listen only, no transmit)", "Conectar al TNC y escuchar 2 s", "Conexion abierta sin error", au)
        };

        return l;
    }
}
