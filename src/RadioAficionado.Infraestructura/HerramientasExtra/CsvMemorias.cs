using System.Text;

namespace RadioAficionado.Infraestructura.HerramientasExtra;

/// <summary>Registro de un CSV con el numero de linea donde empieza (la primera es la 1).</summary>
/// <param name="Linea">Linea inicial del registro.</param>
/// <param name="Campos">Campos ya sin comillas.</param>
public sealed record RegistroCsv(int Linea, IReadOnlyList<string> Campos);

/// <summary>Lector y escritor minimo de CSV (RFC 4180: comillas dobles y saltos de linea dentro de campos) sin dependencias.</summary>
public static class CsvMemorias
{
    /// <summary>Divide un texto CSV en registros; ignora las lineas completamente vacias y un BOM inicial.</summary>
    /// <param name="texto">Texto del fichero.</param>
    /// <returns>Registros con su numero de linea.</returns>
    public static IReadOnlyList<RegistroCsv> Leer(string texto)
    {
        List<RegistroCsv> registros = new();
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(texto))
        {
            return registros;
        }

        int i = texto.Length > 0 && texto[0] == '﻿' ? 1 : 0;
        int linea = 1;
        int lineaRegistro = 1;
        List<string> campos = new();
        StringBuilder campo = new();
        bool entreComillas = false;
        bool hayContenido = false;
        while (i < texto.Length)
        {
            char c = texto[i];
            if (entreComillas)
            {
                if (c == '"')
                {
                    if (i + 1 < texto.Length && texto[i + 1] == '"')
                    {
                        campo.Append('"');
                        i++;
                    }
                    else
                    {
                        entreComillas = false;
                    }
                }
                else
                {
                    if (c == '\n')
                    {
                        linea++;
                    }

                    campo.Append(c);
                }
            }
            else if (c == '"' && campo.Length == 0)
            {
                entreComillas = true;
                hayContenido = true;
            }
            else if (c == ',')
            {
                campos.Add(campo.ToString());
                campo.Clear();
                hayContenido = true;
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                {
                    i++;
                }

                CerrarRegistro(registros, campos, campo, hayContenido, lineaRegistro);
                hayContenido = false;
                linea++;
                lineaRegistro = linea;
            }
            else
            {
                campo.Append(c);
                hayContenido = true;
            }

            i++;
        }

        CerrarRegistro(registros, campos, campo, hayContenido, lineaRegistro);
        return registros;
    }

    /// <summary>Escapa un campo para CSV (entre comillas si contiene coma, comillas o saltos de linea).</summary>
    /// <param name="valor">Valor.</param>
    /// <returns>Campo listo para escribir.</returns>
    public static string Escapar(string? valor)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(valor))
        {
            return string.Empty;
        }

        bool necesita = valor.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        return necesita ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : valor;
    }

    /// <summary>Une campos en una linea CSV.</summary>
    /// <param name="campos">Campos sin escapar.</param>
    /// <returns>Linea CSV sin salto final.</returns>
    public static string Linea(IEnumerable<string?> campos)
    {
        return string.Join(',', campos.Select(Escapar));
    }

    private static void CerrarRegistro(List<RegistroCsv> registros, List<string> campos, StringBuilder campo, bool hayContenido, int lineaRegistro)
    {
        if (hayContenido)
        {
            campos.Add(campo.ToString());
            registros.Add(new RegistroCsv(lineaRegistro, campos.ToArray()));
        }

        campos.Clear();
        campo.Clear();
    }
}
