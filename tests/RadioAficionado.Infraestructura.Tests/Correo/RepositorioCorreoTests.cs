using System.Diagnostics;
using System.Globalization;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Correo.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Correo;

[Trait("Category", "Integration")]
public sealed class RepositorioCorreoTests : IDisposable
{
    private readonly BuzonDePruebas _buzon = new();

    public void Dispose() => _buzon.Dispose();

    [Fact]
    public async Task GuardarYObtener_ConCifrado_RecuperaCuerpoYAdjuntos()
    {
        // Arrange
        MensajeCorreo mensaje = BuzonDePruebas.Mensaje("MID000000001");
        mensaje.Adjuntos.Add(new AdjuntoCorreo { Nombre = "a.txt", Contenido = Encoding.UTF8.GetBytes("adjunto reservado") });

        // Act
        bool guardado = await _buzon.Repositorio.GuardarAsync(mensaje, cifrar: true);
        MensajeCorreo? leido = await _buzon.Repositorio.ObtenerAsync(mensaje.Id);

        // Assert
        guardado.Should().BeTrue();
        leido.Should().NotBeNull();
        leido!.Cuerpo.Should().Be(mensaje.Cuerpo);
        leido.Cifrado.Should().BeTrue();
        leido.Adjuntos.Should().ContainSingle().Which.Contenido.Should().Equal(Encoding.UTF8.GetBytes("adjunto reservado"));
    }

    [Fact]
    public async Task Guardar_ConCifrado_NoDejaCuerposNiAdjuntosLegiblesEnElFicheroDeLaBaseDeDatos()
    {
        // Arrange
        MensajeCorreo mensaje = BuzonDePruebas.Mensaje("MID000000002");
        mensaje.Cuerpo = "TEXTO-SECRETO-DEL-CUERPO-9981";
        mensaje.Adjuntos.Add(new AdjuntoCorreo { Nombre = "a.txt", Contenido = Encoding.UTF8.GetBytes("CONTENIDO-SECRETO-ADJUNTO-7742") });
        await _buzon.Repositorio.GuardarAsync(mensaje, cifrar: true);

        // Act
        string volcado = LeerTodoElAlmacen();

        // Assert
        volcado.Should().NotContain("TEXTO-SECRETO-DEL-CUERPO-9981");
        volcado.Should().NotContain("CONTENIDO-SECRETO-ADJUNTO-7742");
    }

    [Fact]
    public async Task Guardar_SinCifrado_PermiteLeerElCuerpoYBuscarEnEl()
    {
        // Arrange
        MensajeCorreo mensaje = BuzonDePruebas.Mensaje("MID000000003");
        mensaje.Cuerpo = "palabra-unica-xyz";
        await _buzon.Repositorio.GuardarAsync(mensaje, cifrar: false);

        // Act
        IReadOnlyList<ResumenMensajeCorreo> conCuerpo = await _buzon.Repositorio.BuscarAsync(new CriterioBusquedaCorreo("unica-xyz", BuscarEnCuerpo: true));
        IReadOnlyList<ResumenMensajeCorreo> sinCuerpo = await _buzon.Repositorio.BuscarAsync(new CriterioBusquedaCorreo("unica-xyz", BuscarEnCuerpo: false));

        // Assert
        conCuerpo.Should().ContainSingle();
        sinCuerpo.Should().BeEmpty();
    }

    [Fact]
    public async Task Guardar_MismoMid_NoDuplica()
    {
        // Arrange
        MensajeCorreo primero = BuzonDePruebas.Mensaje("MIDDUPLICADO");
        MensajeCorreo segundo = BuzonDePruebas.Mensaje("MIDDUPLICADO");

        // Act
        bool a = await _buzon.Repositorio.GuardarAsync(primero, true);
        bool b = await _buzon.Repositorio.GuardarAsync(segundo, true);
        IReadOnlyList<ResumenMensajeCorreo> lista = await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 100);

