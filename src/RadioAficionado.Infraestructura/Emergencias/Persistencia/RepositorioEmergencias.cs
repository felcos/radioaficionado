using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Infraestructura.Emergencias.Persistencia;

/// <summary>
/// Cifra y descifra el contenido de emergencias en reposo con <see cref="IProtectorDatosLocales"/> (el componente comun con Winlink; proposito propio).
/// Solo protege el almacenamiento local: lo que se transmite por radio NO se cifra (la radioaficion no permite ocultar el sentido de los mensajes).
/// </summary>
public sealed class CifradorEmergencias
{
    /// <summary>Proposito del cifrado del contenido de emergencias.</summary>
    public const string Proposito = "emergencias.contenido";

    private readonly IProtectorDatosLocales _protector;

    /// <summary>Crea el cifrador.</summary>
    /// <param name="protector">Protector local compartido.</param>
    public CifradorEmergencias(IProtectorDatosLocales protector)
    {
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    /// <summary>Cifra o deja en claro.</summary>
    /// <param name="claro">Datos.</param>
    /// <param name="cifrar">Si se cifra.</param>
    /// <returns>Bytes a guardar.</returns>
    public byte[] Proteger(byte[] claro, bool cifrar) => cifrar ? _protector.Proteger(Proposito, claro) : claro;

    /// <summary>Recupera los datos en claro.</summary>
    /// <param name="guardado">Bytes guardados.</param>
    /// <param name="cifrado">Si estaban cifrados.</param>
    /// <returns>Datos, o nulo si no se pueden descifrar.</returns>
    public byte[]? Recuperar(byte[] guardado, bool cifrado) => cifrado ? _protector.Desproteger(Proposito, guardado) : guardado;
}

/// <summary>Repositorio de emergencias sobre SQLite (<see cref="ContextoEmergencias"/>). Escrituras confirmadas en disco: WAL con sincronizacion completa.</summary>
public sealed class RepositorioEmergencias : IRepositorioEmergencias
{
    private const string FormatoFecha = "O";
    private static long _ultimoOrden;
    private readonly IDbContextFactory<ContextoEmergencias> _fabrica;
    private readonly CifradorEmergencias _cifrador;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="fabrica">Fabrica de contextos.</param>
    /// <param name="cifrador">Cifrador.</param>
    public RepositorioEmergencias(IDbContextFactory<ContextoEmergencias> fabrica, CifradorEmergencias cifrador)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _cifrador = cifrador ?? throw new ArgumentNullException(nameof(cifrador));
    }

    private static string Fecha(DateTimeOffset f) => f.UtcDateTime.ToString(FormatoFecha, CultureInfo.InvariantCulture);

