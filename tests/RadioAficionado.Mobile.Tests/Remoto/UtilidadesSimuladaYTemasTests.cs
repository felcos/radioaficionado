using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.Remoto;

/// <summary>Utilidades de frecuencia y paleta, radio simulada, textos es/en y reglas de diseno (temas, accesibilidad, i18n) sobre las vistas.</summary>
public sealed partial class UtilidadesSimuladaYTemasTests
{
    // ------------------------------------------------------------------ Frecuencias

    [Theory]
    [InlineData("14.074", true, 14_074_000L)]
    [InlineData("14074", true, 14_074_000L)]
    [InlineData("7.074 MHz", true, 7_074_000L)]
    [InlineData("3573k", true, 3_573_000L)]
    [InlineData("3573 khz", true, 3_573_000L)]
    [InlineData("144.174m", true, 144_174_000L)]
    [InlineData("14.074.000", true, 14_074_000L)]
    [InlineData("14,074,000", true, 14_074_000L)]
    [InlineData("14074000hz", true, 14_074_000L)]
    [InlineData("1.296.200.000", true, 1_296_200_000L)]
    [InlineData("0", false, 0L)]
    [InlineData("-3", false, 0L)]
    [InlineData("1e400", false, 0L)]
    [InlineData("abc", false, 0L)]
    [InlineData("", false, 0L)]
    [InlineData("   ", false, 0L)]
    [InlineData("7000000000", false, 0L)]
    [InlineData("0.001", false, 0L)]
    [InlineData("14..074", false, 0L)]
    public void TryParse_AdmiteMHzKHzYHz_YRechazaLoDemas(string texto, bool valido, long esperado)
    {
        // Act
        bool resultado = AnalizadorFrecuencia.TryParse(texto, out long hz);

        // Assert
        resultado.Should().Be(valido);
        if (valido)
        {
            hz.Should().Be(esperado);
        }
    }

    [Theory]
    [InlineData(14_074_499L, 1000, 14_074_000L)]
    [InlineData(14_074_500L, 1000, 14_075_000L)]
    [InlineData(14_074_123L, 10, 14_074_120L)]
    [InlineData(14_074_123L, 0, 14_074_123L)]
    [InlineData(14_074_123L, 100_000, 14_100_000L)]
    public void Redondear_AlPasoMasCercano(long hz, int paso, long esperado)
    {
        // Act
        long resultado = AnalizadorFrecuencia.Redondear(hz, paso);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData(14_074_000L, "20 m")]
    [InlineData(7_074_000L, "40 m")]
    [InlineData(144_800_000L, "2 m")]
    [InlineData(1_000_000L, "")]
    public void Banda_NombreDeLaBandaDeRadioaficion(long hz, string esperada)
    {
        // Act
        string banda = AnalizadorFrecuencia.Banda(hz);

        // Assert
        banda.Should().Be(esperada);
    }

    [Fact]
    public void Pasos_VanDe10HzA100kHz()
    {
        // Assert
        AnalizadorFrecuencia.PasosHz.Min().Should().Be(10);
        AnalizadorFrecuencia.PasosHz.Max().Should().Be(100_000);
    }

    [Fact]
    public void BandasRapidas_CadaFrecuenciaCaeDentroDeSuBanda()
    {
        // Assert
        AnalizadorFrecuencia.BandasRapidas.Should().OnlyContain(b => AnalizadorFrecuencia.Banda(b.FrecuenciaHz) == b.Nombre);
    }

    // ------------------------------------------------------------------ Paleta

    [Fact]
    public void Paleta_InterpolaEntreParadas()
    {
        // Act
        uint[] tabla = PaletaWaterfall.Construir(new uint[] { 0xFF000000, 0xFFFFFFFF });

        // Assert
        tabla.Should().HaveCount(256);
        tabla[0].Should().Be(0xFF000000);
        tabla[255].Should().Be(0xFFFFFFFF);
        ((tabla[128] >> 8) & 0xFF).Should().BeInRange(126, 130);
    }

    [Fact]
    public void Paleta_SinParadas_NoDibujaNada_YConUnaSolaLaRepite()
    {
        // Act
        uint[] vacia = PaletaWaterfall.Construir(Array.Empty<uint>());
        uint[] una = PaletaWaterfall.Construir(new uint[] { 0xFF123456 });

        // Assert
        vacia.Should().OnlyContain(c => c == 0);
        una.Should().OnlyContain(c => c == 0xFF123456);
    }

