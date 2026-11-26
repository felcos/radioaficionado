using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Tests.Interoperabilidad;

/// <summary>Analisis de mensajes CQ, indice, duplicados, roster y limitador de avisos.</summary>
public sealed class InteroperabilidadNucleoTests
{
    [Theory]
    [InlineData("CQ EA4ABC IN80", true, ModificadorCq.Ninguno, "EA4ABC", "IN80")]
    [InlineData("CQ DX EA4ABC IN80", true, ModificadorCq.Dx, "EA4ABC", "IN80")]
    [InlineData("CQ POTA W1AW FN31", true, ModificadorCq.Pota, "W1AW", "FN31")]
    [InlineData("CQ SOTA DL1ABC JO31", true, ModificadorCq.Sota, "DL1ABC", "JO31")]
    [InlineData("CQ TEST K1ABC FN42", true, ModificadorCq.Test, "K1ABC", "FN42")]
    [InlineData("CQ EU DL1ABC JO31", true, ModificadorCq.Region, "DL1ABC", "JO31")]
    [InlineData("QRZ EA4ABC", true, ModificadorCq.Ninguno, "EA4ABC", null)]
    [InlineData("EA4ABC DL1ABC -10", false, ModificadorCq.Ninguno, "DL1ABC", null)]
    [InlineData("EA4ABC DL1ABC JO31", false, ModificadorCq.Ninguno, "DL1ABC", "JO31")]
    [InlineData("EA4ABC DL1ABC RR73", false, ModificadorCq.Ninguno, "DL1ABC", null)]
    public void Analizar_MensajeDigital_ExtraeCqOrigenYCuadricula(string texto, bool esCq, ModificadorCq modificador, string origen, string? grid)
    {
        // Act
        MensajeAnalizado resultado = AnalizadorMensajeCq.Analizar(texto);

        // Assert
        resultado.Cq.EsCq.Should().Be(esCq);
        resultado.Cq.Modificador.Should().Be(modificador);
        resultado.Origen.Should().Be(origen);
        resultado.Cuadricula.Should().Be(grid);
    }

    [Fact]
    public void Analizar_CqRegion_ConservaLaRegion()
    {
        // Act
        MensajeAnalizado resultado = AnalizadorMensajeCq.Analizar("CQ NA W1AW FN31");

        // Assert
        resultado.Cq.Region.Should().Be("NA");
    }

    [Fact]
    public void Analizar_TextoVacioONulo_NoEsCq()
    {
        // Act
        MensajeAnalizado nulo = AnalizadorMensajeCq.Analizar(null);
        MensajeAnalizado vacio = AnalizadorMensajeCq.Analizar("   ");

        // Assert
        nulo.Cq.EsCq.Should().BeFalse();
        vacio.Origen.Should().BeNull();
    }

