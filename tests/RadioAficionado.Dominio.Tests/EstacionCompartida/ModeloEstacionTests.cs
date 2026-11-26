using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using Xunit;

namespace RadioAficionado.Dominio.Tests.Estaciones;

public class MatrizPermisosTests
{
    [Theory]
    [InlineData(TipoComandoRig.CambiarFrecuencia, ClaseOrdenEstacion.Frecuencia)]
    [InlineData(TipoComandoRig.CambiarModo, ClaseOrdenEstacion.Modo)]
    [InlineData(TipoComandoRig.CambiarPtt, ClaseOrdenEstacion.Ptt)]
    [InlineData(TipoComandoRig.PedirTurno, ClaseOrdenEstacion.Turno)]
    [InlineData(TipoComandoRig.ObtenerEstado, ClaseOrdenEstacion.Estado)]
    [InlineData(TipoComandoRig.GuardarPerfil, ClaseOrdenEstacion.SoloPropietario)]
    [InlineData(TipoComandoRig.ActivarPerfil, ClaseOrdenEstacion.SoloPropietario)]
    [InlineData(TipoComandoRig.Conectar, ClaseOrdenEstacion.SoloPropietario)]
    [InlineData(TipoComandoRig.Desconectar, ClaseOrdenEstacion.SoloPropietario)]
    [InlineData(TipoComandoRig.SincronizarPolitica, ClaseOrdenEstacion.SoloPropietario)]
    [InlineData(TipoComandoRig.CorteGeneral, ClaseOrdenEstacion.SoloPropietario)]
    [InlineData(TipoComandoRig.DetenerSeguimiento, ClaseOrdenEstacion.SoloPropietario)]
    public void Clasificar_TipoDeComando_DevuelveSuClase(TipoComandoRig tipo, ClaseOrdenEstacion esperada)
    {
        MatrizPermisos.Clasificar(tipo).Should().Be(esperada);
    }

    [Fact]
    public void Clasificar_ValorDesconocido_EsSoloDelPropietario()
    {
        MatrizPermisos.Clasificar((TipoComandoRig)9999).Should().Be(ClaseOrdenEstacion.SoloPropietario);
    }

    [Fact]
    public void Clasificar_TodosLosTiposDelEnumerado_LosQueNoSonSoloPropietarioExigenUnPermiso()
    {
        foreach (TipoComandoRig tipo in Enum.GetValues<TipoComandoRig>())
        {
            ClaseOrdenEstacion clase = MatrizPermisos.Clasificar(tipo);
            if (clase != ClaseOrdenEstacion.SoloPropietario)
            {
                MatrizPermisos.PermisoNecesario(clase).Should().NotBeNull();
            }
        }
    }

    [Theory]
    [InlineData(ClaseOrdenEstacion.Frecuencia)]
    [InlineData(ClaseOrdenEstacion.Modo)]
    [InlineData(ClaseOrdenEstacion.Potencia)]
    [InlineData(ClaseOrdenEstacion.Ptt)]
    [InlineData(ClaseOrdenEstacion.Turno)]
    public void SoloEscucha_NoTienePermisoParaNingunaOrdenDeOperacion(ClaseOrdenEstacion clase)
    {
        IReadOnlySet<PermisoEstacion> permisos = MatrizPermisos.PermisosBase(RolEstacion.SoloEscucha);

        permisos.Contains(MatrizPermisos.PermisoNecesario(clase)!.Value).Should().BeFalse();
    }

    [Fact]
    public void SoloEscucha_PuedeVerEstadoEspectroDecodificacionesYEscucharSdr()
    {
        IReadOnlySet<PermisoEstacion> permisos = MatrizPermisos.PermisosBase(RolEstacion.SoloEscucha);

        permisos.Should().Contain([PermisoEstacion.VerEstado, PermisoEstacion.VerEspectro, PermisoEstacion.VerDecodificaciones, PermisoEstacion.EscucharSdr]);
    }

