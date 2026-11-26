using System.IO.Compression;
using System.Text;
using FluentAssertions;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

public sealed class GestorExtensionesTests : PlataformaBase
{
    private readonly RegistroAuditoriaConfig _auditoria;
    private readonly AlmacenCredencialesLocales _credenciales;
    private readonly GestorExtensiones _gestor;

    public GestorExtensionesTests()
    {
        _auditoria = new RegistroAuditoriaConfig(Datos);
        _credenciales = new AlmacenCredencialesLocales(Datos);
        _gestor = new GestorExtensiones(Datos, _credenciales, _auditoria);
    }

    private string Origen(string id, string tipo, string permisos, string extra = "")
    {
        string carpeta = Path.Combine(Raiz, "origen-" + id);
        Directory.CreateDirectory(carpeta);
        File.WriteAllText(Path.Combine(carpeta, "tema.json"), "{\"nombre\":\"x\"}");
        File.WriteAllText(Path.Combine(carpeta, "programa.exe"), "no se ejecuta");
        string contenido = tipo == "datos"
            ? "\"contribuciones\":[{\"tipo\":\"tema\",\"fichero\":\"tema.json\"}]"
            : "\"comando\":\"programa.exe\"";
        File.WriteAllText(
            Path.Combine(carpeta, "extension.json"),
            "{\"id\":\"" + id + "\",\"nombre\":\"Prueba\",\"version\":\"1.0.0\",\"tipo\":\"" + tipo + "\",\"permisos\":[" + permisos + "]," + contenido + extra + "}");
        return carpeta;
    }

    [Fact]
    public async Task Instalar_ExtensionDeDatos_QuedaListadaConLosPermisosConcedidos()
    {
        string origen = Origen("tema-extra", "datos", "\"lectura\"");

        ResultadoExtension r = await _gestor.InstalarAsync(origen, ["lectura"]);

        r.Exito.Should().BeTrue();
        r.CredencialNueva.Should().BeNull("una extension de datos no necesita credencial");
        ExtensionInstalada e = _gestor.Listar().Single();
        e.Manifiesto.Id.Should().Be("tema-extra");
        e.PermisosConcedidos.Should().Equal("lectura");
        File.Exists(Path.Combine(Datos, "extensiones", "tema-extra", "tema.json")).Should().BeTrue();
    }

    [Fact]
    public void Examinar_MuestraLosPermisosQuePideSinInstalar()
    {
        string origen = Origen("pide-control", "proceso", "\"lectura\",\"control\"");

        ResultadoExtension r = _gestor.Examinar(origen);

        r.Exito.Should().BeTrue();
        r.Manifiesto!.Permisos.Should().Contain("control");
        _gestor.Listar().Should().BeEmpty();
    }

    [Fact]
    public async Task Instalar_ExtensionDeProceso_CreaUnaCredencialConSoloLosPermisosConcedidos()
    {
        string origen = Origen("proceso-ext", "proceso", "\"lectura\",\"control\"");

        ResultadoExtension r = await _gestor.InstalarAsync(origen, ["lectura"]);

        r.CredencialNueva.Should().NotBeNullOrEmpty();
        _credenciales.Validar(r.CredencialNueva, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Valida);
        _credenciales.Validar(r.CredencialNueva, PermisosLocales.Control).Should().Be(EstadoCredencial.SinPermiso);
    }

    [Fact]
    public async Task Instalar_ConPermisoQueElManifiestoNoPide_SeRechaza()
    {
        string origen = Origen("solo-lectura", "datos", "\"lectura\"");

        ResultadoExtension r = await _gestor.InstalarAsync(origen, ["lectura", "config"]);

        r.Exito.Should().BeFalse();
        r.Errores.Should().Contain(e => e.Codigo == "permiso_no_pedido:config");
        _gestor.Listar().Should().BeEmpty();
    }

    [Theory]
    [InlineData("\"permisos\":[\"root\"]")]
    public async Task Instalar_ConManifiestoInvalido_NoInstalaYExplicaElMotivo(string _)
    {
        string origen = Origen("mala", "datos", "\"root\"");

        ResultadoExtension r = await _gestor.InstalarAsync(origen, []);

        r.Exito.Should().BeFalse();
        r.Errores.Should().Contain(e => e.Codigo == "permiso_desconocido:root");
        _gestor.Listar().Should().BeEmpty();
    }

    [Fact]
    public async Task Instalar_SinManifiesto_Rechaza()
    {
        string vacia = Path.Combine(Raiz, "vacia");
        Directory.CreateDirectory(vacia);

        ResultadoExtension r = await _gestor.InstalarAsync(vacia, []);

        r.Exito.Should().BeFalse();
        r.Errores.Should().Contain(e => e.Codigo == "manifiesto_no_encontrado");
    }

