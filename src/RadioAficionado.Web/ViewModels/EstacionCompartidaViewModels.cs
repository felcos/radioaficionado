using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Infraestructura.EstacionCompartida;

namespace RadioAficionado.Web.ViewModels;

/// <summary>Fila de un miembro en el panel del propietario.</summary>
/// <param name="Miembro">Miembro.</param>
/// <param name="Permisos">Permisos efectivos.</param>
/// <param name="Limites">Limites efectivos.</param>
/// <param name="SinVerificar">True si el indicativo de la cuenta del miembro no esta verificado (claim <c>ra:indicativo_verificado</c> distinto de <c>si</c>).</param>
public sealed record FilaMiembroVm(MiembroEstacion Miembro, IReadOnlyList<PermisoEstacion> Permisos, LimitesOperador Limites, bool SinVerificar = false);

/// <summary>Panel de gestion del propietario.</summary>
public sealed class PanelEstacionVm
{
    /// <summary>Estacion.</summary>
    public required EstacionCompartida Estacion { get; init; }

    /// <summary>Miembros con permisos efectivos.</summary>
    public required IReadOnlyList<FilaMiembroVm> Miembros { get; init; }

    /// <summary>Invitaciones (sin codigo).</summary>
    public required IReadOnlyList<InvitacionEstacion> Invitaciones { get; init; }

    /// <summary>Plantillas de rol propias.</summary>
    public required IReadOnlyList<PlantillaRol> Plantillas { get; init; }

    /// <summary>Reservas proximas.</summary>
    public required IReadOnlyList<ReservaEstacion> Reservas { get; init; }

    /// <summary>Ultimas entradas del registro (de la mas reciente a la mas antigua).</summary>
    public required IReadOnlyList<EntradaRegistroEstacion> Registro { get; init; }

    /// <summary>Indicativos por usuario para mostrar nombres en el registro.</summary>
    public required IReadOnlyDictionary<string, string> Indicativos { get; init; }

    /// <summary>Resultado de verificar la integridad del registro.</summary>
    public required ResultadoVerificacionRegistro Integridad { get; init; }

    /// <summary>Version del aviso legal vigente.</summary>
    public string VersionAvisoLegal { get; init; } = AvisosLegales.VersionActual;

    /// <summary>Enlace de la invitacion recien creada (solo se muestra una vez).</summary>
    public string? EnlaceNuevo { get; init; }

    /// <summary>Codigo de la invitacion recien creada (solo se muestra una vez).</summary>
    public string? CodigoNuevo { get; init; }

    /// <summary>QR en SVG de la invitacion recien creada.</summary>
    public string? QrSvgNuevo { get; init; }

    /// <summary>Todos los permisos (para el editor de plantillas).</summary>
    public IReadOnlyList<PermisoEstacion> TodosLosPermisos { get; init; } = Enum.GetValues<PermisoEstacion>();
}

/// <summary>Vista previa de una invitacion antes de aceptarla.</summary>
public sealed class UnirseVm
{
    /// <summary>Codigo presentado (se devuelve en el formulario).</summary>
    public required string Codigo { get; init; }

    /// <summary>Lo que ve la persona.</summary>
    public required VistaPreviaInvitacion Vista { get; init; }
}

/// <summary>Estacion en la que la persona es miembro.</summary>
/// <param name="Autorizacion">Autorizacion resuelta.</param>
/// <param name="IndicativoPropietario">Indicativo del propietario.</param>
public sealed record FilaMisEstacionesVm(AutorizacionEstacion Autorizacion, string IndicativoPropietario);

/// <summary>Panel del invitado para operar una estacion.</summary>
public sealed class OperarVm
{
    /// <summary>Propietario de la estacion.</summary>
    public required string PropietarioId { get; init; }

    /// <summary>Indicativo del propietario.</summary>
    public required string IndicativoPropietario { get; init; }

    /// <summary>Autorizacion de la persona.</summary>
    public required AutorizacionEstacion Autorizacion { get; init; }

    /// <summary>Version del aviso legal vigente.</summary>
    public string VersionAvisoLegal { get; init; } = AvisosLegales.VersionActual;

    /// <summary>Reglas de la casa.</summary>
    public string Reglas { get; init; } = string.Empty;

    /// <summary>Reservas de la persona.</summary>
    public IReadOnlyList<ReservaEstacion> Reservas { get; init; } = [];
}