    [Theory]
    [InlineData("EA8/DL1ABC", "EA8")]
    [InlineData("DL1ABC/EA8", "EA8")]
    [InlineData("EA4ABC/P", "EA4ABC")]
    [InlineData("W1AW/4", "W1AW")]
    [InlineData("<EA4ABC>", "EA4ABC")]
    [InlineData("VP9/W1AW", "VP9")]
    public void ParaEntidad_Portables_DevuelveLaParteQueDeterminaLaEntidad(string indicativo, string esperado)
    {
        // Act
        string resultado = NormalizadorPortable.ParaEntidad(indicativo);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public void Indice_EliminarContacto_DejaDeContarlo()
    {
        // Arrange
        (IndiceLogbook indice, _, Qso[] qsos) = AyudantesInterop.CrearIndiceReferencia();

        // Act
        indice.Eliminar(qsos[0].Id);

        // Assert
        indice.IndicativoTrabajado("EA4ABC", null, null).Should().BeFalse();
        indice.TotalContactos.Should().Be(3);
    }

    [Fact]
    public void Indice_DosContactosMismaEntidad_EliminarUnoConservaLaEntidad()
    {
        // Arrange
        ProveedorResolutorEntidades resolutor = new();
        IndiceLogbook indice = new(resolutor);
        Qso uno = AyudantesInterop.CrearQso("EA4ABC", 14.074, ModoOperacion.FT8, "IN80");
        Qso dos = AyudantesInterop.CrearQso("EA5XYZ", 14.074, ModoOperacion.FT8, "IN80");
        indice.Reconstruir(new[] { uno, dos }, new HashSet<Guid>(), false);

        // Act
        indice.Eliminar(uno.Id);

        // Assert
        indice.EntidadTrabajada("EA").Should().BeTrue();
        indice.CuadriculaTrabajada("IN80").Should().BeTrue();
    }

    [Fact]
    public void Indice_RegistrarContactoNuevo_ActualizaSinReconstruirTodo()
    {
        // Arrange
        (IndiceLogbook indice, _, _) = AyudantesInterop.CrearIndiceReferencia();
        Qso nuevo = AyudantesInterop.CrearQso("VK2ABC", 14.074, ModoOperacion.FT8, "QF56");

        // Act
        indice.Registrar(nuevo, confirmado: false);

        // Assert
        indice.EntidadTrabajada("VK").Should().BeTrue();
        indice.TotalContactos.Should().Be(5);
    }

    [Fact]
    public void Indice_Importar1000Contactos_ActualizaIncrementalmente()
    {
        // Arrange
        (IndiceLogbook indice, _, _) = AyudantesInterop.CrearIndiceReferencia();
        int cambios = 0;
        indice.Cambiado += (_, _) => cambios++;

        // Act
        for (int i = 0; i < 1000; i++)
        {
            indice.Registrar(AyudantesInterop.CrearQso("F" + (i % 9 + 1) + (char)('A' + i % 26) + (char)('A' + i / 26 % 26), 7.074, ModoOperacion.FT8), false);
        }

        // Assert
        indice.TotalContactos.Should().Be(1004);
        cambios.Should().Be(1000);
    }

    [Fact]
    public void Indice_ClaveDeEntidad_DistingueSueciaDeSuiza()
    {
        // Arrange: el catalogo interno repite el numero 284 en Suiza y Suecia
        ProveedorResolutorEntidades resolutor = new();
        IndiceLogbook indice = new(resolutor);
        indice.Reconstruir(new[] { AyudantesInterop.CrearQso("HB9ABC", 14.074, ModoOperacion.FT8) }, new HashSet<Guid>(), false);
        EvaluadorNecesidades evaluador = new(indice, resolutor);

        // Act
        NecesidadIndicativo sueca = evaluador.Evaluar("SM5ABC", null, BandaRadio.Banda20m, ModoOperacion.FT8);

        // Assert
        sueca.Categorias.Should().Contain(CategoriaNecesidad.EntidadNueva);
    }

    [Fact]
    public void Detector_MismoIndicativoBandaModoDentroDeLaTolerancia_EsDuplicado()
    {
        // Arrange
        DateTimeOffset hora = DateTimeOffset.UtcNow.AddHours(-2);
        Qso existente = AyudantesInterop.CrearQso("DL1ABC", 14.074, ModoOperacion.FT8, null, hora);

        // Act
        bool dentro = DetectorDuplicados.EsDuplicado(new[] { existente }, "DL1ABC", hora.AddMinutes(4), BandaRadio.Banda20m, ModoOperacion.FT8, TimeSpan.FromMinutes(5));
        bool fuera = DetectorDuplicados.EsDuplicado(new[] { existente }, "DL1ABC", hora.AddMinutes(6), BandaRadio.Banda20m, ModoOperacion.FT8, TimeSpan.FromMinutes(5));

        // Assert
        dentro.Should().BeTrue();
        fuera.Should().BeFalse();
    }

    [Fact]
    public void Detector_OtraBandaOOtroModo_NoEsDuplicado()
    {
        // Arrange
        DateTimeOffset hora = DateTimeOffset.UtcNow.AddHours(-2);
        Qso existente = AyudantesInterop.CrearQso("DL1ABC", 14.074, ModoOperacion.FT8, null, hora);

        // Act
        bool otraBanda = DetectorDuplicados.EsDuplicado(new[] { existente }, "DL1ABC", hora, BandaRadio.Banda40m, ModoOperacion.FT8, TimeSpan.FromMinutes(5));
        bool otroModo = DetectorDuplicados.EsDuplicado(new[] { existente }, "DL1ABC", hora, BandaRadio.Banda20m, ModoOperacion.FT4, TimeSpan.FromMinutes(5));

        // Assert
        otraBanda.Should().BeFalse();
        otroModo.Should().BeFalse();
    }

    [Fact]
    public async Task Detector_UsaElRepositorioParaBuscarCandidatos()
    {
        // Arrange
        DateTimeOffset hora = DateTimeOffset.UtcNow.AddHours(-2);
        Qso existente = AyudantesInterop.CrearQso("DL1ABC", 14.074, ModoOperacion.FT8, null, hora);
        Mock<IRepositorioQso> repositorio = new();
        repositorio.Setup(r => r.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { existente });
        DetectorDuplicados detector = new(repositorio.Object);

        // Act
        bool duplicado = await detector.EsDuplicadoAsync("DL1ABC", hora.AddMinutes(1), BandaRadio.Banda20m, ModoOperacion.FT8, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        duplicado.Should().BeTrue();
    }

    [Fact]
    public async Task Detector_IndicativoInvalido_NoEsDuplicadoYNoLanza()
    {
        // Arrange
        DetectorDuplicados detector = new(new Mock<IRepositorioQso>().Object);

        // Act
        bool duplicado = await detector.EsDuplicadoAsync("???", DateTimeOffset.UtcNow, null, ModoOperacion.FT8, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        duplicado.Should().BeFalse();
    }

    [Fact]
    public void Publicador_UnSuscriptorQueFalla_NoImpideAlOtro()
    {
        // Arrange
        PublicadorQsoGuardado publicador = new();
        int recibidos = 0;
        publicador.QsoGuardado += (_, _) => throw new InvalidOperationException("fallo del suscriptor");
        publicador.QsoGuardado += (_, _) => recibidos++;

        // Act
        publicador.NotificarGuardado(AyudantesInterop.CrearQso("EA4ABC", 14.074, ModoOperacion.FT8));

        // Assert
        recibidos.Should().Be(1);
    }

    [Fact]
    public void Roster_Decodificacion_AparecConEtiquetasDeNecesidad()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);

        // Act
        EstacionRoster estacion = roster.Registrar(AyudantesInterop.Decodificacion("VK2ABC", "CQ DX VK2ABC QF56", reloj.GetUtcNow(), "QF56"));

        // Assert
        estacion.Necesidad.Tiene(CategoriaNecesidad.EntidadNueva).Should().BeTrue();
        estacion.Cq.Modificador.Should().Be(ModificadorCq.Dx);
        roster.Total.Should().Be(1);
    }

    [Fact]
    public void Roster_SinLocalizadorPropio_NoHayDistanciaNiRumbo()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);

