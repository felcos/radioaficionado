using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Calidad;
using RadioAficionado.Nativo.ModosDigitales.Sintetico;

namespace RadioAficionado.Infraestructura.Tests.Calidad;

/// <summary>
/// Licencias: ningun binario GPL de WSJT-X en el repositorio ni en el empaquetado. Y el banco completo contra el motor real
/// (categoria Benchmark: solo corre con RA_BENCHMARK=1 y exige WSJT-X instalado).
/// </summary>
public sealed class LicenciasYBenchmarkTests
{
    private static readonly string[] _binariosGpl = { "jt9", "wsprd", "ft8code", "wsjtx", "jt65code", "jt9code", "q65code", "q65sim", "msk144code", "jt4code", "fst4sim", "echosim" };

    private static string Raiz()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    [Fact]
    public void Repositorio_NoContieneBinariosDeWsjtx()
    {
        // Arrange: carpetas versionadas o de empaquetado (no las de compilacion bin y obj, que no se redistribuyen).
        string raiz = Raiz();
        string[] carpetas = { "src", "tests", "empaquetado", "libs", "docs", "scripts" };

        // Act
        List<string> encontrados = new();
        foreach (string carpeta in carpetas.Select(c => Path.Combine(raiz, c)).Where(Directory.Exists))
        {
            foreach (string fichero in Directory.EnumerateFiles(carpeta, "*", SearchOption.AllDirectories))
            {
                if (fichero.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                    || fichero.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string nombre = Path.GetFileNameWithoutExtension(fichero).ToLowerInvariant();
                string extension = Path.GetExtension(fichero).ToLowerInvariant();
                if (_binariosGpl.Contains(nombre) && extension is ".exe" or ".dll" or "")
                {
                    encontrados.Add(fichero);
                }
            }
        }

        // Assert
        encontrados.Should().BeEmpty("WSJT-X es GPL-3.0 y solo se usa como programa aparte ya instalado por el usuario");
    }

    [Fact]
    public void Proyectos_NoIncluyenNiReferencianEjecutablesDeWsjtx()
    {
        // Arrange
        string raiz = Raiz();
        IEnumerable<string> proyectos = Directory.EnumerateFiles(Path.Combine(raiz, "src"), "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(raiz, "empaquetado"), "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".iss", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".wxs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".nsi", StringComparison.OrdinalIgnoreCase)));

        // Act
        List<string> infractores = proyectos
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(p =>
            {
                string texto = File.ReadAllText(p);
                return _binariosGpl.Any(b => texto.Contains(b + ".exe", StringComparison.OrdinalIgnoreCase));
            })
            .ToList();

        // Assert
        infractores.Should().BeEmpty();
    }

    [Fact]
    public void ProyectoBenchmark_NoEnlazaNingunEnsambladoDeWsjtx()
    {
        // Arrange
        string csproj = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Benchmark", "RadioAficionado.Benchmark.csproj"));

        // Assert
        csproj.Should().NotContain("wsjtx", "el motor externo se usa solo como proceso aparte");
        csproj.Should().NotContain("<Content ");
        csproj.Should().NotContain("<None Include");
    }

    /// <summary>
    /// Banco completo con material sintetico sobre el motor real de WSJT-X (si esta instalado): verifica de extremo a extremo la
    /// generacion, la ejecucion de jt9 y la curva de sensibilidad. Sin la variable o sin WSJT-X el test no hace nada (no es un fallo: la instalacion es opcional).
    /// </summary>
    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task Benchmark_SinteticoContraJt9Real_DaUnaCurvaDeSensibilidadCoherente()
    {
        // Arrange: el banco pesado solo corre bajo orden explicita (variable RA_BENCHMARK=1) y con WSJT-X instalado.
        if (Environment.GetEnvironmentVariable("RA_BENCHMARK") != "1")
        {
            return;
        }

        using EjecutorProcesos ejecutor = new();
        InstalacionWsjtx? instalacion = await new DetectorInstalacionWsjtx(ejecutor).DetectarAsync();
        if (instalacion is null || instalacion.Ft8code is null)
        {
            return;
        }

        using MotorExternoWsjtx motor = new(ejecutor, instalacion, null, 4);
        BancoDePruebas banco = new(null, motor, new GeneradorMaterialSintetico(new CodificadorTonosFt8Externo(ejecutor, instalacion)), null);
        ConfiguracionMedicion cfg = new("benchmark", null, true, new ConfiguracionSintetico(ModoOperacion.FT8, -26, -12, 2, 6, 1, 4242), new[] { 1 }, new[] { ModoOperacion.FT8 }, true, 300, 3, 4);

        // Act
        Stopwatch reloj = Stopwatch.StartNew();
        ResultadoBanco r = await banco.MedirAsync(cfg);
        reloj.Stop();

        // Assert
        CurvaModo curva = r.Informe.Curvas.Single(c => c.Fuente == FuentesMedicion.Externo);
        curva.Puntos.First().Probabilidad.Should().BeLessThan(0.5, "a -26 dB no se decodifica casi nada");
        curva.Puntos.Last().Probabilidad.Should().BeGreaterThan(0.8, "a -12 dB se decodifica casi todo");
        curva.Umbral50.Should().NotBeNull();
        curva.Umbral50!.Value.Should().BeInRange(-25, -17);
        r.Informe.Avisos.Where(a => a.StartsWith("motor_externo_fallo", StringComparison.Ordinal)).Should().BeEmpty();
        reloj.Elapsed.TotalMinutes.Should().BeLessThan(10);
    }
}
