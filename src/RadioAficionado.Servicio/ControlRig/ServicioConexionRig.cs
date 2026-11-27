using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rig.Conexion;
using RadioAficionado.Nativo.Rig.Decoradores;
using RadioAficionado.Nativo.Rig.Ptt;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>Estado de la conexion con el radio.</summary>
public enum EstadoConexionRig
{
    /// <summary>Sin conexion.</summary>
    Desconectado = 0,

    /// <summary>Conectando.</summary>
    Conectando = 1,

    /// <summary>Conectado.</summary>
    Conectado = 2,

    /// <summary>Fallo (por ejemplo el motor cayo repetidamente).</summary>
    Error = 3
}

/// <summary>Resultado de activar un perfil.</summary>
/// <param name="Exito">True si el radio quedo conectado.</param>
/// <param name="Resultado">Resultado de la operacion (necesita confirmacion, pendiente, no encontrado...).</param>
/// <param name="Mensaje">Mensaje para el usuario.</param>
/// <param name="ModoRespaldo">True si se conecto con el control directo (respaldo).</param>
/// <param name="Perfil">Perfil activado (null si fallo antes de conocerlo).</param>
public sealed record ResultadoActivacionRig(bool Exito, ResultadoOperacionPerfil Resultado, MensajeRig Mensaje, bool ModoRespaldo, PerfilRadio? Perfil);

/// <summary>Resultado de la prueba de CAT.</summary>
/// <param name="Exito">True si se leyo la frecuencia.</param>
/// <param name="FrecuenciaHz">Frecuencia leida.</param>
/// <param name="Modo">Modo leido.</param>
/// <param name="DuracionMs">Tiempo empleado.</param>
/// <param name="Mensaje">Mensaje para el usuario.</param>
public sealed record ResultadoPruebaCat(bool Exito, long? FrecuenciaHz, string? Modo, long DuracionMs, MensajeRig Mensaje);

/// <summary>Resultado de la prueba de PTT.</summary>
/// <param name="Exito">True si el radio transmitio y se libero.</param>
/// <param name="PttLiberado">True si se confirmo que el PTT quedo liberado.</param>
/// <param name="Mensaje">Mensaje para el usuario.</param>
/// <param name="EnSeco">True si fue una prueba en seco (sin audio, leyendo el estado de la salida).</param>
/// <param name="EstadoLeidoActivo">Estado leido de la salida mientras estaba activa (null si el dispositivo no se puede leer).</param>
/// <param name="EstadoLeidoLiberado">Estado leido de la salida tras liberar (null si no se puede leer).</param>
public sealed record ResultadoPruebaPtt(
    bool Exito,
    bool PttLiberado,
    MensajeRig Mensaje,
    bool EnSeco = false,
    bool? EstadoLeidoActivo = null,
    bool? EstadoLeidoLiberado = null);

/// <summary>Cambio de estado de la conexion.</summary>
/// <param name="Estado">Nuevo estado.</param>
/// <param name="Conectado">True si hay un radio conectado y usable.</param>
/// <param name="ModoRespaldo">True si se trabaja con el control directo (respaldo).</param>
/// <param name="Mensaje">Mensaje para el usuario.</param>
public sealed record CambioConexionRig(EstadoConexionRig Estado, bool Conectado, bool ModoRespaldo, MensajeRig Mensaje);

/// <summary>
/// Dueno unico del hardware del radio: activa un perfil (cierra del todo la conexion anterior, arranca el motor Hamlib o usa el CAT nativo
/// de respaldo), prueba CAT y PTT, y expone el control activo al resto del Servicio.
/// </summary>
/// <remarks>
/// <para>Un solo perfil activo y una sola conexion al radio. El puerto serie se comprueba antes de abrirlo para no usarlo dos veces.</para>
/// <para>Cadena de control: transverter (frecuencias) sobre split (ninguno, radio o simulado) sobre metodo de PTT sobre el cliente real.</para>
/// <para>Hasta la Fase 4 del PRP el PTT conserva el comportamiento actual: sin arbitro ni limite de 180 s; la prueba de PTT dura como maximo 2 s y libera siempre.</para>
/// </remarks>
public sealed class ServicioConexionRig : IAsyncDisposable
{
    private static readonly TimeSpan _limitePrueba = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _tiempoVerificacion;

    private readonly GestorPerfilesRadio _perfiles;
    private readonly IRepositorioPerfilesRadio _repositorio;
    private readonly ICatalogoRadios _catalogo;
    private readonly IGestorMotorRig _motor;
    private readonly IFabricaClientesRig _fabrica;
    private readonly IEnumeradorPuertos _enumeradorPuertos;
    private readonly IComprobadorPuertoSerie _comprobadorPuerto;
    private readonly RegistroDiagnosticoCat _diagnostico;
    private readonly ILogger<ServicioConexionRig>? _logger;
    private readonly ICoordinadorPtt? _coordinador;
    private readonly IFabricaControladoresPtt? _fabricaPtt;
    private readonly SemaphoreSlim _candado = new(1, 1);

    private ConexionConstruida? _conexion;
    private PerfilRadio? _perfilActivo;
    private EstadoConexionRig _estado = EstadoConexionRig.Desconectado;
    private MensajeRig _detalle = MensajeRig.Vacio;
    private bool _modoRespaldo;
    private bool _liberado;

    /// <summary>Se dispara cuando cambia el estado de la conexion.</summary>
    public event EventHandler<CambioConexionRig>? ConexionCambiada;

    /// <summary>Registro del diagnostico de CAT en vivo.</summary>
    public RegistroDiagnosticoCat Diagnostico => _diagnostico;

    /// <summary>Perfiles de radio (casos de uso).</summary>
    public GestorPerfilesRadio Perfiles => _perfiles;

    /// <summary>Control del radio activo (con transverter, split y metodo de PTT aplicados), o null si no hay conexion.</summary>
    public IControlRig? ControlRig => _conexion?.Control;

    /// <summary>Perfil activo (null si no hay ninguno conectado).</summary>
    public PerfilRadio? PerfilActivo => _perfilActivo;

    /// <summary>Arbitro y vigilante de PTT (null si no se configuro).</summary>
    public ICoordinadorPtt? Coordinador => _coordinador;

    /// <summary>Estado de la conexion.</summary>
    public EstadoConexionRig Estado => _estado;

    /// <summary>True si hay un radio conectado y usable.</summary>
    public bool Conectado => _estado == EstadoConexionRig.Conectado && _conexion?.Crudo.EstaConectado == true;

