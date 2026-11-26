using System.Globalization;
using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Adif;

namespace RadioAficionado.Infraestructura.Tests.Interoperabilidad;

/// <summary>
/// ADIF de la version vigente, campos desconocidos conservados y perfiles por programa. Incluye el criterio de 30 ficheros
/// de prueba de distintos programas con ida y vuelta sin perdidas.
/// </summary>
public sealed class AdifInteroperabilidadTests
{
    private static readonly string[] _programas =
    {
        "WSJT-X", "JTDX", "MSHV", "Log4OM", "N1MM Logger+", "fldigi", "HRD Logbook", "DXKeeper", "Logger32", "CQRLOG",
        "QRZ.com", "Wavelog", "LoTW", "eQSL", "ClubLog", "UCXLog", "Ham Radio Deluxe", "RumLog", "Logbook of the World", "MacLoggerDX"
    };

    /// <summary>Genera un fichero de prueba con la forma tipica de cada programa y campos propios.</summary>
    private static string CrearFichero(int numero)
    {
        string programa = _programas[numero % _programas.Length];
        StringBuilder sb = new();
        sb.Append("Exportado por ").Append(programa).Append("\r\n\r\n");
        sb.Append(Campo("ADIF_VER", numero % 3 == 0 ? "3.0.9" : numero % 3 == 1 ? "3.1.4" : "3.1.6"));
        sb.Append(Campo("PROGRAMID", programa));
        sb.Append("<EOH>\r\n");

        for (int r = 0; r < 2; r++)
        {
            string indicativo = r == 0 ? "DL1ABC" : "JA" + (numero % 9 + 1) + "XYZ";
            int minuto = 10 + r + (numero % 40);
            sb.Append(Campo("CALL", indicativo));
            sb.Append(Campo("QSO_DATE", "20250302"));
            sb.Append(Campo("TIME_ON", "18" + minuto.ToString("00", CultureInfo.InvariantCulture) + "00"));
            sb.Append(Campo("QSO_DATE_OFF", "20250302"));
            sb.Append(Campo("TIME_OFF", "18" + (minuto + 1).ToString("00", CultureInfo.InvariantCulture) + "30"));
            sb.Append(Campo("FREQ", (14.074 + (numero % 3) * 3.5).ToString("0.000000", CultureInfo.InvariantCulture)));
            sb.Append(Campo("MODE", numero % 4 == 0 ? "FT8" : numero % 4 == 1 ? "CW" : numero % 4 == 2 ? "RTTY" : "FT4"));
            sb.Append(Campo("RST_SENT", "-10"));
            sb.Append(Campo("RST_RCVD", "-12"));
            sb.Append(Campo("STATION_CALLSIGN", "EA4TST"));
            sb.Append(Campo("GRIDSQUARE", r == 0 ? "JO31" : "PM95"));
            sb.Append(Campo("TX_PWR", "5"));
            sb.Append(Campo("COMMENT", "Comentario del contacto " + numero));

            // Campos que la aplicacion no interpreta: cambian de un programa a otro.
            switch (numero % 6)
            {
                case 0:
                    sb.Append(Campo("SUBMODE", "MFSK4")).Append(Campo("NAME", "Hans")).Append(Campo("QTH", "Hannover"));
                    break;
                case 1:
                    sb.Append(Campo("APP_N1MM_ID", "f9ffac4fcd3e479ca86e137df1338531")).Append(Campo("CONTEST_ID", "CQ-WW-CW")).Append(Campo("SRX", "123"));
                    break;
                case 2:
                    sb.Append(Campo("STATE", "NY")).Append(Campo("CNTY", "NY,Albany")).Append(Campo("DXCC", "291")).Append(Campo("CQZ", "5"));
                    break;
                case 3:
                    sb.Append(Campo("APP_LOG4OM_QSOID", "991122")).Append(Campo("QSL_SENT", "Y")).Append(Campo("QSLSDATE", "20250303"));
                    break;
                case 4:
                    sb.Append(Campo("OPERATOR", "EA4OPR")).Append(Campo("NOTES", "Notas aparte")).Append(Campo("MY_GRIDSQUARE", "IN80"));
                    break;
                default:
                    sb.Append(Campo("EQSL_QSL_SENT", "Y")).Append(Campo("LOTW_QSL_RCVD", "N")).Append(Campo("ANT_AZ", "45"));
                    break;
            }

            sb.Append("<EOR>\r\n");
        }

        return sb.ToString();
    }

