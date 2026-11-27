using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>
/// Implementacion minima y transitoria de <see cref="IProveedorInvitacionesSdr"/>: tokens firmados con HMAC-SHA256 y caducidad, emitidos
/// y validados por el propio Servicio. La lista de revocacion se persiste en <c>invitaciones-sdr.json</c> con SOLO identificadores y
/// caducidad (nunca los tokens), de modo que un reinicio no reactiva una invitacion revocada. La clave de firma vive en un archivo
/// aparte y nunca sale del equipo.
/// </summary>
/// <remarks>
/// La sustituira la tabla de invitaciones del PRP de estacion compartida sin cambiar la politica de limites.
/// </remarks>
public sealed class ProveedorInvitacionesSdrMinimo : IProveedorInvitacionesSdr
{
    private sealed record Carga(string Id, string Etiqueta, long Creada, long Caduca, LimitesCarga Limites);

    private sealed record LimitesCarga(int Oy, int Min, long Bytes, int Cmd, double[][] Bandas, bool Baja, int Kbit);

    private sealed record Emitida(string Id, string Etiqueta, long Creada, long Caduca);

    private sealed record Revocada(string Id, long Caduca);

    private sealed record Estado(List<Emitida> Emitidas, List<Revocada> Revocadas);

    private readonly string _rutaEstado;
    private readonly byte[] _clave;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private Estado _estado = new(new List<Emitida>(), new List<Revocada>());

    /// <inheritdoc />
    public event Action<string>? InvitacionRevocada;

    /// <summary>Crea el proveedor.</summary>
    /// <param name="rutaEstado">Ruta de <c>invitaciones-sdr.json</c>.</param>
    /// <param name="rutaClave">Ruta del archivo de la clave de firma (se crea si no existe).</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    public ProveedorInvitacionesSdrMinimo(string rutaEstado, string rutaClave, TimeProvider? reloj = null)
    {
        _rutaEstado = rutaEstado;
        _reloj = reloj ?? TimeProvider.System;
        _clave = CargarOCrearClave(rutaClave);
        if (File.Exists(rutaEstado))
        {
            try
            {
                _estado = JsonSerializer.Deserialize<Estado>(File.ReadAllText(rutaEstado)) ?? _estado;
            }
            catch (JsonException)
            {
                // Archivo danado: se empieza vacio (los tokens existentes siguen siendo validos hasta caducar).
                _estado = new Estado(new List<Emitida>(), new List<Revocada>());
            }
        }

        Depurar();
    }

    /// <inheritdoc />
    public InvitacionCreadaSdr Crear(string etiqueta, TimeSpan duracion, LimitesComparticionSdr limites)
    {
        ArgumentNullException.ThrowIfNull(limites);
        if (duracion <= TimeSpan.Zero || duracion > TimeSpan.FromDays(30))
        {
            throw new ArgumentOutOfRangeException(nameof(duracion), "La duracion debe estar entre 1 segundo y 30 dias.");
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        string nombre = string.IsNullOrWhiteSpace(etiqueta) ? "Invitado" : etiqueta.Trim();
        Carga carga = new(id, nombre, ahora.ToUnixTimeSeconds(), (ahora + duracion).ToUnixTimeSeconds(),
            new LimitesCarga(limites.MaximoOyentes, limites.DuracionMaximaSesionMinutos, limites.BytesMaximosPorSesion, limites.ComandosPorSegundo,
                limites.BandasPermitidas.Select(b => new[] { b.DesdeHz, b.HastaHz }).ToArray(), limites.BajaTasaDatos, limites.KbitsAudioPorOyente));
        byte[] cuerpo = JsonSerializer.SerializeToUtf8Bytes(carga);
        string token = Base64Url(cuerpo) + "." + Base64Url(HMACSHA256.HashData(_clave, cuerpo));
        InvitacionSdr invitacion = Convertir(carga);
        lock (_bloqueo)
        {
            _estado.Emitidas.Add(new Emitida(id, nombre, carga.Creada, carga.Caduca));
            Guardar();
        }

        return new InvitacionCreadaSdr(invitacion, token);
    }

    /// <inheritdoc />
    public ResultadoValidacionInvitacion Validar(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096)
        {
            return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
        }

        string[] partes = token.Split('.');
        if (partes.Length != 2)
        {
            return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
        }

        try
        {
            byte[] cuerpo = DesdeBase64Url(partes[0]);
            byte[] firma = DesdeBase64Url(partes[1]);
            if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(_clave, cuerpo), firma))
            {
                return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
            }

