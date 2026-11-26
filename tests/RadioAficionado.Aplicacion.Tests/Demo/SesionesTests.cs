using System.Text;
using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Aplicacion.Tests.Demo;

/// <summary>Construccion de sesiones de ejemplo en memoria para las pruebas de validacion, migracion y anonimizacion.</summary>
internal static class SesionesDeEjemplo
{
    public static readonly DateTimeOffset Inicio = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    public static string EventosJsonl(string indicativo = "EA4TST") =>
        string.Join("\n", new[]
        {
            Linea(1, 0.5, "estado_rig", new { frecuenciaHz = 14074000, modo = "USB" }),
            Linea(2, 15.2, "decodificacion", new { texto = $"CQ {indicativo} IN80", snr = -10, hz = 1500, dt = 0.2, modo = "FT8", emisor = indicativo }),
            Linea(3, 30.1, "decodificacion", new { texto = $"{indicativo} K1ABC FN42", snr = -12, hz = 900, dt = 0.1, modo = "FT8", emisor = "K1ABC", destinatario = indicativo, localizador = "FN42" }),
            Linea(4, 31.0, "marcador", new { texto = $"Llamada de {indicativo} desde IN80" }),
            Linea(5, 45.0, "contacto", new { indicativo = "K1ABC", localizador = "FN42", inicio = "2026-11-20T12:00:30Z", snrEnviado = -10, snrRecibido = -12, frecuenciaHz = 14074000, modo = "FT8" })
        }) + "\n";

    private static string Linea(long n, double t, string tipo, object datos)
    {
        EventoSesion e = EventoSesion.Crear(tipo, t, Inicio.AddSeconds(t), datos);
        e.Orden = n;
        return JsonSerializer.Serialize(e, OpcionesJsonSesion.Opciones);
    }

    public static ContenidoSesionEnMemoria Valida(string indicativo = "EA4TST", string cuadricula = "IN80")
    {
        string eventos = EventosJsonl(indicativo);
        byte[] bytes = Encoding.UTF8.GetBytes(eventos);
        ManifiestoSesion manifiesto = new()
        {
            VersionAplicacion = "1.0.0",
            Nombre = $"Sesion de {indicativo}",
            InicioUtc = Inicio,
            DuracionSegundos = 60,
            Origen = "real",
            Indicativo = indicativo,
            Cuadricula = cuadricula,
            Notas = $"Nota de {indicativo} en {cuadricula}",
            Etiquetas = new List<string> { "prueba", indicativo },
            Pistas = new List<string> { "eventos" },
            Huellas = new Dictionary<string, string> { [PartesSesion.Eventos] = ValidadorSesion.Huella(bytes) }
        };
        return new ContenidoSesionEnMemoria()
            .Con(PartesSesion.Manifiesto, JsonSerializer.Serialize(manifiesto, OpcionesJsonSesion.OpcionesLegibles))
            .Con(PartesSesion.Eventos, bytes);
    }

    public static ContenidoSesionEnMemoria ConManifiesto(string json, string? eventos = null)
    {
        ContenidoSesionEnMemoria c = new ContenidoSesionEnMemoria().Con(PartesSesion.Manifiesto, json);
        return eventos is null ? c : c.Con(PartesSesion.Eventos, eventos);
    }
}

/// <summary>Validacion estricta y migracion: versiones, rutas sospechosas, limites y huellas.</summary>
public sealed class ValidadorYMigradorSesionTests
{
    [Fact]
    public void Leer_SesionValida_DevuelveManifiestoYEventosEnOrden()
    {
        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(SesionesDeEjemplo.Valida());

        // Assert
        resultado.Valida.Should().BeTrue();
        sesion!.Eventos.Select(e => e.Orden).Should().Equal(1, 2, 3, 4, 5);
        sesion.Manifiesto.Indicativo.Should().Be("EA4TST");
    }