    private static DateTimeOffset LeerFecha(string texto)
    {
        return DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset f) ? f : DateTimeOffset.MinValue;
    }

    private static long SiguienteOrden()
    {
        long candidato = DateTime.UtcNow.Ticks;
        while (true)
        {
            long anterior = Interlocked.Read(ref _ultimoOrden);
            long nuevo = Math.Max(candidato, anterior + 1);
            if (Interlocked.CompareExchange(ref _ultimoOrden, nuevo, anterior) == anterior)
            {
                return nuevo;
            }
        }
    }

    // ------------------------------------------------------------ formularios

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormularioGuardado>> ListarFormulariosAsync(CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaFormularioEmergencia> filas = await c.FormulariosEmergencia.AsNoTracking().OrderBy(f => f.Codigo).ToListAsync(ct).ConfigureAwait(false);
        List<FormularioGuardado> lista = new();
        foreach (FilaFormularioEmergencia fila in filas)
        {
            FormularioGuardado? f = Convertir(fila);
            if (f is not null)
            {
                lista.Add(f);
            }
        }

        return lista;
    }

    /// <inheritdoc />
    public async Task<FormularioGuardado?> ObtenerFormularioAsync(string codigo, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaFormularioEmergencia? fila = await c.FormulariosEmergencia.AsNoTracking().FirstOrDefaultAsync(f => f.Codigo == codigo, ct).ConfigureAwait(false);
        return fila is null ? null : Convertir(fila);
    }

    /// <inheritdoc />
    public async Task GuardarFormularioAsync(FormularioGuardado formulario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(formulario);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaFormularioEmergencia? fila = await c.FormulariosEmergencia.FirstOrDefaultAsync(f => f.Codigo == formulario.Codigo, ct).ConfigureAwait(false);
        if (fila is null)
        {
            fila = new FilaFormularioEmergencia { Id = formulario.Id };
            c.FormulariosEmergencia.Add(fila);
        }
        else if (fila.DeFabrica && !formulario.DeFabrica)
        {
            throw new ErrorEmergenciasException("formulario_de_fabrica", "Un formulario de fabrica no se puede sustituir.", formulario.Codigo);
        }

        fila.Codigo = formulario.Codigo;
        fila.DeFabrica = formulario.DeFabrica;
        fila.Fuente = formulario.Fuente;
        fila.Definicion = ValidadorDefinicionesFormulario.Serializar(formulario.Definicion);
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> EliminarFormularioPropioAsync(string codigo, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaFormularioEmergencia? fila = await c.FormulariosEmergencia.FirstOrDefaultAsync(f => f.Codigo == codigo && !f.DeFabrica, ct).ConfigureAwait(false);
        if (fila is null)
        {
            return false;
        }

        c.FormulariosEmergencia.Remove(fila);
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    private static FormularioGuardado? Convertir(FilaFormularioEmergencia fila)
    {
        ResultadoDefinicion r = ValidadorDefinicionesFormulario.Analizar(fila.Definicion);
        return r.Definicion is null
            ? null
            : new FormularioGuardado { Id = fila.Id, Codigo = fila.Codigo, DeFabrica = fila.DeFabrica, Fuente = fila.Fuente, Definicion = r.Definicion };
    }

    // ------------------------------------------------------------ sesiones

    /// <inheritdoc />
    public async Task GuardarSesionAsync(SesionRed sesion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaSesionRed? fila = await c.SesionesRed.FirstOrDefaultAsync(s => s.Id == sesion.Id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            fila = new FilaSesionRed { Id = sesion.Id };
            c.SesionesRed.Add(fila);
        }

        fila.Nombre = sesion.Nombre;
        fila.Canal = sesion.Canal;
        fila.Modo = sesion.Modo;
        fila.EstacionControl = sesion.EstacionControl;
        fila.Incidente = sesion.Incidente;
        fila.Inicio = Fecha(sesion.Inicio);
        fila.Fin = sesion.Fin is null ? null : Fecha(sesion.Fin.Value);
        fila.Ejercicio = sesion.Ejercicio;
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SesionRed?> ObtenerSesionAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaSesionRed? fila = await c.SesionesRed.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct).ConfigureAwait(false);
        return fila is null ? null : ConvertirSesion(fila);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SesionRed>> ListarSesionesAsync(bool? ejercicio, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        IQueryable<FilaSesionRed> consulta = c.SesionesRed.AsNoTracking();
        if (ejercicio is bool e)
        {
            consulta = consulta.Where(s => s.Ejercicio == e);
        }

        List<FilaSesionRed> filas = await consulta.OrderByDescending(s => s.Inicio).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(ConvertirSesion).ToList();
    }

    private static SesionRed ConvertirSesion(FilaSesionRed f) => new()
    {
        Id = f.Id,
        Nombre = f.Nombre,
        Canal = f.Canal,
        Modo = f.Modo,
        EstacionControl = f.EstacionControl,
        Incidente = f.Incidente,
        Inicio = LeerFecha(f.Inicio),
        Fin = f.Fin is null ? null : LeerFecha(f.Fin),
        Ejercicio = f.Ejercicio
    };

    // ------------------------------------------------------------ check-ins y trafico

    private sealed record ConteoEstado(string Estado, int N);

    private sealed class DatosCheckIn
    {
        /// <summary>Nombre del incidente persistido.</summary>
        public string Nombre { get; set; } = string.Empty;

        /// <summary>Lugar del incidente persistido.</summary>
        public string Lugar { get; set; } = string.Empty;

        /// <summary>Notas libres del incidente persistido.</summary>
        public string Notas { get; set; } = string.Empty;
    }

    /// <inheritdoc />
    public async Task<(CheckInRed CheckIn, bool EsNuevo)> GuardarCheckInAsync(CheckInRed checkIn, bool cifrar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(checkIn);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaCheckInRed? fila = await c.CheckInsRed.FirstOrDefaultAsync(x => x.SesionId == checkIn.SesionId && x.Indicativo == checkIn.Indicativo, ct).ConfigureAwait(false);
        bool nuevo = fila is null;
        List<DateTimeOffset> historial = new();
        if (fila is null)
        {
            fila = new FilaCheckInRed { Id = checkIn.Id, SesionId = checkIn.SesionId, Indicativo = checkIn.Indicativo };
            c.CheckInsRed.Add(fila);
        }
        else
        {
            historial.AddRange(LeerHistorial(fila.HistorialHoras));
        }

        historial.Add(checkIn.Hora);
        fila.Datos = _cifrador.Proteger(JsonSerializer.SerializeToUtf8Bytes(new DatosCheckIn { Nombre = checkIn.Nombre, Lugar = checkIn.Lugar, Notas = checkIn.Notas }), cifrar);
        fila.Cifrado = cifrar;
        fila.Estado = checkIn.Estado.ToString();
        fila.TraeTrafico = checkIn.TraeTrafico;
        fila.Hora = Fecha(checkIn.Hora);
        fila.HistorialHoras = string.Join(';', historial.Select(Fecha));
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
        checkIn.Id = fila.Id;
        checkIn.HistorialHoras = historial;
        return (checkIn, nuevo);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CheckInRed>> ListarCheckInsAsync(Guid sesionId, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaCheckInRed> filas = await c.CheckInsRed.AsNoTracking().Where(x => x.SesionId == sesionId).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(ConvertirCheckIn).OrderBy(x => x.HistorialHoras.Count > 0 ? x.HistorialHoras[0] : x.Hora).ToList();
    }

    private CheckInRed ConvertirCheckIn(FilaCheckInRed f)
    {
        DatosCheckIn datos = new();
        byte[]? claro = _cifrador.Recuperar(f.Datos, f.Cifrado);
        if (claro is not null)
        {
            try
            {
                datos = JsonSerializer.Deserialize<DatosCheckIn>(claro) ?? new DatosCheckIn();
            }
            catch (JsonException)
            {
                datos = new DatosCheckIn();
            }
        }

        return new CheckInRed
        {
            Id = f.Id,
            SesionId = f.SesionId,
            Indicativo = f.Indicativo,
            Nombre = datos.Nombre,
            Lugar = datos.Lugar,
            Notas = datos.Notas,
            Estado = Enum.TryParse(f.Estado, out EstadoCheckInRed e) ? e : EstadoCheckInRed.Otro,
            TraeTrafico = f.TraeTrafico,
            Hora = LeerFecha(f.Hora),
            HistorialHoras = LeerHistorial(f.HistorialHoras)
        };
    }

    private static List<DateTimeOffset> LeerHistorial(string texto)
    {
        return texto.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(LeerFecha).ToList();
    }

    /// <inheritdoc />
    public async Task<(int CheckIns, int Trafico)> ImportarRegistroAsync(IReadOnlyList<CheckInRed> checkIns, IReadOnlyList<EntradaTrafico> trafico, bool cifrar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(checkIns);
        ArgumentNullException.ThrowIfNull(trafico);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        int nuevosCheckIns = 0;
        int nuevoTrafico = 0;
        foreach (CheckInRed ci in checkIns)
        {
            bool existe = await c.CheckInsRed.AnyAsync(x => x.Id == ci.Id || (x.SesionId == ci.SesionId && x.Indicativo == ci.Indicativo), ct).ConfigureAwait(false);
            if (existe)
            {
                continue;
            }

            c.CheckInsRed.Add(new FilaCheckInRed
            {
                Id = ci.Id,
                SesionId = ci.SesionId,
                Indicativo = ci.Indicativo,
                Datos = _cifrador.Proteger(JsonSerializer.SerializeToUtf8Bytes(new DatosCheckIn { Nombre = ci.Nombre, Lugar = ci.Lugar, Notas = ci.Notas }), cifrar),
                Cifrado = cifrar,
                Estado = ci.Estado.ToString(),
                TraeTrafico = ci.TraeTrafico,
                Hora = Fecha(ci.Hora),
                HistorialHoras = string.Join(';', (ci.HistorialHoras.Count > 0 ? ci.HistorialHoras : new List<DateTimeOffset> { ci.Hora }).Select(Fecha))
            });
            nuevosCheckIns++;
            await c.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        foreach (EntradaTrafico t in trafico)
        {
            if (await c.EntradasTrafico.AnyAsync(x => x.Id == t.Id, ct).ConfigureAwait(false))
            {
                continue;
            }

            c.EntradasTrafico.Add(new FilaEntradaTrafico
            {
                Id = t.Id,
                SesionId = t.SesionId,
                Hora = Fecha(t.Hora),
                Descripcion = _cifrador.Proteger(System.Text.Encoding.UTF8.GetBytes(t.Descripcion), cifrar),
                Cifrado = cifrar,
                MensajeId = t.MensajeId
            });
            nuevoTrafico++;
            await c.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return (nuevosCheckIns, nuevoTrafico);
    }

    /// <inheritdoc />
    public async Task AgregarTraficoAsync(EntradaTrafico entrada, bool cifrar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        c.EntradasTrafico.Add(new FilaEntradaTrafico
        {
            Id = entrada.Id,
            SesionId = entrada.SesionId,
            Hora = Fecha(entrada.Hora),
            Descripcion = _cifrador.Proteger(System.Text.Encoding.UTF8.GetBytes(entrada.Descripcion), cifrar),
            Cifrado = cifrar,
            MensajeId = entrada.MensajeId
        });
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EntradaTrafico>> ListarTraficoAsync(Guid sesionId, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaEntradaTrafico> filas = await c.EntradasTrafico.AsNoTracking().Where(x => x.SesionId == sesionId).OrderBy(x => x.Hora).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f =>
        {
            byte[]? claro = _cifrador.Recuperar(f.Descripcion, f.Cifrado);
            return new EntradaTrafico
            {
                Id = f.Id,
                SesionId = f.SesionId,
                Hora = LeerFecha(f.Hora),
                Descripcion = claro is null ? string.Empty : System.Text.Encoding.UTF8.GetString(claro),
                MensajeId = f.MensajeId
            };
        }).ToList();
    }

    // ------------------------------------------------------------ mensajes

    /// <inheritdoc />
    public async Task<bool> GuardarMensajeAsync(MensajeEmergencia mensaje, bool cifrar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        const int Intentos = 5;
        for (int intento = 1; ; intento++)
        {
            await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
            if (await c.MensajesEmergencia.AnyAsync(m => m.Id == mensaje.Id, ct).ConfigureAwait(false))
            {
                return false;
            }

            string incidente = string.IsNullOrWhiteSpace(mensaje.Incidente) ? "General" : mensaje.Incidente;
            string direccion = mensaje.Direccion.ToString();
            List<string> usados = await c.MensajesEmergencia.AsNoTracking().Where(m => m.Incidente == incidente && m.Direccion == direccion).Select(m => m.Numero).ToListAsync(ct).ConfigureAwait(false);
            string numero = mensaje.Numero;
            if (string.IsNullOrWhiteSpace(numero) || usados.Contains(numero))
            {
                int maximo = usados.Select(u => int.TryParse(u, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0).DefaultIfEmpty(0).Max();
                numero = (maximo + 1).ToString(CultureInfo.InvariantCulture);
                while (usados.Contains(numero))
                {
                    numero = (int.Parse(numero, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
                }
            }

            c.MensajesEmergencia.Add(new FilaMensajeEmergencia
            {
                Id = mensaje.Id,
                Incidente = incidente,
                Numero = numero,
                SesionId = mensaje.SesionId,
                FormularioCodigo = mensaje.FormularioCodigo,
                Contenido = _cifrador.Proteger(JsonSerializer.SerializeToUtf8Bytes(mensaje.Campos), cifrar),
                Cifrado = cifrar,
                Estado = mensaje.Estado.ToString(),
                Direccion = direccion,
                Ejercicio = mensaje.Ejercicio,
                ConfirmadoPorOperador = mensaje.ConfirmadoPorOperador,
                Canal = mensaje.Canal,
                Leido = mensaje.Leido,
                Creado = Fecha(mensaje.Creado),
                Actualizado = Fecha(mensaje.Actualizado)
            });
            try
            {
                await c.SaveChangesAsync(ct).ConfigureAwait(false);
                mensaje.Numero = numero;
                mensaje.Incidente = incidente;
                mensaje.Cifrado = cifrar;
                return true;
            }
            catch (DbUpdateException) when (intento < Intentos)
            {
                // Otro guardado simultaneo tomo el mismo numero: se vuelve a calcular.
            }
        }
    }

    /// <inheritdoc />
    public async Task<bool> ActualizarMensajeAsync(MensajeEmergencia mensaje, bool cifrar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaMensajeEmergencia? fila = await c.MensajesEmergencia.FirstOrDefaultAsync(m => m.Id == mensaje.Id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            return false;
        }

        if (!mensaje.ContenidoIlegible)
        {
            fila.Contenido = _cifrador.Proteger(JsonSerializer.SerializeToUtf8Bytes(mensaje.Campos), cifrar);
            fila.Cifrado = cifrar;
        }

        fila.Estado = mensaje.Estado.ToString();
        fila.Ejercicio = mensaje.Ejercicio;
        fila.ConfirmadoPorOperador = mensaje.ConfirmadoPorOperador;
        fila.Canal = mensaje.Canal;
        fila.Leido = mensaje.Leido;
        fila.SesionId = mensaje.SesionId;
        fila.Actualizado = Fecha(mensaje.Actualizado);
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<MensajeEmergencia?> ObtenerMensajeAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaMensajeEmergencia? fila = await c.MensajesEmergencia.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            return null;
        }

        MensajeEmergencia mensaje = new()
        {
            Id = fila.Id,
            Incidente = fila.Incidente,
            Numero = fila.Numero,
            SesionId = fila.SesionId,
            FormularioCodigo = fila.FormularioCodigo,
            Estado = Enum.TryParse(fila.Estado, out EstadoMensajeEmergencia e) ? e : EstadoMensajeEmergencia.Borrador,
            Direccion = Enum.TryParse(fila.Direccion, out DireccionMensaje d) ? d : DireccionMensaje.Saliente,
            Ejercicio = fila.Ejercicio,
            Cifrado = fila.Cifrado,
            ConfirmadoPorOperador = fila.ConfirmadoPorOperador,
            Canal = fila.Canal,
            Leido = fila.Leido,
            Creado = LeerFecha(fila.Creado),
            Actualizado = LeerFecha(fila.Actualizado)
        };
        byte[]? claro = _cifrador.Recuperar(fila.Contenido, fila.Cifrado);
        if (claro is null)
        {
            mensaje.ContenidoIlegible = true;
            return mensaje;
        }

        try
        {
            mensaje.Campos = JsonSerializer.Deserialize<Dictionary<string, string>>(claro) ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            mensaje.ContenidoIlegible = true;
        }

        return mensaje;
    }

    /// <inheritdoc />
    public async Task<bool> ExisteMensajeAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await c.MensajesEmergencia.AnyAsync(m => m.Id == id, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ResumenMensajeEmergencia>> ListarMensajesAsync(FiltroMensajesEmergencia filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        IQueryable<FilaMensajeEmergencia> q = c.MensajesEmergencia.AsNoTracking();
        if (filtro.Estado is EstadoMensajeEmergencia estado)
        {
            string s = estado.ToString();
            q = q.Where(m => m.Estado == s);
        }

        if (filtro.Direccion is DireccionMensaje dir)
        {
            string s = dir.ToString();
            q = q.Where(m => m.Direccion == s);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Incidente))
        {
            string inc = filtro.Incidente;
            q = q.Where(m => m.Incidente == inc);
        }

        if (filtro.SesionId is Guid ses)
        {
            q = q.Where(m => m.SesionId == ses);
        }

        if (!string.IsNullOrWhiteSpace(filtro.FormularioCodigo))
        {
            string cod = filtro.FormularioCodigo;
            q = q.Where(m => m.FormularioCodigo == cod);
        }

        if (filtro.Ejercicio is bool ej)
        {
            q = q.Where(m => m.Ejercicio == ej);
        }

        if (filtro.Desde is DateTimeOffset desde)
        {
            string d = Fecha(desde);
            q = q.Where(m => string.Compare(m.Creado, d) >= 0);
        }

        if (filtro.Hasta is DateTimeOffset hasta)
        {
            string h = Fecha(hasta);
            q = q.Where(m => string.Compare(m.Creado, h) <= 0);
        }

        List<FilaMensajeEmergencia> filas = await q
            .OrderByDescending(m => m.Actualizado)
            .Skip(Math.Max(0, filtro.Saltar))
            .Take(Math.Clamp(filtro.Tomar, 1, 500))
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f => new ResumenMensajeEmergencia(
            f.Id,
            f.Incidente,
            f.Numero,
            f.FormularioCodigo,
            Enum.TryParse(f.Estado, out EstadoMensajeEmergencia e) ? e : EstadoMensajeEmergencia.Borrador,
            Enum.TryParse(f.Direccion, out DireccionMensaje dd) ? dd : DireccionMensaje.Saliente,
            f.Ejercicio,
            f.Leido,
            f.ConfirmadoPorOperador,
            LeerFecha(f.Actualizado))).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListarIdsPorEstadoAsync(EstadoMensajeEmergencia estado, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        string s = estado.ToString();
        string saliente = DireccionMensaje.Saliente.ToString();
        return await c.MensajesEmergencia.AsNoTracking()
            .Where(m => m.Estado == s && m.Direccion == saliente)
            .OrderBy(m => m.Creado)
            .Select(m => m.Id)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<EstadoMensajeEmergencia, int>> ContarPorEstadoAsync(CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<ConteoEstado> grupos = await c.MensajesEmergencia.AsNoTracking().GroupBy(m => m.Estado).Select(g => new ConteoEstado(g.Key, g.Count())).ToListAsync(ct).ConfigureAwait(false);
        Dictionary<EstadoMensajeEmergencia, int> resultado = Enum.GetValues<EstadoMensajeEmergencia>().ToDictionary(e => e, _ => 0);
        foreach (ConteoEstado g in grupos)
        {
            if (Enum.TryParse(g.Estado, out EstadoMensajeEmergencia e))
            {
                resultado[e] = g.N;
            }
        }

        return resultado;
    }

    /// <inheritdoc />
    public async Task<int> RestablecerEnviandoSinReferenciaAsync(CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        string enviando = EstadoMensajeEmergencia.Enviando.ToString();
        List<FilaMensajeEmergencia> filas = await c.MensajesEmergencia.Where(m => m.Estado == enviando).ToListAsync(ct).ConfigureAwait(false);
        int restablecidos = 0;
        foreach (FilaMensajeEmergencia fila in filas)
        {
            bool conReferencia = await c.EntregasMensaje.AnyAsync(e => e.MensajeId == fila.Id && e.Estado == EntregaMensaje.EstadoAceptada && e.Referencia != null && e.Referencia != string.Empty, ct).ConfigureAwait(false);
            if (!conReferencia)
            {
                fila.Estado = EstadoMensajeEmergencia.Pendiente.ToString();
                restablecidos++;
            }
        }

        if (restablecidos > 0)
        {
            await c.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return restablecidos;
    }

    // ------------------------------------------------------------ entregas

    /// <inheritdoc />
    public async Task RegistrarEntregaAsync(EntregaMensaje entrega, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entrega);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        c.EntregasMensaje.Add(new FilaEntregaMensaje
        {
            Id = entrega.Id,
            MensajeId = entrega.MensajeId,
            Canal = entrega.Canal,
            Estado = entrega.Estado,
            Intentos = entrega.Intentos,
            FechaIntento = Fecha(entrega.Fecha),
            Motivo = entrega.Motivo,
            Referencia = entrega.Referencia,
            Orden = SiguienteOrden()
        });
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EntregaMensaje>> ListarEntregasAsync(Guid mensajeId, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaEntregaMensaje> filas = await c.EntregasMensaje.AsNoTracking().Where(e => e.MensajeId == mensajeId).OrderBy(e => e.Orden).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f => new EntregaMensaje
        {
            Id = f.Id,
            MensajeId = f.MensajeId,
            Canal = f.Canal,
            Estado = f.Estado,
            Intentos = f.Intentos,
            Fecha = LeerFecha(f.FechaIntento),
            Motivo = f.Motivo,
            Referencia = f.Referencia
        }).ToList();
    }

    // ------------------------------------------------------------ dispositivos

    /// <inheritdoc />
    public async Task GuardarDispositivoAsync(DispositivoAutorizado dispositivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dispositivo);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaDispositivoAutorizado? fila = await c.DispositivosAutorizados.FirstOrDefaultAsync(d => d.Id == dispositivo.Id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            fila = new FilaDispositivoAutorizado { Id = dispositivo.Id };
            c.DispositivosAutorizados.Add(fila);
        }

        fila.Nombre = dispositivo.Nombre;
        fila.HuellaPin = dispositivo.HuellaPin;
        fila.Sal = dispositivo.Sal;
        fila.Iteraciones = dispositivo.Iteraciones;
        fila.Caduca = Fecha(dispositivo.Caduca);
        fila.Revocado = dispositivo.Revocado;
        fila.Creado = Fecha(dispositivo.Creado);
        await c.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<DispositivoAutorizado?> ObtenerDispositivoAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaDispositivoAutorizado? f = await c.DispositivosAutorizados.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct).ConfigureAwait(false);
        return f is null ? null : ConvertirDispositivo(f);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispositivoAutorizado>> ListarDispositivosAsync(CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaDispositivoAutorizado> filas = await c.DispositivosAutorizados.AsNoTracking().OrderByDescending(d => d.Creado).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(ConvertirDispositivo).ToList();
    }

    private static DispositivoAutorizado ConvertirDispositivo(FilaDispositivoAutorizado f) => new()
    {
        Id = f.Id,
        Nombre = f.Nombre,
        HuellaPin = f.HuellaPin,
        Sal = f.Sal,
        Iteraciones = f.Iteraciones,
        Caduca = LeerFecha(f.Caduca),
        Revocado = f.Revocado,
        Creado = LeerFecha(f.Creado)
    };

    // ------------------------------------------------------------ retencion y purga

    /// <inheritdoc />
    public async Task<RecuentoPurga> ContarPurgaAsync(CriterioPurga criterio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(criterio);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        (List<Guid> sesiones, List<Guid> mensajes) = await SeleccionarAsync(c, criterio, ct).ConfigureAwait(false);
        int checkIns = await c.CheckInsRed.CountAsync(x => sesiones.Contains(x.SesionId), ct).ConfigureAwait(false);
        int trafico = await c.EntradasTrafico.CountAsync(x => sesiones.Contains(x.SesionId), ct).ConfigureAwait(false);
        return new RecuentoPurga(mensajes.Count, sesiones.Count, checkIns, trafico);
    }

    /// <inheritdoc />
    public async Task<RecuentoPurga> PurgarAsync(CriterioPurga criterio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(criterio);
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion = await c.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        (List<Guid> sesiones, List<Guid> mensajes) = await SeleccionarAsync(c, criterio, ct).ConfigureAwait(false);
        int checkIns = await c.CheckInsRed.CountAsync(x => sesiones.Contains(x.SesionId), ct).ConfigureAwait(false);
        int trafico = await c.EntradasTrafico.CountAsync(x => sesiones.Contains(x.SesionId), ct).ConfigureAwait(false);
        foreach (Guid[] lote in mensajes.Chunk(400))
        {
            await c.MensajesEmergencia.Where(m => lote.Contains(m.Id)).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        }

        foreach (Guid[] lote in sesiones.Chunk(400))
        {
            await c.SesionesRed.Where(s => lote.Contains(s.Id)).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        }

        await transaccion.CommitAsync(ct).ConfigureAwait(false);
        return new RecuentoPurga(mensajes.Count, sesiones.Count, checkIns, trafico);
    }

    private static async Task<(List<Guid> Sesiones, List<Guid> Mensajes)> SeleccionarAsync(ContextoEmergencias c, CriterioPurga criterio, CancellationToken ct)
    {
        IQueryable<FilaSesionRed> qs = c.SesionesRed.AsNoTracking().Where(s => s.Fin != null);
        IQueryable<FilaMensajeEmergencia> qm = c.MensajesEmergencia.AsNoTracking()
            .Where(m => m.Estado != "Pendiente" && m.Estado != "Enviando");
        if (criterio.Ejercicio is bool ej)
        {
            qs = qs.Where(s => s.Ejercicio == ej);
            qm = qm.Where(m => m.Ejercicio == ej);
        }

        if (criterio.Antes is DateTimeOffset antes)
        {
            string limite = Fecha(antes);
            qs = qs.Where(s => string.Compare(s.Fin!, limite) < 0);
            qm = qm.Where(m => string.Compare(m.Actualizado, limite) < 0);
        }

        List<Guid> sesiones = await qs.Select(s => s.Id).ToListAsync(ct).ConfigureAwait(false);
        List<Guid> mensajes = await qm.Select(m => m.Id).ToListAsync(ct).ConfigureAwait(false);
        return (sesiones, mensajes);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<(string Incidente, DateTimeOffset Cierre, bool Ejercicio)>> ListarIncidentesCerradosAsync(CancellationToken ct = default)
    {
        await using ContextoEmergencias c = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaSesionRed> sesiones = await c.SesionesRed.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        List<(string, DateTimeOffset, bool)> resultado = new();
        foreach (IGrouping<string, FilaSesionRed> grupo in sesiones.GroupBy(s => s.Incidente))
        {
            if (grupo.Any(s => s.Fin is null))
            {
                continue;
            }

            DateTimeOffset cierre = grupo.Select(s => LeerFecha(s.Fin!)).Max();
            resultado.Add((grupo.Key, cierre, grupo.Any(s => s.Ejercicio)));
        }

        return resultado;
    }
}
