using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Guarda los ultimos intercambios con el radio (hasta 500) para la vista de diagnostico de CAT en vivo.
/// </summary>
/// <remarks>
/// Solo contiene ordenes de CAT y respuestas del radio: nunca claves, credenciales ni rutas locales.
/// </remarks>
public sealed class RegistroDiagnosticoCat
{
    /// <summary>Numero maximo de intercambios que se conservan.</summary>
    public const int Capacidad = 500;

    private readonly object _candado = new();
    private readonly Queue<IntercambioCat> _cola = new();

    /// <summary>Se dispara por cada intercambio nuevo (para la vista en vivo).</summary>
    public event EventHandler<IntercambioCat>? IntercambioRegistrado;

    /// <summary>Anota un intercambio.</summary>
    /// <param name="intercambio">Intercambio a guardar.</param>
    public void Registrar(IntercambioCat intercambio)
    {
        ArgumentNullException.ThrowIfNull(intercambio);

        lock (_candado)
        {
            _cola.Enqueue(intercambio);
            while (_cola.Count > Capacidad)
            {
                _cola.Dequeue();
            }
        }

        IntercambioRegistrado?.Invoke(this, intercambio);
    }

    /// <summary>Devuelve los ultimos intercambios, del mas antiguo al mas reciente.</summary>
    /// <param name="maximo">Numero maximo a devolver.</param>
    /// <returns>Lista de intercambios.</returns>
    public IReadOnlyList<IntercambioCat> Obtener(int maximo = Capacidad)
    {
        lock (_candado)
        {
            int cuantos = Math.Clamp(maximo, 1, Capacidad);
            return _cola.TakeLast(cuantos).ToList();
        }
    }

    /// <summary>Borra el historial.</summary>
    public void Limpiar()
    {
        lock (_candado)
        {
            _cola.Clear();
        }
    }

    /// <summary>
    /// Devuelve el historial como texto copiable: una linea por intercambio con hora UTC, origen, orden y respuesta.
    /// </summary>
    /// <param name="maximo">Numero maximo de lineas.</param>
    /// <returns>Texto del diagnostico.</returns>
    public string ComoTexto(int maximo = Capacidad)
    {
        StringBuilder sb = new();
        foreach (IntercambioCat i in Obtener(maximo))
        {
            sb.Append(i.Hora.UtcDateTime.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture))
              .Append(' ').Append(i.Origen)
              .Append(" > ").Append(i.Orden)
              .Append(" < ").Append(i.Respuesta)
              .Append(i.EsError ? "  [ERROR]" : string.Empty)
              .Append('\n');
        }

        return sb.ToString();
    }
}
