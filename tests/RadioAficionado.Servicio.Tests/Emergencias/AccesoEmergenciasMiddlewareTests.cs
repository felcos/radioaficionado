using FluentAssertions;
using Microsoft.AspNetCore.Http;
using RadioAficionado.Servicio.Emergencias;

namespace RadioAficionado.Servicio.Tests.Emergencias;

/// <summary>Lista cerrada de rutas de emergencias del acceso por PIN.</summary>
public sealed class AccesoEmergenciasMiddlewareTests
{
    [Theory]
    [InlineData("/api/emergencias/estado")]
    [InlineData("/api/emergencias")]
    [InlineData("/hubs/emergencias")]
    [InlineData("/hubs/emergencias/negotiate")]
    [InlineData("/es/Emergencias")]
    [InlineData("/en/Emergencias/Index")]
    [InlineData("/pt-br/emergencias")]
    [InlineData("/Emergencias")]
    [InlineData("/ES/EMERGENCIAS/")]
    public void EsRutaDeEmergencias_LasDeEmergencias_SiLoSon(string ruta)
    {
        // Act
        bool esDeEmergencias = AccesoEmergenciasMiddleware.EsRutaDeEmergencias(new PathString(ruta));

        // Assert
        esDeEmergencias.Should().BeTrue();
    }

    [Theory]
    [InlineData("/api/correo/estado")]
    [InlineData("/api/control-rig/ptt/activar")]
    [InlineData("/api/configuracion")]
    [InlineData("/hubs/rig")]
    [InlineData("/es/Correo")]
    [InlineData("/Correo/Emergencias")]
    [InlineData("/Operacion/Emergencias")]
    [InlineData("/es/Operacion/Emergencias")]
    [InlineData("/api/emergenciasx/estado")]
    [InlineData("/")]
    [InlineData("")]
    public void EsRutaDeEmergencias_LasDemas_NoLoSon(string ruta)
    {
        // Act
        bool esDeEmergencias = AccesoEmergenciasMiddleware.EsRutaDeEmergencias(new PathString(ruta));

        // Assert
        esDeEmergencias.Should().BeFalse();
    }
}
