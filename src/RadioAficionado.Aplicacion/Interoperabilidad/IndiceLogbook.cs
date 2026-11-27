using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Interoperabilidad;

/// <summary>
/// Indice en memoria del logbook. Mantiene conjuntos con contadores (para poder quitar un contacto) de entidades, zonas,
/// cuadriculas, continentes e indicativos, de modo que calcular las necesidades de una estacion es una consulta por clave
/// y no recorre el logbook. Es seguro entre hilos.
/// </summary>
public sealed class IndiceLogbook : IIndiceLogbook
{
    private sealed class Conteo<T> where T : notnull
    {
        private readonly Dictionary<T, int> _valores = new();

        /// <summary>Suma una unidad a la clave indicada.</summary>
        public void Sumar(T clave)
        {
            _valores[clave] = _valores.TryGetValue(clave, out int actual) ? actual + 1 : 1;
        }

        /// <summary>Resta una unidad a la clave indicada y la elimina si llega a cero.</summary>
        public void Restar(T clave)
        {
            if (!_valores.TryGetValue(clave, out int actual))
            {
                return;
            }

            if (actual <= 1)
            {
                _valores.Remove(clave);
            }
            else
            {
                _valores[clave] = actual - 1;
            }
        }

        /// <summary>Indica si la clave tiene alguna cuenta positiva.</summary>
        public bool Contiene(T clave) => _valores.ContainsKey(clave);

        /// <summary>Elimina todas las cuentas.</summary>
        public void Vaciar() => _valores.Clear();
    }

    private sealed class GrupoIndicativos
    {
        /// <summary>Cuentas por indicativo.</summary>
        public Conteo<string> Todos { get; } = new();

        /// <summary>Cuentas por indicativo y banda.</summary>
        public Conteo<(string, BandaRadio)> PorBanda { get; } = new();

        /// <summary>Cuentas por indicativo y modo.</summary>
        public Conteo<(string, ModoOperacion)> PorModo { get; } = new();

        /// <summary>Cuentas por indicativo, banda y modo.</summary>
        public Conteo<(string, BandaRadio, ModoOperacion)> PorBandaYModo { get; } = new();

        /// <summary>Aplica una entrada al indice, sumandola o restandola.</summary>
        public void Aplicar(EntradaIndice e, bool sumar)
        {
            if (sumar)
            {
                Todos.Sumar(e.Indicativo);
                PorModo.Sumar((e.Indicativo, e.Modo));
                if (e.Banda.HasValue)
                {
                    PorBanda.Sumar((e.Indicativo, e.Banda.Value));
                    PorBandaYModo.Sumar((e.Indicativo, e.Banda.Value, e.Modo));
                }
            }
            else
            {
                Todos.Restar(e.Indicativo);
                PorModo.Restar((e.Indicativo, e.Modo));
                if (e.Banda.HasValue)
                {
                    PorBanda.Restar((e.Indicativo, e.Banda.Value));
                    PorBandaYModo.Restar((e.Indicativo, e.Banda.Value, e.Modo));
                }
            }
        }

        /// <summary>Indica si ya existe un contacto con ese indicativo y, opcionalmente, banda y modo.</summary>
        public bool Consulta(string indicativo, BandaRadio? banda, ModoOperacion? modo)
        {
            if (banda.HasValue && modo.HasValue)
            {
                return PorBandaYModo.Contiene((indicativo, banda.Value, modo.Value));
            }

            if (banda.HasValue)
            {
                return PorBanda.Contiene((indicativo, banda.Value));
            }

            return modo.HasValue ? PorModo.Contiene((indicativo, modo.Value)) : Todos.Contiene(indicativo);
        }

        /// <summary>Vacia todos los conteos del indice.</summary>
        public void Vaciar()
        {
            Todos.Vaciar();
            PorBanda.Vaciar();
            PorModo.Vaciar();
            PorBandaYModo.Vaciar();
        }
    }

    private sealed record EntradaIndice(
        string Indicativo,
        string? Entidad,
        int? Zona,
        string? Continente,
        string? Cuadricula,
        BandaRadio? Banda,
        ModoOperacion Modo,
        bool Confirmado);

