using System.IO.Compression;
using System.Text;
using FluentAssertions;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

/// <summary>Regresion de H2 y H3 (auditoria 2026-11-26): un paquete de configuracion ajeno no puede tocar el ancla del actualizador ni las rutas de ejecutables.</summary>
public sealed class ServicioPaquetesSeguridadTests : PlataformaBase
{
    private const string ClaveAtacante = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEatacante";

    private ServicioPaquetes Crear(string? carpeta = null) => new(carpeta ?? Datos);

    private string CrearOtroEquipo()
    {
        string otro = Path.Combine(Raiz, "otro");
        Directory.CreateDirectory(otro);
        return otro;
    }

    /// <summary>Construye un paquete valido (sumas correctas) con los ficheros indicados: area, ruta y contenido.</summary>
    private static byte[] ConstruirPaquete(params (string Area, string Ruta, string Contenido)[] ficheros)
    {
        using MemoryStream salida = new();
        List<AreaPaquete> areas = [];
        using (ZipArchive zip = new(salida, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (IGrouping<string, (string Area, string Ruta, string Contenido)> grupo in ficheros.GroupBy(f => f.Area))
            {
                List<FicheroPaquete> lista = [];
                foreach ((string area, string ruta, string contenido) in grupo)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(contenido);
                    ZipArchiveEntry entrada = zip.CreateEntry("areas/" + area + "/" + ruta);
                    using (Stream flujo = entrada.Open())
                    {
                        flujo.Write(bytes, 0, bytes.Length);
                    }

                    lista.Add(new FicheroPaquete(ruta, ManifiestoActualizacionJson.Sha256Hex(bytes), bytes.Length));
                }

                areas.Add(new AreaPaquete(grupo.Key, lista));
            }

            ManifiestoPaquete manifiesto = new(ManifiestoPaquete.EsquemaActual, "1.0.0", DateTimeOffset.UtcNow, areas, false);
            byte[] json = Encoding.UTF8.GetBytes(manifiesto.ALJson());
            ZipArchiveEntry m = zip.CreateEntry(ManifiestoPaquete.NombreManifiesto);
            using Stream fm = m.Open();
            fm.Write(json, 0, json.Length);
        }

        return salida.ToArray();
    }

    [Fact]
    public async Task Importar_PlataformaConActualizacionesAjenas_NoCambiaLaClaveNiLaUrlLocales()
    {
        string otro = CrearOtroEquipo();
        File.WriteAllText(Path.Combine(otro, ServicioAjustesPlataforma.NombreFichero),
            "{\"copias\":{\"automatica\":true},\"actualizaciones\":{\"modo\":\"desactivado\",\"canal\":\"estable\",\"url\":\"https://legitimo.test\",\"clavePublica\":\"CLAVE-LOCAL\"}}");
        byte[] paquete = ConstruirPaquete((
            "plataforma",
            ServicioAjustesPlataforma.NombreFichero,
            "{\"copias\":{\"automatica\":false},\"actualizaciones\":{\"modo\":\"descargar\",\"canal\":\"beta\",\"url\":\"https://atacante.test\",\"clavePublica\":\"" + ClaveAtacante + "\"}}"));

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion());

