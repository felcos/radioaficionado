using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Tests.Interoperabilidad;

internal sealed class RegistroLogsPrueba : ILogger
{
    public List<string> Mensajes { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Mensajes.Add(formatter(state, exception) + (exception?.ToString() ?? string.Empty));
    }
}

internal sealed class RegistroLogsPrueba<T> : ILogger<T>
{
    private readonly RegistroLogsPrueba _interno = new();

    public List<string> Mensajes => _interno.Messages();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _interno.Log(logLevel, eventId, state, exception, formatter);
    }
}

internal static class ExtensionesRegistroLogs
{
    public static List<string> Messages(this RegistroLogsPrueba registro) => registro.Mensajes;
}

internal sealed class RepositorioQsoEnMemoria : IRepositorioQso
{
    public List<Qso> Qsos { get; } = new();

    public Task<Qso?> ObtenerPorIdAsync(Guid id, CancellationToken ct) => Task.FromResult(Qsos.FirstOrDefault(q => q.Id == id));

    public Task<IReadOnlyList<Qso>> ObtenerTodosAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<Qso>>(Qsos.OrderByDescending(q => q.FechaHoraInicio).ToList());

    public Task<IReadOnlyList<Qso>> BuscarPorIndicativoAsync(Indicativo indicativo, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Qso>>(Qsos.Where(q => q.IndicativoContacto == indicativo || q.IndicativoPropio == indicativo).ToList());

    public Task AgregarAsync(Qso qso, CancellationToken ct)
    {
        Qsos.Add(qso);
        return Task.CompletedTask;
    }

    public Task ActualizarAsync(Qso qso, CancellationToken ct) => Task.CompletedTask;

    public Task<int> ContarAsync(CancellationToken ct) => Task.FromResult(Qsos.Count);

    public Task<ResultadoPaginado<Qso>> ObtenerPaginadoAsync(int pagina, int tamano, FiltroQso? filtro, CancellationToken ct) => throw new NotSupportedException();

    public Task<int> ContarConFiltroAsync(FiltroQso? filtro, CancellationToken ct) => throw new NotSupportedException();

    public Task EliminarAsync(Qso qso, CancellationToken ct)
    {
        Qsos.Remove(qso);
        return Task.CompletedTask;
    }

    public Task<bool> ExisteDuplicadoAsync(Indicativo indicativoContacto, DateTimeOffset fechaHoraInicio, Frecuencia frecuencia, ModoOperacion modo, CancellationToken ct) => Task.FromResult(false);
}

internal sealed class RepositorioEntregasEnMemoria : IRepositorioEntregas
{
    public List<EntregaQso> Entregas { get; } = new();

    public Task<EntregaQso?> ObtenerAsync(Guid qsoId, DestinoEntrega destino, CancellationToken ct) => Task.FromResult(Entregas.FirstOrDefault(e => e.QsoId == qsoId && e.Destino == destino));

    public Task<IReadOnlyList<EntregaQso>> ObtenerPorDestinoAsync(DestinoEntrega destino, CancellationToken ct) => Task.FromResult<IReadOnlyList<EntregaQso>>(Entregas.Where(e => e.Destino == destino).ToList());

    public Task<IReadOnlyDictionary<EstadoEntrega, int>> ContarPorEstadoAsync(DestinoEntrega destino, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<EstadoEntrega, int>>(Entregas.Where(e => e.Destino == destino).GroupBy(e => e.Estado).ToDictionary(g => g.Key, g => g.Count()));

    public Task AgregarAsync(EntregaQso entrega, CancellationToken ct)
    {
        Entregas.Add(entrega);
        return Task.CompletedTask;
    }
}

internal sealed class RepositorioCamposEnMemoria : IRepositorioCamposAdif
{
    public Dictionary<Guid, string> Datos { get; } = new();

    public Task<CamposAdifQso?> ObtenerAsync(Guid qsoId, CancellationToken ct) => Task.FromResult(Datos.TryGetValue(qsoId, out string? json) ? CamposAdifQso.Crear(qsoId, json) : null);

