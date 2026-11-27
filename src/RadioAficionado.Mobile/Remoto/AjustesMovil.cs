using System.Globalization;
using System.Text;
using System.Text.Json;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Frecuencia favorita guardada en el telefono.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="FrecuenciaHz">Frecuencia en Hz.</param>
/// <param name="Modo">Modo.</param>
public sealed record FrecuenciaFavorita(string Nombre, long FrecuenciaHz, string Modo);

/// <summary>Ajustes de la app movil. No contienen credenciales: se guardan en el almacen local normal.</summary>
public sealed class AjustesMovil
{
    /// <summary>Servidor (por defecto la web publica).</summary>
    public string Servidor { get; set; } = InformacionApp.ServidorPorDefecto;

    /// <summary>Nombre de este telefono para el alta.</summary>
    public string NombreDispositivo { get; set; } = "Mi movil";

    /// <summary>Idioma (es o en).</summary>
    public string Idioma { get; set; } = "es";

    /// <summary>Modo de bajo consumo de datos.</summary>
    public bool BajoConsumo { get; set; }

    /// <summary>Lineas de espectro por segundo en modo normal (1 a 10).</summary>
    public int LineasPorSegundo { get; set; } = 5;

    /// <summary>Umbral de aviso de SWR.</summary>
    public double UmbralSwr { get; set; } = 3.0;

    /// <summary>Vibracion al transmitir, soltar y avisar.</summary>
    public bool Vibracion { get; set; } = true;

    /// <summary>Pedir biometria para armar el PTT.</summary>
    public bool BiometriaParaArmar { get; set; }

    /// <summary>Modo de una mano: ninguno, izquierda o derecha.</summary>
    public string UnaMano { get; set; } = "ninguno";

    /// <summary>Modo portatil.</summary>
    public bool ModoPortatil { get; set; }

    /// <summary>Mantener la pantalla encendida.</summary>
    public bool PantallaEncendida { get; set; }

    /// <summary>true si el usuario ya acepto el aviso de operacion remota.</summary>
    public bool AvisoRemotoAceptado { get; set; }

    /// <summary>Notificaciones push activadas.</summary>
    public bool NotificacionesPush { get; set; }

    /// <summary>Paso de sintonia en Hz.</summary>
    public int PasoHz { get; set; } = 1000;

    /// <summary>Tamano de la interfaz en porcentaje (100, 115, 130 o 150).</summary>
    public int EscalaPorcentaje { get; set; } = 100;

    /// <summary>Reducir movimiento: el espectro se actualiza una vez por segundo y no hay animaciones.</summary>
    public bool ReducirMovimiento { get; set; }

    /// <summary>Frecuencias favoritas.</summary>
    public List<FrecuenciaFavorita> Favoritas { get; set; } = new();

    /// <summary>Dia (UTC, yyyy-MM-dd) al que se refiere el contador diario de datos.</summary>
    public string ConsumoDia { get; set; } = string.Empty;

    /// <summary>Bytes recibidos en el dia.</summary>
    public long ConsumoDiaRecibidos { get; set; }

    /// <summary>Bytes enviados en el dia.</summary>
    public long ConsumoDiaEnviados { get; set; }
}

/// <summary>Carga y guarda los ajustes en el almacen local y avisa de los cambios.</summary>
public sealed class ServicioAjustesMovil
{
    private const string Clave = "ajustes";
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly IAlmacenLocal _almacen;

    /// <summary>Se produce al guardar.</summary>
    public event Action? Cambiado;

    /// <summary>Ajustes actuales.</summary>
    public AjustesMovil Actuales { get; private set; }

    /// <summary>Crea el servicio y carga los ajustes guardados (o los de por defecto si no existen o estan danados).</summary>
    /// <param name="almacen">Almacen local.</param>
    public ServicioAjustesMovil(IAlmacenLocal almacen)
    {
        _almacen = almacen;
        Actuales = Cargar();
    }

    /// <summary>Tamanos de interfaz admitidos, en porcentaje.</summary>
    public static readonly IReadOnlyList<int> EscalasPermitidas = new[] { 100, 115, 130, 150 };

    private AjustesMovil Cargar()
    {
        string? texto = _almacen.Leer(Clave);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new AjustesMovil();
        }

        try
        {
            AjustesMovil? ajustes = JsonSerializer.Deserialize<AjustesMovil>(texto, _json);
            return Normalizar(ajustes ?? new AjustesMovil());
        }
        catch (JsonException)
        {
            return new AjustesMovil();
        }
    }

    private static AjustesMovil Normalizar(AjustesMovil a)
    {
        a.LineasPorSegundo = Math.Clamp(a.LineasPorSegundo, 1, 10);
        a.UmbralSwr = a.UmbralSwr is >= 1.0 and <= 10.0 ? a.UmbralSwr : 3.0;
        a.UnaMano = a.UnaMano is "izquierda" or "derecha" ? a.UnaMano : "ninguno";
        a.Idioma = a.Idioma == "en" ? "en" : "es";
        a.EscalaPorcentaje = EscalasPermitidas.Contains(a.EscalaPorcentaje) ? a.EscalaPorcentaje : 100;
        a.Favoritas ??= new List<FrecuenciaFavorita>();
        a.Servidor = string.IsNullOrWhiteSpace(a.Servidor) ? InformacionApp.ServidorPorDefecto : a.Servidor;
        a.NombreDispositivo = string.IsNullOrWhiteSpace(a.NombreDispositivo) ? "Mi movil" : a.NombreDispositivo;
        return a;
    }

    /// <summary>Guarda los ajustes actuales y notifica el cambio.</summary>
    public void Guardar()
    {
        Actuales = Normalizar(Actuales);
        _almacen.Guardar(Clave, JsonSerializer.Serialize(Actuales, _json));
        Cambiado?.Invoke();
    }
}