    /// <summary>True si se trabaja con el control directo (respaldo) en lugar de Hamlib.</summary>
    public bool ModoRespaldo => _modoRespaldo;

    /// <summary>Ultimo mensaje de estado.</summary>
    public MensajeRig Detalle => _detalle;

    /// <summary>Estado del motor Hamlib.</summary>
    public EstadoMotorRig EstadoMotor => _motor.Estado;

    /// <summary>True si el motor fallo y se puede ofrecer el respaldo (el perfil tiene modelo nativo).</summary>
    public bool RespaldoDisponible => _perfilActivo is not null
        && _motor.Estado == EstadoMotorRig.NoDisponible
        && !_modoRespaldo
        && _fabrica.PuedeUsarCatNativo(_perfilActivo);

    /// <summary>
    /// Crea el servicio.
    /// </summary>
    /// <param name="perfiles">Casos de uso de perfiles.</param>
    /// <param name="repositorio">Persistencia de perfiles (para el perfil activo).</param>
    /// <param name="catalogo">Catalogo de radios.</param>
    /// <param name="motor">Gestor del motor Hamlib.</param>
    /// <param name="fabrica">Fabrica de clientes (rigctld y CAT nativo).</param>
    /// <param name="enumeradorPuertos">Enumerador de puertos serie.</param>
    /// <param name="comprobadorPuerto">Comprobador de puerto libre.</param>
    /// <param name="diagnostico">Registro de diagnostico de CAT.</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="tiempoVerificacion">Tiempo maximo para que el radio conteste a la primera lectura al activar un perfil (por defecto 4 s).</param>
    /// <param name="coordinador">Arbitro y vigilante de PTT (opcional; sin el no hay limite de 180 s ni arbitraje).</param>
    /// <param name="fabricaPtt">Fabrica de controladores de PTT con hardware propio (tarjeta CM108 y pin; opcional: sin ella esos metodos no se pueden activar).</param>
    public ServicioConexionRig(
        GestorPerfilesRadio perfiles,
        IRepositorioPerfilesRadio repositorio,
        ICatalogoRadios catalogo,
        IGestorMotorRig motor,
        IFabricaClientesRig fabrica,
        IEnumeradorPuertos enumeradorPuertos,
        IComprobadorPuertoSerie comprobadorPuerto,
        RegistroDiagnosticoCat diagnostico,
        ILogger<ServicioConexionRig>? logger = null,
        TimeSpan? tiempoVerificacion = null,
        ICoordinadorPtt? coordinador = null,
        IFabricaControladoresPtt? fabricaPtt = null)
    {
        _coordinador = coordinador;
        _fabricaPtt = fabricaPtt;
        _tiempoVerificacion = tiempoVerificacion ?? TimeSpan.FromSeconds(4);
        _perfiles = perfiles ?? throw new ArgumentNullException(nameof(perfiles));
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _catalogo = catalogo ?? throw new ArgumentNullException(nameof(catalogo));
        _motor = motor ?? throw new ArgumentNullException(nameof(motor));
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _enumeradorPuertos = enumeradorPuertos ?? throw new ArgumentNullException(nameof(enumeradorPuertos));
        _comprobadorPuerto = comprobadorPuerto ?? throw new ArgumentNullException(nameof(comprobadorPuerto));
        _diagnostico = diagnostico ?? throw new ArgumentNullException(nameof(diagnostico));
        _logger = logger;

        _motor.MotorReiniciado += AlReiniciarseElMotor;
        _motor.EstadoCambiado += AlCambiarElEstadoDelMotor;
    }

    // ================================================================
    // CONSULTAS (catalogo, puertos, contexto de validacion)
    // ================================================================

    /// <summary>Devuelve el catalogo de radios.</summary>
    /// <param name="forzar">True para volver a pedirlo al motor.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Catalogo con su procedencia.</returns>
    public Task<CatalogoRadios> ObtenerCatalogoAsync(bool forzar = false, CancellationToken ct = default) => _catalogo.ObtenerAsync(forzar, ct);

    /// <summary>Lista los puertos serie con el nombre del dispositivo cuando se conoce.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Puertos.</returns>
    public Task<IReadOnlyList<PuertoDisponible>> ListarPuertosAsync(CancellationToken ct = default) => _enumeradorPuertos.ListarAsync(ct);

    /// <summary>
    /// Propone un perfil para un modelo del catalogo con los valores derivados de sus capacidades.
    /// </summary>
    /// <param name="idHamlib">Identificador del modelo (o 0 para un modelo solo del respaldo, indicando <paramref name="modeloNativo"/>).</param>
    /// <param name="nombre">Nombre del perfil.</param>
    /// <param name="modeloNativo">Nombre del modelo nativo si el modelo solo existe en el respaldo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Perfil propuesto, o null si el modelo no existe.</returns>
    public async Task<PerfilRadio?> ProponerPerfilAsync(int idHamlib, string nombre, string? modeloNativo = null, CancellationToken ct = default)
    {
        CatalogoRadios catalogo = await _catalogo.ObtenerAsync(false, ct).ConfigureAwait(false);
        ModeloCatalogo? modelo = idHamlib > 0
            ? catalogo.Buscar(idHamlib)
            : catalogo.Modelos.FirstOrDefault(m => m.IdHamlib == 0 && string.Equals(m.ModeloNativo, modeloNativo, StringComparison.OrdinalIgnoreCase));

        if (modelo is null)
        {
            return null;
        }

        CapacidadesModelo? capacidades = idHamlib > 0 ? await _catalogo.ObtenerCapacidadesAsync(idHamlib, ct).ConfigureAwait(false) : null;
        return DerivadorValoresPerfil.Proponer(modelo, capacidades, nombre);
    }

    /// <summary>Crea el contexto de validacion con el catalogo y los puertos de este equipo.</summary>
    /// <param name="esLocal">True si el perfil se crea en el PC de casa.</param>
    /// <param name="permitirPuertoVacio">True para admitir perfiles sin puerto (importados).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Contexto de validacion.</returns>
    public async Task<ContextoValidacionPerfil> ObtenerContextoValidacionAsync(bool esLocal, bool permitirPuertoVacio = false, CancellationToken ct = default)
    {
        CatalogoRadios catalogo = await _catalogo.ObtenerAsync(false, ct).ConfigureAwait(false);
        IReadOnlyList<PuertoDisponible> puertos = await _enumeradorPuertos.ListarAsync(ct).ConfigureAwait(false);
        return new ContextoValidacionPerfil(
            catalogo,
            puertos.Select(p => p.Nombre).ToList(),
            Enum.GetNames<ModeloRadio>(),
            esLocal,
            permitirPuertoVacio);
    }

