using FluentAssertions;
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Aplicacion.Tests.Correo;

public sealed class EstimadorYPlanificadorTests
{
    [Fact]
    public void Estimar_ConAdjuntoGrande_DaMasTiempoEnPacket1200QueEnInternet()
    {
        // Arrange
        EstimadorEnvio estimador = new();

        // Act
        InformeEnvio informe = estimador.Estimar(50 * 1024, 10 * 1024, 120 * 1024);
        TimeSpan internet = informe.Estimaciones.Single(e => e.Modo == "Internet").Duracion;
        TimeSpan packet = informe.Estimaciones.Single(e => e.Modo == "Packet 1200").Duracion;

        // Assert
        packet.Should().BeGreaterThan(internet);
        packet.TotalMinutes.Should().BeGreaterThan(10);
        informe.SuperaUmbralAviso.Should().BeTrue();
        informe.SuperaMaximo.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(10240, false, false)]
    [InlineData(10241, true, false)]
    [InlineData(122880, true, false)]
    [InlineData(122881, true, true)]
    public void Estimar_UmbralYMaximo_SeAplicanEnLosLimites(int bytes, bool aviso, bool maximo)
    {
        // Act
        InformeEnvio informe = new EstimadorEnvio().Estimar(bytes, 10240, 122880);

        // Assert
        informe.SuperaUmbralAviso.Should().Be(aviso);
        informe.SuperaMaximo.Should().Be(maximo);
    }

    [Fact]
    public void Estimar_BytesNegativos_SeTratanComoCero()
    {
        // Act
        InformeEnvio informe = new EstimadorEnvio().Estimar(-5, 10, 100);

        // Assert
        informe.TamanoTotal.Should().Be(0);
    }

    [Theory]
    [InlineData(1, 15, true)]
    [InlineData(14, 15, true)]
    [InlineData(15, 15, false)]
    [InlineData(60, 60, false)]
    public void AplicarMinimo_ElIntervaloNuncaBajaDe15Minutos(int elegido, int efectivo, bool ajustado)
    {
        // Act
        int resultado = PlanificadorSesiones.AplicarMinimo(elegido, out bool seAjusto);

        // Assert
        resultado.Should().Be(efectivo);
        seAjusto.Should().Be(ajustado);
    }

    [Fact]
    public void Proxima_ConLasProgramadasDesactivadas_NoHayNinguna()
    {
        // Arrange
        ConfiguracionCorreo config = new() { SesionesProgramadas = false };

        // Act
        DateTimeOffset? proxima = PlanificadorSesiones.Proxima(config, DateTimeOffset.UtcNow);
        bool toca = PlanificadorSesiones.Toca(config, DateTimeOffset.UtcNow.AddDays(-9), DateTimeOffset.UtcNow);

        // Assert
        proxima.Should().BeNull();
        toca.Should().BeFalse();
    }

    [Fact]
    public void Toca_CuandoPasaElIntervaloDesdeLaUltimaSesion()
    {
        // Arrange
        ConfiguracionCorreo config = new() { SesionesProgramadas = true, IntervaloProgramadoMinutos = 30 };
        DateTimeOffset ultima = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        // Act
        bool antes = PlanificadorSesiones.Toca(config, ultima, ultima.AddMinutes(29));
        bool despues = PlanificadorSesiones.Toca(config, ultima, ultima.AddMinutes(30));

        // Assert
        antes.Should().BeFalse();
        despues.Should().BeTrue();
    }

    [Fact]
    public void Proxima_ConIntervaloMenorQueElMinimo_AplicaElMinimo()
    {
        // Arrange
        ConfiguracionCorreo config = new() { SesionesProgramadas = true, IntervaloProgramadoMinutos = 2 };
        DateTimeOffset ultima = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        // Act
        DateTimeOffset? proxima = PlanificadorSesiones.Proxima(config, ultima);

        // Assert
        proxima.Should().Be(ultima.AddMinutes(15));
    }

    [Fact]
    public void InformeDiagnostico_NoContieneContrasenasHuellasNiCuerpos()
    {
        // Arrange
        ConfiguracionCorreo config = new() { Indicativo = "EA4ABC", RutaPasarela = @"C:\secreto\carpeta\pat.exe", HuellaConfirmada = "HUELLA-QUE-NO-DEBE-SALIR" };
        List<SesionCorreo> sesiones =
        [
            new SesionCorreo { Inicio = DateTimeOffset.UtcNow.AddMinutes(-5), Fin = DateTimeOffset.UtcNow, Transporte = TransporteCorreo.Internet, Causa = "credenciales_rechazadas", Resultado = ResultadoSesionCorreo.Fallida, Resumen = "detalle libre" }
        ];

        // Act
        string informe = InformeDiagnosticoCorreo.Crear(config, sesiones, "1.0", DateTimeOffset.UtcNow);

        // Assert
        informe.Should().Contain("EA4ABC").And.Contain("credenciales_rechazadas").And.Contain("pat.exe");
        informe.Should().NotContain("HUELLA-QUE-NO-DEBE-SALIR");
        informe.Should().NotContain(@"C:\secreto");
        informe.Should().NotContain("detalle libre");
        informe.Should().NotContain("secure_login_password");
    }

    [Fact]
    public void ConfiguracionCorreo_ValoresPorDefecto_SonLosDelPrp()
    {
        // Act
        ConfiguracionCorreo config = new();

        // Assert
        config.CifrarBuzon.Should().BeTrue();
        config.IncluirBuzonEnBackup.Should().BeFalse();
        config.SesionesProgramadas.Should().BeFalse();
        config.ModoDemostracion.Should().BeFalse();
        config.AvisoLegalAceptado.Should().BeFalse();
        config.UmbralAvisoBytes.Should().Be(10 * 1024);
        config.TamanoMaximoBytes.Should().Be(120 * 1024);
        config.TiempoMaximoSesionMinutos.Should().Be(30);
        config.AutoguardadoSegundos.Should().Be(5);
    }

    [Theory]
    [InlineData("EA4ABC", true)]
    [InlineData("ea4abc-10", true)]
    [InlineData("usuario@ejemplo.org", true)]
    [InlineData("SMTP:usuario@ejemplo.org", true)]
    [InlineData("", false)]
    [InlineData("a b", false)]
    [InlineData("EA4ABC;EA4DEF", false)]
    [InlineData("EA4ABC-123", false)]
    public void EsDireccionValida_DistingueIndicativosYCorreos(string direccion, bool esperado)
    {
        // Act
        bool valida = ServicioBuzon.EsDireccionValida(direccion);

        // Assert
        valida.Should().Be(esperado);
    }
}