            Carga? carga = JsonSerializer.Deserialize<Carga>(cuerpo);
            if (carga is null)
            {
                return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
            }

            if (_reloj.GetUtcNow().ToUnixTimeSeconds() >= carga.Caduca)
            {
                return new ResultadoValidacionInvitacion(false, null, "Invitacion caducada.");
            }

            if (EstaRevocada(carga.Id))
            {
                return new ResultadoValidacionInvitacion(false, null, "Invitacion revocada.");
            }

            return new ResultadoValidacionInvitacion(true, Convertir(carga), null);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return new ResultadoValidacionInvitacion(false, null, "Invitacion no valida.");
        }
    }

    /// <inheritdoc />
    public bool Revocar(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        bool nueva;
        lock (_bloqueo)
        {
            Emitida? emitida = _estado.Emitidas.FirstOrDefault(e => e.Id == id);
            long caduca = emitida?.Caduca ?? _reloj.GetUtcNow().AddDays(30).ToUnixTimeSeconds();
            nueva = !_estado.Revocadas.Any(r => r.Id == id);
            if (nueva)
            {
                _estado.Revocadas.Add(new Revocada(id, caduca));
                Guardar();
            }
        }

        if (nueva)
        {
            InvitacionRevocada?.Invoke(id);
        }

        return true;
    }

    /// <inheritdoc />
    public bool EstaRevocada(string id)
    {
        lock (_bloqueo)
        {
            return _estado.Revocadas.Any(r => r.Id == id);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<InvitacionSdr> Listar()
    {
        long ahora = _reloj.GetUtcNow().ToUnixTimeSeconds();
        lock (_bloqueo)
        {
            return _estado.Emitidas
                .Where(e => e.Caduca > ahora && !_estado.Revocadas.Any(r => r.Id == e.Id))
                .Select(e => new InvitacionSdr(e.Id, e.Etiqueta, DateTimeOffset.FromUnixTimeSeconds(e.Creada), DateTimeOffset.FromUnixTimeSeconds(e.Caduca),
                    new LimitesComparticionSdr(0, 0, 0, 0, Array.Empty<RangoFrecuenciaHz>())))
                .ToList();
        }
    }

    private static InvitacionSdr Convertir(Carga c)
        => new(c.Id, c.Etiqueta, DateTimeOffset.FromUnixTimeSeconds(c.Creada), DateTimeOffset.FromUnixTimeSeconds(c.Caduca),
            new LimitesComparticionSdr(c.Limites.Oy, c.Limites.Min, c.Limites.Bytes, c.Limites.Cmd,
                c.Limites.Bandas.Select(b => new RangoFrecuenciaHz(b[0], b[1])).ToList(), c.Limites.Baja, c.Limites.Kbit));

    private void Depurar()
    {
        long ahora = _reloj.GetUtcNow().ToUnixTimeSeconds();
        lock (_bloqueo)
        {
            // Las revocaciones de invitaciones ya caducadas no hacen falta: el token no valdria aunque no estuviera revocado.
            int quitadas = _estado.Revocadas.RemoveAll(r => r.Caduca < ahora) + _estado.Emitidas.RemoveAll(e => e.Caduca < ahora - 86400);
            if (quitadas > 0)
            {
                Guardar();
            }
        }
    }

    private void Guardar()
    {
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_rutaEstado));
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        string temporal = _rutaEstado + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(_estado), new UTF8Encoding(false));
        File.Move(temporal, _rutaEstado, true);
    }

    private static byte[] CargarOCrearClave(string ruta)
    {
        if (File.Exists(ruta))
        {
            byte[] existente = File.ReadAllBytes(ruta);
            if (existente.Length >= 32)
            {
                // M8: una clave creada por una version anterior se endurece al cargarla.
                RadioAficionado.Compartido.Seguridad.ArchivoSecreto.Restringir(ruta);
                return existente;
            }
        }

        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(ruta));
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        byte[] clave = RandomNumberGenerator.GetBytes(32);
        RadioAficionado.Compartido.Seguridad.ArchivoSecreto.Escribir(ruta, clave);
        return clave;
    }

    private static string Base64Url(byte[] datos) => Convert.ToBase64String(datos).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] DesdeBase64Url(string texto)
    {
        string s = texto.Replace('-', '+').Replace('_', '/');
        s += new string('=', (4 - (s.Length % 4)) % 4);
        return Convert.FromBase64String(s);
    }
}
