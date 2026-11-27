using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Web.Servicios.Admin;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Tests.Movil;

namespace RadioAficionado.Web.Tests.Admin;

/// <summary>Pruebas unitarias de validacion, almacen cifrado, opciones efectivas y registro del panel.</summary>
public sealed class PanelAdminUnitariosTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-admin-u-" + Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private AlmacenAjustesCorreo CrearAlmacen(IDataProtectionProvider? proveedor = null)
    {
        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Sitio:RutaAjustes"] = _carpeta }).Build();
        return new AlmacenAjustesCorreo(proveedor ?? new EphemeralDataProtectionProvider(), configuracion, new EntornoFalso(), NullLogger<AlmacenAjustesCorreo>.Instance);
    }

    [Theory]
    [InlineData("smtp.ejemplo.org", 587, "a@ejemplo.org", true)]
    [InlineData("10.0.0.5", 25, "a@ejemplo.org", true)]
    [InlineData("", 587, "a@ejemplo.org", false)]
    [InlineData("host con espacio", 587, "a@ejemplo.org", false)]
    [InlineData("smtp.ejemplo.org", 0, "a@ejemplo.org", false)]
    [InlineData("smtp.ejemplo.org", 65536, "a@ejemplo.org", false)]
    [InlineData("smtp.ejemplo.org", 587, "sin-arroba", false)]
    [InlineData("smtp.ejemplo.org", 587, "Nombre <a@ejemplo.org>", false)]
    public void Validar_CombinacionesDeHostPuertoYRemitente_DevuelveElResultadoEsperado(string host, int puerto, string remitente, bool valido)
    {
        // Arrange / Act
        IReadOnlyList<(string Campo, string Clave)> errores = ValidadorAjustesCorreo.Validar(host, puerto, null, null, remitente, "Sitio", null);

        // Assert
        (errores.Count == 0).Should().Be(valido);
    }

    [Theory]
    [InlineData("usuario\r\nBcc: x")]
    [InlineData("usuario\nx")]
    public void Validar_UsuarioConSaltoDeLinea_Rechaza(string usuario)
    {
        // Arrange / Act
        IReadOnlyList<(string Campo, string Clave)> errores = ValidadorAjustesCorreo.Validar("smtp.ejemplo.org", 587, usuario, null, "a@ejemplo.org", "Sitio", null);

        // Assert
        errores.Should().Contain(e => e.Campo == "Usuario");
    }

    [Fact]
    public void Validar_NombreRemitenteConCrLf_Rechaza()
    {
        // Arrange / Act
        IReadOnlyList<(string Campo, string Clave)> errores = ValidadorAjustesCorreo.Validar("smtp.ejemplo.org", 587, null, null, "a@ejemplo.org", "Sitio\r\nBcc: x", null);

        // Assert
        errores.Should().Contain(e => e.Campo == "NombreRemitente");
    }

    [Theory]
    [InlineData("https://ham.ejemplo.org", true)]
    [InlineData("http://localhost:5700", true)]
    [InlineData("ftp://ejemplo.org", false)]
    [InlineData("https://ejemplo.org/?a=1", false)]
    [InlineData("https://usuario:clave@ejemplo.org", false)]
    public void Validar_UrlBase_SoloHttpAbsolutaSinParametros(string url, bool valida)
    {
        // Arrange / Act
        IReadOnlyList<(string Campo, string Clave)> errores = ValidadorAjustesCorreo.Validar("smtp.ejemplo.org", 587, null, null, "a@ejemplo.org", "Sitio", url);

        // Assert
        errores.Any(e => e.Campo == "UrlBase").Should().Be(!valida);
    }

    [Fact]
    public void Almacen_GuardarYLeer_IdaYVuelta()
    {
        // Arrange
        AlmacenAjustesCorreo almacen = CrearAlmacen();

        // Act
        almacen.Guardar(new AjustesCorreoGuardados { Host = "h.ejemplo.org", Puerto = 465, Contrasena = "clave-secreta", Remitente = "a@ejemplo.org" });
        AjustesCorreoGuardados? leidos = almacen.Leer();

        // Assert
        leidos!.Contrasena.Should().Be("clave-secreta");
    }

    [Fact]
    public void Almacen_Fichero_NoContieneLaContrasenaEnClaro()
    {
        // Arrange
        AlmacenAjustesCorreo almacen = CrearAlmacen();

        // Act
        almacen.Guardar(new AjustesCorreoGuardados { Host = "h.ejemplo.org", Contrasena = "clave-secreta", Remitente = "a@ejemplo.org" });
        string contenido = File.ReadAllText(almacen.RutaFichero);

        // Assert
        contenido.Should().NotContain("clave-secreta");
    }

    [Fact]
    public void Almacen_ClavesDistintas_FicheroIlegibleDevuelveNullYLoMarca()
    {
        // Arrange
        AlmacenAjustesCorreo escritor = CrearAlmacen(new EphemeralDataProtectionProvider());
        escritor.Guardar(new AjustesCorreoGuardados { Host = "h.ejemplo.org", Remitente = "a@ejemplo.org" });
        AlmacenAjustesCorreo lector = CrearAlmacen(new EphemeralDataProtectionProvider());

        // Act
        AjustesCorreoGuardados? leidos = lector.Leer();

        // Assert
        leidos.Should().BeNull();
        lector.Ilegible.Should().BeTrue();
    }

    [Fact]
    public void Almacen_SinFichero_DevuelveNull()
    {
        // Arrange
        AlmacenAjustesCorreo almacen = CrearAlmacen();

        // Act
        AjustesCorreoGuardados? leidos = almacen.Leer();

        // Assert
        leidos.Should().BeNull();
    }

    [Fact]
    public void Proveedor_AjustesDelPanel_TienenPrioridadSobreLaConfiguracion()
    {
        // Arrange
        AlmacenAjustesCorreo almacen = CrearAlmacen();
        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Smtp:Host"] = "desde-config.org",
            ["Email:Smtp:Remitente"] = "cfg@ejemplo.org",
            ["Email:UrlBase"] = "https://config.org"
        }).Build();
        ProveedorOpcionesCorreo proveedor = new(configuracion, almacen);
        OpcionesCorreo antes = proveedor.Obtener();

        // Act
        almacen.Guardar(new AjustesCorreoGuardados { Host = "desde-panel.org", Remitente = "panel@ejemplo.org", UrlBase = "https://panel.org" });
        OpcionesCorreo despues = proveedor.Obtener();

        // Assert
        antes.Smtp.Host.Should().Be("desde-config.org");
        despues.Smtp.Host.Should().Be("desde-panel.org");
        despues.UrlBase.Should().Be("https://panel.org");
        proveedor.ProcedeDelPanel().Should().BeTrue();
    }

    [Fact]
    public void Registro_SuperadaLaCapacidad_ConservaSoloLosMasNuevos()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System);

        // Act
        for (int i = 0; i < RegistroPanelAdmin.Capacidad + 10; i++)
        {
            registro.AnotarAccion("admin", "accion " + i);
        }

        // Assert
        registro.Acciones().Should().HaveCount(RegistroPanelAdmin.Capacidad);
        registro.Acciones()[0].Detalle.Should().Be("accion " + (RegistroPanelAdmin.Capacidad + 9));
    }

    [Fact]
    public void Registro_TextoConSaltosDeLinea_SeLimpia()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System);

        // Act
        registro.AnotarDenegado("1.2.3.4", "evil\r\nINFO falso", "/Admin");

        // Assert
        registro.Denegados()[0].Detalle.Should().NotContain("\n").And.NotContain("\r");
    }

    [Fact]
    public async Task Decorador_EnvioFallido_AnotaElErrorYRelanza()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System);
        EnviadorCorreoConRegistro decorador = new(new EnviadorQueFalla(), registro);

        // Act
        Func<Task> accion = () => decorador.EnviarAsync(new MensajeCorreo("a@ejemplo.org", "Asunto", "Cuerpo"));

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
        registro.Envios()[0].Correcto.Should().BeFalse();
    }

    [Fact]
    public async Task Decorador_EnvioCorrecto_AnotaElEnvio()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System);
        EnviadorCorreoConRegistro decorador = new(new Cuenta.EnviadorCorreoCaptura(), registro);

        // Act
        await decorador.EnviarAsync(new MensajeCorreo("a@ejemplo.org", "Asunto", "Cuerpo"));

        // Assert
        registro.Envios()[0].Correcto.Should().BeTrue();
    }

    private sealed class EnviadorQueFalla : IEnviadorCorreo
    {
        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken cancelacion = default) => throw new InvalidOperationException("SMTP caido");
    }

    private sealed class EntornoFalso : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string ApplicationName { get; set; } = "Pruebas";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        public string ContentRootPath { get; set; } = Path.GetTempPath();

        public string EnvironmentName { get; set; } = "Testing";
    }
}
