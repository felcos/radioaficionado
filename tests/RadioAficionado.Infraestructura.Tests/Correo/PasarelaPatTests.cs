using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Correo;

namespace RadioAficionado.Infraestructura.Tests.Correo;

/// <summary>Ejecutable falso de la pasarela: imita lo que hace Pat sobre la carpeta de sesion (mueve out a sent, deja entrada en in) sin lanzar nada real.</summary>
public sealed class EjecutorFalsoPat : IEjecutorProceso
{
    public Func<string, bool> CondicionDeEntrega { get; set; } = _ => true;

    public int CodigoSalida { get; set; }

    public bool SimularTiempoAgotado { get; set; }

    public List<string> LineasDeSalida { get; } = [];

    public List<byte[]> Entrante { get; } = [];

    public List<IReadOnlyList<string>> LlamadasArgumentos { get; } = [];

    public string? ConfiguracionDuranteLaSesion { get; private set; }

    public string? RutaConfiguracion { get; private set; }

    public string? CarpetaSesion { get; private set; }

    public Task<ResultadoProceso> EjecutarAsync(SolicitudProceso solicitud, Action<string>? alLinea, Action<int>? alIniciar, CancellationToken ct)
    {
        LlamadasArgumentos.Add(solicitud.Argumentos);
        if (solicitud.Argumentos.Count > 0 && solicitud.Argumentos[0] == "version")
        {
            return Task.FromResult(new ResultadoProceso(0, false, false, ["Pat v0.0.0-prueba"]));
        }

        alIniciar?.Invoke(Environment.ProcessId);
        int iConfig = solicitud.Argumentos.ToList().IndexOf("--config");
        int iMbox = solicitud.Argumentos.ToList().IndexOf("--mbox");
        RutaConfiguracion = solicitud.Argumentos[iConfig + 1];
        CarpetaSesion = solicitud.DirectorioTrabajo;
        ConfiguracionDuranteLaSesion = File.ReadAllText(RutaConfiguracion);
        string raiz = solicitud.Argumentos[iMbox + 1];
        string buzon = Directory.GetDirectories(raiz).Single();

        foreach (string linea in LineasDeSalida)
        {
            alLinea?.Invoke(linea);
        }

        if (SimularTiempoAgotado)
        {
            return Task.FromResult(new ResultadoProceso(-1, true, false, LineasDeSalida.ToList()));
        }

        foreach (string fichero in Directory.GetFiles(Path.Combine(buzon, "out"), "*.b2f"))
        {
            if (CondicionDeEntrega(Path.GetFileNameWithoutExtension(fichero)))
            {
                File.Move(fichero, Path.Combine(buzon, "sent", Path.GetFileName(fichero)));
            }
        }

        int n = 0;
        foreach (byte[] datos in Entrante)
        {
            File.WriteAllBytes(Path.Combine(buzon, "in", "entrada" + n++ + ".b2f"), datos);
        }

        return Task.FromResult(new ResultadoProceso(CodigoSalida, false, false, LineasDeSalida.ToList()));
    }
}

public sealed class PasarelaPatTests : IDisposable
{
    private const string Contrasena = "Clave-Muy-Secreta-77";
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-pat-" + Guid.NewGuid().ToString("N"));
    private readonly string _exe;
    private readonly EjecutorFalsoPat _ejecutor = new();
    private readonly CodecMensajeB2f _codec = new();