    [Fact]
    public void Invitado_PuedeTransmitirPeroNoEnviarAudio()
    {
        IReadOnlySet<PermisoEstacion> permisos = MatrizPermisos.PermisosBase(RolEstacion.Invitado);

        permisos.Contains(PermisoEstacion.Transmitir).Should().BeTrue();
        permisos.Contains(PermisoEstacion.EnviarAudio).Should().BeFalse();
    }

    [Fact]
    public void Operador_TieneEnviarAudio()
    {
        MatrizPermisos.PermisosBase(RolEstacion.Operador).Should().Contain(PermisoEstacion.EnviarAudio);
    }

    [Fact]
    public void Personalizado_SinPlantillaNoTienePermisos()
    {
        MatrizPermisos.PermisosBase(RolEstacion.Personalizado).Should().BeEmpty();
    }

    [Fact]
    public void PuedeOperarLaRadio_SoloEscucha_EsFalso()
    {
        MatrizPermisos.PuedeOperarLaRadio(MatrizPermisos.PermisosBase(RolEstacion.SoloEscucha)).Should().BeFalse();
    }

    [Fact]
    public void PuedeOperarLaRadio_Invitado_EsVerdadero()
    {
        MatrizPermisos.PuedeOperarLaRadio(MatrizPermisos.PermisosBase(RolEstacion.Invitado)).Should().BeTrue();
    }
}

public class LimitesOperadorTests
{
    [Fact]
    public void Serializar_RoundTrip_ConservaTodo()
    {
        LimitesOperador original = new(
            [BandaRadio.Banda20m, BandaRadio.Banda40m],
            [ModoOperacion.FT8],
            50,
            true,
            [new FranjaHoraria([DayOfWeek.Monday], new TimeOnly(8, 0), new TimeOnly(22, 30))],
            new CuotasOperador(TransmisionMinutosDia: 30, SesionesDia: 3),
            false);

        LimitesOperador leido = SerializadorLimites.Deserializar(SerializadorLimites.Serializar(original));

        leido.Bandas.Should().Equal(original.Bandas);
        leido.Modos.Should().Equal(original.Modos);
        leido.PotenciaMaximaVatios.Should().Be(50);
        leido.Franjas.Single().Hasta.Should().Be(new TimeOnly(22, 30));
        leido.Cuotas.TransmisionMinutosDia.Should().Be(30);
    }

    [Fact]
    public void Deserializar_JsonDanado_DevuelveLimitesBloqueados()
    {
        LimitesOperador leido = SerializadorLimites.Deserializar("{esto no es json");

        leido.Franjas.Should().NotBeEmpty();
        leido.Franjas.Any(f => f.Contiene(new DateTime(2026, 1, 5, 12, 0, 0))).Should().BeFalse();
    }

    [Fact]
    public void Deserializar_Vacio_DevuelveSinRestricciones()
    {
        SerializadorLimites.Deserializar(string.Empty).Should().Be(LimitesOperador.SinRestricciones);
    }

    [Fact]
    public void Franja_QueCruzaLaMedianoche_ContieneAmbosLados()
    {
        FranjaHoraria f = new([], new TimeOnly(22, 0), new TimeOnly(6, 0));

        f.Contiene(new DateTime(2026, 1, 5, 23, 0, 0)).Should().BeTrue();
        f.Contiene(new DateTime(2026, 1, 6, 5, 59, 0)).Should().BeTrue();
        f.Contiene(new DateTime(2026, 1, 6, 12, 0, 0)).Should().BeFalse();
    }

    [Fact]
    public void Franja_ConDias_SoloAplicaEsosDias()
    {
        FranjaHoraria f = new([DayOfWeek.Saturday], new TimeOnly(9, 0), new TimeOnly(18, 0));

        f.Contiene(new DateTime(2026, 1, 3, 10, 0, 0)).Should().BeTrue();
        f.Contiene(new DateTime(2026, 1, 5, 10, 0, 0)).Should().BeFalse();
    }
}