    // ================================================================
    // PERFILES (guardar, eliminar, importar, exportar)
    // ================================================================

    /// <summary>Valida y guarda un perfil.</summary>
    /// <param name="perfil">Perfil.</param>
    /// <param name="esLocal">True si se crea o edita en el PC de casa.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado del guardado.</returns>
    public async Task<ResultadoGuardadoPerfil> GuardarPerfilAsync(PerfilRadio perfil, bool esLocal = true, CancellationToken ct = default)
    {
        ContextoValidacionPerfil contexto = await ObtenerContextoValidacionAsync(esLocal, false, ct).ConfigureAwait(false);
        return await _perfiles.GuardarAsync(perfil, contexto, ct).ConfigureAwait(false);
    }

    /// <summary>Aprueba un perfil pendiente (solo desde el PC de casa).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoOperacionPerfil> AprobarPerfilAsync(Guid id, CancellationToken ct = default)
    {
        ContextoValidacionPerfil contexto = await ObtenerContextoValidacionAsync(true, false, ct).ConfigureAwait(false);
        return await _perfiles.AprobarAsync(id, contexto, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Elimina un perfil. Siempre pide confirmacion; si es el activo, desconecta el radio antes de borrarlo.
    /// </summary>
    /// <param name="id">Identificador.</param>
    /// <param name="confirmado">True si el usuario ya confirmo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoOperacionPerfil> EliminarPerfilAsync(Guid id, bool confirmado, CancellationToken ct = default)
    {
        return await _perfiles.EliminarAsync(id, confirmado, () => DesconectarAsync(CancellationToken.None), ct).ConfigureAwait(false);
    }

    /// <summary>Exporta todos los perfiles como JSON (sin puertos ni credenciales).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Texto JSON.</returns>
    public async Task<string> ExportarPerfilesAsync(CancellationToken ct = default)
    {
        IReadOnlyList<PerfilRadio> perfiles = await _perfiles.ListarAsync(ct).ConfigureAwait(false);
        return ExportadorPerfilesRadio.Exportar(perfiles);
    }

    /// <summary>
    /// Importa perfiles desde JSON: quedan pendientes de aprobacion y sin puerto. Si el nombre ya existe se renombra.
    /// </summary>
    /// <param name="json">Contenido del archivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Perfiles guardados, avisos y mensaje.</returns>
    public async Task<(IReadOnlyList<PerfilRadio> Guardados, IReadOnlyList<string> Avisos, MensajeRig Mensaje)> ImportarPerfilesAsync(string json, CancellationToken ct = default)
    {
        ResultadoImportacionPerfiles leido;
        try
        {
            leido = ExportadorPerfilesRadio.Importar(json);
        }
        catch (FormatException ex)
        {
            return (Array.Empty<PerfilRadio>(), Array.Empty<string>(), TextosControlRig.Crear(TextosControlRig.Codigos.ImportacionInvalida, ex.Message));
        }

        ContextoValidacionPerfil contexto = await ObtenerContextoValidacionAsync(true, true, ct).ConfigureAwait(false);
        IReadOnlyList<PerfilRadio> existentes = await _perfiles.ListarAsync(ct).ConfigureAwait(false);
        HashSet<string> nombres = new(existentes.Select(p => p.Nombre), StringComparer.CurrentCultureIgnoreCase);

        List<PerfilRadio> guardados = new();
        List<string> avisos = new(leido.Avisos);

        foreach (PerfilRadio perfil in leido.Perfiles)
        {
            string nombre = perfil.Nombre;
            int sufijo = 1;
            while (nombres.Contains(nombre))
            {
                sufijo++;
                nombre = $"{perfil.Nombre} ({sufijo.ToString(CultureInfo.InvariantCulture)})";
            }

            ResultadoGuardadoPerfil resultado = await _perfiles.GuardarAsync(perfil with { Nombre = nombre }, contexto, ct).ConfigureAwait(false);
            if (resultado.Exito)
            {
                guardados.Add(resultado.Perfil!);
                nombres.Add(nombre);
            }
            else
            {
                avisos.Add($"'{perfil.Nombre}': {string.Join("; ", resultado.Errores.Select(e => $"{e.Campo}: {e.Motivo}"))}");
            }
        }

        return (guardados, avisos, TextosControlRig.Crear(TextosControlRig.Codigos.ImportacionCorrecta, guardados.Count.ToString(CultureInfo.InvariantCulture)));
    }

    // ================================================================
    // ACTIVAR, DESCONECTAR
    // ================================================================

    /// <summary>
    /// Activa un perfil: libera el PTT si se transmite (con confirmacion), cierra por completo la conexion anterior y abre la nueva.
    /// </summary>
    /// <param name="id">Identificador del perfil.</param>
    /// <param name="confirmado">True si el usuario confirmo (necesario si el radio esta transmitiendo).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la activacion.</returns>
    public async Task<ResultadoActivacionRig> ActivarPerfilAsync(Guid id, bool confirmado = false, CancellationToken ct = default)
    {
        PerfilRadio? perfil = await _perfiles.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (perfil is null)
        {
            return Fallo(ResultadoOperacionPerfil.NoEncontrado, TextosControlRig.Crear(TextosControlRig.Codigos.PerfilNoEncontrado), null);
        }

        return await ActivarInternoAsync(perfil, forzarNativo: false, confirmado, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Activa el ultimo perfil usado (el activo guardado). Es lo que hace la orden "Conectar" de los clientes remotos.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la activacion.</returns>
    public async Task<ResultadoActivacionRig> ActivarUltimoPerfilAsync(CancellationToken ct = default)
    {
        Guid? id = await _repositorio.ObtenerActivoAsync(ct).ConfigureAwait(false);
        if (!id.HasValue)
        {
            return Fallo(ResultadoOperacionPerfil.NoEncontrado, TextosControlRig.Crear(TextosControlRig.Codigos.PerfilNoEncontrado), null);
        }

        return await ActivarPerfilAsync(id.Value, true, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Cambia al control directo (respaldo) con el perfil activo cuando el motor Hamlib dejo de estar disponible.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la activacion.</returns>
    public async Task<ResultadoActivacionRig> ActivarRespaldoAsync(CancellationToken ct = default)
    {
        PerfilRadio? perfil = _perfilActivo;
        if (perfil is null)
        {
            return Fallo(ResultadoOperacionPerfil.NoEncontrado, TextosControlRig.Crear(TextosControlRig.Codigos.SinRadio), null);
        }

        return await ActivarInternoAsync(perfil, forzarNativo: true, true, ct).ConfigureAwait(false);
    }

    /// <summary>True mientras hay una radio simulada activa (modo demo): el radio real no se puede conectar.</summary>
    public bool ControlSimuladoActivo { get; private set; }

    /// <summary>
    /// Modo demo: cierra por completo la conexion con el radio real (libera puerto, motor y PTT) y activa una radio simulada que pasa por el
    /// mismo coordinador de PTT. Mientras dure, <see cref="ActivarPerfilAsync"/> rechaza conectar el radio real.
    /// </summary>
    /// <param name="simulado">Control simulado (nunca abre hardware).</param>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task ActivarControlSimuladoAsync(IControlRig simulado, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(simulado);
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CerrarConexionActualAsync().ConfigureAwait(false);
            _perfilActivo = null;
            ControlSimuladoActivo = true;
            ConexionConstruida conexion = new(simulado, simulado, null, false, false, MensajeRig.Vacio, () => { }, null!);
            _conexion = conexion;
            if (_coordinador is not null)
            {
                conexion.AplicarCoordinador(_coordinador);
                _coordinador.Vincular(conexion.ControlBajo);
            }

            Cambiar(EstadoConexionRig.Conectado, true, MensajeRig.Vacio);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Modo demo: cierra la radio simulada y deja el servicio desconectado (el radio real no se reconecta solo).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task DesactivarControlSimuladoAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CerrarConexionActualAsync().ConfigureAwait(false);
            ControlSimuladoActivo = false;
            _perfilActivo = null;
            Cambiar(EstadoConexionRig.Desconectado, false, TextosControlRig.Crear(TextosControlRig.Codigos.Desconectado));
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Desconecta el radio: cierra la conexion, detiene el motor y libera el puerto.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task DesconectarAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CerrarConexionActualAsync().ConfigureAwait(false);
            _perfilActivo = null;
            Cambiar(EstadoConexionRig.Desconectado, false, TextosControlRig.Crear(TextosControlRig.Codigos.Desconectado));
        }
        finally
        {
            _candado.Release();
        }
    }

    private async Task<ResultadoActivacionRig> ActivarInternoAsync(PerfilRadio perfil, bool forzarNativo, bool confirmado, CancellationToken ct)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (ControlSimuladoActivo)
            {
                // Modo demo activo: hay que salir de la demo antes de conectar la radio real.
                return Fallo(ResultadoOperacionPerfil.RequiereConfirmacion, new MensajeRig("modo_demo_activo", "Salga del modo demo antes de conectar la radio real.", Array.Empty<string>()), perfil);
            }

            if (!perfil.EsActivable)
            {
                return Fallo(ResultadoOperacionPerfil.Pendiente, TextosControlRig.Crear(TextosControlRig.Codigos.PerfilPendiente), perfil);
            }

            if (_conexion is not null)
            {
                bool transmitiendo = await EstaTransmitiendoAsync().ConfigureAwait(false);
                if (transmitiendo && !confirmado)
                {
                    return Fallo(ResultadoOperacionPerfil.RequiereConfirmacion, TextosControlRig.Crear(TextosControlRig.Codigos.ConfirmarTransmitiendo), perfil);
                }

                if (transmitiendo)
                {
                    await LiberarPttSinFallarAsync(_conexion.Control).ConfigureAwait(false);
                }
            }

            // El puerto debe quedar libre antes de abrir el nuevo.
            await CerrarConexionActualAsync().ConfigureAwait(false);
            Cambiar(EstadoConexionRig.Conectando, false, MensajeRig.Vacio);

            ResultadoConstruccion construccion = await ConstruirAsync(perfil, forzarNativo, ct).ConfigureAwait(false);
            if (construccion.Conexion is null)
            {
                Cambiar(EstadoConexionRig.Error, false, construccion.Error);
                return Fallo(ResultadoOperacionPerfil.Hecho, construccion.Error, perfil);
            }

            _conexion = construccion.Conexion;
            _perfilActivo = perfil;
            _modoRespaldo = construccion.Conexion.EsRespaldo;

            if (_coordinador is not null)
            {
                // Todo PTT pasa por el coordinador (titular unico y limite de 180 s), venga de donde venga.
                construccion.Conexion.AplicarCoordinador(_coordinador);
                _coordinador.Configurar(perfil.Ptt ?? ConfiguracionPtt.PorDefecto, perfil.MetodoPtt);
                _coordinador.Vincular(construccion.Conexion.ControlBajo);
            }

            try
            {
                await _repositorio.EstablecerActivoAsync(perfil.Id, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo guardar el perfil activo.");
            }

            Cambiar(EstadoConexionRig.Conectado, true, construccion.Conexion.Mensaje);
            return new ResultadoActivacionRig(true, ResultadoOperacionPerfil.Hecho, construccion.Conexion.Mensaje, _modoRespaldo, perfil);
        }
        catch (OperationCanceledException)
        {
            await CerrarConexionActualAsync().ConfigureAwait(false);
            Cambiar(EstadoConexionRig.Desconectado, false, TextosControlRig.Crear(TextosControlRig.Codigos.Desconectado));
            throw;
        }
        finally
        {
            _candado.Release();
        }
    }

    private static ResultadoActivacionRig Fallo(ResultadoOperacionPerfil resultado, MensajeRig mensaje, PerfilRadio? perfil)
    {
        return new ResultadoActivacionRig(false, resultado, mensaje, false, perfil);
    }

    // ================================================================
    // PRUEBAS DE CAT Y PTT
    // ================================================================

    /// <summary>
    /// Prueba el CAT: lee la frecuencia y devuelve exito o el motivo del fallo en menos de 5 s. Si el perfil es el activo usa la conexion
    /// actual; si no hay radio conectado abre una conexion temporal; si hay otro radio conectado, lo rechaza.
    /// </summary>
    /// <param name="perfil">Perfil a probar (guardado o borrador).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la prueba.</returns>
    public async Task<ResultadoPruebaCat> ProbarCatAsync(PerfilRadio perfil, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        Stopwatch reloj = Stopwatch.StartNew();

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_limitePrueba);

            ControlParaPrueba prueba = await ObtenerControlParaPruebaAsync(perfil, limite.Token).ConfigureAwait(false);
            if (prueba.Control is null)
            {
                return new ResultadoPruebaCat(false, null, null, reloj.ElapsedMilliseconds, prueba.Error);
            }

            try
            {
                EstadoRig estado = await prueba.Control.ObtenerEstadoAsync(limite.Token).ConfigureAwait(false);
                long ms = reloj.ElapsedMilliseconds;
                return new ResultadoPruebaCat(true, estado.Frecuencia.Hz, estado.SubModo?.ToString() ?? estado.Modo.ToString(), ms,
                    TextosControlRig.Crear(TextosControlRig.Codigos.PruebaCatCorrecta,
                        estado.Frecuencia.Hz.ToString(CultureInfo.InvariantCulture), ms.ToString(CultureInfo.InvariantCulture)));
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return new ResultadoPruebaCat(false, null, null, reloj.ElapsedMilliseconds,
                    TextosControlRig.Crear(TextosControlRig.Codigos.PruebaCatFallida, "timeout (5 s)"));
            }
            catch (Exception ex)
            {
                return new ResultadoPruebaCat(false, null, null, reloj.ElapsedMilliseconds,
                    TextosControlRig.Crear(TextosControlRig.Codigos.PruebaCatFallida, ex.Message));
            }
            finally
            {
                await prueba.Limpiar().ConfigureAwait(false);
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>
    /// Prueba el PTT: transmite brevemente (entre 100 y 2000 ms) y libera SIEMPRE, aunque la prueba falle. Si no se puede confirmar
    /// la liberacion, desconecta el radio por seguridad. La prueba pasa por el coordinador de PTT (limite, bloqueo y registro).
    /// </summary>
    /// <param name="perfil">Perfil a probar.</param>
    /// <param name="duracionMs">Duracion de la transmision (se limita a 2000 ms).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <param name="enSeco">True para una prueba en seco: activa y libera la salida sin audio y lee su estado (si el dispositivo lo permite).</param>
    /// <returns>Resultado de la prueba.</returns>
    public async Task<ResultadoPruebaPtt> ProbarPttAsync(PerfilRadio perfil, int duracionMs = 500, CancellationToken ct = default, bool enSeco = false)
    {
        ArgumentNullException.ThrowIfNull(perfil);

        if (perfil.MetodoPtt == MetodoPttPerfil.Vox)
        {
            return new ResultadoPruebaPtt(false, true, TextosControlRig.Crear(TextosControlRig.Codigos.PruebaPttVox), enSeco);
        }

        if (_coordinador is { Bloqueado: true })
        {
            return new ResultadoPruebaPtt(false, true, TextosControlRig.Crear(TextosControlRig.Codigos.PttBloqueado), enSeco);
        }

        int duracion = Math.Clamp(enSeco ? Math.Min(duracionMs, 300) : duracionMs, 100, 2000);

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_limitePrueba);

            ControlParaPrueba prueba = await ObtenerControlParaPruebaAsync(perfil, limite.Token).ConfigureAwait(false);
            if (prueba.Control is null)
            {
                return new ResultadoPruebaPtt(false, true, prueba.Error, enSeco);
            }

            string? fallo = null;
            bool liberado = false;
            bool? leidoActivo = null;
            bool? leidoLiberado = null;
            try
            {
                await prueba.Control.CambiarPttAsync(true, limite.Token).ConfigureAwait(false);
                if (enSeco)
                {
                    leidoActivo = await LeerSalidaSinFallarAsync(prueba.Controlador).ConfigureAwait(false);
                }

                await Task.Delay(duracion, limite.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                fallo = ex is OperationCanceledException ? "timeout" : ex.Message;
            }
            finally
            {
                liberado = await LiberarPttSinFallarAsync(prueba.Control).ConfigureAwait(false);
                if (enSeco)
                {
                    leidoLiberado = await LeerSalidaSinFallarAsync(prueba.Controlador).ConfigureAwait(false);
                }
            }

            if (!liberado)
            {
                // No se pudo confirmar: se cierra todo para soltar las lineas del puerto.
                await prueba.Limpiar().ConfigureAwait(false);
                if (ReferenceEquals(prueba.Control, _conexion?.Control))
                {
                    await CerrarConexionActualAsync().ConfigureAwait(false);
                    _perfilActivo = null;
                    Cambiar(EstadoConexionRig.Desconectado, false, TextosControlRig.Crear(TextosControlRig.Codigos.PttNoLiberado));
                }

                return new ResultadoPruebaPtt(false, false, TextosControlRig.Crear(TextosControlRig.Codigos.PttNoLiberado), enSeco, leidoActivo, leidoLiberado);
            }

            await prueba.Limpiar().ConfigureAwait(false);

            if (fallo is not null)
            {
                return new ResultadoPruebaPtt(false, true, TextosControlRig.Crear(TextosControlRig.Codigos.PruebaPttFallida, fallo), enSeco, leidoActivo, leidoLiberado);
            }

            MensajeRig correcto = TextosControlRig.Crear(enSeco ? TextosControlRig.Codigos.PruebaPttSecoCorrecta : TextosControlRig.Codigos.PruebaPttCorrecta);
            return new ResultadoPruebaPtt(true, true, correcto, enSeco, leidoActivo, leidoLiberado);
        }
        finally
        {
            _candado.Release();
        }
    }

    private static async Task<bool?> LeerSalidaSinFallarAsync(IControladorPtt? controlador)
    {
        if (controlador is null)
        {
            return null;
        }

        try
        {
            using CancellationTokenSource corto = new(TimeSpan.FromSeconds(1));
            return await controlador.LeerActivoAsync(corto.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<ControlParaPrueba> ObtenerControlParaPruebaAsync(PerfilRadio perfil, CancellationToken ct)
    {
        if (_perfilActivo?.Id == perfil.Id && Conectado && _conexion is not null)
        {
            return new ControlParaPrueba(_conexion.Control, () => Task.CompletedTask, MensajeRig.Vacio, _conexion.Controlador);
        }

        if (Conectado)
        {
            return new ControlParaPrueba(null, () => Task.CompletedTask, TextosControlRig.Crear(TextosControlRig.Codigos.OtroRadioConectado));
        }

        if (!perfil.EsActivable)
        {
            return new ControlParaPrueba(null, () => Task.CompletedTask, TextosControlRig.Crear(TextosControlRig.Codigos.PerfilPendiente));
        }

        ResultadoConstruccion construccion = await ConstruirAsync(perfil, false, ct, verificar: false).ConfigureAwait(false);
        if (construccion.Conexion is null)
        {
            return new ControlParaPrueba(null, () => Task.CompletedTask, construccion.Error);
        }

        ConexionConstruida temporal = construccion.Conexion;
        ICoordinadorPtt? coordinador = _coordinador;
        if (coordinador is not null)
        {
            // Tambien la prueba pasa por el coordinador (limite, bloqueo y registro), vinculado solo mientras dura.
            temporal.AplicarCoordinador(coordinador);
            coordinador.Configurar(perfil.Ptt ?? ConfiguracionPtt.PorDefecto, perfil.MetodoPtt);
            coordinador.Vincular(temporal.ControlBajo);
        }

        return new ControlParaPrueba(temporal.Control, async () =>
        {
            coordinador?.Vincular(null);
            await temporal.DisposeAsync().ConfigureAwait(false);
            await _motor.DetenerAsync().ConfigureAwait(false);
        }, MensajeRig.Vacio, temporal.Controlador);
    }

    // ================================================================
    // CONSTRUCCION DE LA CONEXION
    // ================================================================

    private async Task<ResultadoConstruccion> ConstruirAsync(PerfilRadio perfil, bool forzarNativo, CancellationToken ct, bool verificar = true)
    {
        ContextoValidacionPerfil contexto = await ObtenerContextoValidacionAsync(true, false, ct).ConfigureAwait(false);
        IReadOnlyList<ErrorPerfil> errores = new ValidadorPerfilRadio().Validar(perfil, contexto);
        if (errores.Count > 0)
        {
            string detalle = string.Join("; ", errores.Select(e => $"{e.Campo}: {e.Motivo}"));
            return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.PerfilInvalido, detalle));
        }

        if (perfil.TipoConexion == TipoConexionPerfil.RigctldExterno)
        {
            return await ConectarExternoAsync(perfil, ct).ConfigureAwait(false);
        }

        MensajeRig? ocupado = ComprobarPuertos(perfil);
        if (ocupado is not null)
        {
            return ResultadoConstruccion.Falla(ocupado);
        }

        bool usarHamlib = perfil.TipoConexion == TipoConexionPerfil.Hamlib && !forzarNativo && perfil.IdModeloHamlib > 0;
        if (usarHamlib)
        {
            ResultadoArranqueMotor arranque = await _motor.IniciarAsync(perfil, ct).ConfigureAwait(false);
            if (arranque.Exito)
            {
                return await ConectarHamlibAsync(perfil, arranque.Puerto, verificar, ct).ConfigureAwait(false);
            }

            await _motor.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
            if (_fabrica.PuedeUsarCatNativo(perfil) && !string.IsNullOrWhiteSpace(perfil.Puerto))
            {
                _logger?.LogWarning("Motor Hamlib no disponible ({Motivo}); se usa el control directo (respaldo).", arranque.Motivo);
                string motivo = string.IsNullOrWhiteSpace(perfil.PuertoPtt)
                    ? arranque.Motivo
                    : $"{arranque.Motivo} (el respaldo no usa el puerto de PTT propio {perfil.PuertoPtt})";
                return await ConectarNativoAsync(perfil, motivo, ct).ConfigureAwait(false);
            }

            return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.MotorNoDisponible, arranque.Motivo));
        }

        if (!_fabrica.PuedeUsarCatNativo(perfil))
        {
            return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.ErrorConexion, "modelo sin control directo"));
        }

        return await ConectarNativoAsync(perfil, forzarNativo ? _motor.UltimoError ?? string.Empty : string.Empty, ct).ConfigureAwait(false);
    }