    [Theory]
    [InlineData(0.0, 14_000_000L)]
    [InlineData(1.0, 14_099_900L)]
    [InlineData(-5.0, 14_000_000L)]
    [InlineData(9.0, 14_099_900L)]
    public void FrecuenciaDeFraccion_LimitaElToqueAlEspectro(double fraccion, long esperado)
    {
        // Act
        long hz = PaletaWaterfall.FrecuenciaDeFraccion(fraccion, 14_000_000, 100, 1000);

        // Assert
        hz.Should().Be(esperado);
    }

    // ------------------------------------------------------------------ Filtros

    [Theory]
    [InlineData("CQ EA4ABC IN80", true)]
    [InlineData("  cq dx EA4ABC", true)]
    [InlineData("EA4ABC DL1XYZ -10", false)]
    public void FilaDecodificacion_EsCq_ReconoceLlamadasGenerales(string texto, bool esperado)
    {
        // Arrange
        FilaDecodificacion fila = new(DateTime.UtcNow, "FT8", 14_074_000, "20 m", texto, null, 0, 0);

        // Act
        bool cq = fila.EsCq;

        // Assert
        cq.Should().Be(esperado);
    }

    // ------------------------------------------------------------------ Radio simulada

    private static (RadioSimulada Simulada, RelojManual Reloj) CrearSimulada()
    {
        RelojManual reloj = new();
        RadioSimulada simulada = new(reloj);
        return (simulada, reloj);
    }

    private static IReadOnlyDictionary<string, string> Valor(string v) => new Dictionary<string, string> { ["valor"] = v };

    [Fact]
    public async Task Simulada_Conectar_PublicaElEstadoYSeMarcaComoDemo()
    {
        // Arrange
        (RadioSimulada simulada, _) = CrearSimulada();
        EstadoRigRemotoDto? estado = null;
        simulada.EstadoRigRecibido += e => estado = e;

        // Act
        await simulada.ConectarAsync();

        // Assert
        simulada.EsDemo.Should().BeTrue();
        simulada.ServicioDisponible.Should().BeTrue();
        estado.Should().NotBeNull();
        simulada.Soporta("latido-ptt").Should().BeTrue();
    }