    [Fact]
    public void Leer_VersionMayor_SeRechazaIndicandoLaVersionDeLaAplicacionNecesaria()
    {
        // Arrange
        string json = """{"versionEsquema":"2.3","versionAplicacion":"9.1.0","inicioUtc":"2026-11-20T12:00:00Z"}""";

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(SesionesDeEjemplo.ConManifiesto(json));

        // Assert
        sesion.Should().BeNull();
        resultado.Errores.Should().Contain("Demo_Err_VersionNoSoportada");
        resultado.VersionAplicacionNecesaria.Should().Be("9.1.0");
    }

    [Fact]
    public void Leer_VersionAnteriorDelFormato_SeMigraYSeAvisa()
    {
        // Arrange: formato 0.9 (campos con otros nombres y eventos sin orden ni hora UTC).
        string manifiesto = """{"version":"0.9","app":"0.8.0","inicio":"2026-11-20T12:00:00Z","duracion":42.5,"origen":"demo","nombre":"Antigua"}""";
        string eventos = """{"t":1.5,"tipo":"decodificacion","datos":{"texto":"CQ K1ABC FN42","snr":-9,"hz":1200}}""" + "\n";

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(SesionesDeEjemplo.ConManifiesto(manifiesto, eventos));

        // Assert
        resultado.Valida.Should().BeTrue();
        resultado.Avisos.Should().Contain("Demo_Aviso_SesionMigrada");
        sesion!.Manifiesto.VersionEsquema.Should().Be(ManifiestoSesion.VersionActual);
        sesion.Manifiesto.DuracionSegundos.Should().Be(42.5);
        sesion.Manifiesto.VersionAplicacion.Should().Be("0.8.0");
        sesion.Eventos[0].Orden.Should().Be(1);
        sesion.Eventos[0].Utc.Should().Be(new DateTimeOffset(2026, 11, 20, 12, 0, 1, 500, TimeSpan.Zero));
    }

    [Fact]
    public void Leer_CamposDesconocidosDeUnaVersionMenorDelMismoFormato_SeConservan()
    {
        // Arrange
        string json = """{"versionEsquema":"1.4","inicioUtc":"2026-11-20T12:00:00Z","campoFuturo":{"a":1}}""";

        // Act
        (SesionLeida? sesion, _) = ValidadorSesion.Leer(SesionesDeEjemplo.ConManifiesto(json));

        // Assert
        sesion!.Manifiesto.Extension.Should().ContainKey("campoFuturo");
    }

    [Theory]
    [InlineData("../fuera.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/x")]
    [InlineData("audio/../../fuera.pcm")]
    [InlineData("a\\b")]
    public void Leer_RutaFueraDeLaSesion_SeRechaza(string ruta)
    {
        // Arrange
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.Valida().Con(ruta, "x");

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido);

