using RadioAficionado.Cli;

// Punto de entrada de radioaficionado-cli. Toda la logica esta en AplicacionCli (probada con un servicio falso).
using HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(5) };
AplicacionCli aplicacion = new(http, Console.Out, Console.Error);
using CancellationTokenSource cancelacion = new();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancelacion.Cancel();
};

try
{
    return await aplicacion.EjecutarAsync(args, cancelacion.Token);
}
catch (OperationCanceledException)
{
    return CodigosSalida.Error;
}