    private readonly IResolutorEntidades _resolutor;
    private readonly ReaderWriterLockSlim _candado = new(LockRecursionPolicy.NoRecursion);
    private readonly Dictionary<Guid, EntradaIndice> _porQso = new();
    private readonly Conteo<string> _entidades = new();
    private readonly Conteo<(string, BandaRadio)> _entidadesBanda = new();
    private readonly Conteo<(string, ModoOperacion)> _entidadesModo = new();
    private readonly Conteo<int> _zonas = new();
    private readonly Conteo<string> _cuadriculas = new();
    private readonly Conteo<(string, BandaRadio)> _cuadriculasBanda = new();
    private readonly Conteo<string> _continentes = new();
    private readonly GrupoIndicativos _trabajados = new();
    private readonly GrupoIndicativos _confirmados = new();
    private bool _confirmacionesDisponibles;

    /// <inheritdoc />
    public event EventHandler? Cambiado;

    /// <summary>Crea el indice.</summary>
    /// <param name="resolutor">Resolutor de entidades.</param>
    public IndiceLogbook(IResolutorEntidades resolutor)
    {
        _resolutor = resolutor ?? throw new ArgumentNullException(nameof(resolutor));
    }

    /// <inheritdoc />
    public int TotalContactos
    {
        get
        {
            _candado.EnterReadLock();
            try
            {
                return _porQso.Count;
            }
            finally
            {
                _candado.ExitReadLock();
            }
        }
    }

    /// <inheritdoc />
    public bool ConfirmacionesDisponibles
    {
        get
        {
            _candado.EnterReadLock();
            try
            {
                return _confirmacionesDisponibles;
            }
            finally
            {
                _candado.ExitReadLock();
            }
        }
    }