/// <summary>Entrada del registro para mostrar o exportar.</summary>
public sealed class RegistroVm
{
    /// <summary>Propietario de la estacion.</summary>
    public required string PropietarioId { get; init; }

    /// <summary>True si quien mira es el propietario (ve a todos).</summary>
    public required bool EsPropietario { get; init; }

    /// <summary>Entradas.</summary>
    public required IReadOnlyList<EntradaRegistroEstacion> Entradas { get; init; }

    /// <summary>Indicativos por usuario.</summary>
    public required IReadOnlyDictionary<string, string> Indicativos { get; init; }

    /// <summary>Filtro por persona.</summary>
    public string? Filtro { get; init; }
}

/// <summary>Estadisticas de un miembro.</summary>
public sealed class EstadisticasVm
{
    /// <summary>Miembro.</summary>
    public required MiembroEstacion Miembro { get; init; }

    /// <summary>Estadisticas.</summary>
    public required EstadisticasMiembro Datos { get; init; }

    /// <summary>Consumo de cuotas del periodo (cuota y minutos consumidos).</summary>
    public required IReadOnlyList<(string Cuota, double Limite, double Consumido)> Cuotas { get; init; }
}

/// <summary>Limites que escribe el propietario en un formulario.</summary>
public sealed class LimitesFormulario
{
    /// <summary>Bandas permitidas (nombres de BandaRadio).</summary>
    public string[]? Bandas { get; set; }

    /// <summary>Modos permitidos (nombres de ModoOperacion).</summary>
    public string[]? Modos { get; set; }

    /// <summary>Potencia maxima.</summary>
    public double? PotenciaMaximaVatios { get; set; }

    /// <summary>Recortar en lugar de rechazar.</summary>
    public bool LimitarPotencia { get; set; }

    /// <summary>Inicio de la franja (HH:mm).</summary>
    public string? FranjaDesde { get; set; }

    /// <summary>Fin de la franja (HH:mm).</summary>
    public string? FranjaHasta { get; set; }

    /// <summary>Minutos de transmision por dia.</summary>
    public int TransmisionMinutosDia { get; set; }

    /// <summary>Minutos de transmision por semana.</summary>
    public int TransmisionMinutosSemana { get; set; }

    /// <summary>Minutos de transmision por mes.</summary>
    public int TransmisionMinutosMes { get; set; }

    /// <summary>Minutos conectado por dia.</summary>
    public int ConexionMinutosDia { get; set; }

    /// <summary>Sesiones por dia.</summary>
    public int SesionesDia { get; set; }

    /// <summary>Convierte el formulario en limites (los valores raros se ignoran, nunca abren mas de lo pedido).</summary>
    /// <returns>Limites.</returns>
    public LimitesOperador ALimites()
    {
        List<RadioAficionado.Dominio.ObjetosDeValor.BandaRadio> bandas = (Bandas ?? [])
            .Select(b => Enum.TryParse(b, out RadioAficionado.Dominio.ObjetosDeValor.BandaRadio v) && Enum.IsDefined(v) ? (RadioAficionado.Dominio.ObjetosDeValor.BandaRadio?)v : null)
            .Where(v => v is not null).Select(v => v!.Value).Distinct().ToList();
        List<RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion> modos = (Modos ?? [])
            .Select(m => Enum.TryParse(m, out RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion v) && Enum.IsDefined(v) ? (RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion?)v : null)
            .Where(v => v is not null).Select(v => v!.Value).Distinct().ToList();
        List<FranjaHoraria> franjas = new();
        if (TimeOnly.TryParseExact(FranjaDesde, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out TimeOnly d)
            && TimeOnly.TryParseExact(FranjaHasta, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out TimeOnly h))
        {
            franjas.Add(new FranjaHoraria([], d, h));
        }

        double? potencia = PotenciaMaximaVatios is { } p && p > 0 && p <= 5000 && !double.IsNaN(p) ? p : null;
        return new LimitesOperador(
            bandas,
            modos,
            potencia,
            LimitarPotencia,
            franjas,
            new CuotasOperador(
                Math.Clamp(TransmisionMinutosDia, 0, 24 * 60),
                Math.Clamp(TransmisionMinutosSemana, 0, 7 * 24 * 60),
                Math.Clamp(TransmisionMinutosMes, 0, 31 * 24 * 60),
                Math.Clamp(ConexionMinutosDia, 0, 24 * 60),
                0,
                0,
                Math.Clamp(SesionesDia, 0, 1000)));
    }
}
