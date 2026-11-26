using System.Text;
using FluentAssertions;
using RadioAficionado.Nativo.Rig.Empaquetado;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas del verificador y empaquetador de Hamlib (Fase 8 del PRP control-rig-hamlib): version y SHA-256 contra el manifiesto,
/// seguro por defecto y sin copiar nada si algo no coincide. Se usan archivos falsos: no hay binarios de Hamlib en el repositorio.
/// </summary>
public sealed class EmpaquetadoHamlibTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "ra-empaquetado-" + Guid.NewGuid().ToString("N"));
    private readonly string _binarios;
    private readonly string _destino;

    public EmpaquetadoHamlibTests()
    {
        _binarios = Path.Combine(_raiz, "oficial");
        _destino = Path.Combine(_raiz, "publish", "hamlib", "bin");
        Directory.CreateDirectory(_binarios);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_raiz, true);
        }
        catch (IOException)
        {
            // Limpieza de temporales: no es critico.
        }
    }

    private sealed class ProbadorFalso : IProbadorVersionHamlib
    {
        private readonly string? _version;

        public ProbadorFalso(string? version) => _version = version;

        public int Llamadas { get; private set; }

        public Task<string?> ObtenerVersionAsync(string rutaEjecutable, CancellationToken ct = default)
        {
            Llamadas++;
            return Task.FromResult(_version);
        }
    }

    private static string Sha(string contenido)
    {
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(contenido))).ToLowerInvariant();
    }

    private void Crear(string nombre, string contenido) => File.WriteAllText(Path.Combine(_binarios, nombre), contenido);

    private static ManifiestoHamlib Manifiesto(
        string version = "4.6.1",
        IEnumerable<ArchivoManifiestoHamlib>? archivos = null,
        IEnumerable<ArchivoManifiestoHamlib>? licencias = null)
    {
        return new ManifiestoHamlib(
            ManifiestoHamlib.FormatoActual, 1, version, "windows-x64", "https://ejemplo.invalido",
            (archivos ?? Array.Empty<ArchivoManifiestoHamlib>()).ToList(),
            (licencias ?? Array.Empty<ArchivoManifiestoHamlib>()).ToList());
    }

    private (ManifiestoHamlib Manifiesto, string Rigctld) PaqueteCompleto()
    {
        Crear("rigctld.exe", "contenido-rigctld");
        Crear("rigctl.exe", "contenido-rigctl");
        Crear("rotctld.exe", "contenido-rotctld");
        Crear("libhamlib-4.dll", "contenido-lib");
        Crear("COPYING", "texto-gpl");
        Crear("COPYING.LIB", "texto-lgpl");
        ManifiestoHamlib manifiesto = Manifiesto(
            archivos: new[]
            {
                new ArchivoManifiestoHamlib("rigctld.exe", Sha("contenido-rigctld"), true),
                new ArchivoManifiestoHamlib("rigctl.exe", Sha("contenido-rigctl"), true),
                new ArchivoManifiestoHamlib("rotctld.exe", Sha("contenido-rotctld"), false),
                new ArchivoManifiestoHamlib("libhamlib-4.dll", Sha("contenido-lib"), true)
            },
            licencias: new[]
            {
                new ArchivoManifiestoHamlib("COPYING", Sha("texto-gpl"), true),
                new ArchivoManifiestoHamlib("COPYING.LIB", Sha("texto-lgpl"), true)
            });
        return (manifiesto, Path.Combine(_binarios, "rigctld.exe"));
    }

    // ---------------------------------------------------------------- el manifiesto real del repositorio

    [Fact]
    public void ManifiestoDelRepositorio_EstaSinRellenarYNoTieneHuellasInventadas()
    {
        // Arrange
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
        {
            directorio = directorio.Parent;
        }

        string json = File.ReadAllText(Path.Combine(directorio!.FullName, "empaquetado", "hamlib", "hamlib-manifiesto.json"));

        // Act
        ManifiestoHamlib manifiesto = ManifiestoHamlib.Leer(json);

        // Assert
        manifiesto.VersionHamlib.Should().BeEmpty("la version la fija ADR-009 y la rellena una persona");
        manifiesto.Archivos.Concat(manifiesto.Licencias).Should().OnlyContain(a => a.Sha256 == string.Empty, "no se inventan huellas");
        manifiesto.Archivos.Should().Contain(a => a.Nombre == "rigctld.exe" && a.Obligatorio);
        manifiesto.Archivos.Should().Contain(a => a.Nombre == "rotctld.exe" && !a.Obligatorio);
    }

    [Fact]
    public async Task Verificar_ManifiestoDelRepositorio_FallaConCodigo2PorqueFaltaRellenarlo()
    {
        // Arrange
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
        {
            directorio = directorio.Parent;
        }

        ManifiestoHamlib manifiesto = ManifiestoHamlib.Leer(File.ReadAllText(Path.Combine(directorio!.FullName, "empaquetado", "hamlib", "hamlib-manifiesto.json")));
        VerificadorPaqueteHamlib verificador = new(new ProbadorFalso("4.6.1"));

        // Act
        InformePaqueteHamlib informe = await verificador.VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.Correcto.Should().BeFalse();
        informe.CodigoSalida.Should().Be(2);
        informe.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.ManifiestoSinRellenar);
    }

    // ---------------------------------------------------------------- verificacion

    [Fact]
    public async Task Verificar_PaqueteQueCoincide_EsCorrectoYDevuelveLaVersion()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();
        ProbadorFalso probador = new("4.6.1");

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(probador).VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.Correcto.Should().BeTrue();
        informe.CodigoSalida.Should().Be(0);
        informe.VersionDetectada.Should().Be("4.6.1");
        informe.ArchivosVerificados.Should().HaveCount(6);
    }

    [Fact]
    public async Task Verificar_HuellaDistinta_FallaYNoEjecutaElBinarioNoVerificado()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();
        Crear("rigctld.exe", "contenido-MANIPULADO");
        ProbadorFalso probador = new("4.6.1");

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(probador).VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.Correcto.Should().BeFalse();
        informe.CodigoSalida.Should().Be(1);
        informe.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.HashDistinto && h.Mensaje.Contains("rigctld.exe"));
        probador.Llamadas.Should().Be(0, "un ejecutable cuya huella no coincide nunca se ejecuta");
    }

    [Fact]
    public async Task Verificar_VersionDistinta_Falla()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(new ProbadorFalso("4.5.5")).VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.Correcto.Should().BeFalse();
        informe.CodigoSalida.Should().Be(1);
        informe.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.VersionDistinta);
    }

    [Fact]
    public async Task Verificar_VersionNoLegible_Falla()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(new ProbadorFalso(null)).VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.VersionNoDetectada && h.Nivel == NivelHallazgoPaquete.Error);
    }

    [Fact]
    public async Task Verificar_FaltaUnArchivoObligatorio_FallaConCodigo3()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();
        File.Delete(Path.Combine(_binarios, "libhamlib-4.dll"));

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(new ProbadorFalso("4.6.1")).VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.CodigoSalida.Should().Be(3);
        informe.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.ArchivoFaltante && h.Mensaje.Contains("libhamlib-4.dll"));
    }

    [Fact]
    public async Task Verificar_DirectorioInexistente_FallaConCodigo3()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(new ProbadorFalso("4.6.1")).VerificarAsync(Path.Combine(_raiz, "no-existe"), manifiesto);

        // Assert
        informe.CodigoSalida.Should().Be(3);
    }

    [Fact]
    public async Task Verificar_SinRotctld_AvisaYConExigirRotctldFalla()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();
        File.Delete(Path.Combine(_binarios, "rotctld.exe"));
        VerificadorPaqueteHamlib verificador = new(new ProbadorFalso("4.6.1"));

        // Act
        InformePaqueteHamlib normal = await verificador.VerificarAsync(_binarios, manifiesto);
        InformePaqueteHamlib exigente = await verificador.VerificarAsync(_binarios, manifiesto, new OpcionesVerificacionHamlib(ExigirRotctld: true));

        // Assert
        normal.Correcto.Should().BeTrue();
        normal.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.RotctldAusente && h.Nivel == NivelHallazgoPaquete.Aviso);
        exigente.Correcto.Should().BeFalse();
    }

    [Theory]
    [InlineData("..\\evil.dll")]
    [InlineData("../evil.dll")]
    [InlineData("sub\\rigctld.exe")]
    [InlineData("C:\\Windows\\System32\\cmd.exe")]
    [InlineData("..")]
    public async Task Verificar_NombreConCarpetasORutaAbsoluta_SeRechazaConCodigo2(string nombre)
    {
        // Arrange
        ManifiestoHamlib manifiesto = Manifiesto(archivos: new[] { new ArchivoManifiestoHamlib(nombre, Sha("x"), true) });

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(new ProbadorFalso("4.6.1")).VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.CodigoSalida.Should().Be(2);
        informe.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.NombreNoSeguro);
    }

    [Fact]
    public async Task Verificar_HuellaConFormatoInvalido_SeRechazaComoManifiestoInvalido()
    {
        // Arrange
        ManifiestoHamlib manifiesto = Manifiesto(archivos: new[] { new ArchivoManifiestoHamlib("rigctld.exe", "no-es-hex", true) });

        // Act
        InformePaqueteHamlib informe = await new VerificadorPaqueteHamlib(new ProbadorFalso("4.6.1")).VerificarAsync(_binarios, manifiesto);

        // Assert
        informe.CodigoSalida.Should().Be(2);
        informe.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.ManifiestoInvalido);
    }

    [Fact]
    public async Task Verificar_BinarioNoDeclaradoEnModoEstricto_Falla()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();
        Crear("libusb-1.0.dll", "dependencia-sin-declarar");
        VerificadorPaqueteHamlib verificador = new(new ProbadorFalso("4.6.1"));

        // Act
        InformePaqueteHamlib estricto = await verificador.VerificarAsync(_binarios, manifiesto);
        InformePaqueteHamlib laxo = await verificador.VerificarAsync(_binarios, manifiesto, new OpcionesVerificacionHamlib(Estricto: false));

        // Assert
        estricto.Hallazgos.Should().Contain(h => h.Codigo == CodigosPaqueteHamlib.ArchivoNoDeclarado && h.Mensaje.Contains("libusb-1.0.dll"));
        estricto.Correcto.Should().BeFalse();
        laxo.Correcto.Should().BeTrue();
    }

    [Theory]
    [InlineData("rigctld Hamlib 4.6.1 2024-12-01T12:00:00Z SHA=abc", "4.6.1")]
    [InlineData("rigctld, Hamlib 4.5.5 2023-01-01", "4.5.5")]
    [InlineData("hamlib 4.6", "4.6")]
    [InlineData("otro programa 1.0", null)]
    [InlineData("", null)]
    public void ExtraerVersion_SalidaDeVersion_DevuelveLaVersionDeHamlib(string salida, string? esperada)
    {
        // Act
        string? version = ProbadorVersionRigctld.ExtraerVersion(salida);

        // Assert
        version.Should().Be(esperada);
    }

    // ---------------------------------------------------------------- empaquetado (copia)

    [Fact]
    public async Task Empaquetar_PaqueteCorrecto_CopiaBinariosYLicenciasSinTocarElOrigen()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();
        string rutaManifiesto = EscribirManifiesto(manifiesto);
        StringWriter salida = new();

        // Act
        int codigo = await new EmpaquetadorHamlib(new ProbadorFalso("4.6.1")).EjecutarAsync(
            new OpcionesEmpaquetadoHamlib(_binarios, rutaManifiesto, _destino), salida);

        // Assert
        codigo.Should().Be(0);
        File.Exists(Path.Combine(_destino, "rigctld.exe")).Should().BeTrue();
        File.Exists(Path.Combine(_destino, "libhamlib-4.dll")).Should().BeTrue();
        File.Exists(Path.Combine(_raiz, "publish", "hamlib", "licencias", "COPYING")).Should().BeTrue("la licencia viaja siempre con los binarios");
        File.Exists(Path.Combine(_raiz, "publish", "hamlib", "licencias", "COPYING.LIB")).Should().BeTrue();
    }

    [Fact]
    public async Task Empaquetar_PaqueteManipulado_NoCopiaNada()
    {
        // Arrange
        (ManifiestoHamlib manifiesto, _) = PaqueteCompleto();
        string rutaManifiesto = EscribirManifiesto(manifiesto);
        Crear("libhamlib-4.dll", "contenido-MANIPULADO");
        StringWriter salida = new();

        // Act
        int codigo = await new EmpaquetadorHamlib(new ProbadorFalso("4.6.1")).EjecutarAsync(
            new OpcionesEmpaquetadoHamlib(_binarios, rutaManifiesto, _destino), salida);

        // Assert
        codigo.Should().Be(1);
        Directory.Exists(_destino).Should().BeFalse("si algo no coincide no se copia nada");
        salida.ToString().Should().Contain("hash_distinto");
    }

    [Fact]
    public async Task Empaquetar_ManifiestoSinRellenar_FallaConCodigo2YNoCopia()
    {
        // Arrange
        PaqueteCompleto();
        ManifiestoHamlib vacio = Manifiesto(version: string.Empty, archivos: new[] { new ArchivoManifiestoHamlib("rigctld.exe", string.Empty, true) });
        string rutaManifiesto = EscribirManifiesto(vacio);

        // Act
        int codigo = await new EmpaquetadorHamlib(new ProbadorFalso("4.6.1")).EjecutarAsync(
            new OpcionesEmpaquetadoHamlib(_binarios, rutaManifiesto, _destino), new StringWriter());

        // Assert
        codigo.Should().Be(2);
        Directory.Exists(_destino).Should().BeFalse();
    }

    [Fact]
    public async Task Empaquetar_ManifiestoQueNoExiste_FallaConCodigo2()
    {
        // Act
        int codigo = await new EmpaquetadorHamlib(new ProbadorFalso("4.6.1")).EjecutarAsync(
            new OpcionesEmpaquetadoHamlib(_binarios, Path.Combine(_raiz, "no-existe.json"), _destino), new StringWriter());

        // Assert
        codigo.Should().Be(2);
    }

    [Fact]
    public async Task Empaquetar_MostrarHashes_ListaLasHuellasConAdvertenciaDeCompararlas()
    {
        // Arrange
        Crear("rigctld.exe", "contenido-rigctld");
        StringWriter salida = new();

        // Act
        int codigo = await new EmpaquetadorHamlib(new ProbadorFalso("4.6.1")).EjecutarAsync(
            new OpcionesEmpaquetadoHamlib(_binarios, string.Empty, MostrarHashes: true), salida);

        // Assert
        codigo.Should().Be(0);
        salida.ToString().Should().Contain(Sha("contenido-rigctld")).And.Contain("OFICIAL");
    }

    private string EscribirManifiesto(ManifiestoHamlib manifiesto)
    {
        string ruta = Path.Combine(_raiz, "manifiesto-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(ruta, System.Text.Json.JsonSerializer.Serialize(manifiesto));
        return ruta;
    }
}
