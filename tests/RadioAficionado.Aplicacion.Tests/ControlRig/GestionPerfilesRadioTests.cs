using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.Tests.ControlRig;

/// <summary>
/// Repositorio de perfiles en memoria para las pruebas.
/// </summary>
internal sealed class RepositorioPerfilesEnMemoria : IRepositorioPerfilesRadio
{
    private readonly List<PerfilRadio> _perfiles = new();

    public Guid? Activo { get; set; }

    public Task<IReadOnlyList<PerfilRadio>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PerfilRadio>>(_perfiles.ToList());

    public Task<PerfilRadio?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult(_perfiles.FirstOrDefault(p => p.Id == id));

    public Task GuardarAsync(PerfilRadio perfil, CancellationToken ct = default)
    {
        int indice = _perfiles.FindIndex(p => p.Id == perfil.Id);
        if (indice >= 0)
        {
            _perfiles[indice] = perfil;
        }
        else
        {
            _perfiles.Add(perfil);
        }

        return Task.CompletedTask;
    }

    public Task<bool> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        bool habia = _perfiles.RemoveAll(p => p.Id == id) > 0;
        if (Activo == id)
        {
            Activo = null;
        }

        return Task.FromResult(habia);
    }

    public Task<Guid?> ObtenerActivoAsync(CancellationToken ct = default) => Task.FromResult(Activo);

    public Task EstablecerActivoAsync(Guid? id, CancellationToken ct = default)
    {
        Activo = id;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Pruebas de <see cref="GestorPerfilesRadio"/>: nombre unico, aprobacion local, eliminacion con confirmacion.
/// </summary>
public sealed class GestorPerfilesRadioTests
{
    private static readonly CatalogoRadios _catalogo = new(
        new List<ModeloCatalogo> { new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable), new(1, "Hamlib", "Dummy", EstabilidadModelo.Estable) },
        OrigenCatalogo.Motor, null, null);

    private static ContextoValidacionPerfil Local() => new(_catalogo, new[] { "COM3", "COM4" }, new[] { "Automatico" }, true);

    private static ContextoValidacionPerfil Remoto() => new(_catalogo, new[] { "COM3", "COM4" }, new[] { "Automatico" }, false);

    private static PerfilRadio Perfil(string nombre = "HF") => new()
    {
        Nombre = nombre,
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        BitsDeParada = 2
    };

    [Fact]
    public async Task GuardarAsync_PerfilValido_LoGuardaConFechas()
    {
        // Arrange
        RepositorioPerfilesEnMemoria repositorio = new();
        GestorPerfilesRadio gestor = new(repositorio);

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil(), Local());

        // Assert
        resultado.Exito.Should().BeTrue();
        (await gestor.ListarAsync()).Should().ContainSingle();
        resultado.Perfil!.FechaModificacion.Should().BeOnOrAfter(resultado.Perfil.FechaCreacion);
    }

    [Fact]
    public async Task GuardarAsync_NombreRepetido_RechazaIndicandoElConflicto()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());
        await gestor.GuardarAsync(Perfil("HF"), Local());

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil("hf"), Local());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.NombreDuplicado.Should().BeTrue();
        resultado.Errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Nombre));
    }

    [Fact]
    public async Task GuardarAsync_EditarElMismoPerfilConSuNombre_NoEsConflicto()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());
        PerfilRadio original = (await gestor.GuardarAsync(Perfil("HF"), Local())).Perfil!;

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(original with { Baudios = 19200 }, Local());

        // Assert
        resultado.Exito.Should().BeTrue();
        (await gestor.ListarAsync()).Should().ContainSingle();
        resultado.Perfil!.FechaCreacion.Should().Be(original.FechaCreacion);
    }

    [Fact]
    public async Task GuardarAsync_PerfilInvalido_NoSeGuarda()
    {
        // Arrange
        RepositorioPerfilesEnMemoria repositorio = new();
        GestorPerfilesRadio gestor = new(repositorio);

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil() with { Baudios = 1 }, Local());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Errores.Should().NotBeEmpty();
        (await repositorio.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task GuardarAsync_PerfilQueLlegaDeFuera_QuedaPendiente()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil(), Remoto());

        // Assert
        resultado.Perfil!.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
        resultado.Perfil.Origen.Should().Be(OrigenPerfil.Remoto);
        resultado.Perfil.EsActivable.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarAsync_PerfilAprobadoEditadoDesdeFuera_VuelveAPendiente()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());
        PerfilRadio aprobado = (await gestor.GuardarAsync(Perfil(), Local())).Perfil!;
        aprobado.Estado.Should().Be(EstadoAprobacionPerfil.Aprobado);

        // Act
        ResultadoGuardadoPerfil editado = await gestor.GuardarAsync(aprobado with { Baudios = 19200 }, Remoto());

        // Assert
        editado.Perfil!.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
    }

    [Fact]
    public async Task GuardarAsync_PerfilLocal_ConservaSuEstado()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil(), Local());

        // Assert
        resultado.Perfil!.Estado.Should().Be(EstadoAprobacionPerfil.Aprobado);
        resultado.Perfil.Origen.Should().Be(OrigenPerfil.Local);
    }

    [Fact]
    public async Task AprobarAsync_PerfilPendienteCompleto_QuedaAprobado()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());
        PerfilRadio pendiente = (await gestor.GuardarAsync(Perfil(), Remoto())).Perfil!;

        // Act
        ResultadoOperacionPerfil resultado = await gestor.AprobarAsync(pendiente.Id, Local());

        // Assert
        resultado.Should().Be(ResultadoOperacionPerfil.Hecho);
        (await gestor.ObtenerAsync(pendiente.Id))!.EsActivable.Should().BeTrue();
    }

    [Fact]
    public async Task AprobarAsync_PerfilSinPuerto_NoSeAprueba()
    {
        // Arrange
        RepositorioPerfilesEnMemoria repositorio = new();
        GestorPerfilesRadio gestor = new(repositorio);
        PerfilRadio importado = Perfil() with { Puerto = string.Empty, Estado = EstadoAprobacionPerfil.Pendiente, Origen = OrigenPerfil.Importado };
        await repositorio.GuardarAsync(importado);

        // Act
        ResultadoOperacionPerfil resultado = await gestor.AprobarAsync(importado.Id, Local());

        // Assert
        resultado.Should().Be(ResultadoOperacionPerfil.Invalido);
        (await repositorio.ObtenerAsync(importado.Id))!.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
    }

    [Fact]
    public async Task AprobarAsync_PerfilInexistente_NoEncontrado()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());

        // Act & Assert
        (await gestor.AprobarAsync(Guid.NewGuid(), Local())).Should().Be(ResultadoOperacionPerfil.NoEncontrado);
    }

    [Fact]
    public async Task EliminarAsync_SinConfirmar_PideConfirmacionYNoBorra()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());
        PerfilRadio perfil = (await gestor.GuardarAsync(Perfil(), Local())).Perfil!;

        // Act
        ResultadoOperacionPerfil resultado = await gestor.EliminarAsync(perfil.Id, confirmado: false);

        // Assert
        resultado.Should().Be(ResultadoOperacionPerfil.RequiereConfirmacion);
        (await gestor.ListarAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task EliminarAsync_PerfilActivo_DesconectaAntesDeBorrar()
    {
        // Arrange
        RepositorioPerfilesEnMemoria repositorio = new();
        GestorPerfilesRadio gestor = new(repositorio);
        PerfilRadio perfil = (await gestor.GuardarAsync(Perfil(), Local())).Perfil!;
        repositorio.Activo = perfil.Id;
        List<string> orden = new();
        Func<Task> desconectar = () =>
        {
            orden.Add("desconectar");
            return Task.CompletedTask;
        };

        // Act
        ResultadoOperacionPerfil resultado = await gestor.EliminarAsync(perfil.Id, confirmado: true, desconectar);
        orden.Add("borrado:" + (await repositorio.ObtenerAsync(perfil.Id) is null));

        // Assert
        resultado.Should().Be(ResultadoOperacionPerfil.Hecho);
        orden.Should().Equal("desconectar", "borrado:True");
        repositorio.Activo.Should().BeNull();
    }

    [Fact]
    public async Task EliminarAsync_PerfilNoActivo_NoDesconecta()
    {
        // Arrange
        RepositorioPerfilesEnMemoria repositorio = new();
        GestorPerfilesRadio gestor = new(repositorio);
        PerfilRadio perfil = (await gestor.GuardarAsync(Perfil(), Local())).Perfil!;
        bool desconectado = false;

        // Act
        await gestor.EliminarAsync(perfil.Id, true, () =>
        {
            desconectado = true;
            return Task.CompletedTask;
        });

        // Assert
        desconectado.Should().BeFalse();
    }

    [Fact]
    public async Task EliminarAsync_Inexistente_NoEncontrado()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());

        // Act & Assert
        (await gestor.EliminarAsync(Guid.NewGuid(), true)).Should().Be(ResultadoOperacionPerfil.NoEncontrado);
    }

    [Fact]
    public async Task ListarAsync_DevuelveOrdenadoPorNombre()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());
        await gestor.GuardarAsync(Perfil("VHF"), Local());
        await gestor.GuardarAsync(Perfil("HF"), Local());

        // Act
        IReadOnlyList<PerfilRadio> perfiles = await gestor.ListarAsync();

        // Assert
        perfiles.Select(p => p.Nombre).Should().Equal("HF", "VHF");
    }

    [Fact]
    public async Task ObtenerActivoAsync_ConActivo_LoDevuelve()
    {
        // Arrange
        RepositorioPerfilesEnMemoria repositorio = new();
        GestorPerfilesRadio gestor = new(repositorio);
        PerfilRadio perfil = (await gestor.GuardarAsync(Perfil(), Local())).Perfil!;
        repositorio.Activo = perfil.Id;

        // Act & Assert
        (await gestor.ObtenerActivoAsync())!.Id.Should().Be(perfil.Id);
    }
}

