using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Data;
using RadioAficionado.Web.Servicios.Admin;
using RadioAficionado.Web.Tests.Cuenta;

namespace RadioAficionado.Web.Tests.Admin;

/// <summary>Panel de administracion, revision 2026-11-27: cierre de sesion forzado, ultimos accesos, exportacion CSV, auditoria persistente y borrado con foro.</summary>
[Trait("Category", "Integration")]
public sealed class PanelAdminRevision20261127Tests
{
    private static async Task<string> PedirAsync(HttpClient cliente, string ruta)
    {
        using HttpResponseMessage respuesta = await cliente.GetAsync(ruta);
        return await respuesta.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task CerrarSesiones_OtroUsuario_RenuevaElSelloYNoLoBloquea()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.CrearUsuarioAsync("ea4ses");
        string selloAntes = (await mundo.LeerUsuarioAsync("ea4ses"))!.SecurityStamp!;
        string id = MundoAdmin.IdDeFila(await PedirAsync(cliente, "/Admin/Usuarios"), "EA4SES");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/CerrarSesiones", new Dictionary<string, string> { ["id"] = id });
        UsuarioRadio? despues = await mundo.LeerUsuarioAsync("ea4ses");

        // Assert
        despues!.SecurityStamp.Should().NotBe(selloAntes);
        despues.LockoutEnd.Should().BeNull("cerrar sesiones no bloquea la cuenta");
        mundo.Services.GetRequiredService<RegistroPanelAdmin>().Acciones().Should().Contain(a => a.Detalle.Contains("sesiones cerradas"));
    }

    [Fact]
    public async Task CerrarSesiones_UnoMismo_Rechaza()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        UsuarioRadio? yo = await mundo.LeerUsuarioAsync("admin");
        string selloAntes = yo!.SecurityStamp!;

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/CerrarSesiones", new Dictionary<string, string> { ["id"] = yo.Id });
        UsuarioRadio? despues = await mundo.LeerUsuarioAsync("admin");

