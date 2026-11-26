using FluentAssertions;
using RadioAficionado.Dominio.Awards;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using ConfirmacionPremio = RadioAficionado.Dominio.Dxcc.ConfirmacionQso;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Tests.Confirmaciones;

/// <summary>
/// Tests de la conexión entre el estado de confirmaciones y los premios: solo cuenta lo confirmado de verdad.
/// </summary>
public class ConfirmacionesParaPremiosTests
{
    private static readonly DateTimeOffset _fecha = new(2025, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Desde_ConContactoSoloEnviado_NoLoIncluye()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarEnviado(_fecha);

        // Act
        IReadOnlyList<ConfirmacionPremio> resultado = ConfirmacionesParaPremios.Desde(new[] { registro });

        // Assert
        resultado.Should().BeEmpty();
    }

    [Fact]
    public void Desde_ConContactoRechazado_NoLoIncluye()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarRechazado("motivo");

        // Act
        IReadOnlyList<ConfirmacionPremio> resultado = ConfirmacionesParaPremios.Desde(new[] { registro });

        // Assert
        resultado.Should().BeEmpty();
    }

    [Fact]
    public void Desde_ConContactoConfirmadoEnLoTW_LoIncluyeComoLoTW()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.LoTW);
        registro.MarcarConfirmado(_fecha);

        // Act
        IReadOnlyList<ConfirmacionPremio> resultado = ConfirmacionesParaPremios.Desde(new[] { registro });

        // Assert
        resultado.Should().ContainSingle(c => c.QsoId == registro.QsoId && c.TipoConfirmacion == TipoConfirmacion.LoTW);
    }

    [Fact]
    public void Desde_ConQslDePapelRecibida_LaIncluyeComoQslFisica()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.QslPapel);
        registro.MarcarConfirmado(_fecha);

        // Act
        IReadOnlyList<ConfirmacionPremio> resultado = ConfirmacionesParaPremios.Desde(new[] { registro });

        // Assert
        resultado.Should().ContainSingle(c => c.TipoConfirmacion == TipoConfirmacion.QslFisica);
    }

    [Fact]
    public void Desde_ConConfirmacionDeClubLog_NoLaIncluye()
    {
        // Arrange
        RegistroConfirmacion registro = RegistroConfirmacion.Crear(Guid.NewGuid(), ServicioExterno.ClubLog);
        registro.MarcarConfirmado(_fecha);

        // Act
        IReadOnlyList<ConfirmacionPremio> resultado = ConfirmacionesParaPremios.Desde(new[] { registro });

        // Assert
        resultado.Should().BeEmpty();
    }

    [Fact]
    public void EntidadesConfirmadas_ConUnContactoSoloEnviado_NoCuentaEsaEntidad()
    {
        // Arrange
        Qso eeuu = CrearQso("W1AW");
        Qso alemania = CrearQso("DL1ABC");
        RegistroConfirmacion soloEnviado = RegistroConfirmacion.Crear(eeuu.Id, ServicioExterno.LoTW);
        soloEnviado.MarcarEnviado(_fecha);
        RegistroConfirmacion confirmado = RegistroConfirmacion.Crear(alemania.Id, ServicioExterno.LoTW);
        confirmado.MarcarConfirmado(_fecha);
        IReadOnlyList<ConfirmacionPremio> confirmaciones = ConfirmacionesParaPremios.Desde(new[] { soloEnviado, confirmado });

        // Act
        HashSet<int> entidades = new EstadisticasDxcc().EntidadesConfirmadas(new[] { eeuu, alemania }, confirmaciones);

        // Assert
        entidades.Should().HaveCount(1);
    }

    [Fact]
    public void FiltrarConfirmados_ConUnaConfirmacion_DevuelveSoloEseContacto()
    {
        // Arrange
        Qso uno = CrearQso("W1AW");
        Qso dos = CrearQso("DL1ABC");
        RegistroConfirmacion confirmado = RegistroConfirmacion.Crear(dos.Id, ServicioExterno.LoTW);
        confirmado.MarcarConfirmado(_fecha);

        // Act
        IReadOnlyList<Qso> resultado = ConfirmacionesParaPremios.FiltrarConfirmados(
            new[] { uno, dos },
            ConfirmacionesParaPremios.Desde(new[] { confirmado }));

        // Assert
        resultado.Should().ContainSingle(q => q.Id == dos.Id);
    }

    [Fact]
    public void CalcularTodosConfirmados_SinConfirmaciones_NoCuentaNingunContinente()
    {
        // Arrange
        Qso eeuu = CrearQso("W1AW");

        // Act
        IReadOnlyList<ResumenDiploma> resumenes = new EstadisticasAwards()
            .CalcularTodosConfirmados(new[] { eeuu }, Array.Empty<ConfirmacionPremio>());

        // Assert
        resumenes.Single(r => r.Tipo == TipoDiploma.Wac).Trabajadas.Should().Be(0);
    }

    [Fact]
    public void CalcularTodosConfirmados_ConUnaConfirmacion_CuentaSuContinente()
    {
        // Arrange
        Qso eeuu = CrearQso("W1AW");
        RegistroConfirmacion confirmado = RegistroConfirmacion.Crear(eeuu.Id, ServicioExterno.LoTW);
        confirmado.MarcarConfirmado(_fecha);

        // Act
        IReadOnlyList<ResumenDiploma> resumenes = new EstadisticasAwards()
            .CalcularTodosConfirmados(new[] { eeuu }, ConfirmacionesParaPremios.Desde(new[] { confirmado }));

        // Assert
        resumenes.Single(r => r.Tipo == TipoDiploma.Wac).Trabajadas.Should().Be(1);
    }

    private static Qso CrearQso(string contacto)
    {
        return Qso.Crear(
            new Indicativo("EA4ABC"),
            new Indicativo(contacto),
            _fecha,
            Frecuencia.DesdeMHz(14.074),
            ModoOperacion.FT8,
            "-10");
    }
}
