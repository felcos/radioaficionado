using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Interfaz.Temas;

/// <summary>
/// Guarda la preferencia de tema en <see cref="ConfiguracionGeneral"/> a traves de <see cref="IServicioConfiguracion"/>
/// (fichero JSON local). Solo cambia los campos de tema: el resto de la configuracion se conserva intacto.
/// </summary>
public sealed class AlmacenPreferenciaTemaConfiguracion : IAlmacenPreferenciaTema
{
    private readonly IServicioConfiguracion _servicioConfiguracion;

    /// <summary>
    /// Crea el almacen.
    /// </summary>
    /// <param name="servicioConfiguracion">Servicio de configuracion de la aplicacion.</param>
    public AlmacenPreferenciaTemaConfiguracion(IServicioConfiguracion servicioConfiguracion)
    {
        _servicioConfiguracion = servicioConfiguracion ?? throw new ArgumentNullException(nameof(servicioConfiguracion));
    }

    /// <inheritdoc />
    public async Task<(string Preferencia, bool ElegidaPorUsuario)> CargarAsync(CancellationToken ct = default)
    {
        ConfiguracionCompleta configuracion = await _servicioConfiguracion.CargarAsync(ct);
        string tema = string.IsNullOrWhiteSpace(configuracion.General.Tema) ? CatalogoTemas.IdPorDefecto : configuracion.General.Tema;
        return (tema, configuracion.General.TemaElegidoPorUsuario);
    }

    /// <inheritdoc />
    public async Task GuardarAsync(string preferencia, bool elegidaPorUsuario, CancellationToken ct = default)
    {
        ConfiguracionCompleta configuracion = await _servicioConfiguracion.CargarAsync(ct);
        configuracion.General.Tema = preferencia;
        configuracion.General.TemaElegidoPorUsuario = elegidaPorUsuario;
        await _servicioConfiguracion.GuardarAsync(configuracion, ct);
    }
}
