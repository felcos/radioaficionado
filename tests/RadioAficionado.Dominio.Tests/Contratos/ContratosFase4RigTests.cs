using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Dominio.Tests.Contratos;

/// <summary>
/// Pruebas de los contratos de la Fase 4 del PRP control-rig-hamlib: respuesta del arbitro de PTT, codigos del contrato de errores
/// de las respuestas remotas y orden de los tipos de comando.
/// </summary>
public sealed class ContratosFase4RigTests
{
    [Theory]
    [InlineData(ResultadoPtt.Hecho, true, 200)]
    [InlineData(ResultadoPtt.YaEsTitular, true, 200)]
    [InlineData(ResultadoPtt.OcupadoPorOtro, false, 409)]
    [InlineData(ResultadoPtt.SinRadio, false, 503)]
    [InlineData(ResultadoPtt.Error, false, 500)]
    public void RespuestaPtt_ExitoYCodigoSegunElResultado(ResultadoPtt resultado, bool exito, int codigo)
    {
        // Act
        RespuestaPtt respuesta = new(resultado, null, string.Empty);

        // Assert
        respuesta.Exito.Should().Be(exito);
        respuesta.CodigoHttp.Should().Be(codigo);
    }

    [Fact]
    public void RespuestaRemotoRig_ExitoLlevaCodigo200YErrorGenericoLlevaCodigo500()
    {
        // Act
        RespuestaRemotoRig ok = RespuestaRemotoRig.Exito(Guid.NewGuid());
        RespuestaRemotoRig mal = RespuestaRemotoRig.Error(Guid.NewGuid(), "fallo");

        // Assert
        ok.CodigoHttp.Should().Be(200);
        mal.CodigoHttp.Should().Be(500);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(429)]
    [InlineData(503)]
    public void RespuestaRemotoRig_ErrorConCodigo_ConservaCodigoMensajeYCodigoEstable(int codigo)
    {
        // Act
        RespuestaRemotoRig respuesta = RespuestaRemotoRig.ErrorConCodigo(Guid.NewGuid(), codigo, "motivo", "codigo_estable");

        // Assert
        respuesta.Exitoso.Should().BeFalse();
        respuesta.CodigoHttp.Should().Be(codigo);
        respuesta.MensajeError.Should().Be("motivo");
        respuesta.CodigoMensaje.Should().Be("codigo_estable");
    }

    [Fact]
    public void RespuestaRemotoRig_ConstruidaConLosCincoParametrosAntiguos_SigueFuncionando()
    {
        // Act
        RespuestaRemotoRig respuesta = new(Guid.NewGuid(), true, null, null, DateTime.UtcNow);

        // Assert
        respuesta.CodigoHttp.Should().Be(0);
        respuesta.CodigoMensaje.Should().BeNull();
    }

    [Fact]
    public void TipoComandoRig_LosDiezOriginalesConservanSuValorYLosNuevosVanAlFinalSinAprobar()
    {
        // Assert
        ((int)TipoComandoRig.CambiarFrecuencia).Should().Be(0);
        ((int)TipoComandoRig.ObtenerEstado).Should().Be(7);
        ((int)TipoComandoRig.CambiarSplit).Should().Be(9);
        ((int)TipoComandoRig.ListarCatalogo).Should().Be(10);
        ((int)TipoComandoRig.LatidoPtt).Should().Be(18);
        ((int)TipoComandoRig.ClienteDesconectado).Should().Be(19);
        // 22 del PRP control-rig-hamlib + DetenerSeguimiento (PRP satelites-doppler-rotor): la unica orden remota del seguimiento, al final.
        ((int)TipoComandoRig.DetenerSeguimiento).Should().Be(22);
        // 8 ordenes de estacion compartida (PRP estacion-compartida-roles), tambien al final y sin tocar los valores anteriores.
        ((int)TipoComandoRig.PedirTurno).Should().Be(23);
        ((int)TipoComandoRig.ObtenerEstadoEstacion).Should().Be(30);
        Enum.GetValues<TipoComandoRig>().Should().HaveCount(31);
        Enum.GetNames<TipoComandoRig>().Should().NotContain(n => n.Contains("Aprobar", StringComparison.OrdinalIgnoreCase));
    }
}
