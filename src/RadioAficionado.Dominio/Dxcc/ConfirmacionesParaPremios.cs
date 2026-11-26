using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.Dxcc;

/// <summary>
/// Convierte el estado persistente de confirmaciones (<see cref="RegistroConfirmacion"/>) en las
/// confirmaciones que consumen los cálculos de premios. Solo cuentan los contactos en estado Confirmado:
/// un contacto únicamente Enviado, Rechazado o SinEnviar NUNCA cuenta como confirmado.
/// </summary>
public static class ConfirmacionesParaPremios
{
    /// <summary>
    /// Obtiene las confirmaciones válidas para premios a partir de los registros de estado.
    /// Club Log no se incluye: no es un medio de confirmación admitido por los premios.
    /// </summary>
    /// <param name="registros">Registros de estado de confirmación.</param>
    /// <returns>Confirmaciones para premios (una por contacto y medio).</returns>
    public static IReadOnlyList<ConfirmacionQso> Desde(IEnumerable<RegistroConfirmacion> registros)
    {
        ArgumentNullException.ThrowIfNull(registros);

        List<ConfirmacionQso> resultado = new();
        foreach (RegistroConfirmacion registro in registros)
        {
            if (registro.Estado != EstadoConfirmacion.Confirmado)
            {
                continue;
            }

            TipoConfirmacion? tipo = ConvertirTipo(registro.Servicio);
            if (tipo is null)
            {
                continue;
            }

            resultado.Add(new ConfirmacionQso(
                registro.QsoId,
                tipo.Value,
                registro.FechaConfirmacion ?? DateTimeOffset.MinValue));
        }

        return resultado;
    }

    /// <summary>
    /// Devuelve solo los contactos que tienen alguna confirmación válida para premios.
    /// </summary>
    /// <param name="qsos">Contactos del log.</param>
    /// <param name="confirmaciones">Confirmaciones válidas para premios.</param>
    /// <returns>Contactos confirmados.</returns>
    public static IReadOnlyList<Qso> FiltrarConfirmados(IReadOnlyList<Qso> qsos, IReadOnlyList<ConfirmacionQso> confirmaciones)
    {
        ArgumentNullException.ThrowIfNull(qsos);
        ArgumentNullException.ThrowIfNull(confirmaciones);

        HashSet<Guid> ids = new(confirmaciones.Select(c => c.QsoId));
        return qsos.Where(q => ids.Contains(q.Id)).ToList();
    }

    private static TipoConfirmacion? ConvertirTipo(ServicioExterno servicio)
    {
        return servicio switch
        {
            ServicioExterno.LoTW => TipoConfirmacion.LoTW,
            ServicioExterno.EQsl => TipoConfirmacion.EQsl,
            ServicioExterno.QslPapel => TipoConfirmacion.QslFisica,
            _ => null
        };
    }
}
