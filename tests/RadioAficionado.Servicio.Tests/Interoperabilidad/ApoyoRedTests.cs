using System.Net;
using System.Net.Sockets;
using FluentAssertions;

namespace RadioAficionado.Servicio.Tests.Interoperabilidad;

/// <summary>
/// Puertos de las pruebas: el patron "abrir el puerto 0, leer el numero y cerrarlo" daba el mismo puerto efimero a dos clases de pruebas que xUnit
/// ejecuta en paralelo (causa raiz de la prueba intermitente de los puertos). <see cref="ApoyoRed.PuertoLibre"/> no entrega nunca el mismo puerto dos veces.
/// </summary>
public sealed class ApoyoRedTests
{
    [Fact]
    public void PuertoLibre_EnLlamadasConcurrentes_NoRepiteNingunPuerto()
    {
        // Arrange
        int[] puertos = new int[400];

        // Act
        Parallel.For(0, puertos.Length, i => puertos[i] = ApoyoRed.PuertoLibre());

        // Assert
        puertos.Distinct().Should().HaveCount(puertos.Length);
        puertos.Should().OnlyContain(p => p > 1024);
    }

    [Fact]
    public void PuertoLibre_DevuelveUnPuertoLibreParaUdpYParaTcp()
    {
        // Act
        int puerto = ApoyoRed.PuertoLibre();

        // Assert
        using UdpClient udp = new(new IPEndPoint(IPAddress.Loopback, puerto));
        TcpListener tcp = new(IPAddress.Loopback, puerto);
        Action accion = () =>
        {
            tcp.Start();
            tcp.Stop();
        };
        accion.Should().NotThrow();
    }
}