    private MensajeRig? ComprobarPuertos(PerfilRadio perfil)
    {
        List<string> puertos = new();
        if (EsPuertoSerie(perfil.Puerto))
        {
            puertos.Add(perfil.Puerto);
        }

        if (perfil.MetodoPtt is MetodoPttPerfil.Dtr or MetodoPttPerfil.Rts
            && !string.IsNullOrWhiteSpace(perfil.PuertoPtt)
            && !string.Equals(perfil.PuertoPtt, perfil.Puerto, StringComparison.OrdinalIgnoreCase))
        {
            puertos.Add(perfil.PuertoPtt);
        }

        foreach (string puerto in puertos)
        {
            string? motivo = _comprobadorPuerto.ComprobarLibre(puerto);
            if (motivo is not null)
            {
                return TextosControlRig.Crear(TextosControlRig.Codigos.PuertoOcupado, motivo);
            }
        }

        return null;
    }

    private static bool EsPuertoSerie(string puerto) => !string.IsNullOrWhiteSpace(puerto) && !puerto.Contains(':', StringComparison.Ordinal);

    private async Task<ResultadoConstruccion> ConectarHamlibAsync(PerfilRadio perfil, int puertoTcp, bool verificar, CancellationToken ct)
    {
        IControlRig crudo = _fabrica.CrearRigctld(perfil);
        try
        {
            await crudo.ConectarAsync("127.0.0.1", puertoTcp, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await crudo.DisposeAsync().ConfigureAwait(false);
            await _motor.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
            return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.ErrorConexion, ex.Message));
        }