    /// <inheritdoc />
    public void Reconstruir(IEnumerable<Qso> qsos, IReadOnlySet<Guid> confirmados, bool confirmacionesDisponibles)
    {
        ArgumentNullException.ThrowIfNull(qsos);
        ArgumentNullException.ThrowIfNull(confirmados);

        // Se calcula fuera del candado (la resolucion de entidades es la parte cara) y se intercambia al final.
        List<(Guid Id, EntradaIndice Entrada)> nuevas = new();
        foreach (Qso qso in qsos)
        {
            nuevas.Add((qso.Id, Crear(qso, confirmados.Contains(qso.Id))));
        }

        _candado.EnterWriteLock();
        try
        {
            _porQso.Clear();
            _entidades.Vaciar();
            _entidadesBanda.Vaciar();
            _entidadesModo.Vaciar();
            _zonas.Vaciar();
            _cuadriculas.Vaciar();
            _cuadriculasBanda.Vaciar();
            _continentes.Vaciar();
            _trabajados.Vaciar();
            _confirmados.Vaciar();
            _confirmacionesDisponibles = confirmacionesDisponibles;

            foreach ((Guid id, EntradaIndice entrada) in nuevas)
            {
                Aplicar(id, entrada);
            }
        }
        finally
        {
            _candado.ExitWriteLock();
        }

        Cambiado?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Registrar(Qso qso, bool confirmado)
    {
        ArgumentNullException.ThrowIfNull(qso);
        EntradaIndice entrada = Crear(qso, confirmado);

        _candado.EnterWriteLock();
        try
        {
            Quitar(qso.Id);
            Aplicar(qso.Id, entrada);
            if (confirmado)
            {
                _confirmacionesDisponibles = true;
            }
        }
        finally
        {
            _candado.ExitWriteLock();
        }

        Cambiado?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Eliminar(Guid qsoId)
    {
        bool habia;
        _candado.EnterWriteLock();
        try
        {
            habia = Quitar(qsoId);
        }
        finally
        {
            _candado.ExitWriteLock();
        }

        if (habia)
        {
            Cambiado?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public bool EntidadTrabajada(string claveEntidad) => Leer(() => _entidades.Contiene(claveEntidad));

    /// <inheritdoc />
    public bool EntidadTrabajadaEnBanda(string claveEntidad, BandaRadio banda) => Leer(() => _entidadesBanda.Contiene((claveEntidad, banda)));

    /// <inheritdoc />
    public bool EntidadTrabajadaEnModo(string claveEntidad, ModoOperacion modo) => Leer(() => _entidadesModo.Contiene((claveEntidad, modo)));

    /// <inheritdoc />
    public bool ZonaCqTrabajada(int zona) => Leer(() => _zonas.Contiene(zona));

    /// <inheritdoc />
    public bool CuadriculaTrabajada(string cuadricula4) => Leer(() => _cuadriculas.Contiene(cuadricula4.ToUpperInvariant()));

    /// <inheritdoc />
    public bool CuadriculaTrabajadaEnBanda(string cuadricula4, BandaRadio banda) => Leer(() => _cuadriculasBanda.Contiene((cuadricula4.ToUpperInvariant(), banda)));

    /// <inheritdoc />
    public bool ContinenteTrabajado(string continente) => Leer(() => _continentes.Contiene(continente.ToUpperInvariant()));

    /// <inheritdoc />
    public bool IndicativoTrabajado(string indicativo, BandaRadio? banda, ModoOperacion? modo)
    {
        string clave = NormalizadorIndicativo.Normalizar(indicativo);
        return Leer(() => _trabajados.Consulta(clave, banda, modo));
    }

    /// <inheritdoc />
    public bool IndicativoConfirmado(string indicativo, BandaRadio? banda, ModoOperacion? modo)
    {
        string clave = NormalizadorIndicativo.Normalizar(indicativo);
        return Leer(() => _confirmados.Consulta(clave, banda, modo));
    }

    private bool Leer(Func<bool> consulta)
    {
        _candado.EnterReadLock();
        try
        {
            return consulta();
        }
        finally
        {
            _candado.ExitReadLock();
        }
    }

    private EntradaIndice Crear(Qso qso, bool confirmado)
    {
        ResultadoEntidad resultado = _resolutor.Resolver(qso.IndicativoContacto.Valor);
        string? cuadricula = qso.LocalizadorContacto.HasValue ? qso.LocalizadorContacto.Value.Valor[..4] : null;

        return new EntradaIndice(
            NormalizadorIndicativo.Normalizar(qso.IndicativoContacto.Valor),
            resultado.Entidad?.Clave(),
            resultado.ZonaSegura ? resultado.ZonaCq : null,
            resultado.Continente?.ToUpperInvariant(),
            cuadricula,
            qso.Frecuencia.ObtenerBanda(),
            qso.Modo,
            confirmado);
    }

    private void Aplicar(Guid id, EntradaIndice e)
    {
        _porQso[id] = e;
        Sumar(e, true);
    }

    private bool Quitar(Guid id)
    {
        if (!_porQso.TryGetValue(id, out EntradaIndice? e))
        {
            return false;
        }

        _porQso.Remove(id);
        Sumar(e, false);
        return true;
    }

    private void Sumar(EntradaIndice e, bool sumar)
    {
        if (e.Entidad is not null)
        {
            Operar(_entidades, e.Entidad, sumar);
            Operar(_entidadesModo, (e.Entidad, e.Modo), sumar);
            if (e.Banda.HasValue)
            {
                Operar(_entidadesBanda, (e.Entidad, e.Banda.Value), sumar);
            }
        }

        if (e.Zona.HasValue)
        {
            Operar(_zonas, e.Zona.Value, sumar);
        }

        if (e.Continente is not null)
        {
            Operar(_continentes, e.Continente, sumar);
        }

        if (e.Cuadricula is not null)
        {
            Operar(_cuadriculas, e.Cuadricula, sumar);
            if (e.Banda.HasValue)
            {
                Operar(_cuadriculasBanda, (e.Cuadricula, e.Banda.Value), sumar);
            }
        }

        _trabajados.Aplicar(e, sumar);
        if (e.Confirmado)
        {
            _confirmados.Aplicar(e, sumar);
        }
    }

    private static void Operar<T>(Conteo<T> conteo, T clave, bool sumar) where T : notnull
    {
        if (sumar)
        {
            conteo.Sumar(clave);
        }
        else
        {
            conteo.Restar(clave);
        }
    }
}
