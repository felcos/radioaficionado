using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Data;
using RadioAficionado.Web.Servicios.Admin;

namespace RadioAficionado.Web.Tests.Admin;

/// <summary>
/// L7 de la revision 2026-11-27 con SQLite en memoria: a diferencia de InMemory, SQLite SI aplica las claves foraneas, asi que prueba de verdad
/// que <c>DeleteBehavior.Restrict</c> de <c>autor_id</c> bloquea el borrado y que <see cref="ServicioEliminacionUsuarios"/> lo resuelve.
/// </summary>
public sealed class EliminacionUsuariosSqliteTests : IDisposable
{
    private readonly SqliteConnection _conexion = new("DataSource=:memory:");
    private readonly ServiceProvider _servicios;

    public EliminacionUsuariosSqliteTests()
    {
        _conexion.Open();

        // El modelo (pensado para Postgres) usa char_length en las restricciones CHECK; SQLite la trae con otro nombre (length).
        _conexion.CreateFunction("char_length", (string? texto) => texto?.Length ?? 0);
        ServiceCollection coleccion = new();
        coleccion.AddLogging();
        coleccion.AddDbContext<ContextoIdentidadRadioAficionado>(o => o.UseSqlite(_conexion));
        coleccion.AddIdentityCore<UsuarioRadio>(o => o.User.RequireUniqueEmail = true).AddEntityFrameworkStores<ContextoIdentidadRadioAficionado>();
        _servicios = coleccion.BuildServiceProvider();
        using IServiceScope ambito = _servicios.CreateScope();
        ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _servicios.Dispose();
        _conexion.Dispose();
    }

    private static async Task<UsuarioRadio> CrearUsuarioAsync(UserManager<UsuarioRadio> usuarios, string nombre)
    {
        UsuarioRadio usuario = new() { UserName = nombre, Email = nombre + "@ejemplo.test", Indicativo = nombre.ToUpperInvariant(), Nombre = nombre, FechaRegistro = DateTime.UtcNow };
        (await usuarios.CreateAsync(usuario, "Abcdef1!xyz")).Succeeded.Should().BeTrue();
        return usuario;
    }

    private static async Task SembrarForoAsync(ContextoIdentidadRadioAficionado contexto, string autorId, int hilos, int respuestas)
    {
        for (int i = 0; i < hilos; i++)
        {
            Guid hiloId = Guid.NewGuid();
            contexto.HilosForo.Add(new HiloForo { Id = hiloId, Titulo = "Hilo " + i, Contenido = "x", AutorId = autorId, Categoria = CategoriaForo.General, FechaCreacion = DateTime.UtcNow, FechaUltimaRespuesta = DateTime.UtcNow });
            for (int r = 0; r < respuestas; r++)
            {
                contexto.RespuestasForo.Add(new RespuestaForo { Id = Guid.NewGuid(), HiloId = hiloId, Contenido = "r", AutorId = autorId, FechaCreacion = DateTime.UtcNow });
            }
        }

        await contexto.SaveChangesAsync();
    }

    [Fact]
    public async Task BorrarSinReasignar_UsuarioConForo_FallaPorLaClaveForaneaRestrict()
    {
        // Arrange
        using IServiceScope ambito = _servicios.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        ContextoIdentidadRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
        UsuarioRadio autor = await CrearUsuarioAsync(usuarios, "ea1frk");
        await SembrarForoAsync(contexto, autor.Id, 1, 0);

        // Act
        Func<Task> borrar = async () => await usuarios.DeleteAsync(autor);

        // Assert
        await borrar.Should().ThrowAsync<DbUpdateException>("SQLite aplica la FK Restrict que InMemory ignora");
    }

