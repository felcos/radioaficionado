using System.Diagnostics;
using FluentAssertions;

namespace RadioAficionado.Compartido.Tests.Repositorio;

/// <summary>
/// Prueba del script <c>scripts/comprobar_vulnerabilidades.py</c> de integracion continua: una vulnerabilidad alta sin excepcion vigente
/// hace fallar y nombra el paquete; una excepcion vigente la tolera; una excepcion vencida vuelve a fallar. Se salta sin Python.
/// </summary>
public sealed class PuertaDeVulnerabilidadesTests : IDisposable
{
    private const string JsonConAviso = """
        {"version":1,"projects":[{"path":"C:/x/Servicio.csproj","frameworks":[{"framework":"net10.0","topLevelPackages":[
          {"id":"Paquete.Vulnerable","requestedVersion":"1.0.0","resolvedVersion":"1.0.0","vulnerabilities":[{"severity":"High","advisoryurl":"https://github.com/advisories/GHSA-aaaa-bbbb-cccc"}]},
          {"id":"Paquete.Bajo","requestedVersion":"1.0.0","resolvedVersion":"1.0.0","vulnerabilities":[{"severity":"Low","advisoryurl":"https://github.com/advisories/GHSA-low"}]}]}]}]}
        """;

    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-vuln-" + Guid.NewGuid().ToString("N"));

    public PuertaDeVulnerabilidadesTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        Directory.Delete(_carpeta, recursive: true);
    }

    private static string? BuscarRaiz()
    {
        DirectoryInfo? carpeta = new(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "RadioAficionado.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        return carpeta?.FullName;
    }

    private (int Codigo, string Salida)? Ejecutar(string json, string excepciones, string hoy)
    {
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();
        string jsonRuta = Path.Combine(_carpeta, "vulnerables.json");
        string excepcionesRuta = Path.Combine(_carpeta, "excepciones.json");
        File.WriteAllText(jsonRuta, json);
        File.WriteAllText(excepcionesRuta, excepciones);

        foreach (string interprete in new[] { "python3", "python" })
        {
            try
            {
                ProcessStartInfo info = new(interprete)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                };
                info.ArgumentList.Add(Path.Combine(raiz!, "scripts", "comprobar_vulnerabilidades.py"));
                info.ArgumentList.Add("--json");
                info.ArgumentList.Add(jsonRuta);
                info.ArgumentList.Add("--excepciones");
                info.ArgumentList.Add(excepcionesRuta);
                info.ArgumentList.Add("--hoy");
                info.ArgumentList.Add(hoy);
                using Process? proceso = Process.Start(info);
                if (proceso is null)
                {
                    continue;
                }

                string salida = proceso.StandardOutput.ReadToEnd() + proceso.StandardError.ReadToEnd();
                proceso.WaitForExit(30_000);
                if (proceso.ExitCode == 9009 || salida.Contains("Python was not found", StringComparison.Ordinal))
                {
                    continue;
                }

                return (proceso.ExitCode, salida);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Interprete no disponible: probar el siguiente.
            }
        }

        return null;
    }

    [Fact]
    public void SinExcepcion_FallaYNombraElPaquete()
    {
        // Arrange & Act
        (int Codigo, string Salida)? resultado = Ejecutar(JsonConAviso, "[]", "2026-11-24");
        if (resultado is null)
        {
            return; // sin Python no se puede comprobar
        }

        // Assert
        resultado.Value.Codigo.Should().Be(1);
        resultado.Value.Salida.Should().Contain("Paquete.Vulnerable").And.Contain("GHSA-aaaa-bbbb-cccc");
        resultado.Value.Salida.Should().NotContain("Paquete.Bajo", "las severidades bajas no bloquean");
    }

    [Fact]
    public void ConExcepcionVigente_Pasa()
    {
        // Arrange
        string excepciones = """[{"paquete":"Paquete.Vulnerable","aviso":"https://github.com/advisories/GHSA-aaaa-bbbb-cccc","motivo":"No se usa la parte afectada","revision":"2027-03-01"}]""";

        // Act
        (int Codigo, string Salida)? resultado = Ejecutar(JsonConAviso, excepciones, "2026-11-24");
        if (resultado is null)
        {
            return;
        }

        // Assert
        resultado.Value.Codigo.Should().Be(0);
        resultado.Value.Salida.Should().Contain("excepcion vigente hasta 2027-03-01");
    }

    [Fact]
    public void ConExcepcionVencida_VuelveAFallar()
    {
        // Arrange
        string excepciones = """[{"paquete":"Paquete.Vulnerable","aviso":"https://github.com/advisories/GHSA-aaaa-bbbb-cccc","motivo":"No se usa la parte afectada","revision":"2026-01-01"}]""";

        // Act
        (int Codigo, string Salida)? resultado = Ejecutar(JsonConAviso, excepciones, "2026-11-24");
        if (resultado is null)
        {
            return;
        }

        // Assert
        resultado.Value.Codigo.Should().Be(1);
        resultado.Value.Salida.Should().Contain("vencio");
    }
}