/// <summary>Formato de cantidades de datos.</summary>
public static class FormatoDatos
{
    /// <summary>Convierte bytes en texto legible (B, KB, MB, GB).</summary>
    /// <param name="bytes">Cantidad.</param>
    /// <returns>Texto como "1,5 MB" con cultura invariante.</returns>
    public static string Bytes(long bytes)
    {
        string[] unidades = { "B", "KB", "MB", "GB" };
        double valor = Math.Max(0, bytes);
        int i = 0;
        while (valor >= 1024 && i < unidades.Length - 1)
        {
            valor /= 1024;
            i++;
        }

        return i == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{valor:0} {unidades[i]}")
            : string.Create(CultureInfo.InvariantCulture, $"{valor:0.0} {unidades[i]}");
    }
}

/// <summary>Contador de datos recibidos y enviados por sesion y por dia (estimacion por el tamano de los mensajes).</summary>
public sealed class ServicioConsumoDatos
{
    private readonly ServicioAjustesMovil _ajustes;
    private readonly TimeProvider _reloj;
    private long _recibidosSesion;
    private long _enviadosSesion;

    /// <summary>Se produce al cambiar los contadores.</summary>
    public event Action? Cambiado;

    /// <summary>Crea el contador.</summary>
    /// <param name="ajustes">Ajustes (guardan el total del dia).</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioConsumoDatos(ServicioAjustesMovil ajustes, TimeProvider reloj)
    {
        _ajustes = ajustes;
        _reloj = reloj;
    }

    /// <summary>Bytes recibidos en la sesion.</summary>
    public long RecibidosSesion => Interlocked.Read(ref _recibidosSesion);

    /// <summary>Bytes enviados en la sesion.</summary>
    public long EnviadosSesion => Interlocked.Read(ref _enviadosSesion);

    /// <summary>Bytes recibidos hoy.</summary>
    public long RecibidosDia
    {
        get
        {
            ReiniciarSiOtroDia();
            return _ajustes.Actuales.ConsumoDiaRecibidos;
        }
    }

    /// <summary>Bytes enviados hoy.</summary>
    public long EnviadosDia
    {
        get
        {
            ReiniciarSiOtroDia();
            return _ajustes.Actuales.ConsumoDiaEnviados;
        }
    }

    /// <summary>Suma bytes recibidos.</summary>
    /// <param name="bytes">Cantidad.</param>
    public void SumarRecibidos(long bytes) => Sumar(bytes, 0);

    /// <summary>Suma bytes enviados.</summary>
    /// <param name="bytes">Cantidad.</param>
    public void SumarEnviados(long bytes) => Sumar(0, bytes);

    private void Sumar(long recibidos, long enviados)
    {
        if (recibidos < 0 || enviados < 0)
        {
            return;
        }

        Interlocked.Add(ref _recibidosSesion, recibidos);
        Interlocked.Add(ref _enviadosSesion, enviados);
        lock (_ajustes)
        {
            ReiniciarSiOtroDia();
            _ajustes.Actuales.ConsumoDiaRecibidos += recibidos;
            _ajustes.Actuales.ConsumoDiaEnviados += enviados;
        }

        Cambiado?.Invoke();
    }

    private void ReiniciarSiOtroDia()
    {
        string hoy = _reloj.GetUtcNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (_ajustes.Actuales.ConsumoDia != hoy)
        {
            _ajustes.Actuales.ConsumoDia = hoy;
            _ajustes.Actuales.ConsumoDiaRecibidos = 0;
            _ajustes.Actuales.ConsumoDiaEnviados = 0;
        }
    }

    /// <summary>Guarda el total del dia en los ajustes (se llama de vez en cuando, no en cada mensaje).</summary>
    public void Persistir() => _ajustes.Guardar();

    /// <summary>Pone a cero el contador de la sesion.</summary>
    public void ReiniciarSesion()
    {
        Interlocked.Exchange(ref _recibidosSesion, 0);
        Interlocked.Exchange(ref _enviadosSesion, 0);
        Cambiado?.Invoke();
    }
}

/// <summary>Una transmision hecha desde el telefono.</summary>
/// <param name="InicioUtc">Inicio.</param>
/// <param name="DuracionSegundos">Duracion.</param>
/// <param name="Causa">Causa de la liberacion (usuario, limite, latido, red, segundo-plano).</param>
public sealed record RegistroTransmision(DateTime InicioUtc, double DuracionSegundos, string Causa);

