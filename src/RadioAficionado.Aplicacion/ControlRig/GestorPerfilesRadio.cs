using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.ControlRig;

/// <summary>
/// Resultado de guardar un perfil.
/// </summary>
/// <param name="Perfil">Perfil guardado (null si no se guardo).</param>
/// <param name="Errores">Errores de validacion (vacio si se guardo).</param>
/// <param name="NombreDuplicado">True si se rechazo por tener el mismo nombre que otro perfil (conflicto).</param>
public sealed record ResultadoGuardadoPerfil(PerfilRadio? Perfil, IReadOnlyList<ErrorPerfil> Errores, bool NombreDuplicado)
{
    /// <summary>True si el perfil se guardo.</summary>
    public bool Exito => Perfil is not null;
}

/// <summary>
/// Resultado de una operacion destructiva sobre un perfil (eliminar o activar).
/// </summary>
public enum ResultadoOperacionPerfil
{
    /// <summary>Se hizo.</summary>
    Hecho = 0,

    /// <summary>El perfil no existe.</summary>
    NoEncontrado = 1,

    /// <summary>Hay que confirmar antes (perfil activo o radio transmitiendo).</summary>
    RequiereConfirmacion = 2,

    /// <summary>El perfil esta pendiente de aprobacion y no se puede usar.</summary>
    Pendiente = 3,

    /// <summary>El perfil no es valido y no se puede aprobar.</summary>
    Invalido = 4
}

/// <summary>
/// Casos de uso de los perfiles de radio: guardar con validacion y nombre unico, eliminar con confirmacion y aprobar.
/// </summary>
public sealed class GestorPerfilesRadio
{
    private readonly IRepositorioPerfilesRadio _repositorio;
    private readonly ValidadorPerfilRadio _validador;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _candado = new(1, 1);