    [Fact]
    public async Task Simulada_PttSinLatido_SeSueltaA_Los2Segundos()
    {
        // Arrange
        (RadioSimulada simulada, RelojManual reloj) = CrearSimulada();
        await simulada.ConectarAsync();
        await simulada.EnviarComandoAsync(TipoComandoRig.CambiarPtt, Valor("true"));

        // Act
        reloj.Avanzar(TimeSpan.FromSeconds(1.5));
        bool aun = simulada.UltimoEstadoRig!.Transmitiendo;
        reloj.Avanzar(TimeSpan.FromSeconds(1));

        // Assert
        aun.Should().BeTrue();
        simulada.UltimoEstadoRig!.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task Simulada_PttConLatido_SigueHastaElLimiteDe180s()
    {
        // Arrange
        (RadioSimulada simulada, RelojManual reloj) = CrearSimulada();
        await simulada.ConectarAsync();
        await simulada.EnviarComandoAsync(TipoComandoRig.CambiarPtt, Valor("true"));

        // Act
        for (int i = 0; i < 100; i++)
        {
            reloj.Avanzar(TimeSpan.FromSeconds(1));
            simulada.EnviarLatidoPtt();
        }

        bool aTiempo = simulada.UltimoEstadoRig!.Transmitiendo;
        for (int i = 0; i < 90; i++)
        {
            reloj.Avanzar(TimeSpan.FromSeconds(1));
            simulada.EnviarLatidoPtt();
        }

        // Assert
        aTiempo.Should().BeTrue();
        simulada.UltimoEstadoRig!.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task Simulada_Comandos_ActualizanElEstado()
    {
        // Arrange
        (RadioSimulada simulada, _) = CrearSimulada();
        await simulada.ConectarAsync();

        // Act
        RespuestaRemotoRig frecuencia = await simulada.EnviarComandoAsync(TipoComandoRig.CambiarFrecuencia, Valor("7074000"));
        await simulada.EnviarComandoAsync(TipoComandoRig.CambiarModo, Valor("lsb"));
        await simulada.EnviarComandoAsync(TipoComandoRig.CambiarSplit, Valor("True"));
        await simulada.EnviarComandoAsync(TipoComandoRig.CambiarVfo, Valor("b"));
        RespuestaRemotoRig mala = await simulada.EnviarComandoAsync(TipoComandoRig.CambiarFrecuencia, Valor("-1"));
        RespuestaRemotoRig potenciaMala = await simulada.EnviarComandoAsync(TipoComandoRig.CambiarPotencia, Valor("500"));

        // Assert
        frecuencia.Exitoso.Should().BeTrue();
        simulada.UltimoEstadoRig!.FrecuenciaHz.Should().Be(7_074_000);
        simulada.UltimoEstadoRig.Banda.Should().Be("40 m");
        simulada.UltimoEstadoRig.Modo.Should().Be("LSB");
        simulada.UltimoEstadoRig.SplitActivo.Should().BeTrue();
        simulada.UltimoEstadoRig.VfoActivo.Should().Be('B');
        mala.Exitoso.Should().BeFalse();
        potenciaMala.Exitoso.Should().BeFalse();
    }

    [Fact]
    public async Task Simulada_Perfiles_ListaYElPendienteNoSeActiva()
    {
        // Arrange
        (RadioSimulada simulada, _) = CrearSimulada();
        RespuestaRemotoRig lista = await simulada.EnviarComandoAsync(TipoComandoRig.ListarPerfiles);
        List<PerfilMovil> perfiles = PanelRadioMobileViewModel.LeerPerfiles(lista.Datos!["json"]);

        // Act
        RespuestaRemotoRig pendiente = await simulada.EnviarComandoAsync(
            TipoComandoRig.ActivarPerfil, new Dictionary<string, string> { ["perfilId"] = perfiles.Single(p => !p.Activable).Id.ToString() });
        RespuestaRemotoRig valido = await simulada.EnviarComandoAsync(
            TipoComandoRig.ActivarPerfil, new Dictionary<string, string> { ["perfilId"] = perfiles.First(p => p.Activable && !p.Activo).Id.ToString() });

        // Assert
        perfiles.Should().HaveCount(3);
        pendiente.Exitoso.Should().BeFalse();
        pendiente.CodigoHttp.Should().Be(409);
        valido.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task Simulada_Espectro_SoloSeEmiteSiHaySuscripcion()
    {
        // Arrange
        (RadioSimulada simulada, RelojManual reloj) = CrearSimulada();
        int lineas = 0;
        simulada.LineaEspectroRecibida += _ => lineas++;
        await simulada.ConectarAsync();

        // Act
        reloj.Avanzar(TimeSpan.FromSeconds(2));
        int sinSuscripcion = lineas;
        await simulada.SuscribirEspectroAsync(true, 4);
        reloj.Avanzar(TimeSpan.FromSeconds(2));

        // Assert
        sinSuscripcion.Should().Be(0);
        lineas.Should().BeGreaterThan(0);
        simulada.GenerarLinea().MagnitudesComprimidas.Should().HaveCount(1024);
    }

    [Fact]
    public async Task Simulada_Decodificaciones_SoloSeEmitenSiHaySuscripcion()
    {
        // Arrange
        (RadioSimulada simulada, RelojManual reloj) = CrearSimulada();
        List<MensajeDecodificadoRemotoDto> mensajes = new();
        simulada.MensajeRecibido += mensajes.Add;
        await simulada.ConectarAsync();
        reloj.Avanzar(TimeSpan.FromSeconds(10));
        int antes = mensajes.Count;

        // Act
        await simulada.SuscribirDecodificacionesAsync(true);
        reloj.Avanzar(TimeSpan.FromSeconds(10));

        // Assert
        antes.Should().Be(0);
        mensajes.Should().NotBeEmpty();
        mensajes.Should().OnlyContain(m => !string.IsNullOrWhiteSpace(m.Texto));
    }

    [Fact]
    public async Task Conmutador_SoloReemiteLosEventosDelClienteActivo()
    {
        // Arrange
        RelayFalso real = new();
        (RadioSimulada simulada, _) = CrearSimulada();
        ConmutadorRelay conmutador = new(real, simulada);
        int estados = 0;
        conmutador.EstadoRigRecibido += _ => estados++;

        // Act
        real.EmitirEstado(RelayFalso.EstadoRig(1_000_000));
        await conmutador.UsarDemoAsync(true);
        real.EmitirEstado(RelayFalso.EstadoRig(2_000_000));
        await conmutador.ConectarAsync();

        // Assert
        conmutador.EsDemo.Should().BeTrue();
        estados.Should().BeGreaterThan(1);
        conmutador.UltimoEstadoRig!.FrecuenciaHz.Should().Be(14_074_000);
    }

    // ------------------------------------------------------------------ Textos es / en

    [Fact]
    public void Textos_TodasLasClaves_TienenEspanolEIngles()
    {
        // Act
        List<string> sinTexto = TextosMovil.Claves
            .Where(c => string.IsNullOrWhiteSpace(TextosMovil.De(c, "es")) || string.IsNullOrWhiteSpace(TextosMovil.De(c, "en")))
            .ToList();

        // Assert
        sinTexto.Should().BeEmpty();
    }

    [Fact]
    public void Textos_EspanolEIngles_TienenLosMismosMarcadores()
    {
        // Act
        List<string> desajustadas = TextosMovil.Claves
            .Where(c => Marcadores(TextosMovil.De(c, "es")!) != Marcadores(TextosMovil.De(c, "en")!))
            .ToList();

        // Assert
        desajustadas.Should().BeEmpty();
    }

    private static string Marcadores(string texto) => string.Join(",", MarcadorRegex().Matches(texto).Select(m => m.Value).OrderBy(x => x));

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex MarcadorRegex();

    [Fact]
    public void Textos_ClaveDesconocida_DevuelveLaClave_YElFormatoUsaCulturaInvariante()
    {
        // Arrange
        TextosMovil textos = new();

        // Act
        string desconocida = textos["no.existe"];
        string formato = textos.Formato("conexion.error.bloqueado", 1234);

        // Assert
        desconocida.Should().Be("no.existe");
        formato.Should().Contain("1234");
    }

    [Theory]
    [InlineData("en", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("es", "es")]
    [InlineData("fr", "es")]
    public void Textos_Idioma_SeNormalizaAEsOEn(string entrada, string esperado)
    {
        // Arrange
        TextosMovil textos = new();

        // Act
        textos.Idioma = entrada;

        // Assert
        textos.Idioma.Should().Be(esperado);
    }

    // ------------------------------------------------------------------ Reglas de diseno sobre las vistas

    private static readonly string[] VistasNuevas =
    {
        "PantallaConexionMobile.axaml", "PanelRadioMobile.axaml", "PanelWaterfallMobile.axaml",
        "PanelDecodificacionesMobile.axaml", "AjustesMobile.axaml", "VentanaPrincipalMobile.axaml"
    };

    private static string RaizMobile()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
        {
            directorio = directorio.Parent;
        }

        return Path.Combine(directorio!.FullName, "src", "RadioAficionado.Mobile");
    }

    private static IEnumerable<string> ArchivosFuente(params string[] extensiones)
    {
        string raiz = RaizMobile();
        return Directory.EnumerateFiles(raiz, "*", SearchOption.AllDirectories)
            .Where(f => extensiones.Contains(Path.GetExtension(f)) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));
    }

    private static string Vista(string nombre) => File.ReadAllText(Path.Combine(RaizMobile(), "Vistas", nombre));

    [Fact]
    public void Vistas_NoLlevanColoresFijos_SoloTokensDeTema()
    {
        // Act
        List<string> infracciones = new();
        foreach (string archivo in ArchivosFuente(".axaml", ".cs"))
        {
            string texto = File.ReadAllText(archivo);
            foreach (Match m in ColorHexRegex().Matches(texto))
            {
                infracciones.Add($"{Path.GetFileName(archivo)}: {m.Value}");
            }

            foreach (Match m in ColorCodigoRegex().Matches(texto))
            {
                infracciones.Add($"{Path.GetFileName(archivo)}: {m.Value}");
            }

            if (archivo.EndsWith(".axaml", StringComparison.Ordinal))
            {
                foreach (Match m in ColorNombreRegex().Matches(texto))
                {
                    infracciones.Add($"{Path.GetFileName(archivo)}: {m.Value}");
                }
            }
        }

        // Assert
        infracciones.Should().BeEmpty("los colores salen de los tokens del tema activo (Regla 2)");
    }

    [GeneratedRegex(@"(?<![&\w])#[0-9A-Fa-f]{3,8}\b")]
    private static partial Regex ColorHexRegex();

    [GeneratedRegex(@"Brushes\.\w+|Colors\.\w+|Color\.Parse|Color\.FromRgb|Color\.FromArgb|new Color\(|new SolidColorBrush\(")]
    private static partial Regex ColorCodigoRegex();

    [GeneratedRegex(@"\b(?:Background|Foreground|BorderBrush|Fill|Stroke)=""(?!\{|Transparent"")[A-Za-z]+""")]
    private static partial Regex ColorNombreRegex();

    [Fact]
    public void Vistas_LosRecursosDeTemaUsadosExistenEnElCatalogo()
    {
        // Arrange
        HashSet<string> validos = new(StringComparer.Ordinal);
        foreach (string token in NombresToken.Todos)
        {
            validos.Add(ExportadorTemaAvalonia.ClaveBrush(token));
            validos.Add(ExportadorTemaAvalonia.ClaveColor(token));
        }

        for (int i = 1; i <= PaletaDatos.NumeroDeSeries; i++)
        {
            validos.Add(ExportadorTemaAvalonia.ClaveSerie(i));
        }

        for (int i = 0; i < PaletaDatos.MaximoParadasWaterfall; i++)
        {
            validos.Add(ExportadorTemaAvalonia.ClaveWaterfall(i));
        }

        // Act
        List<string> desconocidos = new();
        foreach (string archivo in ArchivosFuente(".axaml"))
        {
            foreach (Match m in RecursoRegex().Matches(File.ReadAllText(archivo)))
            {
                string nombre = m.Groups[1].Value;
                if (nombre.StartsWith("Tema", StringComparison.Ordinal) && !validos.Contains(nombre))
                {
                    desconocidos.Add($"{Path.GetFileName(archivo)}: {nombre}");
                }
            }
        }

        // Assert
        desconocidos.Should().BeEmpty();
    }

    [GeneratedRegex(@"DynamicResource\s+(\w+)")]
    private static partial Regex RecursoRegex();

    [Fact]
    public void Vistas_TodasLasClavesDeTextoUsadasExisten()
    {
        // Act
        List<string> faltan = new();
        foreach (string nombre in VistasNuevas)
        {
            foreach (Match m in ClaveTextoRegex().Matches(Vista(nombre)))
            {
                if (TextosMovil.De(m.Groups[1].Value, "es") is null)
                {
                    faltan.Add($"{nombre}: {m.Groups[1].Value}");
                }
            }
        }

        // Assert
        faltan.Should().BeEmpty();
    }

    [GeneratedRegex(@"Textos\[([\w\.]+)\]")]
    private static partial Regex ClaveTextoRegex();

    [Fact]
    public void Vistas_NoLlevanTextoVisibleFijo_TodoVieneDeLosTextosTraducidos()
    {
        // Arrange
        string[] permitidos = { "PTT", "...", "FT8" };

        // Act
        List<string> literales = new();
        foreach (string nombre in VistasNuevas)
        {
            foreach (Match m in TextoFijoRegex().Matches(Vista(nombre)))
            {
                string valor = m.Groups[1].Value;
                bool soloSimbolos = Regex.IsMatch(valor, @"^(&#x[0-9A-Fa-f]+;\s*)+$");
                if (!soloSimbolos && !permitidos.Contains(valor))
                {
                    literales.Add($"{nombre}: {valor}");
                }
            }
        }

        // Assert
        literales.Should().BeEmpty("los textos de usuario se traducen (Art. 1)");
    }

    [GeneratedRegex(@"<TextBlock[^>]*?\sText=""([^""{][^""]*)""")]
    private static partial Regex TextoFijoRegex();

    [Fact]
    public void Vistas_LosControlesTactilesMiden_AlMenos44()
    {
        // Act
        List<string> pequenos = new();
        foreach (string nombre in VistasNuevas)
        {
            foreach (Match m in ControlTactilRegex().Matches(Vista(nombre)))
            {
                string etiqueta = m.Value;
                Match altura = Regex.Match(etiqueta, @"MinHeight=""([^""]+)""");
                bool valido = altura.Success && (altura.Groups[1].Value.StartsWith('{') || double.Parse(altura.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) >= 44);
                if (!valido)
                {
                    pequenos.Add($"{nombre}: {etiqueta[..Math.Min(80, etiqueta.Length)]}");
                }
            }
        }

        // Assert
        pequenos.Should().BeEmpty("los objetivos tactiles miden al menos 44 (Regla de accesibilidad)");
    }

    [GeneratedRegex(@"<(?:Button|ToggleButton|ComboBox|TextBox|Slider)\b[^>]*?>", RegexOptions.Singleline)]
    private static partial Regex ControlTactilRegex();

    [Fact]
    public void Vistas_LosBotonesSoloConIconoTienenNombreParaElLectorDePantalla()
    {
        // Act
        List<string> sinNombre = new();
        foreach (string nombre in VistasNuevas)
        {
            foreach (Match m in BotonRegex().Matches(Vista(nombre)))
            {
                string etiqueta = m.Value;
                bool contenidoEstatico = Regex.IsMatch(etiqueta, @"\sContent=""[^{]");
                bool contenidoTraducido = Regex.IsMatch(etiqueta, @"\sContent=""\{Binding Textos\[");
                bool tieneNombre = etiqueta.Contains("AutomationProperties.Name", StringComparison.Ordinal);
                if (!tieneNombre && !(contenidoTraducido && !contenidoEstatico))
                {
                    sinNombre.Add($"{nombre}: {etiqueta[..Math.Min(90, etiqueta.Length)]}");
                }
            }
        }

        // Assert
        sinNombre.Should().BeEmpty();
    }

    [GeneratedRegex(@"<(?:Button|ToggleButton)\b[^>]*?>", RegexOptions.Singleline)]
    private static partial Regex BotonRegex();

    [Fact]
    public void Vistas_ElBotonDePttTieneEstadoAccesibleYMantenerPulsadoEnCodigo()
    {
        // Arrange
        string xaml = Vista("PanelRadioMobile.axaml");
        string codigo = File.ReadAllText(Path.Combine(RaizMobile(), "Vistas", "PanelRadioMobile.axaml.cs"));

        // Assert
        xaml.Should().Contain("x:Name=\"BotonPtt\"").And.Contain("AutomationProperties.Name=\"{Binding PttEstadoTexto}\"");
        codigo.Should().Contain("PointerCaptureLostEvent").And.Contain("PointerReleasedEvent").And.Contain("LostFocus");
    }

    [Fact]
    public void Proyecto_NoReferenciaHardwareLocalNiEscritorio()
    {
        // Act
        string proyecto = File.ReadAllText(Path.Combine(RaizMobile(), "RadioAficionado.Mobile.csproj"));

        // Assert
        proyecto.Should().NotContain("Nativo.Rig").And.NotContain("Nativo.Audio").And.NotContain("RadioAficionado.Escritorio");
    }

    [Fact]
    public void Codigo_NoUsaVarNiRegistraCredenciales()
    {
        // Act
        List<string> infracciones = new();
        foreach (string archivo in ArchivosFuente(".cs").Where(f => f.Contains("Remoto") || f.Contains("ViewModels")))
        {
            string texto = File.ReadAllText(archivo);
            if (VarRegex().IsMatch(texto))
            {
                infracciones.Add(Path.GetFileName(archivo) + ": var");
            }

            foreach (Match m in LogRegex().Matches(texto))
            {
                if (Regex.IsMatch(m.Value, @"(?i)contrasena|password|token|credencial|ticket"))
                {
                    infracciones.Add($"{Path.GetFileName(archivo)}: {m.Value}");
                }
            }
        }

        // Assert
        infracciones.Should().BeEmpty();
    }

    [GeneratedRegex(@"(?<![\w.])var\s+\w+\s*=")]
    private static partial Regex VarRegex();

    [GeneratedRegex(@"_logger\.Log\w+\([^;]*;")]
    private static partial Regex LogRegex();
}