        // Act
        EstacionRoster estacion = roster.Registrar(AyudantesInterop.Decodificacion("VK2ABC", "CQ VK2ABC QF56", reloj.GetUtcNow(), "QF56"));

        // Assert
        estacion.DistanciaKm.Should().BeNull();
        estacion.RumboGrados.Should().BeNull();
        estacion.Latitud.Should().NotBeNull();
    }

    [Fact]
    public void Roster_ConLocalizadorPropio_CalculaDistanciaYRumbo()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);
        roster.EstablecerLocalizadorPropio("IN80");

        // Act
        EstacionRoster estacion = roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "CQ DL1ABC JO31", reloj.GetUtcNow(), "JO31"));

        // Assert
        estacion.DistanciaKm.Should().BeInRange(1300, 1600);
        estacion.RumboGrados.Should().BeInRange(0, 360);
    }

    [Fact]
    public void Roster_EstacionSinNuevasDecodificaciones_CaducaALosMinutosConfigurados()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);
        roster.EstablecerCaducidad(15);
        roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "CQ DL1ABC JO31", reloj.GetUtcNow()));

        // Act
        reloj.Avanzar(TimeSpan.FromMinutes(14));
        int antes = roster.ObtenerEstaciones().Count;
        reloj.Avanzar(TimeSpan.FromMinutes(2));
        int despues = roster.ObtenerEstaciones().Count;

        // Assert
        antes.Should().Be(1);
        despues.Should().Be(0);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(500, 120)]
    public void Roster_Caducidad_SeLimitaDe1A120Minutos(int pedida, int efectiva)
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);
        roster.EstablecerCaducidad(pedida);
        roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "CQ DL1ABC", reloj.GetUtcNow()));

        // Act
        reloj.Avanzar(TimeSpan.FromMinutes(efectiva - 1));
        int dentro = roster.ObtenerEstaciones().Count;
        reloj.Avanzar(TimeSpan.FromMinutes(2));
        int fuera = roster.ObtenerEstaciones().Count;

        // Assert
        dentro.Should().Be(1);
        fuera.Should().Be(0);
    }

    [Fact]
    public void Roster_MismaEstacionDosVeces_ActualizaYCuenta()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);
        List<bool> nuevas = new();
        roster.EstacionActualizada += (_, e) => nuevas.Add(e.EsNueva);

        // Act
        roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "CQ DL1ABC JO31", reloj.GetUtcNow()));
        EstacionRoster segunda = roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "EA4ABC DL1ABC -12", reloj.GetUtcNow().AddSeconds(15)));

        // Assert
        segunda.Veces.Should().Be(2);
        nuevas.Should().Equal(true, false);
        segunda.Cq.EsCq.Should().BeTrue("se conserva la ultima llamada CQ");
    }

    [Fact]
    public void Roster_Limpiar_VaciaYNotifica()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);
        roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "CQ DL1ABC", reloj.GetUtcNow()));
        string? motivo = null;
        roster.Limpiado += (_, m) => motivo = m;

        // Act
        roster.Limpiar("orden de una aplicacion conectada");

        // Assert
        roster.Total.Should().Be(0);
        motivo.Should().Contain("aplicacion conectada");
    }

    [Fact]
    public void Roster_ResaltarIndicativo_MarcaLasEstacionesYSeConservaParaLasNuevas()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);
        roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "CQ DL1ABC", reloj.GetUtcNow()));

        // Act
        roster.Resaltar("DL1ABC", true);
        EstacionRoster nueva = roster.Registrar(AyudantesInterop.Decodificacion("DL1ABC", "CQ DL1ABC", reloj.GetUtcNow(), banda: BandaRadio.Banda40m));

        // Assert
        roster.ObtenerEstaciones().Should().OnlyContain(e => e.Resaltada);
        nueva.Resaltada.Should().BeTrue();
    }

    [Fact]
    public void Roster_ReevaluarTrasGuardarContacto_ActualizaLasEtiquetas()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        (IndiceLogbook indice, ProveedorResolutorEntidades resolutor, _) = AyudantesInterop.CrearIndiceReferencia();
        RosterEnVivo roster = new(new EvaluadorNecesidades(indice, resolutor), reloj);
        EstacionRoster antes = roster.Registrar(AyudantesInterop.Decodificacion("VK2ABC", "CQ VK2ABC", reloj.GetUtcNow()));

        // Act
        indice.Registrar(AyudantesInterop.CrearQso("VK2ABC", 14.074, ModoOperacion.FT8), false);
        roster.Reevaluar();
        EstacionRoster despues = roster.Obtener(antes.Clave)!;

        // Assert
        antes.Necesidad.Tiene(CategoriaNecesidad.EntidadNueva).Should().BeTrue();
        despues.Necesidad.Tiene(CategoriaNecesidad.EntidadNueva).Should().BeFalse();
        despues.Necesidad.Tiene(CategoriaNecesidad.YaTrabajado).Should().BeTrue();
    }

    [Fact]
    public void Roster_MasDelMaximo_DescartaLasMasAntiguas()
    {
        // Arrange
        RelojFalso reloj = new(DateTimeOffset.UtcNow);
        RosterEnVivo roster = new(AyudantesInterop.CrearEvaluadorReferencia(), reloj);

        // Act
        for (int i = 0; i < RosterEnVivo.MaximoEstaciones + 50; i++)
        {
            string indicativo = "K" + (i % 9 + 1) + (char)('A' + i % 26) + (char)('A' + i / 26 % 26) + (char)('A' + i / 676 % 26);
            roster.Registrar(AyudantesInterop.Decodificacion(indicativo, "CQ " + indicativo, reloj.GetUtcNow().AddSeconds(i)));
        }

        // Assert
        roster.Total.Should().BeLessThanOrEqualTo(RosterEnVivo.MaximoEstaciones);
    }

    [Fact]
    public void Limitador_RepeticionDelMismoIndicativoYBanda_NoSeRepiteEnDiezMinutos()
    {
        // Arrange
        LimitadorAvisos limitador = new();
        ConfiguracionAlertasRoster config = new();
        DateTimeOffset t0 = DateTimeOffset.UtcNow;
        CategoriaNecesidad[] cats = { CategoriaNecesidad.EntidadNueva };

        // Act
        bool primera = limitador.IntentarAvisar("VK2ABC", "20m", cats, config, t0);
        bool repetida = limitador.IntentarAvisar("VK2ABC", "20m", cats, config, t0.AddMinutes(9));
        bool despues = limitador.IntentarAvisar("VK2ABC", "20m", cats, config, t0.AddMinutes(11));
        bool otraBanda = limitador.IntentarAvisar("VK2ABC", "40m", cats, config, t0.AddMinutes(11));

        // Assert
        primera.Should().BeTrue();
        repetida.Should().BeFalse();
        despues.Should().BeTrue();
        otraBanda.Should().BeTrue();
    }

    [Fact]
    public void Limitador_MasDeLosAvisosPorMinuto_DescartaElSobrante()
    {
        // Arrange
        LimitadorAvisos limitador = new();
        ConfiguracionAlertasRoster config = new() { MaximoPorMinuto = 3 };
        DateTimeOffset t0 = DateTimeOffset.UtcNow;
        CategoriaNecesidad[] cats = { CategoriaNecesidad.EntidadNueva };

        // Act
        int avisos = 0;
        for (int i = 0; i < 10; i++)
        {
            if (limitador.IntentarAvisar("K" + (i + 1) + "AAA", "20m", cats, config, t0.AddSeconds(i)))
            {
                avisos++;
            }
        }

        // Assert
        avisos.Should().Be(3);
    }

    [Fact]
    public void Limitador_AlertasDesactivadasOCategoriaNoElegida_NoAvisa()
    {
        // Arrange
        LimitadorAvisos limitador = new();
        DateTimeOffset t0 = DateTimeOffset.UtcNow;

        // Act
        bool desactivadas = limitador.IntentarAvisar("VK2ABC", "20m", new[] { CategoriaNecesidad.EntidadNueva }, new ConfiguracionAlertasRoster { Activas = false }, t0);
        bool noElegida = limitador.IntentarAvisar("VK2ABC", "20m", new[] { CategoriaNecesidad.CuadriculaNueva }, new ConfiguracionAlertasRoster(), t0);

        // Assert
        desactivadas.Should().BeFalse();
        noElegida.Should().BeFalse();
    }

    [Fact]
    public void ProveedorResolutor_Establecer_AvisaDelCambio()
    {
        // Arrange
        ProveedorResolutorEntidades proveedor = new();
        int avisos = 0;
        proveedor.Cambiado += (_, _) => avisos++;
        Mock<IResolutorEntidades> otro = new();
        otro.Setup(r => r.VersionTabla).Returns("2026-01-01");

        // Act
        proveedor.Establecer(otro.Object);

        // Assert
        avisos.Should().Be(1);
        proveedor.VersionTabla.Should().Be("2026-01-01");
    }

    [Fact]
    public void TablaPrefijos_PrefijoMasLargoYExactoTienenPrioridad()
    {
        // Arrange
        ResultadoEntidad general = new(new Dominio.Dxcc.EntidadDxcc(1, "Pais", "AA", "EU", 14, 27, 0, 0, false), 14, 27, "EU", true, "prefijos");
        ResultadoEntidad isla = new(new Dominio.Dxcc.EntidadDxcc(2, "Isla", "AA8", "AF", 33, 36, 0, 0, false), 33, 36, "AF", true, "prefijos");
        ResultadoEntidad especial = new(new Dominio.Dxcc.EntidadDxcc(3, "Especial", "AA9", "OC", 30, 50, 0, 0, false), 30, 50, "OC", true, "prefijos");
        TablaPrefijos tabla = new(
            "v1",
            new Dictionary<string, ResultadoEntidad> { ["AA1ZZZ"] = especial },
            new Dictionary<string, ResultadoEntidad> { ["AA"] = general, ["AA8"] = isla });
        ResolutorEntidadesPrefijos resolutor = new(tabla, new ResolutorEntidadesCatalogo());

        // Act
        ResultadoEntidad exacto = resolutor.Resolver("AA1ZZZ");
        ResultadoEntidad largo = resolutor.Resolver("AA8BCD");
        ResultadoEntidad corto = resolutor.Resolver("AA2BCD");
        ResultadoEntidad respaldo = resolutor.Resolver("EA4ABC");

        // Assert
        exacto.Entidad!.Nombre.Should().Be("Especial");
        largo.Entidad!.Nombre.Should().Be("Isla");
        corto.Entidad!.Nombre.Should().Be("Pais");
        respaldo.Entidad!.Prefijo.Should().Be("EA");
        resolutor.VersionTabla.Should().Be("v1");
    }
}
