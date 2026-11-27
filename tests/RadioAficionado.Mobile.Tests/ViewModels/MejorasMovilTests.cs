using System.Text.RegularExpressions;
using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.Tests.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>
/// Pruebas del pulido de Mobile: acentuacion del espanol, refresco automatico del turno, QR, ICS-214 y radiograma, y cifrado de la cola
/// de emergencias y del borrador.
/// </summary>
public sealed class MejorasMovilTests
{
    private const string ClaveColaLocal = "cola-emergencias";
    private const string ClaveBorradorLocal = "borrador-emergencia";

    // ------------------------------------------------------------------ Acentuacion

    [Theory]
    [InlineData("nav.mas", "Más")]
    [InlineData("conexion.contrasena", "Contraseña")]
    [InlineData("estacion.titulo", "Estación compartida")]
    [InlineData("estado.sesionCaducada", "La sesión ha terminado. Inicia sesión de nuevo.")]
    [InlineData("emerg.op.si", "Sí")]
    [InlineData("radio.perfiles.confirmar", "Sí, cambiar")]
    [InlineData("mas.consulta.d", "¿Ya lo he trabajado? Registrar un contacto con un toque.")]
    public void Textos_Espanol_LlevaTildesYEnie(string clave, string esperado)
    {
        // Arrange
        string? texto = TextosMovil.De(clave, "es");

        // Act
        string? resultado = texto;

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public void Textos_Espanol_NoQuedanPalabrasComunesSinAcentuar()
    {
        // Arrange
        Regex sinAcento = new(@"\b(?:Estacion|estacion|Contrasena|contrasena|Sesion|sesion|Conexion|conexion|Telefono|telefono|Version|version|Senal|senal|Numero|numero|Todavia|todavia|Descripcion|Ubicacion|Direccion|Operacion|Transmision|transmision|Invitacion|invitacion|Aprobacion|aprobacion|Mas|mas|Pais|Codigo|codigo|Funcion|funcion|Rapida|rapida|Ultimo|ultimo|Linea|linea|lineas|Dias|dano|danos|Danos|Aun|aun|Evaluacion)\b", RegexOptions.CultureInvariant);

        // Act
        List<string> culpables = TextosMovil.Claves
            .Where(c => sinAcento.IsMatch(TextosMovil.De(c, "es") ?? string.Empty))
            .ToList();

        // Assert
        culpables.Should().BeEmpty();
    }

    [Fact]
    public void Textos_Espanol_LasPreguntasLlevanSignoDeApertura()
    {
        // Arrange
        List<string> sinApertura = new();

        // Act
        foreach (string clave in TextosMovil.Claves)
        {
            string texto = TextosMovil.De(clave, "es") ?? string.Empty;
            if (texto.Count(c => c == '?') != texto.Count(c => c == '¿'))
            {
                sinApertura.Add(clave);
            }
        }

        // Assert
        sinApertura.Should().BeEmpty();
    }

    [Fact]
    public void Textos_Ingles_ConservaLasClavesYLosMarcadores()
    {
        // Arrange
        string[] claves = { "estado.sinConexion", "conexion.error.bloqueado", "emerg.error.revisar", "estacion.posicion.cola" };

        // Act
        bool todosIguales = claves.All(c => Regex.Matches(TextosMovil.De(c, "es")!, @"\{\d\}").Count == Regex.Matches(TextosMovil.De(c, "en")!, @"\{\d\}").Count);

        // Assert
        todosIguales.Should().BeTrue();
    }

    // ------------------------------------------------------------------ Estacion: refresco del turno y QR

    private static EstadoEstacionDto Turno(string? titular = null, params string[] cola)
        => new(titular, cola, false, null, false, true, false, Array.Empty<string>());

    private static EstacionMiembroDto Operador()
        => new("p1", "EA4P", "Operador", "Activo", new[] { "VerEstado", "Transmitir" }, true, true);

    private sealed class EntornoTurno
    {
        public Mock<IServicioEstacionMovil> Servicio { get; } = new();

        public RelojManual Reloj { get; } = new();

        public SesionFalsa Sesion { get; } = new();

        public TextosMovil Textos { get; } = new();

        public int Consultas { get; private set; }

        public ResultadoApi<EstadoEstacionDto> Respuesta { get; set; } = new(EstadoApi.Ok, Turno("u2"));

        public PanelEstacionMobileViewModel Panel { get; }

        public EntornoTurno(IEscanerQr? escaner = null)
        {
            Servicio.Setup(s => s.ListarMisAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ResultadoApi<IReadOnlyList<EstacionMiembroDto>>(EstadoApi.Ok, new[] { Operador() }));
            Servicio.Setup(s => s.ObtenerEstadoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    Consultas++;
                    return Respuesta;
                });
            Panel = new PanelEstacionMobileViewModel(Servicio.Object, Sesion, new RelayFalso(), Textos, new HiloUiInmediato(), escaner, Reloj);
        }
    }

