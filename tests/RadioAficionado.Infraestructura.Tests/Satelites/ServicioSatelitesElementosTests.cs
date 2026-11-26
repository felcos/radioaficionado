using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Satelites;

namespace RadioAficionado.Infraestructura.Tests.Satelites;

/// <summary>Persistencia, antiguedad, descarga validada, reintentos con espera creciente e importacion de elementos orbitales (sin red).</summary>
public sealed class ServicioSatelitesElementosTests
{
    private static readonly DateTime _ahora = new(2024, 1, 3, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Coordenadas _madrid = new(40.4168, -3.7038);

    private static (ServicioSatelites Servicio, AlmacenTleMemoria Almacen, RelojDePrueba Reloj, ManejadorHttpFalso Http) Crear(
        ManejadorHttpFalso http,
        string? copiaInicial = null,
        Action<ConfiguracionSatelites>? configurar = null)
    {
        AlmacenTleMemoria almacen = new();
        if (copiaInicial is not null)
        {
            almacen.Copia = new TleGuardado(copiaInicial, _ahora.AddDays(-1), "red");
        }

        ConfiguracionSatelites cfg = new();
        configurar?.Invoke(cfg);
        RelojDePrueba reloj = new(_ahora);
        ServicioSatelites servicio = new(NullLogger<ServicioSatelites>.Instance, new HttpClient(http), cfg, almacen, reloj);
        return (servicio, almacen, reloj, http);
    }

    [Fact]
    public async Task ObtenerInfo_ConCopiaLocalYSinRed_IndicaLaAntiguedadSinLlamarALaRed()
    {
        // Arrange
        (ServicioSatelites s, _, _, ManejadorHttpFalso http) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544, 24, 1.5, "ISS"), c => c.DescargaAutomatica = false);

        // Act
        InfoElementosOrbitales info = await s.ObtenerInfoAsync(25544);