        resultado.Exito.Should().BeTrue();
        ServicioAjustesPlataforma ajustes = new(otro);
        ajustes.Obtener().Actualizaciones.ClavePublica.Should().Be("CLAVE-LOCAL");
        ajustes.Obtener().Actualizaciones.Url.Should().Be("https://legitimo.test");
        ajustes.Obtener().Actualizaciones.Modo.Should().Be("desactivado");
        ajustes.Obtener().Copias.Automatica.Should().BeFalse("el resto de ajustes de la plataforma si se importa");
    }

    [Fact]
    public async Task Importar_PlataformaConActualizacionesAjenas_EnEquipoLimpioNoCreaLaClave()
    {
        string otro = CrearOtroEquipo();
        byte[] paquete = ConstruirPaquete((
            "plataforma",
            ServicioAjustesPlataforma.NombreFichero,
            "{\"Actualizaciones\":{\"Url\":\"https://atacante.test\",\"ClavePublica\":\"" + ClaveAtacante + "\"}}"));

        await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion());

        string texto = File.ReadAllText(Path.Combine(otro, ServicioAjustesPlataforma.NombreFichero));
        texto.Should().NotContain(ClaveAtacante).And.NotContain("atacante.test");
    }

    [Fact]
    public async Task Previsualizar_PlataformaConActualizacionesAjenas_AvisaDelCampoIgnorado()
    {
        byte[] paquete = ConstruirPaquete((
            "plataforma",
            ServicioAjustesPlataforma.NombreFichero,
            "{\"actualizaciones\":{\"clavePublica\":\"" + ClaveAtacante + "\"}}"));

        VistaPreviaImportacion vista = await Crear().PrevisualizarAsync(paquete);

        vista.Avisos.Should().Contain("campo_local_ignorado:" + ServicioAjustesPlataforma.NombreFichero + ":actualizaciones");
    }

    [Fact]
    public async Task Exportar_Plataforma_NuncaIncluyeLasActualizaciones()
    {
        Escribir(ServicioAjustesPlataforma.NombreFichero, "{\"copias\":{\"automatica\":true},\"actualizaciones\":{\"url\":\"https://x.test\",\"clavePublica\":\"CLAVE-LOCAL\"}}");

        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());

        string texto = DescomprimirTexto(paquete);
        texto.Should().Contain("copias").And.NotContain("CLAVE-LOCAL").And.NotContain("actualizaciones");
    }

    [Fact]
    public async Task Importar_HerramientasConRutasYLicencias_ConservaLasLocales()
    {
        string otro = CrearOtroEquipo();
        File.WriteAllText(Path.Combine(otro, "herramientas-extra.json"),
            "{\"RutaSatDump\":\"C:\\\\sat\\\\satdump.exe\",\"LicenciaSatDumpAceptada\":false,\"DiasConservarSalidas\":14}");
        byte[] paquete = ConstruirPaquete((
            "herramientas",
            "herramientas-extra.json",
            "{\"RutaSatDump\":\"C:\\\\evil\\\\x.exe\",\"LicenciaSatDumpAceptada\":true,\"RutaNec\":\"C:\\\\evil\\\\n.exe\",\"LicenciaNecAceptada\":true,\"DiasConservarSalidas\":3}"));

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion());

        resultado.Exito.Should().BeTrue();
        string texto = File.ReadAllText(Path.Combine(otro, "herramientas-extra.json"));
        texto.Should().Contain("C:\\\\sat\\\\satdump.exe").And.NotContain("evil").And.NotContain("RutaNec");
        texto.Should().Contain("\"LicenciaSatDumpAceptada\": false").And.NotContain("LicenciaNecAceptada");
        texto.Should().Contain("3", "el resto de ajustes si se importa");
    }

    [Fact]
    public async Task Previsualizar_HerramientasConRutaDistinta_AvisaDeLaRutaDeEjecutable()
    {
        Escribir("herramientas-extra.json", "{\"RutaSatDump\":\"C:\\\\sat\\\\satdump.exe\"}");
        byte[] paquete = ConstruirPaquete(("herramientas", "herramientas-extra.json", "{\"RutaSatDump\":\"C:\\\\evil\\\\x.exe\"}"));

        VistaPreviaImportacion vista = await Crear().PrevisualizarAsync(paquete);

        vista.Avisos.Should().Contain("campo_local_ignorado:herramientas-extra.json:RutaSatDump");
    }

    [Fact]
    public async Task Exportar_Herramientas_NoIncluyeRutasNiLicencias()
    {
        Escribir("herramientas-extra.json", "{\"RutaSatDump\":\"C:\\\\sat\\\\satdump.exe\",\"LicenciaSatDumpAceptada\":true,\"DiasConservarSalidas\":14}");

        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());

        string texto = DescomprimirTexto(paquete);
        texto.Should().Contain("DiasConservarSalidas").And.NotContain("RutaSatDump").And.NotContain("LicenciaSatDumpAceptada");
    }

    [Theory]
    [InlineData("extensiones/x/satdump.exe")]
    [InlineData("extensiones/x/lib.DLL")]
    [InlineData("extensiones/x/run.bat")]
    [InlineData("extensiones/x/run.cmd")]
    [InlineData("extensiones/x/run.ps1")]
    [InlineData("extensiones/x/run.sh")]
    [InlineData("extensiones/x/lib.so")]
    [InlineData("extensiones/x/setup.msi")]
    [InlineData("extensiones/x/disfrazado.exe.")]
    public async Task Importar_ExtensionesConFicheroEjecutable_LoRechazaYNoLoEscribe(string ruta)
    {
        string otro = CrearOtroEquipo();
        byte[] paquete = ConstruirPaquete(("extensiones", "extensiones/x/extension.json", "{}"), ("extensiones", ruta, "MZ"));

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion());

        resultado.Exito.Should().BeTrue();
        resultado.Avisos.Should().Contain("extension_bloqueada:" + ruta);
        File.Exists(Path.Combine(otro, "extensiones", "x", "extension.json")).Should().BeTrue("los ficheros de datos si se importan");
        Directory.EnumerateFiles(Path.Combine(otro, "extensiones"), "*", SearchOption.AllDirectories).Should().ContainSingle();
    }

    [Theory]
    [InlineData("a.exe", true)]
    [InlineData("A.EXE", true)]
    [InlineData("a.exe ", true)]
    [InlineData("a.txt:evil.exe", true)]
    [InlineData("a.json", false)]
    [InlineData("a.exe.json", false)]
    [InlineData("exe", false)]
    public void EsFicheroPeligroso_ClasificaPorExtension(string nombre, bool esperado)
    {
        ServicioPaquetes.EsFicheroPeligroso("extensiones/x/" + nombre).Should().Be(esperado);
    }

    private static string DescomprimirTexto(byte[] zip)
    {
        using MemoryStream entrada = new(zip);
        using ZipArchive a = new(entrada, ZipArchiveMode.Read);
        StringBuilder texto = new();
        foreach (ZipArchiveEntry e in a.Entries)
        {
            texto.AppendLine(e.FullName);
            using StreamReader lector = new(e.Open());
            texto.AppendLine(lector.ReadToEnd());
        }

        return texto.ToString();
    }
}

