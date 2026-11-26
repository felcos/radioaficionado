using RadioAficionado.Dominio.Compliance;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Estaciones;

/// <summary>Motivo por el que una orden de un tercero se rechaza (codigo estable que cada interfaz traduce).</summary>
public enum MotivoDenegacion
{
    /// <summary>No se rechaza.</summary>
    Ninguno = 0,

    /// <summary>El miembro no ha declarado licencia.</summary>
    SinLicenciaDeclarada = 1,

    /// <summary>La licencia declarada ha caducado.</summary>
    LicenciaCaducada = 2,

    /// <summary>El propietario no ha confirmado haber comprobado la licencia.</summary>
    LicenciaNoComprobada = 3,

    /// <summary>La frecuencia esta fuera de las bandas permitidas.</summary>
    FueraDeBanda = 4,

    /// <summary>El modo no esta permitido.</summary>
    ModoNoPermitido = 5,

    /// <summary>La potencia supera el maximo.</summary>
    PotenciaExcedida = 6,

    /// <summary>Fuera de la franja horaria permitida.</summary>
    FueraDeFranja = 7,

    /// <summary>El rol no tiene el permiso necesario.</summary>
    PermisoInsuficiente = 8,

    /// <summary>La licencia no permite esa operacion (privilegio de la clase).</summary>
    LicenciaInsuficiente = 9,

    /// <summary>Datos de la licencia no validos.</summary>
    LicenciaNoValida = 10
}

/// <summary>Datos declarados de un operador para calcular sus limites (el producto no los verifica).</summary>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Pais">Pais ISO 3166-1 alfa-2.</param>
/// <param name="Nivel">Nivel declarado (null = sin licencia declarada).</param>
/// <param name="Region">Region ITU de la estacion.</param>
/// <param name="LicenciaCaducaEn">Caducidad declarada.</param>
/// <param name="LicenciaComprobada">True si el propietario confirmo haberla comprobado.</param>
public sealed record DatosOperador(string Indicativo, string Pais, NivelLicencia? Nivel, RegionItu Region, DateOnly? LicenciaCaducaEn, bool LicenciaComprobada);

/// <summary>Resultado de validar una orden.</summary>
/// <param name="Permitida">True si se puede ejecutar.</param>
/// <param name="Motivo">Motivo del rechazo.</param>
/// <param name="Detalle">Detalle legible sin datos sensibles.</param>
/// <param name="PotenciaAjustada">Potencia recortada al maximo (solo si el propietario eligio recortar), o la pedida.</param>
public sealed record ResultadoValidacionOrden(bool Permitida, MotivoDenegacion Motivo, string Detalle, double? PotenciaAjustada)
{
    /// <summary>Orden permitida.</summary>
    /// <param name="potencia">Potencia efectiva.</param>
    /// <returns>Resultado.</returns>
    public static ResultadoValidacionOrden Ok(double? potencia = null) => new(true, MotivoDenegacion.Ninguno, string.Empty, potencia);

    /// <summary>Orden rechazada.</summary>
    /// <param name="motivo">Motivo.</param>
    /// <param name="detalle">Detalle.</param>
    /// <returns>Resultado.</returns>
    public static ResultadoValidacionOrden No(MotivoDenegacion motivo, string detalle) => new(false, motivo, detalle, null);
}

/// <summary>Potencia maxima por nivel de licencia (dato configurable y NO verificado: la norma de cada pais manda).</summary>
/// <param name="Basico">Vatios del nivel basico.</param>
/// <param name="Intermedio">Vatios del nivel intermedio.</param>
/// <param name="Avanzado">Vatios del nivel avanzado.</param>
public sealed record TablaPotenciaMaxima(double Basico = 50, double Intermedio = 100, double Avanzado = 1000)
{
    /// <summary>Potencia para un nivel.</summary>
    /// <param name="nivel">Nivel.</param>
    /// <returns>Vatios.</returns>
    public double Para(NivelLicencia nivel) => nivel switch
    {
        NivelLicencia.Basico => Basico,
        NivelLicencia.Intermedio => Intermedio,
        _ => Avanzado
    };
}

