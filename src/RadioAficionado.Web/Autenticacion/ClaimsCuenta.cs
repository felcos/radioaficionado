using System.Security.Claims;

namespace RadioAficionado.Web.Autenticacion;

/// <summary>Claims propios de la cuenta de usuario de la Web.</summary>
public static class ClaimsCuenta
{
    /// <summary>Tipo de claim que indica si el indicativo de la cuenta esta verificado (<c>si</c>) o es solo lo que declaro el usuario (<c>no</c>).</summary>
    public const string IndicativoVerificado = "ra:indicativo_verificado";

    /// <summary>Valor de un indicativo sin verificar.</summary>
    public const string ValorNo = "no";

    /// <summary>Valor de un indicativo verificado (comprobacion manual o por correo del QRZ).</summary>
    public const string ValorSi = "si";

    /// <summary>True si el indicativo de la cuenta esta verificado. Sin claim (cuentas anteriores a M13) se trata como NO verificado.</summary>
    /// <param name="usuario">Usuario autenticado.</param>
    /// <returns>True solo con el claim explicito <c>si</c>.</returns>
    public static bool EsIndicativoVerificado(ClaimsPrincipal? usuario)
        => string.Equals(usuario?.FindFirst(IndicativoVerificado)?.Value, ValorSi, StringComparison.Ordinal);
}
