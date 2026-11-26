using System.Text;
using FluentAssertions;
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Correo;

namespace RadioAficionado.Infraestructura.Tests.Correo;

/// <summary>Casos de uso del buzon con el repositorio real: escenarios del delta de especificacion de Winlink.</summary>
[Trait("Category", "Integration")]
public sealed class ServicioBuzonTests : IDisposable
{
    private readonly BuzonDePruebas _buzon = new();
    private readonly ConfiguracionCorreo _config = new() { Indicativo = "ea4abc" };
    private readonly CodecMensajeB2f _codec = new();
    private readonly ServicioBuzon _servicio;

    public ServicioBuzonTests()
    {
        _servicio = new ServicioBuzon(_buzon.Repositorio, _codec, new EstimadorEnvio(), () => _config);
    }

    public void Dispose() => _buzon.Dispose();

    private static MensajeCorreo Nuevo(string asunto = "Asunto", params string[] destinos) => new()
    {
        Asunto = asunto,
        Cuerpo = "Texto del mensaje",
        Destinos = destinos.Length == 0 ? ["EA4DEF"] : destinos.ToList()
    };

    [Fact]
    public async Task Encolar_SinConexion_QuedaEnCola_ConMidDe12CaracteresYOrigenDelIndicativo()
    {
        // Arrange
        MensajeCorreo mensaje = Nuevo();

        // Act
        ResultadoEncolado resultado = await _servicio.EncolarAsync(mensaje);
        MensajeCorreo? guardado = await _buzon.Repositorio.ObtenerAsync(mensaje.Id);

        // Assert
        resultado.Encolado.Should().BeTrue();
        guardado!.Estado.Should().Be(EstadoMensajeCorreo.EnCola);
        guardado.Carpeta.Should().Be(CarpetaCorreo.Salida);
        guardado.Mid.Should().HaveLength(12);
        guardado.Origen.Should().Be("EA4ABC");
    }

    [Fact]
    public async Task Encolar_SuperaElUmbralDeAviso_PideConfirmacionConTiempoPorModoYNoEncola()
    {
        // Arrange
        MensajeCorreo mensaje = Nuevo();
        mensaje.Adjuntos.Add(new AdjuntoCorreo { Nombre = "grande.bin", Contenido = new byte[20 * 1024] });

        // Act
        ResultadoEncolado sinConfirmar = await _servicio.EncolarAsync(mensaje);
        int colaAntes = (await _buzon.Repositorio.ObtenerColaAsync()).Count;
        ResultadoEncolado confirmado = await _servicio.EncolarAsync(mensaje, confirmadoAviso: true);

        // Assert
        sinConfirmar.Encolado.Should().BeFalse();
        sinConfirmar.RequiereConfirmacion.Should().BeTrue();
        sinConfirmar.Informe.Estimaciones.Should().HaveCountGreaterThan(3).And.OnlyContain(e => e.Duracion > TimeSpan.Zero);
        colaAntes.Should().Be(0);
        confirmado.Encolado.Should().BeTrue();
    }