public class InvitacionEstacionTests
{
    private static readonly DateTimeOffset _t0 = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static (InvitacionEstacion Invitacion, string Codigo) Nueva(int usos = 1)
    {
        (string codigo, string prefijo, string salt, string hash) = GeneradorCodigoInvitacion.Generar();
        return (new InvitacionEstacion { Prefijo = prefijo, Salt = salt, HashCodigo = hash, UsosMaximos = usos, CaducaEn = _t0 + InvitacionEstacion.CaducidadPorDefecto, CreadaEn = _t0 }, codigo);
    }

    [Fact]
    public void Generar_NoGuardaElCodigoEnClaro()
    {
        (InvitacionEstacion invitacion, string codigo) = Nueva();

        invitacion.HashCodigo.Should().NotContain(codigo);
        invitacion.Salt.Should().NotContain(codigo);
        invitacion.Prefijo.Should().Be(codigo[..8]);
    }

    [Fact]
    public void Generar_DosCodigos_SonDistintosYConSalDistinta()
    {
        (InvitacionEstacion a, string ca) = Nueva();
        (InvitacionEstacion b, string cb) = Nueva();

        ca.Should().NotBe(cb);
        a.Salt.Should().NotBe(b.Salt);
    }

    [Fact]
    public void Usar_CodigoCorrecto_ConsumeUnUso()
    {
        (InvitacionEstacion invitacion, string codigo) = Nueva(usos: 2);

        EstadoInvitacion r = invitacion.Usar(codigo, _t0);

        r.Should().Be(EstadoInvitacion.Vigente);
        invitacion.UsosRealizados.Should().Be(1);
    }

    [Fact]
    public void Usar_CodigoIncorrecto_NoConsumeNada()
    {
        (InvitacionEstacion invitacion, _) = Nueva();

        EstadoInvitacion r = invitacion.Usar("codigo-que-no-es", _t0);

        r.Should().Be(EstadoInvitacion.CodigoInvalido);
        invitacion.UsosRealizados.Should().Be(0);
    }

    [Fact]
    public void Usar_Caducada_SeRechazaConMotivo()
    {
        (InvitacionEstacion invitacion, string codigo) = Nueva();

        EstadoInvitacion r = invitacion.Usar(codigo, _t0 + TimeSpan.FromHours(49));

        r.Should().Be(EstadoInvitacion.Caducada);
        invitacion.UsosRealizados.Should().Be(0);
    }

    [Fact]
    public void Usar_Agotada_SeRechazaAlSegundoUso()
    {
        (InvitacionEstacion invitacion, string codigo) = Nueva(usos: 1);
        invitacion.Usar(codigo, _t0);

        EstadoInvitacion r = invitacion.Usar(codigo, _t0);

        r.Should().Be(EstadoInvitacion.Agotada);
        invitacion.UsosRealizados.Should().Be(1);
    }

    [Fact]
    public void Usar_Revocada_SeRechaza()
    {
        (InvitacionEstacion invitacion, string codigo) = Nueva();
        invitacion.Revocada = true;

        invitacion.Usar(codigo, _t0).Should().Be(EstadoInvitacion.Revocada);
    }

    [Fact]
    public void Usar_JustoEnElInstanteDeCaducidad_YaEstaCaducada()
    {
        (InvitacionEstacion invitacion, string codigo) = Nueva();

        invitacion.Usar(codigo, invitacion.CaducaEn).Should().Be(EstadoInvitacion.Caducada);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Verificar_CodigoVacio_EsFalso(string? codigo)
    {
        (InvitacionEstacion invitacion, _) = Nueva();

        GeneradorCodigoInvitacion.Verificar(codigo, invitacion.Salt, invitacion.HashCodigo).Should().BeFalse();
    }

    [Fact]
    public void Verificar_CodigoGigante_EsFalsoSinLanzar()
    {
        (InvitacionEstacion invitacion, _) = Nueva();

        GeneradorCodigoInvitacion.Verificar(new string('a', 100_000), invitacion.Salt, invitacion.HashCodigo).Should().BeFalse();
    }

    [Fact]
    public void Verificar_SalConBase64Danado_EsFalsoSinLanzar()
    {
        GeneradorCodigoInvitacion.Verificar("abcdefghijkl", "###", "###").Should().BeFalse();
    }
}

public class RegistroEncadenadoTests
{
    private static List<EntradaRegistroEstacion> Cadena(int n)
    {
        Guid estacion = Guid.NewGuid();
        List<EntradaRegistroEstacion> lista = new();
        string? hash = null;
        for (int i = 0; i < n; i++)
        {
            EntradaRegistroEstacion e = new()
            {
                EstacionId = estacion,
                UsuarioId = "u" + i,
                ActorHuella = CalculadorHashRegistro.HuellaActor("u" + i),
                Tipo = TipoEventoEstacion.OrdenAceptada,
                Fecha = new DateTimeOffset(2026, 11, 25, 12, 0, i, TimeSpan.Zero),
                Banda = "20m",
                FrecuenciaHz = 14_074_000 + i,
                Detalle = "{}"
            };
            CalculadorHashRegistro.Encadenar(e, hash);
            hash = e.Hash;
            lista.Add(e);
        }

        return lista;
    }

