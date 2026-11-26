namespace RadioAficionado.Dominio.Aprs;

/// <summary>
/// Via por la que ha llegado un paquete APRS.
/// </summary>
public enum FuentePaquete
{
    /// <summary>Red APRS-IS (Internet). Valor por defecto: el APRS que ya existia es siempre de Internet.</summary>
    Internet = 0,

    /// <summary>Oido por radio a traves de un TNC (KISS o AGW).</summary>
    Radio = 1
}
