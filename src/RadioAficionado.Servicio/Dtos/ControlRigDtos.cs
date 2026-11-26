using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Servicio.Dtos;

/// <summary>Un modelo del catalogo de radios para mostrar en las listas.</summary>
/// <param name="IdHamlib">Identificador del motor (0 si solo existe en el respaldo).</param>
/// <param name="Fabricante">Fabricante.</param>
/// <param name="Nombre">Nombre del modelo.</param>
/// <param name="NombreCompleto">Fabricante y modelo.</param>
/// <param name="Estabilidad">Estabilidad (Estable, Beta, Alfa, SinProbar, Desconocida).</param>
/// <param name="EsEstable">False cuando la lista debe mostrar un aviso junto al modelo.</param>
/// <param name="ModeloNativo">Equivalente del control directo (respaldo), si lo hay.</param>
public sealed record ModeloCatalogoDto(
    int IdHamlib,
    string Fabricante,
    string Nombre,
    string NombreCompleto,
    string Estabilidad,
    bool EsEstable,
    string? ModeloNativo);

/// <summary>Catalogo de radios con su procedencia.</summary>
/// <param name="Origen">Motor, CopiaLocal o Respaldo.</param>
/// <param name="VersionMotor">Version del motor.</param>
/// <param name="Total">Numero de modelos.</param>
/// <param name="Fabricantes">Fabricantes ordenados.</param>
/// <param name="Modelos">Todos los modelos.</param>
public sealed record CatalogoRadiosDto(
    string Origen,
    string? VersionMotor,
    int Total,
    IReadOnlyList<string> Fabricantes,
    IReadOnlyList<ModeloCatalogoDto> Modelos)
{
    /// <summary>Convierte el catalogo del dominio.</summary>
    /// <param name="catalogo">Catalogo.</param>
    /// <returns>DTO.</returns>
    public static CatalogoRadiosDto Desde(CatalogoRadios catalogo)
    {
        List<ModeloCatalogoDto> modelos = catalogo.Modelos
            .Select(m => new ModeloCatalogoDto(m.IdHamlib, m.Fabricante, m.Nombre, m.NombreCompleto, m.Estabilidad.ToString(), m.EsEstable, m.ModeloNativo))
            .ToList();
        return new CatalogoRadiosDto(catalogo.Origen.ToString(), catalogo.VersionMotor, modelos.Count, catalogo.Fabricantes, modelos);
    }
}

/// <summary>Resultado de guardar un perfil.</summary>
/// <param name="Exito">True si se guardo.</param>
/// <param name="Perfil">Perfil guardado.</param>
/// <param name="Errores">Errores de validacion (campo y motivo).</param>
/// <param name="NombreDuplicado">True si el nombre ya existe.</param>
public sealed record ResultadoGuardadoPerfilDto(bool Exito, PerfilRadio? Perfil, IReadOnlyList<ErrorPerfil> Errores, bool NombreDuplicado);

/// <summary>Resultado de activar un perfil o cambiar al respaldo.</summary>
/// <param name="Exito">True si el radio quedo conectado.</param>
/// <param name="Resultado">Hecho, NoEncontrado, RequiereConfirmacion, Pendiente o Invalido.</param>
/// <param name="CodigoMensaje">Codigo estable del mensaje (para traducirlo).</param>
/// <param name="Mensaje">Texto en el idioma actual.</param>
/// <param name="ModoRespaldo">True si se conecto con el control directo.</param>
public sealed record ResultadoActivacionDto(bool Exito, string Resultado, string CodigoMensaje, string Mensaje, bool ModoRespaldo);

/// <summary>Estado del control de radio para las pantallas.</summary>
/// <param name="Estado">Desconectado, Conectando, Conectado o Error.</param>
/// <param name="Conectado">True si hay un radio usable.</param>
/// <param name="ModoRespaldo">True si se trabaja con el control directo (hay que indicarlo en pantalla).</param>
/// <param name="EstadoMotor">Detenido, Arrancando, Funcionando, Reiniciando o NoDisponible.</param>
/// <param name="RespaldoDisponible">True si se puede ofrecer cambiar al respaldo.</param>
/// <param name="PerfilActivoId">Perfil activo.</param>
/// <param name="CodigoMensaje">Codigo estable del ultimo mensaje.</param>
/// <param name="Mensaje">Texto del ultimo mensaje en el idioma actual.</param>
public sealed record EstadoControlRigDto(
    string Estado,
    bool Conectado,
    bool ModoRespaldo,
    string EstadoMotor,
    bool RespaldoDisponible,
    Guid? PerfilActivoId,
    string CodigoMensaje,
    string Mensaje);

/// <summary>Resultado de importar perfiles.</summary>
/// <param name="Importados">Numero de perfiles guardados.</param>
/// <param name="Avisos">Avisos para el usuario.</param>
/// <param name="CodigoMensaje">Codigo del mensaje.</param>
/// <param name="Mensaje">Texto en el idioma actual.</param>
public sealed record ResultadoImportacionDto(int Importados, IReadOnlyList<string> Avisos, string CodigoMensaje, string Mensaje);