    [Fact]
    public async Task Estacion_Refresco_ConsultaElTurnoCadaIntervaloYActualizaElTitular()
    {
        // Arrange
        EntornoTurno e = new();
        await e.Panel.ActualizarAsync();
        int inicial = e.Consultas;
        e.Panel.IniciarRefresco();
        e.Respuesta = new ResultadoApi<EstadoEstacionDto>(EstadoApi.Ok, Turno("u9"));

        // Act
        e.Reloj.Avanzar(PanelEstacionMobileViewModel.IntervaloRefresco);

        // Assert
        e.Consultas.Should().Be(inicial + 1);
        e.Panel.TurnoTexto.Should().Contain("u9");
    }

    [Fact]
    public async Task Estacion_Refresco_IniciarDosVecesSoloCreaUnTemporizador()
    {
        // Arrange
        EntornoTurno e = new();
        await e.Panel.ActualizarAsync();

        // Act
        e.Panel.IniciarRefresco();
        e.Panel.IniciarRefresco();

        // Assert
        e.Reloj.Activos.Should().Be(1);
        e.Panel.RefrescoActivo.Should().BeTrue();
    }

    [Fact]
    public async Task Estacion_Refresco_DetenerYDisposeParanElTemporizador()
    {
        // Arrange
        EntornoTurno e = new();
        await e.Panel.ActualizarAsync();
        e.Panel.IniciarRefresco();

        // Act
        e.Panel.DetenerRefresco();
        e.Panel.IniciarRefresco();
        e.Panel.Dispose();

        // Assert
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        e.Reloj.Activos.Should().Be(0);
        e.Panel.RefrescoActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Estacion_Refresco_SinEstacionElegidaNoConsulta()
    {
        // Arrange
        EntornoTurno e = new();

        // Act
        await e.Panel.RefrescarTurnoSilenciosoAsync();

        // Assert
        e.Consultas.Should().Be(0);
    }

    [Fact]
    public async Task Estacion_Refresco_Fallido_MantieneElUltimoEstadoYAvisaSinBorrarErrores()
    {
        // Arrange
        EntornoTurno e = new();
        await e.Panel.ActualizarAsync();
        string turnoAntes = e.Panel.TurnoTexto;
        e.Respuesta = new ResultadoApi<EstadoEstacionDto>(EstadoApi.Red);

        // Act
        await e.Panel.RefrescarTurnoSilenciosoAsync();

        // Assert
        e.Panel.TurnoDesactualizado.Should().BeTrue();
        e.Panel.TurnoAvisoTexto.Should().Be(e.Textos["estacion.turno.desactualizado"]);
        e.Panel.TurnoTexto.Should().Be(turnoAntes);
        e.Panel.ErrorTexto.Should().BeEmpty("el refresco de fondo no molesta con errores");
    }

    [Fact]
    public async Task Estacion_Refresco_RecuperaTrasUnFallo_QuitaElAviso()
    {
        // Arrange
        EntornoTurno e = new();
        await e.Panel.ActualizarAsync();
        e.Respuesta = new ResultadoApi<EstadoEstacionDto>(EstadoApi.Red);
        await e.Panel.RefrescarTurnoSilenciosoAsync();
        e.Respuesta = new ResultadoApi<EstadoEstacionDto>(EstadoApi.Ok, Turno("u5"));

        // Act
        await e.Panel.RefrescarTurnoSilenciosoAsync();

        // Assert
        e.Panel.TurnoDesactualizado.Should().BeFalse();
        e.Panel.TurnoAvisoTexto.Should().BeEmpty();
        e.Panel.TurnoTexto.Should().Contain("u5");
    }

    private static IEscanerQr EscanerQueDevuelve(string? texto)
    {
        Mock<IEscanerQr> escaner = new();
        escaner.SetupGet(x => x.Disponible).Returns(true);
        escaner.Setup(x => x.EscanearAsync(It.IsAny<CancellationToken>())).ReturnsAsync(texto);
        return escaner.Object;
    }

    [Fact]
    public async Task Estacion_Escanear_QrValido_AvisaDeQueFaltaAceptarElAvisoLegal()
    {
        // Arrange
        EntornoTurno e = new(EscanerQueDevuelve("https://ham.ejemplo.test/x?codigo=ABCD1234"));

        // Act
        await e.Panel.EscanearAsync();

        // Assert
        e.Panel.Mensaje.Should().Be(e.Textos["estacion.qr.leido"]);
        e.Panel.ErrorTexto.Should().BeEmpty();
    }

    [Fact]
    public async Task Estacion_Escanear_QrQueNoEsUnaInvitacion_MuestraErrorClaro()
    {
        // Arrange
        EntornoTurno e = new(EscanerQueDevuelve("hola"));

        // Act
        await e.Panel.EscanearAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.codigo"]);
        e.Panel.Mensaje.Should().BeEmpty();
    }

    [Fact]
    public async Task Estacion_Escanear_QrDeOtroServidor_NoLoAcepta()
    {
        // Arrange
        EntornoTurno e = new(EscanerQueDevuelve("https://otro.ejemplo.test/x?codigo=ABCD1234"));

        // Act
        await e.Panel.EscanearAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.servidorDistinto"]);
    }

    [Fact]
    public async Task Estacion_Escanear_PermisoDeCamaraDenegado_MuestraErrorSinLanzar()
    {
        // Arrange
        Mock<IEscanerQr> escaner = new();
        escaner.SetupGet(x => x.Disponible).Returns(true);
        escaner.Setup(x => x.EscanearAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new UnauthorizedAccessException());
        EntornoTurno e = new(escaner.Object);

        // Act
        await e.Panel.EscanearAsync();

        // Assert
        e.Panel.ErrorTexto.Should().Be(e.Textos["estacion.error.camara"]);
    }

    [Fact]
    public async Task Estacion_Escanear_Cancelado_NoCambiaNada()
    {
        // Arrange
        EntornoTurno e = new(EscanerQueDevuelve(null));

        // Act
        await e.Panel.EscanearAsync();

        // Assert
        e.Panel.CodigoInvitacion.Should().BeEmpty();
        e.Panel.ErrorTexto.Should().BeEmpty();
    }

    // ------------------------------------------------------------------ Emergencias: ICS-214 y radiograma

    [Fact]
    public void Formularios_Ics214YRadiograma_Existen()
    {
        // Arrange
        string[] codigos = { "ICS-214", "RADIOGRAMA" };

        // Act
        IEnumerable<FormularioEmergenciaMovil?> formularios = codigos.Select(FormulariosEmergenciaMovil.Buscar);

        // Assert
        formularios.Should().OnlyContain(f => f != null);
    }

    [Fact]
    public void Formularios_Nuevos_TodasLasEtiquetasYOpcionesTienenTextoEnEsYEn()
    {
        // Arrange
        List<string> claves = new();
        foreach (string codigo in new[] { "ICS-214", "RADIOGRAMA" })
        {
            FormularioEmergenciaMovil f = FormulariosEmergenciaMovil.Buscar(codigo)!;
            claves.Add(f.Titulo("es"));
            claves.Add(f.Titulo("en"));
            claves.Add(f.Descripcion("es"));
            claves.Add(f.Descripcion("en"));
            foreach (CampoFormularioMovil c in f.Campos)
            {
                claves.Add(c.Etiqueta("es"));
                claves.Add(c.Etiqueta("en"));
                claves.AddRange((c.Opciones ?? Array.Empty<string>()).SelectMany(o => new[] { c.EtiquetaOpcion(o, "es"), c.EtiquetaOpcion(o, "en") }));
            }
        }

        // Act
        List<string> sinTexto = claves.Where(string.IsNullOrWhiteSpace).ToList();

        // Assert
        sinTexto.Should().BeEmpty();
    }

    [Fact]
    public void Formularios_Ics214_ExigeIncidentePeriodoNombreActividadesYPreparador()
    {
        // Arrange
        FormularioEmergenciaMovil f = FormulariosEmergenciaMovil.Buscar("ICS-214")!;

        // Act
        IReadOnlyList<string> errores = FormulariosEmergenciaMovil.Validar(f, new Dictionary<string, string>(), out _);

        // Assert
        errores.Should().BeEquivalentTo("incidente", "periodo_desde", "nombre", "actividades", "preparado_por");
    }

    [Fact]
    public void Formularios_Radiograma_PrecedenciaFueraDeLaListaEsError()
    {
        // Arrange
        FormularioEmergenciaMovil f = FormulariosEmergenciaMovil.Buscar("RADIOGRAMA")!;
        Dictionary<string, string> valores = ValoresRadiograma();
        valores["precedencia"] = "urgentisimo";

        // Act
        IReadOnlyList<string> errores = FormulariosEmergenciaMovil.Validar(f, valores, out _);

        // Assert
        errores.Should().Equal("precedencia");
    }

    private static Dictionary<string, string> ValoresRadiograma() => new()
    {
        ["precedencia"] = "emergencia",
        ["estacion_origen"] = "EA4ABC",
        ["palabras"] = "12",
        ["lugar_origen"] = "Madrid",
        ["hora"] = "12:30",
        ["fecha"] = "2026-11-27",
        ["destinatario"] = "Proteccion Civil",
        ["texto"] = "Carretera cortada en el km 14",
        ["firma"] = "EA4ABC"
    };

    [Fact]
    public async Task Emergencias_EnviarRadiograma_SeEncolaConSusCampos()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        ColaEmergenciasMovil cola = new(almacen, new RelojManual());
        PanelEmergenciasMobileViewModel panel = new(cola, new ApiFalsa(), new RelayFalso { Estado = EstadoConexionRelay.Desconectado }, new TextosMovil(), new HiloUiInmediato());
        panel.FormularioElegido = panel.Formularios.Single(f => f.Codigo == "RADIOGRAMA");
        Dictionary<string, string> valores = ValoresRadiograma();
        foreach (CampoItem c in panel.Campos)
        {
            if (!valores.TryGetValue(c.Id, out string? v))
            {
                continue;
            }

            if (c.EsLista)
            {
                c.OpcionElegida = c.Opciones.Single(o => o.Valor == v);
            }
            else
            {
                c.Valor = v;
            }
        }

        // Act
        await panel.EnviarAsync();

        // Assert
        cola.Mensajes.Should().ContainSingle().Which.Formulario.Should().Be("RADIOGRAMA");
        cola.Mensajes[0].Campos["precedencia"].Should().Be("emergencia");
    }

