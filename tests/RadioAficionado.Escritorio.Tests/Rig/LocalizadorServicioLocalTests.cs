using FluentAssertions;
using RadioAficionado.Escritorio.Rig;

namespace RadioAficionado.Escritorio.Tests.Rig;

/// <summary>Pruebas de <see cref="LocalizadorServicioLocal"/> con comprobador y lanzador simulados.</summary>
[Collection("IdiomaEscritorio")]
public sealed class LocalizadorServicioLocalTests
{
    private sealed class ComprobadorFalso : IComprobadorSaludServicio
    {
        public Func<int, bool> Responde { get; set; } = _ => false;

        public Exception? Fallo { get; set; }

        public int Consultas { get; private set; }

        public Task<bool> EstaArribaAsync(string urlSalud, CancellationToken ct = default)
        {
            Consultas++;
            if (Fallo is not null)
            {
                throw Fallo;
            }

            return Task.FromResult(Responde(Consultas));
        }
    }

    private sealed class LanzadorFalso : ILanzadorProcesos
    {
        public HashSet<string> Existentes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? FalloAlLanzar { get; set; }

        public List<(string Archivo, IReadOnlyList<string> Argumentos, string? Carpeta)> Lanzados { get; } = new();

        public bool Existe(string ruta) => Existentes.Contains(ruta);

        public void Lanzar(string archivo, IReadOnlyList<string> argumentos, string? carpetaTrabajo)
        {
            if (FalloAlLanzar is not null)
            {
                throw FalloAlLanzar;
            }

            Lanzados.Add((archivo, argumentos, carpetaTrabajo));
        }
    }

    private static readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-servicio-falso");

    private static string Exe => Path.Combine(_carpeta, OperatingSystem.IsWindows() ? "RadioAficionado.Servicio.exe" : "RadioAficionado.Servicio");

    private static string Dll => Path.Combine(_carpeta, "RadioAficionado.Servicio.dll");

    private readonly ComprobadorFalso _comprobador = new();
    private readonly LanzadorFalso _lanzador = new();

    private LocalizadorServicioLocal Crear(string? rutaConfigurada = null) => new(
        _comprobador,
        _lanzador,
        new OpcionesServicioLocal("http://localhost:5200", rutaConfigurada, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(10)),
        _carpeta);

    [Fact]
    public async Task AsegurarAsync_ElServicioYaResponde_NoLanzaNada()
    {
        // Arrange
        _comprobador.Responde = _ => true;

        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

        // Assert
        resultado.Disponible.Should().BeTrue();
        resultado.LoIniciamos.Should().BeFalse();
        resultado.Codigo.Should().Be("servicio_ok");
        _lanzador.Lanzados.Should().BeEmpty();
    }

    [Fact]
    public async Task AsegurarAsync_EjecutableJuntoALaAplicacion_LoLanzaSinArgumentosYEspera()
    {
        // Arrange
        _lanzador.Existentes.Add(Exe);
        _comprobador.Responde = consulta => consulta >= 4;

        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

        // Assert
        resultado.Disponible.Should().BeTrue();
        resultado.LoIniciamos.Should().BeTrue();
        resultado.Codigo.Should().Be("servicio_iniciado");
        _lanzador.Lanzados.Should().ContainSingle();
        _lanzador.Lanzados[0].Archivo.Should().Be(Exe);
        _lanzador.Lanzados[0].Argumentos.Should().BeEmpty();
    }

    [Fact]
    public async Task AsegurarAsync_SoloHayDll_LoLanzaConDotnetYLaRutaComoArgumento()
    {
        // Arrange
        _lanzador.Existentes.Add(Dll);
        _comprobador.Responde = consulta => consulta >= 2;

        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

        // Assert
        resultado.Disponible.Should().BeTrue();
        _lanzador.Lanzados.Single().Archivo.Should().Be("dotnet");
        _lanzador.Lanzados.Single().Argumentos.Should().Equal(Dll);
    }

