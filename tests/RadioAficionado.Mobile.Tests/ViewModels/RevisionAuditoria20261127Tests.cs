using FluentAssertions;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.Tests.Remoto;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>
/// Regresion de la revision 2026-11-27: H5 (una lectura fallida del almacen seguro no destruye la cola de emergencias) y M9 (la lista de la cola
/// se muta bajo candado).
/// </summary>
public sealed class RevisionAuditoria20261127Tests
{
    private const string ClaveColaLocal = "cola-emergencias";

    private static Dictionary<string, string> Campos() => new() { ["indicativo"] = "EA4SECRETO", ["lugar"] = "Calle Falsa 123", ["estado"] = "operativo" };

    [Fact]
    public async Task Cola_AlmacenSeguroDevuelveNullConColaCifradaExistente_NoPierdeElFicheroNiGeneraClaveNueva()
    {
        // Arrange: una cola con un mensaje pendiente, cifrada con la clave del almacen original.
        AlmacenSeguroEnMemoria original = new();
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil primera = new(local, new RelojManual(), new ProtectorDatosMovil(original));
        await primera.InicializarAsync();
        primera.Encolar("CHECKIN", Campos());
        string cifradoAntes = local.Contenido[ClaveColaLocal];

        // Act: el almacen "falla una vez": esta disponible pero no devuelve la clave (Keystore bloqueado, copia restaurada...).
        AlmacenSeguroEnMemoria vacio = new();
        ProtectorDatosMovil protector = new(vacio);
        ColaEmergenciasMovil reabierta = new(local, new RelojManual(), protector);
        await reabierta.InicializarAsync();
        reabierta.Encolar("CHECKIN", Campos());

        // Assert
        protector.ClaveIrrecuperable.Should().BeTrue();
        vacio.Contenido.Should().BeEmpty("no se debe generar una clave nueva sobre datos cifrados existentes");
        local.Contenido[ClaveColaLocal].Should().Be(cifradoAntes, "el fichero original no se sobrescribe");
        local.Contenido[ClaveColaLocal + ".ilegible"].Should().Be(cifradoAntes);
        reabierta.DatosIlegibles.Should().BeTrue();
    }

    [Fact]
    public async Task Cola_TrasRecuperarLaClave_VuelveALeerLosMensajesOriginales()
    {
        // Arrange
        AlmacenSeguroEnMemoria original = new();
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil primera = new(local, new RelojManual(), new ProtectorDatosMovil(original));
        await primera.InicializarAsync();
        primera.Encolar("CHECKIN", Campos());
        ColaEmergenciasMovil fallida = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));
        await fallida.InicializarAsync();

        // Act: el almacen vuelve a responder con la clave correcta.
        ColaEmergenciasMovil recuperada = new(local, new RelojManual(), new ProtectorDatosMovil(original));
        await recuperada.InicializarAsync();

        // Assert
        recuperada.DatosIlegibles.Should().BeFalse();
        recuperada.Mensajes.Should().ContainSingle().Which.Campos["indicativo"].Should().Be("EA4SECRETO");
    }

    [Fact]
    public async Task Protector_SinDatosPreviosYSinClave_GeneraLaClaveNuevaComoAntes()
    {
        // Arrange
        AlmacenSeguroEnMemoria seguro = new();
        ProtectorDatosMovil protector = new(seguro);

        // Act
        bool activo = await protector.InicializarAsync(() => false);

        // Assert
        activo.Should().BeTrue();
        protector.ClaveIrrecuperable.Should().BeFalse();
        seguro.Contenido.Should().HaveCount(1);
    }

    [Fact]
    public async Task Cola_EncolarYPasadaConcurrentes_NoPierdeMensajesNiLanza()
    {
        // Arrange
        AlmacenLocalEnMemoria local = new();
        ColaEmergenciasMovil cola = new(local, new RelojManual(), new ProtectorDatosMovil(new AlmacenSeguroEnMemoria()));

        // Act
        Task inicializar = Task.Run(() => cola.InicializarAsync());
        Task[] encolados = Enumerable.Range(0, 50).Select(_ => Task.Run(() => cola.Encolar("CHECKIN", Campos()))).ToArray();
        await Task.WhenAll(encolados.Append(inicializar));

        // Assert
        cola.Mensajes.Should().HaveCount(50);
        cola.Pendientes.Should().Be(50);
    }
}