    /// <summary>
    /// Crea el gestor.
    /// </summary>
    /// <param name="repositorio">Persistencia de perfiles.</param>
    /// <param name="validador">Validador (por defecto uno nuevo).</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    public GestorPerfilesRadio(IRepositorioPerfilesRadio repositorio, ValidadorPerfilRadio? validador = null, TimeProvider? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _validador = validador ?? new ValidadorPerfilRadio();
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Lista los perfiles ordenados por nombre.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Perfiles.</returns>
    public async Task<IReadOnlyList<PerfilRadio>> ListarAsync(CancellationToken ct = default)
    {
        IReadOnlyList<PerfilRadio> perfiles = await _repositorio.ListarAsync(ct).ConfigureAwait(false);
        return perfiles.OrderBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Obtiene un perfil.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El perfil o null.</returns>
    public Task<PerfilRadio?> ObtenerAsync(Guid id, CancellationToken ct = default) => _repositorio.ObtenerAsync(id, ct);

    /// <summary>Obtiene el perfil activo (null si no hay).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El perfil activo o null.</returns>
    public async Task<PerfilRadio?> ObtenerActivoAsync(CancellationToken ct = default)
    {
        Guid? id = await _repositorio.ObtenerActivoAsync(ct).ConfigureAwait(false);
        return id.HasValue ? await _repositorio.ObtenerAsync(id.Value, ct).ConfigureAwait(false) : null;
    }

    /// <summary>
    /// Valida y guarda un perfil (nuevo o editado).
    /// </summary>
    /// <param name="perfil">Perfil.</param>
    /// <param name="contexto">Entorno de validacion (indica si el origen es local).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado: el perfil guardado, los errores o el conflicto de nombre.</returns>
    /// <remarks>
    /// Un perfil que llega de la web, el movil o un archivo queda siempre pendiente de aprobacion en el PC de casa.
    /// Si se edita desde fuera un perfil ya aprobado, vuelve a quedar pendiente.
    /// </remarks>
    public async Task<ResultadoGuardadoPerfil> GuardarAsync(PerfilRadio perfil, ContextoValidacionPerfil contexto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(contexto);

        PerfilRadio normalizado = perfil with { Nombre = (perfil.Nombre ?? string.Empty).Trim() };

        IReadOnlyList<ErrorPerfil> errores = _validador.Validar(normalizado, contexto);
        if (errores.Count > 0)
        {
            return new ResultadoGuardadoPerfil(null, errores, false);
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            IReadOnlyList<PerfilRadio> existentes = await _repositorio.ListarAsync(ct).ConfigureAwait(false);

            bool nombreRepetido = existentes.Any(p => p.Id != normalizado.Id
                && string.Equals(p.Nombre, normalizado.Nombre, StringComparison.CurrentCultureIgnoreCase));
            if (nombreRepetido)
            {
                return new ResultadoGuardadoPerfil(null,
                    new[] { new ErrorPerfil(nameof(PerfilRadio.Nombre), "Ya existe un perfil con ese nombre.") }, true);
            }

            PerfilRadio? previo = existentes.FirstOrDefault(p => p.Id == normalizado.Id);
            DateTimeOffset ahora = _reloj.GetUtcNow();

            if (!contexto.EsLocal)
            {
                // El PTT por tarjeta o por pin (y su dispositivo, chip y linea) solo se configura en el PC de casa: desde fuera
                // no se puede cambiar a ese metodo ni tocar sus ajustes de hardware, solo conservar los que ya tuviera el perfil.
                bool esDeHardware = normalizado.MetodoPtt is MetodoPttPerfil.TarjetaCm108 or MetodoPttPerfil.PinGpio;
                if (esDeHardware && previo?.MetodoPtt != normalizado.MetodoPtt)
                {
                    return new ResultadoGuardadoPerfil(null,
                        new[] { new ErrorPerfil(nameof(PerfilRadio.MetodoPtt), "El PTT por tarjeta de sonido o por pin de la placa solo se configura en el PC de casa.") }, false);
                }

                ConfiguracionPtt anterior = previo?.Ptt ?? ConfiguracionPtt.PorDefecto;
                normalizado = normalizado with
                {
                    Ptt = normalizado.Ptt with
                    {
                        Dispositivo = anterior.Dispositivo,
                        PinTarjeta = anterior.PinTarjeta,
                        ChipGpio = anterior.ChipGpio,
                        LineaGpio = anterior.LineaGpio
                    }
                };
            }

            // Desde el PC de casa se respeta el estado indicado; desde fuera siempre queda pendiente de aprobacion local.
            PerfilRadio guardado = normalizado with
            {
                Estado = contexto.EsLocal ? normalizado.Estado : EstadoAprobacionPerfil.Pendiente,
                Origen = contexto.EsLocal ? normalizado.Origen : OrigenPerfil.Remoto,
                FechaCreacion = previo?.FechaCreacion ?? ahora,
                FechaModificacion = ahora
            };

            await _repositorio.GuardarAsync(guardado, ct).ConfigureAwait(false);
            return new ResultadoGuardadoPerfil(guardado, Array.Empty<ErrorPerfil>(), false);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>
    /// Aprueba un perfil pendiente tras validarlo por completo (con puerto). Esta operacion solo debe invocarse desde el PC de casa
    /// (la web y el movil no tienen ruta para ella).
    /// </summary>
    /// <param name="id">Identificador.</param>
    /// <param name="contexto">Entorno de validacion del PC de casa.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Hecho, NoEncontrado o Invalido.</returns>
    public async Task<ResultadoOperacionPerfil> AprobarAsync(Guid id, ContextoValidacionPerfil contexto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        PerfilRadio? perfil = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (perfil is null)
        {
            return ResultadoOperacionPerfil.NoEncontrado;
        }

        // Al aprobar se exige el perfil completo, y con las reglas del PC de casa (lo aprueba su dueno).
        ContextoValidacionPerfil completo = contexto with { EsLocal = true, PermitirPuertoVacio = false };
        if (_validador.Validar(perfil, completo).Count > 0)
        {
            return ResultadoOperacionPerfil.Invalido;
        }

        await _repositorio.GuardarAsync(perfil with { Estado = EstadoAprobacionPerfil.Aprobado, FechaModificacion = _reloj.GetUtcNow() }, ct).ConfigureAwait(false);
        return ResultadoOperacionPerfil.Hecho;
    }

    /// <summary>
    /// Elimina un perfil. Si es el activo, primero se desconecta el radio; si el radio esta transmitiendo o el perfil esta activo, pide confirmacion.
    /// </summary>
    /// <param name="id">Identificador.</param>
    /// <param name="confirmado">True si el usuario ya confirmo.</param>
    /// <param name="desconectarSiActivo">Accion que desconecta el radio (se llama antes de borrar el perfil activo).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la operacion.</returns>
    public async Task<ResultadoOperacionPerfil> EliminarAsync(Guid id, bool confirmado, Func<Task>? desconectarSiActivo = null, CancellationToken ct = default)
    {
        PerfilRadio? perfil = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (perfil is null)
        {
            return ResultadoOperacionPerfil.NoEncontrado;
        }

        Guid? activo = await _repositorio.ObtenerActivoAsync(ct).ConfigureAwait(false);
        bool esActivo = activo == id;

        if (!confirmado)
        {
            return ResultadoOperacionPerfil.RequiereConfirmacion;
        }

        if (esActivo)
        {
            if (desconectarSiActivo is not null)
            {
                await desconectarSiActivo().ConfigureAwait(false);
            }

            await _repositorio.EstablecerActivoAsync(null, ct).ConfigureAwait(false);
        }

        await _repositorio.EliminarAsync(id, ct).ConfigureAwait(false);
        return ResultadoOperacionPerfil.Hecho;
    }
}