    // ------------------------------------------------------------------ Cifrado

    private static async Task<ProtectorDatosMovil> ProtectorActivoAsync(IAlmacenSeguroCredencial almacen)
    {
        ProtectorDatosMovil protector = new(almacen);
        await protector.InicializarAsync();
        return protector;
    }

    private static Dictionary<string, string> CamposCheckIn() => new() { ["indicativo"] = "EA4SECRETO", ["lugar"] = "Calle Falsa 123", ["estado"] = "operativo" };

    [Fact]
    public async Task Protector_ProtegerYDesproteger_DevuelveElTextoOriginalYNoContieneElClaro()
    {
        // Arrange
        ProtectorDatosMovil protector = await ProtectorActivoAsync(new AlmacenSeguroEnMemoria());

        // Act
        string protegido = protector.Proteger("EA4SECRETO ñandú");

        // Assert
        protegido.Should().StartWith(ProtectorDatosMovil.Prefijo).And.NotContain("EA4SECRETO");
        protector.Desproteger(protegido).Should().Be("EA4SECRETO ñandú");
    }

    [Fact]
    public async Task Protector_DosCifradosDelMismoTexto_SonDistintos()
    {
        // Arrange
        ProtectorDatosMovil protector = await ProtectorActivoAsync(new AlmacenSeguroEnMemoria());

        // Act
        string a = protector.Proteger("igual");
        string b = protector.Proteger("igual");

        // Assert
        a.Should().NotBe(b);
    }

