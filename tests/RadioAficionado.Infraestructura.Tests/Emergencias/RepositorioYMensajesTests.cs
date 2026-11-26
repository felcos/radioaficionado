using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias.Persistencia;
using RadioAficionado.Infraestructura.Seguridad;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Repositorio SQLite, numeracion, deduplicacion, cifrado en reposo y servicio de mensajes.</summary>
[Trait("Category", "Integration")]
public sealed class RepositorioYMensajesTests : IDisposable
{
    private const string Marca = "ZZ-SECRETO-ZZ";
    private readonly EntornoEmergencias _e = new();

    public void Dispose() => _e.Dispose();

    [Fact]
    public async Task MigracionAplicada_ExistenLasTablasDelPrp()
    {
        // Act
        await using ContextoEmergencias c = await _e.Fabrica.CreateDbContextAsync();
        List<string> tablas = [];
        await using (System.Data.Common.DbCommand orden = c.Database.GetDbConnection().CreateCommand())
        {
            await c.Database.OpenConnectionAsync();
            orden.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
            await using System.Data.Common.DbDataReader lector = await orden.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        // Assert
        tablas.Should().Contain(new[] { "FormulariosEmergencia", "SesionesRed", "CheckInsRed", "EntradasTrafico", "MensajesEmergencia", "EntregasMensaje", "DispositivosAutorizados" });
    }

    [Fact]
    public async Task SembrarFabrica_EsIdempotenteYGuardaNueveFormularios()
    {
        // Act
        int segundaVez = await _e.Formularios.SembrarFabricaAsync();
        IReadOnlyList<FormularioGuardado> lista = await _e.Formularios.ListarAsync();

        // Assert
        segundaVez.Should().Be(0);
        lista.Should().HaveCount(9).And.OnlyContain(f => f.DeFabrica);
    }

    [Fact]
    public async Task GuardarBorrador_AsignaNumerosCorrelativosPorIncidenteYSentido()
    {
        // Act
        MensajeEmergencia a = await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = "uno" });
        MensajeEmergencia b = await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = "dos" });
        MensajeEmergencia entrante = new() { Incidente = "General", FormularioCodigo = "ICS-213", Direccion = DireccionMensaje.Entrante, Estado = EstadoMensajeEmergencia.Recibido };
        await _e.Repositorio.GuardarMensajeAsync(entrante, cifrar: true);

        // Assert
        a.Numero.Should().Be("1");
        b.Numero.Should().Be("2");
        entrante.Numero.Should().Be("1", "cada sentido lleva su contador");
    }

    [Fact]
    public async Task GuardarMensaje_EnParaleloConMuchosHilos_NoRepiteNingunNumero()
    {
        // Act
        MensajeEmergencia[] guardados = await Task.WhenAll(Enumerable.Range(0, 20).Select(async i =>
        {
            MensajeEmergencia m = new() { Incidente = "Paralelo", FormularioCodigo = "ICS-213", Campos = new Dictionary<string, string> { ["asunto"] = "m" + i } };
            await _e.Repositorio.GuardarMensajeAsync(m, cifrar: true);
            return m;
        }));

        // Assert
        guardados.Select(m => m.Numero).Should().OnlyHaveUniqueItems().And.HaveCount(20);
        guardados.Select(m => int.Parse(m.Numero)).Order().Should().Equal(Enumerable.Range(1, 20));
    }

    [Fact]
    public async Task GuardarMensaje_ConElMismoIdentificador_NoDuplica()
    {
        // Arrange
        MensajeEmergencia original = new() { FormularioCodigo = "ICS-213", Campos = new Dictionary<string, string> { ["asunto"] = "x" } };
        await _e.Repositorio.GuardarMensajeAsync(original, cifrar: true);
        MensajeEmergencia repetido = new() { Id = original.Id, FormularioCodigo = "ICS-213", Campos = new Dictionary<string, string> { ["asunto"] = "otro" } };

        // Act
        bool nuevo = await _e.Repositorio.GuardarMensajeAsync(repetido, cifrar: true);
        IReadOnlyList<ResumenMensajeEmergencia> lista = await _e.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia());

        // Assert
        nuevo.Should().BeFalse();
        lista.Should().ContainSingle();
        (await _e.Repositorio.ObtenerMensajeAsync(original.Id))!.Campos["asunto"].Should().Be("x");
    }

    [Fact]
    public async Task RecibirAsync_DosVecesElMismoMensajePorCanalesDistintos_SeGuardaUno()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        MensajeEmergencia porWinlink = new() { Id = id, FormularioCodigo = "ICS-213", Numero = "9", Campos = new Dictionary<string, string> { ["asunto"] = "a" } };
        MensajeEmergencia porFichero = new() { Id = id, FormularioCodigo = "ICS-213", Numero = "9", Campos = new Dictionary<string, string> { ["asunto"] = "a" } };

        // Act
        bool primero = await _e.Mensajes.RecibirAsync(porWinlink, "winlink");
        bool segundo = await _e.Mensajes.RecibirAsync(porFichero, "fichero");

        // Assert
        primero.Should().BeTrue();
        segundo.Should().BeFalse();
        (await _e.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia { Direccion = DireccionMensaje.Entrante })).Should().ContainSingle();
    }

    [Fact]
    public async Task ContenidoCifrado_NoEsLegibleEnElFicheroDeLaBaseDeDatos()
    {
        // Arrange
        Guid sesion = (await _e.Red.AbrirAsync(new DatosSesionRed("Red " + Marca, "145.500", "FM", "EA4ABC", null))).Id;
        await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = Marca + "-mensaje", ["mensaje"] = Marca + "-cuerpo" });
        await _e.Red.RegistrarCheckInAsync(sesion, new DatosCheckIn("EA4DEF", Marca + "-nombre", Marca + "-lugar", EstadoCheckInRed.Ok, true, Marca + "-notas"));
        await _e.Red.AnotarTraficoAsync(sesion, Marca + "-trafico");

        // Act
        string bruto = _e.LeerBaseDeDatosEnBruto();

        // Assert
        bruto.Should().Contain("Red " + Marca, "el nombre de la red es un metadato en claro");
        bruto.Should().NotContain(Marca + "-mensaje").And.NotContain(Marca + "-cuerpo").And.NotContain(Marca + "-nombre").And.NotContain(Marca + "-lugar")
            .And.NotContain(Marca + "-notas").And.NotContain(Marca + "-trafico");
    }

    [Fact]
    public async Task ContenidoSinCifrar_ElControlDeLaPruebaSiLoVeEnClaro()
    {
        // Arrange
        ConfiguracionEmergencias config = _e.Configuracion.Copiar();
        config.CifrarContenido = false;
        _e.Configuracion.Guardar(config);

        // Act
        await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = Marca + "-claro" });
        string bruto = _e.LeerBaseDeDatosEnBruto();

        // Assert
        bruto.Should().Contain(Marca + "-claro");
    }

    [Fact]
    public async Task ObtenerMensaje_ConOtraClave_MarcaElContenidoIlegibleYNoLoSobrescribe()
    {
        // Arrange
        MensajeEmergencia m = await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = "reservado" });
        string otraCarpeta = Path.Combine(_e.Carpeta, "otra-clave");
        using ProtectorDatosLocales otroProtector = new(otraCarpeta);
        RepositorioEmergencias conOtraClave = new(_e.Fabrica, new CifradorEmergencias(otroProtector));

        // Act
        MensajeEmergencia? leido = await conOtraClave.ObtenerMensajeAsync(m.Id);
        leido!.Estado = EstadoMensajeEmergencia.Cancelado;
        await conOtraClave.ActualizarMensajeAsync(leido, cifrar: true);
        MensajeEmergencia? conLaBuena = await _e.Repositorio.ObtenerMensajeAsync(m.Id);

        // Assert
        leido.ContenidoIlegible.Should().BeTrue();
        conLaBuena!.Campos["asunto"].Should().Be("reservado", "el contenido original sigue intacto");
        conLaBuena.Estado.Should().Be(EstadoMensajeEmergencia.Cancelado);
    }

    [Fact]
    public async Task TrasUnReinicioBrusco_SeRecuperanTodosLosMensajesYBorradores()
    {
        // Arrange
        for (int i = 0; i < 10; i++)
        {
            await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = "m" + i });
        }

        SqliteConnection.ClearAllPools();

        // Act: otra instancia sobre la misma carpeta, como tras cerrar la aplicacion de golpe (sin cierre ordenado ni checkpoint)
        using EntornoEmergencias reabierto = new(_e.Carpeta);
        IReadOnlyList<ResumenMensajeEmergencia> lista = await reabierto.Repositorio.ListarMensajesAsync(new FiltroMensajesEmergencia { Tomar = 100 });

        // Assert
        lista.Should().HaveCount(10);
        (await reabierto.Repositorio.ObtenerMensajeAsync(lista[0].Id))!.Campos.Should().ContainKey("asunto");
    }

    [Fact]
    public async Task GuardarBorrador_SinCampoObligatorio_ValeComoBorradorPeroNoComoListo()
    {
        // Arrange
        MensajeEmergencia borrador = await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = "solo asunto" });

        // Act
        Func<Task> listo = () => _e.Mensajes.PonerListoAsync(borrador.Id);

        // Assert
        (await listo.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("campos_obligatorios");
        (await _e.Mensajes.ObtenerAsync(borrador.Id))!.Estado.Should().Be(EstadoMensajeEmergencia.Borrador);
    }

    [Fact]
    public async Task PonerListo_ConTodosLosCampos_QuedaPendienteEnLaCola()
    {
        // Act
        MensajeEmergencia pendiente = await _e.CrearPendienteAsync();

        // Assert
        pendiente.Estado.Should().Be(EstadoMensajeEmergencia.Pendiente);
        (await _e.Repositorio.ListarIdsPorEstadoAsync(EstadoMensajeEmergencia.Pendiente)).Should().Contain(pendiente.Id);
    }

    [Fact]
    public async Task GuardarBorrador_ConModoEjercicio_MarcaElMensajeComoEjercicio()
    {
        // Arrange
        ConfiguracionEmergencias config = _e.Configuracion.Copiar();
        config.ModoEjercicioActivo = true;
        _e.Configuracion.Guardar(config);

        // Act
        MensajeEmergencia m = await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = "simulacro" });

        // Assert
        m.Ejercicio.Should().BeTrue();
        ServicioFormularios.Formatear((await _e.Formularios.ObtenerAsync("ICS-213"))!.Definicion, m, "es").Should().Contain("EJERCICIO");
    }

    [Fact]
    public async Task EditarOCancelar_UnMensajeYaPendiente_SoloSePermiteReabriendoOCancelando()
    {
        // Arrange
        MensajeEmergencia pendiente = await _e.CrearPendienteAsync();

        // Act
        Func<Task> editar = () => _e.Mensajes.GuardarBorradorAsync(pendiente.Id, "ICS-213", new Dictionary<string, string> { ["asunto"] = "cambio" });
        MensajeEmergencia cancelado = await _e.Mensajes.CancelarAsync(pendiente.Id);

        // Assert
        (await editar.Should().ThrowAsync<ErrorEmergenciasException>()).Which.Codigo.Should().Be("estado_invalido");
        cancelado.Estado.Should().Be(EstadoMensajeEmergencia.Cancelado);
    }

    [Fact]
    public async Task EstadoInvalidoEnLaBaseDeDatos_LoRechazaLaRestriccionCheck()
    {
        // Arrange
        MensajeEmergencia m = await _e.Mensajes.GuardarBorradorAsync(null, "ICS-213", new Dictionary<string, string> { ["asunto"] = "x" });
        await using ContextoEmergencias c = await _e.Fabrica.CreateDbContextAsync();

        // Act
        Func<Task> actualizar = () => c.Database.ExecuteSqlRawAsync("UPDATE MensajesEmergencia SET Estado = 'Inventado' WHERE Id = {0}", m.Id);

        // Assert
        await actualizar.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task RestablecerEnviandoSinReferencia_VuelveAPendienteLoQueQuedoAMedias()
    {
        // Arrange
        MensajeEmergencia pendiente = await _e.CrearPendienteAsync();
        pendiente.Estado = EstadoMensajeEmergencia.Enviando;
        await _e.Repositorio.ActualizarMensajeAsync(pendiente, cifrar: true);

        // Act
        int restablecidos = await _e.Repositorio.RestablecerEnviandoSinReferenciaAsync();

        // Assert
        restablecidos.Should().Be(1);
        (await _e.Repositorio.ObtenerMensajeAsync(pendiente.Id))!.Estado.Should().Be(EstadoMensajeEmergencia.Pendiente);
    }

    [Fact]
    public async Task Formularios_UnoDeFabricaNoSePuedeBorrarNiSustituir_YLaCopiaPropiaSi()
    {
        // Act
        bool borradoDeFabrica = await _e.Formularios.EliminarPropioAsync("ICS-213");
        FormularioGuardado copia = await _e.Formularios.AdaptarAsync("ICS-213");
        FormularioGuardado original = (await _e.Formularios.ObtenerAsync("ICS-213"))!;
        bool borradoCopia = await _e.Formularios.EliminarPropioAsync(copia.Codigo);

        // Assert
        borradoDeFabrica.Should().BeFalse();
        copia.Codigo.Should().Be("ICS-213-P");
        copia.DeFabrica.Should().BeFalse();
        original.DeFabrica.Should().BeTrue();
        borradoCopia.Should().BeTrue();
    }

    [Fact]
    public async Task CargarFormulario_Valido_QuedaDisponible_YEnLaCargaInvalidaNoSeAlteraNada()
    {
        // Arrange
        string valido = """
            { "codigo": "ORG-1", "titulo": { "es": "De la organizacion" }, "campos": [ { "id": "texto", "tipo": "textoLargo", "etiqueta": { "es": "Texto" }, "obligatorio": true } ] }
            """;
        string invalido = valido.Replace("textoLargo", "magia").Replace("ORG-1", "ORG-2");
        int antes = (await _e.Formularios.ListarAsync()).Count;

        // Act
        ResultadoCargaFormulario ok = await _e.Formularios.CargarAsync(valido);
        ResultadoCargaFormulario mal = await _e.Formularios.CargarAsync(invalido);

        // Assert
        ok.Cargado.Should().BeTrue();
        mal.Cargado.Should().BeFalse();
        mal.Errores.Should().Contain(e => e.Codigo == "tipo_desconocido" && e.Linea > 0);
        (await _e.Formularios.ListarAsync()).Should().HaveCount(antes + 1);
        (await _e.Formularios.ObtenerAsync("ORG-2")).Should().BeNull();
    }

    [Fact]
    public async Task CargarFormulario_ConElCodigoDeUnoDeFabrica_SeGuardaComoCopiaPropiaYElOriginalNoCambia()
    {
        // Arrange
        string json = ValidadorDefinicionesFormulario.Serializar((await _e.Formularios.ObtenerAsync("ICS-213"))!.Definicion).Replace("Mensaje general (ICS-213)", "Mi adaptacion");

        // Act
        ResultadoCargaFormulario r = await _e.Formularios.CargarAsync(json);
        FormularioGuardado original = (await _e.Formularios.ObtenerAsync("ICS-213"))!;

        // Assert
        r.Cargado.Should().BeTrue();
        r.RenombradoDeFabrica.Should().BeTrue();
        r.CodigoGuardado.Should().Be("ICS-213-P");
        original.Definicion.Titulo["es"].Should().Be("Mensaje general (ICS-213)");
    }
}