    [Fact]
    public void Verificar_CadenaIntacta_EsIntegra()
    {
        VerificadorCadenaRegistro.Verificar(Cadena(20)).Integra.Should().BeTrue();
    }

    [Fact]
    public void Verificar_ContenidoAlterado_SeDetecta()
    {
        List<EntradaRegistroEstacion> c = Cadena(10);
        c[4].FrecuenciaHz = 7_000_000;

        ResultadoVerificacionRegistro r = VerificadorCadenaRegistro.Verificar(c);

        r.Integra.Should().BeFalse();
        r.IdPrimerFallo.Should().Be(c[4].Id);
        r.Motivo.Should().Be("contenido_alterado");
    }

    [Fact]
    public void Verificar_EntradaBorradaEnElMedio_SeDetecta()
    {
        List<EntradaRegistroEstacion> c = Cadena(10);
        c.RemoveAt(5);

        VerificadorCadenaRegistro.Verificar(c).Motivo.Should().Be("enlace_roto");
    }

    [Fact]
    public void Verificar_EntradasReordenadas_SeDetecta()
    {
        List<EntradaRegistroEstacion> c = Cadena(6);
        (c[2], c[3]) = (c[3], c[2]);

        VerificadorCadenaRegistro.Verificar(c).Integra.Should().BeFalse();
    }

    [Fact]
    public void Verificar_HashRecalculadoPorElAtacante_SeDetectaPorElEnlaceSiguiente()
    {
        List<EntradaRegistroEstacion> c = Cadena(6);
        c[2].PotenciaW = 1000;
        c[2].Hash = CalculadorHashRegistro.Calcular(c[2]);

        VerificadorCadenaRegistro.Verificar(c).Motivo.Should().Be("enlace_roto");
    }

    [Fact]
    public void Verificar_FinalBorrado_SeDetectaConElUltimoHashAnotadoAparte()
    {
        List<EntradaRegistroEstacion> c = Cadena(6);
        string ultimo = c[^1].Hash;
        c.RemoveAt(5);

        VerificadorCadenaRegistro.Verificar(c, ultimo).Motivo.Should().Be("final_distinto");
    }

    [Fact]
    public void Verificar_PrefijoAntiguoBorradoPorRetencion_SigueSiendoIntegra()
    {
        List<EntradaRegistroEstacion> c = Cadena(10);
        c.RemoveRange(0, 4);

        VerificadorCadenaRegistro.Verificar(c).Integra.Should().BeTrue();
    }

    [Fact]
    public void Verificar_ActorAnonimizado_SigueSiendoIntegra()
    {
        List<EntradaRegistroEstacion> c = Cadena(8);
        foreach (EntradaRegistroEstacion e in c)
        {
            e.UsuarioId = null;
        }

        VerificadorCadenaRegistro.Verificar(c).Integra.Should().BeTrue();
    }

    [Fact]
    public void HuellaActor_NoContieneElIdentificador()
    {
        CalculadorHashRegistro.HuellaActor("usuario-123").Should().NotContain("usuario-123");
    }

    [Fact]
    public void Verificar_Vacia_EsIntegra()
    {
        VerificadorCadenaRegistro.Verificar([]).Integra.Should().BeTrue();
    }
}