    public Task<IReadOnlyDictionary<Guid, string>> ObtenerVariosAsync(IReadOnlyCollection<Guid> qsoIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(Datos.Where(p => qsoIds.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value));

    public Task GuardarAsync(Guid qsoId, string camposJson, CancellationToken ct)
    {
        Datos[qsoId] = camposJson;
        return Task.CompletedTask;
    }
}

internal sealed class UnidadDeTrabajoFalsa : IUnidadDeTrabajo
{
    public int Guardados { get; private set; }

    public Task<int> GuardarCambiosAsync(CancellationToken ct = default)
    {
        Guardados++;
        return Task.FromResult(0);
    }
}

internal sealed class AlmacenFalso : IAlmacenCredenciales
{
    public Dictionary<(ServicioExterno, string, string), string> Secretos { get; } = new();

    public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
    {
        Secretos[(servicio, cuenta, nombreSecreto)] = secreto;
        return Task.CompletedTask;
    }

    public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) =>
        Task.FromResult(Secretos.TryGetValue((servicio, cuenta, nombreSecreto), out string? v) ? v : null);

    public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) => Task.FromResult(Secretos.Remove((servicio, cuenta, nombreSecreto)));
}

internal sealed class ConfiguracionFalsa : IServicioConfiguracion
{
    public ConfiguracionCompleta Actual { get; } = new();

    public Task<ConfiguracionCompleta> CargarAsync(CancellationToken ct = default) => Task.FromResult(Actual);

    public Task GuardarAsync(ConfiguracionCompleta configuracion, CancellationToken ct = default) => Task.CompletedTask;
}

internal sealed class ClienteWavelogGuionizado : IClienteWavelog
{
    public Queue<ResultadoWavelog> Respuestas { get; } = new();

    public Func<string, ResultadoWavelog>? Regla { get; set; }

    public List<string> Subidas { get; } = new();

    public Task<ResultadoWavelog> ValidarAsync(string urlBase, string clave, string perfilEstacion, CancellationToken ct) =>
        Task.FromResult(new ResultadoWavelog(TipoResultadoWavelog.Creado, "ok", 0));

    public Task<ResultadoWavelog> SubirAsync(string urlBase, string clave, string perfilEstacion, string adif, CancellationToken ct)
    {
        Subidas.Add(adif);
        if (Regla is not null)
        {
            return Task.FromResult(Regla(adif));
        }

        return Task.FromResult(Respuestas.Count > 0 ? Respuestas.Dequeue() : new ResultadoWavelog(TipoResultadoWavelog.Creado, "ok", 1));
    }
}

internal sealed class ManejadorHttpFalso : HttpMessageHandler
{
    public Func<HttpRequestMessage, string, HttpResponseMessage>? Responder { get; set; }

    public List<(Uri Uri, string Cuerpo)> Peticiones { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string cuerpo = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Peticiones.Add((request.RequestUri!, cuerpo));
        return Responder!(request, cuerpo);
    }
}

/// <summary>Cliente de Wavelog, servicio de entrega (estado por contacto, reintentos, secretos) e importacion de contactos.</summary>
public sealed class WavelogYImportacionTests
{
    private const string Clave = "wl-CLAVE-SECRETA-0123";

    private static Qso CrearQso(string indicativo, int minutos, double mhz = 14.074, ModoOperacion modo = ModoOperacion.FT8)
    {
        return Qso.Crear(new Indicativo("EA4TST"), new Indicativo(indicativo), DateTimeOffset.UtcNow.AddHours(-5).AddMinutes(minutos), Frecuencia.DesdeMHz(mhz), modo, "-10");
    }

    private sealed class Banco
    {
        public RepositorioQsoEnMemoria Qsos { get; } = new();

        public RepositorioEntregasEnMemoria Entregas { get; } = new();

        public RepositorioCamposEnMemoria Campos { get; } = new();

        public UnidadDeTrabajoFalsa Unidad { get; } = new();

        public AlmacenFalso Almacen { get; } = new();

        public ConfiguracionFalsa Configuracion { get; } = new();

        public ClienteWavelogGuionizado Cliente { get; } = new();

        public ControlEnviosConfirmaciones Control { get; } = new();

