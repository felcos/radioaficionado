using System.Collections.Concurrent;

namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Limita los envios de correo (anti abuso) con una ventana deslizante en memoria por clave (IP, usuario o correo).
/// </summary>
public interface ILimitadorEnviosCorreo
{
    /// <summary>
    /// Intenta consumir un envio de la clave.
    /// </summary>
    /// <param name="clave">Clave del limite (ej. reset:ip:1.2.3.4).</param>
    /// <param name="maximo">Maximo de envios dentro de la ventana.</param>
    /// <param name="ventana">Duracion de la ventana.</param>
    /// <returns>True si se permite; false si se supero el limite.</returns>
    bool Permitir(string clave, int maximo, TimeSpan ventana);
}

/// <inheritdoc />
public sealed class LimitadorEnviosCorreo(TimeProvider reloj) : ILimitadorEnviosCorreo
{
    /// <summary>Claves maximas en memoria. Superado el tope y tras purgar, las claves nuevas se rechazan (falla cerrado) para que un atacante no agote la memoria.</summary>
    public const int MaximoClaves = 50_000;

    private readonly TimeProvider _reloj = reloj;
    private readonly ConcurrentDictionary<string, Ventana> _registros = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Numero de claves vivas (para pruebas y diagnostico).</summary>
    public int Claves => _registros.Count;

    /// <inheritdoc />
    public bool Permitir(string clave, int maximo, TimeSpan ventana)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        DateTimeOffset ahora = _reloj.GetUtcNow();

        if (_registros.Count >= MaximoClaves)
        {
            Purgar(ahora - ventana);
            if (_registros.Count >= MaximoClaves && !_registros.ContainsKey(clave))
            {
                return false;
            }
        }

        while (true)
        {
            Ventana v = _registros.GetOrAdd(clave, _ => new Ventana());
            lock (v)
            {
                if (v.Retirada)
                {
                    // La purga retiro esta ventana entre GetOrAdd y el cerrojo: se obtiene otra para no perder la cuenta.
                    continue;
                }

                while (v.Marcas.Count > 0 && v.Marcas.Peek() <= ahora - ventana)
                {
                    v.Marcas.Dequeue();
                }

                if (v.Marcas.Count >= maximo)
                {
                    return false;
                }

                v.Marcas.Enqueue(ahora);
                v.Ultima = ahora;
                return true;
            }
        }
    }

    /// <summary>Retira solo las ventanas cuyo envio MAS RECIENTE ya esta fuera de la ventana (una cola con envios vigentes se conserva).</summary>
    private void Purgar(DateTimeOffset limite)
    {
        foreach (KeyValuePair<string, Ventana> par in _registros)
        {
            lock (par.Value)
            {
                if (par.Value.Marcas.Count == 0 || par.Value.Ultima <= limite)
                {
                    par.Value.Retirada = true;
                    _registros.TryRemove(par);
                }
            }
        }
    }

    private sealed class Ventana
    {
        public Queue<DateTimeOffset> Marcas { get; } = new();

        public DateTimeOffset Ultima { get; set; }

        public bool Retirada { get; set; }
    }
}
