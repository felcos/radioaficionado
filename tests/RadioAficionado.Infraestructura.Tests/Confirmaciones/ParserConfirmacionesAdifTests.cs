using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del parser del ADIF de confirmaciones de LoTW y eQSL.
/// </summary>
public class ParserConfirmacionesAdifTests
{
    private const string AdifLoTW =
        "ARRL Logbook of the World Status Report\n<PROGRAMID:4>LoTW\n<EOH>\n" +
        "<CALL:4>W1AW<BAND:3>20M<FREQ:9>14.074000<MODE:3>FT8<APP_LoTW_MODEGROUP:4>DATA<QSO_DATE:8>20250601<TIME_ON:6>120000" +
        "<QSL_RCVD:1>Y<QSLRDATE:8>20250603<APP_LoTW_OWNCALL:6>EA4ABC<EOR>\n" +
        "<CALL:6>DL1ABC<BAND:3>40M<MODE:2>CW<QSO_DATE:8>20250602<TIME_ON:4>1830<QSL_RCVD:1>Y<QSLRDATE:8>20250604<EOR>\n";

    [Fact]
    public void Parsear_ConAdifDeLoTW_DevuelveLasConfirmaciones()
    {
        // Act
        ResultadoParseoConfirmaciones resultado = ParserConfirmacionesAdif.Parsear(AdifLoTW);

        // Assert
        resultado.Confirmaciones.Should().HaveCount(2);
    }

    [Fact]
    public void Parsear_ConAdifDeLoTW_InterpretaCamposDeLaPrimeraFila()
    {
        // Act
        ConfirmacionDescargada primera = ParserConfirmacionesAdif.Parsear(AdifLoTW).Confirmaciones[0];

        // Assert
        primera.Should().BeEquivalentTo(new ConfirmacionDescargada(
            "W1AW",
            new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero),
            "20M",
            14.074,
            "FT8",
            null,
            "DATA",
            "EA4ABC",
            new DateTimeOffset(2025, 6, 3, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Parsear_ConHoraSinSegundos_LaInterpretaCorrectamente()
    {
        // Act
        ConfirmacionDescargada segunda = ParserConfirmacionesAdif.Parsear(AdifLoTW).Confirmaciones[1];

        // Assert
        segunda.FechaHoraQso.Should().Be(new DateTimeOffset(2025, 6, 2, 18, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Parsear_ConFilaSinConfirmar_LaCuentaYNoLaDevuelve()
    {
        // Arrange
        string adif = "<EOH><CALL:4>W1AW<BAND:3>20M<MODE:3>FT8<QSO_DATE:8>20250601<TIME_ON:6>120000<QSL_RCVD:1>N<EOR>";

        // Act
        ResultadoParseoConfirmaciones resultado = ParserConfirmacionesAdif.Parsear(adif);

        // Assert
        (resultado.Confirmaciones.Count, resultado.NoConfirmadas).Should().Be((0, 1));
    }

    [Fact]
    public void Parsear_ConFilaSinQslRcvdPeroConFechaDeRecepcion_LaTomaComoConfirmada()
    {
        // Arrange
        string adif = "<EOH><CALL:4>W1AW<BAND:3>20M<MODE:3>FT8<QSO_DATE:8>20250601<TIME_ON:6>120000<QSLRDATE:8>20250603<EOR>";

        // Act
        ResultadoParseoConfirmaciones resultado = ParserConfirmacionesAdif.Parsear(adif);

        // Assert
        resultado.Confirmaciones.Should().ContainSingle();
    }

    [Fact]
    public void Parsear_ConFilaSinQslRcvdNiFechaDeRecepcion_NoLaTomaComoConfirmada()
    {
        // Arrange
        string adif = "<EOH><CALL:4>W1AW<BAND:3>20M<MODE:3>FT8<QSO_DATE:8>20250601<TIME_ON:6>120000<EOR>";

        // Act
        ResultadoParseoConfirmaciones resultado = ParserConfirmacionesAdif.Parsear(adif);

        // Assert
        resultado.NoConfirmadas.Should().Be(1);
    }

    [Theory]
    [InlineData("<EOH><BAND:3>20M<MODE:3>FT8<QSO_DATE:8>20250601<TIME_ON:6>120000<QSL_RCVD:1>Y<EOR>")]
    [InlineData("<EOH><CALL:4>W1AW<MODE:3>FT8<QSO_DATE:8>20251301<TIME_ON:6>120000<QSL_RCVD:1>Y<EOR>")]
    [InlineData("<EOH><CALL:4>W1AW<MODE:3>FT8<QSO_DATE:8>20250601<TIME_ON:6>256100<QSL_RCVD:1>Y<EOR>")]
    [InlineData("<EOH><CALL:4>W1AW<MODE:3>FT8<QSO_DATE:8>20250601<QSL_RCVD:1>Y<EOR>")]
    [InlineData("<EOH><CALL:4>W1AW<MODE:3>FT8<TIME_ON:6>120000<QSL_RCVD:1>Y<EOR>")]
    public void Parsear_ConFilaInvalida_LaCuentaComoInvalida(string adif)
    {
        // Act
        ResultadoParseoConfirmaciones resultado = ParserConfirmacionesAdif.Parsear(adif);

        // Assert
        (resultado.Confirmaciones.Count, resultado.Invalidas).Should().Be((0, 1));
    }

    [Fact]
    public void Parsear_ConContenidoVacio_DevuelveResultadoVacio()
    {
        // Act
        ResultadoParseoConfirmaciones resultado = ParserConfirmacionesAdif.Parsear(string.Empty);

        // Assert
        resultado.Confirmaciones.Should().BeEmpty();
    }

    [Fact]
    public void Parsear_ConContenidoNulo_LanzaExcepcion()
    {
        // Arrange
        Action accion = () => ParserConfirmacionesAdif.Parsear(null!);

        // Act / Assert
        accion.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Parsear_ConAdifDeEQsl_UsaStationCallsignComoIndicativoPropio()
    {
        // Arrange
        string adif = "<EOH><CALL:4>W1AW<BAND:3>20M<MODE:3>SSB<QSO_DATE:8>20250601<TIME_ON:4>1200<QSL_RCVD:1>Y<STATION_CALLSIGN:6>EA4ABC<EOR>";

        // Act
        ConfirmacionDescargada confirmacion = ParserConfirmacionesAdif.Parsear(adif).Confirmaciones.Single();

        // Assert
        confirmacion.IndicativoPropio.Should().Be("EA4ABC");
    }
}