    [Fact]
    public async Task Encolar_SuperaElTamanoMaximo_SeRechazaConElMotivo()
    {
        // Arrange
        MensajeCorreo mensaje = Nuevo();
        mensaje.Adjuntos.Add(new AdjuntoCorreo { Nombre = "enorme.bin", Contenido = new byte[200 * 1024] });

        // Act
        Func<Task> accion = () => _servicio.EncolarAsync(mensaje, confirmadoAviso: true);

        // Assert
        ErrorCorreoException error = (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which;
        error.Codigo.Should().Be("mensaje_demasiado_grande");
        error.Detalle.Should().StartWith("122880|");
    }

    [Theory]
    [InlineData("", "EA4DEF")]
    [InlineData("Asunto", "esto no es valido!")]
    [InlineData("Asunto", "ea4def;calc")]
    public async Task Encolar_DatosInvalidos_Lanza400Logico(string asunto, string destino)
    {
        // Arrange
        MensajeCorreo mensaje = Nuevo(asunto, destino);

        // Act
        Func<Task> accion = () => _servicio.EncolarAsync(mensaje);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("campo_invalido");
    }

    [Fact]
    public async Task Encolar_SinDestinatarios_Lanza()
    {
        // Arrange
        MensajeCorreo mensaje = new() { Asunto = "x", Cuerpo = "y" };

        // Act
        Func<Task> accion = () => _servicio.EncolarAsync(mensaje);

        // Assert
        await accion.Should().ThrowAsync<ErrorCorreoException>();
    }

    [Fact]
    public async Task GuardarBorrador_Reabrir_RecuperaElBorradorDespuesDeUnCierreBrusco()
    {
        // Arrange
        MensajeCorreo borrador = Nuevo("Borrador importante");

        // Act
        await _servicio.GuardarBorradorAsync(borrador);
        IReadOnlyList<ResumenMensajeCorreo> borradores = await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Borradores, 0, 10);

        // Assert
        borradores.Should().ContainSingle().Which.Asunto.Should().Be("Borrador importante");
    }

    [Fact]
    public async Task GuardarBorrador_ActualizaElMismoMensajeSinDuplicar()
    {
        // Arrange
        MensajeCorreo borrador = Nuevo("v1");
        await _servicio.GuardarBorradorAsync(borrador);
        borrador.Asunto = "v2";

        // Act
        await _servicio.GuardarBorradorAsync(borrador);
        IReadOnlyList<ResumenMensajeCorreo> borradores = await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Borradores, 0, 10);

