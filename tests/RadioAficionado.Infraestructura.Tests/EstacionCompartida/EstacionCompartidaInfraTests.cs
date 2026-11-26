using FluentAssertions;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.EstacionCompartida;
using RadioAficionado.Nativo.Sdr;
using Xunit;

namespace RadioAficionado.Infraestructura.Tests.Estaciones;

internal sealed class RelojDePrueba : TimeProvider
{
    private DateTimeOffset _ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Avanzar(TimeSpan t) => _ahora += t;
}

public sealed class ProveedorInvitacionesSdrEstacionTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-invest-" + Guid.NewGuid().ToString("N"));
    private readonly RelojDePrueba _reloj = new();
    private static readonly LimitesComparticionSdr _porDefecto = new(3, 60, 1_000_000, 20, new[] { new RangoFrecuenciaHz(7_000_000, 7_200_000) });

    public ProveedorInvitacionesSdrEstacionTests()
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

    private ProveedorInvitacionesSdrEstacion Nuevo(IAlmacenInvitacionesEstacion? almacen = null)
        => new(almacen ?? new AlmacenInvitacionesMemoria(), () => _porDefecto, _reloj);

    private AlmacenInvitacionesJson Archivo(Guid estacion) => new(Path.Combine(_carpeta, "invitaciones.json"), estacion, _reloj);

    [Fact]
    public void Crear_Y_Validar_DevuelveLaInvitacionConSusLimites()
    {
        ProveedorInvitacionesSdrEstacion p = Nuevo();
        LimitesComparticionSdr limites = new(2, 30, 500_000, 10, new[] { new RangoFrecuenciaHz(14_000_000, 14_350_000) });

        InvitacionCreadaSdr creada = p.Crear("Ana", TimeSpan.FromHours(2), limites);
        ResultadoValidacionInvitacion r = p.Validar(creada.Token);

        r.Valida.Should().BeTrue();
        r.Invitacion!.Limites.BandasPermitidas.Single().DesdeHz.Should().Be(14_000_000);
        r.Invitacion.Etiqueta.Should().Be("Ana");
        r.Invitacion.Id.Should().Be(creada.Invitacion.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("basura")]
    [InlineData("12345678901234567890")]
    public void Validar_TokenInventado_SeRechaza(string token)
    {
        Nuevo().Validar(token).Valida.Should().BeFalse();
    }

    [Fact]
    public void Validar_TokenConElPrefijoBuenoYElRestoAlterado_SeRechaza()
    {
        ProveedorInvitacionesSdrEstacion p = Nuevo();
        string token = p.Crear("a", TimeSpan.FromHours(1), _porDefecto).Token;

        p.Validar(token[..8] + "ZZZZZZZZZZZZZZZZZZZZZZ").Valida.Should().BeFalse();
    }

    [Fact]
    public void Validar_Caducada_SeRechazaConMotivo()
    {
        ProveedorInvitacionesSdrEstacion p = Nuevo();
        string token = p.Crear("a", TimeSpan.FromMinutes(5), _porDefecto).Token;
        _reloj.Avanzar(TimeSpan.FromMinutes(6));

        ResultadoValidacionInvitacion r = p.Validar(token);

        r.Valida.Should().BeFalse();
        r.Motivo.Should().Contain("caducada");
    }

    [Fact]
    public void Validar_CadaUnionConsumeUnUso_YAlAgotarseSeRechaza()
    {
        AlmacenInvitacionesMemoria almacen = new();
        ProveedorInvitacionesSdrEstacion p = Nuevo(almacen);
        string token = p.Crear("a", TimeSpan.FromHours(1), _porDefecto).Token;
        almacen.Listar().Single().Invitacion.UsosMaximos = 2;

        bool uno = p.Validar(token).Valida;
        bool dos = p.Validar(token).Valida;
        ResultadoValidacionInvitacion tres = p.Validar(token);

        uno.Should().BeTrue();
        dos.Should().BeTrue();
        tres.Valida.Should().BeFalse();
        tres.Motivo.Should().Contain("agotada");
    }

    [Fact]
    public void Revocar_DejaDeFuncionarYAvisa()
    {
        ProveedorInvitacionesSdrEstacion p = Nuevo();
        InvitacionCreadaSdr creada = p.Crear("a", TimeSpan.FromHours(1), _porDefecto);
        string? avisada = null;
        p.InvitacionRevocada += id => avisada = id;

        bool hecho = p.Revocar(creada.Invitacion.Id);

        hecho.Should().BeTrue();
        avisada.Should().Be(creada.Invitacion.Id);
        p.EstaRevocada(creada.Invitacion.Id).Should().BeTrue();
        p.Validar(creada.Token).Motivo.Should().Contain("revocada");
    }

    [Fact]
    public void Revocar_IdDesconocido_DaFalso()
    {
        Nuevo().Revocar(Guid.NewGuid().ToString("N")).Should().BeFalse();
        Nuevo().Revocar("no-es-guid").Should().BeFalse();
    }

    [Fact]
    public void Archivo_LaRevocacionYLosUsosSobrevivenAUnReinicio_YNoSeGuardaElToken()
    {
        Guid estacion = Guid.NewGuid();
        ProveedorInvitacionesSdrEstacion antes = Nuevo(Archivo(estacion));
        InvitacionCreadaSdr creada = antes.Crear("a", TimeSpan.FromHours(5), _porDefecto);
        antes.Validar(creada.Token).Valida.Should().BeTrue();
        antes.Revocar(creada.Invitacion.Id);

        ProveedorInvitacionesSdrEstacion despues = Nuevo(Archivo(estacion));

        despues.Validar(creada.Token).Valida.Should().BeFalse();
        File.ReadAllText(Path.Combine(_carpeta, "invitaciones.json")).Should().NotContain(creada.Token);
    }

    [Fact]
    public void Validar_InvitacionSinPermisoEscucharSdr_SeRechaza()
    {
        AlmacenInvitacionesMemoria almacen = new();
        (string codigo, string prefijo, string salt, string hash) = GeneradorCodigoInvitacion.Generar();
        InvitacionEstacion inv = new() { Prefijo = prefijo, Salt = salt, HashCodigo = hash, UsosMaximos = 5, CaducaEn = _reloj.GetUtcNow().AddHours(1), Rol = RolEstacion.Personalizado };
        almacen.Agregar(new InvitacionConPermisos(inv, new HashSet<PermisoEstacion> { PermisoEstacion.VerEstado }));

        Nuevo(almacen).Validar(codigo).Valida.Should().BeFalse();
    }

    [Fact]
    public void Validar_InvitacionDeLaWebConPermisoYSinLimitesSdr_UsaLosLimitesPorDefecto()
    {
        AlmacenInvitacionesMemoria almacen = new();
        (string codigo, string prefijo, string salt, string hash) = GeneradorCodigoInvitacion.Generar();
        InvitacionEstacion inv = new() { Prefijo = prefijo, Salt = salt, HashCodigo = hash, UsosMaximos = 5, CaducaEn = _reloj.GetUtcNow().AddHours(1), Rol = RolEstacion.SoloEscucha };
        almacen.Agregar(new InvitacionConPermisos(inv, MatrizPermisos.PermisosBase(RolEstacion.SoloEscucha)));

        ResultadoValidacionInvitacion r = Nuevo(almacen).Validar(codigo);

        r.Valida.Should().BeTrue();
        r.Invitacion!.Limites.Should().Be(_porDefecto);
    }

    [Fact]
    public void Listar_SoloMuestraLasVigentesConPermisoDeSdr()
    {
        ProveedorInvitacionesSdrEstacion p = Nuevo();
        InvitacionCreadaSdr viva = p.Crear("viva", TimeSpan.FromHours(1), _porDefecto);
        InvitacionCreadaSdr revocada = p.Crear("revocada", TimeSpan.FromHours(1), _porDefecto);
        p.Crear("corta", TimeSpan.FromMinutes(1), _porDefecto);
        p.Revocar(revocada.Invitacion.Id);
        _reloj.Avanzar(TimeSpan.FromMinutes(2));

        p.Listar().Select(i => i.Id).Should().Equal(viva.Invitacion.Id);
    }

    [Fact]
    public void Crear_DuracionFueraDeRango_Lanza()
    {
        Action a = () => Nuevo().Crear("a", TimeSpan.FromDays(31), _porDefecto);

        a.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ServicioComparticion_ConElProveedorDeEstacion_ElCuartoOyenteSeRechazaYLaRevocacionLoExpulsa()
    {
        FuenteIqSintetica fuente = new(240_000, 7_000_000);
        MotorReceptores motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
        motor.AsignarFuente(fuente);
        ProveedorInvitacionesSdrEstacion proveedor = Nuevo();
        ServicioComparticionSdr servicio = new(proveedor, motor, new PoliticaComparticionSdr(RegionItu.Region1), 3, _reloj);
        InvitacionCreadaSdr creada = proveedor.Crear("sala", TimeSpan.FromHours(1), _porDefecto);

        List<ResultadoComparticionSdr> r = Enumerable.Range(0, 4).Select(i => servicio.Unirse(creada.Token, "c" + i).Resultado).ToList();
        proveedor.Revocar(creada.Invitacion.Id);

        r.Take(3).Should().OnlyContain(x => x.Correcto);
        r[3].Codigo.Should().Be(409);
        servicio.Sesiones.Should().BeEmpty();
    }
}

public class GeneradorQrTests
{
    [Fact]
    public void ReedSolomon_VectorConocidoDeHelloWorld_CoincideConLaNorma()
    {
        byte[] datos = [32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17];

        byte[] ecc = GeneradorQr.CodigosReedSolomon(datos, 10);

        ecc.Should().Equal([196, 35, 39, 119, 235, 215, 231, 226, 93, 23]);
    }

    [Fact]
    public void BitsDeFormato_NivelMMascara0_EsElValorDeLaNorma()
    {
        GeneradorQr.BitsDeFormato(0).Should().Be(0b101010000010010);
    }

    [Theory]
    [InlineData(1, 21)]
    [InlineData(14, 21)]
    [InlineData(15, 25)]
    [InlineData(100, 41)]
    [InlineData(213, 57)]
    public void Generar_ElTamanoDependeDeLaVersion(int bytes, int tamanoEsperado)
    {
        bool[,] m = GeneradorQr.Generar(new string('a', bytes));

        m.GetLength(0).Should().Be(tamanoEsperado);
    }

    [Fact]
    public void Generar_ContieneLosTresPatronesDeBusquedaYLaTemporizacion()
    {
        bool[,] m = GeneradorQr.Generar("https://ham.felcos.es/EstacionCompartida/Unirse?codigo=abc");
        int n = m.GetLength(0);

        foreach ((int fila, int col) in new[] { (0, 0), (0, n - 7), (n - 7, 0) })
        {
            m[fila, col].Should().BeTrue();
            m[fila + 3, col + 3].Should().BeTrue();
            m[fila + 1, col + 1].Should().BeFalse();
            m[fila, col + 6].Should().BeTrue();
        }

        for (int i = 8; i < n - 8; i++)
        {
            m[6, i].Should().Be(i % 2 == 0);
            m[i, 6].Should().Be(i % 2 == 0);
        }

        m[n - 8, 8].Should().BeTrue();
    }

    [Fact]
    public void Generar_EsDeterminista()
    {
        bool[,] a = GeneradorQr.Generar("mismo texto");
        bool[,] b = GeneradorQr.Generar("mismo texto");

        a.Cast<bool>().SequenceEqual(b.Cast<bool>()).Should().BeTrue();
    }

    [Fact]
    public void Generar_TextosDistintos_DanMatricesDistintas()
    {
        bool[,] a = GeneradorQr.Generar("texto uno");
        bool[,] b = GeneradorQr.Generar("texto dos");

        a.Cast<bool>().SequenceEqual(b.Cast<bool>()).Should().BeFalse();
    }

    [Fact]
    public void Generar_ConMasDe213Bytes_Lanza()
    {
        Action a = () => GeneradorQr.Generar(new string('x', 214));

        a.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Generar_TextoNulo_Lanza()
    {
        Action a = () => GeneradorQr.Generar(null!);

        a.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Generar_ConAcentosYEmoji_UsaUtf8SinLanzar()
    {
        bool[,] m = GeneradorQr.Generar("estación compartida ñ 📻");

        m.GetLength(0).Should().BeGreaterThanOrEqualTo(21);
    }

    [Fact]
    public void GenerarSvg_NoLlevaColoresFijosYEscapaElTitulo()
    {
        string svg = GeneradorQr.GenerarSvg("hola", "<script>");

        svg.Should().Contain("class=\"qr-modulo\"").And.Contain("class=\"qr-fondo\"");
        svg.Should().NotContain("fill=\"#").And.NotContain("<script>");
        svg.Should().Contain("&lt;script&gt;");
    }

    [Fact]
    public void Generar_LasVersionesDel1Al10SeGeneranSinFallar()
    {
        foreach (int bytes in new[] { 5, 20, 30, 50, 70, 90, 110, 130, 160, 200, 213 })
        {
            Action a = () => GeneradorQr.Generar(new string('q', bytes));

            a.Should().NotThrow();
        }
    }
}

public class LibroEstacionTests
{
    private static readonly DateTimeOffset _t0 = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static EntradaRegistroEstacion E(TipoEventoEstacion tipo, string? usuario, int minutos, int? duracion = null, string? banda = null, string? modo = null)
        => new() { Tipo = tipo, UsuarioId = usuario, Fecha = _t0.AddMinutes(minutos), DuracionS = duracion, Banda = banda, Modo = modo };

    private static Qso Contacto(int minutos, string llamada = "EA2XYZ")
        => Qso.Crear(new Indicativo("EA1ABC"), new Indicativo(llamada), _t0.AddMinutes(minutos), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10", 25);

    private static readonly Dictionary<string, string> _indicativos = new() { ["ana"] = "EA7ANA", ["beto"] = "EA3BET" };

    [Fact]
    public void ReconstruirTurnos_EmparejaInicioYFin_YSumaTransmision()
    {
        List<EntradaRegistroEstacion> registro =
        [
            E(TipoEventoEstacion.TurnoConcedido, "ana", 0),
            E(TipoEventoEstacion.OrdenAceptada, "ana", 1, banda: "Banda20m", modo: "FT8"),
            E(TipoEventoEstacion.TransmisionFin, "ana", 5, duracion: 90),
            E(TipoEventoEstacion.TransmisionFin, "ana", 6, duracion: 30),
            E(TipoEventoEstacion.TurnoTerminado, "ana", 10)
        ];

        TurnoLibro t = LibroEstacion.ReconstruirTurnos(registro, _indicativos).Single();

        t.Indicativo.Should().Be("EA7ANA");
        t.SegundosTransmitidos.Should().Be(120);
        t.Fin.Should().Be(_t0.AddMinutes(10));
        t.Bandas.Should().Equal("Banda20m");
    }

    [Fact]
    public void ReconstruirTurnos_UnTurnoAbierto_QuedaSinFin()
    {
        List<EntradaRegistroEstacion> registro = [E(TipoEventoEstacion.TurnoConcedido, "beto", 0)];

        LibroEstacion.ReconstruirTurnos(registro, _indicativos).Single().Fin.Should().BeNull();
    }

    [Fact]
    public void AtribuirContactos_ElQsoDentroDelTurnoEsDelOperador_YFueraEsDelPropietario()
    {
        List<EntradaRegistroEstacion> registro =
        [
            E(TipoEventoEstacion.TurnoConcedido, "ana", 0),
            E(TipoEventoEstacion.TurnoTerminado, "ana", 10),
            E(TipoEventoEstacion.TurnoConcedido, "beto", 20),
            E(TipoEventoEstacion.TurnoSuspendido, "beto", 30)
        ];
        IReadOnlyList<TurnoLibro> turnos = LibroEstacion.ReconstruirTurnos(registro, _indicativos);

        IReadOnlyList<ContactoAtribuido> r = LibroEstacion.AtribuirContactos([Contacto(5), Contacto(15), Contacto(25)], turnos, "EA1ABC");

        r[0].Indicativo.Should().Be("EA7ANA");
        r[1].UsuarioId.Should().BeNull();
        r[1].Indicativo.Should().Be("EA1ABC");
        r[2].Indicativo.Should().Be("EA3BET");
    }

    [Fact]
    public void ExportarAdif_LlevaOperatorYStationCallsignEnCadaContacto()
    {
        List<EntradaRegistroEstacion> registro = [E(TipoEventoEstacion.TurnoConcedido, "ana", 0), E(TipoEventoEstacion.TurnoTerminado, "ana", 10)];
        IReadOnlyList<ContactoAtribuido> c = LibroEstacion.AtribuirContactos([Contacto(5), Contacto(50)], LibroEstacion.ReconstruirTurnos(registro, _indicativos), "EA1ABC");

        string adif = LibroEstacion.ExportarAdif(c, "EA1ABC");

        adif.Should().Contain("<OPERATOR:6>EA7ANA").And.Contain("<OPERATOR:6>EA1ABC");
        adif.Split("<STATION_CALLSIGN:6>EA1ABC").Length.Should().Be(3);
    }

    [Fact]
    public void ExportarCsv_IncluyeOperadorYContactosPorTurno()
    {
        List<EntradaRegistroEstacion> registro = [E(TipoEventoEstacion.TurnoConcedido, "ana", 0), E(TipoEventoEstacion.TurnoTerminado, "ana", 10)];
        IReadOnlyList<TurnoLibro> turnos = LibroEstacion.ReconstruirTurnos(registro, _indicativos);
        IReadOnlyList<ContactoAtribuido> c = LibroEstacion.AtribuirContactos([Contacto(5), Contacto(6)], turnos, "EA1ABC");

        string csv = LibroEstacion.ExportarCsv(turnos, c);

        csv.Should().StartWith("inicio_utc;fin_utc;operador");
        csv.Should().Contain("\"EA7ANA\"").And.EndWith(";2\r\n".Replace("\r\n", Environment.NewLine));
    }

    [Fact]
    public void Estadisticas_SumaHorasBandasYContactos()
    {
        List<EntradaRegistroEstacion> registro =
        [
            E(TipoEventoEstacion.SesionEntrada, "ana", 0),
            E(TipoEventoEstacion.TurnoConcedido, "ana", 1),
            E(TipoEventoEstacion.OrdenAceptada, "ana", 2, banda: "Banda20m", modo: "FT8"),
            E(TipoEventoEstacion.TransmisionFin, "ana", 5, duracion: 1800),
            E(TipoEventoEstacion.TurnoTerminado, "ana", 20),
            E(TipoEventoEstacion.SesionSalida, "ana", 60),
            E(TipoEventoEstacion.SesionEntrada, "beto", 0)
        ];
        IReadOnlyList<TurnoLibro> turnos = LibroEstacion.ReconstruirTurnos(registro, _indicativos);
        IReadOnlyList<ContactoAtribuido> c = LibroEstacion.AtribuirContactos([Contacto(3)], turnos, "EA1ABC");

        EstadisticasMiembro s = LibroEstacion.Estadisticas("ana", registro, c, _t0.AddMinutes(120));

        s.HorasConectado.Should().Be(1.0);
        s.HorasTransmitidas.Should().Be(0.5);
        s.Contactos.Should().Be(1);
        s.Turnos.Should().Be(1);
        s.Bandas.Should().Equal("Banda20m");
        s.Sesiones.Should().ContainSingle();
    }

    [Fact]
    public void Estadisticas_UnaSesionAbierta_CuentaHastaAhora()
    {
        List<EntradaRegistroEstacion> registro = [E(TipoEventoEstacion.SesionEntrada, "beto", 0)];

        LibroEstacion.Estadisticas("beto", registro, [], _t0.AddHours(2)).HorasConectado.Should().Be(2.0);
    }
}
