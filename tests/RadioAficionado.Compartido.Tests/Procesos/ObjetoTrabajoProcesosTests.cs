using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Compartido.Procesos;

namespace RadioAficionado.Compartido.Tests.Procesos;

/// <summary>Objeto de trabajo que mata los procesos hijo con el padre: logica con doble y una prueba real solo en Windows.</summary>
[Collection("RaizDatos")]
public sealed class ObjetoTrabajoProcesosTests
{
    private sealed class ApiFalsa : IApiObjetoTrabajo
    {
        public bool Soportado { get; init; } = true;

        public IntPtr Identificador { get; init; } = new(1234);

        public bool AsignarDevuelve { get; init; } = true;

        public bool CrearLanza { get; init; }

        public int Creados { get; private set; }

        public int Asignados { get; private set; }

        public int Cerrados { get; private set; }

        public IntPtr CrearConMatarAlCerrar()
        {
            Creados++;
            if (CrearLanza)
            {
                throw new DllNotFoundException("kernel32");
            }

            return Identificador;
        }

        public bool Asignar(IntPtr trabajo, Process proceso)
        {
            Asignados++;
            return AsignarDevuelve;
        }

        public void Cerrar(IntPtr trabajo) => Cerrados++;
    }

    private static Process ProcesoLargo()
    {
        ProcessStartInfo info = OperatingSystem.IsWindows()
            ? new("ping") { ArgumentList = { "-n", "60", "127.0.0.1" } }
            : new("sleep") { ArgumentList = { "60" } };
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardOutput = true;
        return Process.Start(info)!;
    }

    [Fact]
    public void Asignar_ConPlataformaSoportada_CreaElTrabajoUnaVezYAtaElProceso()
    {
        // Arrange
        ApiFalsa api = new();
        using ObjetoTrabajoProcesos trabajo = new(api);
        using Process p = Process.GetCurrentProcess();

        // Act
        bool a = trabajo.Asignar(p);
        bool b = trabajo.Asignar(p);

        // Assert
        a.Should().BeTrue();
        b.Should().BeTrue();
        api.Creados.Should().Be(1);
        api.Asignados.Should().Be(2);
        trabajo.Disponible.Should().BeTrue();
    }

    [Fact]
    public void Asignar_SinSoporteDePlataforma_DevuelveFalsoSinLanzarNiCrear()
    {
        // Arrange
        ApiFalsa api = new() { Soportado = false };
        using ObjetoTrabajoProcesos trabajo = new(api);
        using Process p = Process.GetCurrentProcess();

        // Act
        bool resultado = trabajo.Asignar(p);

        // Assert
        resultado.Should().BeFalse();
        trabajo.Disponible.Should().BeFalse();
        api.Creados.Should().Be(0);
        api.Asignados.Should().Be(0);
    }

    [Fact]
    public void Asignar_SiLaCreacionFalla_DegradaSinExcepcionYNoReintenta()
    {
        // Arrange
        ApiFalsa api = new() { CrearLanza = true };
        using ObjetoTrabajoProcesos trabajo = new(api);
        using Process p = Process.GetCurrentProcess();

        // Act
        bool primero = trabajo.Asignar(p);
        bool segundo = trabajo.Asignar(p);

        // Assert
        primero.Should().BeFalse();
        segundo.Should().BeFalse();
        api.Creados.Should().Be(1);
    }

    [Fact]
    public void Asignar_ConProcesoNulo_DevuelveFalso()
    {
        // Arrange
        using ObjetoTrabajoProcesos trabajo = new(new ApiFalsa());

        // Act
        bool resultado = trabajo.Asignar(null!);

        // Assert
        resultado.Should().BeFalse();
    }

    [Fact]
    public void Dispose_CierraElTrabajoUnaSolaVezYYaNoAsigna()
    {
        // Arrange
        ApiFalsa api = new();
        ObjetoTrabajoProcesos trabajo = new(api);
        using Process p = Process.GetCurrentProcess();
        trabajo.Asignar(p);

        // Act
        trabajo.Dispose();
        trabajo.Dispose();
        bool trasCerrar = trabajo.Asignar(p);

        // Assert
        api.Cerrados.Should().Be(1);
        trasCerrar.Should().BeFalse();
    }

    [Fact]
    public void Constructor_ConApiNula_Lanza()
    {
        // Arrange / Act
        Action accion = () => _ = new ObjetoTrabajoProcesos(null!);

        // Assert
        accion.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Compartido_EsUnaUnicaInstancia()
    {
        // Arrange / Act / Assert
        ObjetoTrabajoProcesos.Compartido.Should().BeSameAs(ObjetoTrabajoProcesos.Compartido);
    }

    [Fact]
    public async Task Real_AlCerrarElObjetoDeTrabajo_MuereElProcesoHijo()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        ObjetoTrabajoProcesos trabajo = new();
        using Process hijo = ProcesoLargo();

        try
        {
            // Act
            bool atado = trabajo.Asignar(hijo);
            hijo.HasExited.Should().BeFalse();
            trabajo.Dispose();
            bool salio = hijo.WaitForExit(5000);

            // Assert
            atado.Should().BeTrue();
            salio.Should().BeTrue("KILL_ON_JOB_CLOSE debe terminar el proceso al cerrar el objeto de trabajo");
        }
        finally
        {
            if (!hijo.HasExited)
            {
                hijo.Kill(entireProcessTree: true);
            }

            await Task.CompletedTask;
        }
    }

    [Fact]
    public void Real_EnLinuxOMac_NoEstaDisponibleYNoLanza()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using ObjetoTrabajoProcesos trabajo = new();
        using Process p = Process.GetCurrentProcess();

        // Act
        bool resultado = trabajo.Asignar(p);

        // Assert
        resultado.Should().BeFalse();
        trabajo.Disponible.Should().BeFalse();
    }
}

/// <summary>Pruebas de la raiz de datos redirigible (estado estatico: se serializan).</summary>
[Collection("RaizDatos")]
public sealed class RaizDatosTests
{
    [Fact]
    public void Obtener_SinRedireccion_EsAppDataRadioAficionado()
    {
        // Arrange
        RaizDatos.Establecer(null);

        // Act
        string raiz = RaizDatos.Obtener();

        // Assert
        raiz.Should().EndWith("RadioAficionado");
    }

    [Fact]
    public void Establecer_RedirigeYSeRestauraConNulo()
    {
        // Arrange
        string destino = Path.Combine(Path.GetTempPath(), "ra-raiz-datos");

        try
        {
            // Act
            RaizDatos.Establecer(destino);
            string redirigida = RaizDatos.Obtener();
            RaizDatos.Establecer("  ");
            string restaurada = RaizDatos.Obtener();

            // Assert
            redirigida.Should().Be(Path.GetFullPath(destino));
            restaurada.Should().EndWith("RadioAficionado");
        }
        finally
        {
            RaizDatos.Establecer(null);
        }
    }
}