/// <summary>
/// Pruebas de exportacion e importacion de perfiles: sin credenciales ni rutas locales y siempre pendientes.
/// </summary>
public sealed class ExportadorPerfilesRadioTests
{
    private static PerfilRadio Perfil(string nombre = "HF") => new()
    {
        Nombre = nombre,
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        PuertoPtt = "COM4",
        MetodoPtt = MetodoPttPerfil.Rts,
        HostRigctld = "192.168.1.9",
        Baudios = 38400,
        BitsDeParada = 2,
        Split = ModoSplit.Simulado,
        DesplazamientoTransverterHz = 116_000_000
    };

    [Fact]
    public void Exportar_QuitaPuertosHostEIdentificador()
    {
        // Act
        string json = ExportadorPerfilesRadio.Exportar(new[] { Perfil() });

        // Assert
        json.Should().NotContain("COM3");
        json.Should().NotContain("COM4");
        json.Should().NotContain("192.168.1.9");
        json.Should().Contain(ExportadorPerfilesRadio.Formato);
    }

    [Fact]
    public void ExportarEImportar_RecuperaLosAjustesSinPuerto()
    {
        // Arrange
        string json = ExportadorPerfilesRadio.Exportar(new[] { Perfil() });

        // Act
        ResultadoImportacionPerfiles resultado = ExportadorPerfilesRadio.Importar(json);

        // Assert
        resultado.Perfiles.Should().ContainSingle();
        PerfilRadio importado = resultado.Perfiles[0];
        importado.Nombre.Should().Be("HF");
        importado.IdModeloHamlib.Should().Be(1036);
        importado.BitsDeParada.Should().Be(2);
        importado.MetodoPtt.Should().Be(MetodoPttPerfil.Rts);
        importado.Split.Should().Be(ModoSplit.Simulado);
        importado.DesplazamientoTransverterHz.Should().Be(116_000_000);
        importado.Puerto.Should().BeEmpty();
        importado.PuertoPtt.Should().BeNull();
        importado.HostRigctld.Should().Be("localhost");
    }

