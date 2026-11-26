using System.Globalization;

namespace RadioAficionado.PruebasHardware.Cli;

/// <summary>
/// Traductor de los mensajes de la herramienta (espanol por defecto, ingles). Una clave desconocida devuelve la propia clave: nunca
/// lanza. Todas las claves tienen los dos idiomas (lo comprueba una prueba).
/// </summary>
public sealed class Traductor
{
    private static readonly Dictionary<string, (string Es, string En)> _textos = Construir();

    /// <summary>Crea el traductor.</summary>
    /// <param name="idioma">es o en (cualquier otro valor se trata como es).</param>
    public Traductor(string idioma)
    {
        Idioma = idioma == "en" ? "en" : "es";
    }

    /// <summary>Idioma activo: es o en.</summary>
    public string Idioma { get; }

    /// <summary>Todas las claves (para las pruebas de completitud).</summary>
    public static IReadOnlyDictionary<string, (string Es, string En)> Todos => _textos;

    /// <summary>Traduce una clave con argumentos de formato (cultura invariante).</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <returns>Texto traducido.</returns>
    public string T(string clave, params object[] argumentos)
    {
        if (!_textos.TryGetValue(clave, out (string Es, string En) par))
        {
            return clave;
        }

        string plantilla = Idioma == "en" ? par.En : par.Es;
        return argumentos.Length == 0 ? plantilla : string.Format(CultureInfo.InvariantCulture, plantilla, argumentos);
    }

