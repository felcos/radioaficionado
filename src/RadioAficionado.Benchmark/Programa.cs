using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Calidad;
using RadioAficionado.Nativo.ModosDigitales;
using RadioAficionado.Nativo.ModosDigitales.Sintetico;

namespace RadioAficionado.Benchmark;

/// <summary>
/// Herramienta de consola del banco de pruebas de decodificadores. Ordenes: <c>medir</c>, <c>importar</c>, <c>comparar</c>,
/// <c>verificar</c> y <c>subir-umbrales</c>.
/// </summary>
public static class Programa
{
    private const string Ayuda = """
        RadioAficionado.Benchmark - banco de pruebas de decodificadores

        medir        [--wsjtx-datos DIR | --wav DIR --historial FICHERO...] [--sintetico] [--sin-real] [--modos FT8,...]
                     [--max N] [--profundidad 1..3] [--concurrencia N] [--sin-viva]
                     [--snr-min -26] [--snr-max -10] [--paso 1] [--casos 10] [--densidades 1,5] [--semilla 12345]
                     [--titulo TEXTO] [--salida DIR] [--trabajo DIR] [--wsjtx-bin DIR]
        corpus       [--salida DIR] [--semilla N]        Genera el corpus sintetico pequeno (16 WAV) con su verdad.json
        importar     FICHERO... [--datos DIR]            Importa ALL.TXT / ALL_WSPR.TXT (idempotente)
        comparar     ANTES.json DESPUES.json             Diferencias por modo y por periodo
        verificar    INFORME.json [--umbrales FICHERO]   Comprueba los umbrales y los casos dorados (codigo 1 si fallan)
        subir-umbrales INFORME.json [--umbrales FICHERO] Sube los umbrales a lo conseguido (orden explicita; nunca baja)

        El motor de WSJT-X (jt9, wsprd, ft8code) se usa solo como programa aparte y opcional; el audio del usuario se lee sin modificarse.
        """;

