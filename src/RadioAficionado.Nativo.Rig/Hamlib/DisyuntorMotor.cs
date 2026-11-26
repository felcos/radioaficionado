namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Disyuntor (circuit breaker, Art. 19) del motor: si falla demasiadas veces seguidas dentro de una ventana, se abre
/// y el gestor deja de reiniciarlo. Por defecto 5 fallos en 60 s.
/// </summary>
public sealed class DisyuntorMotor
{
    private readonly object _candado = new();
    private readonly Queue<DateTimeOffset> _fallos = new();

    /// <summary>Numero de fallos que lo abren.</summary>
    public int MaximoFallos { get; }

    /// <summary>Ventana en la que se cuentan los fallos.</summary>
    public TimeSpan Ventana { get; }

    /// <summary>True si esta abierto (no se debe reiniciar el motor).</summary>
    public bool Abierto { get; private set; }

    /// <summary>
    /// Crea el disyuntor.
    /// </summary>
    /// <param name="maximoFallos">Fallos que lo abren (por defecto 5).</param>
    /// <param name="ventana">Ventana de tiempo (por defecto 60 s).</param>
    public DisyuntorMotor(int maximoFallos = 5, TimeSpan? ventana = null)
    {
        if (maximoFallos < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximoFallos), maximoFallos, "Debe haber al menos 1 fallo.");
        }

        MaximoFallos = maximoFallos;
        Ventana = ventana ?? TimeSpan.FromSeconds(60);
    }

    /// <summary>
    /// Registra un fallo y devuelve si el disyuntor queda abierto.
    /// </summary>
    /// <param name="ahora">Instante del fallo.</param>
    /// <returns>True si ya no se debe reintentar.</returns>
    public bool RegistrarFallo(DateTimeOffset ahora)
    {
        lock (_candado)
        {
            while (_fallos.Count > 0 && ahora - _fallos.Peek() > Ventana)
            {
                _fallos.Dequeue();
            }

            _fallos.Enqueue(ahora);

            if (_fallos.Count >= MaximoFallos)
            {
                Abierto = true;
            }

            return Abierto;
        }
    }

    /// <summary>Cierra el disyuntor y olvida los fallos (por ejemplo cuando el usuario cambia de perfil o reintenta a mano).</summary>
    public void Reiniciar()
    {
        lock (_candado)
        {
            _fallos.Clear();
            Abierto = false;
        }
    }

    /// <summary>
    /// Espera antes del siguiente reintento (1 s, 2 s, 4 s... con tope de 8 s).
    /// </summary>
    /// <param name="fallosSeguidos">Numero de fallos seguidos hasta ahora (1 para el primero).</param>
    /// <returns>Espera recomendada.</returns>
    public static TimeSpan EsperaCreciente(int fallosSeguidos)
    {
        int exponente = Math.Clamp(fallosSeguidos - 1, 0, 3);
        return TimeSpan.FromSeconds(1 << exponente);
    }
}
