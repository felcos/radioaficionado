using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

public sealed class ServicioPaquetesTests : PlataformaBase
{
    private const string ConfigConSecreto = "{\"Estacion\":{\"Indicativo\":\"EA4ABC\"},\"Qrz\":{\"Usuario\":\"ea4abc\",\"Password\":\"clave-muy-secreta\"}}";

    private ServicioPaquetes Crear(string? carpeta = null, IEnumerable<IFuenteSecretosPaquete>? fuentes = null, IRegistroAuditoriaConfig? auditoria = null) =>
        new(carpeta ?? Datos, fuentes, auditoria);

    private string CrearOtroEquipo()
    {
        string otro = Path.Combine(Raiz, "otro");
        Directory.CreateDirectory(otro);
        return otro;
    }

    [Fact]
    public async Task Exportar_SinSecretos_ElPaqueteNoContieneNingunSecreto()
    {
        Escribir("configuracion.json", ConfigConSecreto);
        Escribir("accesibilidad.json", "{\"Anuncios\":true}");

        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());

        Encoding.UTF8.GetString(Descomprimir(paquete)).Should().NotContain("clave-muy-secreta").And.Contain("EA4ABC");
    }

    [Fact]
    public async Task ImportarEnEquipoLimpio_SinSecretos_LaConfiguracionQuedaIgualSalvoLosSecretos()
    {
        Escribir("configuracion.json", ConfigConSecreto);
        Escribir("accesibilidad.json", "{\"Anuncios\":true}");
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        string otro = CrearOtroEquipo();

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion());

        resultado.Exito.Should().BeTrue();
        File.ReadAllText(Path.Combine(otro, "accesibilidad.json")).Should().Contain("Anuncios");
        string config = File.ReadAllText(Path.Combine(otro, "configuracion.json"));
        config.Should().Contain("EA4ABC").And.NotContain("clave-muy-secreta").And.NotContain("Password");
    }

    [Fact]
    public async Task Importar_PaqueteSinSecretos_ConservaLosSecretosLocalesDelEquipoDestino()
    {
        Escribir("configuracion.json", ConfigConSecreto);
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        string otro = CrearOtroEquipo();
        File.WriteAllText(Path.Combine(otro, "configuracion.json"), "{\"Estacion\":{\"Indicativo\":\"VIEJO\"},\"Qrz\":{\"Password\":\"local-secreta\"}}");

        await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion());

        string config = File.ReadAllText(Path.Combine(otro, "configuracion.json"));
        config.Should().Contain("EA4ABC").And.Contain("local-secreta");
    }

    [Fact]
    public async Task Exportar_ConSecretosSinFrase_Lanza()
    {
        Func<Task> accion = () => Crear().ExportarAsync(new OpcionesExportacion(IncluirSecretos: true, FrasePaso: null));

        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Exportar_ConSecretos_VanCifradosYNoSeImportanConFraseIncorrecta()
    {
        Escribir("configuracion.json", ConfigConSecreto);
        FuenteFalsa fuente = new();
        byte[] paquete = await Crear(fuentes: [fuente]).ExportarAsync(new OpcionesExportacion(IncluirSecretos: true, FrasePaso: "frase-correcta-1"));
        string otro = CrearOtroEquipo();
        FuenteFalsa destino = new();

        Encoding.UTF8.GetString(Descomprimir(paquete)).Should().NotContain("valor-secreto-fuente");
        ResultadoImportacion mala = await Crear(otro, [destino]).ImportarAsync(paquete, new OpcionesImportacion(FrasePaso: "frase-incorrecta"));

        mala.Exito.Should().BeFalse();
        mala.Mensaje.Should().Be("frase_incorrecta");
        File.Exists(Path.Combine(otro, "configuracion.json")).Should().BeFalse("no debe cambiar nada con una frase incorrecta");
        ResultadoImportacion buena = await Crear(otro, [destino]).ImportarAsync(paquete, new OpcionesImportacion(FrasePaso: "frase-correcta-1"));
        buena.Exito.Should().BeTrue();
        buena.SecretosAplicados.Should().BeTrue();
        destino.Recibido.Should().ContainKey("clave").WhoseValue.Should().Be("valor-secreto-fuente");
    }

    [Fact]
    public async Task Importar_ConPaqueteConSecretosYSinFrase_ImportaElRestoYAvisa()
    {
        Escribir("configuracion.json", ConfigConSecreto);
        byte[] paquete = await Crear(fuentes: [new FuenteFalsa()]).ExportarAsync(new OpcionesExportacion(IncluirSecretos: true, FrasePaso: "frase-correcta-1"));
        string otro = CrearOtroEquipo();

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion());

        resultado.Exito.Should().BeTrue();
        resultado.SecretosAplicados.Should().BeFalse();
        resultado.Avisos.Should().Contain("secretos_omitidos");
    }

    [Fact]
    public async Task Importar_QueFallaAMedias_VuelveAlEstadoPrevioSinCambios()
    {
        Escribir("configuracion.json", "{\"Estacion\":{\"Indicativo\":\"NUEVO\"}}");
        Escribir("accesibilidad.json", "{\"Anuncios\":true}");
        byte[] paquete = await Crear(fuentes: [new FuenteFalsa()]).ExportarAsync(new OpcionesExportacion(IncluirSecretos: true, FrasePaso: "frase-correcta-1"));
        string otro = CrearOtroEquipo();
        File.WriteAllText(Path.Combine(otro, "configuracion.json"), "{\"Estacion\":{\"Indicativo\":\"ORIGINAL\"}}");
        FuenteFalsa fallona = new() { Falla = true };

        ResultadoImportacion resultado = await Crear(otro, [fallona]).ImportarAsync(paquete, new OpcionesImportacion(FrasePaso: "frase-correcta-1"));

        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Should().Be("revertido");
        File.ReadAllText(Path.Combine(otro, "configuracion.json")).Should().Contain("ORIGINAL");
        File.Exists(Path.Combine(otro, "accesibilidad.json")).Should().BeFalse("el fichero nuevo debe retirarse al revertir");
    }

    [Fact]
    public async Task Previsualizar_IndicaNuevoModificadoYSinCambios_SinTocarNada()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        Escribir("accesibilidad.json", "{\"b\":1}");
        Escribir("plataforma.json", "{\"c\":1}");
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        string otro = CrearOtroEquipo();
        File.WriteAllText(Path.Combine(otro, "configuracion.json"), "{\"a\":999}");
        File.WriteAllText(Path.Combine(otro, "accesibilidad.json"), File.ReadAllText(Path.Combine(Datos, "accesibilidad.json")));

        VistaPreviaImportacion vista = await Crear(otro).PrevisualizarAsync(paquete);

        vista.Valido.Should().BeTrue();
        vista.Cambios.Single(c => c.Ruta == "configuracion.json").Estado.Should().Be(EstadoCambioImportacion.Modificado);
        vista.Cambios.Single(c => c.Ruta == "accesibilidad.json").Estado.Should().Be(EstadoCambioImportacion.SinCambios);
        vista.Cambios.Single(c => c.Ruta == "plataforma.json").Estado.Should().Be(EstadoCambioImportacion.Nuevo);
        File.ReadAllText(Path.Combine(otro, "configuracion.json")).Should().Be("{\"a\":999}");
    }

    [Fact]
    public async Task Importar_ConEsquemaPosterior_ImportaLoReconocibleYAvisa()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        byte[] futuro = ModificarManifiesto(paquete, m => m.Replace("\"esquema\": 1", "\"esquema\": 99", StringComparison.Ordinal).Replace("\"areas\": [", "\"areas\": [{\"id\":\"area-del-futuro\",\"ficheros\":[]},", StringComparison.Ordinal));
        string otro = CrearOtroEquipo();

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(futuro, new OpcionesImportacion());

        resultado.Exito.Should().BeTrue();
        resultado.Avisos.Should().Contain("esquema_posterior").And.Contain("area_desconocida:area-del-futuro");
        File.Exists(Path.Combine(otro, "configuracion.json")).Should().BeTrue();
    }

    [Fact]
    public async Task Previsualizar_ConFicheroAlteradoDentroDelPaquete_RechazaPorIntegridad()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        byte[] alterado = ModificarEntrada(paquete, "areas/configuracion/configuracion.json", "{\"a\":2}");

        VistaPreviaImportacion vista = await Crear(CrearOtroEquipo()).PrevisualizarAsync(alterado);

        vista.Valido.Should().BeFalse();
        vista.Motivo.Should().Be("integridad");
    }

    [Fact]
    public async Task Previsualizar_ConRutaQueIntentaSalirDeLaCarpeta_LaIgnora()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        byte[] malicioso = ModificarManifiesto(paquete, m => m.Replace("\"ruta\": \"configuracion.json\"", "\"ruta\": \"../../fuera.json\"", StringComparison.Ordinal));
        string otro = CrearOtroEquipo();

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(malicioso, new OpcionesImportacion());

        resultado.Avisos.Should().Contain(a => a.StartsWith("fichero_ignorado", StringComparison.Ordinal));
        File.Exists(Path.Combine(Raiz, "fuera.json")).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task Previsualizar_ConBasuraOVacio_NoEsValido(int tamano)
    {
        byte[] basura = new byte[tamano];
        new Random(1).NextBytes(basura);

        VistaPreviaImportacion vista = await Crear().PrevisualizarAsync(basura);

        vista.Valido.Should().BeFalse();
        vista.Motivo.Should().Be("formato");
    }

    [Fact]
    public async Task Importar_ConPaqueteMayorDe200MB_LoRechaza()
    {
        byte[] grande = new byte[(200 * 1024 * 1024) + 1];

        ResultadoImportacion resultado = await Crear().ImportarAsync(grande, new OpcionesImportacion());

        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Should().Be("demasiado_grande");
    }

    [Fact]
    public async Task Importar_SoloUnArea_NoCambiaElResto()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        Escribir("accesibilidad.json", "{\"b\":1}");
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        string otro = CrearOtroEquipo();

        ResultadoImportacion resultado = await Crear(otro).ImportarAsync(paquete, new OpcionesImportacion(Areas: ["accesibilidad"]));

        resultado.Aplicados.Should().ContainSingle(c => c.Area == "accesibilidad");
        File.Exists(Path.Combine(otro, "configuracion.json")).Should().BeFalse();
    }

    [Fact]
    public async Task Exportar_IncluyeExtensionesPeroNoElEstadoDePermisos()
    {
        Escribir("extensiones/mi-ext/extension.json", "{}");
        Escribir("extensiones-estado.json", "{\"mi-ext\":{\"permisos\":[\"control\"]}}");

        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());

        string texto = Encoding.UTF8.GetString(Descomprimir(paquete));
        texto.Should().Contain("extensiones/mi-ext/extension.json").And.NotContain("permisos");
    }

    [Fact]
    public async Task Importar_AnotaElCambioEnElRegistroDeAuditoria()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        byte[] paquete = await Crear().ExportarAsync(new OpcionesExportacion());
        string otro = CrearOtroEquipo();
        RegistroAuditoriaConfig auditoria = new(otro);

        await Crear(otro, auditoria: auditoria).ImportarAsync(paquete, new OpcionesImportacion());

        IReadOnlyList<EntradaAuditoriaConfig> entradas = await auditoria.UltimasAsync(10);
        entradas.Should().Contain(e => e.Tipo == "importacion");
    }

    [Fact]
    public void ObtenerAreas_MarcaLasQueTienenFicheros()
    {
        Escribir("configuracion.json", "{}");

        IReadOnlyList<AreaDisponible> areas = Crear().ObtenerAreas();

        areas.Single(a => a.Id == "configuracion").Existe.Should().BeTrue();
        areas.Single(a => a.Id == "accesibilidad").Existe.Should().BeFalse();
    }

    private static byte[] Descomprimir(byte[] zip)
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

        return Encoding.UTF8.GetBytes(texto.ToString());
    }

    private static byte[] ModificarManifiesto(byte[] zip, Func<string, string> cambio)
    {
        string nombre = ManifiestoPaquete.NombreManifiesto;
        using MemoryStream entrada = new(zip);
        using ZipArchive origen = new(entrada, ZipArchiveMode.Read);
        string actual;
        using (StreamReader lector = new(origen.GetEntry(nombre)!.Open()))
        {
            actual = lector.ReadToEnd();
        }

        return ModificarEntrada(zip, nombre, cambio(actual));
    }

    private static byte[] ModificarEntrada(byte[] zip, string nombre, string contenidoNuevo)
    {
        using MemoryStream entrada = new(zip);
        using ZipArchive origen = new(entrada, ZipArchiveMode.Read);
        using MemoryStream salida = new();
        using (ZipArchive destino = new(salida, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry e in origen.Entries)
            {
                ZipArchiveEntry nueva = destino.CreateEntry(e.FullName);
                using Stream w = nueva.Open();
                if (e.FullName == nombre)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(contenidoNuevo);
                    w.Write(bytes, 0, bytes.Length);
                }
                else
                {
                    using Stream r = e.Open();
                    r.CopyTo(w);
                }
            }
        }

        return salida.ToArray();
    }

    private sealed class FuenteFalsa : IFuenteSecretosPaquete
    {
        public string Nombre => "falsa";

        public bool Falla { get; init; }

        public Dictionary<string, string> Recibido { get; } = [];

        public Task<IReadOnlyDictionary<string, string>> ExportarAsync(string frase, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["clave"] = "valor-secreto-fuente" });

        public Task<bool> ImportarAsync(IReadOnlyDictionary<string, string> secretos, string frase, CancellationToken ct = default)
        {
            if (Falla)
            {
                return Task.FromResult(false);
            }

            foreach (KeyValuePair<string, string> p in secretos)
            {
                Recibido[p.Key] = p.Value;
            }

            return Task.FromResult(true);
        }
    }

    [Fact]
    public void Manifiesto_UsaElNombreEstableDelFichero()
    {
        ManifiestoPaquete.NombreManifiesto.Should().Be("manifiesto.json");
        JsonSerializer.Serialize(1).Should().Be("1");
    }
}
