using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Compartido.Procesos;
using RadioAficionado.Infraestructura.Correo;

namespace RadioAficionado.Infraestructura.Tests.Correo;

/// <summary>El ejecutor de procesos externos (Pat, ARDOP...) ata cada proceso hijo al objeto de trabajo para que muera con el Servicio.</summary>
public sealed class EjecutorProcesoObjetoTrabajoTests
{
    private sealed class TrabajoFalso : IObjetoTrabajoProcesos
    {
        public List<int> Asignados { get; } = [];

        public bool Disponible => true;

        public bool Asignar(Process proceso)
        {
            Asignados.Add(proceso.Id);
            return true;
        }
    }

    private static SolicitudProceso Dormir(TimeSpan maximo) =>
        OperatingSystem.IsWindows()
            ? new SolicitudProceso("ping", ["-n", "60", "127.0.0.1"], Path.GetTempPath(), maximo)
            : new SolicitudProceso("sleep", ["60"], Path.GetTempPath(), maximo);

    [Fact]
    public async Task Ejecutar_AtaElProcesoHijoAlObjetoDeTrabajo()
    {
        // Arrange
        TrabajoFalso trabajo = new();
        using EjecutorProcesoExterno ejecutor = new(null, trabajo);
        int pid = 0;

        // Act
        ResultadoProceso resultado = await ejecutor.EjecutarAsync(Dormir(TimeSpan.FromMilliseconds(600)), null, p => pid = p, CancellationToken.None);

        // Assert
        resultado.TiempoAgotado.Should().BeTrue();
        trabajo.Asignados.Should().ContainSingle().Which.Should().Be(pid);
    }
}
