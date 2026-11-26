using System.Diagnostics;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace RadioAficionado.Compartido.Tests.Repositorio;

/// <summary>
/// Revision automatica de secretos (PRP saneamiento-tecnico, Fase 4): ningun fichero versionado (ni sin versionar pero no ignorado)
/// puede contener contrasenas, claves privadas ni claves de acceso reales. Se ejecuta en cada <c>dotnet test</c>, asi que tambien en CI.
/// </summary>
public sealed class RepositorioSinSecretosTests
{
    private static readonly string[] _extensionesDeTexto =
    [
        ".json", ".yml", ".yaml", ".config", ".env", ".props", ".csproj", ".cs", ".cshtml", ".js", ".ps1", ".sh", ".xml", ".md", ".txt", ".axaml"
    ];

    /// <summary>Valores que NO son un secreto real: marcadores, variables de entorno, la clave de la base de datos de pruebas de CI.</summary>
    private static readonly string[] _valoresPermitidos =
    [
        "{", "${", "$(", "test_password", "<", "xxxx", "changeme", "ejemplo", "example"
    ];

    private static readonly Regex _contrasenaEnCadena = new(@"(?i)\b(?:Password|Pwd)=([A-Za-z0-9_!#%*+\-./:@${}<>?]{3,})", RegexOptions.Compiled);
    private static readonly Regex _claveApiEnJson = new(@"(?i)""(?:ClaveApi|ApiKey|Secret|ClientSecret|Token)""\s*:\s*""([^""]{8,})""", RegexOptions.Compiled);
    private static readonly Regex _clavePrivada = new(@"-----BEGIN (?:RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----", RegexOptions.Compiled);
    private static readonly Regex _tokenConocido = new(@"\b(?:ghp_[A-Za-z0-9]{30,}|AKIA[0-9A-Z]{16}|xox[baprs]-[A-Za-z0-9-]{10,})\b", RegexOptions.Compiled);

    private static string? BuscarRaiz()
    {
        DirectoryInfo? carpeta = new(AppContext.BaseDirectory);
        while (carpeta is not null)
        {
            if (File.Exists(Path.Combine(carpeta.FullName, "RadioAficionado.slnx")))
            {
                return carpeta.FullName;
            }

            carpeta = carpeta.Parent;
        }

        return null;
    }

    /// <summary>Lista los ficheros que git versionaria (versionados mas nuevos no ignorados). Null si no hay git.</summary>
    private static IReadOnlyList<string>? ListarFicherosDeGit(string raiz)
    {
        try
        {
            ProcessStartInfo info = new("git", "ls-files --cached --others --exclude-standard -z")
            {
                WorkingDirectory = raiz,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using Process? proceso = Process.Start(info);
            if (proceso is null)
            {
                return null;
            }

            string salida = proceso.StandardOutput.ReadToEnd();
            proceso.WaitForExit(30_000);
            return proceso.ExitCode == 0 ? salida.Split('\0', StringSplitOptions.RemoveEmptyEntries) : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    internal static bool EsValorPermitido(string valor)
    {
        string minuscula = valor.ToLowerInvariant();
        return _valoresPermitidos.Any(p => minuscula.Contains(p, StringComparison.Ordinal));
    }

    [Fact]
    public void FicherosVersionados_NoContienenContrasenasNiClavesReales()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull("la prueba necesita encontrar RadioAficionado.slnx");
        IReadOnlyList<string>? ficheros = ListarFicherosDeGit(raiz!);
        if (ficheros is null)
        {
            // Sin git (por ejemplo, un arbol exportado) no hay conjunto "versionado" que revisar.
            return;
        }

        List<string> hallazgos = new();

        // Act
        foreach (string relativo in ficheros)
        {
            string normalizado = relativo.Replace('\\', '/');
            string ruta = Path.Combine(raiz!, relativo);
            string extension = Path.GetExtension(relativo).ToLowerInvariant();
            bool esEnv = Path.GetFileName(relativo).StartsWith(".env", StringComparison.OrdinalIgnoreCase);
            if (!File.Exists(ruta)
                || (!_extensionesDeTexto.Contains(extension) && !esEnv)
                || normalizado.Contains("wwwroot/lib/", StringComparison.Ordinal)
                || normalizado.StartsWith("docs/prp/", StringComparison.Ordinal)
                || normalizado.Contains("tests/RadioAficionado.Compartido.Tests/Repositorio/", StringComparison.Ordinal)
                || new FileInfo(ruta).Length > 2_000_000)
            {
                continue;
            }

            string texto = File.ReadAllText(ruta);
            foreach (Match m in _contrasenaEnCadena.Matches(texto))
            {
                if (!EsValorPermitido(m.Groups[1].Value))
                {
                    hallazgos.Add($"{normalizado}: contrasena en una cadena ({Enmascarar(m.Value)})");
                }
            }

            foreach (Match m in _claveApiEnJson.Matches(texto))
            {
                if (!EsValorPermitido(m.Groups[1].Value))
                {
                    hallazgos.Add($"{normalizado}: clave de acceso en claro ({Enmascarar(m.Value)})");
                }
            }

            if (_clavePrivada.IsMatch(texto))
            {
                hallazgos.Add($"{normalizado}: clave privada");
            }

            if (_tokenConocido.IsMatch(texto))
            {
                hallazgos.Add($"{normalizado}: token de un servicio conocido");
            }
        }

        // Assert
        hallazgos.Should().BeEmpty("no puede haber secretos en ficheros versionados; mueve el valor a User Secrets, variables de entorno o el almacen cifrado");
    }

    [Theory]
    [InlineData("Host=localhost;Username=postgres;Password=postgres", true)]
    [InlineData("Host=db;Password=${DB_PASSWORD:?define}", false)]
    [InlineData("Host=localhost;Database=x;Username=radio_test;Password=test_password", false)]
    [InlineData("Password=<tu-contrasena>", false)]
    public void Detector_DistingueSecretosRealesDeMarcadores(string linea, bool esSecreto)
    {
        // Arrange & Act
        Match m = _contrasenaEnCadena.Match(linea);
        bool detectado = m.Success && !EsValorPermitido(m.Groups[1].Value);

        // Assert
        detectado.Should().Be(esSecreto);
    }

    [Fact]
    public void Detector_SenalaUnaClaveApiEnClaro()
    {
        // Arrange
        string json = "{ \"Remoto\": { \"ClaveApi\": \"ra_1234567890abcdef\" } }";

        // Act
        Match m = _claveApiEnJson.Match(json);

        // Assert
        m.Success.Should().BeTrue();
        EsValorPermitido(m.Groups[1].Value).Should().BeFalse();
    }

    [Fact]
    public void Detector_NoSenalaUnaClaveApiVacia()
    {
        // Arrange
        string json = "{ \"Remoto\": { \"ClaveApi\": \"\" } }";

        // Act
        Match m = _claveApiEnJson.Match(json);

        // Assert
        m.Success.Should().BeFalse();
    }

    [Fact]
    public void GitIgnore_IgnoraLasCarpetasDePublicacion()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();

        // Act
        string contenido = File.ReadAllText(Path.Combine(raiz!, ".gitignore"));

        // Assert
        contenido.Should().Contain("publish-*/");
    }

    private static string Enmascarar(string texto)
    {
        return texto.Length <= 12 ? "***" : texto[..12] + "***";
    }
}
