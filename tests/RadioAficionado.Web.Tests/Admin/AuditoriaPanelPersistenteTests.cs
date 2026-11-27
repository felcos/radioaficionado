using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Web.Servicios.Admin;

namespace RadioAficionado.Web.Tests.Admin;

/// <summary>M6 de la revision 2026-11-27: la auditoria del panel se persiste (log rotado y cifrado), sobrevive a reinicios y no se vacia con una avalancha de denegaciones.</summary>
public sealed class AuditoriaPanelPersistenteTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-audit-" + Guid.NewGuid().ToString("N"));
    private readonly EphemeralDataProtectionProvider _proteccion = new();

    private string Ruta => Path.Combine(_carpeta, AlmacenAuditoriaPanel.NombreFichero);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, recursive: true);
        }
        catch (IOException)
        {
            // Carpeta temporal: limpieza de mejor esfuerzo.
        }
    }

    private AlmacenAuditoriaPanel Almacen(IDataProtectionProvider? proveedor = null)
        => new(proveedor ?? _proteccion, Ruta, NullLogger<AlmacenAuditoriaPanel>.Instance);

    [Fact]
    public void Registro_TrasReiniciar_RecuperaLasAccionesGuardadas()
    {
        // Arrange
        RegistroPanelAdmin antes = new(TimeProvider.System, Almacen());
        antes.AnotarAccion("admin", "usuario EA1AAA: bloqueado");
        antes.AnotarAccion("admin", "correo: ajustes guardados");

        // Act
        RegistroPanelAdmin despues = new(TimeProvider.System, Almacen());

        // Assert
        despues.Acciones().Select(a => a.Detalle).Should().Equal("correo: ajustes guardados", "usuario EA1AAA: bloqueado");
    }

    [Fact]
    public void Registro_Accesos_RecuerdaElUltimoAccesoPorUsuarioTambienTrasReiniciar()
    {
        // Arrange
        RegistroPanelAdmin antes = new(TimeProvider.System, Almacen());
        antes.AnotarAcceso("u-1", "EA1AAA", "10.0.0.1");
        antes.AnotarAcceso("u-1", "EA1AAA", "10.0.0.7");

        // Act
        RegistroPanelAdmin despues = new(TimeProvider.System, Almacen());
        (DateTimeOffset Momento, string Ip)? ultimo = despues.UltimoAcceso("u-1");

        // Assert
        ultimo.Should().NotBeNull();
        ultimo!.Value.Ip.Should().Be("10.0.0.7");
        despues.UltimoAcceso("otro").Should().BeNull();
    }

    [Fact]
    public void Fichero_ContieneLosEventosCifrados_NoEnClaro()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System, Almacen());

        // Act
        registro.AnotarAcceso("u-secreto", "EA9ZZZ", "203.0.113.77");
        string contenido = File.ReadAllText(Ruta);

        // Assert
        contenido.Should().NotBeNullOrWhiteSpace();
        contenido.Should().NotContain("203.0.113.77").And.NotContain("EA9ZZZ").And.NotContain("u-secreto");
    }

    [Fact]
    public void Fichero_NaceConPermisosPrivados()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System, Almacen());

        // Act
        registro.AnotarAccion("admin", "accion");

        // Assert
        RadioAficionado.Compartido.Seguridad.ArchivoSecreto.EsPrivado(Ruta).Should().BeTrue();
    }

    [Fact]
    public void Registro_AvalanchaDeDenegaciones_NoExpulsaLasAccionesNiLaEvidenciaPersistida()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System, Almacen());
        registro.AnotarAccion("admin", "usuario EA1AAA: ELIMINADO");

        // Act
        for (int i = 0; i < RegistroPanelAdmin.Capacidad + 50; i++)
        {
            registro.AnotarDenegado("198.51.100." + (i % 250), string.Empty, "/Admin/x" + i);
        }

        RegistroPanelAdmin reiniciado = new(TimeProvider.System, Almacen());

        // Assert
        registro.Acciones().Should().ContainSingle(a => a.Detalle.Contains("ELIMINADO"));
        reiniciado.Acciones().Should().ContainSingle(a => a.Detalle.Contains("ELIMINADO"));
        registro.Denegados().Should().HaveCount(RegistroPanelAdmin.Capacidad);
    }

    [Fact]
    public void Almacen_SuperadoElTamano_RotaYConservaLosEventosAnteriores()
    {
        // Arrange
        AlmacenAuditoriaPanel almacen = Almacen();
        string relleno = new('x', 400);
        int escritos = 0;

        // Act
        while (!File.Exists(Ruta + ".1"))
        {
            almacen.Anadir(new EventoPanelAdmin(DateTimeOffset.UtcNow, "accion", "admin", relleno + escritos, true));
            escritos++;
            escritos.Should().BeLessThan(20_000, "la rotacion debe producirse al pasar el tamano maximo");
        }

        IReadOnlyList<EventoPanelAdmin> leidos = almacen.Leer();

        // Assert
        leidos.Should().HaveCount(escritos);
        leidos[0].Detalle.Should().EndWith("0");
        leidos[^1].Detalle.Should().EndWith((escritos - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Almacen_LineaCorruptaOCifradaConOtraClave_SeOmiteSinFallar()
    {
        // Arrange
        AlmacenAuditoriaPanel conOtraClave = Almacen(new EphemeralDataProtectionProvider());
        conOtraClave.Anadir(new EventoPanelAdmin(DateTimeOffset.UtcNow, "accion", "admin", "ajena", true));
        File.AppendAllText(Ruta, "esto no es una linea valida\n");
        AlmacenAuditoriaPanel propio = Almacen();
        propio.Anadir(new EventoPanelAdmin(DateTimeOffset.UtcNow, "accion", "admin", "propia", true));

        // Act
        IReadOnlyList<EventoPanelAdmin> leidos = propio.Leer();

        // Assert
        leidos.Should().ContainSingle().Which.Detalle.Should().Be("propia");
    }

    [Fact]
    public void Almacen_CarpetaImposibleDeEscribir_NoLanzaYLaMemoriaSigueFuncionando()
    {
        // Arrange: la "carpeta" es un fichero, asi que crear el log falla.
        Directory.CreateDirectory(_carpeta);
        string ocupada = Path.Combine(_carpeta, "ocupada");
        File.WriteAllText(ocupada, "x");
        AlmacenAuditoriaPanel almacen = new(_proteccion, Path.Combine(ocupada, "auditoria-panel.log"), NullLogger<AlmacenAuditoriaPanel>.Instance);
        RegistroPanelAdmin registro = new(TimeProvider.System, almacen);

        // Act
        Action anotar = () => registro.AnotarAccion("admin", "accion con el disco roto");

        // Assert
        anotar.Should().NotThrow();
        registro.Acciones().Should().ContainSingle();
    }

    [Fact]
    public void Registro_SaneaFormatoUnicodeYSaltosDeLinea()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System);

        // Act
        registro.AnotarDenegado("1.2.3.4", "malo\u202Eevil", "/Admin/a\r\nFalso: entrada\u2028inyectada\u200B");

        // Assert
        EventoPanelAdmin evento = registro.Denegados().Single();
        evento.Detalle.Should().NotContain("\u202E").And.NotContain("\u2028").And.NotContain("\u200B").And.NotContain("\r").And.NotContain("\n");
    }

    [Fact]
    public void Registro_SinAlmacen_FuncionaSoloEnMemoria()
    {
        // Arrange
        RegistroPanelAdmin registro = new(TimeProvider.System);

        // Act
        registro.AnotarAcceso("u", "EA1ZZZ", "1.1.1.1");

        // Assert
        registro.RutaAuditoria.Should().BeEmpty();
        registro.Accesos().Should().ContainSingle();
    }
}
