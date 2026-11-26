using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Calidad;

namespace RadioAficionado.Infraestructura.Tests.Calidad;

/// <summary>
/// Corpus sintetico propio del repositorio (<c>docs/calidad/corpus-sintetico</c>, 16 WAV generados con <c>Benchmark corpus</c>): sin
/// audio de terceros. La prueba de integridad corre siempre; la comprobacion contra <c>jt9</c> solo si WSJT-X esta instalado.
/// </summary>
public sealed class CorpusSinteticoTests
{
    private sealed record Entrada(string Nombre, string Sha256, double SnrDb, int Densidad, List<SenalSintetica> Senales);

    private static string CarpetaCorpus()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return Path.Combine(d.FullName, "docs", "calidad", "corpus-sintetico");
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static List<Entrada> Verdad()
    {
        string json = File.ReadAllText(Path.Combine(CarpetaCorpus(), "verdad.json"));
        return JsonSerializer.Deserialize<List<Entrada>>(json, InformeCalidad.OpcionesJson)!;
    }

    [Fact]
    public void Corpus_TieneMenosDeVeinteWavConSuVerdadYSuHuella()
    {
        // Act
        List<Entrada> entradas = Verdad();

        // Assert
        entradas.Count.Should().BeInRange(1, 19);
        foreach (Entrada e in entradas)
        {
            string ruta = Path.Combine(CarpetaCorpus(), e.Nombre);
            File.Exists(ruta).Should().BeTrue();
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ruta))).Should().Be(e.Sha256, $"{e.Nombre} no debe cambiar sin regenerar el corpus");
            e.Senales.Should().HaveCount(e.Densidad);
            e.Senales.Should().OnlyContain(s => s.SnrDb == e.SnrDb && s.Texto.Length > 5);
            AudioWav audio = FormatoWav.Leer(ruta);
            audio.TasaHz.Should().Be(12000);
            audio.Muestras.Length.Should().Be(180000);
            audio.SegundosConSenal().Should().Be(15);
        }
    }

    [Fact]
    public void Umbrales_ElFicheroVersionadoEsValidoYSusClavesTienenElFormatoDelInforme()
    {
        // Arrange
        string ruta = Path.Combine(Directory.GetParent(CarpetaCorpus())!.FullName, "umbrales-calidad.json");

        // Act
        UmbralesCalidad umbrales = UmbralesCalidad.DeJson(File.ReadAllText(ruta));

        // Assert
        umbrales.Umbrales.Should().NotBeEmpty();
        umbrales.Umbrales.Should().OnlyContain(u => u.RecuperacionMinima > 0 && u.RecuperacionMinima <= 1 && u.Clave.Split('|').Length == 4);
    }

    [Fact]
    public void Corpus_NoIncluyeAudioReal_SoloNombresDeMaterialGenerado()
    {
        // Act
        string[] ficheros = Directory.GetFiles(CarpetaCorpus());

        // Assert: los WAV son los generados (fecha base fija 2025-11-01 mas el desplazamiento de densidad), no grabaciones del usuario.
        ficheros.Where(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)).Should().OnlyContain(f => Path.GetFileName(f).StartsWith("2511", StringComparison.Ordinal));
        Verdad().Select(e => e.Nombre).Should().BeEquivalentTo(ficheros.Where(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Corpus_ContraJt9_RecuperaLasSenalesFuertesSiHayWsjtx()
    {
        // Arrange
        using EjecutorProcesos ejecutor = new();
        InstalacionWsjtx? instalacion = await new DetectorInstalacionWsjtx(ejecutor).DetectarAsync();
        if (instalacion is null)
        {
            return;
        }

        using MotorExternoWsjtx motor = new(ejecutor, instalacion, null, 4);
        List<Entrada> entradas = Verdad().Where(e => e.SnrDb >= -16).ToList();
        List<MensajeReferencia> verdad = new();
        List<MensajeReferencia> obtenidos = new();

        // Act
        ResultadoMotorExterno[] resultados = await Task.WhenAll(entradas.Select(e => motor.DecodificarAsync(Path.Combine(CarpetaCorpus(), e.Nombre), ModoOperacion.FT8, 3)));
        for (int i = 0; i < entradas.Count; i++)
        {
            string id = Path.GetFileNameWithoutExtension(entradas[i].Nombre);
            resultados[i].Fallo.Should().BeFalse(resultados[i].Motivo);
            verdad.AddRange(entradas[i].Senales.Select(s => new MensajeReferencia(id, ModoOperacion.FT8, s.Texto, s.FrecuenciaHz, (int)s.SnrDb, s.DeltaTiempo, "sintetico")));
            obtenidos.AddRange(resultados[i].Mensajes);
        }

        ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(verdad, obtenidos);

        // Assert: a -16 dB o mas, jt9 recupera la gran mayoria (umbral de prueba rapida, no el objetivo del PRP).
        ((double)r.Coincidencias.Count / verdad.Count).Should().BeGreaterThan(0.7);
        r.Extras.Count.Should().BeLessThanOrEqualTo(verdad.Count / 10);
    }
}
