using System.Globalization;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Par declarado de tokens (primer plano sobre fondo) con la razon de contraste minima exigida.
/// La bateria de pruebas falla si algun par de algun tema no la alcanza.
/// </summary>
/// <param name="PrimerPlano">Token del texto, icono o borde.</param>
/// <param name="Fondo">Token de la superficie sobre la que se pinta.</param>
/// <param name="RazonMinima">Razon minima WCAG 2.x (4.5, 7 o 3).</param>
public sealed record ParContraste(string PrimerPlano, string Fondo, double RazonMinima)
{
    /// <summary>Descripcion legible del par, para mensajes de error.</summary>
    public override string ToString() =>
        $"{PrimerPlano}/{Fondo} >= {RazonMinima.ToString("0.0", CultureInfo.InvariantCulture)}:1";
}