    [Fact]
    public async Task Protector_DatoAlteradoOClaveDistinta_NoSeAbre()
    {
        // Arrange
        ProtectorDatosMovil uno = await ProtectorActivoAsync(new AlmacenSeguroEnMemoria());
        ProtectorDatosMovil otro = await ProtectorActivoAsync(new AlmacenSeguroEnMemoria());
        string protegido = uno.Proteger("secreto");
        string alterado = protegido[..^3] + (protegido.EndsWith("AAA", StringComparison.Ordinal) ? "BBB" : "AAA");

        // Act
        string? conOtraClave = otro.Desproteger(protegido);
        string? alteradoAbierto = uno.Desproteger(alterado);

        // Assert
        conOtraClave.Should().BeNull();
        alteradoAbierto.Should().BeNull();
    }

    [Fact]
    public async Task Protector_TextoEnClaro_SeDevuelveTalCual()
    {
        // Arrange
        ProtectorDatosMovil protector = await ProtectorActivoAsync(new AlmacenSeguroEnMemoria());

        // Act
        string? resultado = protector.Desproteger("[{\"a\":1}]");

        // Assert
        resultado.Should().Be("[{\"a\":1}]");
    }

    [Fact]
    public async Task Protector_SinAlmacenSeguro_QuedaInactivoYNoCifra()
    {
        // Arrange
        ProtectorDatosMovil protector = new(new AlmacenSeguroEnMemoria { DisponibleSimulado = false });

        // Act
        bool activo = await protector.InicializarAsync();

        // Assert
        activo.Should().BeFalse();
        protector.Inicializado.Should().BeTrue();
        protector.Proteger("texto").Should().Be("texto");
    }