    [Fact]
    public async Task AsegurarAsync_RutaConfigurada_TienePrioridadSobreLaDeLaAplicacion()
    {
        // Arrange
        string personalizada = Path.Combine(Path.GetTempPath(), "otro", "Servicio.exe");
        _lanzador.Existentes.Add(personalizada);
        _lanzador.Existentes.Add(Exe);
        _comprobador.Responde = consulta => consulta >= 2;

        // Act
        await Crear(personalizada).AsegurarAsync();

        // Assert
        _lanzador.Lanzados.Single().Archivo.Should().Be(personalizada);
    }

    [Fact]
    public async Task AsegurarAsync_NoSeEncuentraElServicio_ExplicaComoIniciarloConLaDireccionYNoLanza()
    {
        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

        // Assert
        resultado.Disponible.Should().BeFalse();
        resultado.Codigo.Should().Be("servicio_no_encontrado");
        resultado.Mensaje.Should().Contain("RadioAficionado.Servicio").And.Contain("http://localhost:5200").And.Contain("Recargar");
        _lanzador.Lanzados.Should().BeEmpty();
    }

    [Fact]
    public async Task AsegurarAsync_ElServicioNoResponde_DevuelveMensajeConElTiempoEsperado()
    {
        // Arrange
        _lanzador.Existentes.Add(Exe);

        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

        // Assert
        resultado.Disponible.Should().BeFalse();
        resultado.LoIniciamos.Should().BeTrue();
        resultado.Codigo.Should().Be("servicio_no_arranca");
        resultado.Mensaje.Should().Contain("logs");
    }

    [Fact]
    public async Task AsegurarAsync_ElLanzadorFalla_NoLanzaYDevuelveElMotivo()
    {
        // Arrange
        _lanzador.Existentes.Add(Exe);
        _lanzador.FalloAlLanzar = new InvalidOperationException("acceso denegado");

        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

        // Assert
        resultado.Disponible.Should().BeFalse();
        resultado.Codigo.Should().Be("servicio_error_lanzar");
        resultado.Mensaje.Should().Contain("acceso denegado");
    }

    [Fact]
    public async Task AsegurarAsync_ElComprobadorLanza_NuncaPropagaLaExcepcion()
    {
        // Arrange
        _comprobador.Fallo = new InvalidOperationException("fallo inesperado");

        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

        // Assert
        resultado.Disponible.Should().BeFalse();
    }

    [Fact]
    public async Task AsegurarAsync_Cancelado_NoLanzaYDevuelveNoDisponible()
    {
        // Arrange
        _lanzador.Existentes.Add(Exe);
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();

        // Act
        ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync(cts.Token);

        // Assert
        resultado.Disponible.Should().BeFalse();
    }

    [Fact]
    public async Task AsegurarAsync_DosLlamadasSimultaneas_LanzanElServicioUnaSolaVez()
    {
        // Arrange
        _lanzador.Existentes.Add(Exe);
        _comprobador.Responde = consulta => consulta >= 6;
        LocalizadorServicioLocal localizador = Crear();

        // Act
        await Task.WhenAll(localizador.AsegurarAsync(), localizador.AsegurarAsync());

        // Assert
        _lanzador.Lanzados.Should().HaveCount(1);
    }

    [Fact]
    public async Task AsegurarAsync_EnIngles_ElMensajeVieneEnIngles()
    {
        // Arrange
        TextosRig.Instancia.EstablecerIdioma("en");
        try
        {
            // Act
            ResultadoLocalizacionServicio resultado = await Crear().AsegurarAsync();

            // Assert
            resultado.Mensaje.Should().Contain("was not found").And.Contain("Reload");
        }
        finally
        {
            TextosRig.Instancia.EstablecerIdioma("es");
        }
    }

    [Fact]
    public void OpcionesServicioLocal_DerivaLasUrlsDelHubYDeSalud()
    {
        // Arrange
        OpcionesServicioLocal opciones = new("http://localhost:5200/", null, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(10));

        // Assert
        opciones.UrlHub.Should().Be("http://localhost:5200/hubs/rig");
        opciones.UrlSalud.Should().Be("http://localhost:5200/health");
    }

    [Fact]
    public void TextosRig_TieneLasMismasClavesEnEspanolYEnIngles()
    {
        TextosRig.ClavesEn.Should().BeEquivalentTo(TextosRig.ClavesEs);
    }
}
