using System.Globalization;
using RadioAficionado.PruebasHardware.Dispositivos;
using RadioAficionado.PruebasHardware.Entorno;
using RadioAficionado.PruebasHardware.Informe;
using RadioAficionado.PruebasHardware.Medicion;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Pruebas;
using RadioAficionado.PruebasHardware.Seguridad;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.PruebasHardware.Cli;

/// <summary>
/// Aplicacion de consola <c>ra-pruebas</c>: ordenes <c>entorno</c>, <c>rig</c>, <c>ptt</c>, <c>sdr</c>, <c>latencia</c>, <c>remoto</c>,
/// <c>tnc</c>, <c>guiada</c>, <c>informe</c>, <c>supuestos</c>, <c>anadir-pendientes</c>, <c>exportar</c>, <c>verificar-sello</c> y
/// <c>catalogo</c>; modificadores <c>--simulado</c>, <c>--solo-lectura</c>, <c>--larga</c> y <c>--transmitir</c>.
/// </summary>
public static class AplicacionPruebas
{
    /// <summary>Punto de entrada reutilizable (las pruebas lo llaman con entrada y salida en memoria).</summary>
    /// <param name="args">Argumentos.</param>
    /// <param name="entrada">Entrada del usuario.</param>
    /// <param name="salida">Salida.</param>
    /// <param name="leerEntorno">Lector de variables de entorno (null = el del sistema).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Codigo de salida (0 correcto, 1 fallo, 2 incompleto, 3 uso, 4 seguridad).</returns>
    public static async Task<int> EjecutarAsync(string[] args, TextReader entrada, TextWriter salida, Func<string, string?>? leerEntorno = null, CancellationToken ct = default)
    {
        Func<string, string?> entorno = leerEntorno ?? (n => Environment.GetEnvironmentVariable(n));
        ArgumentosPruebas a = ArgumentosPruebas.Analizar(args);
        Traductor t = new(ElegirIdioma(a, entorno));

        if (a.CredencialPorArgumento)
        {
            salida.WriteLine(t.T("cli.error_credenciales"));
            return CodigosSalida.Uso;
        }

        if (a.Error is not null)
        {
            salida.WriteLine(t.T("cli.error_uso", a.Error));
            salida.WriteLine(t.T("cli.ayuda"));
            return CodigosSalida.Uso;
        }

        if (a.Orden.Length == 0)
        {
            salida.WriteLine(t.T("cli.ayuda"));
            return CodigosSalida.Uso;
        }

        try
        {
            return a.Orden switch
            {
                "ayuda" or "help" => Ayuda(salida, t),
                "catalogo" => Catalogo(a, salida, t),
                "entorno" => await EscenarioAsync("entorno", new[] { EscenarioPrueba.Entorno }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "rig" => await EscenarioAsync("rig", new[] { EscenarioPrueba.Rig }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "ptt" => await EscenarioAsync("ptt", new[] { EscenarioPrueba.Ptt }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "sdr" => await EscenarioAsync("sdr", new[] { EscenarioPrueba.Sdr }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "movil" => await EscenarioAsync("movil", new[] { EscenarioPrueba.Movil }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "remoto" or "e2e" => await EscenarioAsync("remoto", new[] { EscenarioPrueba.E2E }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "tnc" => await EscenarioAsync("tnc", new[] { EscenarioPrueba.Tnc }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "latencia" => await EscenarioAsync("latencia", Array.Empty<EscenarioPrueba>(), a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "guiada" => await GuiadaAsync(a, entrada, salida, entorno, t, ct).ConfigureAwait(false),
                "informe" => Informar(a, salida, t),
                "supuestos" => Supuestos(a, salida, t),
                "anadir-pendientes" => AnadirPendientes(a, salida, t),
                "exportar" => Exportar(a, salida, t),
                "verificar-sello" => VerificarSello(a, salida, t),
                _ => Desconocida(a.Orden, salida, t)
            };
        }
        catch (OperationCanceledException)
        {
            salida.WriteLine(t.T("cli.cancelado"));
            return CodigosSalida.Seguridad;
        }
    }

    /// <summary>Elige el idioma: opcion --idioma, variable RA_IDIOMA o cultura del sistema (es por defecto).</summary>
    /// <param name="a">Argumentos.</param>
    /// <param name="entorno">Lector de variables de entorno.</param>
    /// <returns>es o en.</returns>
    public static string ElegirIdioma(ArgumentosPruebas a, Func<string, string?> entorno)
    {
        string? pedido = a.Valor("--idioma") ?? entorno("RA_IDIOMA");
        if (!string.IsNullOrWhiteSpace(pedido))
        {
            return pedido.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";
        }

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? "en" : "es";
    }

    /// <summary>Busca la raiz del repositorio (carpeta con RadioAficionado.slnx) subiendo desde la carpeta actual.</summary>
    /// <returns>Raiz o la carpeta actual si no se encuentra.</returns>
    public static string RaizRepositorio()
    {
        foreach (string inicio in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            DirectoryInfo? d = new(inicio);
            while (d is not null)
            {
                if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
                {
                    return d.FullName;
                }

                d = d.Parent;
            }
        }

        return Directory.GetCurrentDirectory();
    }

    private static int Ayuda(TextWriter salida, Traductor t)
    {
        salida.WriteLine(t.T("cli.ayuda"));
        return CodigosSalida.Correcto;
    }

    private static int Desconocida(string orden, TextWriter salida, Traductor t)
    {
        salida.WriteLine(t.T("cli.orden_desconocida", orden));
        salida.WriteLine(t.T("cli.ayuda"));
        return CodigosSalida.Uso;
    }

    private static string CarpetaResultados(ArgumentosPruebas a)
        => a.Valor("--resultados") ?? Path.Combine(RaizRepositorio(), "pruebas-hardware", "resultados");

    private static string RutaPendientes(ArgumentosPruebas a)
        => a.Valor("--pendientes") ?? Path.Combine(RaizRepositorio(), "PENDIENTES.md");

    private static FiltroSecretos CrearFiltro(ArgumentosPruebas a)
        => new(a.Tiene("--incluir-indicativo") || string.IsNullOrWhiteSpace(a.Valor("--indicativo")) ? Array.Empty<string>() : new[] { a.Valor("--indicativo")! });

    private static int Catalogo(ArgumentosPruebas a, TextWriter salida, Traductor t)
    {
        IEnumerable<DefinicionPrueba> lista = CatalogoPruebas.Todas;
        if (a.Posicionales.Count > 0 && TryEscenario(a.Posicionales[0], out EscenarioPrueba esc))
        {
            lista = lista.Where(d => d.Escenario == esc);
        }

        foreach (DefinicionPrueba d in lista)
        {
            string titulo = t.Idioma == "en" ? d.TituloEn : d.Titulo;
            salida.WriteLine($"[ ] {d.Id} - {titulo}{(d.Transmite ? " [" + t.T("cli.transmite") + "]" : string.Empty)}");
            salida.WriteLine($"      {t.T("manual.accion", d.Accion)}");
            salida.WriteLine($"      {t.T("manual.esperado", d.Esperado)}");
        }

        return CodigosSalida.Correcto;
    }

    private static bool TryEscenario(string nombre, out EscenarioPrueba escenario)
    {
        switch (nombre.ToLowerInvariant())
        {
            case "entorno": escenario = EscenarioPrueba.Entorno; return true;
            case "rig": escenario = EscenarioPrueba.Rig; return true;
            case "ptt": escenario = EscenarioPrueba.Ptt; return true;
            case "sdr": escenario = EscenarioPrueba.Sdr; return true;
            case "movil": escenario = EscenarioPrueba.Movil; return true;
            case "remoto":
            case "e2e": escenario = EscenarioPrueba.E2E; return true;
            case "tnc": escenario = EscenarioPrueba.Tnc; return true;
            default: escenario = EscenarioPrueba.Entorno; return false;
        }
    }

    private static async Task<int> GuiadaAsync(ArgumentosPruebas a, TextReader entrada, TextWriter salida, Func<string, string?> entorno, Traductor t, CancellationToken ct)
    {
        if (a.Posicionales.Count == 0)
        {
            salida.WriteLine(t.T("cli.guiada_falta"));
            return CodigosSalida.Uso;
        }

        string pedido = a.Posicionales[0].ToLowerInvariant();
        if (pedido == "todo")
        {
            return await EscenarioAsync("guiada-todo", Enum.GetValues<EscenarioPrueba>(), a, entrada, salida, entorno, t, ct).ConfigureAwait(false);
        }

        if (!TryEscenario(pedido, out EscenarioPrueba escenario))
        {
            salida.WriteLine(t.T("cli.escenario_desconocido", pedido));
            return CodigosSalida.Uso;
        }

        return await EscenarioAsync("guiada-" + pedido, new[] { escenario }, a, entrada, salida, entorno, t, ct).ConfigureAwait(false);
    }

    private static async Task<int> EscenarioAsync(
        string nombre,
        IReadOnlyList<EscenarioPrueba> escenarios,
        ArgumentosPruebas a,
        TextReader entrada,
        TextWriter salida,
        Func<string, string?> entorno,
        Traductor t,
        CancellationToken ct)
    {
        bool simulado = a.Tiene("--simulado");
        bool soloLectura = a.Tiene("--solo-lectura");
        string carpeta = CarpetaResultados(a);
        IReloj reloj = new RelojReal(simulado ? (a.Numero("--escala") ?? (a.Tiene("--larga") ? 0.001 : 0.1)) : 1.0);
        IInteractor interactor = simulado ? new InteractorSimulado(salida) : new InteractorConsola(entrada, salida);

        OpcionesEjecucion opciones = new()
        {
            Muestras = (int)Math.Clamp(a.Numero("--muestras") ?? MedidorLatencia.MuestrasMinimas, 1, 10_000),
            ReferenciaHz = a.Numero("--referencia-hz") ?? (a.Numero("--referencia-mhz") is { } mhz ? mhz * 1e6 : null),
            TasaSdrHz = a.Numero("--tasa-sdr") ?? 2_400_000,
            DuracionCapturaSegundos = a.Numero("--duracion-captura") ?? 10,
            CarpetaGrabacion = a.Tiene("--grabar") ? (a.Valor("--grabar-en") ?? Path.Combine(carpeta, "capturas")) : null,
            ReproducirCaptura = a.Valor("--reproducir"),
            FabricanteAdaptador = a.Valor("--adaptador"),
            HorasLarga = a.Numero("--horas") ?? 8
        };

        EntornoSimulado? sim = simulado ? new EntornoSimulado(reloj) : null;
        ProveedorReal? real = simulado ? null : new ProveedorReal(t, reloj, entorno, a.Valor("--rig"));
        IProveedorDispositivos dispositivos = sim ?? (IProveedorDispositivos)real!;
        IInyectorFallos fallos = sim ?? (IInyectorFallos)new InyectorFallosManual(interactor, t);
        IVerificadorEntorno verificador = simulado ? new VerificadorEntornoSimulado(t) : new VerificadorEntorno(new SondasEntornoSistema(entorno), t);
        IComprobadorWeb web = simulado ? new ComprobadorWebSimulado(true) : new ComprobadorWebHttp(a.Valor("--web") ?? entorno(ComprobadorWebHttp.VariableUrl));

        HistorialMedidas historial = new(Path.Combine(carpeta, simulado ? "historial-latencias-simulado.json" : "historial-latencias.json"));
        ContextoPruebas ctx = new()
        {
            Simulado = simulado,
            SoloLectura = soloLectura,
            OrdenTransmitir = a.Tiene("--transmitir"),
            Interactor = interactor,
            Traductor = t,
            Reloj = reloj,
            Dispositivos = dispositivos,
            Fallos = fallos,
            VerificadorEntorno = verificador,
            LeerEntorno = entorno,
            Historial = historial,
            Opciones = opciones,
            Web = web
        };

        IReadOnlyList<DefinicionPrueba> defs = ElegirPruebas(nombre, escenarios, a);
        if (a.Orden == "entorno")
        {
            await MostrarEntornoAsync(verificador, salida, t, ct).ConfigureAwait(false);
        }

        if (simulado)
        {
            salida.WriteLine(t.T("cli.modo_simulado"));
        }

        RegistroResultados registro = new(carpeta);
        string sesion = registro.NuevaSesion(DateTimeOffset.UtcNow, nombre);
        FiltroSecretos filtro = CrearFiltro(a);
        MotorPruebas motor = new();

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ConsoleCancelEventHandler? manejador = null;
        if (!simulado && ReferenceEquals(entrada, Console.In))
        {
            manejador = (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };
            Console.CancelKeyPress += manejador;
        }

        IReadOnlyList<ResultadoPrueba> resultados;
        try
        {
            resultados = await motor.EjecutarAsync(
                defs,
                ctx,
                r =>
                {
                    registro.Guardar(sesion, r, filtro);
                    salida.WriteLine(t.T("cli.resultado", r.Id, GeneradorInforme.EtiquetaEstado(r, t), GeneradorInforme.FormatearMedidas(r), string.IsNullOrWhiteSpace(r.Nota) ? string.Empty : " | " + r.Nota));
                },
                cts.Token).ConfigureAwait(false);
        }
        finally
        {
            if (manejador is not null)
            {
                Console.CancelKeyPress -= manejador;
            }

            if (real is not null)
            {
                await real.DisposeAsync().ConfigureAwait(false);
            }
        }

        // Obligatorias: las del escenario pedido, salvo las que transmiten cuando se pidio solo lectura (omitidas a proposito).
        HashSet<string> obligatorias = defs.Where(d => !(soloLectura && d.Transmite)).Select(d => d.Id).ToHashSet(StringComparer.Ordinal);

        InformeResultados informe = GeneradorInforme.Generar(nombre, resultados, filtro, DateTimeOffset.UtcNow, ctx.VersionApp, ctx.Sistema, soloLectura);
        EscribirSalidas(sesion, informe, resultados, t, filtro, soloLectura, salida);

        ResumenFinal resumen = ResumenFinal.Calcular(resultados, obligatorias);
        foreach (string linea in resumen.Renderizar(t))
        {
            salida.WriteLine(linea);
        }

        if (informe.Sustituciones > 0)
        {
            salida.WriteLine(t.T("cli.aviso_sustituciones", informe.Sustituciones));
        }

        return resumen.CodigoSalida;
    }

    private static IReadOnlyList<DefinicionPrueba> ElegirPruebas(string nombre, IReadOnlyList<EscenarioPrueba> escenarios, ArgumentosPruebas a)
    {
        if (a.Tiene("--larga"))
        {
            DefinicionPrueba? larga = CatalogoPruebas.Buscar(CatalogoPruebas.IdLarga);
            return larga is null ? Array.Empty<DefinicionPrueba>() : new[] { larga };
        }

        if (nombre == "latencia")
        {
            List<DefinicionPrueba> l = new();
            AgregarSiExiste(l, "HW-RIG-02");
            if (a.Tiene("--transmitir") && !a.Tiene("--solo-lectura"))
            {
                AgregarSiExiste(l, "HW-PTT-07");
            }

            return l;
        }

        return escenarios.SelectMany(CatalogoPruebas.DeEscenario).ToList();
    }

    private static void AgregarSiExiste(List<DefinicionPrueba> lista, string id)
    {
        DefinicionPrueba? d = CatalogoPruebas.Buscar(id);
        if (d is not null)
        {
            lista.Add(d);
        }
    }

    private static async Task MostrarEntornoAsync(IVerificadorEntorno verificador, TextWriter salida, Traductor t, CancellationToken ct)
    {
        IReadOnlyList<ElementoEntorno> elementos = await verificador.VerificarAsync(ct).ConfigureAwait(false);
        salida.WriteLine(t.T("cli.entorno_titulo"));
        foreach (ElementoEntorno e in elementos)
        {
            string marca = e.Estado switch
            {
                EstadoElemento.Presente => "[OK]",
                EstadoElemento.Ausente => "[X]",
                EstadoElemento.Simulado => "[SIM]",
                _ => "[?]"
            };
            salida.WriteLine($"{marca} {e.Id} {e.Nombre}: {e.Detalle}");
            if (!string.IsNullOrWhiteSpace(e.ComoInstalar))
            {
                salida.WriteLine("      " + e.ComoInstalar);
            }
        }
    }

    private static void EscribirSalidas(string sesion, InformeResultados informe, IReadOnlyList<ResultadoPrueba> resultados, Traductor t, FiltroSecretos filtro, bool soloLectura, TextWriter salida)
    {
        File.WriteAllText(Path.Combine(sesion, "informe.json"), GeneradorInforme.AJson(informe));
        File.WriteAllText(Path.Combine(sesion, "informe.md"), GeneradorInforme.AMarkdown(informe, t, filtro));
        File.WriteAllText(Path.Combine(sesion, "pendientes-bloque.md"), filtro.Filtrar(BloquePendientes.Generar(informe, t)).Texto);

        bool hayRadio = resultados.Any(r => r.Id.StartsWith("HW-RIG-", StringComparison.Ordinal) || r.Id.StartsWith("HW-PTT-", StringComparison.Ordinal));
        if (hayRadio)
        {
            string? motor = resultados.FirstOrDefault(r => r.Id == "HW-ENT-01")?.Nota;
            (string modelo, string markdown) = FichaCompatibilidad.Generar(resultados, motor, soloLectura, t, filtro);
            File.WriteAllText(Path.Combine(sesion, FichaCompatibilidad.NombreDeFichero(modelo)), markdown);
        }

        salida.WriteLine(t.T("cli.sesion_guardada", sesion));
    }

    private static string? ResolverSesion(ArgumentosPruebas a)
        => a.Valor("--sesion") ?? new RegistroResultados(CarpetaResultados(a)).UltimaSesion();

    private static int Informar(ArgumentosPruebas a, TextWriter salida, Traductor t)
    {
        string? sesion = ResolverSesion(a);
        if (sesion is null || !Directory.Exists(sesion))
        {
            salida.WriteLine(t.T("cli.sin_sesion"));
            return CodigosSalida.Uso;
        }

        IReadOnlyList<ResultadoPrueba> resultados = RegistroResultados.Cargar(sesion);
        FiltroSecretos filtro = CrearFiltro(a);
        InformeResultados informe = GeneradorInforme.Generar(Path.GetFileName(sesion), resultados, filtro, DateTimeOffset.UtcNow, InfoSistema.VersionApp(), InfoSistema.Sistema(), a.Tiene("--solo-lectura"));
        File.WriteAllText(Path.Combine(sesion, "informe.json"), GeneradorInforme.AJson(informe));
        string markdown = GeneradorInforme.AMarkdown(informe, t, filtro);
        File.WriteAllText(Path.Combine(sesion, "informe.md"), markdown);
        salida.WriteLine(markdown);
        return CodigosSalida.Correcto;
    }

    private static int Supuestos(ArgumentosPruebas a, TextWriter salida, Traductor t)
    {
        string ruta = RutaPendientes(a);
        if (!File.Exists(ruta))
        {
            salida.WriteLine(t.T("cli.sin_pendientes", ruta));
            return CodigosSalida.Uso;
        }

        string matriz = MatrizSupuestos.Generar(File.ReadAllText(ruta), t, CrearFiltro(a));
        string? destino = a.Valor("--destino");
        if (destino is not null)
        {
            File.WriteAllText(destino, matriz);
            salida.WriteLine(t.T("cli.matriz_escrita", destino));
        }
        else
        {
            salida.WriteLine(matriz);
        }

        return CodigosSalida.Correcto;
    }

    private static int AnadirPendientes(ArgumentosPruebas a, TextWriter salida, Traductor t)
    {
        string? sesion = ResolverSesion(a);
        if (sesion is null || !Directory.Exists(sesion))
        {
            salida.WriteLine(t.T("cli.sin_sesion"));
            return CodigosSalida.Uso;
        }

        IReadOnlyList<ResultadoPrueba> resultados = RegistroResultados.Cargar(sesion);
        FiltroSecretos filtro = CrearFiltro(a);
        InformeResultados informe = GeneradorInforme.Generar(Path.GetFileName(sesion), resultados, filtro, DateTimeOffset.UtcNow, InfoSistema.VersionApp(), InfoSistema.Sistema(), a.Tiene("--solo-lectura"));
        string bloque = filtro.Filtrar(BloquePendientes.Generar(informe, t)).Texto;
        string ruta = RutaPendientes(a);
        int bytes = AnadidorPendientes.Anadir(ruta, bloque);
        salida.WriteLine(t.T("cli.pendientes_anadido", ruta, bytes));
        return CodigosSalida.Correcto;
    }

    private static int Exportar(ArgumentosPruebas a, TextWriter salida, Traductor t)
    {
        string? sesion = ResolverSesion(a);
        if (sesion is null || !Directory.Exists(sesion))
        {
            salida.WriteLine(t.T("cli.sin_sesion"));
            return CodigosSalida.Uso;
        }

        string destino = a.Valor("--destino") ?? sesion.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".zip";
        IReadOnlyList<string> ficheros = ExportadorPaquete.Exportar(sesion, destino, new OpcionesExportacion(a.Tiene("--incluir-registros"), a.Tiene("--incluir-capturas")), CrearFiltro(a));
        salida.WriteLine(t.T("cli.exportado", destino, ficheros.Count));
        return CodigosSalida.Correcto;
    }

    private static int VerificarSello(ArgumentosPruebas a, TextWriter salida, Traductor t)
    {
        string? ruta = a.Posicionales.Count > 0 ? a.Posicionales[0] : null;
        if (ruta is null || !File.Exists(ruta))
        {
            salida.WriteLine(t.T("cli.sin_informe"));
            return CodigosSalida.Uso;
        }

        InformeResultados? informe = GeneradorInforme.DesdeJson(File.ReadAllText(ruta));
        if (informe is null)
        {
            salida.WriteLine(t.T("cli.sin_informe"));
            return CodigosSalida.Uso;
        }

        bool ok = GeneradorInforme.Verificar(informe);
        salida.WriteLine(ok ? t.T("cli.sello_ok") : t.T("cli.sello_no"));
        return ok ? CodigosSalida.Correcto : CodigosSalida.Fallo;
    }
}
