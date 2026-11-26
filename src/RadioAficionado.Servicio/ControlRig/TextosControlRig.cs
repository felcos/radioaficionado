using System.Globalization;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Mensaje del control de radio: un codigo estable (para que cada interfaz lo traduzca a su idioma), sus argumentos y el texto
/// ya traducido al idioma actual (espanol o ingles).
/// </summary>
/// <param name="Codigo">Codigo estable del mensaje.</param>
/// <param name="Texto">Texto en el idioma actual.</param>
/// <param name="Argumentos">Valores insertados en el texto.</param>
public sealed record MensajeRig(string Codigo, string Texto, IReadOnlyList<string> Argumentos)
{
    /// <summary>Mensaje vacio.</summary>
    public static MensajeRig Vacio { get; } = new(string.Empty, string.Empty, Array.Empty<string>());
}

/// <summary>
/// Textos del control de radio en espanol e ingles, por codigo (i18n, Art. 1).
/// </summary>
public static class TextosControlRig
{
    /// <summary>Codigos de los mensajes.</summary>
    public static class Codigos
    {
        /// <summary>Perfil inexistente.</summary>
        public const string PerfilNoEncontrado = "perfil_no_encontrado";

        /// <summary>Perfil pendiente de aprobacion.</summary>
        public const string PerfilPendiente = "perfil_pendiente";

        /// <summary>Hay que confirmar: el radio esta transmitiendo.</summary>
        public const string ConfirmarTransmitiendo = "confirmar_transmitiendo";

        /// <summary>Perfil no valido.</summary>
        public const string PerfilInvalido = "perfil_invalido";

        /// <summary>Puerto ocupado o inexistente.</summary>
        public const string PuertoOcupado = "puerto_ocupado";

        /// <summary>El motor no esta disponible.</summary>
        public const string MotorNoDisponible = "motor_no_disponible";

        /// <summary>Conectado con el motor Hamlib.</summary>
        public const string ConectadoHamlib = "conectado_hamlib";

        /// <summary>Conectado en modo respaldo (control directo).</summary>
        public const string ConectadoRespaldo = "conectado_respaldo";

        /// <summary>Conectado a un rigctld externo.</summary>
        public const string ConectadoExterno = "conectado_externo";

        /// <summary>Error al conectar.</summary>
        public const string ErrorConexion = "error_conexion";

        /// <summary>El motor arranco pero el radio no contesta.</summary>
        public const string RadioNoResponde = "radio_no_responde";

        /// <summary>Desconectado.</summary>
        public const string Desconectado = "desconectado";

        /// <summary>Hay otro radio conectado.</summary>
        public const string OtroRadioConectado = "otro_radio_conectado";

        /// <summary>Prueba de CAT correcta.</summary>
        public const string PruebaCatCorrecta = "prueba_cat_ok";

        /// <summary>Prueba de CAT fallida.</summary>
        public const string PruebaCatFallida = "prueba_cat_fallo";

        /// <summary>Prueba de PTT correcta.</summary>
        public const string PruebaPttCorrecta = "prueba_ptt_ok";

        /// <summary>Prueba de PTT fallida.</summary>
        public const string PruebaPttFallida = "prueba_ptt_fallo";

        /// <summary>Con VOX no hay PTT que probar.</summary>
        public const string PruebaPttVox = "prueba_ptt_vox";

        /// <summary>No se pudo liberar el PTT y se desconecto por seguridad.</summary>
        public const string PttNoLiberado = "ptt_no_liberado";

        /// <summary>El motor cayo y se reinicio.</summary>
        public const string MotorReiniciado = "motor_reiniciado";

        /// <summary>El motor fallo repetidamente.</summary>
        public const string MotorFallido = "motor_fallido";

        /// <summary>Importacion de perfiles correcta.</summary>
        public const string ImportacionCorrecta = "importacion_ok";

        /// <summary>Archivo de perfiles no valido.</summary>
        public const string ImportacionInvalida = "importacion_invalida";

        /// <summary>No hay radio conectado.</summary>
        public const string SinRadio = "sin_radio";

        /// <summary>No se pudo preparar el PTT por tarjeta o por pin.</summary>
        public const string PttHardwareFallo = "ptt_hardware_fallo";

        /// <summary>Prueba en seco correcta.</summary>
        public const string PruebaPttSecoCorrecta = "prueba_ptt_seco_ok";

        /// <summary>El PTT esta bloqueado: no se transmite.</summary>
        public const string PttBloqueado = "ptt_bloqueado";
    }

