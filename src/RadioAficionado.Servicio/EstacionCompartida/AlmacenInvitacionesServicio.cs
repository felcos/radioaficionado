using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Infraestructura.EstacionCompartida;

namespace RadioAficionado.Servicio.EstacionCompartida;

/// <summary>
/// Almacen de la tabla UNICA de invitaciones tal como la ve la estacion de casa: las que entrega la web (copia firmada de la politica, solo
/// hash, sal y prefijo) mas las creadas en local desde el SDR. Los usos y las revocaciones hechos en casa se anotan en la politica local y
/// sobreviven a una politica nueva de la web.
/// </summary>
public sealed class AlmacenInvitacionesServicio : IAlmacenInvitacionesEstacion
{
    private readonly PoliticaEstacionLocal _politica;
    private readonly AlmacenInvitacionesJson _locales;

    /// <summary>Crea el almacen.</summary>
    /// <param name="politica">Politica local.</param>
    /// <param name="locales">Almacen de las invitaciones creadas en local.</param>
    public AlmacenInvitacionesServicio(PoliticaEstacionLocal politica, AlmacenInvitacionesJson locales)
    {
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _locales = locales ?? throw new ArgumentNullException(nameof(locales));
    }

    /// <inheritdoc />
    public Guid EstacionId => _politica.Politica?.EstacionId ?? _locales.EstacionId;

    /// <inheritdoc />
    public IReadOnlyList<InvitacionConPermisos> BuscarPorPrefijo(string prefijo)
        => Listar().Where(i => i.Invitacion.Prefijo == prefijo).ToList();

    /// <inheritdoc />
    public IReadOnlyList<InvitacionConPermisos> Listar()
    {
        List<InvitacionConPermisos> lista = new();
        foreach (InvitacionPoliticaDto d in _politica.Invitaciones())
        {
            HashSet<PermisoEstacion> permisos = new();
            foreach (string nombre in d.Permisos)
            {
                if (Enum.TryParse(nombre, out PermisoEstacion p) && Enum.IsDefined(p))
                {
                    permisos.Add(p);
                }
            }

            Enum.TryParse(d.Rol, out RolEstacion rol);
            lista.Add(new InvitacionConPermisos(
                new InvitacionEstacion
                {
                    Id = d.Id,
                    EstacionId = EstacionId,
                    Prefijo = d.Prefijo,
                    HashCodigo = d.HashCodigo,
                    Salt = d.Salt,
                    Rol = rol,
                    LimitesJson = d.LimitesJson,
                    UsosMaximos = d.UsosMaximos,
                    UsosRealizados = d.UsosRealizados,
                    CaducaEn = d.CaducaEn,
                    Revocada = d.Revocada,
                    Etiqueta = d.Etiqueta,
                    CreadaEn = d.CreadaEn
                },
                permisos));
        }

        lista.AddRange(_locales.Listar());
        return lista;
    }

    /// <inheritdoc />
    public void Agregar(InvitacionConPermisos invitacion) => _locales.Agregar(invitacion);

    /// <inheritdoc />
    public void Actualizar(InvitacionEstacion invitacion)
    {
        ArgumentNullException.ThrowIfNull(invitacion);
        if (_politica.Invitaciones().Any(i => i.Id == invitacion.Id))
        {
            _politica.ActualizarInvitacion(invitacion.Id, invitacion.UsosRealizados, invitacion.Revocada);
        }
        else
        {
            _locales.Actualizar(invitacion);
        }
    }
}