        // Assert
        sesion.Should().BeNull();
        resultado.Errores.Should().Contain("Demo_Err_RutaSospechosa");
    }

    [Fact]
    public void Leer_DemasiadosFicheros_SeRechaza()
    {
        // Arrange
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.Valida();
        for (int i = 0; i < 20; i++)
        {
            contenido.Con($"audio/{i}.pcm", new byte[4]);
        }

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido, LimitesSesion.PorDefecto with { MaxFicheros = 10 });

        // Assert
        sesion.Should().BeNull();
        resultado.Errores.Should().Contain("Demo_Err_DemasiadosFicheros");
    }

    [Fact]
    public void Leer_TamanoDesproporcionado_SeRechaza()
    {
        // Arrange
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.Valida().Con("audio/grande.pcm", new byte[5000]);

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido, LimitesSesion.PorDefecto with { MaxTamanoParteBytes = 1000 });

        // Assert
        sesion.Should().BeNull();
        resultado.Errores.Should().Contain("Demo_Err_TamanoDesproporcionado");
    }

    [Fact]
    public void Leer_ManifiestoEnormeOConEstructuraInvalida_SeRechaza()
    {
        // Act
        (_, ResultadoValidacionSesion enorme) = ValidadorSesion.Leer(SesionesDeEjemplo.ConManifiesto(new string('x', 3000)), LimitesSesion.PorDefecto with { MaxTamanoManifiestoBytes = 1000 });
        (_, ResultadoValidacionSesion roto) = ValidadorSesion.Leer(SesionesDeEjemplo.ConManifiesto("{no es json"));
        (_, ResultadoValidacionSesion sin) = ValidadorSesion.Leer(new ContenidoSesionEnMemoria().Con(PartesSesion.Eventos, "x"));

        // Assert
        enorme.Errores.Should().Contain("Demo_Err_TamanoDesproporcionado");
        roto.Errores.Should().Contain("Demo_Err_ManifiestoInvalido");
        sin.Errores.Should().Contain("Demo_Err_SesionSinManifiesto");
    }

    [Fact]
    public void Leer_ContenidoModificadoSinActualizarElManifiesto_SeAvisaDeQueEstaDanada()
    {
        // Arrange
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.Valida();
        contenido.Con(PartesSesion.Eventos, SesionesDeEjemplo.EventosJsonl() + "\n");

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido);

        // Assert
        sesion.Should().BeNull();
        resultado.Errores.Should().Contain("Demo_Err_HuellaNoCoincide");
    }

    [Fact]
    public void Leer_HuellaDistintaEnModoTolerante_AbreSoloLoValidoConAviso()
    {
        // Arrange
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.Valida();
        contenido.Con(PartesSesion.Eventos, SesionesDeEjemplo.EventosJsonl() + "\n");

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido, null, tolerante: true);

        // Assert
        sesion.Should().NotBeNull();
        resultado.Avisos.Should().Contain("Demo_Aviso_HuellaNoCoincide");
    }

    [Fact]
    public void Leer_EventosTruncadosPorUnCierreBrusco_ConservaHastaElUltimoEventoValido()
    {
        // Arrange
        string bueno = SesionesDeEjemplo.EventosJsonl();
        string truncado = bueno + "{\"n\":6,\"t\":50.0,\"tipo\":\"decodif";
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.ConManifiesto("""{"versionEsquema":"1.0","inicioUtc":"2026-11-20T12:00:00Z"}""", truncado);

        // Act
        (SesionLeida? estricto, ResultadoValidacionSesion rEstricto) = ValidadorSesion.Leer(contenido);
        (SesionLeida? tolerante, ResultadoValidacionSesion rTolerante) = ValidadorSesion.Leer(contenido, null, tolerante: true);

        // Assert
        estricto.Should().BeNull();
        rEstricto.Errores.Should().Contain("Demo_Err_EventosInvalidos");
        tolerante!.Eventos.Should().HaveCount(5);
        rTolerante.Avisos.Should().Contain("Demo_Aviso_EventosTruncados");
    }

    [Fact]
    public void Leer_LineaDeEventoGigante_SeRechaza()
    {
        // Arrange
        string linea = "{\"n\":1,\"t\":0,\"tipo\":\"nota\",\"datos\":{\"texto\":\"" + new string('a', 5000) + "\"}}\n";
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.ConManifiesto("""{"versionEsquema":"1.0","inicioUtc":"2026-11-20T12:00:00Z"}""", linea);

        // Act
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido, LimitesSesion.PorDefecto with { MaxLineaEventoBytes = 1000 });

        // Assert
        sesion.Should().BeNull();
        resultado.Errores.Should().Contain("Demo_Err_TamanoDesproporcionado");
    }

    [Theory]
    [InlineData("manifiesto.json", true)]
    [InlineData("audio/20261120T120000Z.pcm", true)]
    [InlineData("", false)]
    [InlineData("a//b", false)]
    [InlineData("./a", false)]
    public void RutaSegura_ClasificaLasRutas(string ruta, bool esperado)
    {
        // Assert
        ValidadorSesion.RutaSegura(ruta).Should().Be(esperado);
    }
}