    [Fact]
    public async Task Protector_ReutilizaLaClaveGuardadaEnElAlmacenSeguro()
    {
        // Arrange
        AlmacenSeguroEnMemoria seguro = new();
        ProtectorDatosMovil primero = await ProtectorActivoAsync(seguro);
        string protegido = primero.Proteger("persistente");

        // Act
        ProtectorDatosMovil segundo = await ProtectorActivoAsync(seguro);

        // Assert
        segundo.Desproteger(protegido).Should().Be("persistente");
        seguro.Contenido.Should().HaveCount(1);
    }

    [Fact]
    public async Task Cola_ConProtector_GuardaCifradoYSeRecuperaEnUnaColaNueva()
    {
        // Arrange
        AlmacenSeguroEnMemoria seguro = new();
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil cola = new(local, new RelojManual(), new ProtectorDatosMovil(seguro));
        await cola.InicializarAsync();

        // Act
        cola.Encolar("CHECKIN", CamposCheckIn());
        ColaEmergenciasMovil reabierta = new(local, new RelojManual(), new ProtectorDatosMovil(seguro));
        await reabierta.InicializarAsync();

        // Assert
        local.Contenido[ClaveColaLocal].Should().StartWith(ProtectorDatosMovil.Prefijo).And.NotContain("EA4SECRETO").And.NotContain("Calle Falsa");
        reabierta.Cifrada.Should().BeTrue();
        reabierta.Mensajes.Should().ContainSingle().Which.Campos["indicativo"].Should().Be("EA4SECRETO");
    }

