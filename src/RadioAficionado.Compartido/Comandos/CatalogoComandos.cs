namespace RadioAficionado.Compartido.Comandos;

/// <summary>
/// Ambito en el que un comando esta disponible.
/// </summary>
public enum AmbitoComando
{
    /// <summary>Disponible en cualquier pantalla.</summary>
    Global = 0,

    /// <summary>Solo en la pantalla de operacion (radio, TX, QSO).</summary>
    Operacion = 1
}

/// <summary>
/// Comando de interfaz con su atajo de teclado por defecto. La reasignacion por el usuario es
/// del PRP de plataforma y accesibilidad; aqui solo se definen los valores por defecto.
/// </summary>
/// <param name="Id">Identificador estable.</param>
/// <param name="ClaveNombre">Clave i18n del nombre visible.</param>
/// <param name="Nombre">Nombre visible por defecto (espanol).</param>
/// <param name="Ambito">Ambito del comando.</param>
/// <param name="Atajo">Atajo por defecto (por ejemplo "F1" o "g l"); null si no tiene.</param>
/// <param name="Ruta">Seccion a la que navega (nombre de accion del controlador), o null si ejecuta una accion.</param>
public sealed record ComandoInterfaz(
    string Id,
    string ClaveNombre,
    string Nombre,
    AmbitoComando Ambito,
    string? Atajo,
    string? Ruta);

/// <summary>
/// Catalogo de comandos y atajos por defecto de la interfaz. Recoge los atajos que ya existen
/// en la pantalla de operacion (F1-F6 mensajes de TX, Escape para parar) y anade navegacion
/// a todos los paneles mediante secuencias "g" + letra, la ayuda con "?" y la paleta con Ctrl+K.
/// </summary>
public static class CatalogoComandos
{
    private static readonly IReadOnlyList<ComandoInterfaz> _todos = new List<ComandoInterfaz>
    {
        new("ayuda-atajos", "Cmd_AyudaAtajos", "Mostrar atajos de teclado", AmbitoComando.Global, "?", null),
        new("paleta-comandos", "Cmd_PaletaComandos", "Abrir la paleta de comandos", AmbitoComando.Global, "Ctrl+K", null),
        new("ir-operacion", "Cmd_IrOperacion", "Ir a Operación", AmbitoComando.Global, "g o", "Index"),
        new("ir-logbook", "Cmd_IrLogbook", "Ir a Logbook", AmbitoComando.Global, "g l", "Logbook"),
        new("ir-dxcluster", "Cmd_IrDxCluster", "Ir a DX Cluster", AmbitoComando.Global, "g x", "DxCluster"),
        new("ir-dxcc", "Cmd_IrDxcc", "Ir a DXCC", AmbitoComando.Global, "g d", "Dxcc"),
        new("ir-propagacion", "Cmd_IrPropagacion", "Ir a Propagación", AmbitoComando.Global, "g p", "Propagacion"),
        new("ir-activaciones", "Cmd_IrActivaciones", "Ir a POTA/SOTA", AmbitoComando.Global, "g a", "Activaciones"),
        new("ir-contest", "Cmd_IrContest", "Ir a Concursos", AmbitoComando.Global, "g c", "Contest"),
        new("ir-satelites", "Cmd_IrSatelites", "Ir a Satélites", AmbitoComando.Global, "g s", "Satelites"),
        new("ir-mapa", "Cmd_IrMapa", "Ir al Mapa de QSOs", AmbitoComando.Global, "g m", "MapaQsos"),
        new("ir-espectro", "Cmd_IrEspectro", "Ir a Espectro", AmbitoComando.Global, "g e", "Espectro"),
        new("ir-herramientas", "Cmd_IrHerramientas", "Ir a Herramientas", AmbitoComando.Global, "g h", "Herramientas"),
        new("cambiar-tema", "Cmd_CambiarTema", "Cambiar de tema", AmbitoComando.Global, "g t", null),
        new("tx-mensaje-1", "Cmd_TxMensaje1", "Transmitir mensaje 1", AmbitoComando.Operacion, "F1", null),
        new("tx-mensaje-2", "Cmd_TxMensaje2", "Transmitir mensaje 2", AmbitoComando.Operacion, "F2", null),
        new("tx-mensaje-3", "Cmd_TxMensaje3", "Transmitir mensaje 3", AmbitoComando.Operacion, "F3", null),
        new("tx-mensaje-4", "Cmd_TxMensaje4", "Transmitir mensaje 4", AmbitoComando.Operacion, "F4", null),
        new("tx-mensaje-5", "Cmd_TxMensaje5", "Transmitir mensaje 5", AmbitoComando.Operacion, "F5", null),
        new("tx-mensaje-6", "Cmd_TxMensaje6", "Transmitir mensaje 6", AmbitoComando.Operacion, "F6", null),
        new("parar-tx", "Cmd_PararTx", "Parar la transmisión", AmbitoComando.Operacion, "Escape", null)
    };

    /// <summary>Todos los comandos por defecto.</summary>
    public static IReadOnlyList<ComandoInterfaz> Todos => _todos;

    /// <summary>
    /// Comandos disponibles en un ambito (los globales siempre lo estan).
    /// </summary>
    /// <param name="ambito">Ambito de la pantalla actual.</param>
    /// <returns>Lista de comandos aplicables.</returns>
    public static IReadOnlyList<ComandoInterfaz> Disponibles(AmbitoComando ambito)
    {
        return _todos.Where(c => c.Ambito == AmbitoComando.Global || c.Ambito == ambito).ToList();
    }

    /// <summary>
    /// Busca un comando por identificador.
    /// </summary>
    /// <param name="id">Identificador.</param>
    /// <returns>El comando o null.</returns>
    public static ComandoInterfaz? ObtenerPorId(string id)
    {
        return _todos.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
    }
}