    private static Dictionary<string, (string, string)> Construir()
    {
        Dictionary<string, (string, string)> d = new(StringComparer.Ordinal);

        void A(string clave, string es, string en) => d[clave] = (es, en);

        // CLI
        A("cli.ayuda",
            "Uso: ra-pruebas <orden> [opciones]\n"
            + "Órdenes: entorno | rig | ptt | sdr | movil | remoto | tnc | latencia | guiada <escenario|todo> | informe | supuestos | anadir-pendientes | exportar | verificar-sello <informe.json> | catalogo [escenario]\n"
            + "Opciones: --simulado  --solo-lectura  --larga  --transmitir  --idioma es|en  --muestras N  --referencia-hz HZ  --tasa-sdr HZ  --duracion-captura S  --grabar  --reproducir CAPTURA.iq  --rig host:puerto  --resultados CARPETA  --pendientes RUTA  --sesion CARPETA  --destino RUTA  --adaptador TEXTO  --indicativo CALL  --incluir-indicativo  --incluir-registros  --incluir-capturas  --horas N\n"
            + "Seguridad: nada transmite sin --transmitir, la variable RA_HW_PERMITIR_TX=SI, el aviso y la confirmación escrita. Las credenciales nunca se aceptan como argumento.\n"
            + "Códigos de salida: 0 correcto, 1 fallo, 2 incompleto, 3 uso incorrecto, 4 abortada por seguridad.",
            "Usage: ra-pruebas <command> [options]\n"
            + "Commands: entorno | rig | ptt | sdr | movil | remoto | tnc | latencia | guiada <scenario|todo> | informe | supuestos | anadir-pendientes | exportar | verificar-sello <report.json> | catalogo [scenario]\n"
            + "Options: --simulado  --solo-lectura  --larga  --transmitir  --idioma es|en  --muestras N  --referencia-hz HZ  --tasa-sdr HZ  --duracion-captura S  --grabar  --reproducir CAPTURE.iq  --rig host:port  --resultados FOLDER  --pendientes PATH  --sesion FOLDER  --destino PATH  --adaptador TEXT  --indicativo CALL  --incluir-indicativo  --incluir-registros  --incluir-capturas  --horas N\n"
            + "Safety: nothing transmits without --transmitir, the RA_HW_PERMITIR_TX=SI variable, the warning and a typed confirmation. Credentials are never accepted as arguments.\n"
            + "Exit codes: 0 ok, 1 failure, 2 incomplete, 3 wrong usage, 4 aborted for safety.");
        A("cli.error_credenciales", "Las credenciales nunca se pasan como argumento (quedarían en el historial del terminal). Usa variables de entorno o la petición interactiva.", "Credentials are never passed as arguments (they would stay in the terminal history). Use environment variables or the interactive prompt.");
        A("cli.error_uso", "Uso incorrecto: {0}", "Wrong usage: {0}");
        A("cli.orden_desconocida", "Orden desconocida: {0}", "Unknown command: {0}");
        A("cli.escenario_desconocido", "Escenario desconocido: {0}", "Unknown scenario: {0}");
        A("cli.guiada_falta", "Indica el escenario: entorno, rig, ptt, sdr, movil, remoto, tnc o todo.", "Give the scenario: entorno, rig, ptt, sdr, movil, remoto, tnc or todo.");
        A("cli.cancelado", "Cancelado. El PTT queda liberado.", "Cancelled. PTT is released.");
        A("cli.modo_simulado", "MODO SIMULADO: se usan dispositivos simulados, no se toca hardware ni red y el informe lo marca como simulado.", "SIMULATED MODE: simulated devices are used, no hardware or network is touched and the report is marked as simulated.");
        A("cli.entorno_titulo", "Entorno de pruebas:", "Test environment:");
        A("cli.resultado", "  -> {0}: {1} | {2}{3}", "  -> {0}: {1} | {2}{3}");
        A("cli.sesion_guardada", "Resultados guardados en {0} (informe.json, informe.md, pendientes-bloque.md).", "Results saved in {0} (informe.json, informe.md, pendientes-bloque.md).");
        A("cli.aviso_sustituciones", "AVISO: {0} datos que parecían secretos (claves, tokens, direcciones IP, correos) se sustituyeron por una marca.", "WARNING: {0} values that looked like secrets (keys, tokens, IP addresses, emails) were replaced by a marker.");
        A("cli.sin_sesion", "No hay ninguna sesión de resultados. Ejecuta antes una prueba o indica --sesion.", "There is no results session. Run a test first or give --sesion.");
        A("cli.sin_pendientes", "No existe {0}.", "{0} does not exist.");
        A("cli.matriz_escrita", "Matriz de supuestos escrita en {0}.", "Assumptions matrix written to {0}.");
        A("cli.pendientes_anadido", "Sección nueva añadida al final de {0} ({1} bytes). Las líneas existentes no se han modificado.", "New section appended at the end of {0} ({1} bytes). Existing lines were not modified.");
        A("cli.exportado", "Paquete {0} creado con {1} ficheros (sin registros de la aplicación salvo --incluir-registros).", "Package {0} created with {1} files (no application logs unless --incluir-registros).");
        A("cli.sin_informe", "Indica la ruta de un informe.json válido.", "Give the path of a valid informe.json.");
        A("cli.sello_ok", "Sello correcto: el informe no se ha editado.", "Seal valid: the report has not been edited.");
        A("cli.sello_no", "Sello NO coincide: el informe se ha editado a mano o está dañado.", "Seal does NOT match: the report was edited by hand or is damaged.");
        A("cli.transmite", "transmite", "transmits");

        // Transmision
        A("tx.solo_lectura", "Modo solo lectura: las pruebas que transmiten se omiten.", "Read-only mode: tests that transmit are skipped.");
        A("tx.sin_orden", "Esta prueba transmite y no se pidió con --transmitir.", "This test transmits and --transmitir was not given.");
        A("tx.sin_variable", "Falta la variable de entorno {0}=SI que permite transmitir.", "The environment variable {0}=SI that allows transmitting is missing.");
        A("tx.aviso",
            "*** AVISO DE TRANSMISIÓN ({0}) ***\n"
            + "Esta prueba va a TRANSMITIR durante {1} s como máximo. Usa una CARGA ARTIFICIAL o la potencia mínima.\n"
            + "Transmite solo en frecuencias y con potencias que permita tu licencia.\n"
            + "El PTT se libera siempre al terminar, falle o se cancele la prueba.",
            "*** TRANSMISSION WARNING ({0}) ***\n"
            + "This test will TRANSMIT for at most {1} s. Use a DUMMY LOAD or minimum power.\n"
            + "Transmit only on frequencies and at power levels your licence allows.\n"
            + "PTT is always released at the end, whether the test fails or is cancelled.");
        A("tx.aviso_extra", "Esta prueba es una excepción de duración (tope duro de {0} s) y exige una segunda confirmación.", "This test is a duration exception (hard limit {0} s) and requires a second confirmation.");
        A("tx.pedir_frase", "Escribe {0} para continuar (otra cosa cancela):", "Type {0} to continue (anything else cancels):");
        A("tx.cancelada_usuario", "Cancelada por el usuario (sin confirmación escrita).", "Cancelled by the user (no typed confirmation).");
        A("tx.cancelada_a_medias", "Cancelada a medias: el PTT se liberó.", "Cancelled midway: PTT was released.");
        A("tx.ptt_sin_liberar", "El PTT NO quedó liberado: revisa la radio de inmediato.", "PTT was NOT released: check the radio immediately.");
        A("tx.no_activada", "No se pudo activar el PTT.", "PTT could not be activated.");

        // Manual
        A("manual.cabecera", "--- {0}: {1}", "--- {0}: {1}");
        A("manual.accion", "Acción: {0}", "Action: {0}");
        A("manual.esperado", "Resultado esperado: {0}", "Expected result: {0}");
        A("manual.pregunta", "¿Se cumple? (s = sí, n = no, o = omitir/no sé):", "Does it hold? (y = yes, n = no, o = skip/don't know):");
        A("manual.nota", "Nota (opcional):", "Note (optional):");
        A("manual.omitida", "Omitida por el usuario.", "Skipped by the user.");
        A("manual.omitida_nota", "Omitida por el usuario: {0}", "Skipped by the user: {0}");
        A("manual.no_cumple", "El usuario indica que no se cumple.", "The user reports it does not hold.");

        // Entorno
        A("ent.nombre.Hamlib", "Motor de la radio (Hamlib)", "Radio engine (Hamlib)");
        A("ent.nombre.serie", "Puertos serie", "Serial ports");
        A("ent.nombre.sdr", "Receptor SDR (SoapySDR)", "SDR receiver (SoapySDR)");
        A("ent.nombre.adb", "Android SDK (adb y emulador)", "Android SDK (adb and emulator)");
        A("ent.nombre.virt", "Virtualización", "Virtualization");
        A("ent.tiempo_agotado", "No se pudo comprobar a tiempo.", "Could not be checked in time.");
        A("ent.no_encontrado", "No encontrado.", "Not found.");
        A("ent.no_verificado", "El verificador no devolvió este elemento.", "The verifier did not return this item.");
        A("ent.hamlib_ok", "Encontrado {0} ({1}).", "Found {0} ({1}).");
        A("ent.sin_puertos", "No se detectó ningún puerto serie.", "No serial port detected.");
        A("ent.puertos_ok", "{0} puerto(s): {1}", "{0} port(s): {1}");
        A("ent.soapy_ausente", "No se puede cargar la librería SoapySDR.", "The SoapySDR library cannot be loaded.");
        A("ent.soapy_sin_dispositivos", "SoapySDR carga pero no hay ningún receptor conectado.", "SoapySDR loads but no receiver is connected.");
        A("ent.sdr_ok", "{0} receptor(es): {1}", "{0} receiver(s): {1}");
        A("ent.adb_ausente", "No se encontró adb.", "adb was not found.");
        A("ent.emulador_ausente", "Hay adb pero no el emulador de Android.", "adb is present but not the Android emulator.");
        A("ent.android_ok", "adb y emulador encontrados.", "adb and emulator found.");
        A("ent.virt_ok", "Virtualización disponible.", "Virtualization available.");
        A("ent.virt_no", "La virtualización no está disponible.", "Virtualization is not available.");
        A("ent.virt_nv", "No se puede comprobar desde aquí: no se da por buena.", "Cannot be checked from here: it is not assumed to be fine.");
        A("ent.simulado", "Simulado: no cuenta como presente.", "Simulated: it does not count as present.");
        A("inst.Hamlib.windows", "Sirve para hablar con la radio (CAT y PTT). Instala Hamlib desde github.com/Hamlib/Hamlib/releases (instalador de Windows) o copia rigctld junto a la app; también vale la copia que trae WSJT-X. Define RADIOAFICIONADO_HAMLIB_DIR si está en otra carpeta.", "Used to talk to the radio (CAT and PTT). Install Hamlib from github.com/Hamlib/Hamlib/releases (Windows installer) or copy rigctld next to the app; the copy bundled with WSJT-X also works. Set RADIOAFICIONADO_HAMLIB_DIR if it is elsewhere.");
        A("inst.Hamlib.linux", "Sirve para hablar con la radio (CAT y PTT). Instálalo con el gestor de paquetes: sudo apt install libhamlib-utils (Debian y Ubuntu) o equivalente. Añade tu usuario al grupo dialout para usar los puertos serie.", "Used to talk to the radio (CAT and PTT). Install it with the package manager: sudo apt install libhamlib-utils (Debian and Ubuntu) or equivalent. Add your user to the dialout group to use serial ports.");
        A("inst.Hamlib.macos", "Sirve para hablar con la radio (CAT y PTT). Instálalo con Homebrew: brew install hamlib.", "Used to talk to the radio (CAT and PTT). Install it with Homebrew: brew install hamlib.");
        A("inst.serie.windows", "Sirve para el CAT y el PTT por línea. Conecta el cable USB de la radio e instala su controlador (por ejemplo Silicon Labs CP210x o FTDI); comprueba el puerto COM en el Administrador de dispositivos.", "Used for CAT and line PTT. Connect the radio's USB cable and install its driver (for example Silicon Labs CP210x or FTDI); check the COM port in Device Manager.");
        A("inst.serie.linux", "Sirve para el CAT y el PTT por línea. Conecta el cable USB y añade tu usuario al grupo dialout (sudo usermod -aG dialout $USER), luego cierra sesión y vuelve a entrar.", "Used for CAT and line PTT. Connect the USB cable and add your user to the dialout group (sudo usermod -aG dialout $USER), then log out and back in.");
        A("inst.serie.macos", "Sirve para el CAT y el PTT por línea. Conecta el cable USB e instala el controlador del fabricante si el sistema no lo trae (aparece como /dev/cu.usbserial*).", "Used for CAT and line PTT. Connect the USB cable and install the maker's driver if the system lacks it (shows up as /dev/cu.usbserial*).");
        A("inst.sdr.windows", "Sirve para recibir con un SDR. Instala SoapySDR con los módulos de tu receptor (por ejemplo PothosSDR) y el controlador del dispositivo (Zadig para RTL-SDR).", "Used to receive with an SDR. Install SoapySDR with your receiver's modules (for example PothosSDR) and the device driver (Zadig for RTL-SDR).");
        A("inst.sdr.linux", "Sirve para recibir con un SDR. sudo apt install soapysdr-tools soapysdr-module-rtlsdr (o el módulo de tu receptor) y comprueba con SoapySDRUtil --find; añade las reglas udev del receptor.", "Used to receive with an SDR. sudo apt install soapysdr-tools soapysdr-module-rtlsdr (or your receiver's module) and check with SoapySDRUtil --find; add the receiver's udev rules.");
        A("inst.sdr.macos", "Sirve para recibir con un SDR. brew install soapysdr y el módulo de tu receptor (por ejemplo soapyrtlsdr); comprueba con SoapySDRUtil --find.", "Used to receive with an SDR. brew install soapysdr and your receiver's module (for example soapyrtlsdr); check with SoapySDRUtil --find.");
        A("inst.adb.windows", "Sirve para probar la app móvil en un emulador. Instala Android Studio o las herramientas de línea de órdenes del SDK y define ANDROID_HOME (platform-tools y emulator).", "Used to test the mobile app on an emulator. Install Android Studio or the SDK command-line tools and set ANDROID_HOME (platform-tools and emulator).");
        A("inst.adb.linux", "Sirve para probar la app móvil en un emulador. Instala el SDK de Android (Android Studio o cmdline-tools) y define ANDROID_HOME; sdkmanager \"platform-tools\" \"emulator\".", "Used to test the mobile app on an emulator. Install the Android SDK (Android Studio or cmdline-tools) and set ANDROID_HOME; sdkmanager \"platform-tools\" \"emulator\".");
        A("inst.adb.macos", "Sirve para probar la app móvil en un emulador. brew install --cask android-commandlinetools o Android Studio, y define ANDROID_HOME.", "Used to test the mobile app on an emulator. brew install --cask android-commandlinetools or Android Studio, and set ANDROID_HOME.");
        A("inst.virt.windows", "El emulador la necesita para ir rápido. Actívala en la BIOS (Intel VT-x o AMD-V) y habilita la plataforma Windows Hypervisor desde Características de Windows.", "The emulator needs it to run fast. Enable it in the BIOS (Intel VT-x or AMD-V) and turn on the Windows Hypervisor Platform in Windows Features.");
        A("inst.virt.linux", "El emulador la necesita para ir rápido. Activa VT-x o AMD-V en la BIOS e instala KVM (sudo apt install qemu-kvm); añade tu usuario al grupo kvm.", "The emulator needs it to run fast. Enable VT-x or AMD-V in the BIOS and install KVM (sudo apt install qemu-kvm); add your user to the kvm group.");
        A("inst.virt.macos", "El emulador usa Hypervisor.framework, incluido en macOS: no hace falta instalar nada. En Apple Silicon usa imágenes arm64.", "The emulator uses Hypervisor.framework, built into macOS: nothing to install. On Apple Silicon use arm64 images.");

        // Dispositivos
        A("dev.rig_no_generico", "No hay radio disponible.", "No radio available.");
        A("dev.rig_no", "El motor de la radio no responde en {0}:{1} ({2}). ¿Está rigctld en marcha y el puerto libre?", "The radio engine does not answer at {0}:{1} ({2}). Is rigctld running and the port free?");
        A("dev.rig_tiempo", "El motor de la radio no respondió a tiempo en {0}:{1}.", "The radio engine did not answer in time at {0}:{1}.");
        A("dev.ptt_no", "No hay dispositivo de PTT disponible para este método.", "No PTT device available for this method.");
        A("dev.gpio_sin_variable", "Define {0}=chip:linea (por ejemplo gpiochip0:17) para probar el pin.", "Set {0}=chip:line (for example gpiochip0:17) to test the pin.");
        A("dev.captura_ilegible", "No se pudo leer la captura grabada: {0}", "The recorded capture could not be read: {0}");
        A("dev.soapy_no", "SoapySDR no está disponible en este equipo.", "SoapySDR is not available on this computer.");
        A("dev.sdr_sin_dispositivos", "No hay ningún receptor SDR conectado.", "No SDR receiver connected.");
        A("dev.sdr_error", "Error al abrir el SDR: {0}", "Error opening the SDR: {0}");
        A("dev.tnc_sin_variable", "Define {0}=host:puerto para probar un TNC real por KISS TCP.", "Set {0}=host:port to test a real TNC over KISS TCP.");
        A("dev.tnc_no", "No hay TNC disponible.", "No TNC available.");

        // Fallos guiados
        A("fallo.cable.provocar", "Desenchufa el cable USB de la radio y pulsa Intro.", "Unplug the radio's USB cable and press Enter.");
        A("fallo.cable.restaurar", "Vuelve a enchufar el cable USB y pulsa Intro.", "Plug the USB cable back in and press Enter.");
        A("fallo.apagada.provocar", "Apaga la radio y pulsa Intro.", "Switch the radio off and press Enter.");
        A("fallo.apagada.restaurar", "Enciende la radio y pulsa Intro.", "Switch the radio on and press Enter.");
        A("fallo.motor.provocar", "Termina el proceso del motor (rigctld) desde el Administrador de tareas o con kill, y pulsa Intro. La app debería reiniciarlo.", "Kill the engine process (rigctld) from Task Manager or with kill, and press Enter. The app should restart it.");
        A("fallo.motor.restaurar", "Pulsa Intro cuando el motor esté de nuevo en marcha.", "Press Enter when the engine is running again.");
        A("fallo.ocupado.provocar", "Abre el puerto de la radio con otro programa y pulsa Intro.", "Open the radio's port with another program and press Enter.");
        A("fallo.ocupado.restaurar", "Cierra el otro programa y pulsa Intro.", "Close the other program and press Enter.");
        A("fallo.sdr.provocar", "Desenchufa el receptor SDR y pulsa Intro.", "Unplug the SDR receiver and press Enter.");
        A("fallo.sdr.restaurar", "Vuelve a enchufar el receptor y pulsa Intro.", "Plug the receiver back in and press Enter.");
        A("fallo.red.provocar", "Activa el modo avión del móvil (o corta su red) y pulsa Intro AL MISMO TIEMPO.", "Turn on the phone's airplane mode (or cut its network) and press Enter AT THE SAME TIME.");
        A("fallo.red.restaurar", "Restablece la red del móvil y pulsa Intro.", "Restore the phone's network and press Enter.");
        A("fallo.bloqueo.provocar", "Bloquea la pantalla del móvil con el PTT mantenido y pulsa Intro AL MISMO TIEMPO.", "Lock the phone's screen with PTT held and press Enter AT THE SAME TIME.");
        A("fallo.bloqueo.restaurar", "Desbloquea el móvil y pulsa Intro.", "Unlock the phone and press Enter.");
        A("fallo.segundo.provocar", "Envía la app al segundo plano con el PTT mantenido y pulsa Intro AL MISMO TIEMPO.", "Send the app to the background with PTT held and press Enter AT THE SAME TIME.");
        A("fallo.segundo.restaurar", "Vuelve a la app y pulsa Intro.", "Return to the app and press Enter.");
        A("fallo.casa.provocar", "Corta la conexión del equipo de casa y pulsa Intro.", "Cut the home computer's connection and press Enter.");
        A("fallo.casa.restaurar", "Restablece la conexión de casa y pulsa Intro.", "Restore the home connection and press Enter.");
        A("fallo.no_detectado", "El fallo no se detectó: la radio siguió respondiendo.", "The failure was not detected: the radio kept answering.");
        A("fallo.no_recupera", "No se recuperó en {0} s.", "Did not recover within {0} s.");
        A("fallo.pregunta_app", "¿La app mostró el estado correcto (desconectado y luego reconectado) sin cerrarse? (s/n/o):", "Did the app show the right state (disconnected, then reconnected) without closing? (y/n/o):");
        A("fallo.app_no_correcto", "La app no mostró el comportamiento esperado (según el usuario).", "The app did not show the expected behaviour (according to the user).");
        A("fallo.recuperada", "Recuperada en {0} s.", "Recovered in {0} s.");
        A("fallo.app_omitido", "La radio se recuperó en {0} s; el comportamiento de la app queda sin comprobar.", "The radio recovered in {0} s; the app's behaviour was not checked.");

        // Radio
        A("rig.lectura_lenta", "La primera lectura tardó {0} ms (máximo 5000).", "The first read took {0} ms (limit 5000).");
        A("rig.modo_no_refleja", "La radio no refleja el cambio de modo.", "The radio does not reflect the mode change.");
        A("rig.banda_no_refleja", "La radio no refleja el cambio de banda.", "The radio does not reflect the band change.");
        A("rig.lectura_error", "No se pudo leer la radio durante la transmisión: {0}", "The radio could not be read during transmission: {0}");
        A("rig.valores_implausibles", "SWR o ALC con valores implausibles.", "SWR or ALC with implausible values.");
        A("rig.swr_no_disponible", "La radio no informa de SWR (0): no disponible en este modelo.", "The radio does not report SWR (0): not available on this model.");
        A("rig.split_ninguno", "El split sigue activo tras desactivarlo.", "Split stays active after turning it off.");
        A("rig.split_radio", "La radio no refleja el split ni la frecuencia del VFO B.", "The radio does not reflect split or the VFO B frequency.");
        A("rig.split_simulado_nota", "Se comprobaron split ninguno y split de la radio; el split simulado por software se revisa en la pantalla de la app.", "Split none and radio split were checked; software-simulated split is reviewed on the app screen.");

        // PTT
        A("ptt.excede", "Transmitió {0} s, más de lo permitido.", "It transmitted {0} s, more than allowed.");
        A("ptt.limite_no_configurable", "El coordinador no permite un límite configurable: prueba no realizada.", "The coordinator does not allow a configurable limit: test not run.");
        A("ptt.no_se_libero_sola", "El PTT no se liberó solo en el tiempo máximo: la herramienta lo liberó a la fuerza.", "PTT did not release by itself within the maximum time: the tool forced the release.");
        A("ptt.libero_antes", "El PTT se liberó a los {0} s, antes del límite de 10 s.", "PTT released after {0} s, before the 10 s limit.");
        A("ptt.limite_restaurado", "Liberación automática correcta; el límite anterior ({0} s) se restauró.", "Automatic release correct; the previous limit ({0} s) was restored.");

        // Latencia
        A("lat.cumple", "p95 = {0} ms (umbral {1} ms): cumple.", "p95 = {0} ms (threshold {1} ms): meets it.");
        A("lat.no_cumple", "p95 = {0} ms (umbral {1} ms): no cumple.", "p95 = {0} ms (threshold {1} ms): does not meet it.");
        A("lat.no_concluyente", "No concluyente: {0} muestras válidas de las {1} necesarias.", "Inconclusive: {0} valid samples of the {1} needed.");
        A("lat.regresion", "REGRESIÓN: el p95 pasó de {0} ms a {1} ms (+{2} %).", "REGRESSION: p95 went from {0} ms to {1} ms (+{2} %).");

        // SDR
        A("sdr.no_abre", "El receptor no abrió.", "The receiver did not open.");
        A("sdr.sin_muestras", "No llegaron muestras del receptor.", "No samples arrived from the receiver.");
        A("sdr.perdidas", "Muestras perdidas estimadas: {0} (por recuento frente a lo esperado; el receptor no las cuenta).", "Estimated lost samples: {0} (by count against what was expected; the receiver does not count them).");
        A("sdr.sin_perdidas", "Sin pérdidas estimadas.", "No estimated losses.");
        A("sdr.espectro_manual", "Los cambios se reflejan en la potencia medida; comprueba el espectro en la app.", "Changes show in the measured power; check the spectrum in the app.");
        A("sdr.ajustes_no_reflejados", "La ganancia y el ancho de banda no cambiaron.", "Gain and bandwidth did not change.");
        A("sdr.sin_referencia", "Indica la frecuencia de una emisora conocida con --referencia-hz.", "Give the frequency of a known station with --referencia-hz.");
        A("sdr.senal_debil", "No concluyente: la señal es débil o hay varias emisoras (coherencia {0}).", "Inconclusive: the signal is weak or there are several stations (coherence {0}).");
        A("sdr.desviacion_nota", "Desviación medida: {0} ppm (positivo: la emisora aparece por encima).", "Measured deviation: {0} ppm (positive: the station appears above).");
        A("sdr.pregunta_app", "¿La app avisó de la desconexión sin cerrarse de golpe? (s/n/o):", "Did the app warn about the disconnection without closing abruptly? (y/n/o):");

        // E2E / corte
        A("e2e.web_no", "La web no está disponible ({0}): prueba no realizada. Puedes usar una instalación local de la web.", "The web is not available ({0}): test not run. You can use a local web installation.");
        A("e2e.motivo.sin_url", "sin dirección: define RA_HW_WEB_URL o usa --web", "no address: set RA_HW_WEB_URL or use --web");
        A("e2e.motivo.tiempo_agotado", "tiempo agotado", "timed out");
        A("e2e.motivo.no_responde", "no responde", "no answer");
        A("e2e.instruccion_frecuencia", "Cambia la frecuencia desde el móvil (conectado a la web) y espera 2 s.", "Change the frequency from the phone (connected to the web) and wait 2 s.");
        A("e2e.pregunta_frecuencia", "Escribe la frecuencia en kHz que muestra el móvil:", "Type the frequency in kHz shown on the phone:");
        A("e2e.sin_valor", "El valor escrito no es un número.", "The typed value is not a number.");
        A("e2e.no_coinciden", "No coinciden: la radio dice {0} kHz y el móvil {1} kHz.", "They do not match: the radio says {0} kHz and the phone {1} kHz.");
        A("corte.instr_mantener", "En el móvil, con CARGA ARTIFICIAL en la radio, mantén pulsado el PTT y pulsa Intro aquí.", "On the phone, with a DUMMY LOAD on the radio, hold PTT and press Enter here.");
        A("corte.radio_no_transmite", "La radio no transmite: el PTT del móvil no llegó a la radio.", "The radio is not transmitting: the phone's PTT did not reach the radio.");
        A("corte.no_libera", "El PTT no se liberó en {0} s: la herramienta lo liberó a la fuerza.", "PTT was not released in {0} s: the tool forced the release.");
        A("corte.libera_tarde", "El PTT tardó {0} s en liberarse (máximo 2 s).", "PTT took {0} s to release (limit 2 s).");

        // TNC
        A("tnc.real_no_bucle", "Un TNC real no recibe tramas de prueba (transmitiría): se usa HW-TNC-02, que solo escucha.", "A real TNC gets no test frames (it would transmit): HW-TNC-02 is used instead, which only listens.");
        A("tnc.no_vuelve", "La trama KISS no volvió idéntica.", "The KISS frame did not come back identical.");
        A("tnc.simulado", "TNC simulado.", "Simulated TNC.");
        A("tnc.ocupado", "El TNC está ocupado por otro programa: no se insiste.", "The TNC is busy with another program: not insisting.");
        A("tnc.error", "No se pudo conectar con el TNC: {0}", "Could not connect to the TNC: {0}");

        // Motor
        A("motor.progreso", "[{0}/{1}] {2}: {3}", "[{0}/{1}] {2}: {3}");
        A("motor.interrumpida", "Interrumpida: no se ejecutó.", "Interrupted: not run.");
        A("motor.interrumpida_usuario", "Interrumpida por el usuario: se guardan los resultados obtenidos.", "Interrupted by the user: results obtained so far are saved.");
        A("motor.sin_respuesta", "Sin respuesta: se cerró la entrada del usuario; la prueba queda pendiente.", "No answer: the user input was closed; the test stays pending.");
        A("motor.excepcion", "Error inesperado ({0}): {1}", "Unexpected error ({0}): {1}");

        // Larga
        A("larga.sdr_medido", "Muestras perdidas medidas por recuento (estimadas).", "Lost samples measured by count (estimated).");
        A("larga.sin_sdr", "Sin receptor SDR: las muestras perdidas no se midieron.", "No SDR receiver: lost samples were not measured.");
        A("larga.interrumpida", "Interrumpida tras {0} h; se guardan las medidas obtenidas.", "Interrupted after {0} h; the measurements obtained are saved.");
        A("larga.sin_recuperar", "{0} errores y solo {1} reconexiones.", "{0} errors and only {1} reconnections.");
        A("larga.memoria_crece", "La memoria creció de forma anormal durante la prueba.", "Memory grew abnormally during the test.");

        // Resumen
        A("res.titulo", "Resumen final:", "Final summary:");
        A("res.semaforo", "Semáforo: {0}", "Traffic light: {0}");
        A("res.sem.verde", "[VERDE] todo superado", "[GREEN] all passed");
        A("res.sem.ambar", "[AMBAR] hay pruebas sin probar", "[AMBER] some tests were not run");
        A("res.sem.rojo", "[ROJO] hay pruebas falladas", "[RED] some tests failed");
        A("res.sem.simulado", "[SIMULADO] no confirma nada con hardware real", "[SIMULATED] confirms nothing on real hardware");
        A("res.cuentas", "Superadas: {0} | Falladas: {1} | No probadas: {2} | Canceladas: {3}", "Passed: {0} | Failed: {1} | Not tested: {2} | Cancelled: {3}");
        A("res.porcentaje", "Comprobaciones confirmadas con hardware real: {0} %", "Checks confirmed on real hardware: {0} %");
        A("res.simulado", "Ejecución simulada: ninguna prueba cuenta como confirmada.", "Simulated run: no test counts as confirmed.");
        A("res.falladas", "Falladas: {0}", "Failed: {0}");
        A("res.no_probadas", "No probadas: {0}", "Not tested: {0}");
        A("res.incompleta", "Verificación INCOMPLETA: {0} prueba(s) obligatoria(s) sin probar.", "Verification INCOMPLETE: {0} mandatory test(s) not run.");
        A("res.salida", "Código de salida: {0}", "Exit code: {0}");

        // Informe
        A("inf.titulo", "Informe de pruebas con hardware", "Hardware test report");
        A("inf.escenario", "Escenario", "Scenario");
        A("inf.fecha", "Fecha", "Date");
        A("inf.version", "Versión", "Version");
        A("inf.sistema", "Sistema", "System");
        A("inf.simulado", "SIMULADO: no se tocó hardware", "SIMULATED: no hardware was touched");
        A("inf.solo_lectura", "Solo lectura: se omitieron las pruebas que transmiten", "Read-only: tests that transmit were skipped");
        A("inf.sello", "Sello (huella SHA-256)", "Seal (SHA-256 fingerprint)");
        A("inf.sustituciones", "Datos sustituidos por una marca por parecer secretos: {0}", "Values replaced by a marker because they looked secret: {0}");
        A("inf.resumen", "Resumen", "Summary");
        A("inf.resultados", "Resultados", "Results");
        A("inf.estado", "Estado", "Status");
        A("inf.medidas", "Medidas", "Measurements");
        A("inf.nota", "Nota", "Note");
        A("inf.para_reabrir", "Para reabrir como tarea", "To reopen as a task");
        A("inf.ajustes", "Ajustes", "Settings");
        A("inf.error", "Mensaje de error", "Error message");
        A("est.superada", "Superada", "Passed");
        A("est.fallada", "Fallada", "Failed");
        A("est.no_probada", "No probada", "Not tested");
        A("est.cancelada", "Cancelada", "Cancelled");
        A("est.simulada", "simulada", "simulated");

        // Ficha
        A("ficha.titulo", "Ficha de compatibilidad: {0}", "Compatibility sheet: {0}");
        A("ficha.modelo_desconocido", "modelo sin identificar", "unidentified model");
        A("ficha.modelo", "Modelo", "Model");
        A("ficha.motor", "Versión del motor", "Engine version");
        A("ficha.adaptador", "Fabricante del adaptador serie o de audio", "Serial or audio adapter maker");
        A("ficha.ajustes", "Ajustes usados", "Settings used");
        A("ficha.solo_lectura", "Prueba en modo solo lectura: no se probó ninguna transmisión", "Read-only run: no transmission was tested");

        // Supuestos
        A("sup.titulo", "Matriz de supuestos de construcción", "Build assumptions matrix");
        A("sup.fuente", "Generada leyendo PENDIENTES.md (fuente única); no se mantiene una segunda lista a mano.", "Generated by reading PENDIENTES.md (single source); no second list is kept by hand.");
        A("sup.supuesto", "Supuesto", "Assumption");
        A("sup.pruebas", "Pruebas que lo comprueban", "Tests that check it");
        A("sup.estado", "Estado", "Status");
        A("sup.confirmado", "Confirmado", "Confirmed");
        A("sup.pendiente", "Pendiente", "Pending");
        A("sup.total", "Total vinculados a pruebas HW: {0}; confirmados: {1}.", "Total linked to HW tests: {0}; confirmed: {1}.");

        return d;
    }
}
