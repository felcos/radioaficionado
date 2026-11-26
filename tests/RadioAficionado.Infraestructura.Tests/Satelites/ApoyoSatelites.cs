using System.Globalization;
using System.Net;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Infraestructura.Tests.Satelites;

/// <summary>Utilidades de prueba: elementos TLE validos con suma de verificacion, HTTP falso, almacen y reloj en memoria.</summary>
internal static class ApoyoSatelites
{
    /// <summary>Genera un TLE tipo ISS con el NORAD y la epoca dados y suma de verificacion correcta.</summary>
    public static string Tle(int norad, int anio2 = 24, double dia = 1.5, string nombre = "SAT-TEST")
    {
        string l1 = $"1 {norad:00000}U 98067A   {anio2:00}{dia.ToString("000.00000000", CultureInfo.InvariantCulture)}  .00016717  00000-0  10270-3 0  900";
        string l2 = $"2 {norad:00000}  51.6400 208.5000 0007417  50.2000 100.3000 15.4956000040000";
        return nombre + "\n" + ConSuma(l1) + "\n" + ConSuma(l2) + "\n";
    }

    public static string ConSuma(string linea68)
    {
        string l = linea68.PadRight(68).Substring(0, 68);
        int suma = 0;
        foreach (char c in l)
        {
            if (char.IsDigit(c))
            {
                suma += c - '0';
            }
            else if (c == '-')
            {
                suma += 1;
            }
        }

        return l + (suma % 10).ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>Manejador HTTP falso que devuelve un cuerpo o lanza un error y cuenta las llamadas.</summary>
internal sealed class ManejadorHttpFalso : HttpMessageHandler
{
    private readonly Func<HttpResponseMessage> _respuesta;

    public ManejadorHttpFalso(Func<HttpResponseMessage> respuesta)
    {
        _respuesta = respuesta;
    }

    public int Llamadas { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Llamadas++;
        return Task.FromResult(_respuesta());
    }

    public static ManejadorHttpFalso Devuelve(string cuerpo)
    {
        return new ManejadorHttpFalso(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(cuerpo) });
    }

    public static ManejadorHttpFalso Falla()
    {
        return new ManejadorHttpFalso(() => throw new HttpRequestException("sin red (prueba)"));
    }
}

/// <summary>Almacen de elementos en memoria.</summary>
internal sealed class AlmacenTleMemoria : IAlmacenTle
{
    public TleGuardado? Copia { get; set; }

    public int Escrituras { get; private set; }

    public Task<TleGuardado?> LeerAsync(CancellationToken ct = default) => Task.FromResult(Copia);

    public Task GuardarAsync(TleGuardado copia, CancellationToken ct = default)
    {
        Copia = copia;
        Escrituras++;
        return Task.CompletedTask;
    }
}

/// <summary>Reloj controlable.</summary>
internal sealed class RelojDePrueba : TimeProvider
{
    private DateTimeOffset _ahora;

    public RelojDePrueba(DateTime utc)
    {
        _ahora = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    }

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Avanzar(TimeSpan t)
    {
        _ahora += t;
    }
}
