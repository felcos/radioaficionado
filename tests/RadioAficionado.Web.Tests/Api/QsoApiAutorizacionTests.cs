using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Api;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Autenticacion;

namespace RadioAficionado.Web.Tests.Api;

/// <summary>
/// Regresion de H1 (auditoria de seguridad 2026-11-26): un usuario registrado cualquiera no puede escribir ni borrar en el log global,
/// la lectura anonima no expone Notas y el lote de sincronizacion tiene tope.
/// </summary>
public sealed class QsoApiAutorizacionTests
{
    private static IAuthorizationService CrearServicioDeAutorizacion(string? propietarios)
    {
        Dictionary<string, string?> valores = new();
        if (propietarios is not null)
        {
            string[] lista = propietarios.Split(',');
            for (int i = 0; i < lista.Length; i++)
            {
                valores[$"{PoliticasWeb.ClaveConfiguracionPropietarios}:{i}"] = lista[i];
            }
        }

        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AddSingleton(configuracion);
        servicios.AddAuthentication();
        servicios.AgregarPoliticaPropietarioDelSitio();
        return servicios.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
    }

    private static ClaimsPrincipal Usuario(string id, string nombre)
    {
        ClaimsIdentity identidad = new(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, id),
            new Claim(ClaimTypes.Name, nombre)
        }, "Prueba");
        return new ClaimsPrincipal(identidad);
    }

    [Fact]
    public async Task Politica_UsuarioRegistradoCualquiera_NoEsPropietario()
    {
        // Arrange
        IAuthorizationService autorizacion = CrearServicioDeAutorizacion("EA1DUENO");

        // Act
        AuthorizationResult resultado = await autorizacion.AuthorizeAsync(Usuario("u-2", "EA9OTRO"), null, PoliticasWeb.PropietarioDelSitio);

        // Assert
        resultado.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Politica_SinPropietariosConfigurados_NadieEscribe()
    {
        // Arrange
        IAuthorizationService autorizacion = CrearServicioDeAutorizacion(null);

        // Act
        AuthorizationResult resultado = await autorizacion.AuthorizeAsync(Usuario("u-1", "EA1DUENO"), null, PoliticasWeb.PropietarioDelSitio);

        // Assert
        resultado.Succeeded.Should().BeFalse();
    }

    [Theory]
    [InlineData("u-1", "EA1DUENO")]
    [InlineData("U-1", "otro")]
    [InlineData("u-1", "x")]
    public async Task Politica_PropietarioPorId_Autoriza(string id, string nombre)
    {
        // Arrange
        IAuthorizationService autorizacion = CrearServicioDeAutorizacion("EA1DUENO,u-1");

        // Act
        AuthorizationResult resultado = await autorizacion.AuthorizeAsync(Usuario(id, nombre), null, PoliticasWeb.PropietarioDelSitio);

        // Assert
        resultado.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("EA1DUENO")]
    [InlineData("ea1dueno")]
    public async Task Politica_UsuarioConElNombreDelPropietarioPeroOtroId_NoAutoriza(string nombre)
    {
        // Arrange: el nombre de usuario es editable y se registra sin verificar, asi que no puede dar acceso (H1).
        IAuthorizationService autorizacion = CrearServicioDeAutorizacion("u-1");

        // Act
        AuthorizationResult resultado = await autorizacion.AuthorizeAsync(Usuario("u-99", nombre), null, PoliticasWeb.PropietarioDelSitio);

        // Assert
        resultado.Succeeded.Should().BeFalse();
    }

    [Theory]
    [InlineData(nameof(QsoApiController.Crear))]
    [InlineData(nameof(QsoApiController.Sincronizar))]
    [InlineData(nameof(QsoApiController.Eliminar))]
    public void AccionesDeEscritura_ExigenLaPoliticaDePropietario(string accion)
    {
        // Act
        MethodInfo metodo = typeof(QsoApiController).GetMethod(accion)!;
        IEnumerable<string?> politicas = metodo.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy);

        // Assert
        politicas.Should().Contain(PoliticasWeb.PropietarioDelSitio);
        metodo.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
    }

    [Fact]
    public async Task ObtenerTodos_LecturaAnonima_NoIncluyeNotas()
    {
        // Arrange
        Mock<IRepositorioQso> repositorio = new();
        Qso qso = Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("W1AW"), DateTimeOffset.UtcNow.AddHours(-1),
            Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10", potencia: 100, notas: "nota privada");
        repositorio
            .Setup(r => r.ObtenerPaginadoAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<FiltroQso?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoPaginado<Qso>(new List<Qso> { qso }.AsReadOnly(), 1));
        repositorio.Setup(r => r.ObtenerPorIdAsync(qso.Id, It.IsAny<CancellationToken>())).ReturnsAsync(qso);
        QsoApiController controlador = new(repositorio.Object, new Mock<IUnidadDeTrabajo>().Object, new Mock<ILogger<QsoApiController>>().Object);

        // Act
        IActionResult lista = await controlador.ObtenerTodos(new FiltroQsoDto(), CancellationToken.None);
        IActionResult detalle = await controlador.ObtenerPorId(qso.Id, CancellationToken.None);

        // Assert
        string json = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)lista).Value);
        json.Should().NotContain("nota privada");
        ((QsoDto)((OkObjectResult)detalle).Value!).Notas.Should().BeNull();
    }

    [Fact]
    public async Task Sincronizar_LoteMayorQueElTope_DevuelveBadRequestSinTocarElRepositorio()
    {
        // Arrange
        Mock<IRepositorioQso> repositorio = new();
        QsoApiController controlador = new(repositorio.Object, new Mock<IUnidadDeTrabajo>().Object, new Mock<ILogger<QsoApiController>>().Object);
        List<QsoDto> lote = Enumerable.Range(0, QsoApiController.MaximoQsosPorLote + 1).Select(_ => new QsoDto()).ToList();

        // Act
        IActionResult resultado = await controlador.Sincronizar(lote, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
        repositorio.Verify(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