    private static readonly IReadOnlyDictionary<string, (string Es, string En)> _textos = new Dictionary<string, (string, string)>
    {
        [Codigos.PerfilNoEncontrado] = ("Perfil no encontrado.", "Profile not found."),
        [Codigos.PerfilPendiente] = ("El perfil esta pendiente de aprobacion en el PC de casa y no se puede usar todavia.", "The profile is awaiting approval on the home PC and cannot be used yet."),
        [Codigos.ConfirmarTransmitiendo] = ("El radio esta transmitiendo. Confirme para liberar el PTT y continuar.", "The radio is transmitting. Confirm to release PTT and continue."),
        [Codigos.PerfilInvalido] = ("El perfil no es valido: {0}", "The profile is not valid: {0}"),
        [Codigos.PuertoOcupado] = ("{0}", "{0}"),
        [Codigos.MotorNoDisponible] = ("Motor no disponible: {0}", "Engine not available: {0}"),
        [Codigos.ConectadoHamlib] = ("Conectado: {0} en {1} (motor Hamlib).", "Connected: {0} on {1} (Hamlib engine)."),
        [Codigos.ConectadoRespaldo] = ("Modo respaldo (control directo por puerto serie): {0}", "Fallback mode (direct serial control): {0}"),
        [Codigos.ConectadoExterno] = ("Conectado a rigctld externo en {0}:{1}.", "Connected to external rigctld at {0}:{1}."),
        [Codigos.ErrorConexion] = ("No se pudo conectar: {0}", "Could not connect: {0}"),
        [Codigos.RadioNoResponde] = ("El radio no responde: {0}. Compruebe que esta encendido, el puerto y la velocidad.", "The radio does not respond: {0}. Check that it is powered on, the port and the baud rate."),
        [Codigos.Desconectado] = ("Desconectado.", "Disconnected."),
        [Codigos.OtroRadioConectado] = ("Hay otro radio conectado. Desconectelo antes de probar otro perfil.", "Another radio is connected. Disconnect it before testing another profile."),
        [Codigos.PruebaCatCorrecta] = ("Prueba de CAT correcta: frecuencia {0} Hz leida en {1} ms.", "CAT test passed: frequency {0} Hz read in {1} ms."),
        [Codigos.PruebaCatFallida] = ("Prueba de CAT fallida: {0}", "CAT test failed: {0}"),
        [Codigos.PruebaPttCorrecta] = ("Prueba de PTT correcta: el radio transmitio brevemente y el PTT esta liberado.", "PTT test passed: the radio transmitted briefly and PTT is released."),
        [Codigos.PruebaPttFallida] = ("Prueba de PTT fallida: {0}. El PTT se ha liberado.", "PTT test failed: {0}. PTT has been released."),
        [Codigos.PruebaPttVox] = ("Con VOX el programa no activa el PTT: no hay nada que probar.", "With VOX the program does not key PTT: nothing to test."),
        [Codigos.PttNoLiberado] = ("No se pudo confirmar la liberacion del PTT; por seguridad se ha desconectado el radio.", "PTT release could not be confirmed; the radio was disconnected for safety."),
        [Codigos.MotorReiniciado] = ("El motor se detuvo y se ha reiniciado solo.", "The engine stopped and restarted by itself."),
        [Codigos.MotorFallido] = ("El motor ha fallado varias veces seguidas y se ha dejado de reiniciar. Puede usar el control directo (respaldo): {0}", "The engine failed several times in a row and restarts were stopped. You can use direct control (fallback): {0}"),
        [Codigos.ImportacionCorrecta] = ("Perfiles importados: {0}. Quedan pendientes de aprobacion en el PC de casa.", "Profiles imported: {0}. They are awaiting approval on the home PC."),
        [Codigos.ImportacionInvalida] = ("El archivo de perfiles no es valido: {0}", "The profiles file is not valid: {0}"),
        [Codigos.SinRadio] = ("No hay ningun radio conectado.", "No radio is connected."),
        [Codigos.PttHardwareFallo] = ("No se pudo preparar el PTT por {0}: {1}. Compruebe que el dispositivo esta conectado y que tiene permisos.", "Could not prepare PTT through {0}: {1}. Check that the device is connected and that you have permission."),
        [Codigos.PruebaPttSecoCorrecta] = ("Prueba en seco correcta: la salida se activo y se libero sin audio.", "Dry test passed: the output was activated and released without audio."),
        [Codigos.PttBloqueado] = ("El PTT esta bloqueado: no se puede transmitir hasta desactivar el bloqueo.", "PTT is locked: transmission is not allowed until the lock is turned off.")
    };

    /// <summary>Todos los codigos con texto.</summary>
    public static IReadOnlyCollection<string> CodigosConocidos => _textos.Keys.ToList();

    /// <summary>
    /// Obtiene el texto de un codigo en un idioma.
    /// </summary>
    /// <param name="codigo">Codigo del mensaje.</param>
    /// <param name="idioma">"es" o "en" (otro valor usa espanol).</param>
    /// <param name="argumentos">Valores a insertar.</param>
    /// <returns>Texto traducido.</returns>
    public static string Obtener(string codigo, string idioma, params string[] argumentos)
    {
        if (!_textos.TryGetValue(codigo, out (string Es, string En) par))
        {
            return codigo;
        }

        string plantilla = string.Equals(idioma, "en", StringComparison.OrdinalIgnoreCase) ? par.En : par.Es;
        return string.Format(CultureInfo.InvariantCulture, plantilla, argumentos.Cast<object>().ToArray());
    }

    /// <summary>
    /// Crea un mensaje en el idioma de la interfaz actual.
    /// </summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="argumentos">Valores a insertar.</param>
    /// <returns>Mensaje con codigo, argumentos y texto.</returns>
    public static MensajeRig Crear(string codigo, params string[] argumentos)
    {
        string idioma = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return new MensajeRig(codigo, Obtener(codigo, idioma, argumentos), argumentos);
    }
}