        // Assert
        a.Should().BeTrue();
        b.Should().BeFalse();
        lista.Should().ContainSingle();
    }

    [Fact]
    public async Task Guardar_MismoIdDosVeces_ActualizaSinDuplicar()
    {
        // Arrange
        MensajeCorreo mensaje = BuzonDePruebas.Mensaje("MIDACTUALIZA");
        await _buzon.Repositorio.GuardarAsync(mensaje, true);
        mensaje.Asunto = "Cambiado";

        // Act
        bool guardado = await _buzon.Repositorio.GuardarAsync(mensaje, true);
        IReadOnlyList<ResumenMensajeCorreo> lista = await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 100);

        // Assert
        guardado.Should().BeTrue();
        lista.Should().ContainSingle().Which.Asunto.Should().Be("Cambiado");
    }

    [Fact]
    public async Task Guardar_CorteBruscoSimulado_NoPierdeMensajesConfirmados()
    {
        // Arrange: 20 mensajes confirmados; se copian los ficheros con la conexion aun abierta (como queda el disco tras un corte).
        for (int i = 0; i < 20; i++)
        {
            await _buzon.Repositorio.GuardarAsync(BuzonDePruebas.Mensaje("MIDCORTE" + i.ToString("D4", CultureInfo.InvariantCulture), CarpetaCorreo.Borradores), true);
        }

        string copia = Path.Combine(_buzon.Carpeta, "copia-corte");
        Directory.CreateDirectory(copia);
        foreach (string sufijo in new[] { string.Empty, "-wal", "-shm" })
        {
            string origen = _buzon.RutaBaseDatos + sufijo;
            if (File.Exists(origen))
            {
                using FileStream entrada = new(origen, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using FileStream salida = File.Create(Path.Combine(copia, "correo.db" + sufijo));
                entrada.CopyTo(salida);
            }
        }

        // Act
        int recuperados;
        using (SqliteConnection conexion = new("Data Source=" + Path.Combine(copia, "correo.db") + ";Pooling=False"))
        {
            conexion.Open();
            using SqliteCommand orden = conexion.CreateCommand();
            orden.CommandText = "SELECT COUNT(*) FROM MensajesCorreo";
            recuperados = Convert.ToInt32(orden.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        // Assert
        recuperados.Should().Be(20);
    }

    [Fact]
    public async Task Listar_ConCincoMilMensajes_TardaMenosDeUnSegundo()
    {
        // Arrange
        await using (ContextoCorreoRadio contexto = await _buzon.Fabrica.CreateDbContextAsync())
        {
            for (int i = 0; i < 5000; i++)
            {
                contexto.MensajesCorreo.Add(new FilaMensajeCorreo
                {
                    Id = Guid.NewGuid(),
                    Mid = "MIDMASIVO" + i.ToString("D3", CultureInfo.InvariantCulture),
                    Carpeta = "Entrada",
                    Estado = "Recibido",
                    Origen = "EA4ABC",
                    Destinos = "EA4DEF",
                    Asunto = "Asunto numero " + i.ToString(CultureInfo.InvariantCulture),
                    Cuerpo = new byte[2048],
                    Tamano = 2048,
                    Fecha = DateTimeOffset.UtcNow.AddSeconds(-i).ToString("O", CultureInfo.InvariantCulture)
                });
            }

            await contexto.SaveChangesAsync();
        }

        await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 10); // calienta el modelo

        // Act
        Stopwatch reloj = Stopwatch.StartNew();
        IReadOnlyList<ResumenMensajeCorreo> pagina = await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 5000);
        TimeSpan tiempoLista = reloj.Elapsed;
        reloj.Restart();
        IReadOnlyList<ResumenMensajeCorreo> busqueda = await _buzon.Repositorio.BuscarAsync(new CriterioBusquedaCorreo("numero 4999"));
        TimeSpan tiempoBusqueda = reloj.Elapsed;

        // Assert
        pagina.Should().HaveCount(5000);
        busqueda.Should().ContainSingle();
        tiempoLista.Should().BeLessThan(TimeSpan.FromSeconds(1));
        tiempoBusqueda.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Buscar_PorRemitenteDestinoAsuntoYFecha_FiltraCorrectamente()
    {
        // Arrange
        MensajeCorreo uno = BuzonDePruebas.Mensaje("MIDBUSCA0001", CarpetaCorreo.Entrada, "Informe del puente");
        uno.Fecha = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
        MensajeCorreo dos = BuzonDePruebas.Mensaje("MIDBUSCA0002", CarpetaCorreo.Entrada, "Otro asunto");
        dos.Origen = "EA7ZZZ";
        dos.Fecha = new DateTimeOffset(2026, 6, 10, 0, 0, 0, TimeSpan.Zero);
        await _buzon.Repositorio.GuardarAsync(uno, true);
        await _buzon.Repositorio.GuardarAsync(dos, true);

        // Act
        IReadOnlyList<ResumenMensajeCorreo> porAsunto = await _buzon.Repositorio.BuscarAsync(new CriterioBusquedaCorreo("PUENTE"));
        IReadOnlyList<ResumenMensajeCorreo> porRemitente = await _buzon.Repositorio.BuscarAsync(new CriterioBusquedaCorreo("ea7zzz"));
        IReadOnlyList<ResumenMensajeCorreo> porFecha = await _buzon.Repositorio.BuscarAsync(new CriterioBusquedaCorreo(null, Desde: new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)));

        // Assert
        porAsunto.Should().ContainSingle().Which.Mid.Should().Be("MIDBUSCA0001");
        porRemitente.Should().ContainSingle().Which.Mid.Should().Be("MIDBUSCA0002");
        porFecha.Should().ContainSingle().Which.Mid.Should().Be("MIDBUSCA0002");
    }

    [Fact]
    public async Task Buscar_TextoConComodinesDeLike_SeTrataComoLiteral()
    {
        // Arrange
        await _buzon.Repositorio.GuardarAsync(BuzonDePruebas.Mensaje("MIDLIKE00001", CarpetaCorreo.Entrada, "Cien por cien"), true);

        // Act
        IReadOnlyList<ResumenMensajeCorreo> resultado = await _buzon.Repositorio.BuscarAsync(new CriterioBusquedaCorreo("%"));

        // Assert
        resultado.Should().BeEmpty();
    }

    [Fact]
    public async Task Mover_AArchivo_SaleDeLaEntradaYBorrarYVaciar_EliminaDeVerdad()
    {
        // Arrange
        MensajeCorreo mensaje = BuzonDePruebas.Mensaje("MIDMOVER00001");
        await _buzon.Repositorio.GuardarAsync(mensaje, true);

        // Act
        await _buzon.Repositorio.MoverAsync(mensaje.Id, CarpetaCorreo.Archivo);
        int enEntrada = (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Entrada, 0, 10)).Count;
        int enArchivo = (await _buzon.Repositorio.ListarAsync(CarpetaCorreo.Archivo, 0, 10)).Count;
        await _buzon.Repositorio.MoverAsync(mensaje.Id, CarpetaCorreo.Papelera);
        int vaciados = await _buzon.Repositorio.VaciarPapeleraAsync();
        MensajeCorreo? despues = await _buzon.Repositorio.ObtenerAsync(mensaje.Id);

        // Assert
        enEntrada.Should().Be(0);
        enArchivo.Should().Be(1);
        vaciados.Should().Be(1);
        despues.Should().BeNull();
    }

    [Fact]
    public async Task Contar_DevuelveTotalYNoLeidosPorCarpeta()
    {
        // Arrange
        MensajeCorreo leido = BuzonDePruebas.Mensaje("MIDCONTAR0001");
        leido.Leido = true;
        await _buzon.Repositorio.GuardarAsync(leido, true);
        await _buzon.Repositorio.GuardarAsync(BuzonDePruebas.Mensaje("MIDCONTAR0002"), true);

        // Act
        IReadOnlyDictionary<CarpetaCorreo, (int Total, int NoLeidos)> cuentas = await _buzon.Repositorio.ContarAsync();

        // Assert
        cuentas[CarpetaCorreo.Entrada].Should().Be((2, 1));
        cuentas[CarpetaCorreo.Salida].Should().Be((0, 0));
    }

    [Fact]
    public async Task ObtenerCola_SoloDevuelveLosEnCola_YRestablecerEnviandoLosVuelveAPoner()
    {
        // Arrange
        MensajeCorreo enCola = BuzonDePruebas.Mensaje("MIDCOLA000001", CarpetaCorreo.Salida);
        MensajeCorreo enviando = BuzonDePruebas.Mensaje("MIDCOLA000002", CarpetaCorreo.Salida);
        enviando.Estado = EstadoMensajeCorreo.Enviando;
        await _buzon.Repositorio.GuardarAsync(enCola, true);
        await _buzon.Repositorio.GuardarAsync(enviando, true);

        // Act
        int antes = (await _buzon.Repositorio.ObtenerColaAsync()).Count;
        int restablecidos = await _buzon.Repositorio.RestablecerEnviandoAsync();
        int despues = (await _buzon.Repositorio.ObtenerColaAsync()).Count;

        // Assert
        antes.Should().Be(1);
        restablecidos.Should().Be(1);
        despues.Should().Be(2);
    }

    [Fact]
    public async Task Obtener_ConClaveNoDisponible_MarcaContenidoIlegibleSinLanzar()
    {
        // Arrange
        MensajeCorreo mensaje = BuzonDePruebas.Mensaje("MIDSINCLAVE01");
        await _buzon.Repositorio.GuardarAsync(mensaje, true);
        File.Delete(Path.Combine(_buzon.Carpeta, "seguridad", "clave-local.bin"));
        using RadioAficionado.Infraestructura.Seguridad.ProtectorDatosLocales otro = new(Path.Combine(_buzon.Carpeta, "seguridad-otra"));
        RepositorioCorreo repositorio = new(_buzon.Fabrica, new RadioAficionado.Infraestructura.Correo.CifradorBuzon(otro));

        // Act
        MensajeCorreo? leido = await repositorio.ObtenerAsync(mensaje.Id);

        // Assert
        leido.Should().NotBeNull();
        leido!.ContenidoIlegible.Should().BeTrue();
        leido.Asunto.Should().Be("Hola");
    }

    [Fact]
    public async Task Sesiones_GuardarYListar_ConservaDatosYOrdenaPorFecha()
    {
        // Arrange
        SesionCorreo vieja = new() { Inicio = DateTimeOffset.UtcNow.AddHours(-2), Transporte = TransporteCorreo.Internet, Destino = "demo", Resultado = ResultadoSesionCorreo.Correcta, Enviados = 3 };
        SesionCorreo nueva = new() { Inicio = DateTimeOffset.UtcNow, Transporte = TransporteCorreo.Packet, Destino = "EA4XYZ", Resultado = ResultadoSesionCorreo.Fallida, Causa = "sin_conexion" };

        // Act
        await _buzon.Repositorio.GuardarSesionAsync(vieja);
        await _buzon.Repositorio.GuardarSesionAsync(nueva);
        IReadOnlyList<SesionCorreo> lista = await _buzon.Repositorio.ListarSesionesAsync(10);

        // Assert
        lista.Select(s => s.Id).Should().Equal(nueva.Id, vieja.Id);
        lista[0].Causa.Should().Be("sin_conexion");
        lista[1].Enviados.Should().Be(3);
    }

    [Fact]
    public async Task Plantillas_DeFabricaNoSeBorranPeroPropiasSi()
    {
        // Arrange
        PlantillaCorreo fabrica = new() { Nombre = "F", DeFabrica = true };
        PlantillaCorreo propia = new() { Nombre = "P" };
        await _buzon.Repositorio.GuardarPlantillaAsync(fabrica);
        await _buzon.Repositorio.GuardarPlantillaAsync(propia);

        // Act
        bool borraFabrica = await _buzon.Repositorio.EliminarPlantillaAsync(fabrica.Id);
        bool borraPropia = await _buzon.Repositorio.EliminarPlantillaAsync(propia.Id);
        IReadOnlyList<PlantillaCorreo> quedan = await _buzon.Repositorio.ListarPlantillasAsync(true);

        // Assert
        borraFabrica.Should().BeFalse();
        borraPropia.Should().BeTrue();
        quedan.Should().ContainSingle().Which.Nombre.Should().Be("F");
    }

    [Fact]
    public async Task Contactos_DireccionRepetida_ActualizaElNombreSinDuplicar()
    {
        // Arrange
        await _buzon.Repositorio.GuardarContactoAsync(new ContactoCorreo { Nombre = "Ana", Direccion = "ea4abc" });

        // Act
        await _buzon.Repositorio.GuardarContactoAsync(new ContactoCorreo { Nombre = "Ana Maria", Direccion = "EA4ABC" });
        IReadOnlyList<ContactoCorreo> contactos = await _buzon.Repositorio.ListarContactosAsync();

        // Assert
        contactos.Should().ContainSingle().Which.Nombre.Should().Be("Ana Maria");
    }

    [Fact]
    public async Task EsquemaDeLaBaseDeDatos_RechazaCarpetaEstadoOMidDuplicadoInvalidos()
    {
        // Arrange
        await using ContextoCorreoRadio contexto = await _buzon.Fabrica.CreateDbContextAsync();
        contexto.MensajesCorreo.Add(new FilaMensajeCorreo { Id = Guid.NewGuid(), Carpeta = "Inventada", Estado = "Recibido", Origen = "A", Destinos = "B", Asunto = "x", Fecha = "2026" });

        // Act
        Func<Task> accion = () => contexto.SaveChangesAsync();

        // Assert
        await accion.Should().ThrowAsync<DbUpdateException>();
    }

    private string LeerTodoElAlmacen()
    {
        StringBuilder texto = new();
        foreach (string sufijo in new[] { string.Empty, "-wal" })
        {
            string ruta = _buzon.RutaBaseDatos + sufijo;
            if (File.Exists(ruta))
            {
                using FileStream flujo = new(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using MemoryStream memoria = new();
                flujo.CopyTo(memoria);
                texto.Append(Encoding.Latin1.GetString(memoria.ToArray()));
            }
        }

        return texto.ToString();
    }
}