/// <summary>Anonimizacion: ninguna parte de texto conserva el indicativo ni la cuadricula propios.</summary>
public sealed class AnonimizadorSesionTests
{
    private static SesionLeida Leida() => ValidadorSesion.Leer(SesionesDeEjemplo.Valida()).Sesion!;

    [Fact]
    public void Anonimizar_NoQuedaNingunaAparicionDelIndicativoNiDeLaCuadriculaPropios()
    {
        // Act
        (ManifiestoSesion manifiesto, IReadOnlyList<EventoSesion> eventos) = AnonimizadorSesion.Anonimizar(Leida(), new OpcionesAnonimizacion("EA4TST", "IN80", false));
        string texto = JsonSerializer.Serialize(manifiesto, OpcionesJsonSesion.Opciones) + string.Join("\n", eventos.Select(e => JsonSerializer.Serialize(e, OpcionesJsonSesion.Opciones)));

        // Assert
        texto.Should().NotContainEquivalentOf("EA4TST");
        texto.Should().NotContainEquivalentOf("IN80");
        texto.Should().Contain("K1ABC");
    }

    [Fact]
    public void Anonimizar_ConIndicativoPortable_TambienSeEliminaLaVariante()
    {
        // Arrange
        ContenidoSesionEnMemoria contenido = SesionesDeEjemplo.Valida("EA4TST/P");
        SesionLeida sesion = ValidadorSesion.Leer(contenido).Sesion!;

        // Act
        (ManifiestoSesion manifiesto, IReadOnlyList<EventoSesion> eventos) = AnonimizadorSesion.Anonimizar(sesion, new OpcionesAnonimizacion("EA4TST/P", "IN80", false));
        string texto = JsonSerializer.Serialize(manifiesto, OpcionesJsonSesion.Opciones) + string.Join("\n", eventos.Select(e => JsonSerializer.Serialize(e, OpcionesJsonSesion.Opciones)));

        // Assert
        texto.Should().NotContainEquivalentOf("EA4TST");
    }

    [Fact]
    public void Anonimizar_SinAudioPorDefecto_QuitaLaPistaDeAudioYSusEventos()
    {
        // Arrange
        SesionLeida sesion = Leida();
        sesion.Manifiesto.Pistas.Add("audio");
        List<EventoSesion> conAudio = sesion.Eventos.ToList();
        conAudio.Add(EventoSesion.Crear("audio", 1, SesionesDeEjemplo.Inicio, new { archivo = "audio/x.pcm" }));
        SesionLeida ampliada = sesion with { Eventos = conAudio };

        // Act
        (ManifiestoSesion sin, IReadOnlyList<EventoSesion> eventosSin) = AnonimizadorSesion.Anonimizar(ampliada, new OpcionesAnonimizacion("EA4TST", "IN80", false));
        (ManifiestoSesion con, IReadOnlyList<EventoSesion> eventosCon) = AnonimizadorSesion.Anonimizar(ampliada, new OpcionesAnonimizacion("EA4TST", "IN80", true));

        // Assert
        sin.Pistas.Should().NotContain("audio");
        eventosSin.Should().NotContain(e => e.Tipo == "audio");
        con.Pistas.Should().Contain("audio");
        eventosCon.Should().Contain(e => e.Tipo == "audio");
    }

    [Fact]
    public void Anonimizar_NoModificaLaSesionOriginal()
    {
        // Arrange
        SesionLeida sesion = Leida();

        // Act
        AnonimizadorSesion.Anonimizar(sesion, new OpcionesAnonimizacion("EA4TST", "IN80", false));

        // Assert
        sesion.Manifiesto.Indicativo.Should().Be("EA4TST");
        sesion.Eventos[1].Texto("texto").Should().Contain("EA4TST");
    }

