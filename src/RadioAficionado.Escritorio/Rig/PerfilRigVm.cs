using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Escritorio.Rig;

/// <summary>
/// Un perfil de radio del Servicio tal como se muestra en la lista del panel de radio.
/// </summary>
/// <param name="Id">Identificador del perfil.</param>
/// <param name="Texto">Texto de la lista: nombre, radio y, si procede, "pendiente de aprobar".</param>
/// <param name="EsActivable">False si el perfil espera aprobacion en el PC de casa.</param>
public sealed record PerfilRigVm(Guid Id, string Texto, bool EsActivable)
{
    /// <summary>Crea la fila de la lista a partir de un perfil.</summary>
    /// <param name="perfil">Perfil del Servicio.</param>
    /// <param name="textos">Textos localizados.</param>
    /// <returns>Fila de la lista.</returns>
    public static PerfilRigVm Desde(PerfilRadio perfil, TextosRig textos)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(textos);

        string texto = string.IsNullOrWhiteSpace(perfil.DescripcionModelo)
            ? perfil.Nombre
            : $"{perfil.Nombre} — {perfil.DescripcionModelo}";

        if (!perfil.EsActivable)
        {
            texto += $" ({textos["Rig_Etiqueta_Pendiente"]})";
        }

        return new PerfilRigVm(perfil.Id, texto, perfil.EsActivable);
    }
}
