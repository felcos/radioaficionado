using FluentAssertions;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

/// <summary>Modo portable: datos junto al ejecutable (marca o argumento), aviso si no se puede, y activar/desactivar sin perder datos.</summary>
public sealed class ModoPortableTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "ra-portable-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _exe;
    private readonly string _predeterminada;

    public ModoPortableTests()
    {
        _exe = Path.Combine(_raiz, "app");
        _predeterminada = Path.Combine(_raiz, "appdata");
        Directory.CreateDirectory(_exe);
        Directory.CreateDirectory(_predeterminada);
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    [Fact]
    public void Decidir_SinNadaConfigurado_UsaLaCarpetaPredeterminadaSinRedirigir()
    {
        // Arrange / Act
        DecisionCarpetaDatos d = ModoPortable.Decidir([], null, _exe, _predeterminada, valorEntorno: string.Empty);

        // Assert
        d.Redirigida.Should().BeFalse();
        d.Origen.Should().Be("predeterminada");
        d.Carpeta.Should().Be(_predeterminada);
        d.AjustesDeConfiguracion().Should().BeEmpty();
    }

    [Fact]
    public void Decidir_ConMarcaPortable_RedirigeADatosJuntoAlEjecutable()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_exe, ResolutorCarpetaDatos.NombreMarcaPortable), string.Empty);

        // Act
        DecisionCarpetaDatos d = ModoPortable.Decidir([], null, _exe, _predeterminada, valorEntorno: string.Empty);

        // Assert
        d.EsPortable.Should().BeTrue();
        d.Carpeta.Should().Be(Path.GetFullPath(Path.Combine(_exe, "datos")));
        d.AjustesDeConfiguracion()[ModoPortable.ClaveCarpetaDatos].Should().Be(d.Carpeta);
        d.AjustesDeConfiguracion()[ModoPortable.ClaveCarpetaPredeterminada].Should().Be(_predeterminada);
        Directory.Exists(d.Carpeta).Should().BeTrue();
    }

    [Theory]
    [InlineData("--portable")]
    [InlineData("--PORTABLE")]
    public void Decidir_ConArgumentoPortable_RedirigeSinNecesitarMarca(string argumento)
    {
        // Arrange / Act
        DecisionCarpetaDatos d = ModoPortable.Decidir(["--urls", "http://localhost:5200", argumento], null, _exe, _predeterminada, valorEntorno: string.Empty);

        // Assert
        d.EsPortable.Should().BeTrue();
        File.Exists(Path.Combine(_exe, ResolutorCarpetaDatos.NombreMarcaPortable)).Should().BeFalse();
    }

    [Fact]
    public void Decidir_ConCarpetaYaConfigurada_LaRespetaYNoRedirige()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_exe, ResolutorCarpetaDatos.NombreMarcaPortable), string.Empty);
        string fijada = Path.Combine(_raiz, "fijada");

        // Act
        DecisionCarpetaDatos d = ModoPortable.Decidir(["--portable"], fijada, _exe, _predeterminada, valorEntorno: string.Empty);

        // Assert
        d.Origen.Should().Be("configuracion");
        d.Redirigida.Should().BeFalse();
        d.Carpeta.Should().Be(fijada);
    }

    [Fact]
    public void Decidir_ConPunteroDisponible_Redirige()
    {
        // Arrange
        string externa = Path.Combine(_raiz, "externa");
        Directory.CreateDirectory(externa);
        ResolutorCarpetaDatos.GuardarPuntero(_predeterminada, externa);

        // Act
        DecisionCarpetaDatos d = ModoPortable.Decidir([], null, _exe, _predeterminada, valorEntorno: string.Empty);

        // Assert
        d.Origen.Should().Be("puntero");
        d.Redirigida.Should().BeTrue();
        d.Carpeta.Should().Be(Path.GetFullPath(externa));
    }

    [Fact]
    public void Decidir_ConPunteroAUnidadDesconectada_AvisaYUsaLaPredeterminada()
    {
        // Arrange
        ResolutorCarpetaDatos.GuardarPuntero(_predeterminada, Path.Combine(_raiz, "no-existe", "ni-el-padre", "datos"));

        // Act
        DecisionCarpetaDatos d = ModoPortable.Decidir([], null, _exe, _predeterminada, valorEntorno: string.Empty);

        // Assert
        d.Redirigida.Should().BeFalse();
        d.Aviso.Should().Be(ModoPortable.AvisoDatosNoDisponibles);
        d.Carpeta.Should().Be(_predeterminada);
    }

    [Fact]
    public void Decidir_ConCarpetaDeEjecutableSinEscritura_AvisaYUsaLaPredeterminada()
    {
        // Arrange: "datos" es un fichero, asi que no se puede crear la carpeta portable.
        File.WriteAllText(Path.Combine(_exe, ResolutorCarpetaDatos.NombreMarcaPortable), string.Empty);
        File.WriteAllText(Path.Combine(_exe, "datos"), "bloquea");

        // Act
        DecisionCarpetaDatos d = ModoPortable.Decidir([], null, _exe, _predeterminada, valorEntorno: string.Empty);

        // Assert
        d.Redirigida.Should().BeFalse();
        d.Aviso.Should().Be(ModoPortable.AvisoSinEscritura);
        d.Carpeta.Should().Be(_predeterminada);
    }

    [Fact]
    public void Activar_CreaLaMarcaYSePuedeDesactivarSinBorrarLosDatos()
    {
        // Arrange / Act
        int copiados = ModoPortable.Activar(_exe, _predeterminada, copiarDatos: false);
        File.WriteAllText(Path.Combine(_exe, "datos", "conserva.txt"), "x");
        bool habiaMarca = ModoPortable.Desactivar(_exe);

        // Assert
        copiados.Should().Be(0);
        habiaMarca.Should().BeTrue();
        ModoPortable.HayMarca(_exe).Should().BeFalse();
        File.Exists(Path.Combine(_exe, "datos", "conserva.txt")).Should().BeTrue();
        ModoPortable.Desactivar(_exe).Should().BeFalse();
    }

    [Fact]
    public void Activar_ConCopia_CopiaLosDatosSinMoverlosNiLlevarPunteroNiBloqueo()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_predeterminada, "configuracion.json"), "{}");
        File.WriteAllText(Path.Combine(_predeterminada, ResolutorCarpetaDatos.NombrePuntero), "{}");
        File.WriteAllText(Path.Combine(_predeterminada, BloqueoCarpetaDatos.NombreFichero), "{}");
        Directory.CreateDirectory(Path.Combine(_predeterminada, "sub"));
        File.WriteAllText(Path.Combine(_predeterminada, "sub", "dato.txt"), "1");

        // Act
        int copiados = ModoPortable.Activar(_exe, _predeterminada, copiarDatos: true);

        // Assert
        copiados.Should().Be(2);
        File.Exists(Path.Combine(_exe, "datos", "configuracion.json")).Should().BeTrue();
        File.Exists(Path.Combine(_exe, "datos", "sub", "dato.txt")).Should().BeTrue();
        File.Exists(Path.Combine(_exe, "datos", ResolutorCarpetaDatos.NombrePuntero)).Should().BeFalse();
        File.Exists(Path.Combine(_predeterminada, "configuracion.json")).Should().BeTrue("copiar no mueve ni borra el origen");
    }

    [Fact]
    public void Activar_ConDatosYaPresentesEnElDestino_NoLosPisa()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_exe, "datos"));
        File.WriteAllText(Path.Combine(_exe, "datos", "configuracion.json"), "portable");
        File.WriteAllText(Path.Combine(_predeterminada, "configuracion.json"), "casa");

        // Act
        int copiados = ModoPortable.Activar(_exe, _predeterminada, copiarDatos: true);

        // Assert
        copiados.Should().Be(0);
        File.ReadAllText(Path.Combine(_exe, "datos", "configuracion.json")).Should().Be("portable");
    }

    [Fact]
    public void Activar_SinEscrituraEnElEjecutable_LanzaConElCodigoDeAviso()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_exe, "datos"), "bloquea");

        // Act
        Action accion = () => ModoPortable.Activar(_exe, _predeterminada, copiarDatos: false);

        // Assert
        accion.Should().Throw<InvalidOperationException>().WithMessage(ModoPortable.AvisoSinEscritura);
        ModoPortable.HayMarca(_exe).Should().BeFalse();
    }

    [Fact]
    public void HayEscritura_ConCarpetaValida_EsVerdaderoYNoDejaRastro()
    {
        // Arrange
        string carpeta = Path.Combine(_raiz, "prueba");

        // Act
        bool escribible = ModoPortable.HayEscritura(carpeta);

        // Assert
        escribible.Should().BeTrue();
        Directory.GetFiles(carpeta).Should().BeEmpty();
    }
}