        // Assert
        despues!.SecurityStamp.Should().Be(selloAntes);
    }

    [Fact]
    public async Task CerrarSesiones_SinSerPropietario_Es404()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("ea4otro");

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsync("/Admin/CerrarSesiones", new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = "x" }));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Usuarios_TrasIniciarSesion_MuestraElUltimoAccesoYLaIp()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.ClienteAutenticadoAsync("ea4acc");

        // Act
        string html = await PedirAsync(cliente, "/Admin/Usuarios");
        string seguridad = await PedirAsync(cliente, "/Admin/Seguridad");

        // Assert
        RegistroPanelAdmin registro = mundo.Services.GetRequiredService<RegistroPanelAdmin>();
        registro.Accesos().Should().Contain(a => a.Detalle.StartsWith("EA4ACC "));
        html.Should().Contain(DateTime.UtcNow.ToString("yyyy-MM-dd"));
        seguridad.Should().Contain("EA4ACC");
    }

    [Fact]
    public async Task ExportarUsuarios_DevuelveCsvSinHashesNiSellos()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        string idOtro = await mundo.CrearUsuarioAsync("ea4csv");
        UsuarioRadio? otro = await mundo.LeerUsuarioAsync("ea4csv");

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/Admin/ExportarUsuarios");
        string csv = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        respuesta.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        respuesta.Content.Headers.ContentDisposition!.FileName.Should().StartWith("usuarios-");
        csv.Should().Contain("EA4CSV").And.Contain("ea4csv@ejemplo.test");
        csv.Should().NotContain(otro!.PasswordHash!).And.NotContain(otro.SecurityStamp!).And.NotContain(otro.ConcurrencyStamp!);
        idOtro.Should().NotBeNullOrWhiteSpace();
        mundo.Services.GetRequiredService<RegistroPanelAdmin>().Acciones().Should().Contain(a => a.Detalle.Contains("exportacion CSV"));
    }

    [Fact]
    public async Task ExportarUsuarios_RespetaElFiltroDeBloqueados()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.CrearUsuarioAsync("ea4blk");
        await mundo.CrearUsuarioAsync("ea4lib");
        string id = MundoAdmin.IdDeFila(await PedirAsync(cliente, "/Admin/Usuarios"), "EA4BLK");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Bloquear", new Dictionary<string, string> { ["id"] = id });

        // Act
        string csv = await PedirAsync(cliente, "/Admin/ExportarUsuarios?filtro=bloqueados");

        // Assert
        csv.Should().Contain("EA4BLK").And.NotContain("EA4LIB");
    }

    [Fact]
    public async Task ExportarUsuarios_SinSerPropietario_Es404()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("ea4ajeno");

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/Admin/ExportarUsuarios");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Auditoria_AccionDelAdministrador_QuedaEnElFicheroCifradoDeLaCarpetaDeAjustes()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        await mundo.CrearUsuarioAsync("ea4aud");
        string id = MundoAdmin.IdDeFila(await PedirAsync(cliente, "/Admin/Usuarios"), "EA4AUD");

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Bloquear", new Dictionary<string, string> { ["id"] = id });
        string fichero = Path.Combine(mundo.CarpetaAjustes, AlmacenAuditoriaPanel.NombreFichero);

        // Assert
        File.Exists(fichero).Should().BeTrue();
        File.ReadAllText(fichero).Should().NotContain("EA4AUD", "el fichero va cifrado");
        AlmacenAuditoriaPanel almacen = new(mundo.Services.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), fichero, Microsoft.Extensions.Logging.Abstractions.NullLogger<AlmacenAuditoriaPanel>.Instance);
        almacen.Leer().Should().Contain(e => e.Tipo == "accion" && e.Detalle.Contains("EA4AUD") && e.Detalle.Contains("bloqueado"));
    }

    [Fact]
    public async Task Eliminar_UsuarioConForoEnInMemory_ReasignaLosMensajesYBorraLaCuenta()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        string idAutor = await mundo.CrearUsuarioAsync("ea4frm");
        Guid hiloId = Guid.NewGuid();
        using (IServiceScope ambito = mundo.Services.CreateScope())
        {
            ContextoIdentidadRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
            contexto.HilosForo.Add(new HiloForo { Id = hiloId, Titulo = "Hilo", Contenido = "x", AutorId = idAutor, Categoria = CategoriaForo.General, FechaCreacion = DateTime.UtcNow, FechaUltimaRespuesta = DateTime.UtcNow });
            contexto.RespuestasForo.Add(new RespuestaForo { Id = Guid.NewGuid(), HiloId = hiloId, Contenido = "r", AutorId = idAutor, FechaCreacion = DateTime.UtcNow });
            await contexto.SaveChangesAsync();
        }

        // Act
        await MundoAdmin.EnviarAsync(cliente, "/Admin/ConfirmarEliminar?id=" + idAutor, "/Admin/Eliminar", new Dictionary<string, string> { ["id"] = idAutor, ["confirmacion"] = "EA4FRM", ["entiendo"] = "true" });

        // Assert
        (await mundo.LeerUsuarioAsync("ea4frm")).Should().BeNull();
        using IServiceScope comprobacion = mundo.Services.CreateScope();
        ContextoIdentidadRadioAficionado ctx = comprobacion.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
        ctx.HilosForo.Single(h => h.Id == hiloId).AutorId.Should().Be(ServicioEliminacionUsuarios.IdUsuarioEliminado);
        ctx.RespuestasForo.Single().AutorId.Should().Be(ServicioEliminacionUsuarios.IdUsuarioEliminado);
    }

    [Fact]
    public async Task Usuarios_CuentaReservadaDeUsuarioEliminado_NoApareceEnElListadoNiSePuedeGestionar()
    {
        // Arrange
        using MundoAdmin mundo = new();
        using HttpClient cliente = await mundo.ClienteAutenticadoAsync("admin");
        string idAutor = await mundo.CrearUsuarioAsync("ea4rsv");
        using (IServiceScope ambito = mundo.Services.CreateScope())
        {
            IServicioEliminacionUsuarios servicio = ambito.ServiceProvider.GetRequiredService<IServicioEliminacionUsuarios>();
            UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
            (await servicio.EliminarAsync((await usuarios.FindByIdAsync(idAutor))!)).Correcto.Should().BeTrue();
        }

        // Act
        string html = await PedirAsync(cliente, "/Admin/Usuarios");
        await MundoAdmin.EnviarAsync(cliente, "/Admin/Usuarios", "/Admin/Desbloquear", new Dictionary<string, string> { ["id"] = ServicioEliminacionUsuarios.IdUsuarioEliminado });

        // Assert
        html.Should().NotContain(ServicioEliminacionUsuarios.IndicativoUsuarioEliminado);
        using IServiceScope fin = mundo.Services.CreateScope();
        UsuarioRadio? reservada = await fin.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>().FindByIdAsync(ServicioEliminacionUsuarios.IdUsuarioEliminado);
        reservada.Should().NotBeNull();
        reservada!.LockoutEnd.Should().Be(DateTimeOffset.MaxValue);
        reservada.PasswordHash.Should().BeNull();
    }
}
