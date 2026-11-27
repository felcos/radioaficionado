using System.ComponentModel;
using System.Text.Json;
using RadioAficionado.Compartido.Plataforma;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Cada cuanto se refrescan solos los paneles de Escritorio que consumen el Servicio local (emergencias, correo, estacion compartida, servicios en
/// linea). Un unico valor para todos, cambiable en caliente y persistente por usuario (<c>refresco-paneles.json</c>). Cero desactiva el refresco
/// periodico (los paneles siguen recargandose por eventos del hub y con el boton Recargar).
/// </summary>
public sealed class OpcionesRefrescoPaneles : INotifyPropertyChanged
{
    /// <summary>Intervalo minimo cuando esta activo (segundos).</summary>
    public const int MinimoSegundos = 5;

    /// <summary>Intervalo maximo (segundos).</summary>
    public const int MaximoSegundos = 3600;

    /// <summary>Intervalo por defecto (segundos).</summary>
    public const int PredeterminadoSegundos = 30;

    private readonly string? _ruta;
    private int _intervaloSegundos = PredeterminadoSegundos;

    /// <summary>Crea las opciones.</summary>
    /// <param name="ruta">Fichero donde se guardan (nulo: no se persiste, para pruebas).</param>
    public OpcionesRefrescoPaneles(string? ruta = null)
    {
        _ruta = ruta;
        Cargar();
    }

    /// <summary>Opciones compartidas de la aplicacion.</summary>
    public static OpcionesRefrescoPaneles Instancia { get; } = new(Path.Combine(RaizDatos.Obtener(), "refresco-paneles.json"));

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Segundos entre refrescos (0 = desactivado).</summary>
    public int IntervaloSegundos => _intervaloSegundos;

    /// <summary>El refresco periodico esta activo.</summary>
    public bool Activo => _intervaloSegundos > 0;

    /// <summary>Intervalo como duracion.</summary>
    public TimeSpan Intervalo => TimeSpan.FromSeconds(_intervaloSegundos);

    /// <summary>Normaliza un valor: negativo o cero desactiva; si no, se limita a [<see cref="MinimoSegundos"/>, <see cref="MaximoSegundos"/>].</summary>
    /// <param name="segundos">Valor pedido.</param>
    /// <returns>Valor valido.</returns>
    public static int Normalizar(int segundos) => segundos <= 0 ? 0 : Math.Clamp(segundos, MinimoSegundos, MaximoSegundos);

    /// <summary>Cambia el intervalo (en caliente) y lo guarda.</summary>
    /// <param name="segundos">Segundos pedidos.</param>
    public void Establecer(int segundos)
    {
        int valido = Normalizar(segundos);
        if (valido == _intervaloSegundos)
        {
            return;
        }

        _intervaloSegundos = valido;
        Guardar();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IntervaloSegundos)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Activo)));
    }

    private void Cargar()
    {
        if (string.IsNullOrWhiteSpace(_ruta) || !File.Exists(_ruta))
        {
            return;
        }

        try
        {
            using JsonDocument documento = JsonDocument.Parse(File.ReadAllText(_ruta));
            if (documento.RootElement.TryGetProperty("intervaloSegundos", out JsonElement valor) && valor.TryGetInt32(out int segundos))
            {
                _intervaloSegundos = Normalizar(segundos);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _intervaloSegundos = PredeterminadoSegundos;
        }
    }

    private void Guardar()
    {
        if (string.IsNullOrWhiteSpace(_ruta))
        {
            return;
        }

        try
        {
            string? carpeta = Path.GetDirectoryName(_ruta);
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            File.WriteAllText(_ruta, JsonSerializer.Serialize(new { intervaloSegundos = _intervaloSegundos }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sin escritura el ajuste vale solo para esta sesion.
        }
    }
}
