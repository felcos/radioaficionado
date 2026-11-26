using FluentAssertions;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.Tests.ServiciosLinea;

/// <summary>Ritmo, tope diario, circuito, estado y puerta de salida (con reloj simulado: ninguna espera real).</summary>
public sealed class BaseServiciosExternosTests
{
    private static (LimitadorDeRitmo Limitador, RelojManualServiciosLinea Reloj, RegistroEstadoFuentes Estado) Crear(int tope = 100)
    {
        RelojManualServiciosLinea reloj = new();
        RegistroEstadoFuentes estado = new();
        return (new LimitadorDeRitmo(reloj, estado, _ => tope), reloj, estado);
    }

    [Fact]
    public void Intentar_ConDosPeticionesEnElMismoSegundo_LaSegundaEspera()
    {
        // Arrange
        (LimitadorDeRitmo l, _, _) = Crear();

        // Act
        ResultadoLimite primera = l.Intentar(FuenteServicioLinea.Qrz);
        ResultadoLimite segunda = l.Intentar(FuenteServicioLinea.Qrz);

        // Assert
        primera.Decision.Should().Be(DecisionLimite.Permitido);
        segunda.Decision.Should().Be(DecisionLimite.Esperar);
        segunda.Espera.Should().BeLessThanOrEqualTo(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Intentar_ConUnaPeticionPorSegundoDurante60Segundos_NuncaSuperaUnaPorSegundo()
    {
        // Arrange
        (LimitadorDeRitmo l, RelojManualServiciosLinea reloj, _) = Crear(10_000);
        int permitidas = 0;

        // Act: se intenta cada 100 ms durante 60 s; solo salen las que respetan 1 por segundo
        for (int i = 0; i < 600; i++)
        {
            if (l.Intentar(FuenteServicioLinea.Pota).Decision == DecisionLimite.Permitido)
            {
                permitidas++;
            }

            reloj.Avanzar(TimeSpan.FromMilliseconds(100));
        }

        // Assert
        permitidas.Should().BeLessThanOrEqualTo(60);
        permitidas.Should().BeGreaterThan(50);
    }

    [Fact]
    public void Intentar_AlLlegarAlTopeDiario_RechazaConLaHoraDeReinicio()
    {
        // Arrange
        (LimitadorDeRitmo l, RelojManualServiciosLinea reloj, _) = Crear(3);
        for (int i = 0; i < 3; i++)
        {
            l.Intentar(FuenteServicioLinea.Qrz).Decision.Should().Be(DecisionLimite.Permitido);
            reloj.Avanzar(TimeSpan.FromSeconds(2));
        }

        // Act
        ResultadoLimite r = l.Intentar(FuenteServicioLinea.Qrz);

        // Assert
        r.Decision.Should().Be(DecisionLimite.TopeDiario);
        r.ReinicioEn.Should().Be(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Intentar_AlDiaSiguiente_ElContadorSeReinicia()
    {
        // Arrange
        (LimitadorDeRitmo l, RelojManualServiciosLinea reloj, _) = Crear(1);
        l.Intentar(FuenteServicioLinea.Qrz);
        l.Intentar(FuenteServicioLinea.Qrz).Decision.Should().Be(DecisionLimite.TopeDiario);

        // Act
        reloj.Avanzar(TimeSpan.FromHours(13));

        // Assert
        l.Intentar(FuenteServicioLinea.Qrz).Decision.Should().Be(DecisionLimite.Permitido);
    }

    [Fact]
    public void Intentar_ConFuentesDistintas_LosTopesSonIndependientes()
    {
        // Arrange
        (LimitadorDeRitmo l, _, _) = Crear(1);
        l.Intentar(FuenteServicioLinea.Qrz);

        // Act
        ResultadoLimite otra = l.Intentar(FuenteServicioLinea.HamQth);

        // Assert
        otra.Decision.Should().Be(DecisionLimite.Permitido);
    }

    [Fact]
    public void RegistrarEspera_ConAvisoDelServicio_NingunaPeticionSaleAntes()
    {
        // Arrange
        (LimitadorDeRitmo l, RelojManualServiciosLinea reloj, _) = Crear();
        l.RegistrarEspera(FuenteServicioLinea.Qrz, TimeSpan.FromMinutes(5));
        reloj.Avanzar(TimeSpan.FromMinutes(4));

        // Act
        ResultadoLimite antes = l.Intentar(FuenteServicioLinea.Qrz);
        reloj.Avanzar(TimeSpan.FromMinutes(2));
        ResultadoLimite despues = l.Intentar(FuenteServicioLinea.Qrz);

        // Assert
        antes.Decision.Should().Be(DecisionLimite.Esperar);
        despues.Decision.Should().Be(DecisionLimite.Permitido);
    }

    [Fact]
    public async Task AdquirirAsync_ConEsperaMayorQueLaMaxima_RechazaSinEsperar()
    {
        // Arrange
        (LimitadorDeRitmo l, _, _) = Crear();
        l.RegistrarEspera(FuenteServicioLinea.Qrz, TimeSpan.FromMinutes(5));

        // Act
        ResultadoLimite r = await l.AdquirirAsync(FuenteServicioLinea.Qrz, TimeSpan.FromSeconds(2));

        // Assert
        r.Decision.Should().Be(DecisionLimite.Esperar);
    }

    [Fact]
    public void Circuito_ConCincoFallosSeguidos_SeAbreYSeReintentaConEsperaCreciente()
    {
        // Arrange
        RelojManualServiciosLinea reloj = new();
        InterruptorDeCircuito c = new(reloj);
        for (int i = 0; i < 4; i++)
        {
            c.RegistrarFallo(FuenteServicioLinea.Pota);
        }

        c.Permitido(FuenteServicioLinea.Pota).Should().BeTrue();

        // Act
        c.RegistrarFallo(FuenteServicioLinea.Pota);
        bool abierto = !c.Permitido(FuenteServicioLinea.Pota);
        reloj.Avanzar(TimeSpan.FromSeconds(61));
        bool prueba = c.Permitido(FuenteServicioLinea.Pota);
        c.RegistrarFallo(FuenteServicioLinea.Pota);
        reloj.Avanzar(TimeSpan.FromSeconds(61));
        bool sigueAbierto = !c.Permitido(FuenteServicioLinea.Pota);
        reloj.Avanzar(TimeSpan.FromSeconds(120));

        // Assert
        abierto.Should().BeTrue();
        prueba.Should().BeTrue();
        sigueAbierto.Should().BeTrue("la segunda apertura espera 2 minutos");
        c.Permitido(FuenteServicioLinea.Pota).Should().BeTrue();
    }

    [Fact]
    public void Circuito_ConUnExito_VuelveACerrarse()
    {
        // Arrange
        InterruptorDeCircuito c = new(new RelojManualServiciosLinea());
        for (int i = 0; i < 5; i++)
        {
            c.RegistrarFallo(FuenteServicioLinea.Sota);
        }

        // Act
        c.RegistrarExito(FuenteServicioLinea.Sota);

        // Assert
        c.Permitido(FuenteServicioLinea.Sota).Should().BeTrue();
        c.Estado(FuenteServicioLinea.Sota).FallosSeguidos.Should().Be(0);
    }

    [Fact]
    public void Circuito_ConFormatoNoReconocido_NoReintentaHastaReiniciar()
    {
        // Arrange
        RelojManualServiciosLinea reloj = new();
        InterruptorDeCircuito c = new(reloj);
        c.MarcarFormatoNoReconocido(FuenteServicioLinea.Calendario);
        reloj.Avanzar(TimeSpan.FromDays(2));

        // Assert
        c.Permitido(FuenteServicioLinea.Calendario).Should().BeFalse();
        c.Reiniciar(FuenteServicioLinea.Calendario);
        c.Permitido(FuenteServicioLinea.Calendario).Should().BeTrue();
    }

    [Fact]
    public void Estado_ConErrorConCredenciales_ElMensajeSeSaneaYNoLasContiene()
    {
        // Arrange
        RegistroEstadoFuentes e = new();

        // Act
        e.RegistrarError(FuenteServicioLinea.Qrz, DateTimeOffset.UnixEpoch, "fallo en https://x.test/?username=ea4;password=S3cretoEjemplo&k=1 con password=S3cretoEjemplo");

        // Assert
        string? mensaje = e.Instantanea(FuenteServicioLinea.Qrz, DateTimeOffset.UnixEpoch).MensajeError;
        mensaje.Should().NotContain("S3creto").And.NotContain("https");
    }

    [Theory]
    [InlineData(150, true)]
    [InlineData(119, false)]
    [InlineData(-130, true)]
    [InlineData(0, false)]
    public void Estado_ConHoraDelServidor_AvisaDeRelojDesfasadoSiSuperaDosMinutos(int segundos, bool desfasado)
    {
        // Arrange
        RegistroEstadoFuentes e = new();
        DateTimeOffset local = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

        // Act
        e.RegistrarFechaServidor(FuenteServicioLinea.Qrz, local.AddSeconds(-segundos), local);

        // Assert
        e.Instantanea(FuenteServicioLinea.Qrz, local).RelojDesfasado.Should().Be(desfasado);
    }

    [Fact]
    public void PeticionesHoy_AlCambiarElDia_VuelveACero()
    {
        // Arrange
        RegistroEstadoFuentes e = new();
        DateTimeOffset hoy = new(2026, 11, 26, 23, 59, 0, TimeSpan.Zero);
        e.SumarPeticion(FuenteServicioLinea.Pota, hoy);

        // Assert
        e.PeticionesHoy(FuenteServicioLinea.Pota, hoy).Should().Be(1);
        e.PeticionesHoy(FuenteServicioLinea.Pota, hoy.AddMinutes(2)).Should().Be(0);
    }

    [Theory]
    [InlineData(false, false, false, "servicio_no_activado")]
    [InlineData(true, true, false, "modo_sin_conexion")]
    [InlineData(true, false, true, "")]
    public void Puerta_SegunActivacionYModoSinConexion_PermiteOLaCierra(bool activa, bool sinConexion, bool permitida, string motivo)
    {
        // Arrange
        AjustesServiciosLinea c = new() { ModoSinConexion = sinConexion };
        c.Activar(FuenteServicioLinea.Pota, activa);
        PuertaDeSalida puerta = new(new ConfiguracionMemoria(c));

        // Act
        bool r = puerta.Permitida(FuenteServicioLinea.Pota, out string m);

        // Assert
        r.Should().Be(permitida);
        m.Should().Be(motivo);
    }

    [Fact]
    public void Puerta_ConModoDemoActivo_CierraLaSalida()
    {
        // Arrange
        AjustesServiciosLinea c = new();
        c.Activar(FuenteServicioLinea.Pota, true);
        Moq.Mock<RadioAficionado.Dominio.Demo.IServicioModoDemo> demo = new();
        demo.SetupGet(d => d.EsSimulado).Returns(true);
        PuertaDeSalida puerta = new(new ConfiguracionMemoria(c), demo.Object);

        // Act
        bool r = puerta.Permitida(FuenteServicioLinea.Pota, out string m);

        // Assert
        r.Should().BeFalse();
        m.Should().Be("modo_demo");
    }

    [Fact]
    public async Task Ejecutor_ConFuenteNoActivada_NoLlamaAlCliente()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        int llamadas = 0;

        // Act
        RespuestaFuente<string> r = await b.Ejecutor.EjecutarAsync(FuenteServicioLinea.Pota, _ =>
        {
            llamadas++;
            return Task.FromResult(new RespuestaFuente<string>(ResultadoFuente.Ok, "x"));
        });

        // Assert
        r.Resultado.Should().Be(ResultadoFuente.NoDisponible);
        llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Ejecutor_ConCincoFallos_PausaLaFuenteYNoVuelveALlamar()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        b.Config.Actual.Activar(FuenteServicioLinea.Pota, true);
        int llamadas = 0;

        // Act
        for (int i = 0; i < 8; i++)
        {
            await b.Ejecutor.EjecutarAsync<string>(FuenteServicioLinea.Pota, _ =>
            {
                llamadas++;
                return Task.FromResult(RespuestaFuente<string>.Sin(ResultadoFuente.SinRespuesta, "x"));
            });
            b.Reloj.Avanzar(TimeSpan.FromSeconds(2));
        }

        // Assert
        llamadas.Should().Be(5);
    }

    [Fact]
    public async Task Ejecutor_ConFormatoNoReconocido_DejaDeInsistir()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        b.Config.Actual.Activar(FuenteServicioLinea.Calendario, true);
        int llamadas = 0;
        Func<CancellationToken, Task<RespuestaFuente<string>>> accion = _ =>
        {
            llamadas++;
            return Task.FromResult(RespuestaFuente<string>.Sin(ResultadoFuente.FormatoNoReconocido, "x"));
        };

        // Act
        await b.Ejecutor.EjecutarAsync(FuenteServicioLinea.Calendario, accion);
        b.Reloj.Avanzar(TimeSpan.FromDays(1));
        RespuestaFuente<string> segunda = await b.Ejecutor.EjecutarAsync(FuenteServicioLinea.Calendario, accion);

        // Assert
        llamadas.Should().Be(1);
        segunda.Mensaje.Should().Be("formato_no_reconocido");
        b.Estado.Instantanea(FuenteServicioLinea.Calendario, b.Reloj.GetUtcNow()).FormatoNoReconocido.Should().BeTrue();
    }
}
