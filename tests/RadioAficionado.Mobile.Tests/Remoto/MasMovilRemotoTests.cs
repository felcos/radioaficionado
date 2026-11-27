using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.Tests.Remoto;

/// <summary>Cliente de la API movil de prueba: responde con un guion y guarda las llamadas.</summary>
public sealed class ApiFalsa : IClienteApiMovil
{
    /// <summary>Llamadas hechas (metodo, ruta, cuerpo).</summary>
    public List<(string Metodo, string Ruta, object? Cuerpo)> Llamadas { get; } = new();

    /// <summary>Respuesta a cada llamada (estado y valor).</summary>
    public Func<string, object?, (EstadoApi Estado, object? Valor)> Responder { get; set; } = (_, _) => (EstadoApi.Ok, null);

    /// <inheritdoc />
    public Task<ResultadoApi<T>> GetAsync<T>(string ruta, CancellationToken ct = default)
    {
        Llamadas.Add(("GET", ruta, null));
        return Task.FromResult(Convertir<T>(Responder(ruta, null)));
    }

    /// <inheritdoc />
    public Task<ResultadoApi<T>> PostAsync<T>(string ruta, object? cuerpo, CancellationToken ct = default)
    {
        Llamadas.Add(("POST", ruta, cuerpo));
        return Task.FromResult(Convertir<T>(Responder(ruta, cuerpo)));
    }

    private static ResultadoApi<T> Convertir<T>((EstadoApi Estado, object? Valor) r)
        => r.Estado == EstadoApi.Ok ? new ResultadoApi<T>(EstadoApi.Ok, r.Valor is T v ? v : default) : new ResultadoApi<T>(r.Estado);
}

/// <summary>Manejador HTTP de prueba.</summary>
public sealed class ManejadorHttpFalso : HttpMessageHandler
{
    /// <summary>Peticiones recibidas.</summary>
    public List<HttpRequestMessage> Peticiones { get; } = new();

    /// <summary>Respuesta o excepcion.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Peticiones.Add(request);
        return Task.FromResult(Responder(request));
    }
}

/// <summary>Pruebas de la API movil, la estacion compartida, la cola de emergencias y los servicios en linea del movil.</summary>
public sealed class MasMovilRemotoTests
{
    private static ClienteApiMovil CrearCliente(ManejadorHttpFalso manejador, SesionFalsa? sesion = null)
        => new(new HttpClient(manejador), sesion ?? new SesionFalsa());

