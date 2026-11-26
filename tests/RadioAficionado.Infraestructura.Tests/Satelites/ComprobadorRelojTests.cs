using System.Net.Sockets;
using FluentAssertions;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Reloj;

namespace RadioAficionado.Infraestructura.Tests.Satelites;

/// <summary>Comprobador de hora SNTP: calculo del desfase, validacion de la respuesta y degradacion sin conexion.</summary>
public sealed class ComprobadorRelojTests
{
    private static readonly DateTime _epocaNtp = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _servidor = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);

    private static byte[] Respuesta(DateTime t2, DateTime t3, byte modo = 4, byte estrato = 2, byte alarma = 0)
    {
        byte[] p = new byte[48];
        p[0] = (byte)((alarma << 6) | (4 << 3) | modo);
        p[1] = estrato;
        Escribir(p, 32, t2);
        Escribir(p, 40, t3);
        return p;
    }

    private static void Escribir(byte[] destino, int pos, DateTime f)
    {
        double s = (f - _epocaNtp).TotalSeconds;
        uint e = (uint)s;
        uint fr = (uint)((s - e) * 4294967296.0);
        for (int i = 0; i < 4; i++)
        {
            destino[pos + i] = (byte)(e >> (24 - 8 * i));
            destino[pos + 4 + i] = (byte)(fr >> (24 - 8 * i));
        }
    }

    [Fact]
    public void CalcularDesfase_ConElRelojLocalAdelantado5Segundos_DevuelveMasCinco()
    {
        // Arrange
        DateTime local = _servidor.AddSeconds(5);

        // Act
        TimeSpan desfase = ComprobadorRelojSistema.CalcularDesfase(Respuesta(_servidor, _servidor), local, local);

        // Assert
        desfase.TotalSeconds.Should().BeApproximately(5.0, 0.001);
    }

    [Fact]
    public void CalcularDesfase_ConLatenciaSimetrica_LaCompensa()
    {
        // Arrange: red de 200 ms ida y vuelta; el reloj local va 1 s retrasado
        DateTime t1 = _servidor.AddSeconds(-1).AddMilliseconds(-100);
        DateTime t4 = _servidor.AddSeconds(-1).AddMilliseconds(100);

        // Act
        TimeSpan desfase = ComprobadorRelojSistema.CalcularDesfase(Respuesta(_servidor, _servidor), t1, t4);

        // Assert
        desfase.TotalSeconds.Should().BeApproximately(-1.0, 0.001);
    }

    [Theory]
    [InlineData(3, 2, 0)]
    [InlineData(4, 0, 0)]
    [InlineData(4, 2, 3)]
    public void CalcularDesfase_ConRespuestaInvalida_Lanza(byte modo, byte estrato, byte alarma)
    {
        // Act
        Action accion = () => ComprobadorRelojSistema.CalcularDesfase(Respuesta(_servidor, _servidor, modo, estrato, alarma), _servidor, _servidor);

        // Assert
        accion.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void CalcularDesfase_ConRespuestaCorta_Lanza()
    {
        // Act
        Action accion = () => ComprobadorRelojSistema.CalcularDesfase(new byte[10], _servidor, _servidor);

        // Assert
        accion.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void CrearPeticion_Es_UnPaqueteSntpDeModoCliente()
    {
        // Act
        byte[] p = ComprobadorRelojSistema.CrearPeticion(_servidor);

        // Assert
        p.Should().HaveCount(48);
        (p[0] & 0x07).Should().Be(3);
        ((p[0] >> 3) & 0x07).Should().Be(4);
    }

    [Fact]
    public async Task Comprobar_SinServidorConfigurado_QuedaDesactivadoSinRed()
    {
        // Arrange
        FalsoSntp red = new(() => throw new InvalidOperationException("no deberia llamarse"));
        ComprobadorRelojSistema c = new(() => string.Empty, new RelojDePrueba(_servidor), red);

        // Act
        ResultadoReloj r = await c.ComprobarAsync();

        // Assert
        r.Disponible.Should().BeFalse();
        r.Error.Should().Be("desactivado");
        red.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Comprobar_SinConexion_NoLanzaYDevuelveNoDisponible()
    {
        // Arrange
        FalsoSntp red = new(() => throw new SocketException());
        ComprobadorRelojSistema c = new(() => "hora.ejemplo.invalid", new RelojDePrueba(_servidor), red);

        // Act
        ResultadoReloj r = await c.ComprobarAsync();

        // Assert
        r.Disponible.Should().BeFalse();
        r.Error.Should().Be("sin_respuesta");
    }

    [Fact]
    public async Task Comprobar_ConRespuestaValida_DevuelveElDesfase()
    {
        // Arrange
        RelojDePrueba reloj = new(_servidor.AddSeconds(3));
        FalsoSntp red = new(() => Respuesta(_servidor, _servidor));
        ComprobadorRelojSistema c = new(() => "hora.ejemplo.invalid", reloj, red);

        // Act
        ResultadoReloj r = await c.ComprobarAsync();

        // Assert
        r.Disponible.Should().BeTrue();
        r.Desfase!.Value.TotalSeconds.Should().BeApproximately(3.0, 0.01);
        r.Servidor.Should().Be("hora.ejemplo.invalid");
    }

    private sealed class FalsoSntp : IClienteSntp
    {
        private readonly Func<byte[]> _respuesta;

        public FalsoSntp(Func<byte[]> respuesta)
        {
            _respuesta = respuesta;
        }

        public int Llamadas { get; private set; }

        public Task<byte[]> ConsultarAsync(string servidor, TimeSpan tiempoMaximo, byte[] peticion, CancellationToken ct)
        {
            Llamadas++;
            return Task.FromResult(_respuesta());
        }
    }
}