/// <summary>
/// Calcula los limites efectivos de un operador como la INTERSECCION de los privilegios de su licencia declarada
/// (<see cref="IServicioCompliance"/>), los de la estacion y los fijados por el propietario (banda, modo, potencia, franja), y los
/// aplica a cada orden. Se ejecuta en la estacion de casa.
/// </summary>
public sealed class CalculadorLimitesEfectivos
{
    private readonly IServicioCompliance _compliance;
    private readonly TablaPotenciaMaxima _tabla;

    /// <summary>Crea el calculador.</summary>
    /// <param name="compliance">Servicio de cumplimiento por licencia y plan de banda.</param>
    /// <param name="tabla">Potencia maxima por nivel (null = valores de partida).</param>
    public CalculadorLimitesEfectivos(IServicioCompliance compliance, TablaPotenciaMaxima? tabla = null)
    {
        _compliance = compliance ?? throw new ArgumentNullException(nameof(compliance));
        _tabla = tabla ?? new TablaPotenciaMaxima();
    }

    /// <summary>Potencia maxima efectiva: minimo entre la clase de licencia, el limite de la estacion y el del miembro.</summary>
    /// <param name="nivel">Nivel declarado.</param>
    /// <param name="miembro">Limites del miembro.</param>
    /// <param name="estacion">Limites de la estacion (null = ninguno).</param>
    /// <returns>Vatios.</returns>
    public double PotenciaMaximaEfectiva(NivelLicencia nivel, LimitesOperador miembro, LimitesOperador? estacion)
    {
        ArgumentNullException.ThrowIfNull(miembro);
        double maximo = _tabla.Para(nivel);
        if (miembro.PotenciaMaximaVatios is { } m && m > 0)
        {
            maximo = Math.Min(maximo, m);
        }

        if (estacion?.PotenciaMaximaVatios is { } e && e > 0)
        {
            maximo = Math.Min(maximo, e);
        }

        return maximo;
    }