    private static string Campo(string nombre, string valor)
    {
        return $"<{nombre}:{valor.Length}>{valor}";
    }

    public static IEnumerable<object[]> Ficheros()
    {
        for (int i = 0; i < 30; i++)
        {
            yield return new object[] { i };
        }
    }

    [Theory]
    [MemberData(nameof(Ficheros))]
    public void IdaYVuelta_FicheroDeOtroPrograma_ConservaCamposSoportadosYDesconocidos(int numero)
    {
        // Arrange
        string original = CrearFichero(numero);
        ResultadoParserAdif lectura = ParserAdif.Parsear(original);
        List<Qso> qsos = new();
        Dictionary<Guid, string> extras = new();
        foreach (RegistroAdif registro in lectura.Registros)
        {
            Qso? qso = ConvertidorAdifQso.ConvertirAQso(registro);
            qso.Should().NotBeNull();
            qsos.Add(qso!);
            string? json = CamposAdifDesconocidos.ASerializar(CamposAdifDesconocidos.Extraer(registro));
            if (json is not null)
            {
                extras[qso!.Id] = json;
            }
        }

        // Act
        string exportado = ExportadorAdif.Exportar(qsos, extras, PerfilesAdif.Generico, null);
        ResultadoParserAdif relectura = ParserAdif.Parsear(exportado);

        // Assert
        relectura.Encabezado["ADIF_VER"].Should().Be(GeneradorAdif.VersionAdif);
        relectura.Registros.Should().HaveCount(lectura.Registros.Count);
        string[] soportados = { "CALL", "QSO_DATE", "TIME_ON", "QSO_DATE_OFF", "TIME_OFF", "MODE", "RST_SENT", "RST_RCVD", "STATION_CALLSIGN", "GRIDSQUARE", "TX_PWR" };
        for (int i = 0; i < lectura.Registros.Count; i++)
        {
            RegistroAdif antes = lectura.Registros[i];
            RegistroAdif despues = relectura.Registros[i];

            foreach (string nombre in soportados)
            {
                despues[nombre].Should().Be(antes[nombre], $"el campo soportado {nombre} no debe perderse (fichero {numero})");
            }

            double.Parse(despues["FREQ"]!, CultureInfo.InvariantCulture).Should().BeApproximately(double.Parse(antes["FREQ"]!, CultureInfo.InvariantCulture), 0.000001);
            despues["COMMENT"].Should().Be(antes["COMMENT"]);

            foreach (KeyValuePair<string, string> campo in antes.ObtenerTodosLosCampos())
            {
                if (campo.Key is "FREQ" or "COMMENT")
                {
                    continue;
                }

                despues[campo.Key].Should().Be(campo.Value, $"el campo {campo.Key} (conocido o no) debe reexportarse sin cambios (fichero {numero})");
            }
        }
    }

    [Fact]
    public void Generar_Cabecera_IndicaLaVersionVigenteYElPrograma()
    {
        // Act
        string adif = GeneradorAdif.Generar(Array.Empty<RegistroAdif>(), "RadioAficionado");

        // Assert
        GeneradorAdif.VersionAdif.Should().Be("3.1.6");
        adif.Should().Contain("<ADIF_VER:5>3.1.6").And.Contain("<PROGRAMID:15>RadioAficionado");
    }

    [Fact]
    public void Importar_VersionAnterior_SeInterpretaIgual()
    {
        // Arrange
        string v300 = "<adif_ver:5>3.0.0<eoh><call:6>DL1ABC<qso_date:8>20250302<time_on:4>1830<freq:9>14.074000<mode:3>FT8<eor>";

        // Act
        ResultadoParserAdif resultado = ParserAdif.Parsear(v300);
        Qso? qso = ConvertidorAdifQso.ConvertirAQso(resultado.Registros[0]);

        // Assert
        qso.Should().NotBeNull();
        qso!.IndicativoContacto.Valor.Should().Be("DL1ABC");
    }