        if (verificar)
        {
            // rigctld escucha aunque no consiga abrir el radio (y su salida llega por bloques, no se puede fiar de ella): se comprueba
            // con una lectura real que el radio contesta antes de dar el perfil por activo.
            string? fallo = await VerificarLecturaAsync(crudo, ct).ConfigureAwait(false);
            if (fallo is not null)
            {
                await crudo.DisposeAsync().ConfigureAwait(false);
                await _motor.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
                return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.RadioNoResponde, fallo));
            }
        }

        MensajeRig mensaje = TextosControlRig.Crear(TextosControlRig.Codigos.ConectadoHamlib, perfil.DescripcionModelo,
            string.IsNullOrWhiteSpace(perfil.Puerto) ? "-" : perfil.Puerto);
        return await EnvolverAsync(perfil, crudo, usaMotor: true, esRespaldo: false, mensaje, ct).ConfigureAwait(false);
    }

    private async Task<string?> VerificarLecturaAsync(IControlRig crudo, CancellationToken ct)
    {
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_tiempoVerificacion);
            await crudo.ObtenerEstadoAsync(limite.Token).ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return "timeout (" + _tiempoVerificacion.TotalSeconds.ToString("F0", CultureInfo.InvariantCulture) + " s)";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private async Task<ResultadoConstruccion> ConectarNativoAsync(PerfilRadio perfil, string motivoRespaldo, CancellationToken ct)
    {
        IControlRig crudo = _fabrica.CrearCatNativo(perfil);
        try
        {
            await crudo.ConectarAsync("localhost", 0, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await crudo.DisposeAsync().ConfigureAwait(false);
            return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.ErrorConexion, ex.Message));
        }

        string detalle = string.IsNullOrWhiteSpace(motivoRespaldo)
            ? $"{perfil.DescripcionModelo} - {perfil.Puerto}"
            : $"{perfil.DescripcionModelo} - {perfil.Puerto} ({motivoRespaldo})";
        MensajeRig mensaje = TextosControlRig.Crear(TextosControlRig.Codigos.ConectadoRespaldo, detalle);
        return await EnvolverAsync(perfil, crudo, usaMotor: false, esRespaldo: true, mensaje, ct).ConfigureAwait(false);
    }

    private async Task<ResultadoConstruccion> ConectarExternoAsync(PerfilRadio perfil, CancellationToken ct)
    {
        IControlRig crudo = _fabrica.CrearRigctld(perfil);
        try
        {
            await crudo.ConectarAsync(perfil.HostRigctld, perfil.PuertoRigctld, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await crudo.DisposeAsync().ConfigureAwait(false);
            return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.ErrorConexion, ex.Message));
        }

        MensajeRig mensaje = TextosControlRig.Crear(TextosControlRig.Codigos.ConectadoExterno, perfil.HostRigctld,
            perfil.PuertoRigctld.ToString(CultureInfo.InvariantCulture));
        return await EnvolverAsync(perfil, crudo, usaMotor: false, esRespaldo: false, mensaje, ct).ConfigureAwait(false);
    }

    private async Task<ResultadoConstruccion> EnvolverAsync(PerfilRadio perfil, IControlRig crudo, bool usaMotor, bool esRespaldo, MensajeRig mensaje, CancellationToken ct)
    {
        Action quitarDiagnostico = () => { };
        if (crudo is IDiagnosticoCat diagnostico)
        {
            EventHandler<IntercambioCat> manejador = (_, intercambio) => _diagnostico.Registrar(intercambio);
            diagnostico.IntercambioRealizado += manejador;
            quitarDiagnostico = () => diagnostico.IntercambioRealizado -= manejador;
        }

        IControlRig actual;
        IControladorPtt? controlador = null;
        if (perfil.MetodoPtt is MetodoPttPerfil.TarjetaCm108 or MetodoPttPerfil.PinGpio)
        {
            // La tarjeta y el pin los activa la propia aplicacion (no el motor): nunca se sustituyen por la orden generica de la radio.
            string nombreMetodo = perfil.MetodoPtt == MetodoPttPerfil.TarjetaCm108 ? "CM108" : "GPIO";
            controlador = _fabricaPtt?.CrearHardwarePropio(perfil);
            string? fallo = controlador is null ? "metodo no disponible en este sistema" : await PrepararControladorAsync(controlador, ct).ConfigureAwait(false);
            if (fallo is not null)
            {
                quitarDiagnostico();
                if (controlador is not null)
                {
                    await controlador.DisposeAsync().ConfigureAwait(false);
                }

                await crudo.DisposeAsync().ConfigureAwait(false);
                if (usaMotor)
                {
                    await _motor.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
                }

                return ResultadoConstruccion.Falla(TextosControlRig.Crear(TextosControlRig.Codigos.PttHardwareFallo, nombreMetodo, fallo));
            }

            IControladorPtt hardware = controlador!;
            hardware.DispositivoDesconectado += (_, detalle) => AlDesconectarseElDispositivoPtt(detalle);
            actual = new ControlRigConMetodoPtt(crudo, hardware);
        }
        else
        {
            actual = new ControlRigConMetodoPtt(crudo, perfil.MetodoPtt, lineasPorMotor: usaMotor, polaridadInvertida: perfil.Ptt?.PolaridadInvertida ?? false);
        }

        ControlRigConSplit split = new(actual, perfil.Split, perfil.DesplazamientoSplitSimuladoHz);
        actual = split;

        if (perfil.DesplazamientoTransverterHz != 0)
        {
            actual = new ControlRigConTransverter(actual, perfil.DesplazamientoTransverterHz);
        }

        ConexionConstruida conexion = new(actual, crudo, split, esRespaldo, usaMotor, mensaje, quitarDiagnostico, perfil, controlador);

        try
        {
            if (perfil.Split != ModoSplit.Ninguno)
            {
                await split.AplicarAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "No se pudo aplicar el modo split del perfil.");
        }

        return ResultadoConstruccion.Correcto(conexion);
    }

    /// <summary>Pone la salida del controlador en reposo antes de usarla. Devuelve el motivo del fallo o null si todo fue bien.</summary>
    private async Task<string?> PrepararControladorAsync(IControladorPtt controlador, CancellationToken ct)
    {
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(3));
            await controlador.PonerEnReposoAsync(limite.Token).ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo poner el PTT en reposo al activar el perfil.");
            return ex is OperationCanceledException ? "timeout" : ex.Message;
        }
    }

    private void AlDesconectarseElDispositivoPtt(string detalle)
    {
        ICoordinadorPtt? coordinador = _coordinador;
        if (coordinador is null)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await coordinador.DispositivoDesconectadoAsync(detalle).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo registrar la desconexion del dispositivo de PTT.");
            }
        });
    }

    // ================================================================
    // CIERRE Y SUPERVISION DEL MOTOR
    // ================================================================

    /// <summary>Pausa entre reintentos de liberar el PTT antes de cerrar el puerto (ajustable en pruebas).</summary>
    public TimeSpan PausaReintentoLiberacionAlCerrar { get; set; } = TimeSpan.FromMilliseconds(300);

    private async Task CerrarConexionActualAsync()
    {
        ConexionConstruida? conexion = _conexion;

        if (conexion is not null && _coordinador is not null)
        {
            // Si alguien transmite, se suelta el PTT antes de cerrar el puerto.
            try
            {
                bool liberacionPendiente = _coordinador is CoordinadorPtt concreto && concreto.LiberacionPendiente;
                if (_coordinador.Transmitiendo || liberacionPendiente)
                {
                    bool confirmado = false;
                    for (int intento = 0; intento < 3 && !confirmado; intento++)
                    {
                        RespuestaPtt respuesta = await _coordinador.LiberarAsync("interno", true).ConfigureAwait(false);
                        confirmado = respuesta.Resultado == ResultadoPtt.Hecho;
                        if (!confirmado && intento < 2)
                        {
                            await Task.Delay(PausaReintentoLiberacionAlCerrar).ConfigureAwait(false);
                        }
                    }

                    if (!confirmado)
                    {
                        _logger?.LogError("No se pudo confirmar la liberacion del PTT antes de cerrar el puerto: el radio puede seguir transmitiendo.");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo soltar el PTT antes de cerrar la conexion.");
            }

            _coordinador.Vincular(null);
        }

        _conexion = null;
        _modoRespaldo = false;

        if (conexion is not null)
        {
            try
            {
                await conexion.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Error al cerrar la conexion con el radio.");
            }
        }

        await _motor.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<bool> EstaTransmitiendoAsync()
    {
        ConexionConstruida? conexion = _conexion;
        if (conexion is null || !conexion.Crudo.EstaConectado)
        {
            return false;
        }

        try
        {
            using CancellationTokenSource corto = new(TimeSpan.FromSeconds(2));
            EstadoRig estado = await conexion.Control.ObtenerEstadoAsync(corto.Token).ConfigureAwait(false);
            return estado.Transmitiendo;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Intenta liberar el PTT (hasta 2 intentos). Nunca lanza. Devuelve si se confirmo la orden.</summary>
    private async Task<bool> LiberarPttSinFallarAsync(IControlRig control)
    {
        if (_coordinador is not null && control is ControlRigConCoordinadorPtt)
        {
            // Se suelta aunque lo mantenga otro cliente (cambio de perfil o prueba): el coordinador es quien manda.
            try
            {
                RespuestaPtt respuesta = await _coordinador.LiberarAsync("interno", true).ConfigureAwait(false);
                return respuesta.Exito;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo soltar el PTT mediante el coordinador.");
                return false;
            }
        }

        for (int intento = 0; intento < 2; intento++)
        {
            try
            {
                using CancellationTokenSource corto = new(TimeSpan.FromSeconds(2));
                await control.CambiarPttAsync(false, corto.Token).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Intento {Intento} de liberar el PTT fallido.", intento + 1);
            }
        }

        return false;
    }

    private void AlReiniciarseElMotor(object? remitente, int puerto)
    {
        _ = ReconectarTrasReinicioAsync(puerto);
    }

    private async Task ReconectarTrasReinicioAsync(int puerto)
    {
        try
        {
            ConexionConstruida? conexion = _conexion;
            if (conexion is null || !conexion.UsaMotor)
            {
                return;
            }

            await conexion.Crudo.ConectarAsync("127.0.0.1", puerto).ConfigureAwait(false);

            if (conexion.Split is { } split && conexion.Perfil.Split != ModoSplit.Ninguno)
            {
                await split.AplicarAsync().ConfigureAwait(false);
            }

            Cambiar(EstadoConexionRig.Conectado, true, TextosControlRig.Crear(TextosControlRig.Codigos.MotorReiniciado));
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "No se pudo reconectar con el motor reiniciado.");
            Cambiar(EstadoConexionRig.Error, false, TextosControlRig.Crear(TextosControlRig.Codigos.ErrorConexion, ex.Message));
        }
    }

    private void AlCambiarElEstadoDelMotor(object? remitente, EstadoMotorRig estado)
    {
        ConexionConstruida? conexion = _conexion;
        if (conexion is null || !conexion.UsaMotor)
        {
            return;
        }

        if (estado == EstadoMotorRig.NoDisponible)
        {
            Cambiar(EstadoConexionRig.Error, false,
                TextosControlRig.Crear(TextosControlRig.Codigos.MotorFallido, _motor.UltimoError ?? string.Empty));
        }
        else if (estado == EstadoMotorRig.Reiniciando)
        {
            Cambiar(EstadoConexionRig.Conectando, false, TextosControlRig.Crear(TextosControlRig.Codigos.MotorReiniciado));
        }
    }

    private void Cambiar(EstadoConexionRig estado, bool conectado, MensajeRig mensaje)
    {
        _estado = estado;
        _detalle = mensaje;

        EventHandler<CambioConexionRig>? manejador = ConexionCambiada;
        if (manejador is null)
        {
            return;
        }

        try
        {
            manejador(this, new CambioConexionRig(estado, conectado, _modoRespaldo, mensaje));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Un suscriptor de ConexionCambiada fallo.");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        _motor.MotorReiniciado -= AlReiniciarseElMotor;
        _motor.EstadoCambiado -= AlCambiarElEstadoDelMotor;

        try
        {
            await CerrarConexionActualAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Cierre de la aplicacion: nada mas que hacer.
        }

        _candado.Dispose();
    }

    // ================================================================
    // TIPOS INTERNOS
    // ================================================================

    private sealed class ConexionConstruida : IAsyncDisposable
    {
        private readonly Action _quitarDiagnostico;

        public ConexionConstruida(IControlRig control, IControlRig crudo, ControlRigConSplit? split, bool esRespaldo, bool usaMotor,
            MensajeRig mensaje, Action quitarDiagnostico, PerfilRadio perfil, IControladorPtt? controlador = null)
        {
            Controlador = controlador;
            Control = control;
            Crudo = crudo;
            Split = split;
            EsRespaldo = esRespaldo;
            UsaMotor = usaMotor;
            Mensaje = mensaje;
            Perfil = perfil;
            ControlBajo = control;
            _quitarDiagnostico = quitarDiagnostico;
        }

        public IControlRig Control { get; private set; }

        /// <summary>Controlador de hardware propio (tarjeta o pin), o null para los demas metodos.</summary>
        public IControladorPtt? Controlador { get; }

        /// <summary>Control sin el decorador del coordinador de PTT (es el que usa el propio coordinador).</summary>
        public IControlRig ControlBajo { get; private set; } = null!;

        public IControlRig Crudo { get; }

        /// <summary>Envuelve el control con el coordinador de PTT.</summary>
        public void AplicarCoordinador(ICoordinadorPtt coordinador)
        {
            ControlBajo = Control;
            Control = new ControlRigConCoordinadorPtt(Control, coordinador);
        }

        public ControlRigConSplit? Split { get; }

        public bool EsRespaldo { get; }

        public bool UsaMotor { get; }

        public MensajeRig Mensaje { get; }

        public PerfilRadio Perfil { get; }

        public async ValueTask DisposeAsync()
        {
            _quitarDiagnostico();
            await Control.DisposeAsync().ConfigureAwait(false);
        }
    }

    private sealed record ResultadoConstruccion(ConexionConstruida? Conexion, MensajeRig Error)
    {
        public static ResultadoConstruccion Correcto(ConexionConstruida conexion) => new(conexion, MensajeRig.Vacio);

        public static ResultadoConstruccion Falla(MensajeRig error) => new(null, error);
    }

    private sealed record ControlParaPrueba(IControlRig? Control, Func<Task> Limpiar, MensajeRig Error, IControladorPtt? Controlador = null);
}