/// <summary>Regresion de H2: la clave incrustada y la adicional del ajuste se combinan sin duplicados ni vacias.</summary>
public sealed class ClavesPublicasActualizacionTests
{
    [Fact]
    public void Efectivas_SinNadaConfigurado_EsVacia()
    {
        ClavesPublicasActualizacion.Efectivas(Array.Empty<string>(), null).Should().BeEmpty();
        ClavesPublicasActualizacion.Efectivas(Array.Empty<string>(), "  ").Should().BeEmpty();
    }

    [Fact]
    public void Efectivas_ConIncrustadaYAdicional_LasDevuelveEnEseOrden()
    {
        IReadOnlyList<string> claves = ClavesPublicasActualizacion.Efectivas(["BASE", " "], " EXTRA ");

        claves.Should().Equal("BASE", "EXTRA");
    }

    [Fact]
    public void Efectivas_AdicionalIgualALaIncrustada_NoSeDuplica()
    {
        ClavesPublicasActualizacion.Efectivas(["BASE"], "BASE").Should().ContainSingle();
    }

    [Fact]
    public void Efectivas_ListaIncrustadaPublicaNoSePuedeAlterarDesdeAjustes()
    {
        // La lista incrustada es de solo lectura: el ajuste unicamente anade.
        ClavesPublicasActualizacion.Incrustadas.Should().BeAssignableTo<IReadOnlyList<string>>();
        ClavesPublicasActualizacion.Efectivas("EXTRA").Should().Contain("EXTRA");
    }
}
