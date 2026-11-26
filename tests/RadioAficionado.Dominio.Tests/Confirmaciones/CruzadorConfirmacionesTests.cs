using System.Globalization;
using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Tests.Confirmaciones;

/// <summary>
/// Tests del cruce de confirmaciones con el log local. Incluye el conjunto de al menos 50 casos
/// (criterio de éxito del PRP): el cruce acierta siempre y nunca marca un contacto que no corresponde.
/// </summary>
public class CruzadorConfirmacionesTests
{
    private const string T0 = "2025-06-01T12:00:00Z";
    private const string Mas10 = "2025-06-01T12:10:00Z";
    private const string Mas29 = "2025-06-01T12:29:00Z";
    private const string Mas30 = "2025-06-01T12:30:00Z";
    private const string Mas31 = "2025-06-01T12:31:00Z";
    private const string Menos29 = "2025-06-01T11:31:00Z";
    private const string Menos30 = "2025-06-01T11:30:00Z";
    private const string Menos31 = "2025-06-01T11:29:00Z";
    private const string Mas2h = "2025-06-01T14:00:00Z";
    private const string MasUnDia = "2025-06-02T12:00:00Z";
    private const string Mas59s = "2025-06-01T12:00:59Z";
    private const string Noche2350 = "2025-06-01T23:50:00Z";
    private const string Madrugada0010 = "2025-06-02T00:10:00Z";
    private const string Madrugada0030 = "2025-06-02T00:30:00Z";
    private const string FinDeAnio2355 = "2024-12-31T23:55:00Z";
    private const string AnioNuevo0010 = "2025-01-01T00:10:00Z";