    [Fact]
    public async Task Instalar_ConContribucionQueApuntaAUnFicheroInexistente_Rechaza()
    {
        string origen = Origen("falta-fichero", "datos", "\"lectura\"");
        File.Delete(Path.Combine(origen, "tema.json"));

        ResultadoExtension r = await _gestor.InstalarAsync(origen, []);

        r.Exito.Should().BeFalse();
        r.Errores.Should().Contain(e => e.Codigo.StartsWith("fichero_no_existe", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Desinstalar_RetiraDatosCredencialesYPermisos()
    {
        string origen = Origen("para-borrar", "proceso", "\"lectura\"");
        ResultadoExtension instalada = await _gestor.InstalarAsync(origen, ["lectura"]);

        bool borrada = await _gestor.DesinstalarAsync("para-borrar");

        borrada.Should().BeTrue();
        _gestor.Listar().Should().BeEmpty();
        Directory.Exists(Path.Combine(Datos, "extensiones", "para-borrar")).Should().BeFalse();
        _credenciales.Validar(instalada.CredencialNueva, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Invalida);
        File.ReadAllText(Path.Combine(Datos, GestorExtensiones.NombreEstado)).Should().NotContain("para-borrar");
    }

    [Theory]
    [InlineData("../fuera")]
    [InlineData("a/b")]
    [InlineData("")]
    public async Task Desinstalar_ConIdQueEscapaDeLaCarpeta_NoHaceNada(string id)
    {
        (await _gestor.DesinstalarAsync(id)).Should().BeFalse();
    }

    [Fact]
    public async Task Comprobar_SinPermiso_RechazaYLoRegistra()
    {
        string origen = Origen("sin-permisos", "datos", "\"lectura\",\"config\"");
        await _gestor.InstalarAsync(origen, ["lectura"]);

        bool conLectura = _gestor.Comprobar("sin-permisos", "lectura", "leer ajustes");
        bool conConfig = _gestor.Comprobar("sin-permisos", "config", "cambiar ajustes");
        await Task.Delay(100);

        conLectura.Should().BeTrue();
        conConfig.Should().BeFalse();
        (await _auditoria.UltimasAsync(20)).Should().Contain(e => e.Tipo == "permiso" && e.Detalle.Contains("Rechazado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ActualizarPermisos_RevocaLaCredencialAnteriorYCreaOtra()
    {
        string origen = Origen("cambia-permisos", "proceso", "\"lectura\",\"escritura-log\"");
        ResultadoExtension inicial = await _gestor.InstalarAsync(origen, ["lectura", "escritura-log"]);

        ResultadoExtension? cambio = await _gestor.ActualizarPermisosAsync("cambia-permisos", ["lectura"]);

        cambio!.Exito.Should().BeTrue();
        _credenciales.Validar(inicial.CredencialNueva, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Invalida);
        _credenciales.Validar(cambio.CredencialNueva, PermisosLocales.EscrituraLog).Should().Be(EstadoCredencial.SinPermiso);
        _gestor.Listar().Single().PermisosConcedidos.Should().Equal("lectura");
    }

    [Fact]
    public async Task ActualizarPermisos_ConExtensionInexistente_DevuelveNulo()
    {
        (await _gestor.ActualizarPermisosAsync("no-existe", ["lectura"])).Should().BeNull();
    }

    [Fact]
    public async Task Listar_UnaExtensionImportadaSinEstadoNoTienePermisos()
    {
        string origen = Origen("importada", "proceso", "\"control\"");
        string destino = Path.Combine(Datos, "extensiones", "importada");
        Directory.CreateDirectory(destino);
        foreach (string f in Directory.GetFiles(origen))
        {
            File.Copy(f, Path.Combine(destino, Path.GetFileName(f)));
        }

        _gestor.Listar().Single().PermisosConcedidos.Should().BeEmpty();
        await Task.CompletedTask;
    }
}

public sealed class ServicioDiagnosticoTests : PlataformaBase
{
    private const string SecretoWebhook = "SecretoDeWebhookMuyPrivado123";

    public ServicioDiagnosticoTests()
    {
        Directory.CreateDirectory(Path.Combine(Raiz, "logs"));
    }

    private ServicioDiagnostico Crear(out AlmacenCredencialesLocales credenciales)
    {
        credenciales = new AlmacenCredencialesLocales(Datos);
        string logs = Path.Combine(Raiz, "logs");
        Directory.CreateDirectory(logs);
        return new ServicioDiagnostico(Datos, logs, () => [SecretoWebhook], credenciales, new RegistroAuditoriaConfig(Datos), nombre => nombre == "rigctld");
    }

    private static string TextoDelZip(byte[] zip)
    {
        using MemoryStream m = new(zip);
        using ZipArchive a = new(m);
        StringBuilder sb = new();
        foreach (ZipArchiveEntry e in a.Entries)
        {
            sb.AppendLine("== " + e.FullName);
            using StreamReader r = new(e.Open());
            sb.AppendLine(r.ReadToEnd());
        }

        return sb.ToString();
    }

    [Fact]
    public async Task Crear_ConSecretosSembradosEnConfiguracionYRegistros_NoLosContiene()
    {
        Escribir("configuracion.json", "{\"Estacion\":{\"Indicativo\":\"EA4ABC\"},\"Qrz\":{\"Password\":\"claveQrzPrivada\"},\"Correo\":{\"ContrasenaWinlink\":\"winlinkPrivada\"}}");
        Escribir(ServicioAjustesPlataforma.NombreFichero, "{\"Actualizaciones\":{\"ClavePublica\":\"abcdef\",\"Url\":\"https://u:p4ssw0rdUrl@host.test/x\"}}");
        File.WriteAllText(Path.Combine(Raiz, "logs", "app.log"), "10:00 Conectando token=tok_secreto_log\n10:01 fichero C:\\Users\\felipe.costales\\AppData\\x.json\n10:02 firmando con " + SecretoWebhook + "\n");
        ServicioDiagnostico d = Crear(out AlmacenCredencialesLocales creds);
        CredencialCreada cred = await creds.CrearAsync("Script", [PermisosLocales.Config]);

        string contenido = TextoDelZip(await d.CrearAsync());

        contenido.Should().NotContain("claveQrzPrivada").And.NotContain("winlinkPrivada").And.NotContain("tok_secreto_log")
            .And.NotContain("p4ssw0rdUrl").And.NotContain(SecretoWebhook).And.NotContain("felipe.costales")
            .And.NotContain(cred.Valor).And.NotContain(cred.Credencial.Prefijo + "_");
        contenido.Should().Contain("EA4ABC").And.Contain(SaneadorDiagnostico.MarcadorUsuario);
    }

    [Fact]
    public async Task Previsualizar_ListaContenidosYCuentaLoOcultado()
    {
        Escribir("configuracion.json", "{\"Qrz\":{\"Password\":\"claveQrzPrivada\"}}");
        ServicioDiagnostico d = Crear(out _);

        VistaPreviaDiagnostico vista = await d.PrevisualizarAsync();

        vista.Elementos.Should().Contain(e => e.Nombre == "configuracion/configuracion.json" && e.Ocultados >= 1);
        vista.Avisos.Should().Contain("excluido:bases_de_datos");
    }

    [Fact]
    public async Task Crear_NoIncluyeBasesDeDatosNiFicherosDeClave()
    {
        Escribir("radio.db", "contenido-sqlite");
        Escribir("clave-local.bin", "clave-binaria");
        Escribir("credenciales.dat", "credenciales-cifradas");
        ServicioDiagnostico d = Crear(out _);

        string contenido = TextoDelZip(await d.CrearAsync());

        contenido.Should().NotContain("contenido-sqlite").And.NotContain("clave-binaria").And.NotContain("credenciales-cifradas");
    }

    [Fact]
    public async Task ComprobarSalud_DetectaHerramientasYEscritura()
    {
        ServicioDiagnostico d = Crear(out _);

        IReadOnlyList<ComprobacionSalud> salud = await d.ComprobarSaludAsync();

        salud.Single(s => s.Id == "herramienta:rigctld").Estado.Should().Be("ok");
        salud.Single(s => s.Id == "herramienta:direwolf").Estado.Should().Be("aviso");
        salud.Single(s => s.Id == "carpeta_datos").Estado.Should().Be("ok");
        salud.Should().Contain(s => s.Id == "disco");
    }

    [Fact]
    public async Task Crear_SanearRegistrosGrandes_SoloTomaElFinal()
    {
        File.WriteAllText(Path.Combine(Raiz, "logs", "grande.log"), new string('x', 300 * 1024) + "\nFINAL\n");
        ServicioDiagnostico d = Crear(out _);

        VistaPreviaDiagnostico vista = await d.PrevisualizarAsync();

        vista.Elementos.Single(e => e.Nombre == "registros/grande.log").Tamano.Should().BeLessThan(300 * 1024);
    }
}
