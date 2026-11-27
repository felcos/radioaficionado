using System.Globalization;
using System.Text;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Fila de la exportacion de usuarios: solo datos de gestion, sin ningun secreto.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="NombreUsuario">Nombre de usuario.</param>
/// <param name="Correo">Correo.</param>
/// <param name="CorreoVerificado">Correo verificado.</param>
/// <param name="FechaRegistro">Alta (UTC).</param>
/// <param name="Bloqueado">Bloqueado ahora.</param>
/// <param name="UltimoAcceso">Ultimo acceso conocido.</param>
/// <param name="UltimaIp">IP del ultimo acceso.</param>
public sealed record FilaCsvUsuario(
    string Id,
    string Indicativo,
    string? NombreUsuario,
    string? Correo,
    bool CorreoVerificado,
    DateTime FechaRegistro,
    bool Bloqueado,
    DateTimeOffset? UltimoAcceso,
    string? UltimaIp);

/// <summary>
/// Genera el CSV de usuarios del panel. Cada campo se escapa segun RFC 4180 y, ademas, los que empiezan por <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tabulador o
/// retorno de carro se prefijan con una comilla simple para que una hoja de calculo no los interprete como formula (inyeccion CSV: un usuario puede
/// registrarse con un nombre malicioso).
/// </summary>
public static class GeneradorCsvUsuarios
{
    /// <summary>Cabecera del CSV (orden fijo).</summary>
    public static readonly IReadOnlyList<string> Cabecera =
        ["id", "indicativo", "nombre_usuario", "correo", "correo_verificado", "fecha_registro_utc", "bloqueado", "ultimo_acceso_utc", "ultima_ip"];

    /// <summary>Genera el texto CSV (separador coma, saltos de linea CRLF).</summary>
    /// <param name="filas">Filas a exportar.</param>
    /// <returns>Texto CSV.</returns>
    public static string Generar(IEnumerable<FilaCsvUsuario> filas)
    {
        ArgumentNullException.ThrowIfNull(filas);
        StringBuilder sb = new();
        sb.Append(string.Join(',', Cabecera)).Append("\r\n");
        foreach (FilaCsvUsuario f in filas)
        {
            sb.Append(string.Join(',', new[]
            {
                Campo(f.Id),
                Campo(f.Indicativo),
                Campo(f.NombreUsuario),
                Campo(f.Correo),
                f.CorreoVerificado ? "si" : "no",
                f.FechaRegistro.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                f.Bloqueado ? "si" : "no",
                f.UltimoAcceso?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty,
                Campo(f.UltimaIp)
            })).Append("\r\n");
        }

        return sb.ToString();
    }

    /// <summary>Escapa un campo de texto (comillas, comas, saltos de linea y prefijo anti formula).</summary>
    /// <param name="valor">Valor original.</param>
    /// <returns>Campo listo para el CSV.</returns>
    public static string Campo(string? valor)
    {
        if (valor is null || valor.Length == 0)
        {
            return string.Empty;
        }

        string texto = valor;
        if (texto[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            texto = "'" + texto;
        }

        bool entrecomillar = texto.IndexOfAny([',', '"', '\r', '\n']) >= 0;
        return entrecomillar ? "\"" + texto.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : texto;
    }
}