    [Fact]
    public async Task Cola_EncolarAntesDeInicializar_ConservaElMensajeYLoEscribeCifradoAlInicializar()
    {
        // Arrange
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil cola = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));

        // Act
        cola.Encolar("CHECKIN", CamposCheckIn());
        bool escritoAntes = local.Contenido.ContainsKey(ClaveColaLocal);
        await cola.InicializarAsync();

        // Assert
        escritoAntes.Should().BeFalse("sin clave no se escribe nada para no pisar lo cifrado");
        cola.Mensajes.Should().ContainSingle();
        local.Contenido[ClaveColaLocal].Should().StartWith(ProtectorDatosMovil.Prefijo);
    }

    [Fact]
    public async Task Cola_ColaAntiguaEnClaro_SeMigraACifrada()
    {
        // Arrange
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil antigua = new(local, new RelojManual());
        antigua.Encolar("CHECKIN", CamposCheckIn());
        local.Contenido[ClaveColaLocal].Should().Contain("EA4SECRETO");

        // Act
        ColaEmergenciasMovil nueva = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        await nueva.InicializarAsync();

        // Assert
        nueva.Mensajes.Should().ContainSingle();
        local.Contenido[ClaveColaLocal].Should().StartWith(ProtectorDatosMovil.Prefijo).And.NotContain("EA4SECRETO");
    }

    [Fact]
    public async Task Cola_SinAlmacenSeguro_SigueGuardandoEnClaroYNoLoOculta()
    {
        // Arrange
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil cola = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria { DisponibleSimulado = false }));
        await cola.InicializarAsync();

        // Act
        cola.Encolar("CHECKIN", CamposCheckIn());

        // Assert
        cola.Cifrada.Should().BeFalse();
        local.Contenido[ClaveColaLocal].Should().Contain("EA4SECRETO");
        cola.Mensajes.Should().ContainSingle();
    }

    [Fact]
    public async Task Cola_ArchivoCifradoAlterado_ArrancaVaciaSinLanzar()
    {
        // Arrange
        AlmacenSeguroEnMemoria seguro = new();
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil cola = new(local, new RelojManual(), new ProtectorDatosMovil(seguro));
        await cola.InicializarAsync();
        cola.Encolar("CHECKIN", CamposCheckIn());
        local.Guardar(ClaveColaLocal, ProtectorDatosMovil.Prefijo + "AAAA");

        // Act
        ColaEmergenciasMovil reabierta = new(local, new RelojManual(), new ProtectorDatosMovil(seguro));
        await reabierta.InicializarAsync();

        // Assert
        reabierta.Mensajes.Should().BeEmpty();
    }

    [Fact]
    public async Task Cola_Borrador_SeGuardaCifrado()
    {
        // Arrange
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil cola = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        await cola.InicializarAsync();

        // Act
        cola.GuardarBorrador("CHECKIN", CamposCheckIn());

        // Assert
        local.Contenido[ClaveBorradorLocal].Should().StartWith(ProtectorDatosMovil.Prefijo).And.NotContain("EA4SECRETO");
        cola.LeerBorrador("CHECKIN")["indicativo"].Should().Be("EA4SECRETO");
    }

    [Fact]
    public async Task Cola_InicializarDosVeces_NoDuplicaMensajes()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        await cola.InicializarAsync();
        cola.Encolar("CHECKIN", CamposCheckIn());

        // Act
        await cola.InicializarAsync();

        // Assert
        cola.Mensajes.Should().ContainSingle();
    }

    [Fact]
    public async Task Emergencias_PanelConAlmacenSeguro_MuestraQueSeGuardaCifrado()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        TextosMovil textos = new();

        // Act
        PanelEmergenciasMobileViewModel panel = new(cola, new ApiFalsa(), new RelayFalso(), textos, new HiloUiInmediato());
        await panel.InicioCola;

        // Assert
        panel.CifradoActivo.Should().BeTrue();
        panel.CifradoAviso.Should().BeFalse();
        panel.CifradoTexto.Should().Be(textos["emerg.cifrado.activo"]);
    }

    [Fact]
    public async Task Emergencias_PanelSinAlmacenSeguro_AvisaDeQueNoSeCifra()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria { DisponibleSimulado = false }));
        TextosMovil textos = new();

        // Act
        PanelEmergenciasMobileViewModel panel = new(cola, new ApiFalsa(), new RelayFalso(), textos, new HiloUiInmediato());
        await panel.InicioCola;

        // Assert
        panel.CifradoActivo.Should().BeFalse();
        panel.CifradoAviso.Should().BeTrue();
        panel.CifradoTexto.Should().Be(textos["emerg.cifrado.noDisponible"]);
    }

    [Fact]
    public async Task Emergencias_BorradorCifrado_SeRestauraTrasInicializarLaCola()
    {
        // Arrange
        AlmacenSeguroEnMemoria seguro = new();
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil previa = new(local, new RelojManual(), new ProtectorDatosMovil(seguro));
        await previa.InicializarAsync();
        previa.GuardarBorrador("ICS-213", new Dictionary<string, string> { ["asunto"] = "Puente cortado" });
        ColaEmergenciasMovil cola = new(local, new RelojManual(), new ProtectorDatosMovil(seguro));

        // Act
        PanelEmergenciasMobileViewModel panel = new(cola, new ApiFalsa(), new RelayFalso(), new TextosMovil(), new HiloUiInmediato());
        await panel.InicioCola;

        // Assert
        panel.Campos.Single(c => c.Id == "asunto").Valor.Should().Be("Puente cortado");
    }
}