    public PasarelaPatTests()
    {
        Directory.CreateDirectory(_carpeta);
        _exe = Path.Combine(_carpeta, OperatingSystem.IsWindows() ? "pat.exe" : "pat");
        File.WriteAllText(_exe, "falso");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    private PasarelaPat Crear(string? ruta = null, string? huella = "AUTO") => new(
        () => ruta ?? _exe, _ejecutor, _codec, Path.Combine(_carpeta, "sesiones"), new VerificadorEjecutable(_ejecutor),
        huellaConfirmada: () => huella == "AUTO" ? HuellaDe(ruta ?? _exe) : huella);

    private static string? HuellaDe(string ruta) => File.Exists(ruta) ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(ruta))) : null;

    private SolicitudSesionPasarela Solicitud(int mensajes, TransporteCorreo transporte = TransporteCorreo.Internet, string? destino = null)
    {
        List<MensajeCorreo> salida = [];
        for (int i = 0; i < mensajes; i++)
        {
            MensajeCorreo m = BuzonDePruebas.Mensaje("OUT" + i.ToString("D9"), CarpetaCorreo.Salida, "Salida " + i);
            salida.Add(m);
        }

        return new SolicitudSesionPasarela(transporte, "ea4abc", Contrasena, salida, TimeSpan.FromMinutes(1), destino);
    }

    private byte[] Entrada(string mid)
    {
        MensajeCorreo m = BuzonDePruebas.Mensaje(mid);
        return _codec.Escribir(m);
    }

    [Fact]
    public async Task EjecutarSesion_EntregaLaColaYRecibeLoPendiente()
    {
        // Arrange
        _ejecutor.Entrante.Add(Entrada("IN0000000001"));
        _ejecutor.Entrante.Add(Entrada("IN0000000002"));

        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(Solicitud(3), null, CancellationToken.None);

        // Assert
        resultado.Causa.Should().Be(ResultadoPasarela.SinFallo);
        resultado.Entregados.Should().HaveCount(3);
        resultado.Recibidos.Select(r => r.Mid).Should().BeEquivalentTo("IN0000000001", "IN0000000002");
        resultado.BytesRecibidos.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task EjecutarSesion_LaContrasenaSoloEstaEnElFicheroDeConfiguracionDuranteLaSesion()
    {
        // Arrange
        PasarelaPat pasarela = Crear();

        // Act
        await pasarela.EjecutarSesionAsync(Solicitud(1), null, CancellationToken.None);

        // Assert
        _ejecutor.ConfiguracionDuranteLaSesion.Should().Contain(Contrasena).And.Contain("EA4ABC");
        File.Exists(_ejecutor.RutaConfiguracion!).Should().BeFalse("el fichero con credenciales se borra siempre");
        Directory.Exists(_ejecutor.CarpetaSesion!).Should().BeFalse("la carpeta de sesion se borra entera");
    }

    [Fact]
    public async Task EjecutarSesion_UnMensajeRecibidoIlegible_SeGuardaEnCuarentenaEnVezDeDestruirse()
    {
        // Arrange
        byte[] basura = System.Text.Encoding.ASCII.GetBytes("esto no es un mensaje B2F valido\r\n\r\n\u0000\u0001");
        _ejecutor.Entrante.Add(basura);
        _ejecutor.Entrante.Add(Entrada("IN0000000009"));

        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(Solicitud(0), null, CancellationToken.None);

        // Assert
        string cuarentena = Path.Combine(_carpeta, "ilegibles");
        Directory.Exists(cuarentena).Should().BeTrue();
        Directory.GetFiles(cuarentena, "*.b2f").Should().ContainSingle().Which.Should().Match(f => File.ReadAllBytes(f).SequenceEqual(basura));
        resultado.Recibidos.Select(r => r.Mid).Should().BeEquivalentTo("IN0000000009");
        resultado.Detalle.Should().Contain("cuarentena");
        Directory.Exists(_ejecutor.CarpetaSesion!).Should().BeFalse("la sesion se sigue borrando");
    }

    [Fact]
    public async Task EjecutarSesion_LaContrasenaNoVaEnLaLineaDeComandosNiEnElProgreso()
    {
        // Arrange
        _ejecutor.LineasDeSalida.Add("Login con " + Contrasena + " enviado");
        List<string> progreso = [];

        // Act
        await Crear().EjecutarSesionAsync(Solicitud(1), new Progress<string>(progreso.Add), CancellationToken.None);
        await Task.Delay(50);

        // Assert
        _ejecutor.LlamadasArgumentos.SelectMany(a => a).Should().NotContain(a => a.Contains(Contrasena, StringComparison.Ordinal));
        progreso.Should().NotContain(p => p.Contains(Contrasena, StringComparison.Ordinal));
        progreso.Should().Contain(p => p.Contains("***", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("error: authentication failed for user", CausasCorreo.CredencialesRechazadas)]
    [InlineData("dial tcp: lookup cms.winlink.org: no such host", CausasCorreo.SinConexion)]
    [InlineData("algo raro", CausasCorreo.ErrorPasarela)]
    public async Task EjecutarSesion_SalidaConError_ClasificaLaCausaYNoEntregaNada(string linea, string causaEsperada)
    {
        // Arrange
        _ejecutor.CodigoSalida = 1;
        _ejecutor.CondicionDeEntrega = _ => false;
        _ejecutor.LineasDeSalida.Add(linea);

        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(Solicitud(2), null, CancellationToken.None);

        // Assert
        resultado.Causa.Should().Be(causaEsperada);
        resultado.Entregados.Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarSesion_PacketConTncCaido_DiceTncSinRespuesta()
    {
        // Arrange
        _ejecutor.CodigoSalida = 1;
        _ejecutor.CondicionDeEntrega = _ => false;
        _ejecutor.LineasDeSalida.Add("ax25: connect to tnc failed");

        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(Solicitud(1, TransporteCorreo.Packet, "EA4XYZ-10"), null, CancellationToken.None);

        // Assert
        resultado.Causa.Should().Be(CausasCorreo.TncSinRespuesta);
        _ejecutor.LlamadasArgumentos.Last().Should().Contain("ax25:///EA4XYZ-10");
    }

    [Fact]
    public async Task EjecutarSesion_CortadaAMedias_SoloCuentaLoEntregadoYNoRepiteNada()
    {
        // Arrange
        SolicitudSesionPasarela solicitud = Solicitud(3);
        string primero = solicitud.Salida[0].Mid!;
        _ejecutor.CodigoSalida = 1;
        _ejecutor.CondicionDeEntrega = mid => mid == primero;
        _ejecutor.LineasDeSalida.Add("i/o timeout");

        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(solicitud, null, CancellationToken.None);

        // Assert
        resultado.Entregados.Should().Equal(primero);
        resultado.Causa.Should().Be(CausasCorreo.SinConexion);
    }

    [Fact]
    public async Task EjecutarSesion_TiempoAgotado_DevuelveLaCausaYBorraLaCarpeta()
    {
        // Arrange
        _ejecutor.SimularTiempoAgotado = true;

        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(Solicitud(1), null, CancellationToken.None);

        // Assert
        resultado.Causa.Should().Be(CausasCorreo.TiempoAgotado);
        resultado.Entregados.Should().BeEmpty();
        Directory.Exists(_ejecutor.CarpetaSesion!).Should().BeFalse();
    }

    [Fact]
    public async Task EjecutarSesion_RutaInexistente_PasarelaAusenteSinLanzarNada()
    {
        // Act
        ResultadoPasarela resultado = await Crear(Path.Combine(_carpeta, "no-existe", "pat.exe")).EjecutarSesionAsync(Solicitud(1), null, CancellationToken.None);

        // Assert
        resultado.Causa.Should().Be(CausasCorreo.PasarelaAusente);
        _ejecutor.LlamadasArgumentos.Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarSesion_EjecutableConOtroNombre_NoSeLanza()
    {
        // Arrange
        string otro = Path.Combine(_carpeta, "calc.exe");
        File.WriteAllText(otro, "x");

        // Act
        ResultadoPasarela resultado = await Crear(otro).EjecutarSesionAsync(Solicitud(1), null, CancellationToken.None);

        // Assert
        resultado.Causa.Should().Be(CausasCorreo.PasarelaNoEsperada);
        _ejecutor.LlamadasArgumentos.Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarSesion_DestinoConCaracteresRaros_NoSeLanza()
    {
        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(Solicitud(1, TransporteCorreo.Packet, "EA4XYZ; calc"), null, CancellationToken.None);

        // Assert
        resultado.Causa.Should().Be(CausasCorreo.ErrorPasarela);
        _ejecutor.LlamadasArgumentos.Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarSesion_MensajeRecibidoIlegible_SeOmiteYSeAvisa()
    {
        // Arrange
        _ejecutor.Entrante.Add(Entrada("IN0000000009"));
        _ejecutor.Entrante.Add([1, 2, 3]);

        // Act
        ResultadoPasarela resultado = await Crear().EjecutarSesionAsync(Solicitud(0), null, CancellationToken.None);

        // Assert
        resultado.Recibidos.Should().ContainSingle();
        resultado.Detalle.Should().Contain("1 mensaje");
    }

    [Fact]
    public void LimpiarSesionesAnteriores_BorraCarpetasYConfiguracionesQueQuedaron()
    {
        // Arrange
        string sesiones = Path.Combine(_carpeta, "sesiones");
        string vieja = Path.Combine(sesiones, "abc");
        Directory.CreateDirectory(vieja);
        string config = Path.Combine(vieja, "config.json");
        File.WriteAllText(config, "{\"secure_login_password\":\"" + Contrasena + "\"}");

        // Act
        int limpiadas = PasarelaPat.LimpiarSesionesAnteriores(sesiones);

        // Assert
        limpiadas.Should().Be(1);
        File.Exists(config).Should().BeFalse();
        Directory.Exists(vieja).Should().BeFalse();
    }

    [Fact]
    public async Task Probar_ConEjecutableValido_DevuelveLaVersion()
    {
        // Act
        (string causa, string detalle) = await Crear().ProbarAsync(CancellationToken.None);

        // Assert
        causa.Should().Be(ResultadoPasarela.SinFallo);
        detalle.Should().Contain("Pat v0.0.0-prueba");
    }

    [Fact]
    public async Task Probar_SinHuellaConfirmada_NoEjecutaNadaYDevuelveHuellaCambiada()
    {
        // Act
        (string causa, string _) = await Crear(huella: null).ProbarAsync(CancellationToken.None);

        // Assert
        causa.Should().Be(CausasCorreo.HuellaCambiada);
        _ejecutor.LlamadasArgumentos.Should().BeEmpty();
    }

    [Fact]
    public async Task Sesion_ConHuellaDistinta_SeRechazaConHuellaCambiadaYNoSeEjecuta()
    {
        // Act
        ResultadoPasarela r = await Crear(huella: new string('A', 64)).EjecutarSesionAsync(Solicitud(1), null, CancellationToken.None);

        // Assert
        r.Causa.Should().Be(CausasCorreo.HuellaCambiada);
        _ejecutor.LlamadasArgumentos.Should().BeEmpty();
    }

    [Theory]
    [InlineData("..\\..\\x")]
    [InlineData("C:\\Users\\x")]
    [InlineData("\\\\h\\s\\a")]
    [InlineData("../etc/pw")]
    [InlineData("A.B")]
    [InlineData("1234567890123")]
    public void EsMidValido_ConRutasOCaracteresPeligrosos_Rechaza(string mid)
    {
        // Act
        bool valido = CodecMensajeB2f.EsMidValido(mid);

        // Assert
        valido.Should().BeFalse();
    }

    [Fact]
    public void Leer_ConMidDeRutaUnc_LanzaFormatException()
    {
        // Arrange
        byte[] datos = System.Text.Encoding.Latin1.GetBytes("Mid: \\\\10.0.0.9\\s\r\nFrom: EA4ABC\r\nTo: EA4XYZ\r\nSubject: x\r\nBody: 1\r\n\r\nx\r\n");

        // Act
        Action accion = () => new CodecMensajeB2f().Leer(datos);

        // Assert
        accion.Should().Throw<FormatException>();
    }

    [Fact]
    public async Task Sesion_ConMidMaliciosoEnLaSalida_SeRechazaSinEjecutar()
    {
        // Arrange
        SolicitudSesionPasarela solicitud = Solicitud(1);
        solicitud.Salida[0].Mid = "\\\\10.0.0.9\\s\\a";

        // Act
        ResultadoPasarela r = await Crear().EjecutarSesionAsync(solicitud, null, CancellationToken.None);

        // Assert
        r.Causa.Should().Be(CausasCorreo.ErrorPasarela);
        _ejecutor.LlamadasArgumentos.Should().BeEmpty();
    }

    [Fact]
    public void Limpiar_QuitaLaContrasenaYAcortaLineasLargas()
    {
        // Act
        string limpia = PasarelaPat.Limpiar("pass=" + Contrasena + " " + new string('x', 1000), Contrasena);

        // Assert
        limpia.Should().NotContain(Contrasena);
        limpia.Length.Should().BeLessThanOrEqualTo(400);
    }
}

public sealed class EjecutorProcesoExternoTests
{
    private static SolicitudProceso Dormir(TimeSpan maximo)
    {
        return OperatingSystem.IsWindows()
            ? new SolicitudProceso("ping", ["-n", "60", "127.0.0.1"], Path.GetTempPath(), maximo)
            : new SolicitudProceso("sleep", ["60"], Path.GetTempPath(), maximo);
    }

    private static bool Existe(int pid)
    {
        try
        {
            using Process p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    [Fact]
    public async Task Ejecutar_ProcesoLargo_AlAgotarseElTiempoTerminaYNoQuedaHuerfano()
    {
        // Arrange
        using EjecutorProcesoExterno ejecutor = new();
        int pid = 0;

        // Act
        ResultadoProceso resultado = await ejecutor.EjecutarAsync(Dormir(TimeSpan.FromMilliseconds(700)), null, p => pid = p, CancellationToken.None);

        // Assert
        resultado.TiempoAgotado.Should().BeTrue();
        pid.Should().BeGreaterThan(0);
        await Task.Delay(300);
        Existe(pid).Should().BeFalse();
        ejecutor.ProcesosVivos.Should().Be(0);
    }

    [Fact]
    public async Task Ejecutar_Cancelado_TerminaElProceso()
    {
        // Arrange
        using EjecutorProcesoExterno ejecutor = new();
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(500));
        int pid = 0;

        // Act
        ResultadoProceso resultado = await ejecutor.EjecutarAsync(Dormir(TimeSpan.FromMinutes(1)), null, p => pid = p, cts.Token);

        // Assert
        resultado.Cancelado.Should().BeTrue();
        await Task.Delay(300);
        Existe(pid).Should().BeFalse();
    }

    [Fact]
    public async Task Dispose_ConProcesoVivo_LoTermina()
    {
        // Arrange
        EjecutorProcesoExterno ejecutor = new();
        int pid = 0;
        Task<ResultadoProceso> tarea = ejecutor.EjecutarAsync(Dormir(TimeSpan.FromMinutes(1)), null, p => pid = p, CancellationToken.None);
        await Task.Delay(600);

        // Act
        ejecutor.Dispose();
        await tarea.WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        Existe(pid).Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_CapturaLaSalidaYElCodigoDeSalida()
    {
        // Arrange
        using EjecutorProcesoExterno ejecutor = new();
        SolicitudProceso solicitud = OperatingSystem.IsWindows()
            ? new SolicitudProceso("cmd.exe", ["/c", "echo", "hola"], Path.GetTempPath(), TimeSpan.FromSeconds(20))
            : new SolicitudProceso("echo", ["hola"], Path.GetTempPath(), TimeSpan.FromSeconds(20));

        // Act
        ResultadoProceso resultado = await ejecutor.EjecutarAsync(solicitud, null, null, CancellationToken.None);

        // Assert
        resultado.CodigoSalida.Should().Be(0);
        resultado.Salida.Should().Contain("hola");
    }
}

public sealed class VerificadorEjecutableTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-verif-" + Guid.NewGuid().ToString("N"));
    private readonly EjecutorFalsoPat _ejecutor = new();

    public VerificadorEjecutableTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    [Fact]
    public async Task Verificar_RutaInexistente_NoExiste()
    {
        // Act
        ResultadoVerificacionEjecutable r = await new VerificadorEjecutable(_ejecutor).VerificarAsync(Path.Combine(_carpeta, "pat.exe"), null, false, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoEjecutable.NoExiste);
    }

    [Fact]
    public async Task Verificar_NombreDistinto_NoEsperado()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "otra.exe");
        File.WriteAllText(ruta, "x");

        // Act
        ResultadoVerificacionEjecutable r = await new VerificadorEjecutable(_ejecutor).VerificarAsync(ruta, null, false, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoEjecutable.NoEsperado);
    }

    [Fact]
    public async Task Verificar_PrimerUso_PideConfirmacionConVersionYHuella()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "pat.exe");
        File.WriteAllText(ruta, "contenido v1");

        // Act
        ResultadoVerificacionEjecutable r = await new VerificadorEjecutable(_ejecutor).VerificarAsync(ruta, null, true, CancellationToken.None);

        // Assert
        r.Estado.Should().Be(EstadoEjecutable.PrimerUso);
        r.Huella.Should().HaveLength(64);
        r.Version.Should().Contain("Pat");
    }

    [Fact]
    public async Task Verificar_HuellaIgual_Confirmado_YSiCambiaElFichero_Cambiado()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "pat.exe");
        File.WriteAllText(ruta, "contenido v1");
        VerificadorEjecutable verificador = new(_ejecutor);
        ResultadoVerificacionEjecutable primero = await verificador.VerificarAsync(ruta, null, false, CancellationToken.None);

        // Act
        ResultadoVerificacionEjecutable igual = await verificador.VerificarAsync(ruta, primero.Huella, false, CancellationToken.None);
        File.WriteAllText(ruta, "contenido v2 distinto");
        ResultadoVerificacionEjecutable cambiado = await verificador.VerificarAsync(ruta, primero.Huella, false, CancellationToken.None);

        // Assert
        igual.Estado.Should().Be(EstadoEjecutable.Confirmado);
        cambiado.Estado.Should().Be(EstadoEjecutable.Cambiado);
    }
}
