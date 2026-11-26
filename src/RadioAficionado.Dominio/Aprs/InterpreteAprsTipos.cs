using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Aprs;

/// <summary>Clase de un mensaje APRS de la forma <c>:DESTINO :texto{numero</c>.</summary>
public enum TipoMensajeAprs
{
    /// <summary>Mensaje de texto (con o sin numero de seguimiento).</summary>
    Mensaje = 0,

    /// <summary>Confirmacion (<c>ackNNN</c>).</summary>
    Confirmacion = 1,

    /// <summary>Rechazo (<c>rejNNN</c>).</summary>
    Rechazo = 2,

    /// <summary>Boletin (destinatario <c>BLNx</c>): no se confirma.</summary>
    Boletin = 3
}

/// <summary>Mensaje APRS interpretado, con el destinatario como identificador libre de APRS.</summary>
/// <param name="Destinatario">Destinatario (indicativo con variante o nombre libre como <c>BLN1</c>).</param>
/// <param name="Texto">Texto del mensaje (vacio en confirmaciones y rechazos).</param>
/// <param name="Numero">Numero de seguimiento del mensaje (el texto tras <c>{</c>), si lo lleva.</param>
/// <param name="Tipo">Clase de mensaje.</param>
/// <param name="NumeroConfirmado">En confirmaciones y rechazos, el numero al que responde.</param>
public sealed record MensajeAprsInterpretado(
    IdentificadorAprs Destinatario,
    string Texto,
    string? Numero,
    TipoMensajeAprs Tipo,
    string? NumeroConfirmado = null);

/// <summary>Informe de meteorologia de APRS. Todos los valores son opcionales: <c>null</c> si la estacion no los envia.</summary>
/// <param name="DireccionVientoGrados">Direccion del viento en grados.</param>
/// <param name="VelocidadVientoMph">Viento medio en millas por hora.</param>
/// <param name="RachaMph">Racha maxima en millas por hora.</param>
/// <param name="TemperaturaF">Temperatura en grados Fahrenheit.</param>
/// <param name="LluviaUltimaHoraCentesimasPulgada">Lluvia de la ultima hora en centesimas de pulgada.</param>
/// <param name="LluviaUltimas24hCentesimasPulgada">Lluvia de las ultimas 24 h en centesimas de pulgada.</param>
/// <param name="LluviaDesdeMedianocheCentesimasPulgada">Lluvia desde medianoche en centesimas de pulgada.</param>
/// <param name="HumedadPorcentaje">Humedad relativa, 1 a 100 (el valor 00 del protocolo significa 100).</param>
/// <param name="PresionHpa">Presion barometrica en hectopascales.</param>
/// <param name="Coordenadas">Posicion, si el informe la lleva (informe con posicion).</param>
public sealed record MeteorologiaAprs(
    int? DireccionVientoGrados,
    double? VelocidadVientoMph,
    double? RachaMph,
    double? TemperaturaF,
    double? LluviaUltimaHoraCentesimasPulgada,
    double? LluviaUltimas24hCentesimasPulgada,
    double? LluviaDesdeMedianocheCentesimasPulgada,
    int? HumedadPorcentaje,
    double? PresionHpa,
    Coordenadas? Coordenadas = null)
{
    /// <summary>Temperatura en grados Celsius, si hay.</summary>
    public double? TemperaturaC => TemperaturaF is null ? null : Math.Round((TemperaturaF.Value - 32.0) * 5.0 / 9.0, 1);

    /// <summary>Velocidad del viento en kilometros por hora, si hay.</summary>
    public double? VelocidadVientoKmh => VelocidadVientoMph is null ? null : Math.Round(VelocidadVientoMph.Value * 1.609344, 1);
}

/// <summary>Telemetria de APRS (<c>T#sss,a1,a2,a3,a4,a5,bbbbbbbb</c>).</summary>
/// <param name="Secuencia">Numero de secuencia (texto: puede ser <c>MIC</c>).</param>
/// <param name="Analogicos">Cinco valores analogicos (0 a 255), con <c>null</c> si falta alguno.</param>
/// <param name="Bits">Ocho bits digitales como texto de 0 y 1.</param>
public sealed record TelemetriaAprs(string Secuencia, IReadOnlyList<int?> Analogicos, string Bits);

/// <summary>Informe de estado de APRS (<c>&gt;texto</c>), con la marca de hora si la lleva.</summary>
/// <param name="Texto">Texto del estado.</param>
/// <param name="Hora">Marca de hora de 7 caracteres (<c>DDHHMMz</c>), si la lleva.</param>
public sealed record EstadoAprs(string Texto, string? Hora);