    [Theory]
    [InlineData("ea4tst llama CQ", "EA4TST", null, "XX0XXX llama CQ")]
    [InlineData("grid in80ab", "EA4TST", "IN80AB", "grid AA00ab")]
    [InlineData("sin datos", "EA4TST", "IN80", "sin datos")]
    public void AnonimizarTexto_SustituyeSinDistinguirMayusculas(string entrada, string indicativo, string? cuadricula, string esperado)
    {
        // Assert
        AnonimizadorSesion.AnonimizarTexto(entrada, indicativo, cuadricula).Should().Be(esperado);
    }
}

/// <summary>Reloj de sesion: velocidad, pausa y salto sin tocar el reloj del sistema.</summary>
public sealed class ProveedorTiempoSesionTests
{
    [Fact]
    public void GetUtcNow_AVelocidadX4_AvanzaCuatroVecesMasRapido()
    {
        // Arrange
        RelojDeSesionFalso baseFalso = new(SesionesDeEjemplo.Inicio);
        ProveedorTiempoSesion reloj = new(baseFalso);
        reloj.FijarVelocidad(4);

        // Act
        baseFalso.Avanzar(TimeSpan.FromSeconds(10));

        // Assert
        (reloj.GetUtcNow() - SesionesDeEjemplo.Inicio).Should().Be(TimeSpan.FromSeconds(40));
    }

    [Fact]
    public void FijarVelocidad_CambiaSinSaltosEnLaHoraDeSesion()
    {
        // Arrange
        RelojDeSesionFalso baseFalso = new(SesionesDeEjemplo.Inicio);
        ProveedorTiempoSesion reloj = new(baseFalso);
        baseFalso.Avanzar(TimeSpan.FromSeconds(10));

        // Act
        reloj.FijarVelocidad(2);
        DateTimeOffset justoDespues = reloj.GetUtcNow();
        baseFalso.Avanzar(TimeSpan.FromSeconds(5));

        // Assert
        (justoDespues - SesionesDeEjemplo.Inicio).Should().Be(TimeSpan.FromSeconds(10));
        (reloj.GetUtcNow() - SesionesDeEjemplo.Inicio).Should().Be(TimeSpan.FromSeconds(20));
    }

    [Theory]
    [InlineData(0.01, 0.25)]
    [InlineData(100, 16)]
    [InlineData(double.NaN, 1)]
    public void FijarVelocidad_SeLimitaEntre025Y16(double pedida, double aplicada)
    {
        // Arrange
        ProveedorTiempoSesion reloj = new(new RelojDeSesionFalso(SesionesDeEjemplo.Inicio));

        // Assert
        reloj.FijarVelocidad(pedida).Should().Be(aplicada);
    }