    [Fact]
    public async Task Eliminar_UsuarioConHilosYRespuestas_ReasignaAlUsuarioEliminadoYBorraLaCuenta()
    {
        // Arrange
        using IServiceScope ambito = _servicios.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        ContextoIdentidadRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
        UsuarioRadio autor = await CrearUsuarioAsync(usuarios, "ea1del");
        UsuarioRadio otro = await CrearUsuarioAsync(usuarios, "ea1otr");
        await SembrarForoAsync(contexto, autor.Id, 2, 2);
        await SembrarForoAsync(contexto, otro.Id, 1, 1);
        ServicioEliminacionUsuarios servicio = new(contexto, usuarios, new UnidadDeTrabajoIdentidad(contexto), NullLogger<ServicioEliminacionUsuarios>.Instance);

        // Act
        ResultadoEliminacionUsuario resultado = await servicio.EliminarAsync(autor);
        contexto.ChangeTracker.Clear();

        // Assert
        resultado.Correcto.Should().BeTrue();
        resultado.HilosReasignados.Should().Be(2);
        resultado.RespuestasReasignadas.Should().Be(4);
        (await usuarios.FindByIdAsync(autor.Id)).Should().BeNull();
        (await contexto.HilosForo.CountAsync(h => h.AutorId == ServicioEliminacionUsuarios.IdUsuarioEliminado)).Should().Be(2);
        (await contexto.RespuestasForo.CountAsync(r => r.AutorId == ServicioEliminacionUsuarios.IdUsuarioEliminado)).Should().Be(4);
        (await contexto.HilosForo.CountAsync(h => h.AutorId == otro.Id)).Should().Be(1, "los mensajes de los demas no se tocan");
    }

    [Fact]
    public async Task Eliminar_UsuarioSinForo_BorraLaCuentaSinReasignarNada()
    {
        // Arrange
        using IServiceScope ambito = _servicios.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        ContextoIdentidadRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
        UsuarioRadio autor = await CrearUsuarioAsync(usuarios, "ea1sin");
        ServicioEliminacionUsuarios servicio = new(contexto, usuarios, new UnidadDeTrabajoIdentidad(contexto), NullLogger<ServicioEliminacionUsuarios>.Instance);

        // Act
        ResultadoEliminacionUsuario resultado = await servicio.EliminarAsync(autor);

        // Assert
        resultado.Correcto.Should().BeTrue();
        resultado.HilosReasignados.Should().Be(0);
        (await usuarios.FindByIdAsync(autor.Id)).Should().BeNull();
    }

    [Fact]
    public async Task Eliminar_VariasVeces_ReutilizaLaMismaCuentaReservada()
    {
        // Arrange
        using IServiceScope ambito = _servicios.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        ContextoIdentidadRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
        ServicioEliminacionUsuarios servicio = new(contexto, usuarios, new UnidadDeTrabajoIdentidad(contexto), NullLogger<ServicioEliminacionUsuarios>.Instance);
        UsuarioRadio a = await CrearUsuarioAsync(usuarios, "ea1uno");
        UsuarioRadio b = await CrearUsuarioAsync(usuarios, "ea1dos");
        await SembrarForoAsync(contexto, a.Id, 1, 0);
        await SembrarForoAsync(contexto, b.Id, 1, 0);

        // Act
        await servicio.EliminarAsync(a);
        await servicio.EliminarAsync(b);

        // Assert
        (await contexto.Users.CountAsync(u => u.Id == ServicioEliminacionUsuarios.IdUsuarioEliminado)).Should().Be(1);
        (await contexto.HilosForo.CountAsync(h => h.AutorId == ServicioEliminacionUsuarios.IdUsuarioEliminado)).Should().Be(2);
    }

    [Fact]
    public async Task Eliminar_LaCuentaReservada_SeRechaza()
    {
        // Arrange
        using IServiceScope ambito = _servicios.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        ContextoIdentidadRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
        ServicioEliminacionUsuarios servicio = new(contexto, usuarios, new UnidadDeTrabajoIdentidad(contexto), NullLogger<ServicioEliminacionUsuarios>.Instance);

        // Act
        ResultadoEliminacionUsuario resultado = await servicio.EliminarAsync(new UsuarioRadio { Id = ServicioEliminacionUsuarios.IdUsuarioEliminado });

        // Assert
        resultado.Correcto.Should().BeFalse();
    }
}