    private static HttpResponseMessage Json(HttpStatusCode codigo, string cuerpo)
        => new(codigo) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };

    // ------------------------------------------------------------------ ClienteApiMovil

    [Theory]
    [InlineData("api/movil/estacion/mis", true)]
    [InlineData("https://malo.test/api/movil/x", false)]
    [InlineData("api/movil/../admin", false)]
    [InlineData("api/otra/cosa", false)]
    [InlineData("", false)]
    [InlineData("api/movil/x\\y", false)]
    public void RutaValida_SoloAdmiteLaApiMovilRelativa(string ruta, bool esperado)
    {
        // Act
        bool valida = ClienteApiMovil.RutaValida(ruta);

        // Assert
        valida.Should().Be(esperado);
    }

    [Fact]
    public async Task Get_Correcto_EnviaElTokenDeAccesoYDeserializa()
    {
        // Arrange
        ManejadorHttpFalso manejador = new() { Responder = _ => Json(HttpStatusCode.OK, "{\"titular\":\"u2\",\"cola\":[\"u3\"],\"suspendido\":false,\"corteActivo\":false,\"propietarioPresente\":true,\"modoEstricto\":false,\"conectados\":[]}") };
        ClienteApiMovil cliente = CrearCliente(manejador);

        // Act
        ResultadoApi<EstadoEstacionDto> r = await cliente.GetAsync<EstadoEstacionDto>("api/movil/estacion/p1/estado");

        // Assert
        r.Exito.Should().BeTrue();
        r.Valor!.Titular.Should().Be("u2");
        manejador.Peticiones[0].Headers.Authorization.Should().Be(new AuthenticationHeaderValue("Bearer", "token"));
        manejador.Peticiones[0].RequestUri!.ToString().Should().Be("https://ham.ejemplo.test/api/movil/estacion/p1/estado");
    }

    [Fact]
    public async Task Get_SinSesion_NoLlamaAlServidor()
    {
        // Arrange
        ManejadorHttpFalso manejador = new();
        ClienteApiMovil cliente = CrearCliente(manejador, new SesionFalsa { Servidor = null });

        // Act
        ResultadoApi<EstadoEstacionDto> r = await cliente.GetAsync<EstadoEstacionDto>("api/movil/estacion/p1/estado");

        // Assert
        r.Estado.Should().Be(EstadoApi.SinSesion);
        manejador.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_RutaFueraDeLaApiMovil_NoSeEnviaNiElToken()
    {
        // Arrange
        ManejadorHttpFalso manejador = new();
        ClienteApiMovil cliente = CrearCliente(manejador);

        // Act
        ResultadoApi<object> r = await cliente.GetAsync<object>("https://malo.test/robar");

        // Assert
        r.Estado.Should().Be(EstadoApi.Error);
        manejador.Peticiones.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, EstadoApi.SinSesion)]
    [InlineData(HttpStatusCode.Forbidden, EstadoApi.SinPermiso)]
    [InlineData(HttpStatusCode.Conflict, EstadoApi.Conflicto)]
    [InlineData(HttpStatusCode.Gone, EstadoApi.Caducada)]
    [InlineData(HttpStatusCode.NotImplemented, EstadoApi.NoDisponible)]
    [InlineData(HttpStatusCode.ServiceUnavailable, EstadoApi.Red)]
    [InlineData(HttpStatusCode.InternalServerError, EstadoApi.Error)]
    public async Task Get_CodigosDeError_SeNormalizan(HttpStatusCode codigo, EstadoApi esperado)
    {
        // Arrange
        ManejadorHttpFalso manejador = new() { Responder = _ => new HttpResponseMessage(codigo) };

        // Act
        ResultadoApi<object> r = await CrearCliente(manejador).GetAsync<object>("api/movil/x");

        // Assert
        r.Estado.Should().Be(esperado);
    }

    [Fact]
    public async Task Get_NotFoundSinCuerpoDeLaApi_SeTomaComoFuncionNoDisponibleEnElServidor()
    {
        // Arrange
        ManejadorHttpFalso manejador = new() { Responder = _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("<html>404</html>") } };

        // Act
        ResultadoApi<object> r = await CrearCliente(manejador).GetAsync<object>("api/movil/estacion/mis");

        // Assert
        r.Estado.Should().Be(EstadoApi.NoDisponible);
    }

    [Fact]
    public async Task Get_NotFoundConCodigoDeLaApi_EsNoEncontrado()
    {
        // Arrange
        ManejadorHttpFalso manejador = new() { Responder = _ => Json(HttpStatusCode.NotFound, "{\"codigo\":\"estacion_no_existe\"}") };

        // Act
        ResultadoApi<object> r = await CrearCliente(manejador).GetAsync<object>("api/movil/estacion/x/estado");

        // Assert
        r.Estado.Should().Be(EstadoApi.NoEncontrado);
        r.Codigo.Should().Be("estacion_no_existe");
    }

    [Fact]
    public async Task Get_TooManyRequests_DevuelveLaEsperaSugerida()
    {
        // Arrange
        ManejadorHttpFalso manejador = new()
        {
            Responder = _ =>
            {
                HttpResponseMessage m = new(HttpStatusCode.TooManyRequests);
                m.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(12));
                return m;
            }
        };

        // Act
        ResultadoApi<object> r = await CrearCliente(manejador).GetAsync<object>("api/movil/x");

        // Assert
        r.Estado.Should().Be(EstadoApi.Limitado);
        r.EsperaSegundos.Should().Be(12);
    }

    [Fact]
    public async Task Get_ExcepcionDeRed_DevuelveRedSinLanzar()
    {
        // Arrange
        ManejadorHttpFalso manejador = new() { Responder = _ => throw new HttpRequestException("sin red") };

        // Act
        ResultadoApi<object> r = await CrearCliente(manejador).GetAsync<object>("api/movil/x");

        // Assert
        r.Estado.Should().Be(EstadoApi.Red);
    }

    [Fact]
    public async Task Post_EnviaElCuerpoComoJson()
    {
        // Arrange
        string? cuerpo = null;
        ManejadorHttpFalso manejador = new()
        {
            Responder = peticion =>
            {
                cuerpo = peticion.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
        };

        // Act
        ResultadoApi<object> r = await CrearCliente(manejador).PostAsync<object>("api/movil/estacion/unirse", new SolicitudUnirseEstacionDto("ABCDEFGH", true, true));

        // Assert
        r.Exito.Should().BeTrue();
        cuerpo.Should().Contain("\"codigo\":\"ABCDEFGH\"").And.Contain("\"aceptaAvisoLegal\":true");
    }

    // ------------------------------------------------------------------ Invitaciones

    [Theory]
    [InlineData("ABCD1234", true, "ABCD1234", null)]
    [InlineData("  ABCD-1234_xyz  ", true, "ABCD-1234_xyz", null)]
    [InlineData("https://ham.felcos.es/es/EstacionCompartida/Unirse?codigo=QWERTY12345", true, "QWERTY12345", "ham.felcos.es")]
    [InlineData("https://HAM.felcos.es/EstacionCompartida/Unirse?x=1&codigo=ZXCVBNM1", true, "ZXCVBNM1", "ham.felcos.es")]
    [InlineData("corto", false, "", null)]
    [InlineData("tiene espacios dentro", false, "", null)]
    [InlineData("https://ham.felcos.es/EstacionCompartida/Unirse", false, "", null)]
    [InlineData("https://ham.felcos.es/x?codigo=<script>", false, "", null)]
    [InlineData("", false, "", null)]
    [InlineData(null, false, "", null)]
    public void AnalizadorInvitacion_Analizar_ExtraeElCodigo(string? texto, bool valida, string codigo, string? servidor)
    {
        // Act
        InvitacionAnalizada r = AnalizadorInvitacion.Analizar(texto);

        // Assert
        r.Valida.Should().Be(valida);
        r.Codigo.Should().Be(codigo);
        r.Servidor.Should().Be(servidor);
    }

    [Fact]
    public void AnalizadorInvitacion_TextoDemasiadoLargoOConControl_NoEsValido()
    {
        // Assert
        AnalizadorInvitacion.Analizar(new string('A', AnalizadorInvitacion.LongitudMaxima + 1)).Valida.Should().BeFalse();
        AnalizadorInvitacion.Analizar("ABCD1234\u0000").Valida.Should().BeFalse();
    }

    // ------------------------------------------------------------------ Reglas de la estacion

    private static EstacionMiembroDto Miembro(string rol, string estado, bool aviso, params string[] permisos)
        => new("p1", "EA4P", rol, estado, permisos, aviso, true);

    [Fact]
    public void ReglasEstacion_PuedeTransmitir_ExigePermisoEstadoActivoYAvisoLegal()
    {
        // Assert
        ReglasEstacionMovil.PuedeTransmitir(Miembro("Operador", "Activo", true, "Transmitir")).Should().BeTrue();
        ReglasEstacionMovil.PuedeTransmitir(Miembro("Operador", "Pendiente", true, "Transmitir")).Should().BeFalse();
        ReglasEstacionMovil.PuedeTransmitir(Miembro("Operador", "Activo", false, "Transmitir")).Should().BeFalse();
        ReglasEstacionMovil.PuedeTransmitir(Miembro("Invitado", "Activo", true, "VerEstado")).Should().BeFalse();
    }

    [Fact]
    public void ReglasEstacion_SoloLectura_SoloSinPermisosDeCambioNiTransmision()
    {
        // Assert
        ReglasEstacionMovil.SoloLectura(Miembro("SoloEscucha", "Activo", true, "VerEstado", "EscucharAudio")).Should().BeTrue();
        ReglasEstacionMovil.SoloLectura(Miembro("Invitado", "Activo", true, "CambiarFrecuencia")).Should().BeFalse();
        ReglasEstacionMovil.SoloLectura(Miembro("Operador", "Activo", true, "Transmitir")).Should().BeFalse();
    }

    [Fact]
    public void ReglasEstacion_PosicionEnTurno_DistingueTitularColaYAusente()
    {
        // Arrange
        EstadoEstacionDto estado = new("u1", new[] { "u2", "u3" }, false, null, false, true, false, Array.Empty<string>());

        // Assert
        ReglasEstacionMovil.PosicionEnTurno(estado, "u1").Should().Be(0);
        ReglasEstacionMovil.PosicionEnTurno(estado, "u3").Should().Be(2);
        ReglasEstacionMovil.PosicionEnTurno(estado, "u9").Should().Be(-1);
        ReglasEstacionMovil.PosicionEnTurno(estado, null).Should().Be(-1);
    }

    [Fact]
    public async Task ServicioEstacion_Rutas_CodificanElPropietario()
    {
        // Arrange
        ApiFalsa api = new();
        ServicioEstacionMovil servicio = new(api);

        // Act
        await servicio.PedirTurnoAsync("a/b c");
        await servicio.ObtenerEstadoAsync("p1");
        await servicio.LiberarTurnoAsync("p1");

        // Assert
        api.Llamadas.Select(l => l.Ruta).Should().Equal("api/movil/estacion/a%2Fb%20c/turno/pedir", "api/movil/estacion/p1/estado", "api/movil/estacion/p1/turno/liberar");
    }

    // ------------------------------------------------------------------ Formularios de emergencia

    [Fact]
    public void Formularios_Catalogo_TieneCodigosUnicosYTextosEnEsYEn()
    {
        // Assert
        FormulariosEmergenciaMovil.Todos.Select(f => f.Codigo).Should().OnlyHaveUniqueItems();
        foreach (FormularioEmergenciaMovil f in FormulariosEmergenciaMovil.Todos)
        {
            f.Definicion.Titulo.Should().ContainKeys("es", "en");
            f.Definicion.Descripcion.Should().ContainKeys("es", "en");
            foreach (CampoFormularioMovil c in f.Campos)
            {
                c.Definicion.Etiqueta.Should().ContainKeys("es", "en");
                foreach (string o in c.Opciones ?? Array.Empty<string>())
                {
                    c.EtiquetaOpcion(o, "es").Should().NotBeNullOrWhiteSpace(o);
                    c.EtiquetaOpcion(o, "en").Should().NotBeNullOrWhiteSpace(o);
                }

                if (c.ClaveSugerencia is not null)
                {
                    TextosMovil.De(c.ClaveSugerencia, "es").Should().NotBeNull(c.ClaveSugerencia);
                    TextosMovil.De(c.ClaveSugerencia, "en").Should().NotBeNull(c.ClaveSugerencia);
                }
            }
        }
    }

    [Fact]
    public void Formularios_Validar_ObligatoriosVaciosYOpcionesFueraDeListaDanError()
    {
        // Arrange
        FormularioEmergenciaMovil f = FormulariosEmergenciaMovil.Buscar("CHECKIN")!;
        Dictionary<string, string> valores = new() { ["indicativo"] = "EA4ABC", ["estado"] = "inventado" };

        // Act
        IReadOnlyList<string> errores = FormulariosEmergenciaMovil.Validar(f, valores, out Dictionary<string, string> saneados);

        // Assert
        errores.Should().BeEquivalentTo(new[] { "estado", "hora" });
        saneados.Should().ContainKey("indicativo");
    }

    [Fact]
    public void Formularios_Validar_SaneaControlesYRecortaALaLongitudMaxima()
    {
        // Arrange
        FormularioEmergenciaMovil f = FormulariosEmergenciaMovil.Buscar("ICS-213")!;
        Dictionary<string, string> valores = new()
        {
            ["incidente"] = "Incendio",
            ["para"] = "Jefe\u0007 de red",
            ["de"] = "EA4ABC",
            ["asunto"] = new string('x', 500),
            ["fecha"] = "2026-11-27",
            ["hora"] = "10:30",
            ["aprobado_por"] = "Ana",
            ["mensaje"] = "linea 1\nlinea 2\r\u0000"
        };

        // Act
        IReadOnlyList<string> errores = FormulariosEmergenciaMovil.Validar(f, valores, out Dictionary<string, string> saneados);

        // Assert
        errores.Should().BeEmpty();
        saneados["para"].Should().Be("Jefe de red");
        saneados["asunto"].Should().HaveLength(300);
        saneados["mensaje"].Should().Be("linea 1\nlinea 2");
    }

    [Fact]
    public void Formularios_Buscar_DesconocidoDevuelveNull()
    {
        // Assert
        FormulariosEmergenciaMovil.Buscar("NO-EXISTE").Should().BeNull();
    }

    // ------------------------------------------------------------------ Cola de emergencias

    private static Dictionary<string, string> CheckIn() => new() { ["indicativo"] = "EA4ABC", ["lugar"] = "Plaza", ["estado"] = "operativo" };

    [Fact]
    public void Cola_Encolar_GuardaEnElAlmacenYSobreviveAlReinicio()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        RelojManual reloj = new();
        ColaEmergenciasMovil cola = new(almacen, reloj);

        // Act
        MensajeEmergenciaMovil m = cola.Encolar("CHECKIN", CheckIn());
        ColaEmergenciasMovil recargada = new(almacen, reloj);

        // Assert
        recargada.Mensajes.Should().ContainSingle(x => x.Id == m.Id && x.Estado == EstadoMensajeCola.Pendiente);
        recargada.Pendientes.Should().Be(1);
    }

    [Fact]
    public void Cola_Encolar_FormularioDesconocidoLanza()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());

        // Act
        Action accion = () => cola.Encolar("XXX", CheckIn());

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Cola_ArchivoDanado_ArrancaVacia()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        almacen.Guardar("cola-emergencias", "{no es json");

        // Act
        ColaEmergenciasMovil cola = new(almacen, new RelojManual());

        // Assert
        cola.Mensajes.Should().BeEmpty();
    }

    [Fact]
    public async Task Cola_Procesar_EnviaEnOrdenYMarcaEntregados()
    {
        // Arrange
        RelojManual reloj = new();
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), reloj);
        MensajeEmergenciaMovil primero = cola.Encolar("CHECKIN", CheckIn());
        reloj.Avanzar(TimeSpan.FromSeconds(5));
        MensajeEmergenciaMovil segundo = cola.Encolar("CHECKIN", CheckIn());
        ApiFalsa api = new();

        // Act
        ResultadoColaEmergencia r = await cola.ProcesarAsync(api);

        // Assert
        r.Enviados.Should().Be(2);
        r.Pendientes.Should().Be(0);
        r.Detenida.Should().BeNull();
        api.Llamadas.Select(l => ((EnvioMensajeEmergenciaDto)l.Cuerpo!).Id).Should().Equal(primero.Id, segundo.Id);
        ((EnvioMensajeEmergenciaDto)api.Llamadas[0].Cuerpo!).Origen.Should().Be("movil");
    }

    [Theory]
    [InlineData(EstadoApi.Red)]
    [InlineData(EstadoApi.SinSesion)]
    [InlineData(EstadoApi.NoDisponible)]
    [InlineData(EstadoApi.Limitado)]
    public async Task Cola_Procesar_SinCanal_SeDetieneYNoGastaIntentos(EstadoApi estado)
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        cola.Encolar("CHECKIN", CheckIn());
        cola.Encolar("CHECKIN", CheckIn());
        ApiFalsa api = new() { Responder = (_, _) => (estado, null) };

        // Act
        ResultadoColaEmergencia r = await cola.ProcesarAsync(api);

        // Assert
        r.Detenida.Should().Be(estado);
        r.Enviados.Should().Be(0);
        r.Pendientes.Should().Be(2);
        api.Llamadas.Should().HaveCount(1, "la pasada se detiene en el primer fallo de canal");
        cola.Mensajes.Should().OnlyContain(m => m.Intentos == 0 && m.Estado == EstadoMensajeCola.Pendiente);
    }

    [Fact]
    public async Task Cola_Procesar_Conflicto_SeTomaComoYaRecibido()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        cola.Encolar("CHECKIN", CheckIn());
        ApiFalsa api = new() { Responder = (_, _) => (EstadoApi.Conflicto, null) };

        // Act
        ResultadoColaEmergencia r = await cola.ProcesarAsync(api);

        // Assert
        r.Enviados.Should().Be(1);
        cola.Mensajes[0].Estado.Should().Be(EstadoMensajeCola.Enviado);
    }

    [Fact]
    public async Task Cola_Procesar_ErrorDelServidor_ReintentaYTrasElTopeQuedaFallido()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        MensajeEmergenciaMovil m = cola.Encolar("CHECKIN", CheckIn());
        ApiFalsa api = new() { Responder = (_, _) => (EstadoApi.Error, null) };

        // Act
        ResultadoColaEmergencia ultima = new(0, 0, 0, null);
        for (int i = 0; i < ColaEmergenciasMovil.MaximoIntentos; i++)
        {
            ultima = await cola.ProcesarAsync(api);
        }

        // Assert
        ultima.Fallidos.Should().Be(1);
        cola.Mensajes.Single(x => x.Id == m.Id).Estado.Should().Be(EstadoMensajeCola.Fallido);
        cola.Pendientes.Should().Be(0);
    }

    [Fact]
    public async Task Cola_Procesar_SinPermiso_QuedaFallidoAlMomento()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        cola.Encolar("CHECKIN", CheckIn());
        ApiFalsa api = new() { Responder = (_, _) => (EstadoApi.SinPermiso, null) };

        // Act
        ResultadoColaEmergencia r = await cola.ProcesarAsync(api);

        // Assert
        r.Fallidos.Should().Be(1);
    }

    [Fact]
    public async Task Cola_Procesar_UnMensajeEntregadoNoSeVuelveAEnviar()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        cola.Encolar("CHECKIN", CheckIn());
        ApiFalsa api = new();
        await cola.ProcesarAsync(api);

        // Act
        await cola.ProcesarAsync(api);

        // Assert
        api.Llamadas.Should().HaveCount(1);
    }

    [Fact]
    public async Task Cola_Procesar_DosPasadasAlaVez_SoloUnaEnvia()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        cola.Encolar("CHECKIN", CheckIn());
        TaskCompletionSource<bool> puerta = new();
        ApiFalsaLenta api = new(puerta.Task);

        // Act
        Task<ResultadoColaEmergencia> primera = cola.ProcesarAsync(api);
        ResultadoColaEmergencia segunda = await cola.ProcesarAsync(api);
        puerta.SetResult(true);
        await primera;

        // Assert
        segunda.Enviados.Should().Be(0);
        api.Envios.Should().Be(1);
    }

    private sealed class ApiFalsaLenta(Task puerta) : IClienteApiMovil
    {
        public int Envios { get; private set; }

        public Task<ResultadoApi<T>> GetAsync<T>(string ruta, CancellationToken ct = default) => Task.FromResult(new ResultadoApi<T>(EstadoApi.Ok));

        public async Task<ResultadoApi<T>> PostAsync<T>(string ruta, object? cuerpo, CancellationToken ct = default)
        {
            Envios++;
            await puerta;
            return new ResultadoApi<T>(EstadoApi.Ok);
        }
    }

    [Fact]
    public void Cola_CancelarYReintentar_SoloEnLosEstadosQueCorresponden()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());
        MensajeEmergenciaMovil m = cola.Encolar("CHECKIN", CheckIn());

        // Act
        bool reintentoPendiente = cola.Reintentar(m.Id);
        bool cancelado = cola.Cancelar(m.Id);
        bool cancelarDeNuevo = cola.Cancelar(m.Id);

        // Assert
        reintentoPendiente.Should().BeFalse("solo se reintenta un mensaje fallido");
        cancelado.Should().BeTrue();
        cancelarDeNuevo.Should().BeFalse();
        cola.Pendientes.Should().Be(0);
    }

    [Fact]
    public void Cola_Borrador_SeGuardaPorFormularioYSeBorra()
    {
        // Arrange
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), new RelojManual());

        // Act
        cola.GuardarBorrador("CHECKIN", new Dictionary<string, string> { ["lugar"] = "Plaza" });

        // Assert
        cola.LeerBorrador("CHECKIN").Should().ContainKey("lugar");
        cola.LeerBorrador("DANOS").Should().BeEmpty();
        cola.BorrarBorrador();
        cola.LeerBorrador("CHECKIN").Should().BeEmpty();
    }

    [Fact]
    public void Cola_MasDelMaximo_DescartaPrimeroLosEntregadosMasAntiguos()
    {
        // Arrange
        RelojManual reloj = new();
        ColaEmergenciasMovil cola = new(new AlmacenLocalEnMemoria(), reloj);
        MensajeEmergenciaMovil pendiente = cola.Encolar("CHECKIN", CheckIn());
        for (int i = 0; i < ColaEmergenciasMovil.MaximoGuardados + 5; i++)
        {
            reloj.Avanzar(TimeSpan.FromSeconds(1));
            MensajeEmergenciaMovil m = cola.Encolar("CHECKIN", CheckIn());
            cola.Cancelar(m.Id);
        }

        // Assert
        cola.Mensajes.Count.Should().BeLessThanOrEqualTo(ColaEmergenciasMovil.MaximoGuardados);
        cola.Mensajes.Should().Contain(x => x.Id == pendiente.Id, "un mensaje pendiente nunca se descarta");
    }

    // ------------------------------------------------------------------ Servicios en linea

    [Fact]
    public async Task ConsultaIndicativo_ServidorOfreceDatos_DevuelveExactosSinDatosPrivados()
    {
        // Arrange
        DatosIndicativo datos = new("EA4ABC", "Ana", "Madrid", "Spain", "IN80", 14, 37, null, null, null, "EU", "QRZ", DateTimeOffset.UtcNow, false, "Calle 1", "ana@ejemplo.test");
        ApiFalsa api = new() { Responder = (_, _) => (EstadoApi.Ok, datos) };
        ConsultaIndicativoMovil consulta = new(api, new RelojManual());

        // Act
        ResultadoConsultaIndicativoMovil r = await consulta.ConsultarAsync("ea4abc");

        // Assert
        r.Estado.Should().Be(EstadoConsultaMovil.Exacto);
        r.Datos!.Direccion.Should().BeNull();
        r.Datos.Correo.Should().BeNull();
        api.Llamadas[0].Ruta.Should().Be("api/movil/servicios/indicativo/EA4ABC");
    }

    [Fact]
    public async Task ConsultaIndicativo_ServidorDevuelveDatosAproximados_NoLosMarcaComoExactos()
    {
        // Arrange
        DatosIndicativo datos = new("EA4ABC", null, null, "Spain", null, 14, 37, null, null, null, "EU", "Prefijo", DateTimeOffset.UtcNow, true);
        ApiFalsa api = new() { Responder = (_, _) => (EstadoApi.Ok, datos) };
        ConsultaIndicativoMovil consulta = new(api, new RelojManual());

        // Act
        ResultadoConsultaIndicativoMovil r = await consulta.ConsultarAsync("EA4ABC");

        r.Estado.Should().Be(EstadoConsultaMovil.Aproximado);
    }

    [Fact]
    public async Task ConsultaIndicativo_SinServidor_DeduceElPrefijoComoAproximado()
    {
        // Arrange
        ApiFalsa api = new() { Responder = (_, _) => (EstadoApi.NoDisponible, null) };
        ConsultaIndicativoMovil consulta = new(api, new RelojManual());

        // Act
        ResultadoConsultaIndicativoMovil r = await consulta.ConsultarAsync("EA4ABC");

        // Assert
        r.Estado.Should().Be(EstadoConsultaMovil.Aproximado);
        r.Datos!.Aproximado.Should().BeTrue();
        r.Datos.Pais.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ConsultaIndicativo_Invalido_NoLlamaAlServidor()
    {
        // Arrange
        ApiFalsa api = new();
        ConsultaIndicativoMovil consulta = new(api, new RelojManual());

        // Act
        ResultadoConsultaIndicativoMovil r = await consulta.ConsultarAsync("!!");

        // Assert
        r.Estado.Should().Be(EstadoConsultaMovil.Invalido);
        api.Llamadas.Should().BeEmpty();
    }

    private static SpotActivacion Spot(OrigenSpot origen, string call, long hz, int minutos = 0)
        => new(origen, "REF-1", call, hz, "SSB", new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero).AddMinutes(minutos), null, null, "CQ POTA");

    private sealed class FuenteSpotsFalsa(OrigenSpot origen, RespuestaFuente<IReadOnlyList<SpotActivacion>> respuesta) : IFuenteSpotsActivaciones
    {
        public int Llamadas { get; private set; }

        public RespuestaFuente<IReadOnlyList<SpotActivacion>> Respuesta { get; set; } = respuesta;

        public OrigenSpot Programa => origen;

        public Task<RespuestaFuente<IReadOnlyList<SpotActivacion>>> ObtenerAsync(CancellationToken ct = default)
        {
            Llamadas++;
            return Task.FromResult(Respuesta);
        }
    }

    private sealed class CalendarioFalso(RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> respuesta) : IClienteCalendarioConcursos
    {
        public RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> Respuesta { get; set; } = respuesta;

        public Task<RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>> ObtenerAsync(CancellationToken ct = default) => Task.FromResult(Respuesta);
    }

    private static RespuestaFuente<IReadOnlyList<SpotActivacion>> Ok(params SpotActivacion[] spots)
        => new(ResultadoFuente.Ok, spots);

    [Fact]
    public async Task ServiciosLinea_Spots_UneLasFuentesYLosOrdenaPorHora()
    {
        // Arrange
        FuenteSpotsFalsa pota = new(OrigenSpot.Pota, Ok(Spot(OrigenSpot.Pota, "EA1AAA", 14_285_000, 0)));
        FuenteSpotsFalsa sota = new(OrigenSpot.Sota, Ok(Spot(OrigenSpot.Sota, "EA2BBB", 7_100_000, 5)));
        ServiciosLineaMovil servicio = new(new[] { pota, sota }, new CalendarioFalso(new(ResultadoFuente.Ok, Array.Empty<EntradaCalendarioConcurso>())), new AlmacenLocalEnMemoria(), new RelojManual());

        // Act
        ListaExterna<SpotActivacion> r = await servicio.ObtenerSpotsAsync(true);

        // Assert
        r.DeCopia.Should().BeFalse();
        r.Datos.Select(s => s.Activador).Should().Equal("EA2BBB", "EA1AAA");
        r.ObtenidoUtc.Should().NotBeNull();
    }

    [Fact]
    public async Task ServiciosLinea_Spots_SinRespuesta_OfreceLaCopiaGuardada()
    {
        // Arrange
        FuenteSpotsFalsa pota = new(OrigenSpot.Pota, Ok(Spot(OrigenSpot.Pota, "EA1AAA", 14_285_000)));
        AlmacenLocalEnMemoria almacen = new();
        ServiciosLineaMovil servicio = new(new[] { pota }, new CalendarioFalso(new(ResultadoFuente.Ok, Array.Empty<EntradaCalendarioConcurso>())), almacen, new RelojManual());
        await servicio.ObtenerSpotsAsync(true);
        pota.Respuesta = RespuestaFuente<IReadOnlyList<SpotActivacion>>.Sin(ResultadoFuente.SinRespuesta);

        // Act
        ListaExterna<SpotActivacion> r = await servicio.ObtenerSpotsAsync(true);

        // Assert
        r.DeCopia.Should().BeTrue();
        r.Datos.Should().ContainSingle(s => s.Activador == "EA1AAA");
        r.Resultado.Should().Be(ResultadoFuente.SinRespuesta);
    }

    [Fact]
    public async Task ServiciosLinea_Spots_SinRespuestaNiCopia_DevuelveListaVaciaConElMotivo()
    {
        // Arrange
        FuenteSpotsFalsa pota = new(OrigenSpot.Pota, RespuestaFuente<IReadOnlyList<SpotActivacion>>.Sin(ResultadoFuente.Limitado));
        ServiciosLineaMovil servicio = new(new[] { pota }, new CalendarioFalso(new(ResultadoFuente.Ok, Array.Empty<EntradaCalendarioConcurso>())), new AlmacenLocalEnMemoria(), new RelojManual());

        // Act
        ListaExterna<SpotActivacion> r = await servicio.ObtenerSpotsAsync(true);

        // Assert
        r.Datos.Should().BeEmpty();
        r.Resultado.Should().Be(ResultadoFuente.Limitado);
        r.ObtenidoUtc.Should().BeNull();
    }

    [Fact]
    public async Task ServiciosLinea_Spots_RespetaElIntervaloMinimoSalvoQueSeFuerce()
    {
        // Arrange
        RelojManual reloj = new();
        FuenteSpotsFalsa pota = new(OrigenSpot.Pota, Ok(Spot(OrigenSpot.Pota, "EA1AAA", 14_285_000)));
        ServiciosLineaMovil servicio = new(new[] { pota }, new CalendarioFalso(new(ResultadoFuente.Ok, Array.Empty<EntradaCalendarioConcurso>())), new AlmacenLocalEnMemoria(), reloj);
        await servicio.ObtenerSpotsAsync();

        // Act
        await servicio.ObtenerSpotsAsync();
        reloj.Avanzar(TimeSpan.FromSeconds(10));
        await servicio.ObtenerSpotsAsync();
        await servicio.ObtenerSpotsAsync(true);
        reloj.Avanzar(ServiciosLineaMovil.IntervaloMinimo + TimeSpan.FromSeconds(1));
        await servicio.ObtenerSpotsAsync();

        // Assert
        pota.Llamadas.Should().Be(3);
    }

    [Fact]
    public async Task ServiciosLinea_Concursos_OrdenaPorInicioYUsaCopiaSiFalla()
    {
        // Arrange
        DateTimeOffset t = new(2026, 12, 5, 0, 0, 0, TimeSpan.Zero);
        EntradaCalendarioConcurso tarde = new("b", "CQ WW CW", t.AddDays(10), t.AddDays(11), new[] { "20m" }, new[] { "CW" }, null, "WA7BNM", t, null);
        EntradaCalendarioConcurso pronto = new("a", "ARRL 10m", t, t.AddDays(1), new[] { "10m" }, new[] { "SSB" }, null, "WA7BNM", t, null);
        CalendarioFalso calendario = new(new(ResultadoFuente.Ok, new[] { tarde, pronto }));
        ServiciosLineaMovil servicio = new(Array.Empty<IFuenteSpotsActivaciones>(), calendario, new AlmacenLocalEnMemoria(), new RelojManual());

        // Act
        ListaExterna<EntradaCalendarioConcurso> primera = await servicio.ObtenerConcursosAsync(true);
        calendario.Respuesta = RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>.Sin(ResultadoFuente.NoDisponible);
        ListaExterna<EntradaCalendarioConcurso> segunda = await servicio.ObtenerConcursosAsync(true);

        // Assert
        primera.Datos.Select(c => c.Id).Should().Equal("a", "b");
        segunda.DeCopia.Should().BeTrue();
        segunda.Datos.Should().HaveCount(2);
    }

    [Fact]
    public void ErroresApi_Texto_TraduceTodosLosEstadosEnAmbosIdiomas()
    {
        // Arrange
        TextosMovil textos = new();

        // Act / Assert
        foreach (EstadoApi estado in Enum.GetValues<EstadoApi>().Where(e => e != EstadoApi.Ok))
        {
            textos.Idioma = "es";
            string es = ErroresApiMovil.Texto(textos, estado, 7);
            textos.Idioma = "en";
            string en = ErroresApiMovil.Texto(textos, estado, 7);
            es.Should().NotStartWith("api.error", estado.ToString());
            en.Should().NotStartWith("api.error", estado.ToString());
            es.Should().NotBe(en, estado.ToString());
        }
    }

    [Fact]
    public void EscanerQrNoDisponible_NoOfreceLectura()
    {
        // Arrange
        EscanerQrNoDisponible escaner = new();

        // Assert
        escaner.Disponible.Should().BeFalse();
        escaner.EscanearAsync().GetAwaiter().GetResult().Should().BeNull();
    }

    [Fact]
    public void Ajustes_EscalaYReducirMovimiento_SeNormalizan()
    {
        // Arrange
        AlmacenLocalEnMemoria almacen = new();
        ServicioAjustesMovil ajustes = new(almacen);
        ajustes.Actuales.EscalaPorcentaje = 175;
        ajustes.Actuales.ReducirMovimiento = true;

        // Act
        ajustes.Guardar();

        // Assert
        new ServicioAjustesMovil(almacen).Actuales.EscalaPorcentaje.Should().Be(100, "un valor no admitido vuelve al 100 %");
        new ServicioAjustesMovil(almacen).Actuales.ReducirMovimiento.Should().BeTrue();
    }
}