/// <summary>Registro local de transmisiones hechas desde el telefono, exportable sin datos de acceso.</summary>
public sealed class RegistroTransmisionesLocal
{
    private const string Clave = "registro-tx";
    private const int Maximo = 500;
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly IAlmacenLocal _almacen;
    private readonly List<RegistroTransmision> _entradas;

    /// <summary>Crea el registro y carga lo guardado.</summary>
    /// <param name="almacen">Almacen local.</param>
    public RegistroTransmisionesLocal(IAlmacenLocal almacen)
    {
        _almacen = almacen;
        _entradas = Cargar();
    }

    /// <summary>Transmisiones anotadas (mas recientes primero).</summary>
    public IReadOnlyList<RegistroTransmision> Entradas => _entradas.AsEnumerable().Reverse().ToList();

    private List<RegistroTransmision> Cargar()
    {
        string? texto = _almacen.Leer(Clave);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new List<RegistroTransmision>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<RegistroTransmision>>(texto, _json) ?? new List<RegistroTransmision>();
        }
        catch (JsonException)
        {
            return new List<RegistroTransmision>();
        }
    }

    /// <summary>Anota una transmision terminada.</summary>
    /// <param name="inicioUtc">Inicio.</param>
    /// <param name="duracionSegundos">Duracion.</param>
    /// <param name="causa">Causa de la liberacion.</param>
    public void Anotar(DateTime inicioUtc, double duracionSegundos, string causa)
    {
        _entradas.Add(new RegistroTransmision(inicioUtc, Math.Max(0, duracionSegundos), causa));
        if (_entradas.Count > Maximo)
        {
            _entradas.RemoveRange(0, _entradas.Count - Maximo);
        }

        _almacen.Guardar(Clave, JsonSerializer.Serialize(_entradas, _json));
    }

    /// <summary>Exporta el registro como CSV (fecha UTC, duracion y causa; sin datos de acceso).</summary>
    /// <returns>Texto CSV.</returns>
    public string ExportarCsv()
    {
        StringBuilder texto = new();
        texto.AppendLine("inicio_utc,duracion_s,causa");
        foreach (RegistroTransmision e in _entradas)
        {
            texto.Append(e.InicioUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append(',')
                .Append(e.DuracionSegundos.ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                .AppendLine(e.Causa);
        }

        return texto.ToString();
    }
}

/// <summary>Alerta mostrada dentro de la app.</summary>
/// <param name="HoraUtc">Hora.</param>
/// <param name="Texto">Texto ya traducido.</param>
/// <param name="Gravedad">info, aviso o error (token de color del tema).</param>
public sealed record AlertaMovil(DateTime HoraUtc, string Texto, string Gravedad);

/// <summary>Alertas dentro de la app (radio desconectada, PTT liberado, SWR, reconexion). Nunca incluye credenciales.</summary>
public sealed class ServicioAlertasMovil
{
    private const int Maximo = 50;
    private readonly List<AlertaMovil> _alertas = new();
    private readonly TimeProvider _reloj;
    private readonly IVibracion _vibracion;
    private readonly ServicioAjustesMovil _ajustes;

    /// <summary>Se produce al anadir o borrar alertas.</summary>
    public event Action? Cambiado;

    /// <summary>Crea el servicio.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="vibracion">Vibracion.</param>
    /// <param name="ajustes">Ajustes (vibracion activa).</param>
    public ServicioAlertasMovil(TimeProvider reloj, IVibracion vibracion, ServicioAjustesMovil ajustes)
    {
        _reloj = reloj;
        _vibracion = vibracion;
        _ajustes = ajustes;
    }

    /// <summary>Alertas, mas recientes primero.</summary>
    public IReadOnlyList<AlertaMovil> Alertas
    {
        get
        {
            lock (_alertas)
            {
                return _alertas.AsEnumerable().Reverse().ToList();
            }
        }
    }

    /// <summary>Anade una alerta.</summary>
    /// <param name="texto">Texto traducido.</param>
    /// <param name="gravedad">info, aviso o error.</param>
    /// <param name="vibrar">true para vibrar si el usuario lo tiene activo.</param>
    public void Avisar(string texto, string gravedad = "aviso", bool vibrar = false)
    {
        lock (_alertas)
        {
            _alertas.Add(new AlertaMovil(_reloj.GetUtcNow().UtcDateTime, texto, gravedad));
            if (_alertas.Count > Maximo)
            {
                _alertas.RemoveAt(0);
            }
        }

        if (vibrar && _ajustes.Actuales.Vibracion)
        {
            _vibracion.Vibrar(new[] { 0, 200, 100, 200 });
        }

        Cambiado?.Invoke();
    }

    /// <summary>Borra todas las alertas.</summary>
    public void Borrar()
    {
        lock (_alertas)
        {
            _alertas.Clear();
        }

        Cambiado?.Invoke();
    }
}