        public EstadoEntregaWavelogEnMemoria Estado { get; } = new();

        public RegistroLogsPrueba<ServicioEntregaWavelog> Registro { get; } = new();

        public List<TimeSpan> Esperas { get; } = new();

        public Banco(bool configurado = true)
        {
            Configuracion.Actual.Interoperabilidad.Wavelog.Activo = true;
            Configuracion.Actual.Interoperabilidad.Wavelog.PerfilEstacion = "1";
            if (configurado)
            {
                Almacen.Secretos[(ServicioExterno.Wavelog, ServicioEntregaWavelog.CuentaInstancia, ServicioEntregaWavelog.SecretoDireccion)] = "https://wavelog.ejemplo.test";
                Almacen.Secretos[(ServicioExterno.Wavelog, ServicioEntregaWavelog.CuentaInstancia, ServicioEntregaWavelog.SecretoClave)] = Clave;
            }
        }

        public ServicioEntregaWavelog Crear()
        {
            return new ServicioEntregaWavelog(Qsos, Entregas, Campos, Unidad, Cliente, Almacen, Configuracion, Control, Estado, Registro, null, (espera, ct) =>
            {
                Esperas.Add(espera);
                return Task.CompletedTask;
            });
        }

        public void AgregarQsos(int cantidad)
        {
            for (int i = 0; i < cantidad; i++)
            {
                string indicativo = "K" + (i % 9 + 1) + (char)('A' + i % 26) + (char)('A' + i / 26 % 26) + "X";
                Qsos.Qsos.Add(CrearQso(indicativo, i));
            }
        }
    }

    [Theory]
    [InlineData(201, "Creado")]
    [InlineData(401, "ClaveInvalida")]
    [InlineData(403, "SinPermisos")]
    [InlineData(429, "LimiteExcedido")]
    [InlineData(500, "SinRespuesta")]
    [InlineData(503, "SinRespuesta")]
    [InlineData(404, "Rechazado")]
    public void Interpretar_CodigoHttp_ClasificaElResultado(int codigo, string esperado)
    {
        // Act
        ResultadoWavelog resultado = ClienteWavelog.Interpretar((HttpStatusCode)codigo, "{\"status\":\"failed\",\"reason\":\"missing or wrong api key\"}");

        // Assert
        resultado.Tipo.ToString().Should().Be(esperado);
    }

    [Fact]
    public void Interpretar_AbortoConDuplicado_EsDuplicadoYSinDuplicadoEsRechazo()
    {
        // Act
        ResultadoWavelog duplicado = ClienteWavelog.Interpretar(HttpStatusCode.BadRequest, "{\"status\":\"abort\",\"messages\":[\"\",\"Date/Time: 2026-01-01 Callsign: W1AW Band: 20m Duplicate for EA4TST<br>\"],\"adif_count\":1,\"adif_errors\":1}");
        ResultadoWavelog rechazo = ClienteWavelog.Interpretar(HttpStatusCode.BadRequest, "{\"status\":\"abort\",\"messages\":[\"Station not accessible<br>\"]}");

        // Assert
        duplicado.Tipo.Should().Be(TipoResultadoWavelog.Duplicado);
        rechazo.Tipo.Should().Be(TipoResultadoWavelog.Rechazado);
        rechazo.Mensaje.Should().Contain("Station not accessible").And.NotContain("<br>");
    }

    [Fact]
    public void Interpretar_Estado200ConFailed_EsRechazo()
    {
        // Act
        ResultadoWavelog resultado = ClienteWavelog.Interpretar(HttpStatusCode.OK, "{\"status\":\"failed\",\"reason\":\"wrong JSON\"}");

        // Assert
        resultado.Tipo.Should().Be(TipoResultadoWavelog.Rechazado);
    }