        // Assert
        info.Nivel.Should().Be(NivelAntiguedadTle.Reciente);
        info.AntiguedadDias.Should().BeApproximately(2.0, 0.01);
        http.Llamadas.Should().Be(0);
    }

    [Theory]
    [InlineData(2.0, NivelAntiguedadTle.Reciente)]
    [InlineData(8.0, NivelAntiguedadTle.Antiguo)]
    [InlineData(40.0, NivelAntiguedadTle.Caducado)]
    public async Task ObtenerInfo_ClasificaLaAntiguedadDeLosElementos(double antiguedadDias, NivelAntiguedadTle esperado)
    {
        // Arrange
        DateTime epoca = _ahora - TimeSpan.FromDays(antiguedadDias);
        double dia = epoca.DayOfYear + epoca.TimeOfDay.TotalDays;
        string tle = ApoyoSatelites.Tle(25544, epoca.Year % 100, dia, "ISS");
        (ServicioSatelites s, _, _, _) = Crear(ManejadorHttpFalso.Falla(), tle, c => c.DescargaAutomatica = false);

        // Act
        InfoElementosOrbitales info = await s.ObtenerInfoAsync(25544);

        // Assert
        info.Nivel.Should().Be(esperado);
    }

    [Fact]
    public async Task ObtenerInfo_ConUnSateliteSinElementos_EsDesconocido()
    {
        // Arrange
        (ServicioSatelites s, _, _, _) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544), c => c.DescargaAutomatica = false);

        // Act
        InfoElementosOrbitales info = await s.ObtenerInfoAsync(99999);

        // Assert
        info.Nivel.Should().Be(NivelAntiguedadTle.Desconocido);
    }

    [Fact]
    public async Task CalcularEstado_SinRedYConCopiaLocal_FuncionaConLosUltimosElementosGuardados()
    {
        // Arrange
        (ServicioSatelites s, _, _, ManejadorHttpFalso http) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544, 24, 1.5, "ISS"));

        // Act
        EstadoDopplerSatelite estado = await s.CalcularEstadoAsync(25544, _madrid, _ahora);

        // Assert
        estado.Posicion.Altitud.Should().BeInRange(380.0, 450.0);
        http.Llamadas.Should().BeLessThanOrEqualTo(1, "la copia de hace un dia es mas nueva que el intervalo de 6 h solo si no se pide actualizar");
    }

    [Fact]
    public async Task ObtenerTle_SinCopiaYSinRed_LanzaInvalidOperationException()
    {
        // Arrange
        (ServicioSatelites s, _, _, _) = Crear(ManejadorHttpFalso.Falla());

        // Act
        Func<Task> accion = () => s.CalcularEstadoAsync(25544, _madrid, _ahora);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Actualizar_ConDescargaValida_GuardaLaCopiaYDescartaLosCorruptos()
    {
        // Arrange
        string[] malo = ApoyoSatelites.Tle(40000, nombre: "MALO").Split('\n');
        string cuerpo = ApoyoSatelites.Tle(25544, 24, 3.0, "ISS") + malo[0] + "\n" + malo[1].Replace("98067A", "98068A") + "\n" + malo[2] + "\n" + ApoyoSatelites.Tle(27607, 24, 3.0, "SO-50");
        (ServicioSatelites s, AlmacenTleMemoria almacen, _, _) = Crear(ManejadorHttpFalso.Devuelve(cuerpo));

        // Act
        ResultadoActualizacionTle r = await s.ActualizarAsync(true);

        // Assert
        r.Exito.Should().BeTrue();
        r.Cargados.Should().Be(2);
        r.Descartados.Should().Be(1);
        r.Origen.Should().Be("red");
        almacen.Escrituras.Should().Be(1);
        almacen.Copia!.Texto.Should().Contain("ISS").And.Contain("SO-50").And.NotContain("MALO");
    }

    [Fact]
    public async Task Actualizar_ConLaRedCaida_ConservaLaCopiaAnteriorYNoLaSobrescribe()
    {
        // Arrange
        (ServicioSatelites s, AlmacenTleMemoria almacen, _, _) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544, 24, 1.5, "ISS"));
        string antes = almacen.Copia!.Texto;

        // Act
        ResultadoActualizacionTle r = await s.ActualizarAsync(true);

        // Assert
        r.Exito.Should().BeFalse();
        r.Origen.Should().Be("cache");
        r.Error.Should().Be("sin_conexion");
        r.Cargados.Should().Be(1);
        almacen.Copia!.Texto.Should().Be(antes);
        almacen.Escrituras.Should().Be(0);
    }

    [Fact]
    public async Task Actualizar_ConDescargaSinElementosValidos_NoSustituyeLaCopia()
    {
        // Arrange
        (ServicioSatelites s, AlmacenTleMemoria almacen, _, _) = Crear(ManejadorHttpFalso.Devuelve("<html>error</html>"), ApoyoSatelites.Tle(25544, 24, 1.5, "ISS"));

        // Act
        ResultadoActualizacionTle r = await s.ActualizarAsync(true);

        // Assert
        r.Exito.Should().BeFalse();
        r.Error.Should().Be("contenido_invalido");
        almacen.Escrituras.Should().Be(0);
    }

    [Fact]
    public async Task Actualizar_ConRespuestaMayorQueElMaximo_LaRechaza()
    {
        // Arrange
        string grande = ApoyoSatelites.Tle(25544) + new string('x', 5000);
        (ServicioSatelites s, _, _, _) = Crear(ManejadorHttpFalso.Devuelve(grande), null, c => c.TamanoMaximoDescargaBytes = 2000);

        // Act
        ResultadoActualizacionTle r = await s.ActualizarAsync(true);

        // Assert
        r.Exito.Should().BeFalse();
    }

    [Fact]
    public async Task Actualizar_ConUrlNoHttps_NoDescarga()
    {
        // Arrange
        (ServicioSatelites s, _, _, ManejadorHttpFalso http) = Crear(ManejadorHttpFalso.Devuelve(ApoyoSatelites.Tle(25544)), null, c => c.UrlTle = "http://ejemplo.invalid/tle");

        // Act
        ResultadoActualizacionTle r = await s.ActualizarAsync(true);

        // Assert
        r.Exito.Should().BeFalse();
        r.Error.Should().Be("url_no_https");
        http.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Reintentos_TrasUnFallo_EsperanCincoMinutosYDespuesElDoble()
    {
        // Arrange
        (ServicioSatelites s, _, RelojDePrueba reloj, ManejadorHttpFalso http) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544, 24, 1.0, "ISS"), c => c.IntervaloActualizacionTleMinutos = 1);
        reloj.Avanzar(TimeSpan.FromHours(1));

        // Act
        await s.CalcularEstadoAsync(25544, _madrid, _ahora.AddHours(1));
        int tras1 = http.Llamadas;
        reloj.Avanzar(TimeSpan.FromMinutes(2));
        await s.CalcularEstadoAsync(25544, _madrid, _ahora.AddHours(1));
        int dentroDeLaEspera = http.Llamadas;
        reloj.Avanzar(TimeSpan.FromMinutes(4));
        await s.CalcularEstadoAsync(25544, _madrid, _ahora.AddHours(1));
        int trasLaEspera = http.Llamadas;
        reloj.Avanzar(TimeSpan.FromMinutes(6));
        await s.CalcularEstadoAsync(25544, _madrid, _ahora.AddHours(1));
        int dentroDeLaSegunda = http.Llamadas;

        // Assert
        tras1.Should().Be(1);
        dentroDeLaEspera.Should().Be(1, "dentro de los 5 minutos de espera no se reintenta");
        trasLaEspera.Should().Be(2, "pasados 5 minutos se reintenta");
        dentroDeLaSegunda.Should().Be(2, "tras el segundo fallo la espera es de 10 minutos");
    }

    [Fact]
    public async Task Importar_AnadeLosElementosALaCopiaLocalSinPerderLosExistentes()
    {
        // Arrange
        (ServicioSatelites s, AlmacenTleMemoria almacen, _, _) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544, 24, 1.5, "ISS"), c => c.DescargaAutomatica = false);

        // Act
        ResultadoActualizacionTle r = await s.ImportarAsync(ApoyoSatelites.Tle(44909, 24, 2.0, "RS-44"));

        // Assert
        r.Exito.Should().BeTrue();
        r.Origen.Should().Be("archivo");
        almacen.Copia!.Texto.Should().Contain("ISS").And.Contain("RS-44");
        (await s.ObtenerInfoAsync(25544)).Nivel.Should().NotBe(NivelAntiguedadTle.Desconocido);
        (await s.ObtenerInfoAsync(44909)).Nivel.Should().NotBe(NivelAntiguedadTle.Desconocido);
    }

    [Fact]
    public async Task Importar_ConElementoMasAntiguoQueElExistente_NoLoSustituye()
    {
        // Arrange
        (ServicioSatelites s, _, _, _) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544, 24, 3.0, "ISS"), c => c.DescargaAutomatica = false);

        // Act
        await s.ImportarAsync(ApoyoSatelites.Tle(25544, 24, 1.0, "ISS"));
        InfoElementosOrbitales info = await s.ObtenerInfoAsync(25544);

        // Assert
        info.EpocaUtc!.Value.Day.Should().Be(3);
    }

    [Fact]
    public async Task Importar_ConArchivoSinElementosValidos_Falla()
    {
        // Arrange
        (ServicioSatelites s, AlmacenTleMemoria almacen, _, _) = Crear(ManejadorHttpFalso.Falla(), null, c => c.DescargaAutomatica = false);

        // Act
        ResultadoActualizacionTle r = await s.ImportarAsync("esto no es un archivo de elementos orbitales");

        // Assert
        r.Exito.Should().BeFalse();
        almacen.Escrituras.Should().Be(0);
    }

    [Fact]
    public async Task PredecirPasos_ConElevacionMinimaPorLlamada_FiltraLosPasos()
    {
        // Arrange
        (ServicioSatelites s, _, _, _) = Crear(ManejadorHttpFalso.Falla(), ApoyoSatelites.Tle(25544, 24, 1.5, "ISS"), c => c.DescargaAutomatica = false);

        // Act
        IReadOnlyList<PasoSatelite> todos = await s.PredecirPasosAsync(25544, _madrid, _ahora, _ahora.AddDays(2), 1.0);
        IReadOnlyList<PasoSatelite> altos = await s.PredecirPasosAsync(25544, _madrid, _ahora, _ahora.AddDays(2), 45.0);

        // Assert
        altos.Count.Should().BeLessThan(todos.Count);
        altos.Should().OnlyContain(p => p.ElevacionMaxima >= 45.0);
    }
}