    [Theory]
    // --- Tolerancia de tiempo (por defecto ±30 min, inclusive) ---
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Mas10, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Mas29, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Mas30, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Mas31, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Menos29, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Menos30, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Menos31, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Mas2h, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, MasUnDia, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, Mas59s, true)]
    [InlineData("W1AW", 14.074, "FT8", Noche2350, "W1AW", "20m", null, "FT8", null, Madrugada0010, true)]
    [InlineData("W1AW", 14.074, "FT8", Noche2350, "W1AW", "20m", null, "FT8", null, Madrugada0030, false)]
    [InlineData("W1AW", 14.074, "FT8", FinDeAnio2355, "W1AW", "20m", null, "FT8", null, AnioNuevo0010, true)]
    // --- Normalización de indicativo: mayúsculas, sufijos y prefijos de país ---
    [InlineData("W1AW/P", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW/P", "20m", null, "FT8", null, T0, true)]
    [InlineData("W1AW/M", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "w1aw", "20m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "  W1AW  ", "20m", null, "FT8", null, T0, true)]
    [InlineData("DL1ABC", 14.074, "FT8", T0, "EA8/DL1ABC", "20m", null, "FT8", null, T0, true)]
    [InlineData("DL1ABC/EA8", 14.074, "FT8", T0, "DL1ABC", "20m", null, "FT8", null, T0, true)]
    [InlineData("DL1ABC", 14.074, "FT8", T0, "DL1ABC/MM", "20m", null, "FT8", null, T0, true)]
    [InlineData("DL1ABC", 14.074, "FT8", T0, "DL1ABC/QRP", "20m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW/7", "20m", null, "FT8", null, T0, true)]
    [InlineData("DL1ABC/P", 14.074, "FT8", T0, "DL1ABC/M", "20m", null, "FT8", null, T0, true)]
    [InlineData("VK2ABC", 14.074, "FT8", T0, "VK2ABC/AM", "20m", null, "FT8", null, T0, true)]
    [InlineData("DL1ABC", 14.074, "FT8", T0, "F/DL1ABC", "20m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AB", "20m", null, "FT8", null, T0, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AWA", "20m", null, "FT8", null, T0, false)]
    [InlineData("EA4ABC", 14.074, "FT8", T0, "EA4ABD", "20m", null, "FT8", null, T0, false)]
    [InlineData("K1ABC", 14.074, "FT8", T0, "W1ABC", "20m", null, "FT8", null, T0, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "", "20m", null, "FT8", null, T0, false)]
    // --- Banda ---
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "40m", null, "FT8", null, T0, false)]
    [InlineData("W1AW", 7.074, "FT8", T0, "W1AW", "40m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", null, 14.074, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20M", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", null, null, "FT8", null, T0, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", null, 7.074, "FT8", null, T0, false)]
    [InlineData("W1AW", 3.573, "FT8", T0, "W1AW", "80m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 144.174, "FT8", T0, "W1AW", "2m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 144.174, "FT8", T0, "W1AW", "70cm", null, "FT8", null, T0, false)]
    [InlineData("W1AW", 50.313, "FT8", T0, "W1AW", "6m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 21.074, "FT8", T0, "W1AW", "15m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 18.100, "FT8", T0, "W1AW", "17m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 10.136, "FT8", T0, "W1AW", "30m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 28.074, "FT8", T0, "W1AW", "10m", null, "FT8", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "banda-rara", null, "FT8", null, T0, false)]
    // --- Grupo de modo (FT8/FT4/RTTY/PSK -> DATA, SSB/AM/FM -> PHONE, CW) ---
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT4", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "MFSK", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "RTTY", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "PSK31", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "DATA", null, T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", "DATA", T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "FT8", "PHONE", T0, false)]
    [InlineData("W1AW", 14.250, "SSB", T0, "W1AW", "20m", null, "USB", null, T0, true)]
    [InlineData("W1AW", 14.250, "SSB", T0, "W1AW", "20m", null, "LSB", null, T0, true)]
    [InlineData("W1AW", 14.250, "SSB", T0, "W1AW", "20m", null, "FM", null, T0, true)]
    [InlineData("W1AW", 14.250, "SSB", T0, "W1AW", "20m", null, "AM", null, T0, true)]
    [InlineData("W1AW", 14.250, "SSB", T0, "W1AW", "20m", null, null, "PHONE", T0, true)]
    [InlineData("W1AW", 14.250, "SSB", T0, "W1AW", "20m", null, "CW", null, T0, false)]
    [InlineData("W1AW", 14.250, "SSB", T0, "W1AW", "20m", null, "FT8", null, T0, false)]
    [InlineData("W1AW", 14.025, "CW", T0, "W1AW", "20m", null, "SSB", null, T0, false)]
    [InlineData("W1AW", 14.025, "CW", T0, "W1AW", "20m", null, "FT8", null, T0, false)]
    [InlineData("W1AW", 14.025, "CW", T0, "W1AW", "20m", null, "CW", null, T0, true)]
    [InlineData("W1AW", 14.025, "CW", T0, "W1AW", "20m", null, null, "CW", T0, true)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, "CW", null, T0, false)]
    [InlineData("W1AW", 14.230, "SSTV", T0, "W1AW", "20m", null, "SSTV", null, T0, true)]
    [InlineData("W1AW", 14.230, "SSTV", T0, "W1AW", "20m", null, "FAX", null, T0, false)]
    [InlineData("W1AW", 14.230, "SSTV", T0, "W1AW", "20m", null, "FT8", null, T0, false)]
    [InlineData("W1AW", 14.074, "FT8", T0, "W1AW", "20m", null, null, null, T0, false)]
    public void Cruzar_CasoDelCriterioDeExito_MarcaSoloSiCorresponde(
        string llamadaLocal,
        double mhzLocal,
        string modoLocal,
        string horaLocal,
        string llamadaConfirmacion,
        string? bandaConfirmacion,
        double? mhzConfirmacion,
        string? modoConfirmacion,
        string? grupoConfirmacion,
        string horaConfirmacion,
        bool coincideEsperado)
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", llamadaLocal, mhzLocal, modoLocal, horaLocal);
        ConfirmacionDescargada confirmacion = new(
            llamadaConfirmacion,
            Hora(horaConfirmacion),
            bandaConfirmacion,
            mhzConfirmacion,
            modoConfirmacion,
            null,
            grupoConfirmacion,
            null,
            null);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, new[] { confirmacion });

        // Assert
        (resultado.Coincidencias.Count == 1).Should().Be(coincideEsperado);
    }

    [Fact]
    public void Cruzar_ConVariosCandidatos_EligeElMasCercanoYAvisaAmbiguedad()
    {
        // Arrange
        Qso lejano = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T12:20:00Z");
        Qso cercano = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T12:03:00Z");
        ConfirmacionDescargada confirmacion = CrearConfirmacion("W1AW", "20m", "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { lejano, cercano }, new[] { confirmacion });

        // Assert
        resultado.Coincidencias.Should().ContainSingle(c => c.QsoId == cercano.Id && c.Ambigua);
    }

    [Fact]
    public void Cruzar_ConVariosCandidatos_NoConfirmaElContactoNoElegido()
    {
        // Arrange
        Qso lejano = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T12:20:00Z");
        Qso cercano = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T12:03:00Z");
        ConfirmacionDescargada confirmacion = CrearConfirmacion("W1AW", "20m", "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { lejano, cercano }, new[] { confirmacion });

        // Assert
        resultado.Coincidencias.Select(c => c.QsoId).Should().NotContain(lejano.Id);
    }

    [Fact]
    public void Cruzar_ConVariosCandidatos_CuentaLaAmbiguedad()
    {
        // Arrange
        Qso a = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T12:20:00Z");
        Qso b = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T12:03:00Z");

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { a, b }, new[] { CrearConfirmacion("W1AW", "20m", "FT8", T0) });

        // Assert
        resultado.Ambiguas.Should().Be(1);
    }

    [Fact]
    public void Cruzar_ConUnSoloCandidato_NoEsAmbigua()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, new[] { CrearConfirmacion("W1AW", "20m", "FT8", T0) });

        // Assert
        resultado.Coincidencias.Single().Ambigua.Should().BeFalse();
    }

    [Fact]
    public void Cruzar_ConEmpateDeDistancia_EligeElContactoMasAntiguo()
    {
        // Arrange
        Qso antes = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T11:55:00Z");
        Qso despues = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", "2025-06-01T12:05:00Z");

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { despues, antes }, new[] { CrearConfirmacion("W1AW", "20m", "FT8", T0) });

        // Assert
        resultado.Coincidencias.Single().QsoId.Should().Be(antes.Id);
    }

    [Fact]
    public void Cruzar_ConDosConfirmacionesDelMismoContacto_RegistraSoloUna()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);
        ConfirmacionDescargada[] confirmaciones =
        {
            CrearConfirmacion("W1AW", "20m", "FT8", T0),
            CrearConfirmacion("W1AW", "20m", "FT8", Mas10)
        };

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, confirmaciones);

        // Assert
        resultado.Coincidencias.Should().ContainSingle();
    }

    [Fact]
    public void Cruzar_ConDosConfirmacionesDelMismoContacto_CuentaLaRedundanteComoDuplicada()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);
        ConfirmacionDescargada[] confirmaciones =
        {
            CrearConfirmacion("W1AW", "20m", "FT8", T0),
            CrearConfirmacion("W1AW", "20m", "FT8", Mas10)
        };

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, confirmaciones);

        // Assert
        resultado.Duplicadas.Should().Be(1);
    }

    [Fact]
    public void Cruzar_ConDosConfirmacionesYDosContactos_ConfirmaCadaContactoUnaVez()
    {
        // Arrange
        Qso primero = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);
        Qso segundo = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", Mas10);
        ConfirmacionDescargada[] confirmaciones =
        {
            CrearConfirmacion("W1AW", "20m", "FT8", T0),
            CrearConfirmacion("W1AW", "20m", "FT8", Mas10)
        };

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { primero, segundo }, confirmaciones);

        // Assert
        resultado.Coincidencias.Select(c => c.QsoId).Should().BeEquivalentTo(new[] { primero.Id, segundo.Id });
    }

    [Fact]
    public void Cruzar_ConConfirmacionSinContacto_LaCuentaComoIgnorada()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, new[] { CrearConfirmacion("JA1ABC", "20m", "FT8", T0) });

        // Assert
        resultado.Ignoradas.Should().Be(1);
    }

    [Fact]
    public void Cruzar_ConConfirmacionSinContacto_NoMarcaNingunContacto()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, new[] { CrearConfirmacion("JA1ABC", "20m", "FT8", T0) });

        // Assert
        resultado.Coincidencias.Should().BeEmpty();
    }

    [Fact]
    public void Cruzar_ConIndicativoPropioDistinto_NoConfirma()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);
        ConfirmacionDescargada confirmacion = CrearConfirmacion("W1AW", "20m", "FT8", T0) with { IndicativoPropio = "EA4XYZ" };

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, new[] { confirmacion });

        // Assert
        resultado.Coincidencias.Should().BeEmpty();
    }

    [Fact]
    public void Cruzar_ConIndicativoPropioConSufijo_Confirma()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);
        ConfirmacionDescargada confirmacion = CrearConfirmacion("W1AW", "20m", "FT8", T0) with { IndicativoPropio = "EA4ABC/P" };

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, new[] { confirmacion });

        // Assert
        resultado.Coincidencias.Should().ContainSingle();
    }

    [Fact]
    public void Cruzar_ConToleranciaPersonalizada_RespetaElNuevoMargen()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(
            new[] { local },
            new[] { CrearConfirmacion("W1AW", "20m", "FT8", Mas10) },
            TimeSpan.FromMinutes(5));

        // Assert
        resultado.Coincidencias.Should().BeEmpty();
    }

    [Fact]
    public void Cruzar_ConToleranciaCero_ExigeHoraExacta()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(
            new[] { local },
            new[] { CrearConfirmacion("W1AW", "20m", "FT8", T0) },
            TimeSpan.Zero);

        // Assert
        resultado.Coincidencias.Should().ContainSingle();
    }

    [Fact]
    public void Cruzar_ConToleranciaNegativa_LanzaExcepcion()
    {
        // Arrange
        Action accion = () => CruzadorConfirmaciones.Cruzar(
            Array.Empty<Qso>(),
            Array.Empty<ConfirmacionDescargada>(),
            TimeSpan.FromMinutes(-1));

        // Act / Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Cruzar_ConListasVacias_DevuelveResultadoVacio()
    {
        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(Array.Empty<Qso>(), Array.Empty<ConfirmacionDescargada>());

        // Assert
        resultado.Should().BeEquivalentTo(new ResultadoCruce(Array.Empty<CoincidenciaConfirmacion>(), 0, 0, 0));
    }

    [Fact]
    public void Cruzar_ConContactoFueraDeBandas_NuncaLoConfirma()
    {
        // Arrange
        Qso fueraDeBanda = CrearQso("EA4ABC", "W1AW", 13.500, "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(
            new[] { fueraDeBanda },
            new[] { CrearConfirmacion("W1AW", "20m", "FT8", T0) });

        // Assert
        resultado.Coincidencias.Should().BeEmpty();
    }

    [Fact]
    public void Cruzar_ConListaNula_LanzaExcepcion()
    {
        // Arrange
        Action accion = () => CruzadorConfirmaciones.Cruzar(null!, Array.Empty<ConfirmacionDescargada>());

        // Act / Assert
        accion.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Cruzar_RegistraLaDiferenciaDeTiempoReal()
    {
        // Arrange
        Qso local = CrearQso("EA4ABC", "W1AW", 14.074, "FT8", T0);

        // Act
        ResultadoCruce resultado = CruzadorConfirmaciones.Cruzar(new[] { local }, new[] { CrearConfirmacion("W1AW", "20m", "FT8", Mas10) });

        // Assert
        resultado.Coincidencias.Single().Diferencia.Should().Be(TimeSpan.FromMinutes(10));
    }

    private static ConfirmacionDescargada CrearConfirmacion(string indicativo, string banda, string modo, string hora)
    {
        return new ConfirmacionDescargada(indicativo, Hora(hora), banda, null, modo, null, null, null, null);
    }

    private static DateTimeOffset Hora(string iso)
    {
        return DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
    }

    private static Qso CrearQso(string propio, string contacto, double mhz, string modo, string hora)
    {
        return Qso.Crear(
            new Indicativo(propio),
            new Indicativo(contacto),
            Hora(hora),
            Frecuencia.DesdeMHz(mhz),
            Enum.Parse<ModoOperacion>(modo),
            "59");
    }
}