    [Theory]
    [InlineData("https://wavelog.ejemplo.test", "https://wavelog.ejemplo.test/")]
    [InlineData("https://wavelog.ejemplo.test/", "https://wavelog.ejemplo.test/")]
    [InlineData("https://ejemplo.test/wavelog/index.php", "https://ejemplo.test/wavelog")]
    [InlineData("http://192.168.1.5:8080/", "http://192.168.1.5:8080/")]
    public void NormalizarDireccion_Valida_QuitaBarraFinalEIndexPhp(string entrada, string esperada)
    {
        // Act
        Uri? uri = ClienteWavelog.NormalizarDireccion(entrada);

        // Assert
        uri.Should().NotBeNull();
        uri!.ToString().Should().Be(esperada);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ftp://x.test")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://usuario:clave@x.test")]
    [InlineData("https://x.test/?key=1")]
    [InlineData("no es una url")]
    public void NormalizarDireccion_Invalida_DevuelveNull(string entrada)
    {
        // Act
        Uri? uri = ClienteWavelog.NormalizarDireccion(entrada);

        // Assert
        uri.Should().BeNull();
    }

    [Fact]
    public async Task Cliente_Subir_EnviaLaClaveSoloEnElCuerpoYNuncaEnLaDireccion()
    {
        // Arrange
        ManejadorHttpFalso manejador = new()
        {
            Responder = (_, _) => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"status\":\"created\",\"adif_count\":3,\"adif_errors\":0,\"messages\":[\"\"]}") }
        };
        ClienteWavelog cliente = new(new HttpClient(manejador));

        // Act
        ResultadoWavelog resultado = await cliente.SubirAsync("https://wavelog.ejemplo.test/", Clave, "7", "<call:5>W1AW <eor>", CancellationToken.None);

        // Assert
        resultado.Tipo.Should().Be(TipoResultadoWavelog.Creado);
        resultado.Aceptados.Should().Be(3);
        manejador.Peticiones.Should().ContainSingle();
        manejador.Peticiones[0].Uri.ToString().Should().Be("https://wavelog.ejemplo.test/index.php/api/qso").And.NotContain(Clave);
        using JsonDocument cuerpo = JsonDocument.Parse(manejador.Peticiones[0].Cuerpo);
        cuerpo.RootElement.GetProperty("key").GetString().Should().Be(Clave);
        cuerpo.RootElement.GetProperty("station_profile_id").GetString().Should().Be("7");
        cuerpo.RootElement.GetProperty("type").GetString().Should().Be("adif");
    }