    /// <summary>Punto de entrada.</summary>
    /// <param name="args">Argumentos.</param>
    /// <returns>Codigo de salida.</returns>
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "ayuda")
        {
            Console.WriteLine(Ayuda);
            return 0;
        }

        Opciones opciones = Opciones.Leer(args.Skip(1).ToArray());
        using CancellationTokenSource cancelacion = new();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancelacion.Cancel();
        };

        try
        {
            return args[0] switch
            {
                "medir" => await MedirAsync(opciones, cancelacion.Token).ConfigureAwait(false),
                "corpus" => await GenerarCorpusAsync(opciones, cancelacion.Token).ConfigureAwait(false),
                "importar" => await ImportarAsync(opciones, cancelacion.Token).ConfigureAwait(false),
                "comparar" => await CompararAsync(opciones).ConfigureAwait(false),
                "verificar" => await VerificarAsync(opciones).ConfigureAwait(false),
                "subir-umbrales" => await SubirUmbralesAsync(opciones).ConfigureAwait(false),
                _ => ErrorUso($"Orden desconocida: {args[0]}")
            };
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelado.");
            return 130;
        }
    }

    private static int ErrorUso(string mensaje)
    {
        Console.Error.WriteLine(mensaje);
        Console.Error.WriteLine(Ayuda);
        return 2;
    }

    private static string DatosWsjtxPorDefecto() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WSJT-X");

    private static async Task<int> MedirAsync(Opciones o, CancellationToken ct)
    {
        string trabajo = o.Valor("trabajo") ?? Path.Combine(Path.GetTempPath(), "ra-benchmark-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(trabajo);
        string salida = o.Valor("salida") ?? Path.Combine(Directory.GetCurrentDirectory(), "informes-calidad");
        Directory.CreateDirectory(salida);

        string? carpetaWav = null;
        List<string> historiales = new(o.Valores("historial"));
        if (!o.Marca("sin-real"))
        {
            string datos = o.Valor("wsjtx-datos") ?? DatosWsjtxPorDefecto();
            carpetaWav = o.Valor("wav") ?? Path.Combine(datos, "save");
            if (historiales.Count == 0 && Directory.Exists(datos))
            {
                historiales.AddRange(Directory.EnumerateFiles(datos, "*ALL.TXT").OrderBy(f => f, StringComparer.Ordinal));
            }

            if (!Directory.Exists(carpetaWav))
            {
                Console.Error.WriteLine($"No existe la carpeta de grabaciones: {carpetaWav}");
                carpetaWav = null;
            }
        }

        try
        {
            ServiceCollection servicios = new();
            servicios.AddSingleton<Serilog.ILogger>(new Serilog.LoggerConfiguration().CreateLogger());
            servicios.AgregarModosDigitales();
            using ServiceProvider proveedor = servicios.BuildServiceProvider();
            IRegistroDecodificadores registro = proveedor.GetRequiredService<IRegistroDecodificadores>();

            using EjecutorProcesos ejecutor = new();
            DetectorInstalacionWsjtx detector = new(ejecutor, () => o.Valor("wsjtx-bin"));
            InstalacionWsjtx? instalacion = await detector.DetectarAsync(ct).ConfigureAwait(false);
            using MotorExternoWsjtx motor = new(ejecutor, instalacion, null, o.Entero("concurrencia", 4), Path.Combine(trabajo, "motor"));
            Directory.CreateDirectory(Path.Combine(trabajo, "motor"));
            CodificadorTonosFt8Externo codificador = new(ejecutor, instalacion);
            GeneradorMaterialSintetico generador = new(codificador);

            AlmacenHistorialWsjtxJson almacen = new(Path.Combine(trabajo, "historial"));
            if (carpetaWav is not null && historiales.Count > 0)
            {
                ImportadorHistorialWsjtx importador = new(almacen);
                foreach (string fichero in historiales)
                {
                    ResumenImportacion r = await importador.ImportarFicheroAsync(fichero, ct).ConfigureAwait(false);
                    Console.WriteLine($"Historial {Path.GetFileName(fichero)}: {r.Lineas} lineas, {r.Validas} nuevas, {r.Descartadas} descartadas, {r.Duplicadas} duplicadas");
                }
            }

            BancoDePruebas banco = new(registro, motor, generador, almacen);
            List<ModoOperacion> modos = (o.Valor("modos") ?? "FT8").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(m => Enum.Parse<ModoOperacion>(m, true)).ToList();
            ConfiguracionSintetico sintetico = new(
                ModoOperacion.FT8,
                o.Entero("snr-min", -26),
                o.Entero("snr-max", -10),
                o.Entero("paso", 1),
                o.Entero("casos", 10),
                1,
                o.Entero("semilla", 12345));
            List<int> densidades = (o.Valor("densidades") ?? "1").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(d => int.Parse(d, CultureInfo.InvariantCulture)).ToList();
            ConfiguracionMedicion configuracion = new(
                o.Valor("titulo") ?? "Medicion " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                carpetaWav,
                o.Marca("sintetico"),
                sintetico,
                densidades,
                modos,
                !o.Marca("sin-viva"),
                o.Entero("max", 300),
                o.Entero("profundidad", 3),
                o.Entero("concurrencia", 4),
                Path.Combine(trabajo, "sintetico"));

            Console.WriteLine(instalacion is null
                ? "WSJT-X no detectado: sin referencia viva ni material sintetico."
                : $"WSJT-X detectado en {instalacion.Carpeta} (version {instalacion.Version ?? "desconocida"}).");

            int ultimo = -1;
            Progress<ProgresoMedicion> progreso = new(p =>
            {
                int paso = p.Total <= 0 ? 0 : p.Hecho * 20 / p.Total;
                if (paso != ultimo || p.Hecho == p.Total)
                {
                    ultimo = paso;
                    Console.WriteLine($"  [{p.Fase}] {p.Hecho}/{p.Total} {p.Detalle}");
                }
            });

            ResultadoBanco resultado = await banco.MedirAsync(configuracion, progreso, ct).ConfigureAwait(false);
            EscribirInforme(resultado, salida);
            ImprimirResumen(resultado.Informe);
            return 0;
        }
        finally
        {
            if (o.Valor("trabajo") is null)
            {
                BorrarSeguro(trabajo);
            }
        }
    }

    private static void EscribirInforme(ResultadoBanco resultado, string salida)
    {
        string baseNombre = Path.Combine(salida, resultado.Informe.Id);
        File.WriteAllText(baseNombre + ".json", resultado.Informe.ToJson());
        File.WriteAllText(baseNombre + ".csv", ExportadorInforme.ACsv(resultado.Informe));
        File.WriteAllText(baseNombre + ".md", ExportadorInforme.AMarkdown(resultado.Informe, "es"));
        File.WriteAllText(baseNombre + ".html", ExportadorInforme.AHtml(resultado.Informe, "es"));
        File.WriteAllText(baseNombre + ".manifiesto.json", System.Text.Json.JsonSerializer.Serialize(resultado.Manifiesto, InformeCalidad.OpcionesJson));
        Console.WriteLine($"Informe escrito en {baseNombre}.(json|csv|md|html) y manifiesto.");
    }

    private static void ImprimirResumen(InformeCalidad informe)
    {
        Console.WriteLine();
        Console.WriteLine($"Huella funcional: {informe.HuellaFuncional()}");
        foreach (string frase in ExportadorInforme.ResumenHablado(informe, "es"))
        {
            Console.WriteLine("  " + frase);
        }

        foreach (CurvaModo c in informe.Curvas)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  Curva {c.Modo}/{c.Fuente}/densidad {c.Densidad}: umbral 50 % = {c.Umbral50?.ToString("0.0", CultureInfo.InvariantCulture) ?? "-"} dB, 90 % = {c.Umbral90?.ToString("0.0", CultureInfo.InvariantCulture) ?? "-"} dB"));
        }

        foreach (string aviso in informe.Avisos.Take(20))
        {
            Console.WriteLine("  AVISO " + aviso);
        }
    }

    /// <summary>Verdad de un WAV del corpus sintetico (se guarda como <c>verdad.json</c>).</summary>
    /// <param name="Nombre">Nombre del WAV.</param>
    /// <param name="Sha256">Huella del WAV.</param>
    /// <param name="SnrDb">SNR de las senales.</param>
    /// <param name="Densidad">Senales superpuestas.</param>
    /// <param name="Senales">Senales conocidas.</param>
    public sealed record EntradaCorpus(string Nombre, string Sha256, double SnrDb, int Densidad, IReadOnlyList<SenalSintetica> Senales);

    private static async Task<int> GenerarCorpusAsync(Opciones o, CancellationToken ct)
    {
        string salida = o.Valor("salida") ?? Path.Combine(Directory.GetCurrentDirectory(), "docs", "calidad", "corpus-sintetico");
        Directory.CreateDirectory(salida);
        using EjecutorProcesos ejecutor = new();
        InstalacionWsjtx? instalacion = await new DetectorInstalacionWsjtx(ejecutor, () => o.Valor("wsjtx-bin")).DetectarAsync(ct).ConfigureAwait(false);
        GeneradorMaterialSintetico generador = new(new CodificadorTonosFt8Externo(ejecutor, instalacion));
        EstadoDisponibilidad disponible = generador.Disponibilidad(ModoOperacion.FT8);
        if (!disponible.Disponible)
        {
            Console.Error.WriteLine("No se puede generar el corpus: " + disponible.Motivo);
            return 1;
        }

        int semilla = o.Entero("semilla", 20261125);
        List<CasoSintetico> casos = new();
        casos.AddRange(await generador.GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -22, -10, 2, 2, 1, semilla), salida, ct).ConfigureAwait(false));
        casos.AddRange(await generador.GenerarAsync(new ConfiguracionSintetico(ModoOperacion.FT8, -14, -14, 1, 2, 5, semilla + 1), salida, ct).ConfigureAwait(false));
        List<EntradaCorpus> entradas = casos
            .Select(c => new EntradaCorpus(Path.GetFileName(c.RutaWav), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(c.RutaWav))), c.SnrDb, c.Densidad, c.Senales))
            .ToList();
        await File.WriteAllTextAsync(Path.Combine(salida, "verdad.json"), System.Text.Json.JsonSerializer.Serialize(entradas, InformeCalidad.OpcionesJson), ct).ConfigureAwait(false);
        Console.WriteLine($"Corpus generado en {salida}: {entradas.Count} WAV.");
        return 0;
    }

    private static async Task<int> ImportarAsync(Opciones o, CancellationToken ct)
    {
        if (o.Posicionales.Count == 0)
        {
            return ErrorUso("Falta al menos un fichero de historial.");
        }

        string datos = o.Valor("datos") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado", "historial-wsjtx");
        ImportadorHistorialWsjtx importador = new(new AlmacenHistorialWsjtxJson(datos));
        foreach (string fichero in o.Posicionales)
        {
            ResumenImportacion r = await importador.ImportarFicheroAsync(fichero, ct).ConfigureAwait(false);
            Console.WriteLine($"{Path.GetFileName(fichero)}: {r.Lineas} lineas, {r.Validas} nuevas, {r.Descartadas} descartadas, {r.Duplicadas} duplicadas");
            foreach (KeyValuePair<string, int> m in r.MotivosDescarte)
            {
                Console.WriteLine($"    descartadas por {m.Key}: {m.Value}");
            }
        }

        return 0;
    }

    private static async Task<int> CompararAsync(Opciones o)
    {
        if (o.Posicionales.Count != 2)
        {
            return ErrorUso("Se esperan dos informes.");
        }

        InformeCalidad? a = InformeCalidad.DeJson(await File.ReadAllTextAsync(o.Posicionales[0]).ConfigureAwait(false));
        InformeCalidad? b = InformeCalidad.DeJson(await File.ReadAllTextAsync(o.Posicionales[1]).ConfigureAwait(false));
        if (a is null || b is null)
        {
            Console.Error.WriteLine("Informe no valido.");
            return 2;
        }

        ComparacionInformes c = ComparadorInformes.Comparar(a, b);
        foreach (DiferenciaModo d in c.Modos)
        {
            Console.WriteLine($"{d.Clave}: {ExportadorInforme.Porcentaje(d.RecuperacionAntes)} -> {ExportadorInforme.Porcentaje(d.RecuperacionDespues)} ({d.Veredicto}); extras {d.ExtrasAntes} -> {d.ExtrasDespues}");
        }

        Console.WriteLine($"{c.Periodos.Count} periodos con diferencias.");
        return 0;
    }

    private static string RutaUmbrales(Opciones o) => o.Valor("umbrales") ?? Path.Combine(Directory.GetCurrentDirectory(), "docs", "calidad", "umbrales-calidad.json");

    private static async Task<int> VerificarAsync(Opciones o)
    {
        if (o.Posicionales.Count != 1)
        {
            return ErrorUso("Se espera un informe.");
        }

        InformeCalidad? informe = InformeCalidad.DeJson(await File.ReadAllTextAsync(o.Posicionales[0]).ConfigureAwait(false));
        string ruta = RutaUmbrales(o);
        UmbralesCalidad umbrales = File.Exists(ruta) ? UmbralesCalidad.DeJson(await File.ReadAllTextAsync(ruta).ConfigureAwait(false)) : UmbralesCalidad.Vacio;
        if (informe is null)
        {
            Console.Error.WriteLine("Informe no valido.");
            return 2;
        }

        IReadOnlyList<IncumplimientoUmbral> fallos = VerificadorUmbrales.Verificar(informe, umbrales);
        foreach (IncumplimientoUmbral f in fallos)
        {
            Console.WriteLine($"FALLO {f.Tipo} {f.Clave}: {f.Detalle}");
        }

        Console.WriteLine(fallos.Count == 0 ? "Umbrales cumplidos." : $"{fallos.Count} incumplimientos.");
        return fallos.Count == 0 ? 0 : 1;
    }

    private static async Task<int> SubirUmbralesAsync(Opciones o)
    {
        if (o.Posicionales.Count != 1)
        {
            return ErrorUso("Se espera un informe.");
        }

        InformeCalidad? informe = InformeCalidad.DeJson(await File.ReadAllTextAsync(o.Posicionales[0]).ConfigureAwait(false));
        if (informe is null)
        {
            Console.Error.WriteLine("Informe no valido.");
            return 2;
        }

        string ruta = RutaUmbrales(o);
        UmbralesCalidad actuales = File.Exists(ruta) ? UmbralesCalidad.DeJson(await File.ReadAllTextAsync(ruta).ConfigureAwait(false)) : UmbralesCalidad.Vacio;
        UmbralesCalidad nuevos = VerificadorUmbrales.Subir(informe, actuales);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        await File.WriteAllTextAsync(ruta, nuevos.ToJson()).ConfigureAwait(false);
        Console.WriteLine($"Umbrales guardados en {ruta} ({nuevos.Umbrales.Count} modos).");
        return 0;
    }

    private static void BorrarSeguro(string carpeta)
    {
        try
        {
            if (Directory.Exists(carpeta) && Path.GetFileName(carpeta).StartsWith("ra-benchmark-", StringComparison.Ordinal))
            {
                Directory.Delete(carpeta, true);
            }
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine("No se pudo borrar la carpeta temporal: " + ex.Message);
        }
    }

    private sealed class Opciones
    {
        private readonly Dictionary<string, List<string>> _valores = new(StringComparer.Ordinal);

        public List<string> Posicionales { get; } = new();

        public static Opciones Leer(string[] args)
        {
            Opciones o = new();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    string nombre = args[i][2..];
                    bool conValor = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) && nombre is not ("sintetico" or "sin-real" or "sin-viva");
                    if (!o._valores.TryGetValue(nombre, out List<string>? lista))
                    {
                        lista = new List<string>();
                        o._valores[nombre] = lista;
                    }

                    lista.Add(conValor ? args[++i] : "true");
                }
                else
                {
                    o.Posicionales.Add(args[i]);
                }
            }

            return o;
        }

        public string? Valor(string nombre) => _valores.TryGetValue(nombre, out List<string>? l) ? l[^1] : null;

        public IReadOnlyList<string> Valores(string nombre) => _valores.TryGetValue(nombre, out List<string>? l) ? l : new List<string>();

        public bool Marca(string nombre) => _valores.ContainsKey(nombre);

        public int Entero(string nombre, int porDefecto) => int.TryParse(Valor(nombre), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : porDefecto;
    }
}