    [Fact]
    public void Importar_SiempreDejaLosPerfilesPendientesConNuevoIdYOrigenImportado()
    {
        // Arrange: aunque el archivo diga "Aprobado", al importar se fuerza Pendiente.
        string json = ExportadorPerfilesRadio.Exportar(new[] { Perfil() with { Estado = EstadoAprobacionPerfil.Aprobado } })
            .Replace("\"Pendiente\"", "\"Aprobado\"", StringComparison.Ordinal);

        // Act
        ResultadoImportacionPerfiles resultado = ExportadorPerfilesRadio.Importar(json);

        // Assert
        PerfilRadio importado = resultado.Perfiles.Single();
        importado.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
        importado.Origen.Should().Be(OrigenPerfil.Importado);
        importado.Id.Should().NotBe(Guid.Empty);
        resultado.Avisos.Should().NotBeEmpty();
    }

    [Fact]
    public void Importar_DosVeces_GeneraIdentificadoresDistintos()
    {
        // Arrange
        string json = ExportadorPerfilesRadio.Exportar(new[] { Perfil() });

        // Act
        Guid a = ExportadorPerfilesRadio.Importar(json).Perfiles.Single().Id;
        Guid b = ExportadorPerfilesRadio.Importar(json).Perfiles.Single().Id;

        // Assert
        a.Should().NotBe(b);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no es json")]
    [InlineData("[]")]
    [InlineData("{\"formato\":\"otra-cosa\",\"version\":1,\"perfiles\":[]}")]
    [InlineData("{\"formato\":\"radioaficionado-perfiles-radio\",\"version\":99,\"perfiles\":[]}")]
    [InlineData("{\"formato\":\"radioaficionado-perfiles-radio\",\"version\":1}")]
    public void Importar_ArchivoNoValido_LanzaFormatException(string json)
    {
        // Act
        Action accion = () => ExportadorPerfilesRadio.Importar(json);

        // Assert
        accion.Should().Throw<FormatException>();
    }

    [Fact]
    public void Importar_ArchivoDemasiadoGrande_LanzaFormatException()
    {
        // Arrange
        string json = "{\"formato\":\"radioaficionado-perfiles-radio\",\"version\":1,\"perfiles\":[],\"relleno\":\""
            + new string('x', ExportadorPerfilesRadio.TamanoMaximoBytes) + "\"}";

        // Act
        Action accion = () => ExportadorPerfilesRadio.Importar(json);

        // Assert
        accion.Should().Throw<FormatException>().WithMessage("*grande*");
    }

    [Fact]
    public void Importar_PerfilConEnumeradoDesconocido_SeDescartaConAvisoYSigueConLosDemas()
    {
        // Arrange
        string json = ExportadorPerfilesRadio.Exportar(new[] { Perfil("A"), Perfil("B") });
        using JsonDocument doc = JsonDocument.Parse(json);
        string roto = json.Replace("\"Rts\"", "\"Telepatia\"", StringComparison.Ordinal);
        int apariciones = (roto.Length - roto.Replace("Telepatia", string.Empty, StringComparison.Ordinal).Length) / "Telepatia".Length;
        apariciones.Should().Be(2);
        int primera = roto.IndexOf("Telepatia", StringComparison.Ordinal);
        int segunda = roto.IndexOf("Telepatia", primera + 1, StringComparison.Ordinal);
        string soloUnoRoto = roto[..segunda] + "Rts" + roto[(segunda + "Telepatia".Length)..];

        // Act
        ResultadoImportacionPerfiles resultado = ExportadorPerfilesRadio.Importar(soloUnoRoto);

        // Assert
        resultado.Perfiles.Should().ContainSingle();
        resultado.Avisos.Should().Contain(a => a.Contains("descarta", StringComparison.Ordinal));
    }

    [Fact]
    public void Importar_MasDelMaximoDePerfiles_SoloSeLeenLosPrimeros()
    {
        // Arrange
        List<PerfilRadio> muchos = Enumerable.Range(0, ExportadorPerfilesRadio.MaximoPerfiles + 5).Select(i => Perfil("P" + i)).ToList();
        string json = ExportadorPerfilesRadio.Exportar(muchos);

        // Act
        ResultadoImportacionPerfiles resultado = ExportadorPerfilesRadio.Importar(json);

        // Assert
        resultado.Perfiles.Should().HaveCount(ExportadorPerfilesRadio.MaximoPerfiles);
        resultado.Avisos.Should().Contain(a => a.Contains("primeros", StringComparison.Ordinal));
    }

    [Fact]
    public void Importar_NombreVacio_SeAsignaUnoPorDefecto()
    {
        // Arrange
        string json = ExportadorPerfilesRadio.Exportar(new[] { Perfil("") });

        // Act
        ResultadoImportacionPerfiles resultado = ExportadorPerfilesRadio.Importar(json);

        // Assert
        resultado.Perfiles.Single().Nombre.Should().Be("Perfil importado");
    }
}