    [Fact]
    public void Pausar_DetieneElRelojHastaReanudar()
    {
        // Arrange
        RelojDeSesionFalso baseFalso = new(SesionesDeEjemplo.Inicio);
        ProveedorTiempoSesion reloj = new(baseFalso);
        reloj.Pausar();

        // Act
        baseFalso.Avanzar(TimeSpan.FromSeconds(30));
        DateTimeOffset enPausa = reloj.GetUtcNow();
        reloj.Reanudar();
        baseFalso.Avanzar(TimeSpan.FromSeconds(3));

        // Assert
        enPausa.Should().Be(SesionesDeEjemplo.Inicio);
        (reloj.GetUtcNow() - SesionesDeEjemplo.Inicio).Should().Be(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void SaltarA_ColocaElRelojEnElInstanteIndicadoSinCambiarElRelojBase()
    {
        // Arrange
        RelojDeSesionFalso baseFalso = new(SesionesDeEjemplo.Inicio);
        ProveedorTiempoSesion reloj = new(baseFalso);

        // Act
        reloj.SaltarA(SesionesDeEjemplo.Inicio.AddHours(2));

        // Assert
        reloj.GetUtcNow().Should().Be(SesionesDeEjemplo.Inicio.AddHours(2));
        baseFalso.GetUtcNow().Should().Be(SesionesDeEjemplo.Inicio);
    }
}

/// <summary>Clave de salida del kiosco: solo se guarda la huella con sal.</summary>
public sealed class ClaveKioscoTests
{
    [Fact]
    public void Crear_NoGuardaLaClaveEnClaroYUsaSalDistintaEnCadaLlamada()
    {
        // Act
        string a = ClaveKiosco.Crear("secreto-123");
        string b = ClaveKiosco.Crear("secreto-123");

        // Assert
        a.Should().NotContain("secreto-123");
        a.Should().NotBe(b);
        a.Should().StartWith("pbkdf2$");
    }

    [Fact]
    public void Verificar_ClaveCorrectaTrueIncorrectaFalse()
    {
        // Arrange
        string huella = ClaveKiosco.Crear("secreto-123");

        // Assert
        ClaveKiosco.Verificar("secreto-123", huella).Should().BeTrue();
        ClaveKiosco.Verificar("otra", huella).Should().BeFalse();
        ClaveKiosco.Verificar(null, huella).Should().BeFalse();
    }

    [Fact]
    public void Verificar_SinClaveConfigurada_PermiteSalir()
    {
        // Assert
        ClaveKiosco.Verificar(null, null).Should().BeTrue();
        ClaveKiosco.Verificar("lo que sea", " ").Should().BeTrue();
    }

    [Fact]
    public void Verificar_HuellaCorruptaOManipulada_NoPermiteSalir()
    {
        // Assert
        ClaveKiosco.Verificar("x", "pbkdf2$10$no-base64$no-base64").Should().BeFalse();
        ClaveKiosco.Verificar("x", "basura").Should().BeFalse();
    }

    [Fact]
    public void Crear_ClaveVacia_Lanza()
    {
        // Act
        Action accion = () => ClaveKiosco.Crear(" ");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }
}

/// <summary>Utilidades de sesion: periodos al estilo de WSJT-X y lineas de historial.</summary>
public sealed class UtilidadesSesionTests
{
    [Theory]
    [InlineData("2026-11-20T12:00:07Z", "261120_120000")]
    [InlineData("2026-11-20T12:00:15Z", "261120_120015")]
    [InlineData("2026-11-20T12:00:59Z", "261120_120045")]
    public void IdPeriodo_RedondeaAlPeriodoDe15Segundos(string instante, string esperado)
    {
        // Assert
        UtilidadesSesion.IdPeriodo(DateTimeOffset.Parse(instante, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(esperado);
    }

    [Fact]
    public void LineasHistorialWsjtx_GeneraElFormatoDeTextoDeWsjtx()
    {
        // Arrange
        SesionLeida sesion = ValidadorSesion.Leer(SesionesDeEjemplo.Valida()).Sesion!;

        // Act
        IReadOnlyList<string> lineas = UtilidadesSesion.LineasHistorialWsjtx(sesion.Eventos, 14_074_000);

        // Assert
        lineas.Should().HaveCount(2);
        lineas[0].Should().StartWith("261120_120015    14.074 Rx FT8");
        lineas[0].Should().EndWith("CQ EA4TST IN80");
    }

    [Fact]
    public void DecodificacionesComoReferencia_UsaElIdDePeriodoYElOrigenSesion()
    {
        // Arrange
        SesionLeida sesion = ValidadorSesion.Leer(SesionesDeEjemplo.Valida()).Sesion!;

        // Act
        IReadOnlyList<MensajeReferencia> referencia = UtilidadesSesion.DecodificacionesComoReferencia(sesion.Eventos);

        // Assert
        referencia.Should().HaveCount(2);
        referencia[1].IdPeriodo.Should().Be("261120_120030");
        referencia[1].Origen.Should().Be("sesion");
    }
}