/// <summary>Almacen de elementos en disco: escritura atomica, cabecera con fecha y validacion de lectura.</summary>
public sealed class AlmacenTleEnDiscoTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-tle-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    [Fact]
    public async Task GuardarYLeer_ConservaTextoFechaYOrigen()
    {
        // Arrange
        AlmacenTleEnDisco almacen = new(Path.Combine(_carpeta, "tle.txt"));
        DateTime fecha = new(2026, 11, 25, 8, 30, 0, DateTimeKind.Utc);

        // Act
        await almacen.GuardarAsync(new TleGuardado(ApoyoSatelites.Tle(25544, nombre: "ISS").Trim(), fecha, "red"));
        TleGuardado? leido = await almacen.LeerAsync();

        // Assert
        leido.Should().NotBeNull();
        leido!.FechaUtc.Should().Be(fecha);
        leido.Origen.Should().Be("red");
        leido.Texto.Should().Contain("ISS");
    }

    [Fact]
    public async Task Guardar_NoDejaArchivoTemporalYSustituyeLaCopiaAnterior()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "tle.txt");
        AlmacenTleEnDisco almacen = new(ruta);
        await almacen.GuardarAsync(new TleGuardado(ApoyoSatelites.Tle(25544, nombre: "ISS").Trim(), DateTime.UtcNow, "red"));

        // Act
        await almacen.GuardarAsync(new TleGuardado(ApoyoSatelites.Tle(27607, nombre: "SO-50").Trim(), DateTime.UtcNow, "archivo"));

        // Assert
        File.Exists(ruta + ".tmp").Should().BeFalse();
        (await almacen.LeerAsync())!.Texto.Should().Contain("SO-50");
    }

    [Fact]
    public async Task Guardar_ConTextoSinElementosValidos_LanzaYNoCreaArchivo()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "tle.txt");
        AlmacenTleEnDisco almacen = new(ruta);

        // Act
        Func<Task> accion = () => almacen.GuardarAsync(new TleGuardado("basura", DateTime.UtcNow, "red"));

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
        File.Exists(ruta).Should().BeFalse();
    }

    [Fact]
    public async Task Leer_ConArchivoCorrupto_DevuelveNull()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string ruta = Path.Combine(_carpeta, "tle.txt");
        await File.WriteAllTextAsync(ruta, "# RA-TLE v1 fecha=2026-01-01T00:00:00Z origen=red\nbasura sin elementos");
        AlmacenTleEnDisco almacen = new(ruta);

        // Act
        TleGuardado? leido = await almacen.LeerAsync();

        // Assert
        leido.Should().BeNull();
    }

    [Fact]
    public async Task Leer_SinArchivo_DevuelveNull()
    {
        // Arrange
        AlmacenTleEnDisco almacen = new(Path.Combine(_carpeta, "no-existe.txt"));

        // Act
        TleGuardado? leido = await almacen.LeerAsync();

        // Assert
        leido.Should().BeNull();
    }
}
