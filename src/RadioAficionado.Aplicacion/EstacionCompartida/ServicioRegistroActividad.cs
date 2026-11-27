using System.Globalization;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Estaciones;

namespace RadioAficionado.Aplicacion.Estaciones;

/// <summary>
/// Registro de actividad de la estacion: solo se anade, encadenado por hash por estacion. Cada persona consulta SOLO su actividad; el
/// propietario consulta la de todos. Incluye verificacion de integridad, retencion, anonimizacion y exportacion.
/// </summary>
/// <remarks>Las anotaciones de una misma estacion se serializan con un bloqueo para que la cadena no se bifurque.</remarks>
public sealed class ServicioRegistroActividad : IRegistroActividadEstacion
{
    private const int LongitudMaximaDetalle = 1000;

    private readonly IRepositorioEstacionCompartida _repositorio;
    private static readonly SemaphoreSlim _bloqueo = new(1, 1);

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    public ServicioRegistroActividad(IRepositorioEstacionCompartida repositorio)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
    }

    /// <inheritdoc />
    public async Task AnotarAsync(Guid estacionId, EventoActividad evento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(evento);
        EntradaRegistroEstacion entrada = new()
        {
            EstacionId = estacionId,
            UsuarioId = string.IsNullOrWhiteSpace(evento.UsuarioId) ? null : evento.UsuarioId,
            ActorHuella = CalculadorHashRegistro.HuellaActor(evento.UsuarioId),
            Tipo = evento.Tipo,
            Fecha = evento.Fecha.ToUniversalTime(),
            Banda = Acortar(evento.Banda, 20),
            Modo = Acortar(evento.Modo, 20),
            FrecuenciaHz = evento.FrecuenciaHz,
            PotenciaW = evento.PotenciaW,
            DuracionS = evento.DuracionS,
            Detalle = SerializarDetalle(evento.Detalle)
        };

        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EntradaRegistroEstacion? ultima = await _repositorio.UltimaEntradaAsync(estacionId, ct).ConfigureAwait(false);
            // Orden de insercion asignado aqui (bajo el candado): determinista en cualquier proveedor y con indice unico por estacion, de modo que dos
            // instancias que intentaran anotar a la vez no podrian bifurcar la cadena (la segunda fallaria en vez de escribir).
            entrada.Secuencia = (ultima?.Secuencia ?? 0) + 1;
            CalculadorHashRegistro.Encadenar(entrada, ultima?.Hash);
            await _repositorio.AgregarEntradaAsync(entrada, ct).ConfigureAwait(false);
            await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <summary>Consulta la actividad: el propietario ve la de todos (o la de una persona); cualquier otra persona solo ve la suya.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="solicitanteId">Quien consulta.</param>
    /// <param name="solicitanteEsPropietario">True si es el propietario de la estacion.</param>
    /// <param name="filtroUsuarioId">Filtro por persona (solo lo respeta si el solicitante es el propietario).</param>
    /// <param name="desde">Desde.</param>
    /// <param name="hasta">Hasta.</param>
    /// <param name="maximo">Maximo de entradas (por defecto 500, tope 5000).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Entradas de la mas antigua a la mas reciente.</returns>
    public Task<IReadOnlyList<EntradaRegistroEstacion>> ConsultarAsync(
        Guid estacionId,
        string solicitanteId,
        bool solicitanteEsPropietario,
        string? filtroUsuarioId = null,
        DateTimeOffset? desde = null,
        DateTimeOffset? hasta = null,
        int? maximo = null,
        CancellationToken ct = default)
    {
        string? usuario = solicitanteEsPropietario ? filtroUsuarioId : solicitanteId;
        int tope = Math.Clamp(maximo ?? 500, 1, 5000);
        return _repositorio.ListarRegistroAsync(estacionId, usuario, desde, hasta, tope, ct);
    }

    /// <summary>Verifica la integridad de la cadena de una estacion.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="ultimoHashEsperado">Ultimo hash anotado aparte (null = no se comprueba).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoVerificacionRegistro> VerificarIntegridadAsync(Guid estacionId, string? ultimoHashEsperado = null, CancellationToken ct = default)
    {
        IReadOnlyList<EntradaRegistroEstacion> todas = await _repositorio.ListarRegistroAsync(estacionId, null, null, null, null, ct).ConfigureAwait(false);
        return VerificadorCadenaRegistro.Verificar(todas, ultimoHashEsperado);
    }

    /// <summary>
    /// Aplica la retencion: borra las entradas anteriores a la fecha limite (un prefijo de la cadena, nunca la ultima entrada) y anota que se hizo.
    /// </summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="retencionDias">Dias de retencion.</param>
    /// <param name="ahora">Instante actual.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Entradas borradas.</returns>
    public async Task<int> AplicarRetencionAsync(Guid estacionId, int retencionDias, DateTimeOffset ahora, CancellationToken ct = default)
    {
        if (retencionDias < 30)
        {
            throw new ArgumentOutOfRangeException(nameof(retencionDias), "La retencion minima son 30 dias.");
        }

        DateTimeOffset limite = ahora.AddDays(-retencionDias);
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        int borradas;
        try
        {
            borradas = await _repositorio.EliminarRegistroAnteriorAsync(estacionId, limite, ct).ConfigureAwait(false);
        }
        finally
        {
            _bloqueo.Release();
        }

        if (borradas > 0)
        {
            await AnotarAsync(estacionId, new EventoActividad(TipoEventoEstacion.RegistroAnonimizado, null, ahora, Detalle: new Dictionary<string, string> { ["motivo"] = "retencion", ["entradas"] = borradas.ToString(CultureInfo.InvariantCulture) }), ct).ConfigureAwait(false);
        }

        return borradas;
    }

    /// <summary>Anonimiza la actividad pasada de un usuario que borra su cuenta una vez cumplida la retencion minima (30 dias), sin romper la cadena.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="ahora">Instante actual.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Entradas anonimizadas.</returns>
    public Task<int> AnonimizarUsuarioAsync(string usuarioId, DateTimeOffset ahora, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            throw new ArgumentException("El usuario no puede estar vacio.", nameof(usuarioId));
        }

        return _repositorio.AnonimizarUsuarioAsync(usuarioId, ahora.AddDays(-30), ct);
    }

    private static string? Acortar(string? texto, int maximo)
        => string.IsNullOrWhiteSpace(texto) ? null : texto.Length <= maximo ? texto : texto[..maximo];

    private static string SerializarDetalle(IReadOnlyDictionary<string, string>? detalle)
    {
        if (detalle is null || detalle.Count == 0)
        {
            return "{}";
        }

        // Nunca claves, codigos ni direcciones IP: se descartan las claves con esos nombres por si alguien las pasa por error.
        Dictionary<string, string> limpio = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> par in detalle)
        {
            string clave = par.Key.ToLowerInvariant();
            if (clave.Contains("codigo", StringComparison.Ordinal) || clave.Contains("clave", StringComparison.Ordinal)
                || clave.Contains("token", StringComparison.Ordinal) || clave.Contains("ip", StringComparison.Ordinal) && clave.Length <= 3
                || clave.Contains("secreto", StringComparison.Ordinal) || clave.Contains("password", StringComparison.Ordinal))
            {
                continue;
            }

            string valor = new(par.Value.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            limpio[par.Key.Length > 40 ? par.Key[..40] : par.Key] = valor.Length > 200 ? valor[..200] : valor;
        }

        string json = JsonSerializer.Serialize(limpio);
        return json.Length <= LongitudMaximaDetalle ? json : "{}";
    }

    /// <summary>Exporta el registro a CSV (separador punto y coma, UTF-8). Los campos de texto se protegen contra la inyeccion de formulas.</summary>
    /// <param name="entradas">Entradas.</param>
    /// <returns>Texto CSV.</returns>
    public static string ExportarCsv(IEnumerable<EntradaRegistroEstacion> entradas)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        CultureInfo c = CultureInfo.InvariantCulture;
        StringBuilder sb = new();
        sb.AppendLine("fecha_utc;usuario;tipo;banda;modo;frecuencia_hz;potencia_w;duracion_s;detalle;hash");
        foreach (EntradaRegistroEstacion e in entradas)
        {
            sb.Append(e.Fecha.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", c)).Append(';')
              .Append(CampoCsv(e.UsuarioId ?? "(anonimo)")).Append(';')
              .Append(e.Tipo).Append(';')
              .Append(CampoCsv(e.Banda)).Append(';')
              .Append(CampoCsv(e.Modo)).Append(';')
              .Append(e.FrecuenciaHz?.ToString(c)).Append(';')
              .Append(e.PotenciaW?.ToString("0.##", c)).Append(';')
              .Append(e.DuracionS?.ToString(c)).Append(';')
              .Append(CampoCsv(e.Detalle)).Append(';')
              .AppendLine(e.Hash);
        }

        return sb.ToString();
    }

    /// <summary>Protege un campo CSV: comillas dobles escapadas y prefijo contra formulas de hoja de calculo.</summary>
    /// <param name="valor">Valor.</param>
    /// <returns>Campo seguro.</returns>
    public static string CampoCsv(string? valor)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(valor))
        {
            return string.Empty;
        }

        string limpio = valor.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        if (limpio[0] is '=' or '+' or '-' or '@' or '\t')
        {
            limpio = "'" + limpio;
        }

        return "\"" + limpio.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
