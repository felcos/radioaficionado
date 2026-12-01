using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Data;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>Cifrado en reposo del buzon de emergencias del movil (ADR-043): en la base va cifrado, hacia fuera en claro.</summary>
public sealed class BuzonEmergenciasCifradoTests : IDisposable
{
    private const string Usuario = "usuario-1";
    private readonly ContextoIdentidadRadioAficionado _contexto;
    private readonly RepositorioBuzonEmergenciasMovilEf _real;
    private readonly RepositorioBuzonEmergenciasMovilCifrado _cifrado;

    public BuzonEmergenciasCifradoTests()
    {
        DbContextOptions<ContextoIdentidadRadioAficionado> opciones = new DbContextOptionsBuilder<ContextoIdentidadRadioAficionado>()
            .UseInMemoryDatabase("buzon_cifrado_" + Guid.NewGuid().ToString("N")).Options;
        _contexto = new ContextoIdentidadRadioAficionado(opciones);
        _real = new RepositorioBuzonEmergenciasMovilEf(_contexto);
        _cifrado = new RepositorioBuzonEmergenciasMovilCifrado(_real, new EphemeralDataProtectionProvider(), NullLogger<RepositorioBuzonEmergenciasMovilCifrado>.Instance);
    }

    public void Dispose() => _contexto.Dispose();

    private static MensajeEmergenciaMovil Nuevo(string json = "{\"notas\":\"Necesitamos ayuda\"}") => new()
    {
        Id = Guid.NewGuid(),
        UsuarioId = Usuario,
        Formulario = "ICS-213",
        CamposJson = json,
        Estado = EstadoMensajeEmergenciaMovil.Recibido,
        RecibidoEn = DateTime.UtcNow,
        ActualizadoEn = DateTime.UtcNow,
        CreadoEnCliente = DateTime.UtcNow,
    };

    [Fact]
    public async Task Agregar_GuardaCifradoEnLaBaseYDevuelveEnClaro()
    {
        // Arrange
        MensajeEmergenciaMovil mensaje = Nuevo();

        // Act
        (MensajeEmergenciaMovil guardado, bool nuevo) = await _cifrado.AgregarSiNoExisteAsync(mensaje);
        MensajeEmergenciaMovil? crudo = await _real.ObtenerAsync(Usuario, mensaje.Id);

        // Assert
        nuevo.Should().BeTrue();
        guardado.CamposJson.Should().Contain("Necesitamos ayuda");
        crudo!.CamposJson.Should().StartWith(RepositorioBuzonEmergenciasMovilCifrado.Prefijo).And.NotContain("Necesitamos");
    }

    [Fact]
    public async Task Obtener_DescifraElContenido()
    {
        // Arrange
        MensajeEmergenciaMovil mensaje = Nuevo();
        await _cifrado.AgregarSiNoExisteAsync(mensaje);

        // Act
        MensajeEmergenciaMovil? leido = await _cifrado.ObtenerAsync(Usuario, mensaje.Id);

        // Assert
        leido!.CamposJson.Should().Be("{\"notas\":\"Necesitamos ayuda\"}");
    }

    [Fact]
    public async Task ListarPendientes_DescifraTodos()
    {
        // Arrange
        await _cifrado.AgregarSiNoExisteAsync(Nuevo("{\"a\":\"uno\"}"));
        await _cifrado.AgregarSiNoExisteAsync(Nuevo("{\"a\":\"dos\"}"));

        // Act
        IReadOnlyList<MensajeEmergenciaMovil> lista = await _cifrado.ListarPendientesAsync(Usuario, 10);

        // Assert
        lista.Select(m => m.CamposJson).Should().BeEquivalentTo("{\"a\":\"uno\"}", "{\"a\":\"dos\"}");
    }

    [Fact]
    public async Task Agregar_ReintentoDelMismoId_NoDuplicaYDevuelveEnClaro()
    {
        // Arrange
        MensajeEmergenciaMovil mensaje = Nuevo();
        await _cifrado.AgregarSiNoExisteAsync(mensaje);

        // Act
        MensajeEmergenciaMovil reintento = Nuevo();
        reintento.Id = mensaje.Id;
        (MensajeEmergenciaMovil repetido, bool nuevo) = await _cifrado.AgregarSiNoExisteAsync(reintento);

        // Assert
        nuevo.Should().BeFalse();
        repetido.CamposJson.Should().Contain("Necesitamos ayuda");
    }

    [Fact]
    public async Task Obtener_FilaAnteriorSinCifrar_SeLeeTalCual()
    {
        // Arrange
        MensajeEmergenciaMovil antiguo = Nuevo("{\"x\":\"claro\"}");
        await _real.AgregarSiNoExisteAsync(antiguo);

        // Act
        MensajeEmergenciaMovil? leido = await _cifrado.ObtenerAsync(Usuario, antiguo.Id);

        // Assert
        leido!.CamposJson.Should().Be("{\"x\":\"claro\"}");
    }

    [Fact]
    public async Task Obtener_ConClaveDistinta_DevuelveNullYListarLoOmite()
    {
        // Arrange: otro proveedor efimero no puede descifrar lo guardado con el primero.
        MensajeEmergenciaMovil mensaje = Nuevo();
        await _cifrado.AgregarSiNoExisteAsync(mensaje);
        RepositorioBuzonEmergenciasMovilCifrado otraClave = new(_real, new EphemeralDataProtectionProvider(), NullLogger<RepositorioBuzonEmergenciasMovilCifrado>.Instance);

        // Act
        MensajeEmergenciaMovil? leido = await otraClave.ObtenerAsync(Usuario, mensaje.Id);
        IReadOnlyList<MensajeEmergenciaMovil> lista = await otraClave.ListarAsync(Usuario, 10);

        // Assert
        leido.Should().BeNull();
        lista.Should().BeEmpty();
    }

    [Fact]
    public void Cifrar_EsIdempotenteConLoYaCifrado()
    {
        // Arrange
        string una = _cifrado.Cifrar("{\"a\":\"b\"}");

        // Act
        string dos = _cifrado.Cifrar(una);

        // Assert
        dos.Should().Be(una);
    }
}