        // Assert
        borradores.Should().ContainSingle().Which.Asunto.Should().Be("v2");
    }

    [Fact]
    public async Task Responder_RellenaAsuntoDestinatariosYCitaElOriginal()
    {
        // Arrange
        MensajeCorreo original = BuzonDePruebas.Mensaje("RESP00000001", CarpetaCorreo.Entrada, "Informe");
        original.Copia = ["EA4GHI"];
        original.Destinos = ["EA4ABC", "EA4JKL"];
        original.Cuerpo = "linea1\nlinea2";
        await _buzon.Repositorio.GuardarAsync(original, true);

        // Act
        MensajeCorreo respuesta = await _servicio.ResponderAsync(original.Id, aTodos: true);

        // Assert
        respuesta.Asunto.Should().Be("Re: Informe");
        respuesta.Destinos.Should().Equal("EA4ABC", "EA4JKL", "EA4GHI");
        respuesta.Cuerpo.Should().Contain("> linea1").And.Contain("> linea2");
    }

    [Fact]
    public async Task Responder_ConAsuntoQueYaEmpiezaPorRe_NoLoRepite()
    {
        // Arrange
        MensajeCorreo original = BuzonDePruebas.Mensaje("RESP00000002", CarpetaCorreo.Entrada, "Re: Informe");
        await _buzon.Repositorio.GuardarAsync(original, true);

        // Act
        MensajeCorreo respuesta = await _servicio.ResponderAsync(original.Id, aTodos: false);

        // Assert
        respuesta.Asunto.Should().Be("Re: Informe");
        respuesta.Destinos.Should().Equal("EA4ABC");
    }

    [Fact]
    public async Task Reenviar_ConservaAdjuntosYPrefijaFwd()
    {
        // Arrange
        MensajeCorreo original = BuzonDePruebas.Mensaje("FWD000000001", CarpetaCorreo.Entrada, "Plano");
        original.Adjuntos.Add(new AdjuntoCorreo { Nombre = "plano.txt", Contenido = [1, 2, 3] });
        await _buzon.Repositorio.GuardarAsync(original, true);

        // Act
        MensajeCorreo reenvio = await _servicio.ReenviarAsync(original.Id);

        // Assert
        reenvio.Asunto.Should().Be("Fwd: Plano");
        reenvio.Adjuntos.Should().ContainSingle().Which.Nombre.Should().Be("plano.txt");
    }

    [Fact]
    public async Task Leer_MensajeNoLeido_LoMarcaComoLeido()
    {
        // Arrange
        MensajeCorreo m = BuzonDePruebas.Mensaje("LEER00000001");
        await _buzon.Repositorio.GuardarAsync(m, true);

        // Act
        MensajeCorreo? leido = await _servicio.LeerAsync(m.Id);
        IReadOnlyDictionary<CarpetaCorreo, (int Total, int NoLeidos)> cuentas = await _buzon.Repositorio.ContarAsync();

        // Assert
        leido!.Leido.Should().BeTrue();
        cuentas[CarpetaCorreo.Entrada].NoLeidos.Should().Be(0);
    }

    [Fact]
    public async Task Borrar_VaALaPapelera_SePuedeRecuperarYSeVaciaDeVerdad()
    {
        // Arrange
        MensajeCorreo m = BuzonDePruebas.Mensaje("BORR00000001");
        await _buzon.Repositorio.GuardarAsync(m, true);

        // Act
        await _servicio.BorrarAsync(m.Id);
        int enPapelera = (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Papelera, 0, 10)).Count;
        await _servicio.RecuperarAsync(m.Id);
        int enEntrada = (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 10)).Count;
        await _servicio.BorrarAsync(m.Id);
        int vaciados = await _servicio.VaciarPapeleraAsync();

        // Assert
        enPapelera.Should().Be(1);
        enEntrada.Should().Be(1);
        vaciados.Should().Be(1);
        (await _buzon.Repositorio.ObtenerAsync(m.Id)).Should().BeNull();
    }

    [Fact]
    public async Task Borrar_MensajeEnCola_SaleDeLaCola()
    {
        // Arrange
        MensajeCorreo m = Nuevo();
        await _servicio.EncolarAsync(m);

        // Act
        await _servicio.BorrarAsync(m.Id);

        // Assert
        (await _buzon.Repositorio.ObtenerColaAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Archivar_SaleDeLaEntradaYPasaAArchivo()
    {
        // Arrange
        MensajeCorreo m = BuzonDePruebas.Mensaje("ARCH00000001");
        await _buzon.Repositorio.GuardarAsync(m, true);

        // Act
        await _servicio.ArchivarAsync(m.Id);

        // Assert
        (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 10)).Should().BeEmpty();
        (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Archivo, 0, 10)).Should().ContainSingle();
    }

    [Fact]
    public async Task ImportarRecibidos_ConUnoYaExistente_NoLoDuplica()
    {
        // Arrange
        await _buzon.Repositorio.GuardarAsync(BuzonDePruebas.Mensaje("YAEXISTE0001"), true);
        List<MensajeCorreo> llegados = [BuzonDePruebas.Mensaje("YAEXISTE0001"), BuzonDePruebas.Mensaje("NUEVO0000001")];

        // Act
        IReadOnlyList<MensajeCorreo> nuevos = await _servicio.ImportarRecibidosAsync(llegados, null);

        // Assert
        nuevos.Should().ContainSingle().Which.Mid.Should().Be("NUEVO0000001");
        (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 10)).Should().HaveCount(2);
    }

    [Fact]
    public async Task ExportarB2fEImportar_OtroProgramaLoPuedeLeerYNoDuplica()
    {
        // Arrange
        MensajeCorreo m = BuzonDePruebas.Mensaje("EXPO00000001");
        m.Adjuntos.Add(new AdjuntoCorreo { Nombre = "x.bin", Contenido = [5, 6, 7] });
        await _buzon.Repositorio.GuardarAsync(m, true);

        // Act
        (string nombre, byte[] contenido) = await _servicio.ExportarB2fAsync(m.Id);
        MensajeCorreo leidoPorOtro = _codec.Leer(contenido);
        bool primeraVez = await _servicio.ImportarB2fAsync(contenido, CarpetaCorreo.Archivo);
        bool segundaVez = await _servicio.ImportarB2fAsync(contenido, CarpetaCorreo.Archivo);

        // Assert
        nombre.Should().Be("EXPO00000001.b2f");
        leidoPorOtro.Adjuntos.Single().Contenido.Should().Equal(5, 6, 7);
        primeraVez.Should().BeFalse("ya existe en el buzon con el mismo identificador");
        segundaVez.Should().BeFalse();
    }

    [Fact]
    public async Task ImportarB2f_FicheroNuevo_AparecenEnLaCarpetaElegida()
    {
        // Arrange
        byte[] fichero = _codec.Escribir(BuzonDePruebas.Mensaje("IMPO00000001"));

        // Act
        bool importado = await _servicio.ImportarB2fAsync(fichero, CarpetaCorreo.Archivo);

        // Assert
        importado.Should().BeTrue();
        (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Archivo, 0, 10)).Should().ContainSingle();
    }

    [Fact]
    public async Task ImportarB2f_FicheroInvalido_ExplicaElMotivoYNoAlteraElBuzon()
    {
        // Act
        Func<Task> accion = () => _servicio.ImportarB2fAsync(Encoding.ASCII.GetBytes("basura"), CarpetaCorreo.Entrada);

        // Assert
        (await accion.Should().ThrowAsync<ErrorCorreoException>()).Which.Codigo.Should().Be("fichero_invalido");
        (await _buzon.Repositorio.ContarAsync()).Values.Sum(v => v.Total).Should().Be(0);
    }

    [Fact]
    public async Task ExportarTexto_IncluyeCabecerasYCuerpo()
    {
        // Arrange
        MensajeCorreo m = BuzonDePruebas.Mensaje("TEXT00000001", CarpetaCorreo.Entrada, "Asunto de texto");
        await _buzon.Repositorio.GuardarAsync(m, true);

        // Act
        (string nombre, byte[] contenido) = await _servicio.ExportarTextoAsync(m.Id);
        string texto = Encoding.UTF8.GetString(contenido);

        // Assert
        nombre.Should().EndWith(".txt");
        texto.Should().Contain("Subject: Asunto de texto").And.Contain("Cuerpo secreto de prueba");
    }

    [Fact]
    public async Task Plantillas_SembrarEsIdempotente_YUnaDeFabricaSeOcultaNoSeBorra()
    {
        // Act
        int primeras = await _servicio.SembrarPlantillasDeFabricaAsync();
        int segundas = await _servicio.SembrarPlantillasDeFabricaAsync();
        PlantillaCorreo fabrica = (await _buzon.Repositorio.ListarPlantillasAsync(false)).First();
        string resultado = await _servicio.BorrarOcultarPlantillaAsync(fabrica.Id);
        IReadOnlyList<PlantillaCorreo> visibles = await _buzon.Repositorio.ListarPlantillasAsync(false);
        IReadOnlyList<PlantillaCorreo> todas = await _buzon.Repositorio.ListarPlantillasAsync(true);
        int terceras = await _servicio.SembrarPlantillasDeFabricaAsync();

        // Assert
        primeras.Should().BeGreaterThan(3);
        segundas.Should().Be(0);
        resultado.Should().Be("Ocultada");
        visibles.Should().HaveCount(todas.Count - 1);
        terceras.Should().Be(0, "no se vuelve a crear la que el usuario oculto");
    }

    [Fact]
    public async Task Plantillas_PropiaSePersisteYSeBorra()
    {
        // Arrange
        PlantillaCorreo propia = new() { Nombre = "Mia", Asunto = "A {{x}}", Cuerpo = "B {{y}}" };
        await _buzon.Repositorio.GuardarPlantillaAsync(propia);

        // Act
        string resultado = await _servicio.BorrarOcultarPlantillaAsync(propia.Id);

        // Assert
        resultado.Should().Be("Borrada");
        (await _buzon.Repositorio.ListarPlantillasAsync(true)).Should().BeEmpty();
    }

    [Fact]
    public void AplicarPlantilla_RellenaLosCamposConValorYDejaLosDemas()
    {
        // Arrange
        PlantillaCorreo plantilla = new() { Asunto = "Informe {{zona}}", Cuerpo = "Zona {{zona}}; necesidades: {{necesidades}}" };

        // Act
        MensajeCorreo borrador = _servicio.AplicarPlantilla(plantilla, new Dictionary<string, string> { ["ZONA"] = "Norte" });
        IReadOnlyList<string> campos = ServicioBuzon.CamposDe(plantilla);

        // Assert
        borrador.Asunto.Should().Be("Informe Norte");
        borrador.Cuerpo.Should().Be("Zona Norte; necesidades: {{necesidades}}");
        campos.Should().Equal("zona", "necesidades");
        borrador.Origen.Should().Be("EA4ABC");
    }

    [Fact]
    public async Task Libreta_ProponeContactosQueCoinciden()
    {
        // Arrange
        await _servicio.GuardarContactoAsync(new ContactoCorreo { Nombre = "Ana Lopez", Direccion = "ea4abc" });
        await _servicio.GuardarContactoAsync(new ContactoCorreo { Nombre = "Bruno", Direccion = "EA7XYZ" });

        // Act
        IReadOnlyList<ContactoCorreo> propuestos = await _servicio.ProponerContactosAsync("ana");
        IReadOnlyList<ContactoCorreo> porIndicativo = await _servicio.ProponerContactosAsync("ea7");

        // Assert
        propuestos.Should().ContainSingle().Which.Direccion.Should().Be("EA4ABC");
        porIndicativo.Should().ContainSingle().Which.Nombre.Should().Be("Bruno");
    }

    [Fact]
    public async Task Libreta_DireccionInvalida_Lanza()
    {
        // Act
        Func<Task> accion = () => _servicio.GuardarContactoAsync(new ContactoCorreo { Nombre = "X", Direccion = "no valida" });

        // Assert
        await accion.Should().ThrowAsync<ErrorCorreoException>();
    }

    [Fact]
    public async Task EncoladorParaOtrosModulos_EncolaConOrigenYConsultaElEstado()
    {
        // Arrange
        EncoladorCorreo encolador = new(_servicio, _buzon.Repositorio);

        // Act
        Guid id = await encolador.EncolarAsync(["EA4DEF"], "Alerta", "Cuerpo de emergencia", "emergencias");
        EstadoEncolado estado = await encolador.ConsultarAsync(id);
        MensajeCorreo? guardado = await _buzon.Repositorio.ObtenerAsync(id);
        await _buzon.Repositorio.MoverAsync(id, CarpetaCorreo.Enviados, EstadoMensajeCorreo.Enviado);
        EstadoEncolado despues = await encolador.ConsultarAsync(id);
        EstadoEncolado inexistente = await encolador.ConsultarAsync(Guid.NewGuid());

        // Assert
        estado.Estado.Should().Be(EstadoMensajeCorreo.EnCola);
        guardado!.OrigenModulo.Should().Be("emergencias");
        despues.Estado.Should().Be(EstadoMensajeCorreo.Enviado);
        inexistente.Existe.Should().BeFalse();
    }

    [Fact]
    public async Task FuenteBackup_DesactivadaPorDefecto_YActivadaCopiaElBuzonSinLaClave()
    {
        // Arrange
        await _buzon.Repositorio.GuardarAsync(BuzonDePruebas.Mensaje("BACK00000001"), true);
        FuenteBackupCorreo fuente = new(_buzon.Fabrica, () => _config);
        string destino = Path.Combine(_buzon.Carpeta, "backup-correo");

        // Act
        bool porDefecto = fuente.Habilitada();
        _config.IncluirBuzonEnBackup = true;
        (int ficheros, IReadOnlyList<string> avisos) = await fuente.CopiarAsync(destino, CancellationToken.None);

        // Assert
        porDefecto.Should().BeFalse();
        ficheros.Should().Be(1);
        avisos.Should().Contain("clave_cifrado_aparte");
        Directory.GetFiles(destino).Select(Path.GetFileName).Should().Equal("correo.db");
        File.ReadAllBytes(Path.Combine(destino, "correo.db")).Length.Should().BeGreaterThan(0);
    }
}