    [Fact]
    public void Extraer_CamposDesconocidosConNombresONivelesHostiles_SeFiltran()
    {
        // Arrange
        RegistroAdif registro = new();
        registro["CALL"] = "DL1ABC";
        registro["APP_BUENO"] = "valor";
        registro["NOMBRE CON ESPACIOS"] = "x";
        registro["1MALO"] = "x";
        registro["APP_LARGO"] = new string('a', 2000);
        registro["VACIO"] = "  ";

        // Act
        IReadOnlyDictionary<string, string> extras = CamposAdifDesconocidos.Extraer(registro);

        // Assert
        extras.Should().ContainKey("APP_BUENO").And.HaveCount(1);
    }

    [Fact]
    public void Deserializar_JsonDanado_DevuelveVacioSinLanzar()
    {
        // Act
        IReadOnlyDictionary<string, string> campos = CamposAdifDesconocidos.Deserializar("{ esto no es json");

        // Assert
        campos.Should().BeEmpty();
    }

    [Fact]
    public void Extraer_ModoUsb_ConservaElSubmodo()
    {
        // Arrange
        RegistroAdif registro = new();
        registro["CALL"] = "DL1ABC";
        registro["MODE"] = "USB";

        // Act
        IReadOnlyDictionary<string, string> extras = CamposAdifDesconocidos.Extraer(registro);

        // Assert
        extras["SUBMODE"].Should().Be("USB");
    }

    [Fact]
    public void Exportar_PerfilesPorPrograma_AjustanFinHorasYLocalizadorPropio()
    {
        // Arrange
        Qso qso = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), new DateTimeOffset(2025, 3, 2, 18, 30, 15, TimeSpan.Zero), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10");

        // Act
        RegistroAdif generico = ParserAdif.Parsear(ExportadorAdif.Exportar(new[] { qso }, null, PerfilesAdif.Generico, "IN80")).Registros[0];
        RegistroAdif n1mm = ParserAdif.Parsear(ExportadorAdif.Exportar(new[] { qso }, null, PerfilesAdif.N1mm, "IN80")).Registros[0];
        RegistroAdif log4om = ParserAdif.Parsear(ExportadorAdif.Exportar(new[] { qso }, null, PerfilesAdif.Log4om, "IN80")).Registros[0];

        // Assert
        generico.TieneCampo("TIME_OFF").Should().BeFalse();
        generico["MY_GRIDSQUARE"].Should().Be("IN80");
        n1mm["TIME_ON"].Should().Be("1830");
        n1mm.TieneCampo("MY_GRIDSQUARE").Should().BeFalse();
        n1mm.TieneCampo("TIME_OFF").Should().BeTrue();
        log4om["TIME_OFF"].Should().Be("183015");
    }

    [Fact]
    public void Exportar_RangoDeFechas_ContieneSoloEseRangoSiSeFiltraAntes()
    {
        // Arrange
        Qso dentro = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), new DateTimeOffset(2025, 3, 2, 18, 0, 0, TimeSpan.Zero), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10");
        Qso fuera = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("F5ABC"), new DateTimeOffset(2025, 4, 2, 18, 0, 0, TimeSpan.Zero), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10");
        DateTimeOffset desde = new(2025, 3, 1, 0, 0, 0, TimeSpan.Zero);
        DateTimeOffset hasta = new(2025, 3, 31, 23, 59, 59, TimeSpan.Zero);

        // Act
        string adif = ExportadorAdif.Exportar(new[] { dentro, fuera }.Where(q => q.FechaHoraInicio >= desde && q.FechaHoraInicio <= hasta), null, PerfilesAdif.Generico, null);

        // Assert
        adif.Should().Contain("DL1ABC").And.NotContain("F5ABC");
    }

    [Theory]
    [InlineData("generico")]
    [InlineData("wsjtx")]
    [InlineData("log4om")]
    [InlineData("n1mm")]
    [InlineData("desconocido")]
    public void Perfiles_Obtener_SiempreDevuelveUnPerfil(string id)
    {
        // Act
        PerfilAdif perfil = PerfilesAdif.Obtener(id);

        // Assert
        perfil.Should().NotBeNull();
        (id == "desconocido" ? "generico" : id).Should().Be(perfil.Id);
    }
}