    [Fact]
    public async Task Cliente_Validar_UsaLaRutaDeProbaSinCrearContactos()
    {
        // Arrange
        ManejadorHttpFalso manejador = new() { Responder = (_, _) => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"status\":\"created\",\"messages\":[\"Dryrun works\"]}") } };
        ClienteWavelog cliente = new(new HttpClient(manejador));

        // Act
        ResultadoWavelog resultado = await cliente.ValidarAsync("https://wavelog.ejemplo.test", Clave, "1", CancellationToken.None);

        // Assert
        resultado.Tipo.Should().Be(TipoResultadoWavelog.Creado);
        manejador.Peticiones[0].Uri.AbsolutePath.Should().EndWith("/api/qso/true");
    }

    [Fact]
    public async Task Cliente_ErrorDeRedONoResponde_EsSinRespuestaYElMensajeNoLlevaLaClave()
    {
        // Arrange
        ManejadorHttpFalso manejador = new() { Responder = (_, _) => throw new HttpRequestException("fallo con https://wavelog.ejemplo.test " + Clave) };
        ClienteWavelog cliente = new(new HttpClient(manejador));

        // Act
        ResultadoWavelog resultado = await cliente.SubirAsync("https://wavelog.ejemplo.test", Clave, "1", "<eor>", CancellationToken.None);

        // Assert
        resultado.Tipo.Should().Be(TipoResultadoWavelog.SinRespuesta);
        resultado.Mensaje.Should().NotContain(Clave);
    }

    [Fact]
    public async Task Servicio_Subir100Contactos_QuedanEnviadosYReenviarElMismoLoteNoCreaDuplicados()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(100);
        ServicioEntregaWavelog servicio = banco.Crear();

        // Act
        ResumenEntrega primera = await servicio.SubirPendientesAsync(CancellationToken.None);
        int subidasTrasPrimera = banco.Cliente.Subidas.Count;
        ResumenEntrega segunda = await servicio.SubirPendientesAsync(CancellationToken.None);

        // Assert
        primera.Enviados.Should().Be(100);
        banco.Entregas.Entregas.Should().HaveCount(100).And.OnlyContain(e => e.Estado == EstadoEntrega.Enviado && e.FechaEnvio.HasValue);
        segunda.Enviados.Should().Be(0);
        banco.Cliente.Subidas.Should().HaveCount(subidasTrasPrimera, "el segundo envio no manda nada: ya estan enviados");
    }

    [Fact]
    public async Task Servicio_ContactosEnVariosLotes_RespetaElTamanoDeLote()
    {
        // Arrange
        Banco banco = new();
        banco.Configuracion.Actual.Interoperabilidad.Wavelog.TamanoLote = 40;
        banco.AgregarQsos(100);

        // Act
        await banco.Crear().SubirPendientesAsync(CancellationToken.None);

        // Assert
        banco.Cliente.Subidas.Should().HaveCount(3);
    }

    [Fact]
    public async Task Servicio_InstanciaSinRespuesta_ContactosSiguenPendientesYSeReintentaConEsperaCreciente()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(5);
        banco.Cliente.Regla = _ => new ResultadoWavelog(TipoResultadoWavelog.SinRespuesta, "sin respuesta", 0);
        ServicioEntregaWavelog servicio = banco.Crear();

        // Act
        ResumenEntrega resumen = await servicio.SubirPendientesAsync(CancellationToken.None);

        // Assert
        resumen.Enviados.Should().Be(0);
        resumen.Pendientes.Should().Be(5);
        banco.Entregas.Entregas.Should().OnlyContain(e => e.Estado == EstadoEntrega.Pendiente);
        banco.Cliente.Subidas.Should().HaveCount(5, "el disyuntor se abre tras 5 fallos seguidos");
        banco.Esperas.Should().Equal(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(240));
    }

    [Fact]
    public async Task Servicio_LaEsperaCreceHastaElTopeDe15Minutos()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(2);
        banco.Configuracion.Actual.Interoperabilidad.Wavelog.MaximoIntentos = 8;
        banco.Cliente.Regla = _ => new ResultadoWavelog(TipoResultadoWavelog.SinRespuesta, "sin respuesta", 0);
        ControlEnviosConfirmaciones controlSinDisyuntor = banco.Control;

        // Act: se simula un disyuntor que no se abre reiniciando los fallos entre intentos
        banco.Cliente.Regla = _ =>
        {
            controlSinDisyuntor.RegistrarExito(ServicioExterno.Wavelog);
            return new ResultadoWavelog(TipoResultadoWavelog.SinRespuesta, "sin respuesta", 0);
        };
        await banco.Crear().SubirPendientesAsync(CancellationToken.None);

        // Assert
        banco.Esperas.Should().HaveCount(7);
        banco.Esperas.Max().Should().Be(TimeSpan.FromMinutes(15));
        banco.Cliente.Subidas.Should().HaveCount(8);
    }

    [Fact]
    public async Task Servicio_ClaveInvalida_ExplicaYNoEnviaNadaMas()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(10);
        banco.Configuracion.Actual.Interoperabilidad.Wavelog.TamanoLote = 5;
        banco.Cliente.Regla = _ => new ResultadoWavelog(TipoResultadoWavelog.ClaveInvalida, "La instancia rechazo la clave.", 0);

        // Act
        ResumenEntrega resumen = await banco.Crear().SubirPendientesAsync(CancellationToken.None);

        // Assert
        resumen.Detenido.Should().BeTrue();
        resumen.Mensaje.Should().Contain("rechazo la clave");
        banco.Cliente.Subidas.Should().HaveCount(1);
        banco.Entregas.Entregas.Should().BeEmpty();
    }

    [Fact]
    public async Task Servicio_DuplicadoYRechazo_QuedanMarcadosSinReintento()
    {
        // Arrange
        Banco banco = new();
        banco.Qsos.Qsos.Add(CrearQso("W1AAA", 1));
        banco.Qsos.Qsos.Add(CrearQso("W1BBB", 2));
        banco.Qsos.Qsos.Add(CrearQso("W1CCC", 3));
        banco.Cliente.Regla = adif =>
        {
            if (adif.Contains("W1AAA", StringComparison.Ordinal) && adif.Contains("W1BBB", StringComparison.Ordinal))
            {
                return new ResultadoWavelog(TipoResultadoWavelog.Rechazado, "aborto", 0);
            }

            if (adif.Contains("W1AAA", StringComparison.Ordinal))
            {
                return new ResultadoWavelog(TipoResultadoWavelog.Duplicado, "dup", 0);
            }

            return adif.Contains("W1BBB", StringComparison.Ordinal)
                ? new ResultadoWavelog(TipoResultadoWavelog.Rechazado, "Station not accessible", 0)
                : new ResultadoWavelog(TipoResultadoWavelog.Creado, "ok", 1);
        };

        // Act
        ResumenEntrega resumen = await banco.Crear().SubirPendientesAsync(CancellationToken.None);
        ResumenEntrega otra = await banco.Crear().SubirPendientesAsync(CancellationToken.None);

        // Assert
        resumen.Enviados.Should().Be(1);
        resumen.Duplicados.Should().Be(1);
        resumen.Rechazados.Should().Be(1);
        banco.Entregas.Entregas.Single(e => e.Estado == EstadoEntrega.Rechazado).Motivo.Should().Be("Station not accessible");
        otra.Enviados.Should().Be(0);
    }

    [Fact]
    public async Task Servicio_ReenviarRango_SoloManda_LosQueNoEstanEnviadosOSiSeForzaTodos()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(6);
        ServicioEntregaWavelog servicio = banco.Crear();
        await servicio.SubirPendientesAsync(CancellationToken.None);
        banco.Cliente.Subidas.Clear();
        DateOnly desde = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        DateOnly hasta = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));

        // Act
        ResumenEntrega sinForzar = await servicio.ReenviarRangoAsync(desde, hasta, false, CancellationToken.None);
        ResumenEntrega forzando = await servicio.ReenviarRangoAsync(desde, hasta, true, CancellationToken.None);

        // Assert
        sinForzar.Enviados.Should().Be(0);
        forzando.Enviados.Should().Be(6);
    }

    [Fact]
    public async Task Servicio_ReenviarRango_FueraDelRango_NoEnviaNada()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(3);

        // Act
        ResumenEntrega resumen = await banco.Crear().ReenviarRangoAsync(new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 31), true, CancellationToken.None);

        // Assert
        resumen.Enviados.Should().Be(0);
        banco.Cliente.Subidas.Should().BeEmpty();
    }

    [Fact]
    public async Task Servicio_SinConfigurarODesactivado_NoSubeNada()
    {
        // Arrange
        Banco sinCredenciales = new(configurado: false);
        sinCredenciales.AgregarQsos(2);
        Banco desactivado = new();
        desactivado.AgregarQsos(2);
        desactivado.Configuracion.Actual.Interoperabilidad.Wavelog.Activo = false;

        // Act
        ResumenEntrega a = await sinCredenciales.Crear().SubirPendientesAsync(CancellationToken.None);
        ResumenEntrega b = await desactivado.Crear().SubirPendientesAsync(CancellationToken.None);

        // Assert
        a.Detenido.Should().BeTrue();
        b.Detenido.Should().BeTrue();
        sinCredenciales.Cliente.Subidas.Should().BeEmpty();
        desactivado.Cliente.Subidas.Should().BeEmpty();
    }

    [Fact]
    public async Task Servicio_Registros_NuncaContienenLaClaveNiLaDireccion()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(3);
        banco.Cliente.Regla = _ => new ResultadoWavelog(TipoResultadoWavelog.SinRespuesta, "sin respuesta", 0);

        // Act
        await banco.Crear().SubirPendientesAsync(CancellationToken.None);
        await banco.Crear().ProbarAsync(CancellationToken.None);

        // Assert
        banco.Registro.Mensajes.Should().NotContain(m => m.Contains(Clave, StringComparison.Ordinal) || m.Contains("wavelog.ejemplo.test", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Servicio_Estado_NoDevuelveLaClaveYCuentaPendientes()
    {
        // Arrange
        Banco banco = new();
        banco.AgregarQsos(4);
        ServicioEntregaWavelog servicio = banco.Crear();

        // Act
        EstadoWavelog antes = await servicio.ObtenerEstadoAsync(CancellationToken.None);
        await servicio.SubirPendientesAsync(CancellationToken.None);
        EstadoWavelog despues = await servicio.ObtenerEstadoAsync(CancellationToken.None);

        // Assert
        antes.Pendientes.Should().Be(4);
        despues.Enviados.Should().Be(4);
        despues.Pendientes.Should().Be(0);
        JsonSerializer.Serialize(despues).Should().NotContain(Clave);
        despues.Direccion.Should().Be("https://wavelog.ejemplo.test");
    }

    [Fact]
    public async Task Servicio_GuardarCredenciales_VanAlAlmacenYUnaClaveVaciaConservaLaActual()
    {
        // Arrange
        Banco banco = new(configurado: false);
        ServicioEntregaWavelog servicio = banco.Crear();

        // Act
        await servicio.GuardarCredencialesAsync("https://wavelog.ejemplo.test/", Clave, CancellationToken.None);
        await servicio.GuardarCredencialesAsync("https://otra.ejemplo.test", null, CancellationToken.None);

        // Assert
        banco.Almacen.Secretos[(ServicioExterno.Wavelog, "instancia", "apikey")].Should().Be(Clave);
        banco.Almacen.Secretos[(ServicioExterno.Wavelog, "instancia", "url")].Should().StartWith("https://otra.ejemplo.test");
        Func<Task> invalida = () => servicio.GuardarCredencialesAsync("ftp://x", "k", CancellationToken.None);
        await invalida.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Importacion_ContactoNuevo_SeGuardaYSeAvisaConElOrigen()
    {
        // Arrange
        (ServicioImportacionContactos servicio, RepositorioQsoEnMemoria repo, PublicadorQsoGuardado publicador) = CrearImportador();
        string? origen = null;
        publicador.QsoGuardado += (_, a) => origen = a.Origen;
        ContactoEntrante contacto = new("DL1ABC", "EA4TST", DateTimeOffset.UtcNow.AddMinutes(-3), null, 14_074_000, "FT8", "-10", "-12", "JO31", null, null, "udp");

        // Act
        DetalleContactoEntrante resultado = await servicio.ImportarContactoAsync(contacto, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        resultado.Resultado.Should().Be(ResultadoContactoEntrante.Guardado);
        repo.Qsos.Should().ContainSingle();
        repo.Qsos[0].SenalRecibida.Should().Be("-12");
        origen.Should().Be("udp");
    }

    [Fact]
    public async Task Importacion_MismoContactoDosVeces_GuardaUnoSolo()
    {
        // Arrange
        (ServicioImportacionContactos servicio, RepositorioQsoEnMemoria repo, _) = CrearImportador();
        DateTimeOffset hora = DateTimeOffset.UtcNow.AddMinutes(-10);
        ContactoEntrante a = new("DL1ABC", null, hora, null, 14_074_000, "FT8", null, null, null, null, null, "udp");
        ContactoEntrante b = a with { Inicio = hora.AddMinutes(2) };

        // Act
        DetalleContactoEntrante primero = await servicio.ImportarContactoAsync(a, TimeSpan.FromMinutes(5), CancellationToken.None);
        DetalleContactoEntrante segundo = await servicio.ImportarContactoAsync(b, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        primero.Resultado.Should().Be(ResultadoContactoEntrante.Guardado);
        segundo.Resultado.Should().Be(ResultadoContactoEntrante.Duplicado);
        repo.Qsos.Should().ContainSingle();
    }

    [Theory]
    [InlineData("NO VALIDO!!", 14_074_000, "FT8")]
    [InlineData("DL1ABC", 0, "FT8")]
    [InlineData("DL1ABC", 14_074_000, "MODOINVENTADO")]
    [InlineData("DL1ABC", 14_074_000, "")]
    public async Task Importacion_DatosInvalidos_SeRechazanConMotivo(string indicativo, long hz, string modo)
    {
        // Arrange
        (ServicioImportacionContactos servicio, RepositorioQsoEnMemoria repo, _) = CrearImportador();
        ContactoEntrante contacto = new(indicativo, null, DateTimeOffset.UtcNow.AddMinutes(-1), null, hz, modo, null, null, null, null, null, "n1mm");

        // Act
        DetalleContactoEntrante resultado = await servicio.ImportarContactoAsync(contacto, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        resultado.Resultado.Should().Be(ResultadoContactoEntrante.Rechazado);
        resultado.Motivo.Should().NotBeNullOrWhiteSpace();
        repo.Qsos.Should().BeEmpty();
    }

    [Fact]
    public async Task Importacion_HoraEnElFuturoLejano_SeRechaza()
    {
        // Arrange
        (ServicioImportacionContactos servicio, _, _) = CrearImportador();
        ContactoEntrante contacto = new("DL1ABC", null, DateTimeOffset.UtcNow.AddDays(2), null, 14_074_000, "FT8", null, null, null, null, null, "udp");

        // Act
        DetalleContactoEntrante resultado = await servicio.ImportarContactoAsync(contacto, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        resultado.Resultado.Should().Be(ResultadoContactoEntrante.Rechazado);
    }

    [Fact]
    public async Task Importacion_AdifDosVeces_LaSegundaNoCreaContactosNuevos()
    {
        // Arrange
        (ServicioImportacionContactos servicio, RepositorioQsoEnMemoria repo, _) = CrearImportador();
        string adif = "<adif_ver:5>3.1.4<eoh>\n<call:6>DL1ABC<qso_date:8>20250302<time_on:6>183000<freq:9>14.074000<mode:3>FT8<rst_sent:3>-10<submode:4>XYZW<app_log4om_id:4>1234<eor>\n"
                      + "<call:6>EA5XYZ<qso_date:8>20250302<time_on:6>184000<freq:9>14.074000<mode:3>FT8<eor>\n";

        // Act
        ResumenImportacion primera = await servicio.ImportarAdifAsync(adif, "adif", "generico", TimeSpan.FromMinutes(5), CancellationToken.None);
        ResumenImportacion segunda = await servicio.ImportarAdifAsync(adif, "adif", "generico", TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        primera.Nuevos.Should().Be(2);
        segunda.Nuevos.Should().Be(0);
        segunda.Duplicados.Should().Be(2);
        repo.Qsos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Importacion_AdifConRegistroInvalidoYRepetidoEnElFichero_ResumenConRechazadosYDuplicados()
    {
        // Arrange
        (ServicioImportacionContactos servicio, _, _) = CrearImportador();
        string adif = "<eoh>\n<call:6>DL1ABC<qso_date:8>20250302<time_on:6>183000<freq:9>14.074000<mode:3>FT8<eor>\n"
                      + "<call:6>DL1ABC<qso_date:8>20250302<time_on:6>183100<freq:9>14.074000<mode:3>FT8<eor>\n"
                      + "<call:3>???<qso_date:8>20250302<time_on:6>183000<freq:9>14.074000<mode:3>FT8<eor>\n";

        // Act
        ResumenImportacion resumen = await servicio.ImportarAdifAsync(adif, "adif", "generico", TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        resumen.Nuevos.Should().Be(1);
        resumen.Duplicados.Should().Be(1);
        resumen.Rechazados.Should().Be(1);
        resumen.Detalles.Should().NotBeEmpty();
    }

    private static (ServicioImportacionContactos Servicio, RepositorioQsoEnMemoria Repositorio, PublicadorQsoGuardado Publicador) CrearImportador()
    {
        RepositorioQsoEnMemoria repo = new();
        PublicadorQsoGuardado publicador = new();
        ServicioImportacionContactos servicio = new(
            repo,
            new UnidadDeTrabajoFalsa(),
            new DetectorDuplicados(repo),
            publicador,
            new RepositorioCamposEnMemoria(),
            new ConfiguracionFalsa(),
            new Mock<ILogger<ServicioImportacionContactos>>().Object);
        return (servicio, repo, publicador);
    }
}