    /// <summary>
    /// Valida una orden que actua sobre la radio (frecuencia, modo y, si se conoce, potencia) y devuelve el motivo exacto si se rechaza.
    /// </summary>
    /// <param name="operador">Datos declarados del operador.</param>
    /// <param name="miembro">Limites del miembro.</param>
    /// <param name="estacion">Limites de la estacion (null = ninguno).</param>
    /// <param name="frecuencia">Frecuencia resultante de la orden.</param>
    /// <param name="modo">Modo resultante de la orden.</param>
    /// <param name="potenciaVatios">Potencia pedida o actual (null = no se evalua).</param>
    /// <param name="ahora">Instante actual.</param>
    /// <param name="zona">Zona horaria de la estacion.</param>
    /// <param name="estacionPermiteSinComprobar">True si el propietario permite transmitir sin haber comprobado la licencia.</param>
    /// <returns>Resultado.</returns>
    public ResultadoValidacionOrden Validar(
        DatosOperador operador,
        LimitesOperador miembro,
        LimitesOperador? estacion,
        Frecuencia frecuencia,
        ModoOperacion modo,
        double? potenciaVatios,
        DateTimeOffset ahora,
        TimeZoneInfo zona,
        bool estacionPermiteSinComprobar)
    {
        ArgumentNullException.ThrowIfNull(operador);
        ArgumentNullException.ThrowIfNull(miembro);
        ArgumentNullException.ThrowIfNull(zona);

        if (operador.Nivel is not { } nivel)
        {
            return ResultadoValidacionOrden.No(MotivoDenegacion.SinLicenciaDeclarada, "licencia no declarada");
        }

        DateTime local = TimeZoneInfo.ConvertTime(ahora, zona).DateTime;
        if (operador.LicenciaCaducaEn is { } caduca && caduca < DateOnly.FromDateTime(local))
        {
            return ResultadoValidacionOrden.No(MotivoDenegacion.LicenciaCaducada, "licencia declarada caducada");
        }

        if (!operador.LicenciaComprobada && !estacionPermiteSinComprobar)
        {
            return ResultadoValidacionOrden.No(MotivoDenegacion.LicenciaNoComprobada, "licencia sin comprobar por el propietario");
        }

        foreach (LimitesOperador capa in Capas(miembro, estacion))
        {
            if (capa.Franjas.Count > 0 && !capa.Franjas.Any(f => f.Contiene(local)))
            {
                return ResultadoValidacionOrden.No(MotivoDenegacion.FueraDeFranja, DescribirFranjas(capa.Franjas));
            }

            if (capa.Bandas.Count > 0)
            {
                BandaRadio? banda = frecuencia.ObtenerBanda();
                if (banda is null || !capa.Bandas.Contains(banda.Value))
                {
                    return ResultadoValidacionOrden.No(MotivoDenegacion.FueraDeBanda, "banda no permitida por el propietario");
                }
            }

            if (capa.Modos.Count > 0 && !capa.Modos.Contains(modo))
            {
                return ResultadoValidacionOrden.No(MotivoDenegacion.ModoNoPermitido, "modo no permitido por el propietario");
            }
        }

        double? potenciaEfectiva = potenciaVatios;
        if (potenciaVatios is { } pedida)
        {
            if (double.IsNaN(pedida) || double.IsInfinity(pedida) || pedida < 0)
            {
                return ResultadoValidacionOrden.No(MotivoDenegacion.PotenciaExcedida, "potencia no valida");
            }

            double maximo = PotenciaMaximaEfectiva(nivel, miembro, estacion);
            if (pedida > maximo)
            {
                bool recortar = miembro.LimitarPotencia || (estacion?.LimitarPotencia ?? false);
                if (!recortar)
                {
                    return ResultadoValidacionOrden.No(MotivoDenegacion.PotenciaExcedida, $"maximo {maximo:0.##} W");
                }

                potenciaEfectiva = maximo;
            }
        }

        LicenciaOperador licencia;
        try
        {
            double techo = PotenciaMaximaEfectiva(nivel, miembro, estacion);
            licencia = new LicenciaOperador(new Indicativo(operador.Indicativo), operador.Pais, nivel, operador.Region, techo > 0 ? techo : 1);
        }
        catch (ArgumentException)
        {
            return ResultadoValidacionOrden.No(MotivoDenegacion.LicenciaNoValida, "datos de licencia no validos");
        }

        ResultadoCompliance compliance = _compliance.Verificar(frecuencia, modo, licencia, potenciaEfectiva);
        if (!compliance.EsPermitido)
        {
            MotivoDenegacion motivo = compliance.Violacion switch
            {
                TipoViolacion.FueraDeBanda => MotivoDenegacion.FueraDeBanda,
                TipoViolacion.ModoNoPermitido => MotivoDenegacion.ModoNoPermitido,
                TipoViolacion.PotenciaExcedida => MotivoDenegacion.PotenciaExcedida,
                _ => MotivoDenegacion.LicenciaInsuficiente
            };
            return ResultadoValidacionOrden.No(motivo, compliance.Mensaje);
        }

        return ResultadoValidacionOrden.Ok(potenciaEfectiva);
    }

    private static IEnumerable<LimitesOperador> Capas(LimitesOperador miembro, LimitesOperador? estacion)
    {
        if (estacion is not null)
        {
            yield return estacion;
        }

        yield return miembro;
    }

    private static string DescribirFranjas(IReadOnlyList<FranjaHoraria> franjas)
        => string.Join(", ", franjas.Select(f => $"{f.Desde:HH\\:mm}-{f.Hasta:HH\\:mm}"));
}
